from pathlib import Path

p = Path(r"C:\Git\My\GroupGame\src\GroupGame.Api\Seed\DatabaseInitializer.cs")
text = p.read_bytes().decode("utf-8").replace("\r\n", "\n")

if "private static async Task SeedProductionAsync" in text:
    print("already present")
    raise SystemExit(0)

method = '''    /// <summary>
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

'''

anchor = "    private static Game NewGame("
index = text.find(anchor)
if index < 0:
    print("WARN anchor not found")
    raise SystemExit(1)
text = text[:index] + method + text[index:]
p.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
print("OK production seed method inserted")
