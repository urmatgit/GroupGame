from pathlib import Path

p = Path(r"C:\Git\My\GroupGame\.env.example")
text = p.read_bytes().decode("utf-8").replace("\r\n", "\n")

old = """# --- Backend (ASP.NET Core) ---
ASPNETCORE_ENVIRONMENT=Development
ASPNETCORE_URLS=http://127.0.0.1:5080

# Единственная СУБД проекта — PostgreSQL. Строка подключения только к PostgreSQL.
ConnectionStrings__Default=Host=127.0.0.1;Port=5432;Database=GroupeGameBase;Username=postgres;Password=CHANGE_ME
# Тестовая БД для интеграционных тестов (реальный PostgreSQL, не SQLite)
GROUPGAME_TEST_CONNECTION=Host=127.0.0.1;Port=5432;Database=GroupeGame_test;Username=postgres;Password=CHANGE_ME
"""

new = """# --- Backend (ASP.NET Core) ---
# Режим запуска: Development | Test | Production (см. README «Режимы запуска»).
#   Development/Test -> база GroupeGameBaseTest, демо-данные, симулятор оплаты;
#   Production       -> база GroupeGameBase, без демо-данных и без симулятора оплаты.
ASPNETCORE_ENVIRONMENT=Development
ASPNETCORE_URLS=https://127.0.0.1:5443

# Единственная СУБД проекта — PostgreSQL. Строка подключения только к PostgreSQL.
# Development/Test (appsettings.*.json уже содержат локальный дефолт):
ConnectionStrings__Default=Host=127.0.0.1;Port=5432;Database=GroupeGameBaseTest;Username=postgres;Password=CHANGE_ME
# Production: та же переменная, но Database=GroupeGameBase (секреты только из окружения)
# ConnectionStrings__Default=Host=127.0.0.1;Port=5432;Database=GroupeGameBase;Username=postgres;Password=CHANGE_ME

# Платёжный провайдер: Simulated (только Development/Test) | Disabled (Production без оплаты)
# В Production значение Simulated запрещено — API не стартует.
Payments__Provider=Simulated

# Production-бутстрап администратора (демо-данные в Production не создаются)
# Seed__AdminEmail=admin@example.com
# Seed__AdminPassword=CHANGE_ME_LONG_PASSWORD

# Тестовая БД для интеграционных тестов (реальный PostgreSQL, не SQLite)
GROUPGAME_TEST_CONNECTION=Host=127.0.0.1;Port=5432;Database=GroupeGame_test;Username=postgres;Password=CHANGE_ME
"""

if old in text:
    text = text.replace(old, new)
    print("OK .env.example backend block updated")
else:
    print("WARN .env.example block not found")

text = text.replace("VITE_API_BASE_URL=http://127.0.0.1:5080", "VITE_API_BASE_URL=https://127.0.0.1:5443")
text = text.replace("EXPO_PUBLIC_API_BASE_URL=http://127.0.0.1:5080", "EXPO_PUBLIC_API_URL=https://127.0.0.1:5443")
p.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
print("done")
