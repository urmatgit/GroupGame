using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Games;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Templates;

/// <summary>CRUD for recurring games, pause/resume and the read model of generated instances.</summary>
public sealed class TemplateService
{
    private const int MaxOccurrences = 500;

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IEntitlementService _entitlements;
    private readonly ISystemSettings _settings;
    private readonly GameReadService _read;
    private readonly TemplateGenerationService _generation;

    public TemplateService(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IEntitlementService entitlements, ISystemSettings settings, GameReadService read,
        TemplateGenerationService generation)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _entitlements = entitlements;
        _settings = settings;
        _read = read;
        _generation = generation;
    }

    public async Task<PagedResult<GameTemplateDto>> ListAsync(int? page, int? pageSize, TemplateStatus? status,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        var isStaff = _currentUser.IsInRole(SystemRoles.Administrator) || _currentUser.IsInRole(SystemRoles.Moderator);
        if (userId is null) throw AppExceptions.Unauthorized();

        var paging = PageQuery.Of(page, pageSize);
        var source = _db.GameTemplates.AsNoTracking()
            .Include(template => template.Sport)
            .Include(template => template.Venue)
            .Include(template => template.City)
            .Include(template => template.Level)
            .AsQueryable();

        if (!isStaff) source = source.Where(template => template.OrganizerId == userId.Value);
        if (status is { } filter) source = source.Where(template => template.Status == filter);

        var total = await source.CountAsync(cancellationToken);
        var templates = await source
            .OrderByDescending(template => template.CreatedAt)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        var items = new List<GameTemplateDto>(templates.Count);
        foreach (var template in templates)
        {
            items.Add(await MapAsync(template, cancellationToken));
        }

        return PagedResult<GameTemplateDto>.Create(items, total, paging);
    }

    public async Task<GameTemplateDto> GetAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.AsNoTracking()
            .Include(entity => entity.Sport)
            .Include(entity => entity.Venue)
            .Include(entity => entity.City)
            .Include(entity => entity.Level)
            .FirstOrDefaultAsync(entity => entity.Id == templateId, cancellationToken)
            ?? throw AppExceptions.NotFound("Шаблон не найден.");

        EnsureOwnerOrStaff(template);
        return await MapAsync(template, cancellationToken);
    }

    public async Task<GameTemplateDto> CreateAsync(CreateGameTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        await _entitlements.EnsureEntitlementAsync(userId, EntitlementCodes.CreateRecurringGame, cancellationToken);

        var sport = await GameWriteSupport.RequireSportAsync(_db, request.SportId, cancellationToken);
        var level = await GameWriteSupport.RequireLevelAsync(_db, request.LevelId, sport.Id, cancellationToken);
        var (venue, city) = await GameWriteSupport.ResolvePlaceAsync(_db, request.VenueId, request.CityId,
            cancellationToken);

        var defaultCurrency = await _settings.GetStringAsync(SystemSettingKeys.DefaultCurrency, cancellationToken) ?? "RUB";
        var defaultTimeZone = await _settings.GetStringAsync(SystemSettingKeys.DefaultTimeZone, cancellationToken)
                              ?? "Europe/Moscow";
        var defaultDeadline = await _settings.GetIntAsync(SystemSettingKeys.DefaultCancellationDeadlineHours, 3,
            cancellationToken);

        ValidateRecurrence(request.Recurrence, request.DaysOfWeek, request.StartDate, request.EndDate,
            request.OccurrencesCount);
        GameWriteSupport.EnsureDuration(request.DurationMinutes);
        GameWriteSupport.EnsureMaxPlayers(request.MaxPlayers);
        GameWriteSupport.EnsurePrice(request.PriceAmount);

        var template = new GameTemplate
        {
            OrganizerId = userId,
            SportId = sport.Id,
            LevelId = level?.Id,
            VenueId = venue?.Id,
            CityId = city.Id,
            Name = GameWriteSupport.RequireName(request.Name),
            CustomAddress = string.IsNullOrWhiteSpace(request.CustomAddress) ? null : request.CustomAddress.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Rules = string.IsNullOrWhiteSpace(request.Rules) ? null : request.Rules.Trim(),
            DurationMinutes = request.DurationMinutes,
            StartTimeLocal = request.StartTimeLocal,
            Recurrence = request.Recurrence,
            DaysOfWeek = ToMask(request.DaysOfWeek),
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            OccurrencesCount = request.OccurrencesCount,
            MaxPlayers = request.MaxPlayers,
            PriceAmount = request.PriceAmount,
            Currency = GameWriteSupport.NormalizeCurrency(request.Currency, defaultCurrency),
            TimeZoneId = GameWriteSupport.RequireTimeZone(request.TimeZoneId, defaultTimeZone),
            Visibility = request.Visibility,
            CancellationDeadlineHours = GameWriteSupport.NormalizeCancellationDeadline(
                request.CancellationDeadlineHours, defaultDeadline),
            Status = TemplateStatus.Active
        };

        _db.GameTemplates.Add(template);
        await _db.SaveChangesAsync(cancellationToken);

        await _generation.GenerateAsync(template.Id, cancellationToken);
        return await GetAsync(template.Id, cancellationToken);
    }

    public async Task<GameTemplateDto> UpdateAsync(Guid templateId, UpdateGameTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.FirstOrDefaultAsync(entity => entity.Id == templateId,
                           cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        EnsureOwnerOrStaff(template);

        if (request.Name is not null) template.Name = GameWriteSupport.RequireName(request.Name);
        if (request.LevelId is { } levelId)
        {
            var level = await GameWriteSupport.RequireLevelAsync(_db, levelId, template.SportId, cancellationToken);
            template.LevelId = level?.Id;
        }

        if (request.VenueId is not null || request.CityId is not null || request.CustomAddress is not null)
        {
            var (venue, city) = await GameWriteSupport.ResolvePlaceAsync(_db,
                request.VenueId ?? template.VenueId, request.CityId ?? template.CityId, cancellationToken);
            template.VenueId = venue?.Id;
            template.CityId = city.Id;
            template.CustomAddress = request.CustomAddress is null
                ? template.CustomAddress
                : string.IsNullOrWhiteSpace(request.CustomAddress) ? null : request.CustomAddress.Trim();
        }

        if (request.Description is not null)
        {
            template.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        }

        if (request.Rules is not null)
        {
            template.Rules = string.IsNullOrWhiteSpace(request.Rules) ? null : request.Rules.Trim();
        }

        if (request.DurationMinutes is { } duration)
        {
            GameWriteSupport.EnsureDuration(duration);
            template.DurationMinutes = duration;
        }

        if (request.StartTimeLocal is { } startTime) template.StartTimeLocal = startTime;
        if (request.Recurrence is { } recurrence) template.Recurrence = recurrence;
        if (request.DaysOfWeek is not null) template.DaysOfWeek = ToMask(request.DaysOfWeek);
        if (request.StartDate is { } startDate) template.StartDate = startDate;
        if (request.EndDate is { } endDate) template.EndDate = endDate;
        if (request.OccurrencesCount is { } occurrences) template.OccurrencesCount = occurrences;

        ValidateRecurrence(template.Recurrence, request.DaysOfWeek, template.StartDate, template.EndDate,
            template.OccurrencesCount);

        if (request.MaxPlayers is { } maxPlayers)
        {
            GameWriteSupport.EnsureMaxPlayers(maxPlayers);
            template.MaxPlayers = maxPlayers;
        }

        if (request.PriceAmount is { } price)
        {
            GameWriteSupport.EnsurePrice(price);
            template.PriceAmount = price;
        }

        if (request.Currency is not null)
        {
            var defaultCurrency = await _settings.GetStringAsync(SystemSettingKeys.DefaultCurrency, cancellationToken)
                                  ?? "RUB";
            template.Currency = GameWriteSupport.NormalizeCurrency(request.Currency, defaultCurrency);
        }

        if (request.TimeZoneId is not null)
        {
            template.TimeZoneId = GameWriteSupport.RequireTimeZone(request.TimeZoneId, template.TimeZoneId);
        }

        if (request.Visibility is { } visibility) template.Visibility = visibility;
        if (request.CancellationDeadlineHours is { } deadline)
        {
            template.CancellationDeadlineHours = GameWriteSupport.NormalizeCancellationDeadline(deadline, 3);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _generation.GenerateAsync(template.Id, cancellationToken);
        return await GetAsync(template.Id, cancellationToken);
    }

    public async Task<GameTemplateDto> PauseAsync(Guid templateId, PauseGameTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.FirstOrDefaultAsync(entity => entity.Id == templateId,
                           cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        EnsureOwnerOrStaff(template);

        if (template.Status == TemplateStatus.Archived)
        {
            throw AppExceptions.Unprocessable("Архивный шаблон нельзя изменить.", ErrorCodes.Validation);
        }

        template.Status = request.Paused ? TemplateStatus.Paused : TemplateStatus.Active;
        template.PausedAt = request.Paused ? _clock.UtcNow : null;
        await _db.SaveChangesAsync(cancellationToken);

        if (!request.Paused)
        {
            await _generation.GenerateAsync(template.Id, cancellationToken);
        }

        return await GetAsync(template.Id, cancellationToken);
    }

    /// <summary>DELETE: archives the template so already generated games and future statistics survive.</summary>
    public async Task DeleteAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.FirstOrDefaultAsync(entity => entity.Id == templateId,
                           cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        EnsureOwnerOrStaff(template);

        template.Status = TemplateStatus.Archived;
        template.PausedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<GenerateTemplateResult> GenerateAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.FirstOrDefaultAsync(entity => entity.Id == templateId,
                           cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        EnsureOwnerOrStaff(template);
        return await _generation.GenerateAsync(templateId, cancellationToken);
    }

    public async Task<PagedResult<GameDto>> GetGeneratedGamesAsync(Guid templateId, int? page, int? pageSize,
        CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.AsNoTracking()
                           .FirstOrDefaultAsync(entity => entity.Id == templateId, cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        EnsureOwnerOrStaff(template);

        var paging = PageQuery.Of(page, pageSize);
        var source = _db.Games.AsNoTracking()
            .Include(game => game.Sport)
            .Include(game => game.Venue)
            .Include(game => game.City)
            .Include(game => game.Level)
            .Include(game => game.Organizer)
            .Where(game => game.TemplateId == templateId);

        var total = await source.CountAsync(cancellationToken);
        var games = await source
            .OrderBy(game => game.StartDateTimeUtc)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        var items = await _read.MapAsync(games, cancellationToken);
        return PagedResult<GameDto>.Create(items, total, paging);
    }

    private async Task<GameTemplateDto> MapAsync(GameTemplate template, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var generatedCount = await _db.Games.AsNoTracking()
            .CountAsync(game => game.TemplateId == template.Id, cancellationToken);
        var nextOccurrence = await _db.Games.AsNoTracking()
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

    private void EnsureOwnerOrStaff(GameTemplate template)
    {
        var userId = _currentUser.UserId;
        var isOwner = userId is not null && template.OrganizerId == userId;
        var isStaff = _currentUser.IsInRole(SystemRoles.Administrator) || _currentUser.IsInRole(SystemRoles.Moderator);
        if (!isOwner && !isStaff)
        {
            throw AppExceptions.Forbidden("Действие доступно только владельцу шаблона.");
        }
    }

    private static void ValidateRecurrence(RecurrenceType recurrence, IReadOnlyList<int>? days, DateOnly startDate,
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
                throw AppExceptions.Validation("Дни недели указываются числами от 1 (понедельник) до 7 (воскресенье).");
            }
        }
    }

    private static int ToMask(IReadOnlyList<int>? days)
    {
        if (days is null) return 0;
        var mask = 0;
        foreach (var day in days.Distinct())
        {
            if (day is >= 1 and <= 7) mask |= 1 << (day - 1);
        }

        return mask;
    }

    private static IReadOnlyList<int> ToDays(int mask)
    {
        var days = new List<int>(7);
        for (var bit = 0; bit < 7; bit++)
        {
            if ((mask & (1 << bit)) != 0) days.Add(bit + 1);
        }

        return days;
    }
}
