using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Cqrs;

/// <summary>Отправляет запросы на чтение соответствующим обработчикам.</summary>
public interface IQueryDispatcher
{
    Task<TResult> QueryAsync<TQuery, TResult>(TQuery query, CancellationToken cancellationToken = default)
        where TQuery : IQuery<TResult>;
}

/// <summary>Резолвит ровно один <see cref="IQueryHandler{TQuery, TResult}"/> из DI.</summary>
public sealed class QueryDispatcher : IQueryDispatcher
{
    private readonly IServiceProvider _services;

    public QueryDispatcher(IServiceProvider services) => _services = services;

    public Task<TResult> QueryAsync<TQuery, TResult>(TQuery query, CancellationToken cancellationToken = default)
        where TQuery : IQuery<TResult>
    {
        var handler = _services.GetRequiredService<IQueryHandler<TQuery, TResult>>();
        return handler.HandleAsync(query, cancellationToken);
    }
}
