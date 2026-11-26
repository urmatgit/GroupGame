using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Admin;

namespace GroupGame.Api.Endpoints.Admin;

/// <summary>Platform system settings (docs/API.md §Админ-панель) — administrator only.</summary>
public sealed class AdminSettingsEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var settings = app.MapApiGroup("admin/settings", "Админ: настройки")
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        settings.MapGet("", async (string? search, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminSettingsQuery, SystemSettingsDto>(
                new GetAdminSettingsQuery(search), cancellationToken)));

        settings.MapPut("", async (UpdateAdminSettingsCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<UpdateAdminSettingsCommand, SystemSettingsDto>(command,
                cancellationToken)));
    }
}

/// <summary>AuditLog browser (docs/API.md §Админ-панель): filters and pagination for moderators.</summary>
public sealed class AdminAuditEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var audit = app.MapApiGroup("admin/audit", "Админ: аудит")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        audit.MapGet("", async (int? page, int? pageSize, Guid? actorUserId, string? entityType,
                string? action, Guid? entityId, DateTimeOffset? from, DateTimeOffset? to,
                IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminAuditQuery, PagedResult<AuditLogDto>>(
                new GetAdminAuditQuery(page, pageSize, actorUserId, entityType, action, entityId, from, to),
                cancellationToken)));
    }
}
