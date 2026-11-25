using GroupGame.Application.Features.Games.Jobs;
using GroupGame.Application.Features.Templates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;

namespace GroupGame.Infrastructure.BackgroundJobs;

/// <summary>Base class for Quartz jobs: creates a DI scope and delegates to a scoped processor.</summary>
public abstract class ScopedJob : IJob
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger _logger;

    protected ScopedJob(IServiceScopeFactory scopeFactory, ILogger logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected abstract Task ExecuteInScopeAsync(IServiceProvider services, CancellationToken cancellationToken);

    public async Task Execute(IJobExecutionContext context)
    {
        using var scope = _scopeFactory.CreateScope();
        try
        {
            await ExecuteInScopeAsync(scope.ServiceProvider, context.CancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Scheduler shutdown must not be reported as a job failure.
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Background job {Job} failed", GetType().Name);
        }
    }
}

/// <summary>Hourly: expands every active recurring template into concrete games (idempotent).</summary>
public sealed class TemplateGenerationJob : ScopedJob
{
    public TemplateGenerationJob(IServiceScopeFactory scopeFactory, ILogger<TemplateGenerationJob> logger)
        : base(scopeFactory, logger)
    {
    }

    protected override async Task ExecuteInScopeAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var processor = services.GetRequiredService<TemplateGenerationService>();
        var created = await processor.GenerateAllAsync(cancellationToken);
        if (created > 0)
        {
            services.GetRequiredService<ILogger<TemplateGenerationJob>>()
                .LogInformation("Template generation created {Count} game instances", created);
        }
    }
}

/// <summary>Every 5 minutes: Open/Full → InProgress → Completed according to the game times.</summary>
public sealed class GameLifecycleJob : ScopedJob
{
    public GameLifecycleJob(IServiceScopeFactory scopeFactory, ILogger<GameLifecycleJob> logger)
        : base(scopeFactory, logger)
    {
    }

    protected override async Task ExecuteInScopeAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var processor = services.GetRequiredService<GameLifecycleProcessor>();
        var changed = await processor.ProcessAsync(cancellationToken);
        if (changed > 0)
        {
            services.GetRequiredService<ILogger<GameLifecycleJob>>()
                .LogInformation("Game lifecycle moved {Count} games", changed);
        }
    }
}

/// <summary>Every 10 minutes: opens the rating window and notifies participants once.</summary>
public sealed class RatingsWindowJob : ScopedJob
{
    public RatingsWindowJob(IServiceScopeFactory scopeFactory, ILogger<RatingsWindowJob> logger)
        : base(scopeFactory, logger)
    {
    }

    protected override async Task ExecuteInScopeAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var processor = services.GetRequiredService<RatingsWindowProcessor>();
        var processed = await processor.OpenWindowsAsync(cancellationToken);
        if (processed > 0)
        {
            services.GetRequiredService<ILogger<RatingsWindowJob>>()
                .LogInformation("Ratings window opened for {Count} games", processed);
        }
    }
}

/// <summary>Every 10 minutes: 24h/3h reminders to main-list participants (never sent twice).</summary>
public sealed class GameReminderJob : ScopedJob
{
    public GameReminderJob(IServiceScopeFactory scopeFactory, ILogger<GameReminderJob> logger)
        : base(scopeFactory, logger)
    {
    }

    protected override async Task ExecuteInScopeAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var processor = services.GetRequiredService<GameReminderProcessor>();
        var sent = await processor.SendRemindersAsync(cancellationToken);
        if (sent > 0)
        {
            services.GetRequiredService<ILogger<GameReminderJob>>()
                .LogInformation("Sent {Count} game reminders", sent);
        }
    }
}
