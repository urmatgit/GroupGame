from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\api\endpoints.ts")
text = p.read_text(encoding="utf-8")
text = text.replace(
  "status: toText(rawSubscription.status) as UserDto['subscription'] extends { status: infer T } ? T : never,",
  "status: toText(rawSubscription.status) as SubscriptionStatus,")
p.write_text(text, encoding="utf-8")
print("normalize status type fixed")