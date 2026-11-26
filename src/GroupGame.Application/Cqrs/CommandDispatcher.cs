using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Cqrs;

/// <summary>Отправляет команды соответствующим обработчикам.</summary>
public interface ICommandDispatcher
{
    /// <summary>Выполнить команду без результата.</summary>
    Task SendAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default)
        where TCommand : ICommand;

    /// <summary>Выполнить команду и вернуть результат.</summary>
    Task<TResult> SendAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default)
        where TCommand : ICommand<TResult>;
}

/// <summary>
/// Простейший диспетчер: резолвит ровно один <see cref="ICommandHandler{TCommand}"/> из DI.
/// Не тянет внешние пакеты и не прячет зависимости — это просто склейка команды и обработчика.
/// </summary>
public sealed class CommandDispatcher : ICommandDispatcher
{
    private readonly IServiceProvider _services;

    public CommandDispatcher(IServiceProvider services) => _services = services;

    public Task SendAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default)
        where TCommand : ICommand
    {
        var handler = _services.GetRequiredService<ICommandHandler<TCommand>>();
        return handler.HandleAsync(command, cancellationToken);
    }

    public Task<TResult> SendAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default)
        where TCommand : ICommand<TResult>
    {
        var handler = _services.GetRequiredService<ICommandHandler<TCommand, TResult>>();
        return handler.HandleAsync(command, cancellationToken);
    }
}
