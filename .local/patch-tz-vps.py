from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\Docs_source\Group_Game_Единое_ТЗ_для_ИИ_v4.md")
text = p.read_bytes().decode("utf-8").replace("\r\n", "\n")
anchor = "- **Эксплуатация:** резервное копирование PostgreSQL и проверка восстановления; конфигурация"
bullet = ("- **Инфраструктура (старт):** Ubuntu 24.04 LTS x86_64, **2 vCPU / 4 ГБ RAM / 80 ГБ NVMe**\n"
          "  (+ swap 2 ГБ), nginx TLS + Kestrel + PostgreSQL на одном VPS; рост — 4 vCPU/8 ГБ/160 ГБ\n"
          "  или вынос БД на отдельный сервер (см. `docs/DEPLOYMENT.md` §1.1).\n")
if "Инфраструктура (старт)" not in text and anchor in text:
    text = text.replace(anchor, bullet + anchor, 1)
    p.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
    print("OK TZ v4 infra bullet")
else:
    print("WARN TZ anchor/bullet")