from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\styles\player.css")
raw = p.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
anchor = ".map__controls {"
add = """/* Каталог: вкладки «Список» / «На карте» и карта найденных игр. */
.player-catalog__tabs {
  margin: 16px 0 8px;
}

.catalog-map {
  overflow: hidden;
  border: 1px solid var(--line);
  border-radius: var(--radius-lg);
}

.catalog-map__hint {
  margin: 8px 0 0;
}

.catalog-map__selected {
  max-width: 420px;
  margin-top: 16px;
}

.catalog-map__no-coords {
  margin-top: 8px;
}

.map__marker--button {
  padding: 0;
  border: 0;
  background: transparent;
  color: inherit;
  font: inherit;
  pointer-events: auto;
  cursor: pointer;
}

.map__marker--button:focus-visible {
  border-radius: 10px;
  outline: 3px solid rgba(37, 99, 235, 0.45);
  outline-offset: 4px;
}

.map__marker--active .map__marker-pin {
  background: var(--danger);
  transform: rotate(-45deg) scale(1.12);
}

.map__marker-label {
  position: absolute;
  left: 50%;
  bottom: calc(100% + 2px);
  padding: 1px 6px;
  border-radius: 6px;
  background: rgba(15, 23, 42, 0.85);
  color: #fff;
  font-size: 11px;
  font-weight: 600;
  white-space: nowrap;
  transform: translateX(-50%);
}

.map__controls {"""
if anchor in text and ".catalog-map" not in text:
    text = text.replace(anchor, add, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK CSS")
else:
    print("WARN CSS anchor/already")