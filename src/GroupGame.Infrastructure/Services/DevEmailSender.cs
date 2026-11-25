using System.Collections.Concurrent;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace GroupGame.Infrastructure.Services;

/// <summary>One captured development e-mail (never sent over the network).</summary>
public sealed record SentEmail(string To, string Subject, string Body, DateTimeOffset SentAt);

/// <summary>
/// Development e-mail stub (IEmailSender). It never talks to an SMTP server: the message is logged
/// (without its body, so tokens never reach the log files — ТЗ §22) and kept in an in-memory outbox
/// that developers and integration tests can inspect.
/// </summary>
public sealed class DevEmailSender : IEmailSender
{
    private const int MaxOutboxItems = 200;
    private static readonly ConcurrentQueue<SentEmail> Outbox = new();

    private readonly IClock _clock;
    private readonly ILogger<DevEmailSender> _logger;

    public DevEmailSender(IClock clock, ILogger<DevEmailSender> logger)
    {
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Messages captured since the process started (newest last).</summary>
    public static IReadOnlyList<SentEmail> Sent => Outbox.ToArray();

    public static SentEmail? LastTo(string email) =>
        Outbox.LastOrDefault(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase));

    public static void Clear()
    {
        while (Outbox.TryDequeue(out _))
        {
        }
    }

    public Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Outbox.Enqueue(new SentEmail(to, subject, body, _clock.UtcNow));
        while (Outbox.Count > MaxOutboxItems && Outbox.TryDequeue(out _))
        {
        }

        // Body intentionally omitted: it contains one-time confirmation/reset tokens.
        _logger.LogInformation("DevEmailSender: письмо для {To} «{Subject}» перехвачено (stub, не отправлено)",
            Mask(to), subject);

        return Task.CompletedTask;
    }

    private static string Mask(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 1) return "***";
        return $"{email[0]}***{email[at..]}";
    }
}
