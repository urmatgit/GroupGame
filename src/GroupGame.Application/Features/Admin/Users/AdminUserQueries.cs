using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Admin.Users;

/// <summary>Список пользователей с фильтрами (?search=&amp;role=&amp;status=&amp;page=&amp;pageSize=).</summary>
public sealed record GetAdminUsersQuery(string? Search, string? Role, AccountStatus? Status, PageQuery Paging)
    : IQuery<PagedResult<AdminUserListItemDto>>;

/// <summary>Карточка пользователя для админ-панели.</summary>
public sealed record GetAdminUserDetailsQuery(Guid UserId) : IQuery<AdminUserDetailsDto>;

public sealed class GetAdminUsersQueryHandler :
    IQueryHandler<GetAdminUsersQuery, PagedResult<AdminUserListItemDto>>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public GetAdminUsersQueryHandler(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PagedResult<AdminUserListItemDto>> HandleAsync(GetAdminUsersQuery query,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var source = _db.Users.AsNoTracking().AsQueryable();

        if (query.Status is { } status)
        {
            source = source.Where(user => user.Status == status);
        }
        else
        {
            source = source.Where(user => user.Status != AccountStatus.Deleted);
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var role = query.Role.Trim();
            if (!SystemRoles.All.Contains(role))
                throw AppExceptions.Validation($"Неизвестная роль «{role}».");

            source = source.Where(user => user.Roles.Any(link => link.Role.Name == role));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            source = source.Where(user => user.Email.ToLower().Contains(term)
                                          || user.FirstName.ToLower().Contains(term)
                                          || user.LastName.ToLower().Contains(term)
                                          || (user.PhoneNumber != null && user.PhoneNumber.Contains(term)));
        }

        var total = await source.CountAsync(cancellationToken);
        if (total == 0) return PagedResult<AdminUserListItemDto>.Empty(query.Paging);

        var rows = await source
            .OrderByDescending(user => user.CreatedAt)
            .Skip(query.Paging.Skip)
            .Take(query.Paging.PageSize)
            .Select(user => new
            {
                user.Id,
                user.Email,
                user.FirstName,
                user.LastName,
                user.Status,
                user.EmailConfirmedAt,
                user.PhoneConfirmedAt,
                user.CreatedAt,
                user.LastLoginAt,
                CityName = user.City != null ? user.City.Name : null
            })
            .ToListAsync(cancellationToken);

        var ids = rows.Select(row => row.Id).ToList();
        var roles = await _db.UserRoles.AsNoTracking()
            .Where(link => ids.Contains(link.UserId))
            .Select(link => new { link.UserId, Name = link.Role.Name })
            .ToListAsync(cancellationToken);

        // Same attendance KPIs as the user detail card: gamesPlayed = attended/no-show/excused marks,
        // attendanceRate = attended / played. Batch by all listed users to avoid N+1.
        var attendanceRows = await _db.GameAttendances.AsNoTracking()
            .Where(mark => ids.Contains(mark.UserId))
            .GroupBy(mark => new { mark.UserId, mark.Status })
            .Select(group => new { group.Key.UserId, group.Key.Status, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var attendanceByUser = attendanceRows
            .GroupBy(row => row.UserId)
            .ToDictionary(group => group.Key,
                group => group.ToDictionary(row => row.Status, row => row.Count));

        // Тариф и срок подписки для колонок «Подписка» / «Действует до».
        var subscriptionRows = await _db.Subscriptions.AsNoTracking()
            .Where(subscription => ids.Contains(subscription.UserId)
                                   && (subscription.Status == SubscriptionStatus.Active
                                       || subscription.Status == SubscriptionStatus.Suspended))
            .Select(subscription => new
            {
                subscription.UserId,
                subscription.Id,
                PlanCode = subscription.Plan.Code,
                PlanName = subscription.Plan.Name,
                subscription.Status,
                subscription.CurrentPeriodStart,
                subscription.CurrentPeriodEnd,
                subscription.AutoRenew,
                subscription.Provider
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(row =>
            {
                var selected = subscriptionRows
                    .Where(subscription => subscription.UserId == row.Id)
                    .OrderByDescending(subscription => subscription.Status == SubscriptionStatus.Active
                                                       && subscription.CurrentPeriodEnd > now)
                    .ThenByDescending(subscription => subscription.CurrentPeriodEnd)
                    .FirstOrDefault();
                var subscription = selected is null
                    ? null
                    : new AdminSubscriptionInfoDto(selected.Id, selected.PlanCode, selected.PlanName,
                        selected.Status, selected.CurrentPeriodStart, selected.CurrentPeriodEnd,
                        selected.AutoRenew, selected.Provider);

                var byStatus = attendanceByUser.GetValueOrDefault(row.Id)
                               ?? new Dictionary<AttendanceStatus, int>();
                var attended = byStatus.GetValueOrDefault(AttendanceStatus.Attended);
                var noShow = byStatus.GetValueOrDefault(AttendanceStatus.NoShow);
                var excused = byStatus.GetValueOrDefault(AttendanceStatus.Excused);
                var gamesPlayed = attended + noShow + excused;
                var attendanceRate = gamesPlayed == 0
                    ? 1.0
                    : Math.Round(attended / (double)gamesPlayed, 3);

                return new AdminUserListItemDto(
                    row.Id,
                    row.Email,
                    row.FirstName,
                    row.LastName,
                    AdminUserReader.BuildDisplayName(row.FirstName, row.LastName),
                    row.Status,
                    roles.Where(link => link.UserId == row.Id).Select(link => link.Name).OrderBy(name => name)
                        .ToList(),
                    row.EmailConfirmedAt is not null,
                    row.PhoneConfirmedAt is not null,
                    row.CreatedAt,
                    row.LastLoginAt,
                    row.CityName,
                    gamesPlayed,
                    attendanceRate,
                    noShow,
                    subscription?.PlanCode,
                    subscription);
            })
            .ToList();

        return PagedResult<AdminUserListItemDto>.Create(items, total, query.Paging);
    }
}

public sealed class GetAdminUserDetailsQueryHandler : IQueryHandler<GetAdminUserDetailsQuery, AdminUserDetailsDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public GetAdminUserDetailsQueryHandler(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public Task<AdminUserDetailsDto> HandleAsync(GetAdminUserDetailsQuery query,
        CancellationToken cancellationToken) =>
        AdminUserReader.ReadDetailsAsync(_db, _clock, query.UserId, cancellationToken);
}
