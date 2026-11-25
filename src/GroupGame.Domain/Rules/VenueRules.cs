using GroupGame.Domain.Entities;

namespace GroupGame.Domain.Rules;

/// <summary>
/// Правила площадок: пересечение игровых интервалов и доступность личной площадки.
/// Чистые функции без зависимостей — используются и в API, и в тестах.
/// </summary>
public static class VenueRules
{
    /// <summary>
    /// Две игры пересекаются, если интервалы [startA, endA) и [startB, endB) имеют общее время.
    /// Касание границами (одна заканчивается ровно тогда, когда начинается другая) конфликтом не считается.
    /// </summary>
    public static bool Overlaps(DateTimeOffset startA, DateTimeOffset endA, DateTimeOffset startB,
        DateTimeOffset endB) => startA < endB && startB < endA;

    /// <summary>Может ли пользователь видеть и редактировать площадку: платформенную — да, личную — только владелец.</summary>
    public static bool CanUse(Venue venue, Guid? userId, bool isAdministrator) =>
        isAdministrator || venue.OwnerUserId is null || (userId is not null && venue.OwnerUserId == userId);

    /// <summary>Личная ли это площадка организатора.</summary>
    public static bool IsPersonal(Venue venue) => venue.OwnerUserId is not null;
}