using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin;

/// <summary>Все игры платформы с фильтрами для модерации (ТЗ §18).</summary>
public sealed record GetAdminGamesQuery(int? Page, int? PageSize, GameStatus? Status, Guid? SportId,
    Guid? CityId, Guid? OrganizerId, Guid? VenueId, string? Search, DateTimeOffset? From, DateTimeOffset? To)
    : IQuery<PagedResult<AdminGameListItemDto>>;

/// <summary>Карточка игры для модерации: участники, история изменений, счётчик жалоб.</summary>
public sealed record GetAdminGameQuery(Guid GameId) : IQuery<AdminGameDetailDto>;

/// <summary>Все шаблоны повторяющихся игр (read-only для админ-панели).</summary>
public sealed record GetAdminGameTemplatesQuery(int? Page, int? PageSize, Guid? OrganizerId, Guid? SportId,
    TemplateStatus? Status, string? Search) : IQuery<PagedResult<AdminGameTemplateDto>>;

/// <summary>Подписки пользователей (админ-раздел «Подписки и тарифы»).</summary>
public sealed record GetAdminSubscriptionsQuery(int? Page, int? PageSize, SubscriptionStatus? Status,
    Guid? PlanId, Guid? UserId) : IQuery<PagedResult<AdminSubscriptionDto>>;

public sealed class GetAdminGamesQueryHandler
    : IQueryHandler<GetAdminGamesQuery, PagedResult<AdminGameListItemDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminGamesQueryHandler(IAppDbContext db) => _db = db;

    public async Task<PagedResult<AdminGameListItemDto>> HandleAsync(GetAdminGamesQuery query,
        CancellationToken cancellationToken)
    {
        var page = PageQuery.Of(query.Page, query.PageSize);
        var games = _db.Games.AsNoTracking();
        if (query.Status is { } status) games = games.Where(game => game.Status == status);
        if (query.SportId is { } sportId) games = games.Where(game => game.SportId == sportId);
        if (query.CityId is { } cityId) games = games.Where(game => game.CityId == cityId);
        if (query.OrganizerId is { } organizerId) games = games.Where(game => game.OrganizerId == organizerId);
        if (query.VenueId is { } venueId) games = games.Where(game => game.VenueId == venueId);
        if (query.From is { } from) games = games.Where(game => game.StartDateTimeUtc >= from);
        if (query.To is { } to) games = games.Where(game => game.StartDateTimeUtc <= to);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            games = games.Where(game => EF.Functions.ILike(game.Name, pattern)
                                        || (game.Venue != null && EF.Functions.ILike(game.Venue.Name, pattern))
                                        || (game.City != null && EF.Functions.ILike(game.City.Name, pattern)));
        }

        var total = await games.CountAsync(cancellationToken);
        var items = await games
            .OrderByDescending(game => game.StartDateTimeUtc)
            .ThenByDescending(game => game.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(game => new AdminGameListItemDto(game.Id, game.Name, game.SportId, game.Sport.Name,
                game.CityId, game.City == null ? null : game.City.Name, game.VenueId,
                game.Venue == null ? null : game.Venue.Name, game.OrganizerId,
                game.Organizer.FirstName + " " + game.Organizer.LastName, game.StartDateTimeUtc,
                game.EndDateTimeUtc, game.Status, game.Visibility, game.MaxPlayers,
                game.Participants.Where(participant => participant.Status == ParticipantStatus.Main).Sum(participant => 1 + participant.GuestCount),
                game.Participants.Count(participant => participant.Status == ParticipantStatus.Waitlist),
                game.PriceAmount, game.Currency, 0, game.CreatedAt))
            .ToListAsync(cancellationToken);

        var complaintCounts = await AdminGameReads.CountComplaintsByGameAsync(_db,
            items.Select(item => item.Id).ToArray(), cancellationToken);
        var result = items
            .Select(item => item with { ComplaintsCount = complaintCounts.GetValueOrDefault(item.Id) })
            .ToList();

        return PagedResult<AdminGameListItemDto>.Create(result, total, page);
    }
}

public sealed class GetAdminGameQueryHandler : IQueryHandler<GetAdminGameQuery, AdminGameDetailDto>
{
    private readonly IAppDbContext _db;

    public GetAdminGameQueryHandler(IAppDbContext db) => _db = db;

    public Task<AdminGameDetailDto> HandleAsync(GetAdminGameQuery query,
        CancellationToken cancellationToken) =>
        AdminGameReads.GetGameAsync(_db, query.GameId, cancellationToken);
}

public sealed class GetAdminGameTemplatesQueryHandler
    : IQueryHandler<GetAdminGameTemplatesQuery, PagedResult<AdminGameTemplateDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminGameTemplatesQueryHandler(IAppDbContext db) => _db = db;

    public async Task<PagedResult<AdminGameTemplateDto>> HandleAsync(GetAdminGameTemplatesQuery query,
        CancellationToken cancellationToken)
    {
        var page = PageQuery.Of(query.Page, query.PageSize);
        var templates = _db.GameTemplates.AsNoTracking();
        if (query.OrganizerId is { } organizerId)
            templates = templates.Where(template => template.OrganizerId == organizerId);
        if (query.SportId is { } sportId) templates = templates.Where(template => template.SportId == sportId);
        if (query.Status is { } status) templates = templates.Where(template => template.Status == status);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            templates = templates.Where(template => EF.Functions.ILike(template.Name, pattern));
        }

        var total = await templates.CountAsync(cancellationToken);
        var items = await templates
            .OrderByDescending(template => template.CreatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(template => new AdminGameTemplateDto(template.Id, template.Name, template.OrganizerId,
                template.Organizer.FirstName + " " + template.Organizer.LastName, template.SportId,
                template.Sport.Name, template.CityId, template.City == null ? null : template.City.Name,
                template.VenueId, template.Venue == null ? null : template.Venue.Name, template.Recurrence,
                template.DaysOfWeek, template.StartDate, template.EndDate, template.StartTimeLocal,
                template.DurationMinutes, template.TimeZoneId, template.MaxPlayers, template.PriceAmount,
                template.Currency, template.Status, template.Games.Count, template.GeneratedUntil,
                template.CreatedAt))
            .ToListAsync(cancellationToken);

        return PagedResult<AdminGameTemplateDto>.Create(items, total, page);
    }
}

public sealed class GetAdminSubscriptionsQueryHandler
    : IQueryHandler<GetAdminSubscriptionsQuery, PagedResult<AdminSubscriptionDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminSubscriptionsQueryHandler(IAppDbContext db) => _db = db;

    public async Task<PagedResult<AdminSubscriptionDto>> HandleAsync(GetAdminSubscriptionsQuery query,
        CancellationToken cancellationToken)
    {
        var page = PageQuery.Of(query.Page, query.PageSize);
        var subscriptions = _db.Subscriptions.AsNoTracking();
        if (query.Status is { } status) subscriptions = subscriptions.Where(item => item.Status == status);
        if (query.PlanId is { } planId) subscriptions = subscriptions.Where(item => item.PlanId == planId);
        if (query.UserId is { } userId) subscriptions = subscriptions.Where(item => item.UserId == userId);

        var total = await subscriptions.CountAsync(cancellationToken);
        var items = await subscriptions
            .OrderByDescending(item => item.CreatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(item => new AdminSubscriptionDto(item.Id, item.UserId,
                item.User.FirstName + " " + item.User.LastName, item.User.Email, item.PlanId,
                item.Plan.Name, item.Status, item.StartedAt, item.CurrentPeriodStart, item.CurrentPeriodEnd,
                item.CancelledAt, item.AutoRenew, item.Provider, item.ExternalId, item.CreatedAt, item.PaidAt, item.ConfirmedAt, item.ConfirmedByUserId))
            .ToListAsync(cancellationToken);

        return PagedResult<AdminSubscriptionDto>.Create(items, total, page);
    }
}

/// <summary>Разделяемые чтения игр для админ-команд (карточка после изменения) и счётчики жалоб.</summary>
internal static class AdminGameReads
{
    public static async Task<IReadOnlyDictionary<Guid, int>> CountComplaintsByGameAsync(IAppDbContext db,
        IReadOnlyCollection<Guid> gameIds, CancellationToken cancellationToken)
    {
        if (gameIds.Count == 0) return new Dictionary<Guid, int>();
        var rows = await db.Complaints.AsNoTracking()
            .Where(complaint => complaint.TargetGameId != null
                                && gameIds.Contains(complaint.TargetGameId.Value))
            .GroupBy(complaint => complaint.TargetGameId!.Value)
            .Select(group => new { GameId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.GameId, row => row.Count);
    }

    public static async Task<AdminGameDetailDto> GetGameAsync(IAppDbContext db, Guid id,
        CancellationToken cancellationToken)
    {
        var summary = await db.Games.AsNoTracking()
            .Where(game => game.Id == id)
            .Select(game => new AdminGameListItemDto(game.Id, game.Name, game.SportId, game.Sport.Name,
                game.CityId, game.City == null ? null : game.City.Name, game.VenueId,
                game.Venue == null ? null : game.Venue.Name, game.OrganizerId,
                game.Organizer.FirstName + " " + game.Organizer.LastName, game.StartDateTimeUtc,
                game.EndDateTimeUtc, game.Status, game.Visibility, game.MaxPlayers,
                game.Participants.Where(participant => participant.Status == ParticipantStatus.Main).Sum(participant => 1 + participant.GuestCount),
                game.Participants.Count(participant => participant.Status == ParticipantStatus.Waitlist),
                game.PriceAmount, game.Currency, 0, game.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw AppExceptions.NotFound("Игра не найдена.");

        var complaintsCount = (await CountComplaintsByGameAsync(db, new[] { id }, cancellationToken))
            .GetValueOrDefault(id);
        summary = summary with { ComplaintsCount = complaintsCount };

        var extra = await db.Games.AsNoTracking()
            .Where(game => game.Id == id)
            .Select(game => new
            {
                game.TimeZoneId,
                game.Description,
                game.Rules,
                game.CustomAddress,
                game.CancellationDeadlineHours,
                game.CancelledAt,
                game.CancelReason,
                game.CancelledByUserId,
                game.UpdatedAt
            })
            .FirstAsync(cancellationToken);

        var participants = await db.GameParticipants.AsNoTracking()
            .Where(participant => participant.GameId == id)
            .OrderBy(participant => participant.Status)
            .ThenBy(participant => participant.QueuePosition)
            .ThenBy(participant => participant.JoinedAt)
            .Select(participant => new AdminGameParticipantDto(participant.UserId,
                participant.User.FirstName + " " + participant.User.LastName, participant.User.PhotoUrl,
                participant.Status, participant.QueuePosition, participant.JoinedAt))
            .ToListAsync(cancellationToken);

        var history = await db.GameHistory.AsNoTracking()
            .Where(entry => entry.GameId == id)
            .OrderByDescending(entry => entry.CreatedAt)
            .Take(100)
            .Select(entry => new AdminGameHistoryDto(entry.Id, entry.ChangeType, entry.Description,
                entry.ChangedByUserId, entry.CreatedAt))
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
}
