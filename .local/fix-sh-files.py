from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def fix(rel, pairs):
    p = root / rel
    b = p.read_bytes().decode("utf-8")
    for old,new in pairs:
        if old not in b:
            print("WARN", rel, old[:50])
            continue
        b = b.replace(old,new,1)
    p.write_bytes(b.encode("utf-8"))
    print("OK", rel)

fix("scripts/db-backup.sh", [("\nQS=\"\"\n", "\n")])
fix("scripts/db-sync.sh", [(
    'psql_db postgres "DROP DATABASE IF EXISTS \\"${TGT}\\"" >/dev/null',
    'psql_db postgres "DROP DATABASE IF EXISTS \\"${TGT}\\" WITH (FORCE)" >/dev/null'
)])
fix("deploy/systemd/groupgame-db-backup.service", [(
    "ExecStart=/opt/groupgame/scripts/db-backup.sh",
    "ExecStart=/bin/bash /opt/groupgame/scripts/db-backup.sh"
)])
fix("deploy/systemd/groupgame-db-sync.service", [(
    "ExecStart=/opt/groupgame/scripts/db-sync.sh",
    "ExecStart=/bin/bash /opt/groupgame/scripts/db-sync.sh"
)])