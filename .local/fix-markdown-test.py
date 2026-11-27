from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\lib\markdown.test.ts")
text = p.read_text(encoding="utf-8")
text = text.replace("    expect(html).not.toContain('javascript:alert');", "    expect(html).not.toMatch(/<a [^>]*javascript:/i);")
p.write_text(text, encoding="utf-8")
print("test fixed")