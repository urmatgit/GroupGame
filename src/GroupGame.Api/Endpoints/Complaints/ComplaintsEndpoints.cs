using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Complaints;
using GroupGame.Domain.Enums;

namespace GroupGame.Api.Endpoints.Complaints;

/// <summary>User complaints and «Мои жалобы» (docs/API.md §blacklist/жалобы).</summary>
public sealed class ComplaintsEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var complaints = app.MapApiGroup("complaints", "Жалобы")
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser);

        complaints.MapPost("", async (CreateComplaintRequest request, ICurrentUser currentUser,
                ComplaintService service, CancellationToken cancellationToken) =>
        {
            var created = await service.CreateAsync(currentUser.RequireUserId(), request, cancellationToken);
            return Results.Created($"/api/complaints/{created.Id}", created);
        });

        var reports = app.MapApiGroup("my-reports", "Жалобы")
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser);

        reports.MapGet("", async (int? page, int? pageSize, ComplaintStatus? status, ICurrentUser currentUser,
                ComplaintService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetMyAsync(currentUser.RequireUserId(), PageQuery.Of(page, pageSize), status,
                cancellationToken)));
    }
}

/// <summary>
/// Moderation queue (docs/API.md §Админ-панель): list with filters, complaint card with context and
/// the decision endpoint that applies the sanction. Moderator for everything except the decision rights
/// checked inside the handler (permanent blocks are Administrator-only).
/// </summary>
public sealed class AdminComplaintsEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var complaints = app.MapApiGroup("admin/complaints", "Админ: жалобы")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        complaints.MapGet("", async (int? page, int? pageSize, ComplaintStatus? status,
                ComplaintCategory? category, ComplaintTargetType? targetType, string? search,
                DateTimeOffset? from, DateTimeOffset? to, ComplaintModerationService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetQueueAsync(PageQuery.Of(page, pageSize), status, category, targetType,
                search, from, to, cancellationToken)));

        complaints.MapGet("/{id:guid}", async (Guid id, ComplaintModerationService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetDetailAsync(id, cancellationToken)));

        complaints.MapPut("/{id:guid}", async (Guid id, ResolveComplaintRequest request,
                ComplaintModerationService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.ResolveAsync(id, request, cancellationToken)));

        var actions = app.MapApiGroup("admin/moderation-actions", "Админ: блокировки")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        actions.MapGet("", async (int? page, int? pageSize, Guid? userId, ModerationActionType? type,
                bool? activeOnly, ComplaintModerationService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetModerationActionsAsync(PageQuery.Of(page, pageSize), userId, type,
                activeOnly, cancellationToken)));
    }
}
