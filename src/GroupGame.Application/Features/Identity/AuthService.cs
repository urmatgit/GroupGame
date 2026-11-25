using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Users;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroupGame.Application.Features.Identity;

/// <summary>
/// Authentication and account-session use cases (ТЗ §5, §22).
/// Access tokens are short-lived JWTs; refresh tokens are opaque, rotated on every use and stored
/// inside <see cref="UserSession"/> only as a SHA-256 hash. One-time e-mail tokens follow the same rule.
/// </summary>
public sealed class AuthService
{
    public static readonly TimeSpan PasswordResetTokenTtl = TimeSpan.FromHours(1);
    public static readonly TimeSpan EmailConfirmationTokenTtl = TimeSpan.FromHours(24);

    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasherService _passwordHasher;
    private readonly IJwtTokenService _tokens;
    private readonly IClock _clock;
    private readonly IEmailSender _emailSender;
    private readonly LoginAttemptTracker _loginAttempts;
    private readonly ILogger<AuthService> _logger;

    private readonly IValidator<RegisterRequest> _registerValidator;
    private readonly IValidator<LoginRequest> _loginValidator;
    private readonly IValidator<RefreshRequest> _refreshValidator;
    private readonly IValidator<LogoutRequest> _logoutValidator;
    private readonly IValidator<ForgotPasswordRequest> _forgotValidator;
    private readonly IValidator<ResetPasswordRequest> _resetValidator;
    private readonly IValidator<ConfirmEmailRequest> _confirmValidator;
    private readonly IValidator<ResendConfirmationRequest> _resendValidator;

    public AuthService(
        IAppDbContext db,
        IUnitOfWork unitOfWork,
        IPasswordHasherService passwordHasher,
        IJwtTokenService tokens,
        IClock clock,
        IEmailSender emailSender,
        LoginAttemptTracker loginAttempts,
        ILogger<AuthService> logger,
        IValidator<RegisterRequest> registerValidator,
        IValidator<LoginRequest> loginValidator,
        IValidator<RefreshRequest> refreshValidator,
        IValidator<LogoutRequest> logoutValidator,
        IValidator<ForgotPasswordRequest> forgotValidator,
        IValidator<ResetPasswordRequest> resetValidator,
        IValidator<ConfirmEmailRequest> confirmValidator,
        IValidator<ResendConfirmationRequest> resendValidator)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _tokens = tokens;
        _clock = clock;
        _emailSender = emailSender;
        _loginAttempts = loginAttempts;
        _logger = logger;
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _refreshValidator = refreshValidator;
        _logoutValidator = logoutValidator;
        _forgotValidator = forgotValidator;
        _resetValidator = resetValidator;
        _confirmValidator = confirmValidator;
        _resendValidator = resendValidator;
    }

    // --------------------------------------------------------------------- register

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, RequestContext context,
        CancellationToken cancellationToken = default)
    {
        await _registerValidator.EnsureValidAsync(request, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(request.Email);
        var email = EmailNormalizer.TrimForStorage(request.Email);

        if (string.IsNullOrWhiteSpace(email))
            throw AppExceptions.Validation("Email обязателен.");

        var exists = await _db.Users.AsNoTracking()
            .AnyAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);
        if (exists)
            throw AppExceptions.Conflict("Пользователь с таким email уже зарегистрирован.");

        if (request.CityId is { } cityId)
        {
            var cityExists = await _db.Cities.AsNoTracking()
                .AnyAsync(c => c.Id == cityId, cancellationToken);
            if (!cityExists) throw AppExceptions.Validation("Указанный город не найден.");
        }

        var userRole = await _db.Roles.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Name == SystemRoles.User, cancellationToken)
            ?? throw new AppException(ErrorCodes.Internal, "Системная роль User не найдена.", 500);

        var now = _clock.UtcNow;
        var user = new User
        {
            Email = email,
            NormalizedEmail = normalizedEmail,
            PasswordHash = _passwordHasher.Hash(request.Password),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            CityId = request.CityId,
            PreferredLanguage = string.IsNullOrWhiteSpace(request.PreferredLanguage)
                ? "ru"
                : request.PreferredLanguage.Trim(),
            Status = AccountStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Users.Add(user);
        _db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = userRole.Id });

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Unique index on the normalised e-mail won a concurrent race.
            throw AppExceptions.Conflict("Пользователь с таким email уже зарегистрирован.");
        }

        await SafeSendConfirmationAsync(user, cancellationToken);

        var fresh = await LoadAuthUserAsync(user.Id, cancellationToken);
        var roles = await LoadRolesAsync(fresh.Id, cancellationToken);
        var (response, session) = await IssueTokensAsync(fresh, roles, cancellationToken, context);
        _db.UserSessions.Add(session);
        await _db.SaveChangesAsync(cancellationToken);

        return response;
    }

    // ------------------------------------------------------------------------ login

    public async Task<AuthResponse> LoginAsync(LoginRequest request, RequestContext context,
        CancellationToken cancellationToken = default)
    {
        await _loginValidator.EnsureValidAsync(request, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(request.Email);

        if (_loginAttempts.IsLockedOut(normalizedEmail))
            throw new AppException(ErrorCodes.RateLimited,
                "Слишком много неудачных попыток входа. Повторите через 15 минут.",
                StatusCodes.Status429TooManyRequests);

        var user = await _db.Users.AsNoTracking()
            .Include(u => u.City)
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

        if (user is null)
        {
            RegisterFailedAttempt(normalizedEmail);
            throw InvalidCredentials();
        }

        if (!_passwordHasher.Verify(user.PasswordHash, request.Password))
        {
            RegisterFailedAttempt(normalizedEmail);
            throw InvalidCredentials();
        }

        if (user.Status == AccountStatus.Deleted)
            throw InvalidCredentials();

        if (user.Status is AccountStatus.Suspended or AccountStatus.Blocked)
            throw AppExceptions.Forbidden(
                "Аккаунт заблокирован или приостановлен. Обратитесь в поддержку.",
                ErrorCodes.AccountNotActive);

        _loginAttempts.RegisterSuccess(normalizedEmail);

        var now = _clock.UtcNow;
        await _db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastLoginAt, now), cancellationToken);

        // Fresh password hash format? Rehash transparently on successful sign-in.
        if (_passwordHasher.NeedsRehash(user.PasswordHash))
        {
            var rehashed = _passwordHasher.Hash(request.Password);
            await _db.Users.Where(u => u.Id == user.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, rehashed), cancellationToken);
        }

        var roles = await LoadRolesAsync(user.Id, cancellationToken);
        var (response, session) = await IssueTokensAsync(user, roles, cancellationToken, context);
        _db.UserSessions.Add(session);
        await _db.SaveChangesAsync(cancellationToken);

        return response;
    }

    // ---------------------------------------------------------------------- refresh

    /// <summary>
    /// Rotates the refresh token. The old session is revoked with a compare-and-set update, so a stolen
    /// token cannot be replayed concurrently: the loser of the race receives 401 and nothing is issued.
    /// </summary>
    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, RequestContext context,
        CancellationToken cancellationToken = default)
    {
        await _refreshValidator.EnsureValidAsync(request, cancellationToken);

        var now = _clock.UtcNow;
        var hash = _tokens.HashRefreshToken(request.RefreshToken);

        var session = await _db.UserSessions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.RefreshTokenHash == hash, cancellationToken);

        if (session is null)
            throw AppExceptions.Unauthorized("Сессия не найдена. Выполните вход заново.");

        if (session.RevokedAt is not null)
            throw AppExceptions.Unauthorized("Сессия уже завершена. Выполните вход заново.");

        if (session.RefreshTokenExpiresAt <= now)
            throw AppExceptions.Unauthorized("Срок действия сессии истёк. Выполните вход заново.");

        var user = await LoadAuthUserAsync(session.UserId, cancellationToken);

        if (user.Status is AccountStatus.Suspended or AccountStatus.Blocked or AccountStatus.Deleted)
        {
            await RevokeSessionsAsync(session.UserId, "account_not_active", cancellationToken);
            throw AppExceptions.Unauthorized("Аккаунт недоступен. Выполните вход заново.");
        }

        var roles = await LoadRolesAsync(user.Id, cancellationToken);
        var (response, newSession) = await IssueTokensAsync(user, roles, cancellationToken, context);

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);

        // Insert the new session first: the old row's ReplacedBySessionId FK must point to an
        // existing row. The transaction is rolled back if the compare-and-set below loses the race.
        _db.UserSessions.Add(newSession);
        await _db.SaveChangesAsync(cancellationToken);

        var revoked = await _db.UserSessions
            .Where(s => s.Id == session.Id && s.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.RevokedAt, now)
                .SetProperty(s => s.RevocationReason, "rotated")
                .SetProperty(s => s.ReplacedBySessionId, newSession.Id), cancellationToken);

        if (revoked == 0)
        {
            throw AppExceptions.Unauthorized(
                "Сессия уже была обновлена другим запросом. Выполните вход заново.");
        }

        await transaction.CommitAsync(cancellationToken);

        return response;
    }

    // ----------------------------------------------------------------------- logout

    public async Task LogoutAsync(LogoutRequest request, CancellationToken cancellationToken = default)
    {
        await _logoutValidator.EnsureValidAsync(request, cancellationToken);

        var now = _clock.UtcNow;
        var hash = _tokens.HashRefreshToken(request.RefreshToken);

        // Idempotent: an unknown/already-revoked token is a no-op, never a 404.
        await _db.UserSessions
            .Where(s => s.RefreshTokenHash == hash && s.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.RevokedAt, now)
                .SetProperty(s => s.RevocationReason, "logout"), cancellationToken);
    }

    public async Task<int> LogoutAllAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        return await _db.UserSessions
            .Where(s => s.UserId == userId && s.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.RevokedAt, now)
                .SetProperty(s => s.RevocationReason, "logout_all"), cancellationToken);
    }

    // ------------------------------------------------------------ password recovery

    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default)
    {
        await _forgotValidator.EnsureValidAsync(request, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(request.Email);
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

        // Never reveal whether the account exists: the endpoint always answers 202.
        if (user is null || user.Status == AccountStatus.Deleted) return;

        var token = await CreateOneTimeTokenAsync(user.Id, UserTokenPurpose.PasswordReset,
            PasswordResetTokenTtl, cancellationToken);

        await SafeSendAsync(user.Email, "Восстановление пароля Group Game",
            $"Здравствуйте, {user.DisplayName}!{Environment.NewLine}" +
            $"Код для сброса пароля: {token}{Environment.NewLine}" +
            $"Код действует {PasswordResetTokenTtl.TotalMinutes:0} минут. Если вы не запрашивали сброс, " +
            "просто проигнорируйте это письмо.",
            cancellationToken);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        await _resetValidator.EnsureValidAsync(request, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(request.Email);
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

        var tokenHash = _tokens.HashRefreshToken(request.Token);
        var now = _clock.UtcNow;

        var token = user is null
            ? null
            : await _db.UserTokens
                .Where(t => t.UserId == user.Id
                            && t.Purpose == UserTokenPurpose.PasswordReset
                            && t.TokenHash == tokenHash
                            && t.UsedAt == null
                            && t.ExpiresAt > now)
                .FirstOrDefaultAsync(cancellationToken);

        if (user is null || token is null)
            throw AppExceptions.Validation("Код восстановления недействителен или истёк.");

        token.UsedAt = now;

        var newHash = _passwordHasher.Hash(request.NewPassword);
        await _db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.PasswordHash, newHash)
                .SetProperty(u => u.UpdatedAt, now), cancellationToken);

        // Every existing session must die after a password reset.
        foreach (var active in await _db.UserSessions
                     .Where(s => s.UserId == user.Id && s.RevokedAt == null)
                     .ToListAsync(cancellationToken))
        {
            active.RevokedAt = now;
            active.RevocationReason = "password_reset";
        }

        await _db.SaveChangesAsync(cancellationToken);
        _loginAttempts.RegisterSuccess(normalizedEmail);
        _logger.LogInformation("Password reset completed for user {UserId}", user.Id);
    }

    // -------------------------------------------------------------- e-mail confirm

    public async Task ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken cancellationToken = default)
    {
        await _confirmValidator.EnsureValidAsync(request, cancellationToken);

        var now = _clock.UtcNow;
        var tokenHash = _tokens.HashRefreshToken(request.Token);

        var token = await _db.UserTokens
            .Where(t => t.UserId == request.UserId
                        && t.Purpose == UserTokenPurpose.EmailConfirmation
                        && t.TokenHash == tokenHash
                        && t.UsedAt == null
                        && t.ExpiresAt > now)
            .FirstOrDefaultAsync(cancellationToken);

        if (token is null)
            throw AppExceptions.Validation("Ссылка подтверждения недействительна или истекла.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);
        if (user is null || user.Status == AccountStatus.Deleted)
            throw AppExceptions.Validation("Ссылка подтверждения недействительна или истекла.");

        token.UsedAt = now;
        user.EmailConfirmedAt ??= now;
        user.UpdatedAt = now;

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task ResendConfirmationAsync(ResendConfirmationRequest request,
        CancellationToken cancellationToken = default)
    {
        await _resendValidator.EnsureValidAsync(request, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(request.Email);
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

        if (user is null || user.Status == AccountStatus.Deleted || user.IsEmailConfirmed) return;

        await SafeSendConfirmationAsync(user, cancellationToken);
    }

    // -------------------------------------------------------------------- sessions

    public async Task<IReadOnlyList<SessionDto>> GetSessionsAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var sessions = await _db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.RefreshTokenExpiresAt > now)
            .OrderByDescending(s => s.LastUsedAt)
            .Select(s => new SessionDto(s.Id, s.CreatedAt, s.LastUsedAt, s.RefreshTokenExpiresAt,
                s.DeviceName, s.IpAddress, s.UserAgent, true, s.RevokedAt))
            .ToListAsync(cancellationToken);

        return sessions;
    }

    public async Task RevokeSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        await _db.UserSessions
            .Where(s => s.Id == sessionId && s.UserId == userId && s.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.RevokedAt, now)
                .SetProperty(s => s.RevocationReason, "user_revoked"), cancellationToken);
    }

    // --------------------------------------------------------------------- helpers

    private async Task<(AuthResponse Response, UserSession Session)> IssueTokensAsync(User user,
        IReadOnlyList<string> roles, CancellationToken cancellationToken, RequestContext context)
    {
        var now = _clock.UtcNow;
        var access = _tokens.CreateAccessToken(user, roles);
        var refreshToken = _tokens.CreateRefreshToken();
        var attendance = await _db.GetAttendanceSummaryAsync(user.Id, cancellationToken);

        var session = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = _tokens.HashRefreshToken(refreshToken),
            RefreshTokenExpiresAt = now.Add(_tokens.RefreshTokenLifetime),
            CreatedAt = now,
            LastUsedAt = now,
            DeviceName = Trim(context.DeviceName, 200),
            IpAddress = Trim(context.IpAddress, 64),
            UserAgent = Trim(context.UserAgent, 512)
        };

        var dto = new AuthUserDto(
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.PhotoUrl,
            user.CityId,
            user.City?.Name,
            user.Status,
            roles,
            user.PreferredLanguage,
            user.IsEmailConfirmed,
            user.CreatedAt,
            attendance.AttendanceRate,
            attendance.NoShow,
            attendance.Played);

        var response = new AuthResponse(access.Token, refreshToken,
            (int)_tokens.AccessTokenLifetime.TotalSeconds, dto);

        return (response, session);
    }

    private async Task<User> LoadAuthUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await _db.Users.AsNoTracking()
            .Include(u => u.City)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
        ?? throw AppExceptions.Unauthorized("Пользователь не найден. Выполните вход заново.");

    private async Task<IReadOnlyList<string>> LoadRolesAsync(Guid userId, CancellationToken cancellationToken) =>
        await _db.UserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Select(ur => ur.Role.Name)
            .ToListAsync(cancellationToken);

    private async Task<string> CreateOneTimeTokenAsync(Guid userId, UserTokenPurpose purpose, TimeSpan ttl,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var rawToken = _tokens.CreateRefreshToken();
        var hash = _tokens.HashRefreshToken(rawToken);

        var previous = await _db.UserTokens
            .Where(t => t.UserId == userId && t.Purpose == purpose && t.UsedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in previous) token.UsedAt = now;

        _db.UserTokens.Add(new UserToken
        {
            UserId = userId,
            Purpose = purpose,
            TokenHash = hash,
            ExpiresAt = now.Add(ttl),
            CreatedAt = now
        });

        await _db.SaveChangesAsync(cancellationToken);
        return rawToken;
    }

    private async Task SafeSendConfirmationAsync(User user, CancellationToken cancellationToken)
    {
        if (user.IsEmailConfirmed) return;

        try
        {
            var token = await CreateOneTimeTokenAsync(user.Id, UserTokenPurpose.EmailConfirmation,
                EmailConfirmationTokenTtl, cancellationToken);

            await SafeSendAsync(user.Email, "Подтверждение email Group Game",
                $"Здравствуйте, {user.DisplayName}!{Environment.NewLine}" +
                $"Подтвердите адрес электронной почты. Ваш идентификатор: {user.Id}{Environment.NewLine}" +
                $"Код подтверждения: {token}{Environment.NewLine}" +
                $"Код действует {EmailConfirmationTokenTtl.TotalHours:0} ч.",
                cancellationToken);
        }
        catch (Exception exception)
        {
            // A mail outage must never block registration.
            _logger.LogWarning(exception, "Не удалось отправить письмо подтверждения для {UserId}", user.Id);
        }
    }

    private async Task SafeSendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        try
        {
            await _emailSender.SendAsync(to, subject, body, cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось отправить письмо {Subject}", subject);
        }
    }

    private void RegisterFailedAttempt(string normalizedEmail)
    {
        if (_loginAttempts.RegisterFailure(normalizedEmail))
        {
            throw new AppException(ErrorCodes.RateLimited,
                "Слишком много неудачных попыток входа. Повторите через 15 минут.",
                StatusCodes.Status429TooManyRequests);
        }
    }

    private async Task RevokeSessionsAsync(Guid userId, string reason, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        await _db.UserSessions
            .Where(s => s.UserId == userId && s.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.RevokedAt, now)
                .SetProperty(s => s.RevocationReason, reason), cancellationToken);
    }

    private static AppException InvalidCredentials() =>
        new(ErrorCodes.Unauthorized, "Неверный email или пароль.", StatusCodes.Status401Unauthorized);

    private static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
