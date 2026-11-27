from pathlib import Path

path = Path(r"C:\Git\My\GroupGame\README.md")
text = path.read_text(encoding="utf-8").replace("\r\n", "\n")

old = """**Оплата подписки (заменяемый провайдер).** Checkout проходит через интерфейс `IPaymentGateway`;
в демо подключён `SimulatedPaymentGateway` — оплата подтверждается без реального списания
(`Payments:Provider=Simulated`, `Payments:SimulatedAutoApprove`). Реальный сервис (ЮKassa, Stripe,
Google Play) подключается новой реализацией интерфейса в `PaymentsModule`, без изменения
обработчиков и API; идемпотентный `POST /api/billing/webhook` уже поддерживается."""

new = """**Оплата подписки (заменяемый провайдер).** Checkout проходит через интерфейс `IPaymentGateway`;
в демо подключён `SimulatedPaymentGateway` (`Payments:Provider=Simulated`), который имитирует
внешний платёжный сервис без реального списания. Флоу Premium: «Подключить» → checkout создаёт
подписку `Pending` и платёж → открывается страница-симулятор оплаты (GroupPay, демо-карта) →
«Оплатить» переводит подписку в `PendingApproval` → администратор подтверждает оплату, и подписка
становится `Active` с выдачей прав (либо отклоняет — `Cancelled`). До подтверждения администратором
права не действуют. Реальный сервис (ЮKassa, Stripe, Google Play) подключается новой реализацией
интерфейса в `PaymentsModule`, без изменения обработчиков и API; идемпотентный
`POST /api/billing/webhook` уже поддерживается."""

if old in text:
    text = text.replace(old, new, 1)
    print("OK: README payment section replaced")
else:
    print("WARN: README payment paragraph not found")

path.write_text(text.replace("\n", "\r\n"), encoding="utf-8")
print("done")
