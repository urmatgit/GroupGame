using GroupGame.Domain.Common;
using GroupGame.Domain.Enums;

namespace GroupGame.Domain.Entities;

public class Game : AuditableEntity
{
    public Guid OrganizerId { get; set; }
    public User Organizer { get; set; } = null!;
    public Guid SportId { get; set; }
    public Sport Sport { get; set; } = null!;
    public Guid? VenueId { get; set; }
    public Venue? Venue { get; set; }
    public Guid? LevelId { get; set; }
    public SportLevel? Level { get; set; }
    public Guid? CityId { get; set; }
    public City? City { get; set; }

    public string Name { get; set; } = null!;
    public string? CustomAddress { get; set; }
    public DateTimeOffset StartDateTimeUtc { get; set; }
    public DateTimeOffset EndDateTimeUtc { get; set; }
    public string TimeZoneId { get; set; } = "UTC";
    public int MaxPlayers { get; set; }
    /// <summary>Минимум участников для проведения игры (0 — не проверять).</summary>
    public int MinParticipants { get; set; }
    /// <summary>Максимум игроков, которых один пользователь может записать вместе с собой (n).</summary>
    public int MaxPlayersPerBooking { get; set; } = 1;
    public decimal PriceAmount { get; set; }
    public string Currency { get; set; } = "RUB";
    public string? Description { get; set; }
    public string? Rules { get; set; }
    /// <summary>Формат события: игра/тренировка/отдых/встреча/турнир (универсальная платформа).</summary>
    public GameFormat Format { get; set; } = GameFormat.Game;
    /// <summary>Турнир: максимальное число команд (null — не турнир).</summary>
    public int? MaxTeams { get; set; }
    /// <summary>Турнир: максимальный размер одной команды (n игроков вместе с капитаном).</summary>
    public int? MaxTeamSize { get; set; }
    /// <summary>Турнир: могут ли игроки создавать собственные команды.</summary>
    public bool AllowPlayerTeams { get; set; } = true;
    /// <summary>Турнирные команды в JSON: id, название, капитан и список участников.</summary>
    public string? TeamsJson { get; set; }
    /// <summary>Обложка/фото площадки, загруженное организатором (URL).</summary>
    public string? CoverImageUrl { get; set; }
    public GameVisibility Visibility { get; set; } = GameVisibility.Public;
    public int CancellationDeadlineHours { get; set; } = 3;
    public GameStatus Status { get; set; } = GameStatus.Draft;
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? RatingsOpenAt { get; set; }
    public Guid? TemplateId { get; set; }
    public GameTemplate? Template { get; set; }

    public ICollection<GameParticipant> Participants { get; set; } = new List<GameParticipant>();
    /// <summary>Фотографии площадки (первая/выбранная — обложка в каталоге).</summary>
    public ICollection<GamePhoto> Photos { get; set; } = new List<GamePhoto>();
    public ICollection<GameHistory> History { get; set; } = new List<GameHistory>();
    public ICollection<GameAttendance> Attendance { get; set; } = new List<GameAttendance>();

    public int DurationMinutes => (int)Math.Round((EndDateTimeUtc - StartDateTimeUtc).TotalMinutes);
    public DateTimeOffset CancellationDeadline => StartDateTimeUtc.AddHours(-CancellationDeadlineHours);
    public bool IsFree => PriceAmount <= 0;
    public bool HasStarted(DateTimeOffset now) => StartDateTimeUtc <= now;
    public bool IsFinished(DateTimeOffset now) => EndDateTimeUtc <= now;
    public bool IsCancelled => Status == GameStatus.Cancelled;

    /// <summary>A game accepts new participants only while it is open/full and has not started yet.</summary>
    public bool AcceptsParticipants(DateTimeOffset now) =>
        (Status == GameStatus.Open || Status == GameStatus.Full) && StartDateTimeUtc > now;

    public bool IsSelfCancellationAllowed(DateTimeOffset now) => now < CancellationDeadline;

    /// <summary>Server-side recalculation of the recruitment status — clients must never set it.</summary>
    public GameStatus CalculateStatus(int mainCount)
    {
        if (Status is GameStatus.Cancelled or GameStatus.Completed or GameStatus.InProgress or GameStatus.Draft)
        {
            return Status;
        }

        return mainCount >= MaxPlayers ? GameStatus.Full : GameStatus.Open;
    }

    public bool RatingsAreOpen(DateTimeOffset now, int ratingWindowHours)
    {
        if (Status != GameStatus.Completed) return false;
        var openedAt = RatingsOpenAt ?? CompletedAt?.AddHours(ratingWindowHours);
        return openedAt is not null && now >= openedAt;
    }
}

public class GamePhoto : Entity
{
    public Guid GameId { get; set; }
    public Game Game { get; set; } = null!;
    public string Url { get; set; } = null!;
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class GameParticipant : AuditableEntity
{
    public Guid GameId { get; set; }
    public Game Game { get; set; } = null!;
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public ParticipantStatus Status { get; set; } = ParticipantStatus.Waitlist;
    /// <summary>FIFO position inside the waitlist (1-based); null for main-list participants.</summary>
    public int? QueuePosition { get; set; }
    /// <summary>Сколько дополнительных игроков записано вместе с участником (0 — только сам).</summary>
    public int GuestCount { get; set; }
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LeftAt { get; set; }
    public string? CancellationReason { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public bool IsLateCancellation { get; set; }

    public bool IsActive => Status is ParticipantStatus.Main or ParticipantStatus.Waitlist;
}

public class GameParticipantHistory : Entity
{
    public Guid GameId { get; set; }
    public Game Game { get; set; } = null!;
    public Guid UserId { get; set; }
    public ParticipantStatus? FromStatus { get; set; }
    public ParticipantStatus ToStatus { get; set; }
    public int? QueuePosition { get; set; }
    public Guid? ChangedByUserId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class GameAttendance : Entity
{
    public Guid GameId { get; set; }
    public Game Game { get; set; } = null!;
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public Guid MarkedByUserId { get; set; }
    public AttendanceStatus Status { get; set; }
    /// <summary>Оплатил ли участник участие (по умолчанию — да).</summary>
    public bool IsPaid { get; set; } = true;
    public string? Comment { get; set; }
    public DateTimeOffset MarkedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class GameHistory : Entity
{
    public Guid GameId { get; set; }
    public Game Game { get; set; } = null!;
    public GameChangeType ChangeType { get; set; }
    public string Description { get; set; } = null!;
    public Guid? ChangedByUserId { get; set; }
    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class GameTemplate : AuditableEntity
{
    public Guid OrganizerId { get; set; }
    public User Organizer { get; set; } = null!;
    public Guid SportId { get; set; }
    public Sport Sport { get; set; } = null!;
    public Guid? VenueId { get; set; }
    public Venue? Venue { get; set; }
    public Guid? LevelId { get; set; }
    public SportLevel? Level { get; set; }
    public Guid? CityId { get; set; }
    public City? City { get; set; }

    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public string? Rules { get; set; }
    public string? CustomAddress { get; set; }
    public int DurationMinutes { get; set; } = 120;
    public TimeOnly StartTimeLocal { get; set; }
    public RecurrenceType Recurrence { get; set; } = RecurrenceType.Weekly;
    /// <summary>Bit mask: bit 0 = Monday ... bit 6 = Sunday (ISO weekdays).</summary>
    public int DaysOfWeek { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public int? OccurrencesCount { get; set; }
    public string TimeZoneId { get; set; } = "Europe/Moscow";
    public int MaxPlayers { get; set; }
    public decimal PriceAmount { get; set; }
    public string Currency { get; set; } = "RUB";
    public int CancellationDeadlineHours { get; set; } = 3;
    public GameVisibility Visibility { get; set; } = GameVisibility.Public;
    public TemplateStatus Status { get; set; } = TemplateStatus.Active;
    public DateOnly? GeneratedUntil { get; set; }
    public DateTimeOffset? PausedAt { get; set; }

    public ICollection<Game> Games { get; set; } = new List<Game>();
}
