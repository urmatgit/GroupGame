using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Catalog;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Catalog;

/// <summary>Registers the catalog/read-model services (public reference data + admin maintenance).</summary>
public sealed class CatalogModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<CatalogQueries>();
        services.AddScoped<AdminCatalogService>();
    }
}
