using GroupGame.Domain.Entities;

namespace GroupGame.Application.Abstractions;

public sealed record AccessTokenResult(string Token, DateTimeOffset ExpiresAt, string Jti);

/// <summary>Password hashing backed by ASP.NET Core Identity's modern PBKDF2 implementation.</summary>
public interface IPasswordHasherService
{
    string Hash(string password);
    bool Verify(string passwordHash, string password);
    bool NeedsRehash(string passwordHash);
}

/// <summary>Issues short-lived JWT access tokens and opaque, hashed refresh tokens.</summary>
public interface IJwtTokenService
{
    AccessTokenResult CreateAccessToken(User user, IReadOnlyCollection<string> roles, Guid sessionId);

    /// <summary>Cryptographically strong opaque refresh token (returned to the client, never stored).</summary>
    string CreateRefreshToken();

    /// <summary>SHA-256 hash persisted in the database instead of the token itself.</summary>
    string HashRefreshToken(string refreshToken);

    TimeSpan RefreshTokenLifetime { get; }
    TimeSpan AccessTokenLifetime { get; }
}

/// <summary>Resolves user entitlements (subscription-based rights such as CREATE_GAME).</summary>
public interface IEntitlementService
{
    Task<bool> HasEntitlementAsync(Guid userId, string entitlementCode, CancellationToken cancellationToken = default);

    /// <summary>Throws <see cref="GroupGame.Application.Common.AppException"/> (403) when the right is missing.</summary>
    Task EnsureEntitlementAsync(Guid userId, string entitlementCode, CancellationToken cancellationToken = default);

    /// <summary>Counts one usage of a limited entitlement in the current subscription period.</summary>
    Task RegisterUsageAsync(Guid userId, string entitlementCode, CancellationToken cancellationToken = default);
}

/// <summary>Creates in-app notifications and schedules asynchronous push delivery.</summary>
public interface INotificationService
{
    Task NotifyAsync(Guid userId, Domain.Enums.NotificationType type, string title, string message,
        object? data = null, CancellationToken cancellationToken = default);

    Task NotifyManyAsync(IEnumerable<Guid> userIds, Domain.Enums.NotificationType type, string title,
        string message, object? data = null, CancellationToken cancellationToken = default);
}

/// <summary>Low-level push transport (Expo Notifications on the first stage, FCM/APNs later).</summary>
public interface IPushSender
{
    Task SendAsync(IReadOnlyCollection<string> pushTokens, string title, string body,
        IReadOnlyDictionary<string, string>? data = null, CancellationToken cancellationToken = default);
}
