using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace GroupGame.Application.Features.Identity;

public enum LoginAttemptResult
{
    Allowed,
    LockedOut
}

/// <summary>
/// In-memory brute-force protection for the login endpoint (ТЗ §22). After
/// <see cref="MaxFailures"/> failed attempts inside <see cref="FailureWindow"/> the e-mail is locked
/// for <see cref="LockoutDuration"/>. The counter is keyed by the normalised e-mail, so an attacker
/// cannot walk through accounts by rotating IPs; the auth rate limiter covers the IP dimension.
/// </summary>
/// <remarks>
/// Deliberately cache-based for the MVP: a multi-instance deployment must move this to Redis
/// (documented as a known limitation). Lockout state never leaks whether the account exists.
/// </remarks>
public sealed class LoginAttemptTracker
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private readonly IMemoryCache _cache;
    private readonly IClock _clock;

    public LoginAttemptTracker(IMemoryCache cache, IClock clock)
    {
        _cache = cache;
        _clock = clock;
    }

    private static string CacheKey(string normalizedEmail) => $"identity:login-attempts:{normalizedEmail}";

    public bool IsLockedOut(string normalizedEmail)
    {
        if (string.IsNullOrWhiteSpace(normalizedEmail)) return false;
        var state = _cache.Get<AttemptState>(CacheKey(normalizedEmail));
        return state is not null && state.LockedUntil is not null && state.LockedUntil > _clock.UtcNow;
    }

    /// <summary>Registers a failed attempt and returns <c>true</c> when the account just got locked.</summary>
    public bool RegisterFailure(string normalizedEmail)
    {
        if (string.IsNullOrWhiteSpace(normalizedEmail)) return false;

        var now = _clock.UtcNow;
        var key = CacheKey(normalizedEmail);
        var state = _cache.Get<AttemptState>(key);

        if (state is null || state.FirstFailureAt + FailureWindow <= now)
        {
            state = new AttemptState(0, now, null);
        }

        var failures = state.Failures + 1;
        DateTimeOffset? lockedUntil = failures >= MaxFailures ? now + LockoutDuration : null;

        _cache.Set(key, new AttemptState(failures, state.FirstFailureAt, lockedUntil),
            lockedUntil is null ? FailureWindow : LockoutDuration);

        return lockedUntil is not null;
    }

    public void RegisterSuccess(string normalizedEmail)
    {
        if (string.IsNullOrWhiteSpace(normalizedEmail)) return;
        _cache.Remove(CacheKey(normalizedEmail));
    }

    private sealed record AttemptState(int Failures, DateTimeOffset FirstFailureAt, DateTimeOffset? LockedUntil);
}
