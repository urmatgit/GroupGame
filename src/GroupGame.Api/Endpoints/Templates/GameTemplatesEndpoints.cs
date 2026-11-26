using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Games;
using GroupGame.Application.Features.Templates;
using GroupGame.Domain.Enums;

namespace GroupGame.Api.Endpoints.Templates;

/// <summary>Recurring game templates: CRUD, pause/resume, generated instances and manual generation.</summary>
public sealed class GameTemplatesEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var templates = app.MapApiGroup("game-templates", "Templates");

        templates.MapGet("", async (int? page, int? pageSize, TemplateStatus? status, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            {
                var result = await dispatcher.QueryAsync<GetGameTemplatesQuery, PagedResult<GameTemplateDto>>(
                    new GetGameTemplatesQuery(page, pageSize, status), cancellationToken);
                return Results.Ok(result);
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameTemplates")
            .WithSummary("Шаблоны повторяющихся игр");

        templates.MapPost("", async (CreateGameTemplateCommand command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            {
                var template = await dispatcher.SendAsync<CreateGameTemplateCommand, GameTemplateDto>(command,
                    cancellationToken);
                return Results.Created($"/api/game-templates/{template.Id}", template);
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("CreateGameTemplate")
            .WithSummary("Создать шаблон (требуется CREATE_RECURRING_GAME)");

        templates.MapGet("/{id:guid}", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.QueryAsync<GetGameTemplateQuery, GameTemplateDto>(
                    new GetGameTemplateQuery(id), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameTemplate")
            .WithSummary("Шаблон по идентификатору");

        templates.MapPut("/{id:guid}", async (Guid id, UpdateGameTemplateCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.SendAsync<UpdateGameTemplateCommand, GameTemplateDto>(
                    command with { TemplateId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UpdateGameTemplate")
            .WithSummary("Изменить шаблон (влияет на будущие экземпляры)");

        templates.MapDelete("/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            {
                await dispatcher.SendAsync(new DeleteGameTemplateCommand(id), cancellationToken);
                return Results.NoContent();
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("DeleteGameTemplate")
            .WithSummary("Архивировать шаблон");

        templates.MapPost("/{id:guid}/pause", async (Guid id, PauseGameTemplateCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.SendAsync<PauseGameTemplateCommand, GameTemplateDto>(
                    command with { TemplateId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("PauseGameTemplate")
            .WithSummary("Пауза/возобновление генерации будущих экземпляров");

        templates.MapGet("/{id:guid}/games", async (Guid id, int? page, int? pageSize,
                IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.QueryAsync<GetTemplateGamesQuery, PagedResult<GameDto>>(
                    new GetTemplateGamesQuery(id, page, pageSize), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameTemplateGames")
            .WithSummary("Сгенерированные экземпляры шаблона");

        templates.MapPost("/{id:guid}/generate", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.SendAsync<GenerateTemplateInstancesCommand, GenerateTemplateResult>(
                    new GenerateTemplateInstancesCommand(id), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GenerateGameTemplateInstances")
            .WithSummary("Идемпотентно сгенерировать экземпляры шаблона (то же, что hourly job)");
    }
}
