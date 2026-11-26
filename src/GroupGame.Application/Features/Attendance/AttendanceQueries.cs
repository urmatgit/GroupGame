using GroupGame.Application.Abstractions;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Attendance;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Attendance;

/// <summary>Отметки посещаемости игры (доступно авторизованным участникам/организатору).</summary>
public sealed record GetGameAttendanceQuery(Guid GameId) : IQuery<AttendanceSummaryDto>;

public sealed class GetGameAttendanceQueryHandler : IQueryHandler<GetGameAttendanceQuery, AttendanceSummaryDto>
{
    private readonly IAppDbContext _db;

    public GetGameAttendanceQueryHandler(IAppDbContext db) => _db = db;

    public async Task<AttendanceSummaryDto> HandleAsync(GetGameAttendanceQuery query,
        CancellationToken cancellationToken)
    {
        var exists = await _db.Games.AsNoTracking()
            .AnyAsync(game => game.Id == query.GameId, cancellationToken);
        if (!exists) throw GroupGame.Application.Common.AppExceptions.NotFound("Игра не найдена.");

        return await AttendanceMappings.LoadSummaryAsync(_db, query.GameId, cancellationToken);
    }
}
