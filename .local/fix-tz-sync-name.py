from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\Docs_source\Group_Game_Единое_ТЗ_для_ИИ_v4.md")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8")
old = "scripts\\db-sync.ps1"
if old in text:
    text = text.replace(old, "scripts/db-sync.sh", 1)
    p.write_bytes((("\ufeff" if bom else "") + text).encode("utf-8"))
    print("OK")
else:
    print("WARN")