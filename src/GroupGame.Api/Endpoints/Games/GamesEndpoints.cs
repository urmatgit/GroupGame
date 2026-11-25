using GroupGame.Api.Infrastructure;
using GroupGame.Application.Features.Games;

namespace GroupGame.Api.Endpoints.Games;

/// <summary>Games catalog, CRUD, cancellation, participants and the change history.</summary>
public sealed class GamesEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var games = app.MapApiGroup("games", "Games");

        games.MapGet("", async ([AsParameters] GameCatalogQuery query, GameReadService read,
                CancellationToken cancellationToken) =>
            {
                var result = await read.GetCatalogAsync(query, cancellationToken);
                return Results.Ok(result);
            })
            .AllowAnonymous()
            .WithName("GetGames")
            .WithSummary("Каталог игр с фильтрами, сортировкой и пагинацией");

        games.MapPost("", async (CreateGameRequest request, CreateGameHandler handler,
                CancellationToken cancellationToken) =>
            {
                var game = await handler.HandleAsync(request, cancellationToken);
                return Results.Created($"/api/games/{game.Id}", game);
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("CreateGame")
            .WithSummary("Создать игру (требуется право CREATE_GAME)");

        games.MapGet("/{id:guid}", async (Guid id, GameReadService read, CancellationToken cancellationToken) =>
                Results.Ok(await read.GetByIdAsync(id, cancellationToken)))
            .AllowAnonymous()
            .WithName("GetGame")
            .WithSummary("Карточка игры");

        games.MapPut("/{id:guid}", async (Guid id, UpdateGameRequest request, UpdateGameHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UpdateGame")
            .WithSummary("Редактирование игры организатором");

        games.MapPost("/{id:guid}/cancel", async (Guid id, CancelGameRequest request, CancelGameHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("CancelGame")
            .WithSummary("Отменить игру с уведомлением участников");

        games.MapGet("/{id:guid}/participants", async (Guid id, GameReadService read,
                CancellationToken cancellationToken) =>
                Results.Ok(await read.GetParticipantsAsync(id, cancellationToken)))
            .AllowAnonymous()
            .WithName("GetGameParticipants")
            .WithSummary("Участники основного списка и резерва");

        games.MapGet("/{id:guid}/history", async (Guid id, GameReadService read,
                CancellationToken cancellationToken) =>
                Results.Ok(await read.GetHistoryAsync(id, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameHistory")
            .WithSummary("История изменений игры");
    }
}
