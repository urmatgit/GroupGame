from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\src\GroupGame.Api\Endpoints\Games\GamesEndpoints.cs")
text = p.read_text(encoding="utf-8")
old = """            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UploadGamePhoto")"""
new = """            .DisableAntiforgery()
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UploadGamePhoto")"""
if old in text and "UploadGamePhoto" in text:
    text = text.replace(old, new, 1)
    p.write_text(text, encoding="utf-8")
    print("OK disable antiforgery")
else:
    print("WARN")