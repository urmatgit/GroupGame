from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def fix(rel, old, new):
    p = root / rel
    raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    if old in text:
        text = text.replace(old, new, 1)
        p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
        print("OK", rel)
    else:
        print("WARN", rel)

fix("deploy/systemd/groupgame-api.service",
    "ReadWritePaths=/opt/groupgame/api/wwwroot",
    "ReadWritePaths=/opt/groupgame/api/wwwroot /opt/groupgame/api/.local")
fix("docs/DEPLOYMENT.md",
    "sudo install -d -o groupgame -g groupgame -m 750 /opt/groupgame/api /opt/groupgame/api/wwwroot /etc/groupgame",
    "sudo install -d -o groupgame -g groupgame -m 750 /opt/groupgame/api /opt/groupgame/api/wwwroot \\\n  /opt/groupgame/api/.local /etc/groupgame")
fix("README.md",
    "sudo install -d -o groupgame -g groupgame -m 750 /opt/groupgame/api /etc/groupgame",
    "sudo install -d -o groupgame -g groupgame -m 750 /opt/groupgame/api /opt/groupgame/api/.local /etc/groupgame")