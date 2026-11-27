from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:50]); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_text(text, encoding="utf-8")

patch("apps/admin-web/src/auth/guards.test.tsx", [(
    "    login: vi.fn(async () => user as UserDto),",
    "    login: vi.fn(async () => user as UserDto),\n    register: vi.fn(async () => user as UserDto),",
)])
patch("apps/admin-web/src/pages/LoginPage.test.tsx", [(
    "  login: vi.fn(async () => {",
    "  register: vi.fn(async () => { throw new Error('not used'); }),\n  login: vi.fn(async () => {",
)])
patch("apps/admin-web/src/pages/player/CatalogPage.test.tsx", [(
    "    login: vi.fn(async () => user),",
    "    login: vi.fn(async () => user),\n    register: vi.fn(async () => user),",
)])
print("auth fixtures patched")