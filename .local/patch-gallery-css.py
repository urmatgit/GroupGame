from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\styles\player.css")
text = p.read_text(encoding="utf-8")
anchor = ".rich-text {"
add = """.game-gallery {
  display: flex;
  gap: 10px;
  overflow-x: auto;
  padding-bottom: 8px;
  margin-bottom: 16px;
}

.game-gallery__item {
  position: relative;
  flex: 0 0 180px;
  border-radius: 12px;
  overflow: hidden;
  border: 1px solid var(--line);
  background: var(--surface);
}

.game-gallery__item--cover {
  border-color: var(--primary);
  box-shadow: 0 0 0 2px rgba(37, 99, 235, 0.18);
}

.game-gallery__image-button {
  display: block;
  width: 100%;
  height: 120px;
  padding: 0;
  border: 0;
  background: none;
  cursor: zoom-in;
}

.game-gallery__image-button img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  display: block;
}

.game-gallery__cover-label {
  position: absolute;
  top: 8px;
  left: 8px;
  padding: 2px 8px;
  border-radius: 6px;
  background: var(--primary);
  color: #fff;
  font-size: 11px;
  font-weight: 600;
}

.game-gallery__actions {
  display: flex;
  gap: 8px;
  padding: 6px 8px;
  font-size: 12px;
}

.link-button--danger {
  color: var(--danger);
}

.image-fullscreen {
  position: fixed;
  inset: 0;
  z-index: 1000;
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 32px;
  background: rgba(2, 6, 23, 0.92);
  cursor: zoom-out;
}

.image-fullscreen img {
  max-width: 100%;
  max-height: 100%;
  object-fit: contain;
  border-radius: 8px;
}

.image-fullscreen__close {
  position: absolute;
  top: 18px;
  right: 22px;
  width: 40px;
  height: 40px;
  border: 0;
  border-radius: 50%;
  background: rgba(255, 255, 255, 0.15);
  color: #fff;
  font-size: 26px;
  line-height: 1;
  cursor: pointer;
}

.rich-text {"""
if ".image-fullscreen" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    p.write_text(text, encoding="utf-8")
    print("OK gallery CSS")
else:
    print("WARN gallery CSS")