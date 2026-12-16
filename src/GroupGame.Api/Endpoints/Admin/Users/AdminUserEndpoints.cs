using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Admin.Users;
using GroupGame.Domain.Enums;

namespace GroupGame.Api.Endpoints.Admin.Users;

/// <summary>Управление пользователями в админ-панели (docs/API.md «Админ-панель»).</summary>
public sealed class AdminUserEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("admin/users", "Admin.Users")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        group.MapGet("",
                async (string? search, string? role, AccountStatus? status, int? page, int? pageSize,
                    IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetAdminUsersQuery,
                        PagedResult<AdminUserListItemDto>>(
                        new GetAdminUsersQuery(search, role, status, PageQuery.Of(page, pageSize)),
                        cancellationToken)))
            .WithName("AdminUsersList")
            .WithSummary("Список пользователей с фильтрами (?search=&role=&status=&page=&pageSize=)");

        group.MapGet("/{id:guid}",
                async (Guid id, IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetAdminUserDetailsQuery, AdminUserDetailsDto>(
                        new GetAdminUserDetailsQuery(id), cancellationToken)))
            .WithName("AdminUsersGet")
            .WithSummary("Карточка пользователя");

        group.MapPost("/{id:guid}/confirm-email",
                async (Guid id, ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<ConfirmUserEmailCommand, AdminUserDetailsDto>(
                        new ConfirmUserEmailCommand(id), cancellationToken)))
            .WithName("AdminUsersConfirmEmail")
            .WithSummary("Подтвердить email пользователя (модератор/администратор)");

        group.MapPost("/{id:guid}/confirm-phone",
                async (Guid id, ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<ConfirmUserPhoneCommand, AdminUserDetailsDto>(
                        new ConfirmUserPhoneCommand(id), cancellationToken)))
            .WithName("AdminUsersConfirmPhone")
            .WithSummary("Подтвердить телефон пользователя (модератор/администратор)");

        group.MapPut("/{id:guid}/status",
                async (Guid id, ChangeUserStatusCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<ChangeUserStatusCommand, AdminUserDetailsDto>(
                        command with { UserId = id }, cancellationToken)))
            .WithName("AdminUsersChangeStatus")
            .WithSummary("Смена статуса аккаунта (Active/Suspended/Blocked)");

        group.MapPut("/{id:guid}/roles",
                async (Guid id, ChangeUserRolesCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<ChangeUserRolesCommand, AdminUserRolesDto>(
                        command with { UserId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator)
            .WithName("AdminUsersChangeRoles")
            .WithSummary("Смена ролей пользователя (только Administrator)");
    }
}
