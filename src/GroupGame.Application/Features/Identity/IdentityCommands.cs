using System.Text.Json;
using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Legal;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroupGame.Application.Features.Identity;

/// <summary>Регистрация по email и паролю; роль User по умолчанию.</summary>
public sealed record RegisterCommand(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    Guid? CityId = null,
    string? PreferredLanguage = null,
    bool AcceptTerms = false) : ICommand<AuthResponse>;

/// <summary>Вход: короткоживущий JWT + refresh-токен с ротацией.</summary>
public sealed record LoginCommand(string Email, string Password, string? DeviceName = null) : ICommand<AuthResponse>;

/// <summary>Обновление пары токенов; старый refresh-токен отзывается (ротация).</summary>
public sealed record RefreshTokenCommand(string RefreshToken) : ICommand<AuthResponse>;

/// <summary>Отзыв текущей сессии по refresh-токену (идемпотентно).</summary>
public sealed record LogoutCommand(string RefreshToken) : ICommand;

/// <summary>Отзыв всех сессий пользователя.</summary>
public sealed record LogoutAllCommand : ICommand;

/// <summary>Запрос кода восстановления пароля; ответ не раскрывает существование аккаунта.</summary>
public sealed record ForgotPasswordCommand(string Email) : ICommand;

/// <summary>Сброс пароля одноразовым токеном.</summary>
public sealed record ResetPasswordCommand(string Email, string Token, string NewPassword) : ICommand;

/// <summary>Подтверждение email одноразовым токеном.</summary>
public sealed record ConfirmEmailCommand(Guid UserId, string Token) : ICommand;

/// <summary>Повторная отправка письма подтверждения.</summary>
public sealed record ResendConfirmationCommand(string Email) : ICommand;

/// <summary>Отзыв выбранной сессии владельцем.</summary>
public sealed record RevokeSessionCommand(Guid SessionId) : ICommand;

// --------------------------------------------------------------------- register

public sealed class RegisterCommandHandler : ICommandHandler<RegisterCommand, AuthResponse>
{
    private readonly IAppDbContext _db;
    private readonly IPasswordHasherService _passwordHasher;
    private readonly IJwtTokenService _tokens;
    private readonly IClock _clock;
    private readonly IEmailSender _emailSender;
    private readonly IRequestMetadataAccessor _metadata;
    private readonly IAuditLogger _audit;
    private readonly IValidator<RegisterCommand> _validator;
    private readonly ILogger<RegisterCommandHandler> _logger;

    public RegisterCommandHandler(IAppDbContext db, IPasswordHasherService passwordHasher,
        IJwtTokenService tokens, IClock clock, IEmailSender emailSender, IRequestMetadataAccessor metadata,
        IAuditLogger audit, IValidator<RegisterCommand> validator, ILogger<RegisterCommandHandler> logger)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _tokens = tokens;
        _clock = clock;
        _emailSender = emailSender;
        _metadata = metadata;
        _audit = audit;
        _validator = validator;
        _logger = logger;
    }

    public async Task<AuthResponse> HandleAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(command.Email);
        var email = EmailNormalizer.TrimForStorage(command.Email);

        if (string.IsNullOrWhiteSpace(email))
            throw AppExceptions.Validation("Email обязателен.");

        var exists = await _db.Users.AsNoTracking()
            .AnyAsync(user => user.NormalizedEmail == normalizedEmail, cancellationToken);
        if (exists)
            throw AppExceptions.Conflict("Пользователь с таким email уже зарегистрирован.");

        if (command.CityId is { } cityId)
        {
            var cityExists = await _db.Cities.AsNoTracking()
                .AnyAsync(city => city.Id == cityId, cancellationToken);
            if (!cityExists) throw AppExceptions.Validation("Указанный город не найден.");
        }

        var userRole = await _db.Roles.AsNoTracking()
            .FirstOrDefaultAsync(role => role.Name == SystemRoles.User, cancellationToken)
            ?? throw new AppException(ErrorCodes.Internal, "Системная роль User не найдена.", 500);

        var now = _clock.UtcNow;
        var user = new User
        {
            Email = email,
            NormalizedEmail = normalizedEmail,
            PasswordHash = _passwordHasher.Hash(command.Password),
            FirstName = command.FirstName.Trim(),
            LastName = command.LastName.Trim(),
            CityId = command.CityId,
            PreferredLanguage = string.IsNullOrWhiteSpace(command.PreferredLanguage)
                ? "ru"
                : command.PreferredLanguage.Trim(),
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
            // Уникальный индекс по нормализованному email выиграл конкурентную гонку.
            throw AppExceptions.Conflict("Пользователь с таким email уже зарегистрирован.");
        }

        await _audit.LogAsync("legal.user_agreement.accepted", "User", user.Id,
            JsonSerializer.Serialize(new
            {
                document = LegalDocumentCatalog.UserAgreementCode,
                version = LegalDocumentCatalog.Version
            }), cancellationToken);

        await AuthSupport.SafeSendConfirmationAsync(_db, _tokens, _clock, _emailSender, _logger, user,
            cancellationToken);

        var fresh = await AuthSupport.LoadAuthUserAsync(_db, user.Id, cancellationToken);
        var roles = await AuthSupport.LoadRolesAsync(_db, fresh.Id, cancellationToken);
        var (response, session) = await AuthSupport.IssueTokensAsync(_db, _tokens, _clock, fresh, roles,
            AuthSupport.BuildContext(null, _metadata), cancellationToken);

        _db.UserSessions.Add(session);
        await _db.SaveChangesAsync(cancellationToken);

        return response;
    }
}

// ------------------------------------------------------------------------ login

public sealed class LoginCommandHandler : ICommandHandler<LoginCommand, AuthResponse>
{
    private readonly IAppDbContext _db;
    private readonly IPasswordHasherService _passwordHasher;
    private readonly IJwtTokenService _tokens;
    private readonly IClock _clock;
    private readonly IRequestMetadataAccessor _metadata;
    private readonly LoginAttemptTracker _loginAttempts;
    private readonly IValidator<LoginCommand> _validator;

    public LoginCommandHandler(IAppDbContext db, IPasswordHasherService passwordHasher, IJwtTokenService tokens,
        IClock clock, IRequestMetadataAccessor metadata, LoginAttemptTracker loginAttempts,
        IValidator<LoginCommand> validator)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _tokens = tokens;
        _clock = clock;
        _metadata = metadata;
        _loginAttempts = loginAttempts;
        _validator = validator;
    }

    public async Task<AuthResponse> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(command.Email);

        if (_loginAttempts.IsLockedOut(normalizedEmail))
            throw LockedOut();

        var user = await _db.Users.AsNoTracking()
            .Include(entity => entity.City)
            .FirstOrDefaultAsync(entity => entity.NormalizedEmail == normalizedEmail, cancellationToken);

        if (user is null)
        {
            RegisterFailedAttempt(normalizedEmail);
            throw AuthSupport.InvalidCredentials();
        }

        if (!_passwordHasher.Verify(user.PasswordHash, command.Password))
        {
            RegisterFailedAttempt(normalizedEmail);
            throw AuthSupport.InvalidCredentials();
        }

        if (user.Status == AccountStatus.Deleted)
            throw AuthSupport.InvalidCredentials();

        if (user.Status is AccountStatus.Suspended or AccountStatus.Blocked)
            throw AppExceptions.Forbidden(
                "Аккаунт заблокирован или приостановлен. Обратитесь в поддержку.",
                ErrorCodes.AccountNotActive);

        _loginAttempts.RegisterSuccess(normalizedEmail);

        var now = _clock.UtcNow;
        await _db.Users.Where(entity => entity.Id == user.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(entity => entity.LastLoginAt, now),
                cancellationToken);

        // Прозрачный rehash устаревшего формата пароля при успешном входе.
        if (_passwordHasher.NeedsRehash(user.PasswordHash))
        {
            var rehashed = _passwordHasher.Hash(command.Password);
            await _db.Users.Where(entity => entity.Id == user.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entity => entity.PasswordHash, rehashed),
                    cancellationToken);
        }

        var roles = await AuthSupport.LoadRolesAsync(_db, user.Id, cancellationToken);
        var (response, session) = await AuthSupport.IssueTokensAsync(_db, _tokens, _clock, user, roles,
            AuthSupport.BuildContext(command.DeviceName, _metadata), cancellationToken);

        _db.UserSessions.Add(session);
        await _db.SaveChangesAsync(cancellationToken);

        return response;
    }

    private void RegisterFailedAttempt(string normalizedEmail)
    {
        if (_loginAttempts.RegisterFailure(normalizedEmail)) throw LockedOut();
    }

    private static AppException LockedOut() =>
        new(ErrorCodes.RateLimited, "Слишком много неудачных попыток входа. Повторите через 15 минут.",
            StatusCodes.Status429TooManyRequests);
}

// ---------------------------------------------------------------------- refresh

/// <summary>
/// Ротация refresh-токена. Старая сессия отзывается compare-and-set обновлением, поэтому украденный
/// токен нельзя переиграть конкурентно: проигравший гонку получает 401 и ничего не выдаётся.
/// </summary>
public sealed class RefreshTokenCommandHandler : ICommandHandler<RefreshTokenCommand, AuthResponse>
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IJwtTokenService _tokens;
    private readonly IClock _clock;
    private readonly IRequestMetadataAccessor _metadata;
    private readonly IValidator<RefreshTokenCommand> _validator;

    public RefreshTokenCommandHandler(IAppDbContext db, IUnitOfWork unitOfWork, IJwtTokenService tokens,
        IClock clock, IRequestMetadataAccessor metadata, IValidator<RefreshTokenCommand> validator)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _tokens = tokens;
        _clock = clock;
        _metadata = metadata;
        _validator = validator;
    }

    public async Task<AuthResponse> HandleAsync(RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var now = _clock.UtcNow;
        var hash = _tokens.HashRefreshToken(command.RefreshToken);

        var session = await _db.UserSessions.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.RefreshTokenHash == hash, cancellationToken);

        if (session is null)
            throw AppExceptions.Unauthorized("Сессия не найдена. Выполните вход заново.");

        if (session.RevokedAt is not null)
            throw AppExceptions.Unauthorized("Сессия уже завершена. Выполните вход заново.");

        if (session.RefreshTokenExpiresAt <= now)
            throw AppExceptions.Unauthorized("Срок действия сессии истёк. Выполните вход заново.");

        var user = await AuthSupport.LoadAuthUserAsync(_db, session.UserId, cancellationToken);

        if (user.Status is AccountStatus.Suspended or AccountStatus.Blocked or AccountStatus.Deleted)
        {
            await RevokeSessionsAsync(session.UserId, cancellationToken);
            throw AppExceptions.Unauthorized("Аккаунт недоступен. Выполните вход заново.");
        }

        var roles = await AuthSupport.LoadRolesAsync(_db, user.Id, cancellationToken);
        var (response, newSession) = await AuthSupport.IssueTokensAsync(_db, _tokens, _clock, user, roles,
            AuthSupport.BuildContext(null, _metadata), cancellationToken);

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);

        // Новая сессия вставляется первой: FK ReplacedBySessionId ссылается на неё.
        _db.UserSessions.Add(newSession);
        await _db.SaveChangesAsync(cancellationToken);

        var revoked = await _db.UserSessions
            .Where(entity => entity.Id == session.Id && entity.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(entity => entity.RevokedAt, now)
                .SetProperty(entity => entity.RevocationReason, "rotated")
                .SetProperty(entity => entity.ReplacedBySessionId, newSession.Id), cancellationToken);

        if (revoked == 0)
        {
            // Проиграли гонку ротации: транзакция откатит вставленную сессию.
            throw AppExceptions.Unauthorized(
                "Сессия уже была обновлена другим запросом. Выполните вход заново.");
        }

        await transaction.CommitAsync(cancellationToken);

        return response;
    }

    private async Task RevokeSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        await _db.UserSessions
            .Where(entity => entity.UserId == userId && entity.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(entity => entity.RevokedAt, now)
                .SetProperty(entity => entity.RevocationReason, "account_not_active"), cancellationToken);
    }
}

// ----------------------------------------------------------------------- logout

public sealed class LogoutCommandHandler : ICommandHandler<LogoutCommand>
{
    private readonly IAppDbContext _db;
    private readonly IJwtTokenService _tokens;
    private readonly IClock _clock;
    private readonly IValidator<LogoutCommand> _validator;

    public LogoutCommandHandler(IAppDbContext db, IJwtTokenService tokens, IClock clock,
        IValidator<LogoutCommand> validator)
    {
        _db = db;
        _tokens = tokens;
        _clock = clock;
        _validator = validator;
    }

    public async Task HandleAsync(LogoutCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var now = _clock.UtcNow;
        var hash = _tokens.HashRefreshToken(command.RefreshToken);

        // Идемпотентно: неизвестный/уже отозванный токен — не ошибка.
        await _db.UserSessions
            .Where(entity => entity.RefreshTokenHash == hash && entity.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(entity => entity.RevokedAt, now)
                .SetProperty(entity => entity.RevocationReason, "logout"), cancellationToken);
    }
}

public sealed class LogoutAllCommandHandler : ICommandHandler<LogoutAllCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public LogoutAllCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task HandleAsync(LogoutAllCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;

        await _db.UserSessions
            .Where(entity => entity.UserId == userId && entity.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(entity => entity.RevokedAt, now)
                .SetProperty(entity => entity.RevocationReason, "logout_all"), cancellationToken);
    }
}

// ------------------------------------------------------------ password recovery

public sealed class ForgotPasswordCommandHandler : ICommandHandler<ForgotPasswordCommand>
{
    private readonly IAppDbContext _db;
    private readonly IJwtTokenService _tokens;
    private readonly IClock _clock;
    private readonly IEmailSender _emailSender;
    private readonly IValidator<ForgotPasswordCommand> _validator;
    private readonly ILogger<ForgotPasswordCommandHandler> _logger;

    public ForgotPasswordCommandHandler(IAppDbContext db, IJwtTokenService tokens, IClock clock,
        IEmailSender emailSender, IValidator<ForgotPasswordCommand> validator,
        ILogger<ForgotPasswordCommandHandler> logger)
    {
        _db = db;
        _tokens = tokens;
        _clock = clock;
        _emailSender = emailSender;
        _validator = validator;
        _logger = logger;
    }

    public async Task HandleAsync(ForgotPasswordCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(command.Email);
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.NormalizedEmail == normalizedEmail, cancellationToken);

        // Никогда не раскрываем существование аккаунта: endpoint всегда отвечает 202.
        if (user is null || user.Status == AccountStatus.Deleted) return;

        var token = await AuthSupport.CreateOneTimeTokenAsync(_db, _tokens, _clock, user.Id,
            UserTokenPurpose.PasswordReset, AuthSupport.PasswordResetTokenTtl, cancellationToken);

        await AuthSupport.SafeSendAsync(_emailSender, _logger, user.Email, "Восстановление пароля Group Game",
            $"Здравствуйте, {user.DisplayName}!{Environment.NewLine}" +
            $"Код для сброса пароля: {token}{Environment.NewLine}" +
            $"Код действует {AuthSupport.PasswordResetTokenTtl.TotalMinutes:0} минут. " +
            "Если вы не запрашивали сброс, просто проигнорируйте это письмо.",
            cancellationToken);
    }
}

public sealed class ResetPasswordCommandHandler : ICommandHandler<ResetPasswordCommand>
{
    private readonly IAppDbContext _db;
    private readonly IPasswordHasherService _passwordHasher;
    private readonly IJwtTokenService _tokens;
    private readonly IClock _clock;
    private readonly LoginAttemptTracker _loginAttempts;
    private readonly IValidator<ResetPasswordCommand> _validator;
    private readonly ILogger<ResetPasswordCommandHandler> _logger;

    public ResetPasswordCommandHandler(IAppDbContext db, IPasswordHasherService passwordHasher,
        IJwtTokenService tokens, IClock clock, LoginAttemptTracker loginAttempts,
        IValidator<ResetPasswordCommand> validator, ILogger<ResetPasswordCommandHandler> logger)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _tokens = tokens;
        _clock = clock;
        _loginAttempts = loginAttempts;
        _validator = validator;
        _logger = logger;
    }

    public async Task HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(command.Email);
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.NormalizedEmail == normalizedEmail, cancellationToken);

        var tokenHash = _tokens.HashRefreshToken(command.Token);
        var now = _clock.UtcNow;

        var token = user is null
            ? null
            : await _db.UserTokens
                .Where(entity => entity.UserId == user.Id
                                 && entity.Purpose == UserTokenPurpose.PasswordReset
                                 && entity.TokenHash == tokenHash
                                 && entity.UsedAt == null
                                 && entity.ExpiresAt > now)
                .FirstOrDefaultAsync(cancellationToken);

        if (user is null || token is null)
            throw AppExceptions.Validation("Код восстановления недействителен или истёк.");

        token.UsedAt = now;

        var newHash = _passwordHasher.Hash(command.NewPassword);
        await _db.Users.Where(entity => entity.Id == user.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(entity => entity.PasswordHash, newHash)
                .SetProperty(entity => entity.UpdatedAt, now), cancellationToken);

        // После сброса пароля все существующие сессии должны быть завершены.
        var activeSessions = await _db.UserSessions
            .Where(entity => entity.UserId == user.Id && entity.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in activeSessions)
        {
            session.RevokedAt = now;
            session.RevocationReason = "password_reset";
        }

        await _db.SaveChangesAsync(cancellationToken);
        _loginAttempts.RegisterSuccess(normalizedEmail);
        _logger.LogInformation("Password reset completed for user {UserId}", user.Id);
    }
}

// -------------------------------------------------------------- e-mail confirm

public sealed class ConfirmEmailCommandHandler : ICommandHandler<ConfirmEmailCommand>
{
    private readonly IAppDbContext _db;
    private readonly IJwtTokenService _tokens;
    private readonly IClock _clock;
    private readonly IValidator<ConfirmEmailCommand> _validator;

    public ConfirmEmailCommandHandler(IAppDbContext db, IJwtTokenService tokens, IClock clock,
        IValidator<ConfirmEmailCommand> validator)
    {
        _db = db;
        _tokens = tokens;
        _clock = clock;
        _validator = validator;
    }

    public async Task HandleAsync(ConfirmEmailCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var now = _clock.UtcNow;
        var tokenHash = _tokens.HashRefreshToken(command.Token);

        var token = await _db.UserTokens
            .Where(entity => entity.UserId == command.UserId
                             && entity.Purpose == UserTokenPurpose.EmailConfirmation
                             && entity.TokenHash == tokenHash
                             && entity.UsedAt == null
                             && entity.ExpiresAt > now)
            .FirstOrDefaultAsync(cancellationToken);

        if (token is null)
            throw AppExceptions.Validation("Ссылка подтверждения недействительна или истекла.");

        var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == command.UserId, cancellationToken);
        if (user is null || user.Status == AccountStatus.Deleted)
            throw AppExceptions.Validation("Ссылка подтверждения недействительна или истекла.");

        token.UsedAt = now;
        user.EmailConfirmedAt ??= now;
        user.UpdatedAt = now;

        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class ResendConfirmationCommandHandler : ICommandHandler<ResendConfirmationCommand>
{
    private readonly IAppDbContext _db;
    private readonly IJwtTokenService _tokens;
    private readonly IClock _clock;
    private readonly IEmailSender _emailSender;
    private readonly IValidator<ResendConfirmationCommand> _validator;
    private readonly ILogger<ResendConfirmationCommandHandler> _logger;

    public ResendConfirmationCommandHandler(IAppDbContext db, IJwtTokenService tokens, IClock clock,
        IEmailSender emailSender, IValidator<ResendConfirmationCommand> validator,
        ILogger<ResendConfirmationCommandHandler> logger)
    {
        _db = db;
        _tokens = tokens;
        _clock = clock;
        _emailSender = emailSender;
        _validator = validator;
        _logger = logger;
    }

    public async Task HandleAsync(ResendConfirmationCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var normalizedEmail = EmailNormalizer.Normalize(command.Email);
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.NormalizedEmail == normalizedEmail, cancellationToken);

        if (user is null || user.Status == AccountStatus.Deleted || user.IsEmailConfirmed) return;

        await AuthSupport.SafeSendConfirmationAsync(_db, _tokens, _clock, _emailSender, _logger, user,
            cancellationToken);
    }
}

// -------------------------------------------------------------------- sessions

public sealed class RevokeSessionCommandHandler : ICommandHandler<RevokeSessionCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public RevokeSessionCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task HandleAsync(RevokeSessionCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;

        await _db.UserSessions
            .Where(entity => entity.Id == command.SessionId
                             && entity.UserId == userId
                             && entity.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(entity => entity.RevokedAt, now)
                .SetProperty(entity => entity.RevocationReason, "user_revoked"), cancellationToken);
    }
}
