using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Admin.Users;
using GroupGame.Domain.Enums;

namespace GroupGame.Api.Endpoints.Admin.Users;

/// <summary>Administrator/moderation user management (docs/API.md «Админ-панель»).</summary>
public sealed class AdminUserEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("admin/users", "Admin.Users")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        group.MapGet("",
                async (string? search, string? role, AccountStatus? status, int? page, int? pageSize,
                    AdminUserService service, CancellationToken cancellationToken) =>
                {
                    var result = await service.ListAsync(new AdminUsersQuery(search, role, status),
                        PageQuery.Of(page, pageSize), cancellationToken);
                    return Results.Ok(result);
                })
            .WithName("AdminUsersList")
            .WithSummary("Список пользователей с фильтрами (?search=&role=&status=&page=&pageSize=)");

        group.MapGet("/{id:guid}",
                async (Guid id, AdminUserService service, CancellationToken cancellationToken) =>
                    Results.Ok(await service.GetDetailsAsync(id, cancellationToken)))
            .WithName("AdminUsersGet")
            .WithSummary("Карточка пользователя");

        group.MapPut("/{id:guid}/status",
                async (Guid id, ChangeUserStatusRequest request, AdminUserService service,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await service.ChangeStatusAsync(id, request, cancellationToken)))
            .WithName("AdminUsersChangeStatus")
            .WithSummary("Смена статуса аккаунта (Active/Suspended/Blocked)");

        group.MapPut("/{id:guid}/roles",
                async (Guid id, ChangeUserRolesRequest request, AdminUserService service,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await service.ChangeRolesAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator)
            .WithName("AdminUsersChangeRoles")
            .WithSummary("Смена ролей пользователя (только Administrator)");
    }
}
