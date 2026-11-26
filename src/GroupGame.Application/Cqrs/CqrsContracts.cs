namespace GroupGame.Application.Cqrs;

/// <summary>
/// CQRS-контракты. Каждая мутация — это <see cref="ICommand"/> (команда), каждое чтение —
/// <see cref="IQuery{TResult}"/> (запрос). Endpoints не выполняют бизнес-логику сами,
/// а отправляют команду/запрос через диспетчер, который резолвит единственный обработчик.
/// </summary>

/// <summary>Команда без результата (мутация, возвращающая пустоту).</summary>
public interface ICommand;

/// <summary>Команда с результатом (мутация, возвращающая данные).</summary>
public interface ICommand<out TResult>;

/// <summary>Запрос на чтение с результатом.</summary>
public interface IQuery<out TResult>;

/// <summary>Обработчик команды без результата.</summary>
public interface ICommandHandler<in TCommand> where TCommand : ICommand
{
    Task HandleAsync(TCommand command, CancellationToken cancellationToken);
}

/// <summary>Обработчик команды с результатом.</summary>
public interface ICommandHandler<in TCommand, TResult> where TCommand : ICommand<TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken);
}

/// <summary>Обработчик запроса на чтение.</summary>
public interface IQueryHandler<in TQuery, TResult> where TQuery : IQuery<TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken);
}
