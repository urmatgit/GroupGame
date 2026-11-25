using GroupGame.Application.Abstractions;
using GroupGame.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroupGame.Infrastructure.Identity;

/// <summary>
/// Registers identity-related infrastructure implementations (entitlements, development e-mail stub).
/// Discovered automatically by the composition root via <see cref="IDependencyModule"/> scanning.
/// </summary>
public sealed class IdentityInfrastructureModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IEntitlementService, EntitlementService>();

        // TryAdd so a real provider registered by another module always wins in non-dev environments.
        services.TryAddSingleton<IEmailSender, DevEmailSender>();
    }
}
