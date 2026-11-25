using GroupGame.Api.Infrastructure;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Identity;
using GroupGame.Application.Common;

namespace GroupGame.Api.Endpoints.Auth;

/// <summary>Authentication &amp; account-session endpoints (docs/API.md «Аутентификация и профиль»).</summary>
public sealed class AuthEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("auth", "Auth")
            .RequireRateLimiting(ServiceRegistration.RateLimitAuth);

        group.MapPost("/register",
                async (RegisterRequest request, HttpContext http, AuthService service,
                    CancellationToken cancellationToken) =>
                {
                    var response = await service.RegisterAsync(request, http.ToRequestContext(), cancellationToken);
                    return Results.Created("/api/users/me", response);
                })
            .WithName("AuthRegister")
            .WithSummary("Регистрация по email и паролю");

        group.MapPost("/login",
                async (LoginRequest request, HttpContext http, AuthService service,
                    CancellationToken cancellationToken) =>
                {
                    var response = await service.LoginAsync(request, http.ToRequestContext(request.DeviceName),
                        cancellationToken);
                    return Results.Ok(response);
                })
            .WithName("AuthLogin")
            .WithSummary("Вход и выдача пары access/refresh токенов");

        group.MapPost("/refresh",
                async (RefreshRequest request, HttpContext http, AuthService service,
                    CancellationToken cancellationToken) =>
                {
                    var response = await service.RefreshAsync(request, http.ToRequestContext(), cancellationToken);
                    return Results.Ok(response);
                })
            .WithName("AuthRefresh")
            .WithSummary("Обновление токенов с ротацией refresh token");

        group.MapPost("/logout",
                async (LogoutRequest request, AuthService service, CancellationToken cancellationToken) =>
                {
                    await service.LogoutAsync(request, cancellationToken);
                    return Results.NoContent();
                })
            .WithName("AuthLogout")
            .WithSummary("Отзыв текущей сессии");

        group.MapPost("/logout-all",
                async (AuthService service, ICurrentUser currentUser, CancellationToken cancellationToken) =>
                {
                    await service.LogoutAllAsync(currentUser.RequireUserId(), cancellationToken);
                    return Results.NoContent();
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("AuthLogoutAll")
            .WithSummary("Отзыв всех сессий пользователя");

        group.MapPost("/forgot-password",
                async (ForgotPasswordRequest request, AuthService service, CancellationToken cancellationToken) =>
                {
                    await service.ForgotPasswordAsync(request, cancellationToken);
                    // Always 202: the response must not reveal whether the account exists.
                    return Results.Accepted();
                })
            .WithName("AuthForgotPassword")
            .WithSummary("Запрос кода восстановления пароля");

        group.MapPost("/reset-password",
                async (ResetPasswordRequest request, AuthService service, CancellationToken cancellationToken) =>
                {
                    await service.ResetPasswordAsync(request, cancellationToken);
                    return Results.NoContent();
                })
            .WithName("AuthResetPassword")
            .WithSummary("Сброс пароля по одноразовому коду");

        group.MapPost("/confirm-email",
                async (ConfirmEmailRequest request, AuthService service, CancellationToken cancellationToken) =>
                {
                    await service.ConfirmEmailAsync(request, cancellationToken);
                    return Results.NoContent();
                })
            .WithName("AuthConfirmEmail")
            .WithSummary("Подтверждение email");

        group.MapPost("/resend-confirmation",
                async (ResendConfirmationRequest request, AuthService service,
                    CancellationToken cancellationToken) =>
                {
                    await service.ResendConfirmationAsync(request, cancellationToken);
                    return Results.Accepted();
                })
            .WithName("AuthResendConfirmation")
            .WithSummary("Повторная отправка письма подтверждения");

        group.MapGet("/sessions",
                async (AuthService service, ICurrentUser currentUser, CancellationToken cancellationToken) =>
                {
                    var sessions = await service.GetSessionsAsync(currentUser.RequireUserId(), cancellationToken);
                    return Results.Ok(sessions);
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("AuthSessions")
            .WithSummary("Активные сессии пользователя");

        group.MapDelete("/sessions/{id:guid}",
                async (Guid id, AuthService service, ICurrentUser currentUser,
                    CancellationToken cancellationToken) =>
                {
                    await service.RevokeSessionAsync(currentUser.RequireUserId(), id, cancellationToken);
                    return Results.NoContent();
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("AuthRevokeSession")
            .WithSummary("Отзыв выбранной сессии");
    }
}
