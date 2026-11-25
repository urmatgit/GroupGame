using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Admin;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Admin;

/// <summary>Registers the admin-ops use-case services (dashboard, games, plans, settings, stats, audit).</summary>
public sealed class AdminOpsModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<AdminDashboardService>();
        services.AddScoped<AdminGamesService>();
        services.AddScoped<AdminPlansService>();
        services.AddScoped<AdminSettingsService>();
        services.AddScoped<AdminAuditService>();
    }
}
