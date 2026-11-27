from pathlib import Path
for name in ("db-backup.sh","db-sync.sh"):
    p = Path(r"C:\Git\My\GroupGame\scripts") / name
    b = p.read_bytes()
    print(name, "bytes", len(b), "CRLF", b.count(b"\r\n"), "LF", b.count(b"\n"), "shebang", b[:40])