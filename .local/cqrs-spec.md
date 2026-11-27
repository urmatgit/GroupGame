# CQRS-рефакторинг backend — спецификация

## Цель
Перевести Application-слой с «service»-классов (смесь чтения и записи) на строгий CQRS:
каждая мутация — **Command**, каждое чтение — **Query**, у каждого — отдельный **Handler**.
Endpoints только отправляют команду/запрос через диспетчер и больше не содержат бизнес-логики.

## Ядро (уже готово, НЕ менять)
`src/GroupGame.Application/Cqrs/`:
- `ICommand`, `ICommand<TResult>`, `IQuery<TResult>`
- `ICommandHandler<TCommand>` (без результата), `ICommandHandler<TCommand, TResult>`, `IQueryHandler<TQuery, TResult>`
- `ICommandDispatcher` / `CommandDispatcher`, `IQueryDispatcher` / `QueryDispatcher`
- `CqrsModule` — автопоиск и регистрация всех обработчиков (интерфейсы регистрируются автоматически).
  Ручная регистрация обработчиков в модулях НЕ нужна (и её нужно убрать, где была только ради обработчиков).

## Эталон (уже сделано) — Venues
`src/GroupGame.Application/Features/Venues/`:
- `VenueCommands.cs` — `CreateVenueCommand`, `UpdateVenueCommand(Guid VenueId, …)`, `DeleteVenueCommand(Guid VenueId)`
  + обработчики `ICommandHandler<…>`.
- `VenueQueries.cs` — `GetMyVenuesQuery`, `GetVenueAvailabilityQuery` + обработчики `IQueryHandler<…>`.
- `VenueService.cs` остался только статическим `VenueAvailabilityGuard` (общий хелпер).
- Endpoint `CatalogEndpoints` (личные площадки) переведён на диспетчеры:
  `dispatcher.SendAsync<CreateVenueCommand, VenueDto>(command, ct)`,
  `dispatcher.QueryAsync<GetMyVenuesQuery, IReadOnlyList<VenueDto>>(new GetMyVenuesQuery(), ct)`.
Прочитайте этот пример перед началом — это канон.

## Правила
1. **Только свой список файлов.** Не трогайте чужие фичи и не меняйте Cqrs-ядро.
2. **Command/Query — record-ы.** Валидация переносится в обработчик (вызовы `AppExceptions.*`/существующие
   validation-хелперы остаются прежними, сообщения и коды ошибок НЕ менять — их проверяют тесты).
3. Route-параметры добавляются первыми позиционными полями record-а. Если endpoint биндит тело,
   объединяйте route + body в один command (`command with { VenueId = id }` или явный new).
4. Команды без результата — `: ICommand` и `dispatcher.SendAsync(command)`. С результатом — `: ICommand<TResult>` и
   `dispatcher.SendAsync<TCommand, TResult>(command, ct)`.
5. Чтения — `: IQuery<TResult>` и `dispatcher.QueryAsync<TQuery, TResult>(query, ct)`.
6. Обработчики получают зависимости (IAppDbContext, ICurrentUser, IClock, IEntitlementService, …) через конструктор,
   как раньше. `ICurrentUser` зарегистрирован scoped — инжектится в любой handler/query-handler.
7. Старые `XxxService`/`XxxQueries` классы, которые полностью покрыты новыми handler-ами, — удалить.
   Общие статические хелперы (валидация, guard-ы) оставить.
8. Имена endpoint-классов и маршруты НЕ менять (тесты и клиенты зависят от контракта).
9. `.WithName(...)`, `.RequireAuthorization(...)`, `.AllowAnonymous()` на endpoint-ах сохранить как были.
10. После изменений: сборка `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1` (глобальный мьютекс,
    общий на всю команду — если чужие файлы в этот момент не собраны, повторите сборку до 3 раз).
11. Удалите неиспользуемые `using`, не оставляйте мёртвый код.

## Отчёт (обязательно)
Верните краткий список: созданные файлы, удалённые типы, что переведено, результат сборки
(«Ошибок: 0» или точные ошибки), и любые места, где пришлось отступить от шаблона.
