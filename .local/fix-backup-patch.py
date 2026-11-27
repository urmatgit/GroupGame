from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\.local\patch-backup-docs.py")
text = p.read_text(encoding="utf-8")
old = 'if "scripts\\\\db-backup.ps1" not in text and anchor in text:'
new = 'if "File scripts\\\\db-backup.ps1 [-InstallTask]" not in text and anchor in text:'
if old in text:
    p.write_text(text.replace(old, new), encoding="utf-8")
    print("condition fixed")
else:
    print("WARN condition not found")