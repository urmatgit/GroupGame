using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Features.Admin;

namespace GroupGame.Api.Endpoints.Admin;

/// <summary>Platform system settings (docs/API.md §Админ-панель) — administrator only.</summary>
public sealed class AdminSettingsEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var settings = app.MapApiGroup("admin/settings", "Админ: настройки")
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        settings.MapGet("", async (string? search, AdminSettingsService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAsync(search, cancellationToken)));

        settings.MapPut("", async (UpdateSystemSettingsRequest request, AdminSettingsService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdateAsync(request, cancellationToken)));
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
                AdminAuditService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAsync(GroupGame.Application.Common.PageQuery.Of(page, pageSize),
                actorUserId, entityType, action, entityId, from, to, cancellationToken)));
    }
}
