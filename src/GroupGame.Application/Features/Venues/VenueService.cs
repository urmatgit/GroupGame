using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Venues;

/// <summary>
/// Единая серверная проверка «зал свободен на интервал»: пересечения по времени с существующими играми.
/// Используется запросом availability площадок и командами создания/изменения игры.
/// </summary>
public static class VenueAvailabilityGuard
{
    public static async Task<IReadOnlyList<VenueConflictDto>> FindConflictsAsync(IAppDbContext db, Guid venueId,
        DateTimeOffset startUtc, DateTimeOffset endUtc, Guid? excludeGameId, CancellationToken cancellationToken)
    {
        var conflicts = await db.Games.AsNoTracking()
            .Where(game => game.VenueId == venueId
                           && game.Status != GameStatus.Cancelled
                           && game.Status != GameStatus.Completed
                           && (excludeGameId == null || game.Id != excludeGameId)
                           && game.StartDateTimeUtc < endUtc
                           && game.EndDateTimeUtc > startUtc)
            .OrderBy(game => game.StartDateTimeUtc)
            .Select(game => new VenueConflictDto(game.Id, game.Name, game.StartDateTimeUtc, game.EndDateTimeUtc))
            .ToListAsync(cancellationToken);

        return conflicts;
    }

    /// <summary>Бросает 409 VENUE_TIME_CONFLICT, если на площадке уже есть игра на этом интервале.</summary>
    public static async Task EnsureAvailableAsync(IAppDbContext db, Guid venueId, DateTimeOffset startUtc,
        DateTimeOffset endUtc, Guid? excludeGameId, CancellationToken cancellationToken)
    {
        var conflicts = await FindConflictsAsync(db, venueId, startUtc, endUtc, excludeGameId, cancellationToken);
        if (conflicts.Count == 0) return;

        var first = conflicts[0];
        throw GroupGame.Application.Common.AppExceptions.Conflict(
            $"На площадке уже есть игра в это время: «{first.GameName}» " +
            $"({first.StartUtc:u} — {first.EndUtc:u}). Выберите другое время или другую площадку.",
            GroupGame.Application.Common.ErrorCodes.VenueTimeConflict);
    }
}
