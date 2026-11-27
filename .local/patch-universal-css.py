from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\styles\player.css")
text = p.read_text(encoding="utf-8")
anchor = ".game-tile:hover {"
add = """.game-tile__cover {
  width: 100%;
  height: 140px;
  object-fit: cover;
  border-radius: 12px;
  margin-bottom: 4px;
}

.game-tile__badges {
  display: flex;
  align-items: center;
  gap: 6px;
  flex-wrap: wrap;
  justify-content: flex-end;
}

.player-game__cover {
  width: 100%;
  max-height: 320px;
  object-fit: cover;
  border-radius: var(--radius-lg);
  margin-bottom: 16px;
}

.photo-upload {
  display: inline-flex;
  align-items: center;
  gap: 10px;
  padding: 10px 12px;
  margin-bottom: 16px;
  border: 1px dashed var(--line);
  border-radius: 12px;
  cursor: pointer;
  color: var(--primary);
  font-size: 13px;
  font-weight: 600;
}

.photo-upload input {
  display: none;
}

.photo-upload .field__hint {
  margin: 0;
  color: var(--muted);
  font-weight: 400;
}

.participant-list__item {
  gap: 10px;
}

.participant-list__person {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}

.participant-list__meta {
  font-size: 12px;
}

.rich-text {
  color: var(--ink-soft, #334155);
  line-height: 1.65;
  overflow-wrap: anywhere;
}

.rich-text h1,
.rich-text h2,
.rich-text h3 {
  margin: 12px 0 6px;
  color: var(--ink);
  line-height: 1.3;
}

.rich-text p {
  margin: 0 0 8px;
}

.rich-text ul,
.rich-text ol {
  margin: 0 0 8px 20px;
  padding: 0;
}

.rich-text a {
  color: var(--primary);
  text-decoration: underline;
}

.rich-text code {
  padding: 1px 5px;
  border-radius: 5px;
  background: var(--bg, #f8fafc);
  font-size: 0.92em;
}

.rich-preview {
  margin-top: 8px;
  padding: 10px 12px;
  border: 1px solid var(--line);
  border-radius: 10px;
  background: var(--surface);
}

.game-tile:hover {"""
if ".rich-text" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    p.write_text(text, encoding="utf-8")
    print("OK CSS")
else:
    print("WARN CSS")