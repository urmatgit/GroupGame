from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

# 1) Report: DB verification section
p = root / "docs" / "LOAD_TEST_REPORT.md"
text = p.read_text(encoding="utf-8")
anchor = "## Латентность"
add = """## Проверка данных в тестовой БД (`GroupeGameBaseTest`)

| Метрика | Значение |
|---|---:|
| Всего пользователей | 1014 |
| Пользователей нагрузочного прогона (`load-*`) | 1005 |
| Игр нагрузочного прогона («Нагрузочная игра …») | 125 |
| Участий в этих играх | 1005 |
| Активных подписок | 107 |
| Уведомлений | 2454 |
| Жалоб | 26 |

Числа включают 5 пользователей/5 игр smoke-прогона и данные, бывшие в тестовой БД до теста.

## Латентность"""
if "Проверка данных в тестовой БД" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    p.write_text(text, encoding="utf-8")
    print("OK report DB section")
else:
    print("WARN report anchor")

# 2) TZ: CR-33
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = tz.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
if "CR-33" not in text:
    lines = text.split("\n")
    for i, line in enumerate(lines):
        if line.startswith("| CR-32 |"):
            lines.insert(i + 1, "| CR-33 | Нагрузочное тестирование (≈1000 пользователей) | Симуляция реальной работы на тестовом контуре: регистрация/вход 1000 пользователей, 120 игр, Premium-организаторы, запись/отмена, уведомления, жалобы/модерация, оплата, админ-разделы; отчёт `docs/LOAD_TEST_REPORT.md`, скрипт `scripts/loadtest/simulate.mjs`. Production не затрагивается | ✅ |")
            text = "\n".join(lines)
            print("OK CR-33")
            break
tz.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# 3) README docs table row + load testing mention
r = root / "README.md"
raw = r.read_bytes(); rb = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if rb else "utf-8").replace("\r\n", "\n")
row_anchor = "| [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md) | публикация в Production: backend, web, БД, Android AAB, Google Play, откат |"
row = "| [`docs/LOAD_TESTING.md`](docs/LOAD_TESTING.md) | нагрузочная имитация ≈1000 пользователей: запуск, отчёт, ограничения |\n" + row_anchor
if "docs/LOAD_TESTING.md" not in text and row_anchor in text:
    text = text.replace(row_anchor, row, 1)
    print("OK README docs row")
else:
    print("WARN README docs row")
# Add short verification line in "Тесты и качество"
anchor2 = "## Тесты и качество"
if "Нагрузочное тестирование 1000 пользователей" not in text and anchor2 in text:
    text = text.replace(anchor2, anchor2 + "\n\nНагрузочное тестирование: `node scripts/loadtest/simulate.mjs` (1000 пользователей, Test-контур) — результат **PASS** в [`docs/LOAD_TEST_REPORT.md`](docs/LOAD_TEST_REPORT.md).", 1)
    print("OK README load mention")
else:
    print("WARN README load mention")
r.write_bytes((("\ufeff" if rb else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("done")