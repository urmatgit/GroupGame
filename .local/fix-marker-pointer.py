from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\components\map\MapView.tsx")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
old = """            data-marker-id={item.id}
            onClick={(event) => {
              event.stopPropagation();
              onMarkerClick(item.id, item.point);
            }}"""
new = """            data-marker-id={item.id}
            onPointerDown={(event) => event.stopPropagation()}
            onPointerUp={(event) => event.stopPropagation()}
            onClick={(event) => {
              event.stopPropagation();
              onMarkerClick(item.id, item.point);
            }}"""
if old in text:
    text = text.replace(old, new, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK marker pointer fix")
else:
    print("WARN anchor")