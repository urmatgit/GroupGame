from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")


def patch(rel, pairs):
    path = root / rel
    raw = path.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for i, (old, new) in enumerate(pairs, 1):
        old_n = old.replace("\r\n", "\n")
        new_n = new.replace("\r\n", "\n")
        if old_n not in text:
            print(f"WARN {rel} #{i}: NOT FOUND -> {old_n[:90]!r}")
            continue
        text = text.replace(old_n, new_n, 1)
        print(f"OK {rel} #{i}")
    path.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))


# =============================================================== README
patch("README.md", [
    (
        "| Production | `GroupeGameBase` | **нет** (`Payments:Provider=Disabled`) | нет (только справочники + админ из `Seed:*`) |",
        "| Production | `GroupeGameBase` | **внешний реальный** (провайдер не выбран → `Disabled`, активация админом) | нет (только справочники + админ из `Seed:*`) |",
    ),
    (
        "| Рабочий | `Production` | `GroupeGameBase` | **запрещён** | нет | только вручную (`-Migrate`) |",
        "| Рабочий | `Production` | `GroupeGameBase` | **внешний реальный** (симулятор запрещён; пока провайдер не выбран — `Disabled`, ручная активация) | нет | только вручную (`-Migrate`) |",
    ),
    (
        """- **Production не запускает симулятор оплаты**: `appsettings.Production.json` задаёт
  `Payments:Provider=Disabled`; checkout возвращает `503 PAYMENT_UNAVAILABLE`, подписку активирует
  администратор вручную. Если в Production явно указать `Payments:Provider=Simulated`, API
  **не стартует** (fail fast) — защита от случайного включения демо-оплаты.""",
        """- **Production рассчитан на внешний реальный платёжный сервис** (ЮKassa/Stripe/Google Play/Apple —
  конкретный провайдер пока не выбран). Симулятор в Production запрещён: `Payments:Provider=Simulated`
  → API **не стартует** (fail fast). Пока провайдер не выбран/не подключён, в
  `appsettings.Production.json` стоит временная заглушка `Payments:Provider=Disabled`: checkout
  возвращает `503 PAYMENT_UNAVAILABLE`, а подписку активирует администратор вручную.
  Подключение провайдера — реализация `IPaymentGateway` + `Payments:Provider=<провайдер>`, без
  изменения API (ADR-0004).""",
    ),
    (
        """демо-данные не создаются, симулятор оплаты запрещён (`Payments:Provider=Disabled`),
секреты — только через переменные окружения.""",
        """демо-данные не создаются, симулятор запрещён (Production — под внешний реальный провайдер;
пока он не выбран — `Disabled` и ручная активация администратором), секреты — только через
переменные окружения.""",
    ),
])

# payment paragraph addition
readme = root / "README.md"
text = readme.read_bytes().decode("utf-8").replace("\r\n", "\n")
anchor = ("права не действуют. Реальный сервис (ЮKassa, Stripe, Google Play) подключается новой реализацией\n"
          "интерфейса в `PaymentsModule`, без изменения обработчиков и API; идемпотентный\n"
          "`POST /api/billing/webhook` уже поддерживается.")
addition = (anchor + "\nВ **Production** предусмотрен внешний реальный провайдер (симулятор запрещён). Пока конкретный\n"
            "сервис не выбран и не подключён — временный режим `Payments:Provider=Disabled`: онлайн-оплата\n"
            "недоступна, подписки активирует администратор вручную (ADR-0004).")
if anchor in text and "ADR-0004" not in text.split("**Оплата подписки")[-1]:
    text = text.replace(anchor, addition, 1)
    readme.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
    print("OK README payment paragraph")
else:
    print("WARN README payment paragraph")

# =========================================================== ARCHITECTURE
patch("docs/ARCHITECTURE.md", [
    (
        """  (`scripts/run-api.ps1 -Mode`). Development/Test используют `GroupeGameBaseTest` и демо-оплату,
  Production — только `GroupeGameBase`, без демо-данных и без симулятора оплаты
  (`Payments:Provider=Disabled`; `Simulated` в Production запрещён на старте). Секреты только через
  переменные окружения (`.env.example` без значений; `.local/proxy.env` не коммитится).""",
        """  (`scripts/run-api.ps1 -Mode`). Development/Test используют `GroupeGameBaseTest` и демо-оплату,
  Production — только `GroupeGameBase`, без демо-данных; оплата — через внешний реальный провайдер
  (конкретный сервис пока не выбран → временный `Payments:Provider=Disabled` и ручная активация
  администратором; `Simulated` в Production запрещён на старте; ADR-0004). Секреты только через
  переменные окружения (`.env.example` без значений; `.local/proxy.env` не коммитится).""",
    ),
    (
        """* Реальные платежи (Google Play Billing / Apple IAP / web) не подключены. Платёжный слой вынесен за
  заменяемый интерфейс `IPaymentGateway` (`GroupGame.Application/Features/Payments`): в MVP
  зарегистрирован `SimulatedPaymentGateway` (`Payments:Provider=Simulated`). Демо-флоу Premium:
  checkout создаёт подписку `Pending` и платёж → клиент открывает страницу-симулятор оплаты и вызывает
  `simulate-payment` (подписка `PendingApproval`, деньги не списываются) → администратор подтверждает
  оплату (`confirm-payment`), подписка становится `Active` и выдаёт права; до подтверждения права
  не действуют. `HandleBillingWebhookCommand` принимает подписанные callback-и реальных провайдеров.
  Подключение реального сервиса — новая реализация интерфейса + ветка регистрации в `PaymentsModule`,
  без изменения обработчиков подписок.""",
        """* Внешний реальный платёжный провайдер пока не выбран. Production спроектирован под реальный
  сервис (web/Google Play/Apple); до его подключения включён временный `Payments:Provider=Disabled`:
  checkout → `503 PAYMENT_UNAVAILABLE`, подписку активирует администратор вручную (ADR-0004) —
  это временная схема, а не политика «оплата в Production отключена». Платёжный слой — заменяемый
  `IPaymentGateway` (`GroupGame.Application/Features/Payments`): `SimulatedPaymentGateway` работает
  только в Development/Test (демо-флоу: checkout → `Pending` → `simulate-payment` → `PendingApproval`
  → admin `confirm-payment` → `Active`; до подтверждения права не действуют), `DisabledPaymentGateway`
  — временная заглушка Production. `HandleBillingWebhookCommand` принимает подписанные callback-и
  реальных провайдеров; подключение сервиса — новая реализация интерфейса + регистрация в
  `PaymentsModule`, без изменения обработчиков подписок.""",
    ),
    (
        "| 3 | шаблоны, посещаемость, рейтинги, blacklist, жалобы, подписки/entitlements, статистика, платежи | реализовано; реальный провайдер подключается через `IPaymentGateway`, в демо — симулятор |",
        "| 3 | шаблоны, посещаемость, рейтинги, blacklist, жалобы, подписки/entitlements, статистика, платежи | реализовано; внешний провайдер платежей пока не выбран (Production: временный `Disabled` + ручная активация), демо — симулятор Development/Test |",
    ),
])

# ============================================================ BUSINESS_RULES
patch("docs/BUSINESS_RULES.md", [
    (
        "| R39 | Платёжные callback идемпотентны, привязка к провайдеру (`Manual/GooglePlay/Apple/Web/Simulated`); оплата подписки идёт через заменяемый `IPaymentGateway` (в MVP — симулятор внешнего сервиса) | `BillingWebhookHandler`, `CheckoutCommandHandler`, `PaymentsModule` | `SubscriptionsTests.Webhook_*`, `PaymentGatewayTests.*` |",
        "| R39 | Платёжные callback идемпотентны, привязка к провайдеру (`Manual/GooglePlay/Apple/Web/Simulated/Disabled`); оплата идёт через заменяемый `IPaymentGateway`: симулятор — только Development/Test, Production — внешний реальный провайдер (TBD), до его подключения временный `Disabled` | `BillingWebhookHandler`, `CheckoutCommandHandler`, `PaymentsModule` | `SubscriptionsTests.Webhook_*`, `PaymentGatewayTests.*` |",
    ),
    (
        "| R62 | Три режима запуска: Development и Test работают с базой `GroupeGameBaseTest`, симулятор оплаты разрешён; Production работает только с `GroupeGameBase`, демо-данные не создаются, симулятор оплаты запрещён (`Payments:Provider=Disabled`, при `Simulated` API не стартует), а подписку активирует администратор вручную | `appsettings.{Development,Test,Production}.json`, `PaymentsModule`/`PaymentGatewayResolver`, `scripts/run-api.ps1` | `PaymentGatewayResolverTests.*`, проверка режимов `run-api.ps1 -Mode` |",
        "| R62 | Три режима запуска: Development и Test работают с базой `GroupeGameBaseTest`, демо-оплата через симулятор разрешена; Production работает только с `GroupeGameBase`, демо-данные не создаются, оплата — через внешний реальный провайдер (симулятор запрещён; пока провайдер не выбран — временный `Payments:Provider=Disabled`: checkout 503, подписку активирует администратор вручную; ADR-0004) | `appsettings.{Development,Test,Production}.json`, `PaymentsModule`/`PaymentGatewayResolver`, `scripts/run-api.ps1` | `PaymentGatewayResolverTests.*`, проверка режимов `run-api.ps1 -Mode` |",
    ),
])

# ================================================================ API.md
patch("docs/API.md", [
    (
        "| POST | `/api/subscriptions/checkout` | создаёт подписку в статусе `Pending` и платёж во внешнем сервисе `{planCode}` (в Development/Test — симулятор `Simulated`; в Production провайдер `Disabled` → `503 PAYMENT_UNAVAILABLE`, активация администратором) |",
        "| POST | `/api/subscriptions/checkout` | создаёт подписку в статусе `Pending` и платёж во внешнем сервисе `{planCode}` (Development/Test — симулятор `Simulated`; Production — внешний реальный провайдер, пока не выбран → `Disabled`: `503 PAYMENT_UNAVAILABLE`, активация администратором) |",
    ),
])

# =========================================================== DEPLOYMENT.md
patch("docs/DEPLOYMENT.md", [
    (
        "не создаются, **симулятор оплаты запрещён** (`Payments:Provider=Disabled`, `Simulated` в Production",
        "не создаются, оплата — через **внешний реальный провайдер** (симулятор запрещён; пока провайдер не выбран — временный `Payments:Provider=Disabled`, `Simulated` в Production",
    ),
    (
        "`Payments__Provider` в Production менять нельзя на `Simulated` (API не стартует). Провайдер\n`Disabled` означает: онлайн-оплата отключена, подписку активирует администратор вручную. Подключение\nреального провайдера — следующий этап (реализация `IPaymentGateway`).",
        "`Payments__Provider` в Production не может быть `Simulated` (API не стартует). Production рассчитан\nна внешний реальный провайдер; пока сервис не выбран, стоит временный `Disabled`: онлайн-оплата\nнедоступна (checkout `503`), подписку активирует администратор вручную. После выбора провайдера —\nреализация `IPaymentGateway` + `Payments__Provider=<провайдер>` (API не меняется, ADR-0004).",
    ),
    (
        "- [ ] `Payments:Provider=Disabled` (симулятор в Production запрещён; `Simulated` → API не стартует)",
        "- [ ] `Payments:Provider=Disabled` временно (внешний провайдер ещё не выбран; `Simulated` → API не стартует). После подключения провайдера — `Payments:Provider=<провайдер>`",
    ),
    (
        "6. **Оплата в Production отключена:** checkout Premium → `503 PAYMENT_UNAVAILABLE`; администратор\n   вручную активирует подписку (раздел «Подписки»).",
        "6. **Оплата:** пока внешний реальный провайдер не подключён — checkout Premium → `503 PAYMENT_UNAVAILABLE`,\n   администратор вручную активирует подписку (раздел «Подписки»). После подключения провайдера —\n   оплата проходит через него; ручное подтверждение остаётся для офлайн/спорных платежей.",
    ),
    (
        "| checkout 503 `PAYMENT_UNAVAILABLE` | Это ожидаемое поведение Production без реального провайдера — активируйте подписку вручную |",
        "| checkout 503 `PAYMENT_UNAVAILABLE` | Внешний провайдер ещё не подключён (`Disabled`) — активируйте подписку вручную; после выбора провайдера настройте `Payments__Provider` |",
    ),
])

# ============================================================== TESTING.md
patch("docs/TESTING.md", [
    (
        "| A16 | Режимы: Development/Test — `GroupeGameBaseTest` + симулятор; Production — `GroupeGameBase`, симулятор запрещён (`503`/fail-fast), ручная активация работает |",
        "| A16 | Режимы: Development/Test — `GroupeGameBaseTest` + демо-оплата; Production — `GroupeGameBase`, оплата через внешний реальный провайдер (TBD; пока `Disabled` → checkout `503`, ручная активация), симулятор запрещён (fail-fast) |",
    ),
])

print("README/ARCH/BR/API/DEPLOY/TESTING done")
