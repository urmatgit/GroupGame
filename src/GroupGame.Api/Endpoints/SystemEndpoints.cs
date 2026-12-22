using GroupGame.Api.Infrastructure;
using GroupGame.Api.Seed;
using Microsoft.Extensions.Hosting;

namespace GroupGame.Api.Endpoints;

/// <summary>
/// Публичная информация о режиме приложения для UI (без секретов и без бизнес-данных).
/// Демо-доступы отдаются только вне Production; в Production страница входа не показывает блок
/// «Демо-доступы», а логины/пароли демо-аккаунтов не попадают в JS-бандл клиента.
/// </summary>
public sealed class SystemEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("system", "Система");

        group.MapGet("/info", (IHostEnvironment environment, IConfiguration configuration,
                HttpContext httpContext) =>
            {
                // Demo passwords are only ever exposed by an explicit local-development opt-in.
                // Test and Production never return credentials through this anonymous endpoint.
                var demoAccessEnabled = environment.IsDevelopment()
                    && configuration.GetValue("Demo:ExposeCredentials", false);
                var demoAccounts = demoAccessEnabled
                    ? new DemoAccountDto[]
                    {
                        new("player", DatabaseInitializer.PlayerEmail, DatabaseInitializer.PlayerPassword),
                        new("admin", DatabaseInitializer.AdminEmail, DatabaseInitializer.AdminPassword),
                        new("moderator", DatabaseInitializer.ModeratorEmail, DatabaseInitializer.ModeratorPassword)
                    }
                    : Array.Empty<DemoAccountDto>();

                // Режим не должен кэшироваться: страница входа переключает блок демо-доступов по нему.
                httpContext.Response.Headers.CacheControl = "no-store";

                return Results.Ok(new SystemInfoDto(environment.EnvironmentName, demoAccessEnabled, demoAccounts));
            })
            .WithName("SystemInfo");
    }
}

public sealed record SystemInfoDto(
    string Environment,
    bool DemoAccessEnabled,
    IReadOnlyList<DemoAccountDto> DemoAccounts);

public sealed record DemoAccountDto(string Role, string Email, string Password);
