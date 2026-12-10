using System.Reflection;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;

namespace GroupGame.Infrastructure.Notifications;

/// <summary>
/// Notification subsystem composition: in-app notification writer, Expo push transport, stub e-mail and
/// the Quartz dispatcher job with retries. Registered through assembly scanning, so Program.cs stays clean.
/// </summary>
public sealed class NotificationsModule : IDependencyModule
{
    public const string DispatcherJobName = "notification-push-dispatch";

    public const string DispatcherGroup = "notifications";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PushOptions>(configuration.GetSection(PushOptions.SectionName));
        services.Configure<NotificationOptions>(configuration.GetSection(NotificationOptions.SectionName));

        services.AddScoped<INotificationService, NotificationService>();

        services.AddHttpClient<IPushSender, ExpoPushSender>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        // Реальный SMTP включается через Email:Provider=Smtp и секреты окружения.
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        var emailOptions = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>()
                           ?? new EmailOptions();
        if (string.Equals(emailOptions.Provider, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IEmailSender, SmtpEmailSender>();
        }
        else if (emailOptions.UseDevOutbox)
        {
            services.AddScoped<IEmailSender, DevEmailSender>();
        }
        else
        {
            services.AddScoped<IEmailSender, LogEmailSender>();
        }

        RegisterDispatcher(services, configuration);
    }

    /// <summary>Adds the Quartz job + 30s trigger; the hosted service is registered by the first module that needs it.</summary>
    private static void RegisterDispatcher(IServiceCollection services, IConfiguration configuration)
    {
        // Integration tests and CLI tooling disable the scheduler and drive the processor directly
        // (same switch as Infrastructure/BackgroundJobs/BackgroundJobsModule).
        if (!configuration.GetValue("BackgroundJobs:Enabled", true))
        {
            return;
        }

        var options = configuration.GetSection(NotificationOptions.SectionName).Get<NotificationOptions>()
                      ?? new NotificationOptions();
        var intervalSeconds = Math.Clamp(options.DispatchIntervalSeconds, 5, 3600);

        services.AddQuartz(quartz =>
        {
            var jobKey = new JobKey(DispatcherJobName, DispatcherGroup);
            quartz.AddJob<NotificationDispatchJob>(configurator => configurator.WithIdentity(jobKey));
            quartz.AddTrigger(trigger => trigger
                .ForJob(jobKey)
                .WithIdentity($"{DispatcherJobName}-trigger", DispatcherGroup)
                .StartNow()
                .WithSimpleSchedule(schedule => schedule
                    .WithInterval(TimeSpan.FromSeconds(intervalSeconds))
                    .RepeatForever()));
        });

        // Quartz is shared with other feature modules; registering the hosted service twice would start
        // the same scheduler from two hosts, so only the first registration wins.
        if (!HasQuartzHostedService(services))
        {
            services.AddQuartzHostedService(hosted =>
            {
                hosted.WaitForJobsToComplete = false;
            });
        }
    }

    private static bool HasQuartzHostedService(IServiceCollection services) =>
        services.Any(descriptor => descriptor.ServiceType == typeof(IHostedService)
                                   && descriptor.ImplementationType is not null
                                   && descriptor.ImplementationType.Name == "QuartzHostedService");

    /// <summary>Diagnostics helper used by the admin settings screen (registered options snapshot).</summary>
    internal static PushOptions ResolvePushOptions(IServiceProvider provider) =>
        provider.GetRequiredService<IOptions<PushOptions>>().Value;
}
