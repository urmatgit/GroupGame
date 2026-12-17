using GroupGame.Domain.Enums;

namespace GroupGame.Domain.Rules;

/// <summary>Результат пересчёта надёжности по истории посещаемости.</summary>
public sealed record ReliabilityState(
    int Reliability,
    int ConsecutiveAttended,
    int ConsecutiveNoShow,
    bool BlacklistTriggered);

/// <summary>
/// Надёжность игрока (0..100). Старт — 100.
/// <list type="bullet">
/// <item>Неявка (NoShow): −10, серия посещений сбрасывается.</item>
/// <item>3 неявки подряд или надёжность ниже 71 — игрок попадает в чёрный список.</item>
/// <item>Каждые 3 посещения подряд (Attended): +10, максимум 100.</item>
/// <item>Уважительная причина (Excused) не меняет надёжность и серии.</item>
/// </list>
/// </summary>
public static class ReliabilityRules
{
    public const int InitialReliability = 100;
    public const int MinimumReliability = 0;
    public const int MaximumReliability = 100;
    public const int NoShowPenalty = 10;
    public const int AttendedBonus = 10;
    public const int ConsecutiveNoShowLimit = 3;
    public const int ConsecutiveAttendedForBonus = 3;
    public const int BlacklistThreshold = 71;

    public static ReliabilityState Recalculate(IEnumerable<AttendanceStatus> history)
    {
        var reliability = InitialReliability;
        var attendedStreak = 0;
        var noShowStreak = 0;

        foreach (var status in history)
        {
            switch (status)
            {
                case AttendanceStatus.Attended:
                    noShowStreak = 0;
                    attendedStreak++;
                    if (attendedStreak == ConsecutiveAttendedForBonus)
                    {
                        reliability = Math.Min(MaximumReliability, reliability + AttendedBonus);
                        attendedStreak = 0;
                    }
                    break;

                case AttendanceStatus.NoShow:
                    attendedStreak = 0;
                    noShowStreak++;
                    reliability = Math.Max(MinimumReliability, reliability - NoShowPenalty);
                    break;

                case AttendanceStatus.Excused:
                    break;
            }
        }

        // Блокировка определяется текущим состоянием, а не любым эпизодом истории:
        // после восстановления надёжности и снятия блокировки админом игрок не блокируется снова.
        var blacklistTriggered = noShowStreak >= ConsecutiveNoShowLimit || reliability < BlacklistThreshold;

        return new ReliabilityState(reliability, attendedStreak, noShowStreak, blacklistTriggered);
    }
}
