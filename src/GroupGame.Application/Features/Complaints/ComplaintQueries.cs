using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Complaints;

/// <summary>«Мои жалобы»: жалобы текущего пользователя с фильтром по статусу.</summary>
public sealed record GetMyReportsQuery(int? Page, int? PageSize, ComplaintStatus? Status)
    : IQuery<PagedResult<ComplaintDto>>;

/// <summary>Очередь модерации с фильтрами (сначала новые и в работе).</summary>
public sealed record GetAdminComplaintsQuery(int? Page, int? PageSize, ComplaintStatus? Status,
    ComplaintCategory? Category, ComplaintTargetType? TargetType, string? Search, DateTimeOffset? From,
    DateTimeOffset? To) : IQuery<PagedResult<ComplaintDto>>;

/// <summary>Карточка жалобы с контекстом: жалобщик, объект, история жалоб и санкций.</summary>
public sealed record GetAdminComplaintQuery(Guid ComplaintId) : IQuery<AdminComplaintDetailDto>;

/// <summary>Журнал применённых санкций (админ-раздел «Блокировки»).</summary>
public sealed record GetModerationActionsQuery(int? Page, int? PageSize, Guid? UserId,
    ModerationActionType? Type, bool? ActiveOnly) : IQuery<PagedResult<ComplaintModerationActionDto>>;

public sealed class GetMyReportsQueryHandler
    : IQueryHandler<GetMyReportsQuery, PagedResult<ComplaintDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetMyReportsQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<PagedResult<ComplaintDto>> HandleAsync(GetMyReportsQuery query,
        CancellationToken cancellationToken)
    {
        var reporterUserId = _currentUser.RequireUserId();
        var page = PageQuery.Of(query.Page, query.PageSize);

        var complaints = _db.Complaints.AsNoTracking()
            .Where(complaint => complaint.ReporterUserId == reporterUserId);
        if (query.Status is { } status) complaints = complaints.Where(complaint => complaint.Status == status);

        var total = await complaints.CountAsync(cancellationToken);
        var items = await complaints
            .OrderByDescending(complaint => complaint.CreatedAt)
            .ThenByDescending(complaint => complaint.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(ComplaintMappings.ToDto)
            .ToListAsync(cancellationToken);

        return PagedResult<ComplaintDto>.Create(items, total, page);
    }
}

public sealed class GetAdminComplaintsQueryHandler
    : IQueryHandler<GetAdminComplaintsQuery, PagedResult<ComplaintDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminComplaintsQueryHandler(IAppDbContext db) => _db = db;

    public async Task<PagedResult<ComplaintDto>> HandleAsync(GetAdminComplaintsQuery query,
        CancellationToken cancellationToken)
    {
        var page = PageQuery.Of(query.Page, query.PageSize);
        var complaints = _db.Complaints.AsNoTracking();
        if (query.Status is { } status) complaints = complaints.Where(item => item.Status == status);
        if (query.Category is { } category) complaints = complaints.Where(item => item.Category == category);
        if (query.TargetType is { } targetType) complaints = complaints.Where(item => item.TargetType == targetType);
        if (query.From is { } from) complaints = complaints.Where(item => item.CreatedAt >= from);
        if (query.To is { } to) complaints = complaints.Where(item => item.CreatedAt <= to);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            complaints = complaints.Where(item =>
                EF.Functions.ILike(item.Description, pattern)
                || (item.TargetUser != null
                    && (EF.Functions.ILike(item.TargetUser.FirstName, pattern)
                        || EF.Functions.ILike(item.TargetUser.LastName, pattern)))
                || (item.TargetGame != null && EF.Functions.ILike(item.TargetGame.Name, pattern)));
        }

        var total = await complaints.CountAsync(cancellationToken);
        var items = await complaints
            .OrderBy(item => item.Status == ComplaintStatus.New || item.Status == ComplaintStatus.InReview
                ? 0
                : 1)
            .ThenByDescending(item => item.CreatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(ComplaintMappings.ToDto)
            .ToListAsync(cancellationToken);

        return PagedResult<ComplaintDto>.Create(items, total, page);
    }
}

public sealed class GetAdminComplaintQueryHandler
    : IQueryHandler<GetAdminComplaintQuery, AdminComplaintDetailDto>
{
    private readonly IAppDbContext _db;

    public GetAdminComplaintQueryHandler(IAppDbContext db) => _db = db;

    public Task<AdminComplaintDetailDto> HandleAsync(GetAdminComplaintQuery query,
        CancellationToken cancellationToken) =>
        ComplaintReads.GetDetailAsync(_db, query.ComplaintId, cancellationToken);
}

public sealed class GetModerationActionsQueryHandler
    : IQueryHandler<GetModerationActionsQuery, PagedResult<ComplaintModerationActionDto>>
{
    private readonly IAppDbContext _db;

    public GetModerationActionsQueryHandler(IAppDbContext db) => _db = db;

    public async Task<PagedResult<ComplaintModerationActionDto>> HandleAsync(GetModerationActionsQuery query,
        CancellationToken cancellationToken)
    {
        var page = PageQuery.Of(query.Page, query.PageSize);
        var actions = _db.ModerationActions.AsNoTracking();
        if (query.UserId is { } userId) actions = actions.Where(action => action.UserId == userId);
        if (query.Type is { } type) actions = actions.Where(action => action.Type == type);
        if (query.ActiveOnly == true) actions = actions.Where(action => action.IsActive);

        var total = await actions.CountAsync(cancellationToken);
        var items = await actions
            .OrderByDescending(action => action.CreatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(action => new ComplaintModerationActionDto(action.Id, action.UserId,
                action.User.FirstName + " " + action.User.LastName, action.Type, action.Reason,
                action.ComplaintId, action.StartsAt, action.EndsAt, action.IsActive, action.CreatedAt,
                action.CreatedByUserId))
            .ToListAsync(cancellationToken);

        return PagedResult<ComplaintModerationActionDto>.Create(items, total, page);
    }
}
