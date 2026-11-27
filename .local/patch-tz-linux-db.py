from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\Docs_source\Group_Game_Единое_ТЗ_для_ИИ_v4.md")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
pairs = [
    ("`scripts\\db-backup.ps1`, Task Scheduler/cron,", "`scripts/db-backup.sh`, systemd-таймер/cron,"),
    ("`GroupeGameBase` \\u2192 `GroupeGameBaseTest` (`scripts\\db-sync.ps1`)",
     "`GroupeGameBase` \\u2192 `GroupeGameBaseTest` (`scripts/db-sync.sh`)"),
    ("powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-backup.ps1 [-InstallTask]\n"
     "powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\db-sync.ps1",
     "sudo -u groupgame /opt/groupgame/scripts/db-backup.sh          # backup (systemd timer)\n"
     "sudo -u groupgame /opt/groupgame/scripts/db-sync.sh            # GroupeGameBase -> GroupeGameBaseTest\n"
     "# Windows local dev: scripts\\db-backup.ps1 / scripts\\db-sync.ps1"),
]
for old, new in pairs:
    if old in text:
        text = text.replace(old, new, 1)
        print("OK")
    else:
        print("WARN", repr(old[:40]))
p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("written")