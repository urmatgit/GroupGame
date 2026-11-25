using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Blacklist;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Blacklist;

public sealed class BlacklistModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<BlacklistService>();
    }
}
