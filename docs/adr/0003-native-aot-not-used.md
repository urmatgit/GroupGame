# ADR-0003: Native AOT для backend не используется

**Статус:** принято (26.11.2026)

## Контекст

После перехода production-сборки на Linux (`linux-x64`, self-contained, ReadyToRun) возник вопрос:
стоит ли публиковать backend с **Native AOT** (компиляция в нативный код без JIT) — ради меньшего
размера, меньшего потребления памяти и мгновенного старта.

Ограничения текущего backend:

- **EF Core 10** — основа доступа к PostgreSQL (DbContext, LINQ-запросы, миграции). Native AOT для
  EF Core в .NET 10 остаётся **экспериментальным**: требуется compiled model и предкомпилированные
  запросы, design-time сценарии не поддерживаются, а запросы, скомпилированные в рантайме, падают
  с `QueryNotPrecompiled` («dynamic code isn't supported with NativeAOT»). Провайдеры, включая
  Npgsql, не гарантируют AOT-совместимость.
- **Рефлексия в архитектуре:** сканирование модулей и endpoint-групп (`Assembly.GetTypes()` +
  `Activator.CreateInstance`), авторегистрация CQRS-обработчиков, FluentValidation, Quartz,
  Serilog, JSON-конвертеры, OpenAPI/Scalar. Всё это требует source-generation/явных регистраций и
  trim-safe настроек для AOT.
- **Кросс-компиляция:** Native AOT для Linux нельзя собрать на Windows; текущий пайплайн
  «собрать на Windows → задеплоить на Ubuntu» для AOT не подходит (нужен Linux/WSL2/CI с
  toolchain, clang и т.п.).
- Выигрыш для этого приложения ограничен: backend привязан к PostgreSQL и сети; старт с
  ReadyToRun уже быстрый, а память/диск на рекомендованном VPS (4 ГБ / 80 ГБ) не являются узким
  местом.

## Решение

1. **Native AOT не использовать** для `GroupGame.Api` в текущей архитектуре (ТЗ v4.0).
2. Production-сборка: **self-contained `linux-x64` + ReadyToRun + Server GC**, без trimming
   (`PublishTrimmed=false`), публикация — `scripts/publish-production.ps1`.
3. Зафиксировать ограничение явно в проекте: `<PublishAot>false</PublishAot>` и
   `<PublishTrimmed>false</PublishTrimmed>` в `GroupGame.Api.csproj`, чтобы случайная
   AOT/trim-публикация не дала неработающий артефакт.
4. Пересмотреть решение при появлении одного из условий:
   - Native AOT для EF Core + Npgsql станет официально поддерживаемым (GA, без compiled-model
     ограничений) и появятся trim-safe генераторы для FluentValidation/Quartz;
   - появятся жёсткие требования к cold start/памяти (serverless, edge, очень маленький VPS);
   - появится Linux-сборка в CI (WSL2/контейнер), где AOT-публикация технически возможна.

## Последствия

- Плюс: сохраняется продуктивность (EF Core, DI-сканирование, миграции, OpenAPI) и стабильность;
  артефакт ~138 МБ (R2R, self-contained), но это приемлемо для VPS.
- Минус: размер/потребление памяти выше, чем у AOT; старт не «мгновенный», но с ReadyToRun
  достаточно быстрый для API.
- Если AOT станет обязательным — потребуется отдельный крупный рефакторинг (compiled model +
  предкомпилированные запросы, отказ от рефлексии/DI-сканирования, source generators, отказ от
  EF Core в пользу Dapper/manual SQL либо ожидание GA-поддержки), а также Linux-сборка.

## Альтернативы

| Вариант | Оценка |
|---|---|
| AOT «как есть» | Не работает: EF Core + рефлексия, cross-OS build недоступен |
| Trimming без AOT | Небезопасно с EF Core (RequiresDynamicCode), риск runtime-ошибок |
| Полный рефакторинг под AOT | Большие сроки/риск, выигрыш не критичен для текущего профиля нагрузки |
| **Self-contained + ReadyToRun (выбрано)** | Хороший компромисс: быстрый старт, предсказуемость, без ограничений EF Core |

## Ссылки

- EF Core MSBuild/NativeAOT (экспериментально): <https://learn.microsoft.com/ef/core/cli/msbuild>
- `CoreStrings.NativeAotNoCompiledModel`: <https://learn.microsoft.com/dotnet/api/microsoft.entityframeworkcore.diagnostics.corestrings.nativeaotnocompiledmodel>
- .NET Native AOT (ограничения): <https://learn.microsoft.com/dotnet/core/deploying/native-aot/>
