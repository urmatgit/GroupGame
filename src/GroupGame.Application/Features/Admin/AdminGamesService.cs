using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>
/// Admin games section (ТЗ §18): cross-organizer game list with filters, moderation card and
/// moderator cancellation with AuditLog + participant notifications. Templates and subscriptions stay
/// read-only here — their lifecycle is owned by the organizer/billing features.
/// </summary>
public sealed class AdminGamesService
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;
    private readonly INotificationService _notifications;
    private readonly IUnitOfWork _unitOfWork;

    public AdminGamesService(IAppDbContext db, ICurrentUser currentUser, IClock clock, IAuditLogger audit,
        INotificationService notifications, IUnitOfWork unitOfWork)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _audit = audit;
        _notifications = notifications;
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedResult<AdminGameListItemDto>> GetGamesAsync(PageQuery page, GameStatus? status,
        Guid? sportId, Guid? cityId, Guid? organizerId, Guid? venueId, string? search, DateTimeOffset? from,
        DateTimeOffset? to, CancellationToken cancellationToken = default)
    {
        var query = _db.Games.AsNoTracking();
        if (status is not null) query = query.Where(g => g.Status == status);
        if (sportId is not null) query = query.Where(g => g.SportId == sportId);
        if (cityId is not null) query = query.Where(g => g.CityId == cityId);
        if (organizerId is not null) query = query.Where(g => g.OrganizerId == organizerId);
        if (venueId is not null) query = query.Where(g => g.VenueId == venueId);
        if (from is not null) query = query.Where(g => g.StartDateTimeUtc >= from);
        if (to is not null) query = query.Where(g => g.StartDateTimeUtc <= to);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var lowered = search.Trim().ToLowerInvariant();
            query = query.Where(g => EF.Functions.ILike(g.Name, $"%{lowered}%")
                                     || (g.Venue != null && EF.Functions.ILike(g.Venue.Name, $"%{lowered}%"))
                                     || (g.City != null && EF.Functions.ILike(g.City.Name, $"%{lowered}%")));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(g => g.StartDateTimeUtc)
            .ThenByDescending(g => g.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(g => new AdminGameListItemDto(g.Id, g.Name, g.SportId, g.Sport.Name, g.CityId,
                g.City == null ? null : g.City.Name, g.VenueId, g.Venue == null ? null : g.Venue.Name,
                g.OrganizerId, g.Organizer.FirstName + " " + g.Organizer.LastName, g.StartDateTimeUtc,
                g.EndDateTimeUtc, g.Status, g.Visibility, g.MaxPlayers,
                g.Participants.Count(p => p.Status == ParticipantStatus.Main),
                g.Participants.Count(p => p.Status == ParticipantStatus.Waitlist),
                g.PriceAmount, g.Currency, 0, g.CreatedAt))
            .ToListAsync(cancellationToken);

        var complaintCounts = await CountComplaintsByGameAsync(items.Select(i => i.Id).ToArray(),
            cancellationToken);
        var result = items
            .Select(item => item with { ComplaintsCount = complaintCounts.GetValueOrDefault(item.Id) })
            .ToList();

        return PagedResult<AdminGameListItemDto>.Create(result, total, page);
    }

    private async Task<IReadOnlyDictionary<Guid, int>> CountComplaintsByGameAsync(IReadOnlyCollection<Guid> gameIds,
        CancellationToken cancellationToken)
    {
        if (gameIds.Count == 0) return new Dictionary<Guid, int>();
        var rows = await _db.Complaints.AsNoTracking()
            .Where(c => c.TargetGameId != null && gameIds.Contains(c.TargetGameId.Value))
            .GroupBy(c => c.TargetGameId!.Value)
            .Select(group => new { GameId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.GameId, row => row.Count);
    }

    public async Task<AdminGameDetailDto> GetGameAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var summary = await _db.Games.AsNoTracking()
            .Where(g => g.Id == id)
            .Select(g => new AdminGameListItemDto(g.Id, g.Name, g.SportId, g.Sport.Name, g.CityId,
                g.City == null ? null : g.City.Name, g.VenueId, g.Venue == null ? null : g.Venue.Name,
                g.OrganizerId, g.Organizer.FirstName + " " + g.Organizer.LastName, g.StartDateTimeUtc,
                g.EndDateTimeUtc, g.Status, g.Visibility, g.MaxPlayers,
                g.Participants.Count(p => p.Status == ParticipantStatus.Main),
                g.Participants.Count(p => p.Status == ParticipantStatus.Waitlist),
                g.PriceAmount, g.Currency, 0, g.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw AppExceptions.NotFound("Игра не найдена.");

        var complaintsCount = (await CountComplaintsByGameAsync(new[] { id }, cancellationToken))
            .GetValueOrDefault(id);
        summary = summary with { ComplaintsCount = complaintsCount };

        var extra = await _db.Games.AsNoTracking()
            .Where(g => g.Id == id)
            .Select(g => new
            {
                g.TimeZoneId,
                g.Description,
                g.Rules,
                g.CustomAddress,
                g.CancellationDeadlineHours,
                g.CancelledAt,
                g.CancelReason,
                g.CancelledByUserId,
                g.UpdatedAt
            })
            .FirstAsync(cancellationToken);

        var participants = await _db.GameParticipants.AsNoTracking()
            .Where(p => p.GameId == id)
            .OrderBy(p => p.Status).ThenBy(p => p.QueuePosition).ThenBy(p => p.JoinedAt)
            .Select(p => new AdminGameParticipantDto(p.UserId,
                p.User.FirstName + " " + p.User.LastName, p.User.PhotoUrl, p.Status, p.QueuePosition,
                p.JoinedAt))
            .ToListAsync(cancellationToken);

        var history = await _db.GameHistory.AsNoTracking()
            .Where(h => h.GameId == id)
            .OrderByDescending(h => h.CreatedAt)
            .Take(100)
            .Select(h => new AdminGameHistoryDto(h.Id, h.ChangeType, h.Description, h.ChangedByUserId,
                h.CreatedAt))
            .ToListAsync(cancellationToken);

        return new AdminGameDetailDto(summary.Id, summary.Name, summary.SportId, summary.SportName,
            summary.CityId, summary.CityName, summary.VenueId, summary.VenueName, summary.OrganizerId,
            summary.OrganizerDisplayName, summary.StartDateTimeUtc, summary.EndDateTimeUtc, extra.TimeZoneId,
            (int)Math.Round((summary.EndDateTimeUtc - summary.StartDateTimeUtc).TotalMinutes),
            summary.MaxPlayers, summary.OccupiedPlaces, summary.WaitlistCount, summary.PriceAmount,
            summary.Currency, summary.Status, summary.Visibility, extra.Description, extra.Rules,
            extra.CustomAddress, extra.CancellationDeadlineHours, extra.CancelledAt, extra.CancelReason,
            extra.CancelledByUserId, summary.ComplaintsCount, summary.CreatedAt, extra.UpdatedAt,
            participants, history);
    }

    /// <summary>Moderator cancellation: status/audit/history/notifications are applied atomically.</summary>
    public async Task<AdminGameDetailDto> CancelGameAsync(Guid id, AdminCancelGameRequest request,
        CancellationToken cancellationToken = default)
    {
        var reason = (request.Reason ?? string.Empty).Trim();
        if (reason.Length < 3)
        {
            throw AppExceptions.Validation("Укажите причину отмены (минимум 3 символа).");
        }

        if (reason.Length > 500) reason = reason[..500];

        var actorId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;

        var game = await _db.Games.FirstOrDefaultAsync(g => g.Id == id, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");

        if (game.Status == GameStatus.Cancelled)
        {
            throw AppExceptions.Conflict("Игра уже отменена.");
        }

        if (game.Status == GameStatus.Completed)
        {
            throw AppExceptions.Conflict("Нельзя отменить завершённую игру.");
        }

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            game.Status = GameStatus.Cancelled;
            game.CancelledAt = now;
            game.CancelReason = reason;
            game.CancelledByUserId = actorId;
            game.UpdatedAt = now;

            _db.GameHistory.Add(new GameHistory
            {
                GameId = game.Id,
                ChangeType = GameChangeType.Cancelled,
                Description = $"Игра отменена модератором: {reason}",
                ChangedByUserId = actorId,
                CreatedAt = now
            });

            var recipients = await _db.GameParticipants.AsNoTracking()
                .Where(p => p.GameId == game.Id
                            && (p.Status == ParticipantStatus.Main || p.Status == ParticipantStatus.Waitlist))
                .Select(p => p.UserId)
                .Distinct()
                .ToListAsync(cancellationToken);
            if (!recipients.Contains(game.OrganizerId)) recipients.Add(game.OrganizerId);

            await _notifications.NotifyManyAsync(recipients, NotificationType.GameCancelled,
                "Игра отменена", $"Игра «{game.Name}» отменена модератором. {reason}",
                new { gameId = game.Id }, cancellationToken);

            await _audit.LogAsync("game.cancel", "Game", game.Id,
                JsonSerializer.Serialize(new { reason, participants = recipients.Count }, AuditJson),
                cancellationToken);

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        return await GetGameAsync(id, cancellationToken);
    }

    // ---------------------------------------------------------------- templates

    public async Task<PagedResult<AdminGameTemplateDto>> GetTemplatesAsync(PageQuery page, Guid? organizerId,
        Guid? sportId, TemplateStatus? status, string? search, CancellationToken cancellationToken = default)
    {
        var query = _db.GameTemplates.AsNoTracking();
        if (organizerId is not null) query = query.Where(t => t.OrganizerId == organizerId);
        if (sportId is not null) query = query.Where(t => t.SportId == sportId);
        if (status is not null) query = query.Where(t => t.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var lowered = search.Trim().ToLowerInvariant();
            query = query.Where(t => EF.Functions.ILike(t.Name, $"%{lowered}%"));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(t => new AdminGameTemplateDto(t.Id, t.Name, t.OrganizerId,
                t.Organizer.FirstName + " " + t.Organizer.LastName, t.SportId, t.Sport.Name, t.CityId,
                t.City == null ? null : t.City.Name, t.VenueId, t.Venue == null ? null : t.Venue.Name,
                t.Recurrence, t.DaysOfWeek, t.StartDate, t.EndDate, t.StartTimeLocal, t.DurationMinutes,
                t.TimeZoneId, t.MaxPlayers, t.PriceAmount, t.Currency, t.Status, t.Games.Count,
                t.GeneratedUntil, t.CreatedAt))
            .ToListAsync(cancellationToken);

        return PagedResult<AdminGameTemplateDto>.Create(items, total, page);
    }

    // ---------------------------------------------------------------- subscriptions

    public async Task<PagedResult<AdminSubscriptionDto>> GetSubscriptionsAsync(PageQuery page,
        SubscriptionStatus? status, Guid? planId, Guid? userId, CancellationToken cancellationToken = default)
    {
        var query = _db.Subscriptions.AsNoTracking();
        if (status is not null) query = query.Where(s => s.Status == status);
        if (planId is not null) query = query.Where(s => s.PlanId == planId);
        if (userId is not null) query = query.Where(s => s.UserId == userId);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(s => s.CreatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(s => new AdminSubscriptionDto(s.Id, s.UserId,
                s.User.FirstName + " " + s.User.LastName, s.User.Email, s.PlanId, s.Plan.Name, s.Status,
                s.StartedAt, s.CurrentPeriodStart, s.CurrentPeriodEnd, s.CancelledAt, s.AutoRenew,
                s.Provider, s.ExternalId, s.CreatedAt))
            .ToListAsync(cancellationToken);

        return PagedResult<AdminSubscriptionDto>.Create(items, total, page);
    }
}
