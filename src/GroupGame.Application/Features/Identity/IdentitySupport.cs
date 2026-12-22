using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Users;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroupGame.Application.Features.Identity;

/// <summary>HTTP-метаданные текущего запроса (IP/User-Agent) для журнала сессий.</summary>
public interface IRequestMetadataAccessor
{
    string? IpAddress { get; }
    string? UserAgent { get; }
}

/// <summary>Читает метаданные из <see cref="HttpContext"/> — обработчики остаются transport-agnostic.</summary>
public sealed class HttpRequestMetadataAccessor : IRequestMetadataAccessor
{
    private readonly IHttpContextAccessor _accessor;

    public HttpRequestMetadataAccessor(IHttpContextAccessor accessor) => _accessor = accessor;

    public string? IpAddress => _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent
    {
        get
        {
            var userAgent = _accessor.HttpContext?.Request.Headers.UserAgent.ToString();
            return string.IsNullOrWhiteSpace(userAgent) ? null : userAgent;
        }
    }
}

/// <summary>
/// Общие хелперы аутентификации: выдача пары токенов, одноразовые e-mail токены, загрузка пользователя.
/// Используются несколькими командами/запросами Identity.
/// </summary>
internal static class AuthSupport
{
    public static readonly TimeSpan PasswordResetTokenTtl = TimeSpan.FromHours(1);
    public static readonly TimeSpan EmailConfirmationTokenTtl = TimeSpan.FromHours(24);

    public static RequestContext BuildContext(string? deviceName, IRequestMetadataAccessor metadata) =>
        new(deviceName, metadata.IpAddress, metadata.UserAgent);

    public static async Task<(AuthResponse Response, UserSession Session)> IssueTokensAsync(IAppDbContext db,
        IJwtTokenService tokens, IClock clock, User user, IReadOnlyList<string> roles, RequestContext context,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var refreshToken = tokens.CreateRefreshToken();
        var attendance = await db.GetAttendanceSummaryAsync(user.Id, cancellationToken);

        var session = new UserSession
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            RefreshTokenHash = tokens.HashRefreshToken(refreshToken),
            RefreshTokenExpiresAt = now.Add(tokens.RefreshTokenLifetime),
            CreatedAt = now,
            LastUsedAt = now,
            DeviceName = Trim(context.DeviceName, 200),
            IpAddress = Trim(context.IpAddress, 64),
            UserAgent = Trim(context.UserAgent, 512)
        };

        // Access token is bound to the concrete session so logout/revoke/block can invalidate it.
        var access = tokens.CreateAccessToken(user, roles, session.Id);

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
            user.IsPhoneConfirmed,
            user.Reliability,
            user.CreatedAt,
            attendance.AttendanceRate,
            attendance.NoShow,
            attendance.Played);

        var response = new AuthResponse(access.Token, refreshToken,
            (int)tokens.AccessTokenLifetime.TotalSeconds, dto);

        return (response, session);
    }

    public static async Task<User> LoadAuthUserAsync(IAppDbContext db, Guid userId,
        CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Include(user => user.City)
            .FirstOrDefaultAsync(user => user.Id == userId, cancellationToken)
        ?? throw AppExceptions.Unauthorized("Пользователь не найден. Выполните вход заново.");

    public static async Task<IReadOnlyList<string>> LoadRolesAsync(IAppDbContext db, Guid userId,
        CancellationToken cancellationToken) =>
        await db.UserRoles.AsNoTracking()
            .Where(link => link.UserId == userId)
            .Select(link => link.Role.Name)
            .ToListAsync(cancellationToken);

    /// <summary>Создаёт одноразовый токен (хранится хешем), инвалидируя предыдущие неиспользованные.</summary>
    public static async Task<string> CreateOneTimeTokenAsync(IAppDbContext db, IJwtTokenService tokens, IClock clock,
        Guid userId, UserTokenPurpose purpose, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var rawToken = tokens.CreateRefreshToken();
        var hash = tokens.HashRefreshToken(rawToken);

        var previous = await db.UserTokens
            .Where(token => token.UserId == userId && token.Purpose == purpose && token.UsedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in previous) token.UsedAt = now;

        db.UserTokens.Add(new UserToken
        {
            UserId = userId,
            Purpose = purpose,
            TokenHash = hash,
            ExpiresAt = now.Add(ttl),
            CreatedAt = now
        });

        await db.SaveChangesAsync(cancellationToken);
        return rawToken;
    }

    public static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    /// <summary>Создаёт токен подтверждения и отправляет письмо; сбой почты не ломает регистрацию.</summary>
    public static async Task SafeSendConfirmationAsync(IAppDbContext db, IJwtTokenService tokens, IClock clock,
        IEmailSender emailSender, ILogger logger, User user, CancellationToken cancellationToken)
    {
        if (user.IsEmailConfirmed) return;

        try
        {
            var token = await CreateOneTimeTokenAsync(db, tokens, clock, user.Id,
                UserTokenPurpose.EmailConfirmation, EmailConfirmationTokenTtl, cancellationToken);

            await SafeSendAsync(emailSender, logger, user.Email, "Подтверждение email Group Game",
                $"Здравствуйте, {user.DisplayName}!{Environment.NewLine}" +
                $"Подтвердите адрес электронной почты. Ваш идентификатор: {user.Id}{Environment.NewLine}" +
                $"Код подтверждения: {token}{Environment.NewLine}" +
                $"Код действует {EmailConfirmationTokenTtl.TotalHours:0} ч.",
                cancellationToken);
        }
        catch (Exception exception)
        {
            // Сбой почтового провайдера не должен блокировать регистрацию.
            logger.LogWarning(exception, "Не удалось отправить письмо подтверждения для {UserId}", user.Id);
        }
    }

    public static async Task SafeSendAsync(IEmailSender emailSender, ILogger logger, string to, string subject,
        string body, CancellationToken cancellationToken)
    {
        try
        {
            await emailSender.SendAsync(to, subject, body, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Не удалось отправить письмо {Subject}", subject);
        }
    }

    public static AppException InvalidCredentials() =>
        new(ErrorCodes.Unauthorized, "Неверный email или пароль.", StatusCodes.Status401Unauthorized);
}
