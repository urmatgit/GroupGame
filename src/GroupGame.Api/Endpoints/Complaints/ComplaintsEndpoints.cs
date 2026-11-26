using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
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

        complaints.MapPost("", async (CreateComplaintCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            var created = await dispatcher.SendAsync<CreateComplaintCommand, ComplaintDto>(command,
                cancellationToken);
            return Results.Created($"/api/complaints/{created.Id}", created);
        });

        var reports = app.MapApiGroup("my-reports", "Жалобы")
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser);

        reports.MapGet("", async (int? page, int? pageSize, ComplaintStatus? status,
                IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetMyReportsQuery, PagedResult<ComplaintDto>>(
                new GetMyReportsQuery(page, pageSize, status), cancellationToken)));
    }
}

/// <summary>
/// Moderation queue (docs/API.md §Админ-панель): list with filters, complaint card with context and
/// the decision endpoint that applies the sanction. Moderator policy for the queue; the decision handler
/// additionally enforces that permanent blocks are an administrator-only action.
/// </summary>
public sealed class AdminComplaintsEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var complaints = app.MapApiGroup("admin/complaints", "Админ: жалобы")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        complaints.MapGet("", async (int? page, int? pageSize, ComplaintStatus? status,
                ComplaintCategory? category, ComplaintTargetType? targetType, string? search,
                DateTimeOffset? from, DateTimeOffset? to, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminComplaintsQuery, PagedResult<ComplaintDto>>(
                new GetAdminComplaintsQuery(page, pageSize, status, category, targetType, search, from, to),
                cancellationToken)));

        complaints.MapGet("/{id:guid}", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminComplaintQuery, AdminComplaintDetailDto>(
                new GetAdminComplaintQuery(id), cancellationToken)));

        complaints.MapPut("/{id:guid}", async (Guid id, ResolveComplaintCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<ResolveComplaintCommand, AdminComplaintDetailDto>(
                command with { ComplaintId = id }, cancellationToken)));

        var actions = app.MapApiGroup("admin/moderation-actions", "Админ: блокировки")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        actions.MapGet("", async (int? page, int? pageSize, Guid? userId, ModerationActionType? type,
                bool? activeOnly, IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetModerationActionsQuery,
                PagedResult<ComplaintModerationActionDto>>(
                new GetModerationActionsQuery(page, pageSize, userId, type, activeOnly), cancellationToken)));
    }
}
