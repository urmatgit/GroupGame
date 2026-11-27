from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\README.md")
text = p.read_bytes().decode("utf-8").replace("\r\n", "\n")
row_anchor = "| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | слои, диаграммы, ключевые сценарии, безопасность, эксплуатация |"
row = "| [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md) | публикация в Production: backend, web, БД, Android AAB, Google Play, откат |\n" + row_anchor
if "| [`docs/DEPLOYMENT.md`]" not in text and row_anchor in text:
    text = text.replace(row_anchor, row, 1)
    p.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
    print("OK README docs row")
else:
    print("WARN row exists or anchor missing")