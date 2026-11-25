using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Complaints;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Complaints;

public sealed class ComplaintsModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ComplaintService>();
        services.AddScoped<ComplaintModerationService>();
    }
}
