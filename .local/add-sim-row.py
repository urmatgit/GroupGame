from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\docs\API.md")
raw = p.read_bytes().decode("utf-8")
anchor = '| POST | `/api/subscriptions/checkout` |'
idx = raw.find(anchor)
if idx >= 0:
    line_end = raw.find("\r\n", idx)
    row = '\r\n| POST | `/api/subscriptions/{id}/simulate-payment` | «оплата» на странице-симуляторе внешнего сервиса: подписка → `PendingApproval` (ждёт подтверждения администратора) |'
    if "/api/subscriptions/{id}/simulate-payment`" not in raw[:line_end]:
        raw = raw[:line_end] + row + raw[line_end:]
        p.write_bytes(raw.encode("utf-8"))
        print("OK simulate row inserted")
    else:
        print("already there")
else:
    print("anchor missing")