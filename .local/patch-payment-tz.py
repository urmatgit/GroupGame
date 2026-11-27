from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = tz.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")

pairs = [
    # CR-04
    (
        "| CR-04 | В Production симулятор оплаты не должен работать | `Payments:Provider=Disabled`; checkout → `503 PAYMENT_UNAVAILABLE`; `simulate-payment` запрещён; `Simulated` в Production ломает старт (fail fast) | ✅ |",
        "| CR-04 | В Production оплата — через внешний реальный провайдер, не симулятор | Симулятор разрешён только Development/Test; `Simulated` в Production → fail fast. Провайдер пока не выбран, поэтому в Production временный `Payments:Provider=Disabled`: checkout → `503 PAYMENT_UNAVAILABLE`, подписку активирует администратор вручную. Когда провайдер выбран — реализация `IPaymentGateway` + `Payments:Provider=<провайдер>` (ADR-0004) | ✅ (внешний провайдер — 🔜) |",
    ),
    # §5 table row
    (
        "| **Production** | **`GroupeGameBase`** | ❌ `Disabled` | ❌ нет | только вручную (`-Migrate` / `dotnet ef database update`) |",
        "| **Production** | **`GroupeGameBase`** | **внешний реальный** (симулятор запрещён; пока провайдер не выбран — `Disabled`, ручная активация) | ❌ нет | только вручную (`-Migrate` / `dotnet ef database update`) |",
    ),
    # §5 rule 2
    (
        """2. **Production не запускает симулятор оплаты:** `Payments:Provider=Disabled`, checkout возвращает
   `503 PAYMENT_UNAVAILABLE`, `simulate-payment` запрещён, подписку активирует администратор.
   Если в Production задан `Payments:Provider=Simulated` — API **не стартует** (fail fast).""",
        """2. **Production рассчитан на внешний реальный платёжный сервис.** Симулятор оплаты в Production
   **запрещён** (`Payments:Provider=Simulated` → API не стартует, fail fast). Конкретный провайдер
   пока не выбран, поэтому в Production временно стоит `Payments:Provider=Disabled`: checkout
   возвращает `503 PAYMENT_UNAVAILABLE`, а подписку активирует администратор вручную. Когда провайдер
   выбран — реализация `IPaymentGateway` + `Payments:Provider=<провайдер>` (ADR-0004); это временное
   состояние, а не политика «оплата в Production отключена».""",
    ),
    # §17 Disabled bullet
    (
        """- `DisabledPaymentGateway` (`Payments:Provider=Disabled`) — Production по умолчанию: checkout
  возвращает понятную ошибку, активация — администратором.""",
        """- `DisabledPaymentGateway` (`Payments:Provider=Disabled`) — **временная заглушка Production** на
  период, пока внешний реальный провайдер не выбран: checkout возвращает понятную ошибку,
  активация подписки — администратором.""",
    ),
    # §17 Production paragraph
    (
        """**Production:** `Payments:Provider=Disabled`; симулятор запрещён; `Simulated` в Production —
fail fast на старте. Ошибка оплаты — `503 PAYMENT_UNAVAILABLE` (локализована). Подписку активирует
администратор вручную/подтверждением.""",
        """**Production:** оплата — через **внешний реальный провайдер** (web-сервис и/или Google Play
Billing / Apple IAP; конкретный сервис пока не выбран). Симулятор запрещён, `Simulated` в Production —
fail fast на старте. Пока провайдер не выбран/не подключён, временно `Payments:Provider=Disabled`:
ошибка оплаты `503 PAYMENT_UNAVAILABLE` (локализована), подписку активирует администратор вручную/
подтверждением (ADR-0004). После подключения провайдера оплата проходит через него; администраторское
подтверждение остаётся для ручных/офлайн-оплат и спорных платежей.""",
    ),
    # §24 scenario 5
    (
        """5. **Premium Checkout (демо):** checkout → `Pending`; simulate → `PendingApproval`; admin confirm →
   `Active` + права; admin reject → `Cancelled`; права только после подтверждения; в Production
   checkout → `503 PAYMENT_UNAVAILABLE`.""",
        """5. **Premium Checkout (демо, Development/Test):** checkout → `Pending`; simulate → `PendingApproval`;
   admin confirm → `Active` + права; admin reject → `Cancelled`; права только после подтверждения.
   **Production:** оплата через внешний реальный провайдер (TBD); пока он не подключён — временный
   `Disabled` → checkout `503` и ручная активация администратором (ADR-0004).""",
    ),
    # §29 limitations bullet
    (
        """- Реальные платёжные провайдеры не подключены: в Development/Test — симулятор с подтверждением
  администратора, в Production оплата отключена (активация администратором). Архитектура готова.""",
        """- Реальный внешний платёжный провайдер ещё не выбран/не подключён. В Development/Test — демо-симулятор
  с подтверждением администратора; в Production — временный `Disabled` (checkout 503, активация
  администратором), хотя целевая схема Production — внешний реальный сервис. Архитектура готова:
  `IPaymentGateway` + `Payments:Provider` (ADR-0004); это временное состояние, а не «оплата отключена».""",
    ),
    # §29 next steps item 1
    (
        """1. Подключение реального платёжного провайдера (ЮKassa/Stripe) и/или Google Play Billing/Apple IAP
   через `IPaymentGateway` + подтверждение оплаты/вебхуки.""",
        """1. Выбор и подключение внешнего реального платёжного провайдера (ЮKassa/Stripe и/или Google Play
   Billing/Apple IAP) через `IPaymentGateway` + подтверждение оплаты/вебхуки; после этого в Production
   `Payments:Provider=<провайдер>`, временный `Disabled` снимается.""",
    ),
    # A16
    (
        "| A16 | Режимы: Development/Test — `GroupeGameBaseTest` + симулятор; Production — `GroupeGameBase`, симулятор запрещён (`503`/fail-fast), ручная активация работает |",
        "| A16 | Режимы: Development/Test — `GroupeGameBaseTest` + демо-оплата; Production — `GroupeGameBase`, оплата через внешний реальный провайдер (TBD; пока `Disabled` → checkout `503`, ручная активация), симулятор запрещён (fail-fast) |",
    ),
    # env table
    (
        "| `Payments__Provider` | `Simulated` (Dev/Test) / `Disabled` (Production) |",
        "| `Payments__Provider` | `Simulated` (только Dev/Test) / `Disabled` (Production, временно пока внешний провайдер не выбран) / `<провайдер>` (Production после подключения) |",
    ),
    # §28 ADR list
    (
        """`docs/adr/0001-background-jobs-quartz.md`, `docs/adr/0002-cqrs.md`,
`docs/adr/0003-native-aot-not-used.md`""",
        """`docs/adr/0001-background-jobs-quartz.md`, `docs/adr/0002-cqrs.md`,
`docs/adr/0003-native-aot-not-used.md`, `docs/adr/0004-production-payments-external-tbd.md`""",
    ),
    # Appendix D items 7-8
    (
        """7. Режимы Development/Test/Production с базами `GroupeGameBaseTest`/`GroupeGameBase` и запретом
   симулятора оплаты в Production.
8. Платёжный слой — заменяемый `IPaymentGateway`; ручное подтверждение оплаты администратором
   в демо-режиме.""",
        """7. Режимы Development/Test/Production с базами `GroupeGameBaseTest`/`GroupeGameBase`; симулятор
   оплаты запрещён в Production.
8. Платёжный слой — заменяемый `IPaymentGateway`. Production — внешний реальный провайдер (пока не
   выбран: временный `Disabled` и ручная активация администратором, ADR-0004); симулятор — только
   Development/Test.""",
    ),
]

for i, (old, new) in enumerate(pairs, 1):
    old_n = old.replace("\r\n", "\n")
    new_n = new.replace("\r\n", "\n")
    if old_n not in text:
        print(f"WARN TZ #{i}: NOT FOUND -> {old_n[:80]!r}")
        continue
    text = text.replace(old_n, new_n, 1)
    print(f"OK TZ #{i}")

tz.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# TESTING: добавить A17 (режимы) после A16
t = root / "docs" / "TESTING.md"
raw = t.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
a16 = "| A16 | Premium: checkout → `Pending`, оплата на странице-симуляторе → `PendingApproval`, подтверждение администратором → `Active` и права; отклонение → `Cancelled`; до подтверждения прав нет | `IntegrationTests/Admin/AdminSubscriptionsTests.PaymentFlow_*`, `SubscriptionsTests.Checkout_CreatesPendingPayment_SimulatedPaymentAwaitsAdminApproval` |"
a17 = "| A17 | Режимы: Development/Test — `GroupeGameBaseTest` + демо-оплата; Production — `GroupeGameBase`, оплата через внешний реальный провайдер (TBD; пока `Disabled` → checkout `503`, ручная активация), симулятор запрещён (fail-fast) | `PaymentGatewayResolverTests`, `scripts\\run-api.ps1 -Mode` |"
if "| A17 |" not in text and a16 in text:
    text = text.replace(a16, a16 + "\n" + a17, 1)
    t.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK TESTING A17")
else:
    print("WARN TESTING A17 anchor")

print("done")
