from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\.local\e2e\verify-premium-payment.mjs")
text = p.read_text(encoding="utf-8")
old = "await dialog.getByText('Подтверждение оплаты').first().waitFor({ timeout: 10000 });\n  await adminPage.screenshot("
new = "await dialog.getByText('Подтверждение оплаты').first().waitFor({ timeout: 10000 });\n  await adminPage.waitForTimeout(600);\n  await adminPage.screenshot("
if old in text:
    p.write_text(text.replace(old, new), encoding="utf-8")
    print("OK delay added")
else:
    print("WARN not found")