$src = "$env:USERPROFILE\.dsh"
$dst = "D:\dsh-transfer"   # путь к флешке/папке переноса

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