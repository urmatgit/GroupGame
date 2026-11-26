using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Games;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Templates;

/// <summary>Шаблоны организатора (staff видит все) с фильтром по статусу и пагинацией.</summary>
public sealed record GetGameTemplatesQuery(int? Page, int? PageSize, TemplateStatus? Status)
    : IQuery<PagedResult<GameTemplateDto>>;

/// <summary>Шаблон по идентификатору (владелец или staff).</summary>
public sealed record GetGameTemplateQuery(Guid TemplateId) : IQuery<GameTemplateDto>;

/// <summary>Сгенерированные экземпляры шаблона.</summary>
public sealed record GetTemplateGamesQuery(Guid TemplateId, int? Page, int? PageSize)
    : IQuery<PagedResult<GameDto>>;

public sealed class GetGameTemplatesQueryHandler
    : IQueryHandler<GetGameTemplatesQuery, PagedResult<GameTemplateDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public GetGameTemplatesQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<PagedResult<GameTemplateDto>> HandleAsync(GetGameTemplatesQuery query,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        var isStaff = _currentUser.IsInRole(SystemRoles.Administrator) ||
                      _currentUser.IsInRole(SystemRoles.Moderator);
        if (userId is null) throw AppExceptions.Unauthorized();

        var paging = PageQuery.Of(query.Page, query.PageSize);
        var source = _db.GameTemplates.AsNoTracking()
            .Include(template => template.Sport)
            .Include(template => template.Venue)
            .Include(template => template.City)
            .Include(template => template.Level)
            .AsQueryable();

        if (!isStaff) source = source.Where(template => template.OrganizerId == userId.Value);
        if (query.Status is { } filter) source = source.Where(template => template.Status == filter);

        var total = await source.CountAsync(cancellationToken);
        var templates = await source
            .OrderByDescending(template => template.CreatedAt)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        var items = new List<GameTemplateDto>(templates.Count);
        foreach (var template in templates)
        {
            items.Add(await TemplateSupport.MapAsync(_db, _clock, template, cancellationToken));
        }

        return PagedResult<GameTemplateDto>.Create(items, total, paging);
    }
}

public sealed class GetGameTemplateQueryHandler : IQueryHandler<GetGameTemplateQuery, GameTemplateDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public GetGameTemplateQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<GameTemplateDto> HandleAsync(GetGameTemplateQuery query,
        CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.AsNoTracking()
                           .Include(entity => entity.Sport)
                           .Include(entity => entity.Venue)
                           .Include(entity => entity.City)
                           .Include(entity => entity.Level)
                           .FirstOrDefaultAsync(entity => entity.Id == query.TemplateId, cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");

        TemplateSupport.EnsureOwnerOrStaff(template, _currentUser);
        return await TemplateSupport.MapAsync(_db, _clock, template, cancellationToken);
    }
}

public sealed class GetTemplateGamesQueryHandler : IQueryHandler<GetTemplateGamesQuery, PagedResult<GameDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public GetTemplateGamesQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<PagedResult<GameDto>> HandleAsync(GetTemplateGamesQuery query,
        CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.AsNoTracking()
                           .FirstOrDefaultAsync(entity => entity.Id == query.TemplateId, cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        TemplateSupport.EnsureOwnerOrStaff(template, _currentUser);

        var paging = PageQuery.Of(query.Page, query.PageSize);
        var source = _db.Games.AsNoTracking()
            .Include(game => game.Sport)
            .Include(game => game.Venue)
            .Include(game => game.City)
            .Include(game => game.Level)
            .Include(game => game.Organizer)
            .Where(game => game.TemplateId == query.TemplateId);

        var total = await source.CountAsync(cancellationToken);
        var games = await source
            .OrderBy(game => game.StartDateTimeUtc)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        var items = await GameViewFactory.MapAsync(_db, _currentUser, _clock, games, cancellationToken);
        return PagedResult<GameDto>.Create(items, total, paging);
    }
}

/// <summary>Общие проверки и маппинг шаблонов, разделяемые командами и запросами.</summary>
internal static class TemplateSupport
{
    public const int MaxOccurrences = 500;

    public static void EnsureOwnerOrStaff(GameTemplate template, ICurrentUser currentUser)
    {
        var userId = currentUser.UserId;
        var isOwner = userId is not null && template.OrganizerId == userId;
        var isStaff = currentUser.IsInRole(SystemRoles.Administrator) ||
                      currentUser.IsInRole(SystemRoles.Moderator);
        if (!isOwner && !isStaff)
        {
            throw AppExceptions.Forbidden("Действие доступно только владельцу шаблона.");
        }
    }

    public static async Task<GameTemplateDto> MapAsync(IAppDbContext db, IClock clock, GameTemplate template,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var generatedCount = await db.Games.AsNoTracking()
            .CountAsync(game => game.TemplateId == template.Id, cancellationToken);
        var nextOccurrence = await db.Games.AsNoTracking()
            .Where(game => game.TemplateId == template.Id && game.StartDateTimeUtc > now)
            .OrderBy(game => game.StartDateTimeUtc)
            .Select(game => (DateTimeOffset?)game.StartDateTimeUtc)
            .FirstOrDefaultAsync(cancellationToken);

        return new GameTemplateDto(
            template.Id,
            template.OrganizerId,
            template.Name,
            template.SportId,
            template.Sport?.Name,
            template.LevelId,
            template.Level?.Name,
            template.VenueId,
            template.Venue?.Name,
            template.CityId,
            template.City?.Name,
            template.CustomAddress,
            template.Description,
            template.Rules,
            template.DurationMinutes,
            template.StartTimeLocal,
            template.Recurrence,
            ToDays(template.DaysOfWeek),
            template.StartDate,
            template.EndDate,
            template.OccurrencesCount,
            template.MaxPlayers,
            template.PriceAmount,
            template.Currency,
            template.TimeZoneId,
            template.Visibility,
            template.CancellationDeadlineHours,
            template.Status,
            generatedCount,
            nextOccurrence,
            template.GeneratedUntil,
            template.CreatedAt,
            template.UpdatedAt);
    }

    public static void ValidateRecurrence(RecurrenceType recurrence, IReadOnlyList<int>? days, DateOnly startDate,
        DateOnly? endDate, int? occurrencesCount)
    {
        if (endDate is { } end && end < startDate)
        {
            throw AppExceptions.Validation("Дата окончания не может быть раньше даты начала.");
        }

        if (occurrencesCount is { } count && (count < 1 || count > MaxOccurrences))
        {
            throw AppExceptions.Validation($"Количество повторов должно быть от 1 до {MaxOccurrences}.");
        }

        if (recurrence == RecurrenceType.SelectedDays)
        {
            if (days is null || days.Count == 0)
            {
                throw AppExceptions.Validation("Для выбранных дней укажите хотя бы один день недели.");
            }

            if (days.Any(day => day is < 1 or > 7))
            {
                throw AppExceptions.Validation(
                    "Дни недели указываются числами от 1 (понедельник) до 7 (воскресенье).");
            }
        }
    }

    public static int ToMask(IReadOnlyList<int>? days)
    {
        if (days is null) return 0;
        var mask = 0;
        foreach (var day in days.Distinct())
        {
            if (day is >= 1 and <= 7) mask |= 1 << (day - 1);
        }

        return mask;
    }

    public static IReadOnlyList<int> ToDays(int mask)
    {
        var days = new List<int>(7);
        for (var bit = 0; bit < 7; bit++)
        {
            if ((mask & (1 << bit)) != 0) days.Add(bit + 1);
        }

        return days;
    }
}
