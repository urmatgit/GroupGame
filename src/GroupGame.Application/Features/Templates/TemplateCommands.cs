using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Games;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Templates;

/// <summary>Создание шаблона повторяющейся игры (entitlement CREATE_RECURRING_GAME).</summary>
public sealed record CreateGameTemplateCommand(
    Guid SportId,
    string Name,
    Guid? LevelId,
    Guid? VenueId,
    Guid? CityId,
    string? CustomAddress,
    string? Description,
    string? Rules,
    int DurationMinutes,
    TimeOnly StartTimeLocal,
    RecurrenceType Recurrence,
    IReadOnlyList<int>? DaysOfWeek,
    DateOnly StartDate,
    DateOnly? EndDate,
    int? OccurrencesCount,
    int MaxPlayers,
    decimal PriceAmount,
    string? Currency,
    string? TimeZoneId,
    GameVisibility Visibility = GameVisibility.Public,
    int? CancellationDeadlineHours = null) : ICommand<GameTemplateDto>;

/// <summary>Изменение шаблона; влияет только на будущие экземпляры.</summary>
public sealed record UpdateGameTemplateCommand(
    Guid TemplateId,
    string? Name = null,
    Guid? LevelId = null,
    Guid? VenueId = null,
    Guid? CityId = null,
    string? CustomAddress = null,
    string? Description = null,
    string? Rules = null,
    int? DurationMinutes = null,
    TimeOnly? StartTimeLocal = null,
    RecurrenceType? Recurrence = null,
    IReadOnlyList<int>? DaysOfWeek = null,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    int? OccurrencesCount = null,
    int? MaxPlayers = null,
    decimal? PriceAmount = null,
    string? Currency = null,
    string? TimeZoneId = null,
    GameVisibility? Visibility = null,
    int? CancellationDeadlineHours = null) : ICommand<GameTemplateDto>;

/// <summary>Пауза/возобновление генерации будущих экземпляров.</summary>
public sealed record PauseGameTemplateCommand(Guid TemplateId, bool Paused = false)
    : ICommand<GameTemplateDto>;

/// <summary>Архивирование шаблона (история и сгенерированные игры сохраняются).</summary>
public sealed record DeleteGameTemplateCommand(Guid TemplateId) : ICommand;

/// <summary>Идемпотентная генерация экземпляров шаблона (то же, что часовой Quartz-job).</summary>
public sealed record GenerateTemplateInstancesCommand(Guid TemplateId) : ICommand<GenerateTemplateResult>;

public sealed class CreateGameTemplateHandler : ICommandHandler<CreateGameTemplateCommand, GameTemplateDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IEntitlementService _entitlements;
    private readonly ISystemSettings _settings;
    private readonly TemplateGenerationService _generation;

    public CreateGameTemplateHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IEntitlementService entitlements, ISystemSettings settings, TemplateGenerationService generation)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _entitlements = entitlements;
        _settings = settings;
        _generation = generation;
    }

    public async Task<GameTemplateDto> HandleAsync(CreateGameTemplateCommand command,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        await _entitlements.EnsureEntitlementAsync(userId, EntitlementCodes.CreateRecurringGame, cancellationToken);

        var sport = await GameWriteSupport.RequireSportAsync(_db, command.SportId, cancellationToken);
        var level = await GameWriteSupport.RequireLevelAsync(_db, command.LevelId, sport.Id, cancellationToken);
        var (venue, city) = await GameWriteSupport.ResolvePlaceAsync(_db, command.VenueId, command.CityId,
            cancellationToken);

        var defaultCurrency = await _settings.GetStringAsync(SystemSettingKeys.DefaultCurrency, cancellationToken)
                              ?? "RUB";
        var defaultTimeZone = await _settings.GetStringAsync(SystemSettingKeys.DefaultTimeZone, cancellationToken)
                              ?? "Europe/Moscow";
        var defaultDeadline = await _settings.GetIntAsync(SystemSettingKeys.DefaultCancellationDeadlineHours, 3,
            cancellationToken);

        TemplateSupport.ValidateRecurrence(command.Recurrence, command.DaysOfWeek, command.StartDate,
            command.EndDate, command.OccurrencesCount);
        GameWriteSupport.EnsureDuration(command.DurationMinutes);
        GameWriteSupport.EnsureMaxPlayers(command.MaxPlayers);
        GameWriteSupport.EnsurePrice(command.PriceAmount);

        var template = new GameTemplate
        {
            OrganizerId = userId,
            SportId = sport.Id,
            LevelId = level?.Id,
            VenueId = venue?.Id,
            CityId = city.Id,
            Name = GameWriteSupport.RequireName(command.Name),
            CustomAddress = string.IsNullOrWhiteSpace(command.CustomAddress) ? null : command.CustomAddress.Trim(),
            Description = string.IsNullOrWhiteSpace(command.Description) ? null : command.Description.Trim(),
            Rules = string.IsNullOrWhiteSpace(command.Rules) ? null : command.Rules.Trim(),
            DurationMinutes = command.DurationMinutes,
            StartTimeLocal = command.StartTimeLocal,
            Recurrence = command.Recurrence,
            DaysOfWeek = TemplateSupport.ToMask(command.DaysOfWeek),
            StartDate = command.StartDate,
            EndDate = command.EndDate,
            OccurrencesCount = command.OccurrencesCount,
            MaxPlayers = command.MaxPlayers,
            PriceAmount = command.PriceAmount,
            Currency = GameWriteSupport.NormalizeCurrency(command.Currency, defaultCurrency),
            TimeZoneId = GameWriteSupport.RequireTimeZone(command.TimeZoneId, defaultTimeZone),
            Visibility = command.Visibility,
            CancellationDeadlineHours = GameWriteSupport.NormalizeCancellationDeadline(
                command.CancellationDeadlineHours, defaultDeadline),
            Status = TemplateStatus.Active
        };

        _db.GameTemplates.Add(template);
        await _db.SaveChangesAsync(cancellationToken);

        await _generation.GenerateAsync(template.Id, cancellationToken);

        var saved = await _db.GameTemplates.AsNoTracking()
            .Include(entity => entity.Sport)
            .Include(entity => entity.Venue)
            .Include(entity => entity.City)
            .Include(entity => entity.Level)
            .FirstAsync(entity => entity.Id == template.Id, cancellationToken);
        return await TemplateSupport.MapAsync(_db, _clock, saved, cancellationToken);
    }
}

public sealed class UpdateGameTemplateHandler : ICommandHandler<UpdateGameTemplateCommand, GameTemplateDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;
    private readonly TemplateGenerationService _generation;

    public UpdateGameTemplateHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        ISystemSettings settings, TemplateGenerationService generation)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _settings = settings;
        _generation = generation;
    }

    public async Task<GameTemplateDto> HandleAsync(UpdateGameTemplateCommand command,
        CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.FirstOrDefaultAsync(entity => entity.Id == command.TemplateId,
                           cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        TemplateSupport.EnsureOwnerOrStaff(template, _currentUser);

        if (command.Name is not null) template.Name = GameWriteSupport.RequireName(command.Name);
        if (command.LevelId is { } levelId)
        {
            var level = await GameWriteSupport.RequireLevelAsync(_db, levelId, template.SportId, cancellationToken);
            template.LevelId = level?.Id;
        }

        if (command.VenueId is not null || command.CityId is not null || command.CustomAddress is not null)
        {
            var (venue, city) = await GameWriteSupport.ResolvePlaceAsync(_db,
                command.VenueId ?? template.VenueId, command.CityId ?? template.CityId, cancellationToken);
            template.VenueId = venue?.Id;
            template.CityId = city.Id;
            template.CustomAddress = command.CustomAddress is null
                ? template.CustomAddress
                : string.IsNullOrWhiteSpace(command.CustomAddress) ? null : command.CustomAddress.Trim();
        }

        if (command.Description is not null)
        {
            template.Description = string.IsNullOrWhiteSpace(command.Description)
                ? null
                : command.Description.Trim();
        }

        if (command.Rules is not null)
        {
            template.Rules = string.IsNullOrWhiteSpace(command.Rules) ? null : command.Rules.Trim();
        }

        if (command.DurationMinutes is { } duration)
        {
            GameWriteSupport.EnsureDuration(duration);
            template.DurationMinutes = duration;
        }

        if (command.StartTimeLocal is { } startTime) template.StartTimeLocal = startTime;
        if (command.Recurrence is { } recurrence) template.Recurrence = recurrence;
        if (command.DaysOfWeek is not null) template.DaysOfWeek = TemplateSupport.ToMask(command.DaysOfWeek);
        if (command.StartDate is { } startDate) template.StartDate = startDate;
        if (command.EndDate is { } endDate) template.EndDate = endDate;
        if (command.OccurrencesCount is { } occurrences) template.OccurrencesCount = occurrences;

        TemplateSupport.ValidateRecurrence(template.Recurrence, command.DaysOfWeek, template.StartDate,
            template.EndDate, template.OccurrencesCount);

        if (command.MaxPlayers is { } maxPlayers)
        {
            GameWriteSupport.EnsureMaxPlayers(maxPlayers);
            template.MaxPlayers = maxPlayers;
        }

        if (command.PriceAmount is { } price)
        {
            GameWriteSupport.EnsurePrice(price);
            template.PriceAmount = price;
        }

        if (command.Currency is not null)
        {
            var defaultCurrency = await _settings.GetStringAsync(SystemSettingKeys.DefaultCurrency,
                                      cancellationToken)
                                  ?? "RUB";
            template.Currency = GameWriteSupport.NormalizeCurrency(command.Currency, defaultCurrency);
        }

        if (command.TimeZoneId is not null)
        {
            template.TimeZoneId = GameWriteSupport.RequireTimeZone(command.TimeZoneId, template.TimeZoneId);
        }

        if (command.Visibility is { } visibility) template.Visibility = visibility;
        if (command.CancellationDeadlineHours is { } deadline)
        {
            template.CancellationDeadlineHours = GameWriteSupport.NormalizeCancellationDeadline(deadline, 3);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _generation.GenerateAsync(template.Id, cancellationToken);

        var saved = await _db.GameTemplates.AsNoTracking()
            .Include(entity => entity.Sport)
            .Include(entity => entity.Venue)
            .Include(entity => entity.City)
            .Include(entity => entity.Level)
            .FirstAsync(entity => entity.Id == template.Id, cancellationToken);
        return await TemplateSupport.MapAsync(_db, _clock, saved, cancellationToken);
    }
}

public sealed class PauseGameTemplateHandler : ICommandHandler<PauseGameTemplateCommand, GameTemplateDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly TemplateGenerationService _generation;

    public PauseGameTemplateHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        TemplateGenerationService generation)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _generation = generation;
    }

    public async Task<GameTemplateDto> HandleAsync(PauseGameTemplateCommand command,
        CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates
                           .Include(entity => entity.Sport)
                           .Include(entity => entity.Venue)
                           .Include(entity => entity.City)
                           .Include(entity => entity.Level)
                           .FirstOrDefaultAsync(entity => entity.Id == command.TemplateId, cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        TemplateSupport.EnsureOwnerOrStaff(template, _currentUser);

        if (template.Status == TemplateStatus.Archived)
        {
            throw AppExceptions.Unprocessable("Архивный шаблон нельзя изменить.", ErrorCodes.Validation);
        }

        template.Status = command.Paused ? TemplateStatus.Paused : TemplateStatus.Active;
        template.PausedAt = command.Paused ? _clock.UtcNow : null;
        await _db.SaveChangesAsync(cancellationToken);

        if (!command.Paused)
        {
            await _generation.GenerateAsync(template.Id, cancellationToken);
        }

        return await TemplateSupport.MapAsync(_db, _clock, template, cancellationToken);
    }
}

public sealed class DeleteGameTemplateHandler : ICommandHandler<DeleteGameTemplateCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DeleteGameTemplateHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task HandleAsync(DeleteGameTemplateCommand command, CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.FirstOrDefaultAsync(entity => entity.Id == command.TemplateId,
                           cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        TemplateSupport.EnsureOwnerOrStaff(template, _currentUser);

        template.Status = TemplateStatus.Archived;
        template.PausedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class GenerateTemplateInstancesHandler
    : ICommandHandler<GenerateTemplateInstancesCommand, GenerateTemplateResult>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly TemplateGenerationService _generation;

    public GenerateTemplateInstancesHandler(IAppDbContext db, ICurrentUser currentUser,
        TemplateGenerationService generation)
    {
        _db = db;
        _currentUser = currentUser;
        _generation = generation;
    }

    public async Task<GenerateTemplateResult> HandleAsync(GenerateTemplateInstancesCommand command,
        CancellationToken cancellationToken)
    {
        var template = await _db.GameTemplates.AsNoTracking()
                           .FirstOrDefaultAsync(entity => entity.Id == command.TemplateId, cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");
        TemplateSupport.EnsureOwnerOrStaff(template, _currentUser);
        return await _generation.GenerateAsync(command.TemplateId, cancellationToken);
    }
}
