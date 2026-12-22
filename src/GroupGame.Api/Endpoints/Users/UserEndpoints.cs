using GroupGame.Api.Infrastructure;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Users;

namespace GroupGame.Api.Endpoints.Users;

/// <summary>Профиль (docs/API.md «Аутентификация и профиль»).</summary>
public sealed class UserEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("users", "Users");

        group.MapGet("/me",
                async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetMeQuery, MeProfileDto>(
                        new GetMeQuery(), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersGetMe")
            .WithSummary("Профиль текущего пользователя");

        group.MapPut("/me",
                async (UpdateProfileCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<UpdateProfileCommand, MeProfileDto>(command,
                        cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersUpdateMe")
            .WithSummary("Обновление профиля");

        group.MapPut("/me/sports",
                async (UpdateSportsCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.SendAsync<UpdateSportsCommand, MeProfileDto>(command,
                        cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersUpdateSports")
            .WithSummary("Замена списка видов спорта и уровней");

        group.MapPost("/me/photo",
                async (HttpRequest request, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    // Читаем форму вручную, а не через IFormFile: для form-эндпоинтов
                    // RequestDelegateFactory создаёт отдельный delegate, из-за которого
                    // на некоторых окружениях терялся HttpContext.User (401 в handler).
                    if (!request.HasFormContentType)
                        throw AppExceptions.Validation("Ожидается multipart/form-data.");

                    var form = await request.ReadFormAsync(cancellationToken);
                    var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                    if (file is null || file.Length == 0)
                        throw AppExceptions.Validation("Файл изображения не передан.");

                    await using var stream = file.OpenReadStream();
                    var command = new UpdatePhotoCommand(stream, file.Length, file.FileName, file.ContentType);
                    var response = await dispatcher.SendAsync<UpdatePhotoCommand, UpdatePhotoResponse>(command,
                        cancellationToken);
                    return Results.Ok(response);
                })
            .DisableAntiforgery()
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .RequireRateLimiting(ServiceRegistration.RateLimitUpload)
            .WithName("UsersUploadPhoto")
            .WithSummary("Загрузка фотографии профиля (multipart, ≤5 МБ)");

        group.MapGet("/me/games",
                async (string? role, string? scope, int? page, int? pageSize, IQueryDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetMyGamesQuery, PagedResult<MyGameDto>>(
                        new GetMyGamesQuery(role, scope, PageQuery.Of(page, pageSize)), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersGetMyGames")
            .WithSummary("Мои игры: ?role=organizer|player|all&scope=upcoming|past");

        group.MapGet("/me/attendance-summary",
                async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetAttendanceSummaryQuery, AttendanceSummary>(
                        new GetAttendanceSummaryQuery(), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersAttendanceSummary")
            .WithSummary("Сводка посещаемости текущего пользователя");

        group.MapDelete("/me",
                async (ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(new DeleteAccountCommand(), cancellationToken);
                    return Results.NoContent();
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersDeleteMe")
            .WithSummary("Удаление аккаунта (анонимизация персональных данных)");

        group.MapGet("/{id:guid}",
                async (Guid id, IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetPublicProfileQuery, PublicUserProfileDto>(
                        new GetPublicProfileQuery(id), cancellationToken)))
            .WithName("UsersGetPublicProfile")
            .WithSummary("Публичный профиль пользователя с рейтингом и посещаемостью");

        group.MapGet("/{id:guid}/ratings",
                async (Guid id, int? page, int? pageSize, IQueryDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetUserRatingsQuery, PagedResult<UserRatingDto>>(
                        new GetUserRatingsQuery(id, PageQuery.Of(page, pageSize)), cancellationToken)))
            .WithName("UsersGetRatings")
            .WithSummary("Отзывы и оценки о пользователе");
    }
}
