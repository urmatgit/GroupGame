using GroupGame.Api.Infrastructure;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Identity;

namespace GroupGame.Api.Endpoints.Auth;

/// <summary>Аутентификация и сессии (docs/API.md «Аутентификация и профиль»).</summary>
public sealed class AuthEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("auth", "Auth")
            .RequireRateLimiting(ServiceRegistration.RateLimitAuth);

        group.MapPost("/register",
                async (RegisterCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    var response = await dispatcher.SendAsync<RegisterCommand, AuthResponse>(command,
                        cancellationToken);
                    return Results.Created("/api/users/me", response);
                })
            .WithName("AuthRegister")
            .WithSummary("Регистрация по email и паролю");

        group.MapPost("/login",
                async (LoginCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    var response = await dispatcher.SendAsync<LoginCommand, AuthResponse>(command,
                        cancellationToken);
                    return Results.Ok(response);
                })
            .WithName("AuthLogin")
            .WithSummary("Вход и выдача пары access/refresh токенов");

        group.MapPost("/refresh",
                async (RefreshTokenCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    var response = await dispatcher.SendAsync<RefreshTokenCommand, AuthResponse>(command,
                        cancellationToken);
                    return Results.Ok(response);
                })
            .WithName("AuthRefresh")
            .WithSummary("Обновление токенов с ротацией refresh token");

        group.MapPost("/logout",
                async (LogoutCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(command, cancellationToken);
                    return Results.NoContent();
                })
            .WithName("AuthLogout")
            .WithSummary("Отзыв текущей сессии");

        group.MapPost("/logout-all",
                async (ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(new LogoutAllCommand(), cancellationToken);
                    return Results.NoContent();
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("AuthLogoutAll")
            .WithSummary("Отзыв всех сессий пользователя");

        group.MapPost("/forgot-password",
                async (ForgotPasswordCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(command, cancellationToken);
                    // Всегда 202: ответ не раскрывает существование аккаунта.
                    return Results.Accepted();
                })
            .WithName("AuthForgotPassword")
            .WithSummary("Запрос кода восстановления пароля");

        group.MapPost("/reset-password",
                async (ResetPasswordCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(command, cancellationToken);
                    return Results.NoContent();
                })
            .WithName("AuthResetPassword")
            .WithSummary("Сброс пароля по одноразовому коду");

        group.MapPost("/confirm-email",
                async (ConfirmEmailCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(command, cancellationToken);
                    return Results.NoContent();
                })
            .WithName("AuthConfirmEmail")
            .WithSummary("Подтверждение email");

        group.MapPost("/resend-confirmation",
                async (ResendConfirmationCommand command, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(command, cancellationToken);
                    return Results.Accepted();
                })
            .WithName("AuthResendConfirmation")
            .WithSummary("Повторная отправка письма подтверждения");

        group.MapGet("/sessions",
                async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
                    Results.Ok(await dispatcher.QueryAsync<GetSessionsQuery, IReadOnlyList<SessionDto>>(
                        new GetSessionsQuery(), cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("AuthSessions")
            .WithSummary("Активные сессии пользователя");

        group.MapDelete("/sessions/{id:guid}",
                async (Guid id, ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(new RevokeSessionCommand(id), cancellationToken);
                    return Results.NoContent();
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("AuthRevokeSession")
            .WithSummary("Отзыв выбранной сессии");
    }
}
