from pathlib import Path

path = Path(r"C:\Git\My\GroupGame\docs\API.md")
text = path.read_text(encoding="utf-8").replace("\r\n", "\n")

rows_old = [
    '| POST | `/api/subscriptions/checkout` | активация плана через платёжный сервис `{planCode}`; в MVP оплату имитирует симулятор (`provider: "Simulated"`) |',
]
rows_new = [
    '| POST | `/api/subscriptions/checkout` | создаёт подписку в статусе `Pending` и платёж во внешнем сервисе `{planCode}` (в MVP — симулятор, `provider: "Simulated"`) |',
    '| POST | `/api/subscriptions/{id}/simulate-payment` | «оплата» на странице-симуляторе внешнего сервиса: подписка → `PendingApproval` (ждёт подтверждения администратора) |',
]
for old, new in zip(rows_old, rows_new):
    if old in text:
        text = text.replace(old, new, 1)
        print("OK row replaced")
    else:
        print("WARN row not found")

# add simulate row if the new row wasn't inserted yet
if "/api/subscriptions/{id}/simulate-payment`" not in text:
    anchor = "| POST | `/api/subscriptions/checkout` | создаёт подписку в статусе `Pending`"
    idx = text.find(anchor)
    if idx >= 0:
        line_end = text.find("\n", idx)
        text = text[:line_end + 1] + rows_new[1] + "\n" + text[line_end + 1:]
        print("OK simulate row inserted")
    else:
        print("WARN checkout anchor not found")

for stale in [
    "`Payments:SimulatedAutoApprove`",
    "`Payments:SimulatedAutoApprove: false`",
]:
    if stale in text:
        text = text.replace(stale, "`Payments:SimulatedAutoApprove` больше не используется (симулятор всегда создаёт `Pending`)", 1)
        print("OK stale option mention updated")

path.write_text(text.replace("\n", "\r\n"), encoding="utf-8")
print("done")
