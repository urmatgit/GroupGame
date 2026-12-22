using GroupGame.Application.Abstractions;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Attendance;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Attendance;

/// <summary>Отметки посещаемости завершённой игры (только организатор или staff).</summary>
public sealed record GetGameAttendanceQuery(Guid GameId) : IQuery<AttendanceSummaryDto>;

public sealed class GetGameAttendanceQueryHandler : IQueryHandler<GetGameAttendanceQuery, AttendanceSummaryDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetGameAttendanceQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<AttendanceSummaryDto> HandleAsync(GetGameAttendanceQuery query,
        CancellationToken cancellationToken)
    {
        var game = await _db.Games.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == query.GameId, cancellationToken);
        if (game is null)
            throw GroupGame.Application.Common.AppExceptions.NotFound("Игра не найдена.");

        // Содержит комментарии и признаки оплаты — доступ только организатору/администратору/модератору.
        AttendanceAccess.EnsureOrganizerOrStaff(game, _currentUser);

        return await AttendanceMappings.LoadSummaryAsync(_db, query.GameId, cancellationToken);
    }
}
