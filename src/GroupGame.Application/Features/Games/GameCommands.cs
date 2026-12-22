using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Venues;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Games;

/// <summary>Shared validation and side-effect helpers for game writes.</summary>
internal static class GameWriteSupport
{
    public const int MinDurationMinutes = 15;
    public const int MaxDurationMinutes = 24 * 60;
    public const int MinPlayers = 2;
    public const int MaxPlayersLimit = 100;
    public const int MaxCancellationDeadlineHours = 24 * 7;

    public static string RequireName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw AppExceptions.Validation("Название игры обязательно.");
        var trimmed = name.Trim();
        if (trimmed.Length > 200) throw AppExceptions.Validation("Название игры не должно превышать 200 символов.");
        return trimmed;
    }

    public static void EnsureStartInFuture(DateTimeOffset startUtc, DateTimeOffset now)
    {
        if (startUtc <= now)
        {
            throw AppExceptions.Validation("Дата и время начала игры должны быть в будущем.");
        }
    }

    public static void EnsureDuration(int durationMinutes)
    {
        if (durationMinutes is < MinDurationMinutes or > MaxDurationMinutes)
        {
            throw AppExceptions.Validation(
                $"Продолжительность игры должна быть от {MinDurationMinutes} до {MaxDurationMinutes} минут.");
        }
    }

    public static void EnsureMaxPlayers(int maxPlayers)
    {
        if (maxPlayers is < MinPlayers or > MaxPlayersLimit)
        {
            throw AppExceptions.Validation($"Количество игроков должно быть от {MinPlayers} до {MaxPlayersLimit}.");
        }
    }

    public static void EnsurePrice(decimal price)
    {
        if (price < 0) throw AppExceptions.Validation("Цена не может быть отрицательной.");
    }

    public static int NormalizeCancellationDeadline(int? hours, int fallback)
    {
        var value = hours ?? fallback;
        if (value is < 0 or > MaxCancellationDeadlineHours)
        {
            throw AppExceptions.Validation(
                $"Срок отмены должен быть от 0 до {MaxCancellationDeadlineHours} часов.");
        }

        return value;
    }

    public static string RequireTimeZone(string? timeZoneId, string fallback)
    {
        var id = string.IsNullOrWhiteSpace(timeZoneId) ? fallback : timeZoneId.Trim();
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception)
        {
            throw AppExceptions.Validation($"Неизвестный часовой пояс «{id}».");
        }

        return id;
    }

    public static string NormalizeCurrency(string? currency, string fallback)
    {
        var value = string.IsNullOrWhiteSpace(currency) ? fallback : currency.Trim().ToUpperInvariant();
        if (value.Length != 3 || !value.All(char.IsLetter))
        {
            throw AppExceptions.Validation("Валюта должна быть ISO 4217 (три буквы).");
        }

        return value;
    }

    /// <summary>Личный зал чужого организатора выбирать нельзя.</summary>
    public static void EnsureVenueAllowed(Venue? venue, Guid userId, bool isAdministrator)
    {
        if (venue is null) return;
        if (!VenueRules.CanUse(venue, userId, isAdministrator))
        {
            throw AppExceptions.Forbidden("Площадка недоступна: это личный зал другого организатора.");
        }
    }

    public static async Task<Sport> RequireSportAsync(IAppDbContext db, Guid sportId, CancellationToken cancellationToken)
    {
        var sport = await db.Sports.FirstOrDefaultAsync(entity => entity.Id == sportId && entity.IsActive, cancellationToken);
        return sport ?? throw AppExceptions.Validation("Вид спорта не найден или отключён.");
    }

    public static async Task<SportLevel?> RequireLevelAsync(IAppDbContext db, Guid? levelId, Guid sportId,
        CancellationToken cancellationToken)
    {
        if (levelId is null) return null;
        var level = await db.SportLevels.FirstOrDefaultAsync(entity => entity.Id == levelId, cancellationToken)
                    ?? throw AppExceptions.Validation("Уровень не найден.");
        if (level.SportId != sportId) throw AppExceptions.Validation("Уровень не принадлежит выбранному виду спорта.");
        return level;
    }

    public static async Task<(Venue? Venue, City City)> ResolvePlaceAsync(IAppDbContext db, Guid? venueId,
        Guid? cityId, CancellationToken cancellationToken)
    {
        if (venueId is { } id)
        {
            var venue = await db.Venues.Include(entity => entity.City)
                .FirstOrDefaultAsync(entity => entity.Id == id, cancellationToken)
                ?? throw AppExceptions.Validation("Площадка не найдена.");
            if (!venue.IsActive) throw AppExceptions.Validation("Площадка недоступна.");
            var city = venue.City ?? throw AppExceptions.Validation("У площадки не указан город.");
            return (venue, city);
        }

        if (cityId is not { } requestedCity)
        {
            throw AppExceptions.Validation("Укажите площадку или город.");
        }

        var foundCity = await db.Cities.FirstOrDefaultAsync(entity => entity.Id == requestedCity, cancellationToken)
            ?? throw AppExceptions.Validation("Город не найден.");
        if (!foundCity.IsActive) throw AppExceptions.Validation("Город недоступен.");
        return (null, foundCity);
    }

    public static void AddHistory(IAppDbContext db, IClock clock, Guid gameId, GameChangeType changeType,
        string description, Guid? changedByUserId, string? oldValuesJson = null, string? newValuesJson = null)
    {
        db.GameHistory.Add(new GameHistory
        {
            GameId = gameId,
            ChangeType = changeType,
            Description = description,
            ChangedByUserId = changedByUserId,
            OldValuesJson = oldValuesJson,
            NewValuesJson = newValuesJson,
            CreatedAt = clock.UtcNow
        });
    }

    public static string ToJson(object? value) => JsonSerializer.Serialize(value);
}

/// <summary>Создать игру: OrganizerId берётся из JWT, право CREATE_GAME проверяется на сервере.</summary>
public sealed record CreateGameCommand(
    Guid SportId,
    string Name,
    Guid? LevelId,
    Guid? VenueId,
    string? CustomAddress,
    DateTimeOffset StartDateTimeUtc,
    int DurationMinutes,
    string? TimeZoneId,
    int MaxPlayers,
    decimal PriceAmount,
    string? Currency,
    string? Description,
    string? Rules,
    GameVisibility Visibility = GameVisibility.Public,
    int? CancellationDeadlineHours = null,
    Guid? CityId = null,
    GameFormat Format = GameFormat.Game,
    int? MaxTeams = null,
    int? MaxTeamSize = null,
    bool AllowPlayerTeams = true,
    int MaxPlayersPerBooking = 1,
    int MinParticipants = 0,
    string? CoverImageUrl = null) : ICommand<GameDto>;

/// <summary>Изменение игры организатором/администратором; существенные правки пишутся в историю.</summary>
public sealed record UpdateGameCommand(
    Guid GameId,
    string? Name = null,
    Guid? LevelId = null,
    Guid? VenueId = null,
    string? CustomAddress = null,
    DateTimeOffset? StartDateTimeUtc = null,
    int? DurationMinutes = null,
    string? TimeZoneId = null,
    int? MaxPlayers = null,
    int? MinParticipants = null,
    int? MaxPlayersPerBooking = null,
    decimal? PriceAmount = null,
    string? Currency = null,
    string? Description = null,
    string? Rules = null,
    GameVisibility? Visibility = null,
    int? CancellationDeadlineHours = null,
    Guid? CityId = null,
    GameFormat? Format = null,
    int? MaxTeams = null,
    int? MaxTeamSize = null,
    bool? AllowPlayerTeams = null,
    string? CoverImageUrl = null) : ICommand<GameDto>;

/// <summary>Отмена игры: статус Cancelled, закрытие набора, история и уведомления участникам.</summary>
public sealed record CancelGameCommand(Guid GameId, string? Reason = null) : ICommand<GameDto>;

/// <summary>Загрузка фото площадки/обложки игры организатором или администратором.</summary>
public sealed record UpdateGamePhotoCommand(Guid GameId, Stream Content, long Length, string FileName,
    string ContentType) : ICommand<string>;

/// <summary>Выбрать фото площадки обложкой каталога.</summary>
public sealed record SetGameCoverCommand(Guid GameId, Guid PhotoId) : ICommand<string>;

/// <summary>Удалить фото площадки.</summary>
public sealed record DeleteGamePhotoCommand(Guid GameId, Guid PhotoId) : ICommand;


public sealed class CreateGameHandler : ICommandHandler<CreateGameCommand, GameDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IEntitlementService _entitlements;
    private readonly ISystemSettings _settings;

    public CreateGameHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IEntitlementService entitlements, ISystemSettings settings)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _entitlements = entitlements;
        _settings = settings;
    }

    public async Task<GameDto> HandleAsync(CreateGameCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        await _entitlements.EnsureEntitlementAsync(userId, EntitlementCodes.CreateGame, cancellationToken);

        var now = _clock.UtcNow;
        var name = GameWriteSupport.RequireName(command.Name);
        GameWriteSupport.EnsureStartInFuture(command.StartDateTimeUtc, now);
        GameWriteSupport.EnsureDuration(command.DurationMinutes);
        GameWriteSupport.EnsureMaxPlayers(command.MaxPlayers);
        if (command.MinParticipants is < 0 or > 100 || command.MinParticipants > command.MaxPlayers)
            throw AppExceptions.Validation("Минимум участников должен быть от 0 до количества мест.");
        GameWriteSupport.EnsurePrice(command.PriceAmount);

        if (command.Format == GameFormat.Tournament)
        {
            if (command.MaxTeams is null or < 2 or > 64)
                throw AppExceptions.Validation("Для турнира укажите количество команд от 2 до 64.");
            if (command.MaxTeamSize is null or < 2 or > 50)
                throw AppExceptions.Validation("Для турнира укажите размер команды от 2 до 50 игроков.");
        }

        var sport = await GameWriteSupport.RequireSportAsync(_db, command.SportId, cancellationToken);
        var level = await GameWriteSupport.RequireLevelAsync(_db, command.LevelId, sport.Id, cancellationToken);
        var (venue, city) = await GameWriteSupport.ResolvePlaceAsync(_db, command.VenueId, command.CityId,
            cancellationToken);
        if (venue is not null)
        {
            GameWriteSupport.EnsureVenueAllowed(venue, userId, _currentUser.IsInRole(SystemRoles.Administrator));
            // На площадке не должно быть другой игры на пересекающемся интервале.
            await VenueAvailabilityGuard.EnsureAvailableAsync(_db, venue.Id, command.StartDateTimeUtc,
                command.StartDateTimeUtc.AddMinutes(command.DurationMinutes), null, cancellationToken);
        }

        var defaultCurrency = await _settings.GetStringAsync(SystemSettingKeys.DefaultCurrency, cancellationToken)
                              ?? "RUB";
        var defaultTimeZone = await _settings.GetStringAsync(SystemSettingKeys.DefaultTimeZone, cancellationToken)
                              ?? "Europe/Moscow";
        var defaultDeadline = await _settings.GetIntAsync(SystemSettingKeys.DefaultCancellationDeadlineHours, 3,
            cancellationToken);

        var currency = GameWriteSupport.NormalizeCurrency(command.Currency, defaultCurrency);
        var timeZoneId = GameWriteSupport.RequireTimeZone(command.TimeZoneId, defaultTimeZone);
        var deadlineHours = GameWriteSupport.NormalizeCancellationDeadline(command.CancellationDeadlineHours,
            defaultDeadline);

        var game = new Game
        {
            OrganizerId = userId,
            SportId = sport.Id,
            LevelId = level?.Id,
            VenueId = venue?.Id,
            CityId = city.Id,
            Name = name,
            CustomAddress = string.IsNullOrWhiteSpace(command.CustomAddress) ? null : command.CustomAddress.Trim(),
            StartDateTimeUtc = command.StartDateTimeUtc,
            EndDateTimeUtc = command.StartDateTimeUtc.AddMinutes(command.DurationMinutes),
            TimeZoneId = timeZoneId,
            MaxPlayers = command.MaxPlayers,
            MinParticipants = Math.Clamp(command.MinParticipants, 0, command.MaxPlayers),
            MaxPlayersPerBooking = Math.Clamp(command.MaxPlayersPerBooking, 1, 20),
            PriceAmount = command.PriceAmount,
            Currency = currency,
            Description = string.IsNullOrWhiteSpace(command.Description) ? null : command.Description.Trim(),
            Rules = string.IsNullOrWhiteSpace(command.Rules) ? null : command.Rules.Trim(),
            Format = command.Format,
            MaxTeams = command.Format == GameFormat.Tournament ? command.MaxTeams : null,
            MaxTeamSize = command.Format == GameFormat.Tournament ? command.MaxTeamSize : null,
            AllowPlayerTeams = command.AllowPlayerTeams,
            CoverImageUrl = string.IsNullOrWhiteSpace(command.CoverImageUrl) ? null : command.CoverImageUrl.Trim(),
            Visibility = command.Visibility,
            CancellationDeadlineHours = deadlineHours,
            Status = GameStatus.Open
        };

        _db.Games.Add(game);
        GameWriteSupport.AddHistory(_db, _clock, game.Id, GameChangeType.Created,
            $"Игра создана. Мест: {game.MaxPlayers}, начало: {game.StartDateTimeUtc:u}", userId);

        await _db.SaveChangesAsync(cancellationToken);
        return await GameViewFactory.LoadDtoAsync(_db, _currentUser, _clock, game.Id, cancellationToken);
    }
}

public sealed class UpdateGameHandler : ICommandHandler<UpdateGameCommand, GameDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationService _notifications;

    public UpdateGameHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock, ISystemSettings settings,
        IUnitOfWork unitOfWork, INotificationService notifications)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _settings = settings;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
    }

    public async Task<GameDto> HandleAsync(UpdateGameCommand command, CancellationToken cancellationToken)
    {
        var gameId = command.GameId;
        var userId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(gameId, cancellationToken);

        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        GameViewFactory.EnsureOrganizerOrAdmin(game, _currentUser);

        if (game.Status is GameStatus.Cancelled or GameStatus.Completed or GameStatus.InProgress)
        {
            throw AppExceptions.Unprocessable("Изменять можно только игру, которая ещё не началась.",
                ErrorCodes.GameNotJoinable);
        }

        var oldSnapshot = new
        {
            game.Name,
            game.StartDateTimeUtc,
            game.EndDateTimeUtc,
            game.VenueId,
            game.CityId,
            game.CustomAddress,
            game.PriceAmount,
            game.Currency,
            game.MaxPlayers,
            game.Description,
            game.Rules,
            game.Visibility,
            game.CancellationDeadlineHours
        };

        var timeChanged = false;
        var placeChanged = false;
        var priceChanged = false;

        if (command.Name is not null)
        {
            game.Name = GameWriteSupport.RequireName(command.Name);
        }

        if (command.LevelId is { } levelId)
        {
            var level = await GameWriteSupport.RequireLevelAsync(_db, levelId, game.SportId, cancellationToken);
            game.LevelId = level?.Id;
        }

        if (command.VenueId is not null || command.CityId is not null || command.CustomAddress is not null)
        {
            var (venue, city) = await GameWriteSupport.ResolvePlaceAsync(_db,
                command.VenueId ?? game.VenueId, command.CityId ?? game.CityId, cancellationToken);
            if (game.VenueId != venue?.Id || game.CityId != city.Id ||
                game.CustomAddress != command.CustomAddress?.Trim())
            {
                placeChanged = true;
            }

            game.VenueId = venue?.Id;
            game.CityId = city.Id;
            game.CustomAddress = command.CustomAddress is null
                ? game.CustomAddress
                : string.IsNullOrWhiteSpace(command.CustomAddress) ? null : command.CustomAddress.Trim();
        }

        var newDuration = command.DurationMinutes ?? game.DurationMinutes;
        GameWriteSupport.EnsureDuration(newDuration);

        var newStart = command.StartDateTimeUtc ?? game.StartDateTimeUtc;
        if (command.StartDateTimeUtc is not null)
        {
            GameWriteSupport.EnsureStartInFuture(newStart, now);
        }

        var newTimeZone = command.TimeZoneId is null
            ? game.TimeZoneId
            : GameWriteSupport.RequireTimeZone(command.TimeZoneId, game.TimeZoneId);

        if (newStart != game.StartDateTimeUtc || newTimeZone != game.TimeZoneId ||
            command.DurationMinutes is not null)
        {
            timeChanged = true;
            game.StartDateTimeUtc = newStart;
            game.EndDateTimeUtc = newStart.AddMinutes(newDuration);
            game.TimeZoneId = newTimeZone;
        }

        // Перенос игры или смена площадки: зал не должен быть занят другой игрой на новом интервале.
        if (game.VenueId is { } venueId && (timeChanged || placeChanged))
        {
            var venue = await _db.Venues.AsNoTracking()
                .FirstOrDefaultAsync(entity => entity.Id == venueId, cancellationToken);
            GameWriteSupport.EnsureVenueAllowed(venue, userId,
                _currentUser.IsInRole(SystemRoles.Administrator));
            await VenueAvailabilityGuard.EnsureAvailableAsync(_db, venueId, newStart,
                newStart.AddMinutes(newDuration), game.Id, cancellationToken);
        }

        if (command.PriceAmount is { } price)
        {
            GameWriteSupport.EnsurePrice(price);
            if (game.PriceAmount != price) priceChanged = true;
            game.PriceAmount = price;
        }

        if (command.Currency is not null)
        {
            var defaultCurrency = await _settings.GetStringAsync(SystemSettingKeys.DefaultCurrency, cancellationToken)
                                  ?? "RUB";
            var currency = GameWriteSupport.NormalizeCurrency(command.Currency, defaultCurrency);
            if (game.Currency != currency) priceChanged = true;
            game.Currency = currency;
        }

        if (command.MinParticipants is { } minParticipants)
        {
            if (minParticipants is < 0 or > 100)
                throw AppExceptions.Validation("Минимум участников должен быть от 0 до 100.");
            game.MinParticipants = minParticipants;
        }

        if (command.MaxPlayersPerBooking is { } maxPerBooking)
        {
            if (maxPerBooking is < 1 or > 20)
                throw AppExceptions.Validation("Количество игроков вместе с собой должно быть от 1 до 20.");
            game.MaxPlayersPerBooking = maxPerBooking;
        }

        if (command.MaxPlayers is { } maxPlayers)
        {
            GameWriteSupport.EnsureMaxPlayers(maxPlayers);
            if (game.MinParticipants > maxPlayers)
                throw AppExceptions.Validation("Минимум участников не может превышать количество мест.");
            var occupied = await _db.GameParticipants
                .Where(participant => participant.GameId == gameId && participant.Status == ParticipantStatus.Main)
                .SumAsync(participant => 1 + participant.GuestCount, cancellationToken);
            if (maxPlayers < occupied)
            {
                throw AppExceptions.Unprocessable(
                    $"Нельзя уменьшить количество мест ниже числа записанных игроков ({occupied}).",
                    ErrorCodes.Validation);
            }

            game.MaxPlayers = maxPlayers;
        }

        if (game.MinParticipants > game.MaxPlayers)
            throw AppExceptions.Validation("Минимум участников не может превышать количество мест.");

        if (command.Description is not null)
        {
            game.Description = string.IsNullOrWhiteSpace(command.Description) ? null : command.Description.Trim();
        }

        if (command.Rules is not null)
        {
            game.Rules = string.IsNullOrWhiteSpace(command.Rules) ? null : command.Rules.Trim();
        }

        if (command.Visibility is { } visibility)
        {
            game.Visibility = visibility;
        }

        if (command.Format is { } format)
        {
            game.Format = format;
        }

        if (command.MaxTeams is not null)
            game.MaxTeams = command.MaxTeams;
        if (command.MaxTeamSize is not null)
            game.MaxTeamSize = command.MaxTeamSize;
        if (command.AllowPlayerTeams is { } allowPlayerTeams)
            game.AllowPlayerTeams = allowPlayerTeams;

        if (game.Format == GameFormat.Tournament)
        {
            if (game.MaxTeams is null or < 2 or > 64)
                throw AppExceptions.Validation("Для турнира укажите количество команд от 2 до 64.");
            if (game.MaxTeamSize is null or < 2 or > 50)
                throw AppExceptions.Validation("Для турнира укажите размер команд от 2 до 50 игроков.");
        }
        else
        {
            game.MaxTeams = null;
            game.MaxTeamSize = null;
            game.TeamsJson = null;
        }

        if (command.CoverImageUrl is not null)
        {
            game.CoverImageUrl = string.IsNullOrWhiteSpace(command.CoverImageUrl)
                ? null
                : command.CoverImageUrl.Trim();
        }

        if (command.CancellationDeadlineHours is { } deadlineHours)
        {
            game.CancellationDeadlineHours = GameWriteSupport.NormalizeCancellationDeadline(deadlineHours, 3);
        }

        var newSnapshot = new
        {
            game.Name,
            game.StartDateTimeUtc,
            game.EndDateTimeUtc,
            game.VenueId,
            game.CityId,
            game.CustomAddress,
            game.PriceAmount,
            game.Currency,
            game.MaxPlayers,
            game.Description,
            game.Rules,
            game.Visibility,
            game.CancellationDeadlineHours
        };

        var changed = timeChanged || placeChanged || priceChanged || oldSnapshot.Equals(newSnapshot) == false;
        if (!changed)
        {
            await transaction.CommitAsync(cancellationToken);
            return await GameViewFactory.LoadDtoAsync(_db, _currentUser, _clock, game.Id, cancellationToken);
        }

        if (timeChanged)
        {
            GameWriteSupport.AddHistory(_db, _clock, game.Id, GameChangeType.TimeChanged,
                $"Изменено время игры: {game.StartDateTimeUtc:u} — {game.EndDateTimeUtc:u}", userId,
                GameWriteSupport.ToJson(oldSnapshot), GameWriteSupport.ToJson(newSnapshot));
        }

        if (placeChanged)
        {
            GameWriteSupport.AddHistory(_db, _clock, game.Id, GameChangeType.PlaceChanged,
                $"Изменено место проведения: {game.CustomAddress ?? "площадка обновлена"}", userId,
                GameWriteSupport.ToJson(oldSnapshot), GameWriteSupport.ToJson(newSnapshot));
        }

        if (priceChanged)
        {
            GameWriteSupport.AddHistory(_db, _clock, game.Id, GameChangeType.PriceChanged,
                $"Изменена цена участия: {game.PriceAmount:0.00} {game.Currency}", userId,
                GameWriteSupport.ToJson(oldSnapshot), GameWriteSupport.ToJson(newSnapshot));
        }

        var changeType = timeChanged ? GameChangeType.TimeChanged
            : placeChanged ? GameChangeType.PlaceChanged
            : priceChanged ? GameChangeType.PriceChanged
            : GameChangeType.Updated;
        var description = changeType switch
        {
            GameChangeType.TimeChanged => $"Изменено время игры: {game.StartDateTimeUtc:u} — {game.EndDateTimeUtc:u}",
            GameChangeType.PlaceChanged => $"Изменено место проведения: {game.CustomAddress ?? "площадка обновлена"}",
            GameChangeType.PriceChanged => $"Изменена цена участия: {game.PriceAmount:0.00} {game.Currency}",
            _ => "Обновлены параметры игры"
        };

        if (changeType == GameChangeType.Updated)
        {
            GameWriteSupport.AddHistory(_db, _clock, game.Id, GameChangeType.Updated,
                "Обновлены параметры игры", userId,
                GameWriteSupport.ToJson(oldSnapshot), GameWriteSupport.ToJson(newSnapshot));
        }

        // Server-side recalculation: a changed capacity can turn Full back into Open.
        var occupiedSeats = await _db.GameParticipants
            .Where(participant => participant.GameId == gameId && participant.Status == ParticipantStatus.Main)
            .SumAsync(participant => 1 + participant.GuestCount, cancellationToken);
        game.Status = game.CalculateStatus(occupiedSeats);

        await _db.SaveChangesAsync(cancellationToken);

        var participantIds = await _db.GameParticipants.AsNoTracking()
            .Where(participant => participant.GameId == gameId &&
                                  (participant.Status == ParticipantStatus.Main ||
                                   participant.Status == ParticipantStatus.Waitlist))
            .Select(participant => participant.UserId)
            .ToListAsync(cancellationToken);

        if (participantIds.Count > 0)
        {
            await _notifications.NotifyManyAsync(participantIds, NotificationType.GameChanged,
                "Игра изменена", $"{description}. Игра «{game.Name}».", new { gameId = game.Id }, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await GameViewFactory.LoadDtoAsync(_db, _currentUser, _clock, game.Id, cancellationToken);
    }
}

public sealed class CancelGameHandler : ICommandHandler<CancelGameCommand, GameDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationService _notifications;
    private readonly IAuditLogger _auditLogger;

    public CancelGameHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock, IUnitOfWork unitOfWork,
        INotificationService notifications, IAuditLogger auditLogger)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
        _auditLogger = auditLogger;
    }

    public async Task<GameDto> HandleAsync(CancelGameCommand command, CancellationToken cancellationToken)
    {
        var gameId = command.GameId;
        var userId = _currentUser.RequireUserId();
        if (string.IsNullOrWhiteSpace(command.Reason))
        {
            throw AppExceptions.Validation("Укажите причину отмены игры.");
        }

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(gameId, cancellationToken);

        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        GameViewFactory.EnsureOrganizerOrAdmin(game, _currentUser);

        if (game.Status == GameStatus.Completed)
        {
            throw AppExceptions.Unprocessable("Завершённую игру нельзя отменить.", ErrorCodes.Validation);
        }

        if (game.Status == GameStatus.Cancelled)
        {
            await transaction.CommitAsync(cancellationToken);
            return await GameViewFactory.LoadDtoAsync(_db, _currentUser, _clock, gameId, cancellationToken);
        }

        var reason = command.Reason.Trim();
        game.Status = GameStatus.Cancelled;
        game.CancelledAt = _clock.UtcNow;
        game.CancelledByUserId = userId;
        game.CancelReason = reason;

        GameWriteSupport.AddHistory(_db, _clock, gameId, GameChangeType.Cancelled,
            $"Игра отменена. Причина: {reason}", userId);

        await _db.SaveChangesAsync(cancellationToken);

        var participantIds = await _db.GameParticipants.AsNoTracking()
            .Where(participant => participant.GameId == gameId &&
                                  (participant.Status == ParticipantStatus.Main ||
                                   participant.Status == ParticipantStatus.Waitlist))
            .Select(participant => participant.UserId)
            .ToListAsync(cancellationToken);

        if (participantIds.Count > 0)
        {
            await _notifications.NotifyManyAsync(participantIds, NotificationType.GameCancelled,
                "Игра отменена", $"Игра «{game.Name}» отменена. Причина: {reason}.",
                new { gameId = game.Id }, cancellationToken);
        }

        if (_currentUser.IsInRole(SystemRoles.Administrator) || _currentUser.IsInRole(SystemRoles.Moderator))
        {
            await _auditLogger.LogAsync("GAME_CANCELLED", nameof(Game), gameId,
                GameWriteSupport.ToJson(new { reason }), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await GameViewFactory.LoadDtoAsync(_db, _currentUser, _clock, gameId, cancellationToken);
    }
}


/// <summary>Загрузка фото площадки: изображение сохраняется через IFileStorage, URL пишется в игру.</summary>
public sealed class UpdateGamePhotoHandler : ICommandHandler<UpdateGamePhotoCommand, string>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IFileStorage _fileStorage;
    private readonly IClock _clock;

    public UpdateGamePhotoHandler(IAppDbContext db, ICurrentUser currentUser, IFileStorage fileStorage, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _fileStorage = fileStorage;
        _clock = clock;
    }

    public async Task<string> HandleAsync(UpdateGamePhotoCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == command.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        if (game.OrganizerId != userId && !_currentUser.IsInRole(SystemRoles.Administrator))
            throw AppExceptions.Forbidden("Загружать фото может организатор игры или администратор.");

        if (command.Length <= 0)
            throw AppExceptions.Validation("Файл изображения пуст.");
        if (command.Length > 5 * 1024 * 1024)
            throw AppExceptions.Validation("Максимальный размер фото — 5 МБ.");

        var url = await _fileStorage.SaveImageAsync(command.Content, command.FileName, command.ContentType,
            userId, cancellationToken);
        var sortOrder = await _db.GamePhotos.CountAsync(photo => photo.GameId == game.Id, cancellationToken);
        _db.GamePhotos.Add(new GamePhoto
        {
            GameId = game.Id,
            Url = url,
            SortOrder = sortOrder,
            CreatedAt = _clock.UtcNow
        });
        // Первое фото становится обложкой, дальше организатор может выбрать другое.
        game.CoverImageUrl ??= url;
        game.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return url;
    }
}


public sealed class SetGameCoverHandler : ICommandHandler<SetGameCoverCommand, string>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public SetGameCoverHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<string> HandleAsync(SetGameCoverCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var game = await _db.Games.FirstOrDefaultAsync(item => item.Id == command.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        if (game.OrganizerId != userId && !_currentUser.IsInRole(SystemRoles.Administrator))
            throw AppExceptions.Forbidden("Менять обложку может организатор или администратор.");
        var photo = await _db.GamePhotos.FirstOrDefaultAsync(item =>
            item.Id == command.PhotoId && item.GameId == command.GameId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Фото не найдено.");
        game.CoverImageUrl = photo.Url;
        game.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return photo.Url;
    }
}

public sealed class DeleteGamePhotoHandler : ICommandHandler<DeleteGamePhotoCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IFileStorage _fileStorage;
    private readonly IClock _clock;

    public DeleteGamePhotoHandler(IAppDbContext db, ICurrentUser currentUser, IFileStorage fileStorage,
        IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _fileStorage = fileStorage;
        _clock = clock;
    }

    public async Task HandleAsync(DeleteGamePhotoCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var game = await _db.Games.FirstOrDefaultAsync(item => item.Id == command.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        if (game.OrganizerId != userId && !_currentUser.IsInRole(SystemRoles.Administrator))
            throw AppExceptions.Forbidden("Удалять фото может организатор или администратор.");
        var photo = await _db.GamePhotos.FirstOrDefaultAsync(item =>
            item.Id == command.PhotoId && item.GameId == command.GameId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Фото не найдено.");
        _db.GamePhotos.Remove(photo);
        if (game.CoverImageUrl == photo.Url)
        {
            game.CoverImageUrl = await _db.GamePhotos
                .Where(item => item.GameId == game.Id && item.Id != photo.Id)
                .OrderBy(item => item.SortOrder)
                .Select(item => item.Url)
                .FirstOrDefaultAsync(cancellationToken);
        }

        game.UpdatedAt = _clock.UtcNow;
        var urlToDelete = photo.Url;
        await _db.SaveChangesAsync(cancellationToken);
        await _fileStorage.DeleteAsync(urlToDelete, cancellationToken);
    }
}
