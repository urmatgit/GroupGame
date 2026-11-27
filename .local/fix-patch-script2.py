from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\.local\patch-payment-clarify-code.py")
text = p.read_text(encoding="utf-8")
old = '''patch("scripts/publish-production.ps1", [(
    """    throw "appsettings.Production.json: Payments:Provider=$provider, ожидается Disabled (симулятор оплаты в Production запрещён)."
"""
,
    """    throw "appsettings.Production.json: Payments:Provider=$provider; симулятор в Production запрещён. " +
          "Ожидается внешний реальный провайдер или временный Disabled (провайдер ещё не выбран)."
"""
,''''
new = '''patch("scripts/publish-production.ps1", [(
    """if ($provider -ne 'Disabled') {
    throw "appsettings.Production.json: Payments:Provider=$provider, ожидается Disabled (симулятор оплаты в Production запрещён)."
}"""
,
    """if ($provider -eq 'Simulated') {
    throw "appsettings.Production.json: Payments:Provider=Simulated; симулятор в Production запрещён. " +
          "Ожидается внешний реальный провайдер или временный Disabled (провайдер ещё не выбран)."
}"""
,''''
if old in text:
    p.write_text(text.replace(old, new), encoding="utf-8")
    print("patch script fixed")
else:
    print("WARN pattern not found")