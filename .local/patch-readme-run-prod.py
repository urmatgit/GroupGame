from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\README.md")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
anchor = """# опционально: -ReadyToRun (быстрее старт), -SelfContained $false (нужен .NET runtime на VPS)"""
add = anchor + """

#### Запуск Production на Ubuntu

```bash
sudo install -d -o groupgame -g groupgame -m 750 /opt/groupgame/api /etc/groupgame
sudo rsync -a --delete artifacts/production/api/ /opt/groupgame/api/
sudo install -o root -g groupgame -m 640 deploy/groupgame-api.env.example /etc/groupgame/api.env
sudo nano /etc/groupgame/api.env                 # ConnectionStrings__Default, Jwt__SigningKey, Seed__*
sudo cp deploy/systemd/groupgame-api.service /etc/systemd/system/
sudo systemctl daemon-reload && sudo systemctl enable --now groupgame-api
systemctl status groupgame-api --no-pager
curl -k https://127.0.0.1:5443/health/ready      # 200
```

Локально на Windows Production можно проверить так:
`scripts\\run-api.ps1 -Mode Production -Migrate` (первый запуск) или
`scripts\\run-api.ps1 -Mode Production` (миграции выключены, как в проде)."""
if anchor in text and "groupgame-api.service" not in text:
    text = text.replace(anchor, add, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK README run prod")
else:
    print("WARN README anchor/already")