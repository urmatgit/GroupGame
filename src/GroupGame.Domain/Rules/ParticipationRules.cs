using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;

namespace GroupGame.Domain.Rules;

/// <summary>
/// Pure rules for the main list / waitlist FIFO queue. Kept free of persistence so they are
/// covered by fast unit tests (the acceptance criterion "exactly one promotion" lives here).
/// </summary>
public static class ParticipationRules
{
    public const int DefaultCancellationDeadlineHours = 3;
    public const int DefaultMaxPlayers = 12;

    /// <summary>A newcomer takes a main slot only while there is a free place.</summary>
    public static ParticipantStatus DecideInitialStatus(int occupiedMainPlaces, int maxPlayers) =>
        occupiedMainPlaces < maxPlayers ? ParticipantStatus.Main : ParticipantStatus.Waitlist;

    public static int NextQueuePosition(IEnumerable<GameParticipant> participants)
    {
        var max = participants
            .Where(p => p.Status == ParticipantStatus.Waitlist && p.QueuePosition.HasValue)
            .Select(p => p.QueuePosition!.Value)
            .DefaultIfEmpty(0)
            .Max();
        return max + 1;
    }

    /// <summary>
    /// Очередь резерва: сначала игроки с более высокой надёжностью, затем — кто раньше записался.
    /// QueuePosition используется только как детерминированный tie-breaker для одинаковых значений.
    /// </summary>
    public static IReadOnlyList<GameParticipant> OrderWaitlist(IEnumerable<GameParticipant> participants) =>
        participants
            .Where(p => p.Status == ParticipantStatus.Waitlist)
            .OrderByDescending(p => p.User?.Reliability ?? 100)
            .ThenBy(p => p.JoinedAt)
            .ThenBy(p => p.QueuePosition ?? int.MaxValue)
            .ToList();

    /// <summary>
    /// Игрок с самой низкой надёжностью в основном списке, которого можно заменить новичком
    /// с надёжностью 100. Организатор и участники с гостями не вытесняются.
    /// </summary>
    public static GameParticipant? SelectDisplacedByReliability(
        IEnumerable<GameParticipant> participants,
        Guid organizerId,
        int newcomerReliability)
    {
        if (newcomerReliability < 100) return null;
        return participants
            .Where(p => p.Status == ParticipantStatus.Main &&
                        p.UserId != organizerId &&
                        p.GuestCount == 0 &&
                        (p.User?.Reliability ?? 100) < newcomerReliability)
            .OrderBy(p => p.User?.Reliability ?? 100)
            .ThenByDescending(p => p.JoinedAt)
            .ThenBy(p => p.Id)
            .FirstOrDefault();
    }

    /// <summary>
    /// Selects the participant that must be promoted when a main slot is freed.
    /// Users blocked by the organizer are skipped. Returns null when nobody can be promoted.
    /// </summary>
    public static GameParticipant? SelectNextForPromotion(
        IEnumerable<GameParticipant> participants,
        IReadOnlyCollection<Guid>? blockedUserIds = null)
    {
        var blocked = blockedUserIds is null ? new HashSet<Guid>() : new HashSet<Guid>(blockedUserIds);
        return OrderWaitlist(participants).FirstOrDefault(p => !blocked.Contains(p.UserId));
    }

    /// <summary>Compacts the waitlist to a dense 1..N sequence after a removal or a promotion.</summary>
    public static void NormalizeQueuePositions(IEnumerable<GameParticipant> participants)
    {
        var position = 1;
        foreach (var participant in OrderWaitlist(participants))
        {
            participant.QueuePosition = position++;
        }
    }

    public static DateTimeOffset CancellationDeadline(DateTimeOffset startUtc, int deadlineHours) =>
        startUtc.AddHours(-deadlineHours);
}
