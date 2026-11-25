using GroupGame.Api.Infrastructure;
using GroupGame.Application.Features.Attendance;
using GroupGame.Application.Features.Games;
using GroupGame.Application.Features.Participation;
using GroupGame.Application.Features.Ratings;

namespace GroupGame.Api.Endpoints.Games;

/// <summary>Join/leave and organizer actions over the main list and waitlist.</summary>
public sealed class ParticipationEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var games = app.MapApiGroup("games", "Participation");

        games.MapPost("/{id:guid}/join", async (Guid id, ParticipationService service,
                CancellationToken cancellationToken) =>
                Results.Created($"/api/games/{id}/participants", await service.JoinAsync(id, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("JoinGame")
            .WithSummary("Записаться на игру: основной список или резерв (FIFO)");

        games.MapPost("/{id:guid}/leave", async (Guid id, LeaveGameRequest? request, ParticipationService service,
                CancellationToken cancellationToken) =>
                Results.Ok(await service.LeaveAsync(id, request ?? new LeaveGameRequest(), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("LeaveGame")
            .WithSummary("Отменить участие; после дедлайна только организатор/админ с force");

        games.MapPost("/{id:guid}/participants/{userId:guid}/remove",
                async (Guid id, Guid userId, RemoveParticipantRequest request, ParticipationService service,
                        CancellationToken cancellationToken) =>
                    Results.Ok(await service.RemoveParticipantAsync(id, userId, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("RemoveGameParticipant")
            .WithSummary("Исключить участника из игры (организатор)");

        games.MapPost("/{id:guid}/participants/{userId:guid}/promote",
                async (Guid id, Guid userId, PromoteParticipantRequest? request, ParticipationService service,
                        CancellationToken cancellationToken) =>
                    Results.Ok(await service.PromoteAsync(id, userId, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("PromoteGameParticipant")
            .WithSummary("Вручную поднять участника из резерва");
    }
}

/// <summary>Attendance can be marked only after the game is completed and only by the organizer.</summary>
public sealed class AttendanceEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var games = app.MapApiGroup("games", "Attendance");

        games.MapPost("/{id:guid}/attendance", async (Guid id, MarkAttendanceRequest request,
                AttendanceService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.MarkAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("MarkGameAttendance")
            .WithSummary("Отметить посещаемость завершённой игры");

        games.MapGet("/{id:guid}/attendance", async (Guid id, AttendanceService service,
                CancellationToken cancellationToken) =>
                Results.Ok(await service.GetSummaryAsync(id, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameAttendance")
            .WithSummary("Отметки посещаемости игры");

        games.MapPost("/{id:guid}/ratings", async (Guid id, SubmitRatingsRequest request, RatingsService service,
                CancellationToken cancellationToken) =>
                Results.Ok(await service.SubmitAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("SubmitGameRatings")
            .WithSummary("Оценить участников/организатора завершённой игры");

        games.MapGet("/{id:guid}/ratings", async (Guid id, RatingsService service,
                CancellationToken cancellationToken) =>
                Results.Ok(await service.GetGameRatingsAsync(id, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameRatings")
            .WithSummary("Оценки игры после раскрытия окна");

        games.MapPost("/{id:guid}/reports", async (Guid id, ReportGameRequest request, RatingsService service,
                CancellationToken cancellationToken) =>
                Results.Created("/api/complaints", await service.ReportGameAsync(id, request, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("ReportGame")
            .WithSummary("Пожаловаться на игру");
    }
}
