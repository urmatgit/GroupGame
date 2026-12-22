using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Games;

namespace GroupGame.Api.Endpoints.Games;

/// <summary>Games catalog, CRUD, cancellation, participants and the change history.</summary>
public sealed class GamesEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var games = app.MapApiGroup("games", "Games");

        games.MapGet("", async ([AsParameters] GameCatalogQuery filter, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            {
                var result = await dispatcher.QueryAsync<GetGamesQuery, PagedResult<GameDto>>(
                    new GetGamesQuery(filter), cancellationToken);
                return Results.Ok(result);
            })
            .AllowAnonymous()
            .WithName("GetGames")
            .WithSummary("Каталог игр с фильтрами, сортировкой и пагинацией");

        games.MapPost("", async (CreateGameCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            {
                var game = await dispatcher.SendAsync<CreateGameCommand, GameDto>(command, cancellationToken);
                return Results.Created($"/api/games/{game.Id}", game);
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("CreateGame")
            .WithSummary("Создать игру (требуется право CREATE_GAME)");

        games.MapGet("/{id:guid}", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.QueryAsync<GetGameQuery, GameDto>(
                    new GetGameQuery(id), cancellationToken)))
            .AllowAnonymous()
            .WithName("GetGame")
            .WithSummary("Карточка игры");

        games.MapPut("/{id:guid}", async (Guid id, UpdateGameCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.SendAsync<UpdateGameCommand, GameDto>(
                    command with { GameId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UpdateGame")
            .WithSummary("Редактирование игры организатором");

        games.MapPost("/{id:guid}/cancel", async (Guid id, CancelGameCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.SendAsync<CancelGameCommand, GameDto>(
                    command with { GameId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("CancelGame")
            .WithSummary("Отменить игру с уведомлением участников");

        games.MapPost("/{id:guid}/teams",
                async (Guid id, GameTeamNameRequest request, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<CreateGameTeamCommand, GameDto>(
                        new CreateGameTeamCommand(id, request.Name), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("CreateGameTeam")
            .WithSummary("Создать турнирную команду");

        games.MapPost("/{id:guid}/teams/{teamId:guid}/join",
                async (Guid id, Guid teamId, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<JoinGameTeamCommand, GameDto>(
                        new JoinGameTeamCommand(id, teamId), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("JoinGameTeam")
            .WithSummary("Вступить в турнирную команду");

        games.MapPost("/{id:guid}/teams/{teamId:guid}/members",
                async (Guid id, Guid teamId, GameTeamMembersRequest request,
                    ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<AddGameTeamMembersCommand, GameDto>(
                        new AddGameTeamMembersCommand(id, teamId, request.UserIds), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("AddGameTeamMembers")
            .WithSummary("Добавить игроков в турнирную команду");

        games.MapPost("/{id:guid}/photo",
                async (Guid id, HttpRequest request, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    // Ручное чтение формы вместо IFormFile — не теряем HttpContext.User
                    // в form-request delegate (иначе handler получает 401/Unauthorized).
                    if (!request.HasFormContentType)
                        throw GroupGame.Application.Common.AppExceptions.Validation(
                            "Ожидается multipart/form-data.");

                    var form = await request.ReadFormAsync(cancellationToken);
                    var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                    if (file is null || file.Length == 0)
                        throw GroupGame.Application.Common.AppExceptions.Validation(
                            "Файл изображения не передан.");
                    await using var stream = file.OpenReadStream();
                    var url = await dispatcher.SendAsync<UpdateGamePhotoCommand, string>(
                        new UpdateGamePhotoCommand(id, stream, file.Length, file.FileName, file.ContentType),
                        cancellationToken);
                    return Results.Ok(new { url });
                })
            .DisableAntiforgery()
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .RequireRateLimiting(ServiceRegistration.RateLimitUpload)
            .WithName("UploadGamePhoto")
            .WithSummary("Загрузить фото площадки/обложку игры");

        games.MapPost("/{id:guid}/photos/{photoId:guid}/cover",
                async (Guid id, Guid photoId, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    var url = await dispatcher.SendAsync<SetGameCoverCommand, string>(
                        new SetGameCoverCommand(id, photoId), cancellationToken);
                    return Results.Ok(new { url });
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("SetGameCover");

        games.MapDelete("/{id:guid}/photos/{photoId:guid}",
                async (Guid id, Guid photoId, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(new DeleteGamePhotoCommand(id, photoId), cancellationToken);
                    return Results.NoContent();
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("DeleteGamePhoto");

        games.MapGet("/{id:guid}/participants", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.QueryAsync<GetGameParticipantsQuery, GameParticipantsDto>(
                    new GetGameParticipantsQuery(id), cancellationToken)))
            .AllowAnonymous()
            .WithName("GetGameParticipants")
            .WithSummary("Участники основного списка и резерва");

        games.MapGet("/{id:guid}/history", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.QueryAsync<GetGameHistoryQuery, IReadOnlyList<GameHistoryItemDto>>(
                    new GetGameHistoryQuery(id), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameHistory")
            .WithSummary("История изменений игры");
    }
}
