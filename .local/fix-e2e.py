from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\.local\e2e\verify-premium-payment.mjs")
text = p.read_text(encoding="utf-8")
old = "await adminPage.goto(`${BASE}/admin/subscriptions?status=PendingApproval`, { waitUntil: 'domcontentloaded' });"
new = "await adminPage.goto(`${BASE}/admin/subscriptions?tab=subscriptions`, { waitUntil: 'domcontentloaded' });"
if old in text:
    p.write_text(text.replace(old, new), encoding="utf-8")
    print("OK tab param fixed")
else:
    print("WARN not found")