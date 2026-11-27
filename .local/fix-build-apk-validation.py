from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\scripts\build-apk.ps1")
raw = p.read_bytes()
has_bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if has_bom else "utf-8").replace("\r\n", "\n")
old = "    Write-Step 'Режим: PRODUCTION (release-подпись, без доверия dev-сертификату).'"
new = "    Write-Output '==> Режим: PRODUCTION (release-подпись, без доверия dev-сертификату).'"
if old in text:
    text = text.replace(old, new, 1)
    print("OK validation fixed")
else:
    print("WARN validation line not found")
p.write_bytes((("\ufeff" if has_bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("written", p.stat().st_size, "bytes")