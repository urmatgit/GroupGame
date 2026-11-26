using System.Reflection;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Cqrs;

/// <summary>Регистрирует CQRS-диспетчеры и все обработчики команд/запросов из указанных сборок.</summary>
public static class CqrsRegistration
{
    /// <summary>
    /// Добавляет <see cref="ICommandDispatcher"/>/<see cref="IQueryDispatcher"/> и сканирует сборки,
    /// регистрируя каждый закрытый <see cref="ICommandHandler{TCommand}"/>,
    /// <see cref="ICommandHandler{TCommand, TResult}"/> и <see cref="IQueryHandler{TQuery, TResult}"/>.
    /// </summary>
    public static IServiceCollection AddCqrs(this IServiceCollection services, params Assembly[] assemblies)
    {
        services.AddScoped<ICommandDispatcher, CommandDispatcher>();
        services.AddScoped<IQueryDispatcher, QueryDispatcher>();

        foreach (var type in assemblies.Distinct().SelectMany(assembly => assembly.GetTypes())
                     .Where(type => type is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false }))
        {
            foreach (var contract in type.GetInterfaces())
            {
                if (!contract.IsGenericType) continue;

                var definition = contract.GetGenericTypeDefinition();
                var isCommandHandler = definition == typeof(ICommandHandler<>) ||
                                       definition == typeof(ICommandHandler<,>);
                var isQueryHandler = definition == typeof(IQueryHandler<,>);
                if (!isCommandHandler && !isQueryHandler) continue;

                services.AddScoped(contract, type);
            }
        }

        return services;
    }
}

/// <summary>
/// Точка входа CQRS для сборщика модулей: регистрирует все обработчики команд/запросов
/// из Application-сборки. Обнаруживается автоматически (IDependencyModule), Program.cs не меняется.
/// </summary>
public sealed class CqrsModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddCqrs(typeof(CqrsModule).Assembly);
    }
}
