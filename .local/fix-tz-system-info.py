from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\Docs_source\Group_Game_Единое_ТЗ_для_ИИ_v4.md")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
anchor = """**Функции:** регистрация email+пароль; вход; refresh-ротация; выход из текущей сессии; выход со всех
устройств; просмотр/отзыв активных сессий; восстановление пароля (токен на email); удаление аккаунта
(анонимизация с сохранением обязательных записей). Телефон/OTP — расширение."""
add = anchor + """

**Режим и демо-доступы.** Страница входа запрашивает анонимный `GET /api/system/info`:
`{environment, demoAccessEnabled, demoAccounts}`. Блок «Демо-доступы» показывается только если API
разрешил демо (`Development`/`Test`); в **Production** `demoAccessEnabled=false`, список пуст и блок
скрыт, а демо-логины/пароли не попадают в production JS-бандл (mock-API подгружается лениво)."""
if "Режим и демо-доступы" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK TZ auth")
else:
    print("WARN TZ auth")