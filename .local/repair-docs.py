from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
files = [
    root / "README.md",
    root / "docs" / "API.md",
    root / "docs" / "ARCHITECTURE.md",
    root / "docs" / "BUSINESS_RULES.md",
    root / "docs" / "TESTING.md",
]

for path in files:
    raw = path.read_bytes().decode("utf-8")
    fixed = raw.replace("\r\r\n", "\r\n")
    # also normalize any stray \r\r
    fixed = fixed.replace("\r\r", "\r")
    if fixed != raw:
        path.write_bytes(fixed.encode("utf-8"))
        print(f"repaired: {path.name}")
    else:
        print(f"clean: {path.name}")
print("done")
