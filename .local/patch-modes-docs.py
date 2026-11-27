from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")


def update(path: Path, replacements, label: str = "doc"):
    raw = path.read_bytes().decode("utf-8")
    text = raw.replace("\r\n", "\n")
    for old, new in replacements:
        old_n = old.replace("\r\n", "\n")
        new_n = new.replace("\r\n", "\n")
        if old_n not in text:
            print(f"WARN {label}: not found -> {old_n[:70]!r}")
            continue
        text = text.replace(old_n, new_n, 1)
        print(f"OK {label}: replaced")
    path.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))


# ---------------------------------------------------------------- _env.ps1
update(root / "scripts" / "_env.ps1", [(
    """# Local development PostgreSQL instance (started by scripts/db.ps1).
$env:GROUPGAME_DEV_CONNECTION = 'Host=127.0.0.1;Port=5432;Database=GroupeGameBase;Username=postgres;Password=IamAdmin1'
$env:GROUPGAME_TEST_CONNECTION = 'Host=127.0.0.1;Port=5432;Database=GroupeGame_test;Username=postgres;Password=IamAdmin1'""",
    """# Режимы запуска (scripts/run-api.ps1 -Mode Development|Test|Production):
#   Development/Test -> база GroupeGameBaseTest (демо-данные, симулятор оплаты включён);
#   Production       -> база GroupeGameBase (демо-данных нет, симулятор оплаты запрещён).
# Для интеграционных тестов — отдельная база GroupeGame_test (не пересекается с режимами запуска).
$env:GROUPGAME_DEV_CONNECTION = 'Host=127.0.0.1;Port=5432;Database=GroupeGameBaseTest;Username=postgres;Password=IamAdmin1'
$env:GROUPGAME_TEST_CONNECTION = 'Host=127.0.0.1;Port=5432;Database=GroupeGame_test;Username=postgres;Password=IamAdmin1'""",
)], "_env.ps1")

# ---------------------------------------------------------------- README.md
update(root / "README.md", label="README", replacements=[(
    """Рабочее окружение этой машины — локальная служба PostgreSQL 14 на `localhost:5432`:
база приложения `GroupeGameBase`, база интеграционных тестов `GroupeGame_test`
(параметры уже прописаны в `src/GroupGame.Api/appsettings*.json`, `scripts/_env.ps1`
и в `tests/GroupGame.IntegrationTests/Harness/TestDatabase.cs`).""",
    """Рабочее окружение этой машины — локальная служба PostgreSQL 14 на `localhost:5432`.
Базы данных зависят от режима запуска API (см. [Режимы запуска](#режимы-запуска-development--test--production)):

| Режим | База данных | Симулятор оплаты | Демо-данные |
|---|---|---|---|
| Development | `GroupeGameBaseTest` | да (демо-оплата) | да |
| Test | `GroupeGameBaseTest` | да (демо-оплата) | да |
| Production | `GroupeGameBase` | **нет** (`Payments:Provider=Disabled`) | нет (только справочники + админ из `Seed:*`) |

Отдельная база `GroupeGame_test` используется **только** интеграционными тестами xUnit
(`tests/GroupGame.IntegrationTests/Harness/TestDatabase.cs`), чтобы прогоны не затрагивали данные
dev/test-режима.""",
), (
    """Строка подключения читается из `ConnectionStrings__Default` (переменная окружения имеет приоритет
над `appsettings*.json`); шаблон — `.env.example`. Миграции применяются автоматически при старте
в Development (`Database:AutoMigrate=true`).

> Локальные dev-параметры БД лежат в `appsettings.Development.json` (только для этой машины).
> Для staging/production строка подключения и `Jwt__SigningKey` задаются переменными окружения
> или secret manager — в репозиторий они не попадают.""",
    """Строка подключения читается из `ConnectionStrings__Default` (переменная окружения имеет приоритет
над `appsettings*.json`); шаблон — `.env.example`.

> Локальные dev-параметры БД лежат в `appsettings.Development.json` / `appsettings.Test.json`
> (только для этой машины). Для production строка подключения, `Jwt__SigningKey` и
> `Seed__AdminEmail`/`Seed__AdminPassword` задаются переменными окружения — в репозиторий они не попадают.""",
), (
    """# запуск API
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\certs.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\run-api.ps1
```

API: <https://127.0.0.1:5443>, интерактивная документация — <https://127.0.0.1:5443/scalar>,
OpenAPI — <https://127.0.0.1:5443/openapi/v1.json>, health — `/health` и `/health/ready`.
В Development база автоматически мигрируется и наполняется демо-данными.""",
    """# запуск API в нужном режиме
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\certs.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\run-api.ps1 -Mode Development
# powershell ... scripts\\run-api.ps1 -Mode Test
# powershell ... scripts\\run-api.ps1 -Mode Production -Migrate
```

API: <https://127.0.0.1:5443>, интерактивная документация — <https://127.0.0.1:5443/scalar>,
OpenAPI — <https://127.0.0.1:5443/openapi/v1.json>, health — `/health` и `/health/ready`.
Скрипт сам создаёт нужную базу при первом запуске, печатает режим/базу/состояние оплаты.
В Development и Test база автоматически мигрируется и наполняется демо-данными; в Production
демо-данные не создаются, миграции — только с `-Migrate` (или `dotnet ef database update`).""",
)])

# вставляем раздел про режимы перед "### 2. Backend"
readme = root / "README.md"
text = readme.read_bytes().decode("utf-8").replace("\r\n", "\n")
modes_section = """### 1.1 Режимы запуска (Development / Test / Production)

Три режима задаются переменной `ASPNETCORE_ENVIRONMENT` (скрипт `run-api.ps1 -Mode`):

| Режим | `ASPNETCORE_ENVIRONMENT` | База | Симулятор оплаты | Демо-данные | Миграции |
|---|---|---|---|---|---|
| Разработка | `Development` | `GroupeGameBaseTest` | да | да | авто при старте |
| Тестовый | `Test` | `GroupeGameBaseTest` | да | да | авто при старте |
| Рабочий | `Production` | `GroupeGameBase` | **запрещён** | нет | только вручную (`-Migrate`) |

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\run-api.ps1 -Mode Development  # разработка
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\run-api.ps1 -Mode Test         # тестовый стенд
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\run-api.ps1 -Mode Production   # рабочий режим
```

Правила режимов:

- **Production не запускает симулятор оплаты**: `appsettings.Production.json` задаёт
  `Payments:Provider=Disabled`; checkout возвращает `503 PAYMENT_UNAVAILABLE`, подписку активирует
  администратор вручную. Если в Production явно указать `Payments:Provider=Simulated`, API
  **не стартует** (fail fast) — защита от случайного включения демо-оплаты.
- **Production использует только `GroupeGameBase`**, Development/Test — только `GroupeGameBaseTest`.
- В Production демо-пользователи/игры не создаются: сидируются только роли, права, тарифы и
  администратор из `Seed__AdminEmail` / `Seed__AdminPassword` (если заданы).
- Production-секреты (`ConnectionStrings__Default`, `Jwt__SigningKey`, `Seed__*`) — только через
  переменные окружения. `run-api.ps1 -Mode Production` для локальной проверки использует
  fallback на локальные креды и печатает предупреждение.
- Интеграционные тесты xUnit работают с отдельной базой `GroupeGame_test` и режим запуска не меняют.

"""
anchor = "### 2. Backend"
if "### 1.1 Режимы запуска" not in text and anchor in text:
    text = text.replace(anchor, modes_section + anchor, 1)
    readme.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
    print("OK README: modes section inserted")
else:
    print("WARN README: modes anchor")

# ---------------------------------------------------------------- ARCHITECTURE.md
update(root / "docs" / "ARCHITECTURE.md", [(
    """* Конфигурация: Development / Staging / Production, секреты только через переменные окружения
  (`.env.example` без значений; `.local/proxy.env` не коммитится).""",
    """* Конфигурация: три режима запуска — `Development`, `Test`, `Production`
  (`scripts/run-api.ps1 -Mode`). Development/Test используют `GroupeGameBaseTest` и демо-оплату,
  Production — только `GroupeGameBase`, без демо-данных и без симулятора оплаты
  (`Payments:Provider=Disabled`; `Simulated` в Production запрещён на старте). Секреты только через
  переменные окружения (`.env.example` без значений; `.local/proxy.env` не коммитится).""",
)])

# ---------------------------------------------------------------- BUSINESS_RULES.md
br = root / "docs" / "BUSINESS_RULES.md"
br_text = br.read_bytes().decode("utf-8").replace("\r\n", "\n")
rule = "| R62 | Три режима запуска: Development и Test работают с базой `GroupeGameBaseTest`, симулятор оплаты разрешён; Production работает только с `GroupeGameBase`, демо-данные не создаются, симулятор оплаты запрещён (`Payments:Provider=Disabled`, при `Simulated` API не стартует), а подписку активирует администратор вручную | `appsettings.{Development,Test,Production}.json`, `PaymentsModule`/`PaymentGatewayResolver`, `scripts/run-api.ps1` | `PaymentGatewayResolverTests.*`, проверка режимов `run-api.ps1 -Mode` |\n"
if "| R62 |" not in br_text:
    lines = br_text.split("\n")
    for index, line in enumerate(lines):
        if line.startswith("| R61 |"):
            lines.insert(index + 1, rule.rstrip("\n"))
            break
    else:
        raise SystemExit("R61 anchor not found")
    br.write_bytes("\n".join(lines).replace("\n", "\r\n").encode("utf-8"))
    print("OK BUSINESS_RULES: R62 added")
else:
    print("OK BUSINESS_RULES: R62 present")

# ---------------------------------------------------------------- API.md
update(root / "docs" / "API.md", [(
    """| POST | `/api/subscriptions/checkout` | создаёт подписку в статусе `Pending` и платёж во внешнем сервисе `{planCode}` (в MVP — симулятор, `provider: "Simulated"`) |""",
    """| POST | `/api/subscriptions/checkout` | создаёт подписку в статусе `Pending` и платёж во внешнем сервисе `{planCode}` (в Development/Test — симулятор `Simulated`; в Production провайдер `Disabled` → `503 PAYMENT_UNAVAILABLE`, активация администратором) |""",
)])

# ---------------------------------------------------------------- TESTING.md
update(root / "docs" / "TESTING.md", [(
    """# все тесты
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\test.ps1""",
    """# все тесты (используют отдельную базу GroupeGame_test, а не GroupeGameBaseTest режимов запуска)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\test.ps1""",
)])

print("docs/env update finished")
