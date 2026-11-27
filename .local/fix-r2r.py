from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\scripts\publish-production.ps1")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
old = "    [bool]$ReadyToRun = $false,"
new = "    [switch]$ReadyToRun,"
if old in text:
    text = text.replace(old, new, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK switch")
else:
    print("WARN not found")