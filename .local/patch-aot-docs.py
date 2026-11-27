from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

# ---------- 1. csproj: явно запретить AOT/trimming ----------
p = root / "src" / "GroupGame.Api" / "GroupGame.Api.csproj"
text = p.read_bytes().decode("utf-8").replace("\r\n", "\n")
if "<PublishAot>" not in text:
    text = text.replace(
        "    <UserSecretsId>groupgame-api</UserSecretsId>\n    <Nullable>enable</Nullable>\n",
        "    <UserSecretsId>groupgame-api</UserSecretsId>\n    <Nullable>enable</Nullable>\n"
        "    <!-- ADR-0003: Native AOT и trimming не используются (EF Core/reflection). -->\n"
        "    <PublishAot>false</PublishAot>\n"
        "    <PublishTrimmed>false</PublishTrimmed>\n"
        "    <ServerGarbageCollection>true</ServerGarbageCollection>\n", 1)
    p.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
    print("OK csproj flags")
else:
    print("WARN csproj already has flags")

# ---------- 2. docs/DEPLOYMENT.md ----------
d = root / "docs" / "DEPLOYMENT.md"
text = d.read_bytes().decode("utf-8").replace("\r\n", "\n")
anchor = """# ARM-сервер
... -Runtime linux-arm64
```
"""
add = """# ARM-сервер
... -Runtime linux-arm64
```

> **Native AOT не используется** (ADR-0003): в .NET 10 EF Core AOT остаётся экспериментальным
> (нужны compiled model/предкомпилированные запросы), а архитектура использует рефлексию и
> сканирование модулей; кросс-компиляция AOT Linux с Windows также не поддерживается. Вместо AOT —
> self-contained `linux-x64` + ReadyToRun + Server GC, без trimming.
"""
if "Native AOT не используется" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    d.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
    print("OK DEPLOYMENT AOT note")
else:
    print("WARN DEPLOYMENT anchor/note")

# ---------- 3. ТЗ v4 ----------
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
text = tz.read_bytes().decode("utf-8").replace("\r\n", "\n")

# §26: bullet про производительность/публикацию
anchor26 = "- **Эксплуатация:** резервное копирование PostgreSQL и проверка восстановления; конфигурация"
bullet26 = ("- **Производительность/публикация:** backend публикуется self-contained `linux-x64` + ReadyToRun\n"
            "  (+ Server GC, без trimming); **Native AOT не используется** (ADR-0003: EF Core 10 AOT\n"
            "  экспериментальный, архитектура с рефлексией/сканированием модулей, кросс-компиляция AOT\n"
            "  Linux с Windows не поддерживается).\n")
if "Native AOT не используется" not in text and anchor26 in text:
    text = text.replace(anchor26, bullet26 + anchor26, 1)
    print("OK TZ §26 bullet")
else:
    print("WARN TZ §26")

# §29 limitations: bullet
anchor29 = "- Масштабирование Quartz на несколько инстансов потребует `AdoJobStore` (код задач не меняется)."
bullet29 = ("- Native AOT для backend не используется (ADR-0003): ограничения EF Core 10 (compiled model,\n"
            "  предкомпилированные запросы) и рефлексия/DI-сканирование; выбран вариант self-contained\n"
            "  linux-x64 + ReadyToRun. Триггеры пересмотра — GA-поддержка AOT в EF Core/Npgsql, требования\n"
            "  к cold start/памяти или Linux-сборка в CI.\n")
if "ADR-0003" not in text.split("## 29.")[-1] and anchor29 in text:
    text = text.replace(anchor29, bullet29 + anchor29, 1)
    print("OK TZ §29 bullet")
else:
    print("WARN TZ §29")

# §28 documents: add ADR-0003 to list
text = text.replace(
    "`docs/adr/0001-background-jobs-quartz.md`, `docs/adr/0002-cqrs.md`",
    "`docs/adr/0001-background-jobs-quartz.md`, `docs/adr/0002-cqrs.md`,\n`docs/adr/0003-native-aot-not-used.md`")

tz.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
print("done")
