from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

# 1) build-apk: validation must not call Write-Step before it is defined
p = root / "scripts" / "build-apk.ps1"
raw = p.read_bytes()
has_bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if has_bom else "utf-8").replace("\r\n", "\n")
old = "    Write-Step 'Режим: PRODUCTION (release-подпись, без доверия dev-сертификату).'"
new = "    Write-Output '==> Режим: PRODUCTION (release-подпись, без доверия dev-сертификату).'"
if old in text:
    text = text.replace(old, new, 1)
    print("OK build-apk validation fixed")
else:
    print("WARN build-apk validation line not found")
p.write_bytes(("\ufeff" if has_bom else "" + text.replace("\n", "\r\n")).encode("utf-8") if has_bom else text.replace("\n", "\r\n").encode("utf-8"))
print("build-apk written")

# 2) publish-production: drop unused $apiVersion block
p2 = root / "scripts" / "publish-production.ps1"
raw2 = p2.read_bytes()
has_bom2 = raw2[:3] == b"\xef\xbb\xbf"
text2 = raw2.decode("utf-8-sig" if has_bom2 else "utf-8").replace("\r\n", "\n")
old2 = "$apiVersion = (Get-Content (Join-Path $root 'Directory.Build.props') -Raw) -match '<Version>([^<]+)</Version>'\n"
if old2 in text2:
    text2 = text2.replace(old2, "", 1)
    print("OK publish unused line removed")
else:
    print("WARN publish line not found")
p2.write_bytes((("\ufeff" if has_bom2 else "") + text2.replace("\n", "\r\n")).encode("utf-8"))
print("publish written")
