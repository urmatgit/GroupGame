using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Notifications;

/// <summary>Registers the notification use-case services (the transport lives in Infrastructure).</summary>
public sealed class NotificationsModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<NotificationInboxService>();
    }
}
