using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Quartz;

namespace GroupGame.Infrastructure.BackgroundJobs;

/// <summary>
/// Registers the Quartz scheduler with the platform's recurring jobs. Can be disabled with
/// <c>BackgroundJobs:Enabled=false</c> (integration tests do exactly that: they call the processors directly).
/// Every job is idempotent, so a missed fire only delays work, it never duplicates it.
/// </summary>
public sealed class BackgroundJobsModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.GetValue("BackgroundJobs:Enabled", true))
        {
            return;
        }

        services.AddQuartz(quartz =>
        {
            quartz.ScheduleJob<TemplateGenerationJob>(trigger => trigger
                .WithIdentity("job-template-generation-trigger")
                .WithCronSchedule("0 0 * * * ?", schedule =>
                    schedule.WithMisfireHandlingInstructionDoNothing())
                .StartNow());

            quartz.ScheduleJob<GameLifecycleJob>(trigger => trigger
                .WithIdentity("job-game-lifecycle-trigger")
                .WithCronSchedule("0 0/5 * * * ?", schedule =>
                    schedule.WithMisfireHandlingInstructionDoNothing())
                .StartNow());

            quartz.ScheduleJob<RatingsWindowJob>(trigger => trigger
                .WithIdentity("job-ratings-window-trigger")
                .WithCronSchedule("0 2/10 * * * ?", schedule =>
                    schedule.WithMisfireHandlingInstructionDoNothing())
                .StartNow());

            quartz.ScheduleJob<GameReminderJob>(trigger => trigger
                .WithIdentity("job-game-reminders-trigger")
                .WithCronSchedule("0 4/10 * * * ?", schedule =>
                    schedule.WithMisfireHandlingInstructionDoNothing())
                .StartNow());
        });

        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);
    }
}
