from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\App.test.tsx")
text = p.read_text(encoding="utf-8")
old = """  it('показывает демо-доступы на экране входа', async () => {
    renderApp('/login');
    await waitFor(() => {
      expect(screen.getByText(ru.auth.demoTitle)).toBeInTheDocument();
    });
    expect(screen.getByText(/admin@groupgame\\.local/)).toBeInTheDocument();
  });"""
new = """  it('на экране входа показывает форму; демо-доступы рендерятся только по данным API', async () => {
    renderApp('/login');
    await waitFor(() => {
      expect(screen.getByLabelText(ru.auth.email)).toBeInTheDocument();
    });
    // API в unit-тестах недоступен — блок демо-доступов не должен появляться (fail-safe).
    await waitFor(() => {
      expect(screen.queryByText(ru.auth.demoTitle)).not.toBeInTheDocument();
    });
  });"""
if old in text:
    p.write_text(text.replace(old, new, 1), encoding="utf-8")
    print("OK App.test updated")
else:
    print("WARN App.test pattern")