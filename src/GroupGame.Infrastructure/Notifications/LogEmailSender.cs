using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace GroupGame.Infrastructure.Notifications;

/// <summary>
/// Development e-mail transport: logs the message instead of calling an SMTP provider.
/// The real provider can replace this registration without touching any feature code.
/// </summary>
public sealed class LogEmailSender : IEmailSender
{
    private readonly ILogger<LogEmailSender> _logger;

    public LogEmailSender(ILogger<LogEmailSender> logger) => _logger = logger;

    public Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("E-mail (stub) получателю {To}: {Subject}. Длина тела: {Length}",
            to, subject, body?.Length ?? 0);
        return Task.CompletedTask;
    }
}
