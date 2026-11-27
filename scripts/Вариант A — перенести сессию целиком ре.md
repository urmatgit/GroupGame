Вариант A — перенести сессию целиком (рекомендую)
На старом компьютере
Закрой DSH, чтобы сессия дописалась на диск.
Скопируй данные на флешку/диск:
powershell


$src = "$env:USERPROFILE\.dsh"
$dst = "E:\dsh-transfer"   # путь к флешке/папке переноса

New-Item -ItemType Directory -Force `
  "$dst\sessions\--C-Git-My-GroupGame--", `
  "$dst\attachments", `
  "$dst\storages", `
  "$dst\profiles\desktop" | Out-Null

# сама сессия
Copy-Item "$src\sessions\--C-Git-My-GroupGame--\session-e10cec84-5e15-42a8-a5db-53ebba68da1b" `
  "$dst\sessions\--C-Git-My-GroupGame--\" -Recurse

# вложения (скриншоты и файлы из переписки)
Copy-Item "$src\attachments\*" "$dst\attachments\" -Recurse

# индекс workspace и кэш списка сессий
Copy-Item "$src\storages\workspace.json" "$dst\storages\"
Copy-Item "$src\storages\session_projcache" "$dst\storages\" -Recurse

# настройки профиля: модель, провайдеры, плагины
Copy-Item "$src\profiles\desktop\cordis.patch.yml" "$dst\profiles\desktop\"
Copy-Item "$src\profiles\desktop\package.json" "$dst\profiles\desktop\"
credentials.yaml специально не копируем — на новом ПК лучше войти/ввести API-ключ заново.

На новом компьютере
Установи ту же версию DSH 0.2.2-rc.5.
Один раз запусти и закрой DSH, чтобы создался %USERPROFILE%\.dsh.
Скопируй данные:
powershell


$dst = "E:\dsh-transfer"
$home = "$env:USERPROFILE\.dsh"

New-Item -ItemType Directory -Force `
  "$home\sessions\--C-Git-My-GroupGame--", `
  "$home\attachments", `
  "$home\storages", `
  "$home\profiles\desktop" | Out-Null

Copy-Item "$dst\sessions\--C-Git-My-GroupGame--\session-e10cec84-5e15-42a8-a5db-53ebba68da1b" `
  "$home\sessions\--C-Git-My-GroupGame--\" -Recurse

Copy-Item "$dst\attachments\*" "$home\attachments\" -Recurse
Copy-Item "$dst\storages\workspace.json" "$home\storages\"
Copy-Item "$dst\storages\session_projcache" "$home\storages\" -Recurse
Copy-Item "$dst\profiles\desktop\cordis.patch.yml" "$home\profiles\desktop\"
Copy-Item "$dst\profiles\desktop\package.json" "$home\profiles\desktop\"
Проект клонируй в тот же путь:
powershell


git clone https://github.com/urmatgit/GroupGame.git C:\Git\My\GroupGame
Запусти DSH → выбери Workspace GroupGame → в истории появится эта сессия. Открой её и продолжай с того же места.
Если проект будет лежать по другому пути, старый workspace может не открыться. Проще всего сохранить путь C:\Git\My\GroupGame. Либо создай junction:

Блок кода


mklink /J C:\Git\My\GroupGame D:\Projects\GroupGame
Если на новом ПК уже есть свои сессии
Не копируй workspace.json целиком — он перезапишет список workspace’ов. Тогда:

скопируй только папку сессии и attachments;
в новом DSH добавь workspace GroupGame через интерфейс;
при необходимости вручную добавь session-e10cec84-... в workspace.json в блок workspace C:\Git\My\GroupGame.
Вариант B — только сохранить текст переписки
В DSH у сессии есть меню «…»:

Copy Session as Markdown — скопировать весь диалог текстом;
Download session log — скачать ZIP с логом, подсессиями и вложениями;
или команда /export.
Это удобно как архив/резервная копия, но штатного импорта DSH-лога обратно как живой сессии в текущей версии нет (импорт есть только для экспорта чатов сайта DeepSeek). Чтобы именно продолжить эту сессию с сохранённым контекстом и историей инструментов — нужен перенос файлов из Варианта A.

Если нужно, могу подготовить готовый архив только с этой сессией, вложениями и workspace.json, без credentials.yaml — скажи, куда его сохранить.