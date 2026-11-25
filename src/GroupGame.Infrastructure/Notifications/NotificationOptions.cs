namespace GroupGame.Infrastructure.Notifications;

/// <summary>
/// Expo Push API configuration (Раздел «Push» в appsettings). When no access token is configured the
/// transport is a no-op: local development keeps in-app notifications working without external calls.
/// </summary>
public sealed class PushOptions
{
    public const string SectionName = "Push";

    public string? ExpoAccessToken { get; set; }

    public string ExpoEndpoint { get; set; } = "https://exp.host/--/api/v2/push/send";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ExpoAccessToken);
}

/// <summary>Delivery policy for asynchronous push (Раздел «Notifications» в appsettings).</summary>
public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";

    /// <summary>Maximum delivery attempts per notification before it is parked (ТЗ §16: повторные попытки).</summary>
    public int MaxPushAttempts { get; set; } = 5;

    /// <summary>How often the dispatcher looks for due notifications.</summary>
    public int DispatchIntervalSeconds { get; set; } = 30;

    /// <summary>Maximum notifications handled by one dispatcher run.</summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>Exponential backoff (minutes) indexed by attempt number; the last value repeats.</summary>
    public int[] BackoffMinutes { get; set; } = { 2, 5, 15, 60, 240 };
}
