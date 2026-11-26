using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Blacklist;

namespace GroupGame.Api.Endpoints.Blacklist;

/// <summary>
/// Personal blacklist of the authenticated organizer (docs/API.md §blacklist) and the staff-wide
/// journal of all personal block entries (admin panel «Блокировки», ТЗ §18).
/// </summary>
public sealed class BlacklistEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var blacklist = app.MapApiGroup("blacklist", "Blacklist")
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser);

        blacklist.MapGet("", async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetBlacklistQuery, IReadOnlyList<BlacklistEntryDto>>(
                new GetBlacklistQuery(), cancellationToken)));

        blacklist.MapPost("", async (AddBlacklistEntryCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            var created = await dispatcher.SendAsync<AddBlacklistEntryCommand, BlacklistEntryDto>(command,
                cancellationToken);
            return Results.Created($"/api/blacklist/{created.Id}", created);
        });

        blacklist.MapDelete("/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync(new RemoveBlacklistEntryCommand(id), cancellationToken);
            return Results.NoContent();
        });

        MapAdminEndpoints(app);
    }

    /// <summary>Read-only journal for Moderator/Administrator plus the ability to lift a block.</summary>
    private static void MapAdminEndpoints(IEndpointRouteBuilder app)
    {
        var admin = app.MapApiGroup("admin/blacklist", "Админ: блокировки")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        admin.MapGet("", async (int? page, int? pageSize, string? search, Guid? organizerId,
                Guid? blockedUserId, IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminBlacklistQuery,
                PagedResult<AdminBlacklistEntryDto>>(
                new GetAdminBlacklistQuery(page, pageSize, search, organizerId, blockedUserId),
                cancellationToken)));

        admin.MapDelete("/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync(new RemoveAdminBlacklistEntryCommand(id), cancellationToken);
            return Results.NoContent();
        });
    }
}
