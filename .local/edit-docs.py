from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
docs = root / "docs"


def update(path: Path, replacements):
    text = path.read_text(encoding="utf-8")
    normalized = text.replace("\r\n", "\n")
    for old, new in replacements:
        if old not in normalized:
            print(f"WARN: not found in {path.name}: {old[:60]!r}")
            continue
        normalized = normalized.replace(old, new, 1)
        print(f"OK: replaced in {path.name}")
    path.write_text(normalized.replace("\n", "\r\n"), encoding="utf-8")


update(docs / "ARCHITECTURE.md", [(
    """* Реальные платежи (Google Play Billing / Apple IAP / web) не подключены. Платёжный слой вынесен за
  заменяемый интерфейс `IPaymentGateway` (`GroupGame.Application/Features/Payments`): в MVP
  зарегистрирован `SimulatedPaymentGateway` (настройки `Payments:Provider`, `Payments:SimulatedAutoApprove`),
  а `HandleBillingWebhookCommand` уже принимает подписанные callback-и. Подключение реального
  провайдера — новая реализация интерфейса + ветка регистрации в `PaymentsModule`, без изменения
  обработчиков подписок.""",
    """* Реальные платежи (Google Play Billing / Apple IAP / web) не подключены. Платёжный слой вынесен за
  заменяемый интерфейс `IPaymentGateway` (`GroupGame.Application/Features/Payments`): в MVP
  зарегистрирован `SimulatedPaymentGateway` (`Payments:Provider=Simulated`). Демо-флоу Premium:
  checkout создаёт подписку `Pending` и платёж → клиент открывает страницу-симулятор оплаты и вызывает
  `simulate-payment` (подписка `PendingApproval`, деньги не списываются) → администратор подтверждает
  оплату (`confirm-payment`), подписка становится `Active` и выдаёт права; до подтверждения права
  не действуют. `HandleBillingWebhookCommand` принимает подписанные callback-и реальных провайдеров.
  Подключение реального сервиса — новая реализация интерфейса + ветка регистрации в `PaymentsModule`,
  без изменения обработчиков подписок.""",
)])

update(docs / "BUSINESS_RULES.md", [(
    """| R39 | Платёжные callback идемпотентны, привязка к провайдеру (`Manual/GooglePlay/Apple/Web/Simulated`); оплата подписки идёт через заменяемый `IPaymentGateway` (в MVP — симулятор) |""",
    """| R39 | Платёжные callback идемпотентны, привязка к провайдеру (`Manual/GooglePlay/Apple/Web/Simulated`); оплата подписки идёт через заменяемый `IPaymentGateway` (в MVP — симулятор внешнего сервиса) |""",
)])

r59_anchor = """| R59 | Администратор вручную управляет подписками пользователя"""
r61 = """| R61 | Оплата Premium — двухшаговый демо-флоу: checkout создаёт подписку `Pending`; клиент «оплачивает» на странице-симуляторе внешнего сервиса (`simulate-payment` → `PendingApproval`, деньги не списываются); администратор подтверждает оплату (`confirm-payment` → `Active` и права выдаются) или отклоняет (`reject-payment` → `Cancelled`). До подтверждения администратором права не действуют; решение администратора пишется в `AuditLog` и уведомляет игрока | `CheckoutCommandHandler`, `SimulateSubscriptionPaymentCommand`, `ConfirmSubscriptionPaymentCommand`, `/api/subscriptions/{id}/simulate-payment`, `/api/admin/subscriptions/{id}/confirm-payment` | `SubscriptionsTests.Checkout_CreatesPendingPayment_SimulatedPaymentAwaitsAdminApproval`, `AdminSubscriptionsTests.PaymentFlow_*` |
"""
text = (docs / "BUSINESS_RULES.md").read_text(encoding="utf-8").replace("\r\n", "\n")
if "R61 |" not in text:
    lines = text.split("\n")
    for index, line in enumerate(lines):
        if line.startswith(r59_anchor[:40]):
            lines.insert(index + 1, r61.rstrip("\n"))
            break
    else:
        print("WARN: R59 anchor not found, appending R61 before security section")
        marker = "## 9. Безопасность"
        position = text.find(marker)
        text = text[:position] + r61 + "\n" + text[position:]
        lines = text.split("\n")
    (docs / "BUSINESS_RULES.md").write_text("\n".join(lines).replace("\n", "\r\n"), encoding="utf-8")
    print("OK: R61 added")
else:
    print("OK: R61 already present")

update(docs / "TESTING.md", [(
    """| A15 | За 12 часов до игры участнику основного состава приходит `Reminder12h`; повторно не отправляется | `IntegrationTests/Games/GameJobsTests.Reminders_Send12hNoticeWhenGameStartsInTenHours` |""",
    """| A15 | За 12 часов до игры участнику основного состава приходит `Reminder12h`; повторно не отправляется | `IntegrationTests/Games/GameJobsTests.Reminders_Send12hNoticeWhenGameStartsInTenHours` |
| A16 | Premium: checkout → `Pending`, оплата на странице-симуляторе → `PendingApproval`, подтверждение администратором → `Active` и права; отклонение → `Cancelled`; до подтверждения прав нет | `IntegrationTests/Admin/AdminSubscriptionsTests.PaymentFlow_*`, `SubscriptionsTests.Checkout_CreatesPendingPayment_SimulatedPaymentAwaitsAdminApproval` |""",
)])

print("done")
