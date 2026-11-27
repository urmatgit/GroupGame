from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\tests\GroupGame.IntegrationTests\System\SystemInfoTests.cs")
text = p.read_text(encoding="utf-8")
text = text.replace("namespace GroupGame.IntegrationTests.System;", "namespace GroupGame.IntegrationTests.SystemApi;")
p.write_text(text, encoding="utf-8")
print("namespace fixed")