using System.Net;
using System.Net.Mail;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroupGame.Infrastructure.Notifications;

/// <summary>Настройки реальной отправки писем (Production/Test).</summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string Provider { get; set; } = "Dev";
    public bool UseDevOutbox { get; set; } = true;
    public string From { get; set; } = string.Empty;
    public string DisplayName { get; set; } = "Group Game";
    public SmtpOptions Smtp { get; set; } = new();
}

public sealed class SmtpOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool EnableSsl { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 30;
}

/// <summary>
/// SMTP-транспорт для писем подтверждения email и сброса пароля.
/// Пароль SMTP берётся только из окружения, в репозиторий не попадает.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(string to, string subject, string body,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.From) || string.IsNullOrWhiteSpace(_options.Smtp.Host))
        {
            throw new InvalidOperationException(
                "Email:Provider=Smtp, но не заданы Email:From и Email:Smtp:Host.");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(_options.From, _options.DisplayName),
            Subject = subject,
            Body = body,
            IsBodyHtml = false,
        };
        message.To.Add(new MailAddress(to));

        using var client = new SmtpClient(_options.Smtp.Host, _options.Smtp.Port)
        {
            EnableSsl = _options.Smtp.EnableSsl,
            Timeout = Math.Clamp(_options.Smtp.TimeoutSeconds, 5, 120) * 1000,
        };
        if (!string.IsNullOrWhiteSpace(_options.Smtp.User))
        {
            client.Credentials = new NetworkCredential(_options.Smtp.User, _options.Smtp.Password);
        }

        await client.SendMailAsync(message, cancellationToken);
        _logger.LogInformation("SMTP: письмо «{Subject}» отправлено получателю {To}",
            subject, Mask(to));
    }

    private static string Mask(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 1) return "***";
        return $"{email[0]}***{email[at..]}";
    }
}
