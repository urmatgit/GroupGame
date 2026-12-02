using GroupGame.Api.Infrastructure;
using GroupGame.Application.Cqrs;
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

        games.MapPost("/{id:guid}/join", async (Guid id, JoinGameRequest? request, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                Results.Created($"/api/games/{id}/participants",
                    await dispatcher.SendAsync<JoinGameCommand, ParticipationDto>(
                        new JoinGameCommand(id, request?.Guests ?? 0), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("JoinGame")
            .WithSummary("Записаться на игру: основной список или резерв (FIFO)");

        games.MapPost("/{id:guid}/leave", async (Guid id, LeaveGameCommand? command, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            {
                var leave = command is null ? new LeaveGameCommand(id) : command with { GameId = id };
                return Results.Ok(await dispatcher.SendAsync<LeaveGameCommand, ParticipationDto>(leave,
                    cancellationToken));
            })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("LeaveGame")
            .WithSummary("Отменить участие; после дедлайна только организатор/админ с force");

        games.MapPost("/{id:guid}/participants/{userId:guid}/remove",
                async (Guid id, Guid userId, RemoveGameParticipantCommand? command, ICommandDispatcher dispatcher,
                        CancellationToken cancellationToken) =>
                {
                    var remove = command is null
                        ? new RemoveGameParticipantCommand(id, userId)
                        : command with { GameId = id, UserId = userId };
                    return Results.Ok(await dispatcher.SendAsync<RemoveGameParticipantCommand, ParticipationDto>(
                        remove, cancellationToken));
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("RemoveGameParticipant")
            .WithSummary("Исключить участника из игры (организатор)");

        games.MapPost("/{id:guid}/participants/{userId:guid}/promote",
                async (Guid id, Guid userId, PromoteGameParticipantCommand? command,
                        ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                {
                    var promote = command is null
                        ? new PromoteGameParticipantCommand(id, userId)
                        : command with { GameId = id, UserId = userId };
                    return Results.Ok(await dispatcher.SendAsync<PromoteGameParticipantCommand, ParticipationDto>(
                        promote, cancellationToken));
                })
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

        games.MapPost("/{id:guid}/attendance", async (Guid id, MarkGameAttendanceCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.SendAsync<MarkGameAttendanceCommand, AttendanceSummaryDto>(
                    command with { GameId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("MarkGameAttendance")
            .WithSummary("Отметить посещаемость завершённой игры");

        games.MapGet("/{id:guid}/attendance", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.QueryAsync<GetGameAttendanceQuery, AttendanceSummaryDto>(
                    new GetGameAttendanceQuery(id), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameAttendance")
            .WithSummary("Отметки посещаемости игры");

        games.MapPost("/{id:guid}/ratings", async (Guid id, SubmitGameRatingsCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.SendAsync<SubmitGameRatingsCommand, SubmitRatingsResult>(
                    command with { GameId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("SubmitGameRatings")
            .WithSummary("Оценить участников/организатора завершённой игры");

        games.MapGet("/{id:guid}/ratings", async (Guid id, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
                Results.Ok(await dispatcher.QueryAsync<GetGameRatingsQuery, IReadOnlyList<RatingDto>>(
                    new GetGameRatingsQuery(id), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("GetGameRatings")
            .WithSummary("Оценки игры после раскрытия окна");

        games.MapPost("/{id:guid}/reports", async (Guid id, ReportGameCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                Results.Created("/api/complaints",
                    await dispatcher.SendAsync<ReportGameCommand, ReportGameResult>(
                        command with { GameId = id }, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("ReportGame")
            .WithSummary("Пожаловаться на игру");
    }
}
