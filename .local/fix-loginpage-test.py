from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\pages\LoginPage.test.tsx")
text = p.read_text(encoding="utf-8")
text = text.replace(
  "import { AuthContext, type AuthContextValue } from '@/auth/AuthContext';",
  "import { AuthContext, type AuthContextValue } from '@/auth/AuthContext';\nimport { ThemeProvider } from '@/components/theme/ThemeProvider';")
text = text.replace(
  "        <MemoryRouter initialEntries={['/login']}>\n          <LoginPage />\n        </MemoryRouter>",
  "        <ThemeProvider>\n          <MemoryRouter initialEntries={['/login']}>\n            <LoginPage />\n          </MemoryRouter>\n        </ThemeProvider>")
p.write_text(text, encoding="utf-8")
print("theme provider added")