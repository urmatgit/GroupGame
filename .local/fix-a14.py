from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\docs\TESTING.md")
raw = p.read_bytes().decode("utf-8")
old = "| A14 | Оплата подписки проходит через заменяемый `IPaymentGateway`: checkout в демо-режиме подтверждается симулятором (`provider: Simulated`, `externalId: sim_*`) | `UnitTests/Subscriptions/PaymentGatewayTests`, `AdminSubscriptionsTests.Checkout_GoesThroughSimulatedPaymentGateway` |"
new = "| A14 | Оплата подписки проходит через заменяемый `IPaymentGateway`: checkout создаёт `Pending`-подписку и платёж симулятора (`provider: Simulated`, `externalId: sim_*`); активация — только после подтверждения администратора | `UnitTests/Subscriptions/PaymentGatewayTests`, `SubscriptionsTests.Checkout_CreatesPendingPayment_SimulatedPaymentAwaitsAdminApproval` |"
if old in raw:
    p.write_bytes(raw.replace(old, new).encode("utf-8"))
    print("OK A14 updated")
else:
    print("WARN A14 not found")