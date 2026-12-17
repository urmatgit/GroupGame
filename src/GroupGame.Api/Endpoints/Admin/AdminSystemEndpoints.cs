using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using GroupGame.Api.Infrastructure;

namespace GroupGame.Api.Endpoints.Admin;

/// <summary>
/// Administrative environment info (docs/API.md §Админ-панель): environment name, database connection
/// string (password masked) and IP addresses. Administrator only.
/// </summary>
public sealed class AdminSystemEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var system = app.MapApiGroup("admin/system", "Админ: система")
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);

        system.MapGet("/info", (IHostEnvironment environment, IConfiguration configuration,
                HttpContext httpContext) =>
            {
                var connectionString = MaskPassword(configuration.GetConnectionString("Default") ?? string.Empty);
                var clientIp = httpContext.Connection.RemoteIpAddress?.ToString();

                // Сведения об окружении не должны кэшироваться прокси и браузером.
                httpContext.Response.Headers.CacheControl = "no-store";

                return Results.Ok(new AdminSystemInfoDto(
                    environment.EnvironmentName,
                    connectionString,
                    GetServerIps(),
                    clientIp));
            })
            .WithName("AdminSystemInfo");
    }

    private static string MaskPassword(string connectionString) =>
        Regex.Replace(
            connectionString,
            @"(?i)\b(Password|Pwd)\s*=\s*(""[^""]*""|[^;]*)",
            "$1=***");

    private static IReadOnlyList<string> GetServerIps()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up &&
                              nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
                .Where(address => address.Address.AddressFamily == AddressFamily.InterNetwork &&
                                  !IPAddress.IsLoopback(address.Address))
                .Select(address => address.Address.ToString())
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        catch (NetworkInformationException)
        {
            return Array.Empty<string>();
        }
    }
}

public sealed record AdminSystemInfoDto(
    string Environment,
    string ConnectionString,
    IReadOnlyList<string> ServerIps,
    string? ClientIp);
