from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\scripts\db-sync.ps1")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8")
text = text.replace("$script:PgBin", "$PgBin")
p.write_bytes((("\ufeff" if bom else "") + text).encode("utf-8"))
print("fixed sync PgBin refs")