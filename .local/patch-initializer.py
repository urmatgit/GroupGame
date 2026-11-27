from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
api = root / "src" / "GroupGame.Api"

# --- Program.cs: pass host environment into the initializer ---
program = api / "Program.cs"
text = program.read_bytes().decode("utf-8")
old_call = "await DatabaseInitializer.InitializeAsync(app.Services, app.Configuration, app.Logger);"
new_call = "await DatabaseInitializer.InitializeAsync(app.Services, app.Configuration, app.Logger, app.Environment);"
if old_call in text:
    program.write_bytes(text.replace(old_call, new_call).encode("utf-8"))
    print("OK Program.cs updated")
else:
    print("WARN Program.cs call not found")

# --- DatabaseInitializer.cs ---
initializer = api / "Seed" / "DatabaseInitializer.cs"
text = initializer.read_bytes().decode("utf-8").replace("\r\n", "\n")

old_sig = """    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration,
        ILogger logger)
"""
new_sig = """    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration,
        ILogger logger, IHostEnvironment environment)
"""
if old_sig in text:
    text = text.replace(old_sig, new_sig)
    print("OK signature updated")
else:
    print("WARN signature not found")

old_users_check = """        if (await db.Users.AnyAsync()) return;

        var now = DateTimeOffset.UtcNow;
"""
new_users_check = """        if (environment.IsProduction())
        {
            await SeedProductionAsync(db, hasher, configuration, logger);
            return;
        }

        if (await db.Users.AnyAsync()) return;

        var now = DateTimeOffset.UtcNow;
"""
if old_users_check in text:
    text = text.replace(old_users_check, new_users_check)
    print("OK production branch added")
else:
    print("WARN users check not found")

old_create = """    private static User CreateUser(string email, string firstName, string lastName, string password,
        IPasswordHasherService hasher, string role, Guid cityId) => new()
"""
new_create = """    private static User CreateUser(string email, string firstName, string lastName, string password,
        IPasswordHasherService hasher, string role, Guid? cityId) => new()
"""
if old_create in text:
    text = text.replace(old_create, new_create)
    print("OK CreateUser nullable city")
else:
    print("WARN CreateUser signature not found")

production_seed = '''
    /// <summary>
    /// Production bootstrap: только справочные данные (роли, права, тарифы) и администратор из
    /// конфигурации <c>Seed:AdminEmail</c> / <c>Seed:AdminPassword</c>. Демо-пользователи и игры
    /// в Production никогда не создаются.
    /// </summary>
    private static async Task SeedProductionAsync(GroupGameDbContext db, IPasswordHasherService hasher,
        IConfiguration configuration, ILogger logger)
    {
        if (await db.Users.AnyAsync()) return;

        var roles = new Dictionary<string, Role>
        {
            [SystemRoles.User] = new() { Name = SystemRoles.User, Description = "Обычный пользователь" },
            [SystemRoles.Moderator] = new() { Name = SystemRoles.Moderator, Description = "Модератор платформы" },
            [SystemRoles.Administrator] = new() { Name = SystemRoles.Administrator, Description = "Администратор платформы" }
        };
        db.Roles.AddRange(roles.Values);

        var entitlements = new Dictionary<string, Entitlement>
        {
            [EntitlementCodes.CreateGame] = new() { Code = EntitlementCodes.CreateGame, Name = "Создание игры", Description = "Право создавать и организовывать игры" },
            [EntitlementCodes.CreateRecurringGame] = new() { Code = EntitlementCodes.CreateRecurringGame, Name = "Повторяющиеся игры", Description = "Создание шаблонов регулярных игр" },
            [EntitlementCodes.AdvancedSearch] = new() { Code = EntitlementCodes.AdvancedSearch, Name = "Расширенный поиск", Description = "Расширенные фильтры и сортировка" },
            [EntitlementCodes.AdvancedStatistics] = new() { Code = EntitlementCodes.AdvancedStatistics, Name = "Расширенная статистика", Description = "Подробная статистика организатора" }
        };
        db.Entitlements.AddRange(entitlements.Values);

        var plans = new List<SubscriptionPlan>
        {
            new() { Code = "free", Name = "Free", Description = "Просмотр, поиск и запись на игры", PriceAmount = 0, BillingPeriod = BillingPeriod.Month, SortOrder = 1 },
            new() { Code = "premium", Name = "Premium", Description = "Создание и организация игр, расширенный поиск", PriceAmount = 499m, BillingPeriod = BillingPeriod.Month, SortOrder = 2 }
        };
        db.SubscriptionPlans.AddRange(plans);
        db.PlanEntitlements.AddRange(
            new PlanEntitlement { Plan = plans[1], Entitlement = entitlements[EntitlementCodes.CreateGame] },
            new PlanEntitlement { Plan = plans[1], Entitlement = entitlements[EntitlementCodes.CreateRecurringGame] },
            new PlanEntitlement { Plan = plans[1], Entitlement = entitlements[EntitlementCodes.AdvancedSearch] },
            new PlanEntitlement { Plan = plans[1], Entitlement = entitlements[EntitlementCodes.AdvancedStatistics] });

        var adminEmail = configuration["Seed:AdminEmail"] ?? configuration["SEED_ADMIN_EMAIL"];
        var adminPassword = configuration["Seed:AdminPassword"] ?? configuration["SEED_ADMIN_PASSWORD"];
        if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword))
        {
            var admin = CreateUser(adminEmail.Trim().ToLowerInvariant(), "Администратор", "Платформы",
                adminPassword, hasher, SystemRoles.Administrator, null);
            db.Users.Add(admin);
            db.UserRoles.Add(new UserRole { UserId = admin.Id, Role = roles[SystemRoles.User] });
            db.UserRoles.Add(new UserRole { UserId = admin.Id, Role = roles[SystemRoles.Administrator] });
            logger.LogWarning("Production: создан администратор {Email} из конфигурации Seed", adminEmail);
        }
        else
        {
            logger.LogWarning(
                "Production: администратор не создан. Задайте Seed:AdminEmail и Seed:AdminPassword " +
                "(например, через переменные окружения) для первичной настройки Production.");
        }

        await db.SaveChangesAsync();
        logger.LogInformation("Production: справочные данные созданы (роли, права, тарифы); демо-данные отключены");
    }

    private static Game NewGame('''

if "private static Game NewGame(" in text and "SeedProductionAsync" not in text:
    text = text.replace("    private static Game NewGame(", production_seed, 1)
    print("OK production seed method added")
else:
    print("WARN production seed anchor or duplicate")

initializer.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
print("done")
