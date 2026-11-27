from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\.local\patch-modes-docs.py")
text = p.read_text(encoding="utf-8")
text = text.replace("def update(path: Path, replacements, label: str):", "def update(path: Path, replacements, label: str = \"doc\"):")
text = text.replace("update(root / \"README.md\", [(", "update(root / \"README.md\", label=\"README\", replacements=[(")
# close the list correctly: find '),])' after README replacements block - easier: fix the ending pattern for README call
text = text.replace("""],)
""", """],)
""")
p.write_text(text, encoding="utf-8")
print("patched")