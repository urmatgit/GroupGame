using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroupGame.Application.Features.Games;

/// <summary>
/// Feature composition module for games, participation, templates, attendance, ratings and the
/// background processors they rely on. Discovered automatically by the API's module scanner.
/// </summary>
public sealed class GamesModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<GameReadService>();
        services.AddScoped<CreateGameHandler>();
        services.AddScoped<UpdateGameHandler>();
        services.AddScoped<CancelGameHandler>();
        services.AddScoped<Features.Participation.ParticipationService>();
        services.AddScoped<Features.Templates.TemplateService>();
        services.AddScoped<Features.Templates.TemplateGenerationService>();
        services.AddScoped<Features.Attendance.AttendanceService>();
        services.AddScoped<Features.Ratings.RatingsService>();
        services.AddScoped<Features.Games.Jobs.GameLifecycleProcessor>();
        services.AddScoped<Features.Games.Jobs.RatingsWindowProcessor>();
        services.AddScoped<Features.Games.Jobs.GameReminderProcessor>();

        // The notification feature (backend-ops) owns the production implementation. This fallback keeps
        // the API working (in-app notifications are persisted) if that module is not loaded yet; whichever
        // registration comes later wins for the interface.
        services.TryAddScoped<INotificationService, FallbackNotificationService>();
    }
}

/// <summary>
/// Minimal persistence-backed INotificationService. The notifications feature replaces it with the full
/// implementation (preferences, push queue, retries); this fallback only guarantees no lost in-app records.
/// </summary>
public sealed class FallbackNotificationService : INotificationService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public FallbackNotificationService(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task NotifyAsync(Guid userId, NotificationType type, string title, string message,
        object? data = null, CancellationToken cancellationToken = default)
    {
        _db.Notifications.Add(Create(userId, type, title, message, data));
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task NotifyManyAsync(IEnumerable<Guid> userIds, NotificationType type, string title,
        string message, object? data = null, CancellationToken cancellationToken = default)
    {
        var recipients = userIds.Distinct().ToList();
        if (recipients.Count == 0) return;

        foreach (var userId in recipients)
        {
            _db.Notifications.Add(Create(userId, type, title, message, data));
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private Notification Create(Guid userId, NotificationType type, string title, string message, object? data) =>
        new()
        {
            UserId = userId,
            Type = type,
            Title = title,
            Message = message,
            CreatedAt = _clock.UtcNow,
            DataJson = data is null ? null : JsonSerializer.Serialize(data)
        };
}
