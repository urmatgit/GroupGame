from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")


def patch(rel, pairs):
    path = root / rel
    raw = path.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for i, (old, new) in enumerate(pairs, 1):
        old_n = old.replace("\r\n", "\n")
        new_n = new.replace("\r\n", "\n")
        if old_n not in text:
            print(f"WARN {rel} #{i}: NOT FOUND -> {old_n[:80]!r}")
            continue
        text = text.replace(old_n, new_n, 1)
        print(f"OK {rel} #{i}")
    path.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))


patch("docs/DEPLOYMENT.md", [
    (
        """не создаются, оплата — через **внешний реальный провайдер** (симулятор запрещён; пока провайдер не выбран — временный `Payments:Provider=Disabled`, `Simulated` в Production
ломает старт).""",
        """не создаются, оплата — через **внешний реальный провайдер** (симулятор запрещён; пока провайдер
не выбран — временный `Payments:Provider=Disabled` и ручная активация администратором, `Simulated`
в Production ломает старт; ADR-0004).""",
    ),
    (
        """- проверяет, что в `appsettings.Production.json` `Payments:Provider=Disabled`, `AutoMigrate=false`,
  `Jwt:SigningKey` пуст (секрет только из окружения);""",
        """- проверяет production-конфиг: `Payments:Provider` не `Simulated` (сейчас временно `Disabled` — внешний
  провайдер ещё не выбран, после подключения указывается `<провайдер>`), `AutoMigrate=false`,
  `Jwt:SigningKey` пуст (секрет только из окружения);""",
    ),
    (
        "| API не стартует с «Симулятор оплаты … запрещён в Production» | В Production задан `Payments__Provider=Simulated`; уберите переменную/задайте `Disabled` |",
        "| API не стартует с «Симулятор оплаты … запрещён в Production» | В Production задан `Payments__Provider=Simulated`; задайте внешнего провайдера (когда выбран) или временный `Disabled` |",
    ),
])

patch("scripts/publish-production.ps1", [(
    """#   2. Проверяет, что опубликованный appsettings.Production.json соответствует рабочему режиму
#      (Payments:Provider=Disabled, пустой Jwt:SigningKey, AutoMigrate=false).""",
    """#   2. Проверяет, что опубликованный appsettings.Production.json соответствует рабочему режиму
#      (Payments:Provider != Simulated; сейчас временно Disabled — внешний провайдер ещё не выбран,
#      после подключения — <провайдер>; пустой Jwt:SigningKey; AutoMigrate=false).""",
)])

print("done")
