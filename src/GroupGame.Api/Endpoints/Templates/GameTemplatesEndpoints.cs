using GroupGame.Api.Infrastructure;
using GroupGame.Application.Features.Templates;
using GroupGame.Domain.Enums;

namespace GroupGame.Api.Endpoints.Templates;

/// <summary>Recurring game templates: CRUD, pause/resume, generated instances and manual generation.</summary>
public sealed class GameTemplatesEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var templates = app.MapApiGroup("game-templates", "Templates");

        templates.MapGet("", async (int? page, int? pageSize, TemplateStatus? status, TemplateService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.ListAsync(page, pageSize, status, cancellationToken);
                return Results.Ok(result);
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameTemplates")
            .WithSummary("Шаблоны повторяющихся игр");

        templates.MapPost("", async (CreateGameTemplateRequest request, TemplateService service,
                CancellationToken cancellationToken) =>
            {
                var template = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"/api/game-templates/{template.Id}", template);
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("CreateGameTemplate")
            .WithSummary("Создать шаблон (требуется CREATE_RECURRING_GAME)");

        templates.MapGet("/{id:guid}", async (Guid id, TemplateService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(id, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameTemplate")
            .WithSummary("Шаблон по идентификатору");

        templates.MapPut("/{id:guid}", async (Guid id, UpdateGameTemplateRequest request, TemplateService service,
                CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UpdateGameTemplate")
            .WithSummary("Изменить шаблон (влияет на будущие экземпляры)");

        templates.MapDelete("/{id:guid}", async (Guid id, TemplateService service,
                CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(id, cancellationToken);
                return Results.NoContent();
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("DeleteGameTemplate")
            .WithSummary("Архивировать шаблон");

        templates.MapPost("/{id:guid}/pause", async (Guid id, PauseGameTemplateRequest request,
                TemplateService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.PauseAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("PauseGameTemplate")
            .WithSummary("Пауза/возобновление генерации будущих экземпляров");

        templates.MapGet("/{id:guid}/games", async (Guid id, int? page, int? pageSize, TemplateService service,
                CancellationToken cancellationToken) =>
                Results.Ok(await service.GetGeneratedGamesAsync(id, page, pageSize, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameTemplateGames")
            .WithSummary("Сгенерированные экземпляры шаблона");

        templates.MapPost("/{id:guid}/generate", async (Guid id, TemplateService service,
                CancellationToken cancellationToken) =>
                Results.Ok(await service.GenerateAsync(id, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GenerateGameTemplateInstances")
            .WithSummary("Идемпотентно сгенерировать экземпляры шаблона (то же, что hourly job)");
    }
}
