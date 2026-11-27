from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\docs\BUSINESS_RULES.md")
raw = p.read_bytes().decode("utf-8")
text = raw.replace("\r\n", "\n")
text = text.replace(
    "оплата подписки идёт через заменяемый `IPaymentGateway` (в MVP — симулятор)",
    "оплата подписки идёт через заменяемый `IPaymentGateway` (в MVP — симулятор внешнего сервиса)")
r61 = "| R61 | Оплата Premium — двухшаговый демо-флоу: checkout создаёт подписку `Pending`; клиент «оплачивает» на странице-симуляторе внешнего сервиса (`simulate-payment` → `PendingApproval`, деньги не списываются); администратор подтверждает оплату (`confirm-payment` → `Active` и права выдаются) или отклоняет (`reject-payment` → `Cancelled`). До подтверждения администратором права не действуют; решение администратора пишется в `AuditLog` и уведомляет игрока | `CheckoutCommandHandler`, `SimulateSubscriptionPaymentCommand`, `ConfirmSubscriptionPaymentCommand`, `/api/subscriptions/{id}/simulate-payment`, `/api/admin/subscriptions/{id}/confirm-payment` | `SubscriptionsTests.Checkout_CreatesPendingPayment_SimulatedPaymentAwaitsAdminApproval`, `AdminSubscriptionsTests.PaymentFlow_*` |"
lines = text.split("\n")
if not any(line.startswith("| R61 |") for line in lines):
    for i, line in enumerate(lines):
        if line.startswith("| R60 |"):
            lines.insert(i + 1, r61)
            break
    else:
        raise SystemExit("R60 not found")
out = "\n".join(lines)
if not out.endswith("\n"):
    out += "\n"
p.write_bytes(out.replace("\n", "\r\n").encode("utf-8"))
print("OK, size:", len(out))