using System.Reflection;
using GroupGame.Api.Infrastructure;
using Microsoft.AspNetCore.Routing;

namespace GroupGame.Api.Endpoints;

/// <summary>
/// An endpoint module. Implementations are discovered by assembly scanning, so adding a feature never
/// requires touching Program.cs (and teammates never collide there).
/// </summary>
public interface IEndpointGroup
{
    void MapEndpoints(IEndpointRouteBuilder app);
}

public static class EndpointRouting
{
    /// <summary>Canonical API prefix. All REST resources are grouped by feature segment.</summary>
    public const string BasePath = "/api";

    public static RouteGroupBuilder MapApiGroup(this IEndpointRouteBuilder app, string segment,
        params string[] tags)
    {
        var group = app.MapGroup($"{BasePath}/{segment.Trim('/')}");
        if (tags.Length > 0) group.WithTags(tags);

        // Каждая REST-группа лимитируется политикой "api" (300/мин на IP) — защита от перебора
        // и исчерпания внешних интеграций (тайлы/геокод, вебхук). Auth-эндпоинты дополнительно
        // ужесточаются политикой "auth" (20/мин) на уровне endpoint'а.
        group.RequireRateLimiting(ServiceRegistration.RateLimitApi);

        return group;
    }

    /// <summary>Registers every <see cref="IEndpointGroup"/> found in the given assemblies.</summary>
    public static IEndpointRouteBuilder MapEndpointGroups(this IEndpointRouteBuilder app,
        params Assembly[] assemblies)
    {
        var groupType = typeof(IEndpointGroup);
        var types = assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false } && groupType.IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToList();

        foreach (var type in types)
        {
            var instance = (IEndpointGroup)Activator.CreateInstance(type)!;
            instance.MapEndpoints(app);
        }

        return app;
    }
}
