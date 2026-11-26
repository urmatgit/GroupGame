using GroupGame.Application.Abstractions;
using GroupGame.Application.Cqrs;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Identity;

/// <summary>Активные сессии текущего пользователя (экран «Безопасность»).</summary>
public sealed record GetSessionsQuery : IQuery<IReadOnlyList<SessionDto>>;

public sealed class GetSessionsQueryHandler : IQueryHandler<GetSessionsQuery, IReadOnlyList<SessionDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public GetSessionsQueryHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<IReadOnlyList<SessionDto>> HandleAsync(GetSessionsQuery query,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;

        return await _db.UserSessions.AsNoTracking()
            .Where(session => session.UserId == userId
                              && session.RevokedAt == null
                              && session.RefreshTokenExpiresAt > now)
            .OrderByDescending(session => session.LastUsedAt)
            .Select(session => new SessionDto(session.Id, session.CreatedAt, session.LastUsedAt,
                session.RefreshTokenExpiresAt, session.DeviceName, session.IpAddress, session.UserAgent,
                true, session.RevokedAt))
            .ToListAsync(cancellationToken);
    }
}
