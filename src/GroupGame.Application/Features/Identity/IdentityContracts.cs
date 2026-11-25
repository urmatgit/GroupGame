using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Identity;

/// <summary>Client/device metadata captured by the API endpoint (never trusted for authorization).</summary>
public sealed record RequestContext(string? DeviceName = null, string? IpAddress = null, string? UserAgent = null);

public sealed record RegisterRequest(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    Guid? CityId = null,
    string? PreferredLanguage = null);

public sealed record LoginRequest(string Email, string Password, string? DeviceName = null);

public sealed record RefreshRequest(string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);

public sealed record ConfirmEmailRequest(Guid UserId, string Token);

public sealed record ResendConfirmationRequest(string Email);

/// <summary>Compact user summary returned inside <see cref="AuthResponse"/>.</summary>
public sealed record AuthUserDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string? PhotoUrl,
    Guid? CityId,
    string? CityName,
    AccountStatus AccountStatus,
    IReadOnlyList<string> Roles,
    string PreferredLanguage,
    bool EmailConfirmed,
    DateTimeOffset CreatedAt,
    double AttendanceRate,
    int NoShowCount,
    int GamesPlayed);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    AuthUserDto User);

public sealed record SessionDto(
    Guid Id,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastUsedAt,
    DateTimeOffset ExpiresAt,
    string? DeviceName,
    string? IpAddress,
    string? UserAgent,
    bool IsActive,
    DateTimeOffset? RevokedAt);
