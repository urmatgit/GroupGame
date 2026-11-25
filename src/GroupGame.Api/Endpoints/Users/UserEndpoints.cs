using GroupGame.Api.Infrastructure;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Users;

namespace GroupGame.Api.Endpoints.Users;

/// <summary>Profile endpoints (docs/API.md «Аутентификация и профиль»).</summary>
public sealed class UserEndpoints : IEndpointGroup
{
    private const long MaxPhotoBytes = 5 * 1024 * 1024;
    private static readonly HashSet<string> AllowedPhotoTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp", "image/gif"
    };

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("users", "Users");

        group.MapGet("/me",
                async (UserProfileService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await service.GetMeAsync(currentUser.RequireUserId(), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersGetMe")
            .WithSummary("Профиль текущего пользователя");

        group.MapPut("/me",
                async (UpdateProfileRequest request, UserProfileService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await service.UpdateMeAsync(currentUser.RequireUserId(), request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersUpdateMe")
            .WithSummary("Обновление профиля");

        group.MapPut("/me/sports",
                async (UpdateSportsRequest request, UserProfileService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await service.UpdateSportsAsync(currentUser.RequireUserId(), request,
                        cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersUpdateSports")
            .WithSummary("Замена списка видов спорта и уровней");

        group.MapPost("/me/photo",
                async (IFormFile file, UserProfileService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                {
                    if (file.Length == 0)
                        throw AppExceptions.Validation("Файл изображения не передан.");

                    if (file.Length > MaxPhotoBytes)
                        throw AppExceptions.Validation("Размер файла не должен превышать 5 МБ.");

                    if (!AllowedPhotoTypes.Contains(file.ContentType))
                        throw AppExceptions.Validation("Допустимы только изображения JPEG, PNG, WEBP или GIF.");

                    await using var stream = file.OpenReadStream();
                    var response = await service.UpdatePhotoAsync(currentUser.RequireUserId(), stream,
                        file.FileName, file.ContentType, cancellationToken);
                    return Results.Ok(response);
                })
            .DisableAntiforgery()
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersUploadPhoto")
            .WithSummary("Загрузка фотографии профиля (multipart, ≤5 МБ)");

        group.MapGet("/me/games",
                async (string? role, string? scope, int? page, int? pageSize, UserProfileService service,
                    ICurrentUser currentUser, CancellationToken cancellationToken) =>
                {
                    var result = await service.GetMyGamesAsync(currentUser.RequireUserId(), role, scope,
                        PageQuery.Of(page, pageSize), cancellationToken);
                    return Results.Ok(result);
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersGetMyGames")
            .WithSummary("Мои игры: ?role=organizer|player|all&scope=upcoming|past");

        group.MapGet("/me/attendance-summary",
                async (UserProfileService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                    Results.Ok(await service.GetAttendanceSummaryAsync(currentUser.RequireUserId(),
                        cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersAttendanceSummary")
            .WithSummary("Сводка посещаемости текущего пользователя");

        group.MapDelete("/me",
                async (UserProfileService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                {
                    await service.DeleteAccountAsync(currentUser.RequireUserId(), cancellationToken);
                    return Results.NoContent();
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UsersDeleteMe")
            .WithSummary("Удаление аккаунта (анонимизация персональных данных)");

        group.MapGet("/{id:guid}",
                async (Guid id, UserProfileService service, CancellationToken cancellationToken) =>
                    Results.Ok(await service.GetPublicProfileAsync(id, cancellationToken)))
            .WithName("UsersGetPublicProfile")
            .WithSummary("Публичный профиль пользователя с рейтингом и посещаемостью");

        group.MapGet("/{id:guid}/ratings",
                async (Guid id, int? page, int? pageSize, UserProfileService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetUserRatingsAsync(id, PageQuery.Of(page, pageSize),
                        cancellationToken);
                    return Results.Ok(result);
                })
            .WithName("UsersGetRatings")
            .WithSummary("Отзывы и оценки о пользователе");
    }
}
