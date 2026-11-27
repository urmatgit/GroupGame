$dst = "d:\dsh-transfer"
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