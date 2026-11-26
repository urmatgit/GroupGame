using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.IntegrationTests.Harness;

/// <summary>
/// Seeds the same demo data the development seeder creates (users, catalogue, plans, games), but with
/// test-owned logic so integration tests never depend on <c>DatabaseInitializer</c> — which is disabled
/// in the test host (<c>Database:AutoMigrate=false</c>) and would otherwise have to run on every reset.
/// Runs inside <see cref="GroupGameApiFactory.ResetDatabaseAsync"/> after the tables are truncated.
/// </summary>
public static class TestDataSeeder
{
    public const string AdminEmail = "admin@groupgame.local";
    public const string AdminPassword = "Admin123!";
    public const string ModeratorEmail = "moderator@groupgame.local";
    public const string ModeratorPassword = "Moderator123!";
    public const string PlayerEmail = "player1@groupgame.local";
    public const string PlayerPassword = "Player123!";
    public const string Player2Email = "player2@groupgame.local";
    public const string Player3Email = "player3@groupgame.local";
    public const string Player4Email = "player4@groupgame.local";
    public const string Player5Email = "player5@groupgame.local";
    public const string Player6Email = "player6@groupgame.local";

    public const string DemoOpenGameName = "Демо: волейбол на закате — средний уровень";
    public const string DemoFreeGameName = "Демо: вечерний волейбол в Приморской";
    public const string DemoCompletedGameName = "Демо: прошедшая игра в «Юности»";
    public const string DemoCancelledGameName = "Демо: отменённая игра";

    public const string MoscowCityName = "Москва";
    public const string MoscowVenueName = "СК «Юность»";
    public const string VolleyballCode = "volleyball";
    public const string PremiumPlanCode = "premium";

    public static async Task SeedAsync(GroupGameDbContext db, IPasswordHasherService hasher)
    {
        if (await db.Users.AnyAsync()) return;

        var now = DateTimeOffset.UtcNow;

        var roles = new Dictionary<string, Role>
        {
            [SystemRoles.User] = new() { Name = SystemRoles.User, Description = "Обычный пользователь" },
            [SystemRoles.Moderator] = new() { Name = SystemRoles.Moderator, Description = "Модератор платформы" },
            [SystemRoles.Administrator] = new() { Name = SystemRoles.Administrator, Description = "Администратор платформы" }
        };
        db.Roles.AddRange(roles.Values);

        var entitlements = new Dictionary<string, Entitlement>
        {
            [EntitlementCodes.CreateGame] = new() { Code = EntitlementCodes.CreateGame, Name = "Создание игры" },
            [EntitlementCodes.CreateRecurringGame] = new() { Code = EntitlementCodes.CreateRecurringGame, Name = "Повторяющиеся игры" },
            [EntitlementCodes.AdvancedSearch] = new() { Code = EntitlementCodes.AdvancedSearch, Name = "Расширенный поиск" },
            [EntitlementCodes.AdvancedStatistics] = new() { Code = EntitlementCodes.AdvancedStatistics, Name = "Расширенная статистика" }
        };
        db.Entitlements.AddRange(entitlements.Values);

        var moscow = new City { Name = MoscowCityName, Region = "Москва", Latitude = 55.7558, Longitude = 37.6173 };
        var spb = new City { Name = "Санкт-Петербург", Region = "Ленинградская область", Latitude = 59.9343, Longitude = 30.3351 };
        db.Cities.AddRange(moscow, spb);

        var volleyball = new Sport { Code = VolleyballCode, Name = "Волейбол", IconName = "volleyball", SortOrder = 1 };
        var football = new Sport { Code = "football", Name = "Футбол", IconName = "football", SortOrder = 2 };
        var basketball = new Sport { Code = "basketball", Name = "Баскетбол", IconName = "basketball", SortOrder = 3 };
        db.Sports.AddRange(volleyball, football, basketball);

        var beginner = new SportLevel { SportId = volleyball.Id, Name = "Beginner", SortOrder = 0 };
        var intermediate = new SportLevel { SportId = volleyball.Id, Name = "Intermediate", SortOrder = 1 };
        var advanced = new SportLevel { SportId = volleyball.Id, Name = "Advanced", SortOrder = 2 };
        db.SportLevels.AddRange(beginner, intermediate, advanced);

        var moscowVenue = new Venue
        {
            CityId = moscow.Id,
            Name = MoscowVenueName,
            Address = "ул. Ленина, 12",
            Latitude = 55.79,
            Longitude = 37.55,
            ContactInfo = "+7 495 000-00-01"
        };
        var moscowVenue2 = new Venue
        {
            CityId = moscow.Id,
            Name = "Парк «Сокольники», площадка 3",
            Address = "Сокольнический вал, 1",
            Latitude = 55.80,
            Longitude = 37.67
        };
        var spbVenue = new Venue
        {
            CityId = spb.Id,
            Name = "Арена «Приморская»",
            Address = "Приморский пр., 40",
            Latitude = 59.98,
            Longitude = 30.20
        };
        db.Venues.AddRange(moscowVenue, moscowVenue2, spbVenue);

        var freePlan = new SubscriptionPlan
        {
            Code = "free",
            Name = "Free",
            Description = "Просмотр, поиск и запись на игры",
            PriceAmount = 0,
            BillingPeriod = BillingPeriod.Month,
            SortOrder = 1
        };
        var premiumPlan = new SubscriptionPlan
        {
            Code = PremiumPlanCode,
            Name = "Premium",
            Description = "Создание и организация игр",
            PriceAmount = 499m,
            BillingPeriod = BillingPeriod.Month,
            SortOrder = 2
        };
        db.SubscriptionPlans.AddRange(freePlan, premiumPlan);
        db.PlanEntitlements.AddRange(
            new PlanEntitlement { PlanId = premiumPlan.Id, EntitlementId = entitlements[EntitlementCodes.CreateGame].Id },
            new PlanEntitlement { PlanId = premiumPlan.Id, EntitlementId = entitlements[EntitlementCodes.CreateRecurringGame].Id },
            new PlanEntitlement { PlanId = premiumPlan.Id, EntitlementId = entitlements[EntitlementCodes.AdvancedSearch].Id },
            new PlanEntitlement { PlanId = premiumPlan.Id, EntitlementId = entitlements[EntitlementCodes.AdvancedStatistics].Id });

        // Passwords are cached by value: PBKDF2 hashing is intentionally slow, tests need it fast.
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AdminPassword] = hasher.Hash(AdminPassword),
            [ModeratorPassword] = hasher.Hash(ModeratorPassword),
            [PlayerPassword] = hasher.Hash(PlayerPassword)
        };

        var admin = NewUser(AdminEmail, "Анна", "Администратор", hashes[AdminPassword], moscow.Id);
        var moderator = NewUser(ModeratorEmail, "Максим", "Модератор", hashes[ModeratorPassword], moscow.Id);
        var player1 = NewUser(PlayerEmail, "Павел", "Игроков", hashes[PlayerPassword], moscow.Id);
        var player2 = NewUser(Player2Email, "Ольга", "Смирнова", hashes[PlayerPassword], moscow.Id);
        var player3 = NewUser(Player3Email, "Иван", "Кузнецов", hashes[PlayerPassword], spb.Id);
        var player4 = NewUser(Player4Email, "Мария", "Петрова", hashes[PlayerPassword], spb.Id);
        var player5 = NewUser(Player5Email, "Дмитрий", "Волков", hashes[PlayerPassword], moscow.Id);
        var player6 = NewUser(Player6Email, "Екатерина", "Орлова", hashes[PlayerPassword], spb.Id);
        db.Users.AddRange(admin, moderator, player1, player2, player3, player4, player5, player6);

        var users = new[] { admin, moderator, player1, player2, player3, player4, player5, player6 };
        foreach (var user in users)
        {
            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roles[SystemRoles.User].Id });
            db.UserSports.Add(new UserSport
            {
                UserId = user.Id,
                SportId = volleyball.Id,
                LevelId = intermediate.Id
            });
        }

        db.UserRoles.Add(new UserRole { UserId = admin.Id, RoleId = roles[SystemRoles.Administrator].Id });
        db.UserRoles.Add(new UserRole { UserId = moderator.Id, RoleId = roles[SystemRoles.Moderator].Id });

        // player1 is the demo organizer with an active Premium subscription.
        db.Subscriptions.Add(new Subscription
        {
            UserId = player1.Id,
            PlanId = premiumPlan.Id,
            Status = SubscriptionStatus.Active,
            StartedAt = now.AddDays(-10),
            CurrentPeriodStart = now.AddDays(-10),
            CurrentPeriodEnd = now.AddDays(20),
            Provider = PaymentProvider.Manual
        });

        await SeedSettingsAsync(db);

        var openGame = NewGame(player1, volleyball, moscowVenue, moscow, intermediate,
            DemoOpenGameName, now.AddDays(2), 120, 12, 500m, GameStatus.Open);
        openGame.Participants.Add(new GameParticipant
        {
            GameId = openGame.Id,
            UserId = player2.Id,
            Status = ParticipantStatus.Main,
            JoinedAt = now.AddDays(-1)
        });

        var freeGame = NewGame(player1, volleyball, spbVenue, spb, intermediate,
            DemoFreeGameName, now.AddDays(4), 150, 6, 0m, GameStatus.Open);

        var completedGame = NewGame(player1, volleyball, moscowVenue, moscow, intermediate,
            DemoCompletedGameName, now.AddDays(-3), 120, 6, 500m, GameStatus.Completed);
        completedGame.CompletedAt = now.AddDays(-3).AddHours(2);
        completedGame.RatingsOpenAt = completedGame.CompletedAt; // ratings are already visible

        foreach (var player in new[] { player2, player3 })
        {
            completedGame.Participants.Add(new GameParticipant
            {
                GameId = completedGame.Id,
                UserId = player.Id,
                Status = ParticipantStatus.Main,
                JoinedAt = now.AddDays(-4)
            });
            db.GameAttendances.Add(new GameAttendance
            {
                GameId = completedGame.Id,
                UserId = player.Id,
                MarkedByUserId = player1.Id,
                Status = AttendanceStatus.Attended,
                MarkedAt = now.AddDays(-3).AddHours(3)
            });

        }

        var cancelledGame = NewGame(player1, volleyball, spbVenue, spb, intermediate,
            DemoCancelledGameName, now.AddDays(12), 120, 12, 500m, GameStatus.Cancelled);
        cancelledGame.CancelledAt = now.AddDays(-1);
        cancelledGame.CancelReason = "Не собралось достаточное количество участников";

        db.Games.AddRange(openGame, freeGame, completedGame, cancelledGame);
        db.GameHistory.Add(new GameHistory
        {
            GameId = completedGame.Id,
            ChangeType = GameChangeType.Completed,
            Description = "Игра завершена, открыт период оценок",
            ChangedByUserId = player1.Id,
            CreatedAt = now.AddDays(-3).AddHours(2)
        });

        await db.SaveChangesAsync();
    }

    private static User NewUser(string email, string firstName, string lastName, string passwordHash, Guid cityId) => new()
    {
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = passwordHash,
        FirstName = firstName,
        LastName = lastName,
        CityId = cityId,
        PreferredLanguage = "ru",
        Status = AccountStatus.Active,
        EmailConfirmedAt = DateTimeOffset.UtcNow.AddDays(-30),
        CreatedAt = DateTimeOffset.UtcNow.AddDays(-30),
        UpdatedAt = DateTimeOffset.UtcNow.AddDays(-30)
    };

    private static Game NewGame(User organizer, Sport sport, Venue venue, City city, SportLevel? level, string name,
        DateTimeOffset startUtc, int durationMinutes, int maxPlayers, decimal price, GameStatus status) => new()
    {
        OrganizerId = organizer.Id,
        SportId = sport.Id,
        VenueId = venue.Id,
        CityId = city.Id,
        LevelId = level?.Id,
        Name = name,
        Description = "Дружеская игра. Мяч и разметка есть на месте.",
        Rules = "Приходить за 10 минут до начала. Отмена не позднее чем за 3 часа.",
        StartDateTimeUtc = startUtc,
        EndDateTimeUtc = startUtc.AddMinutes(durationMinutes),
        TimeZoneId = "Europe/Moscow",
        MaxPlayers = maxPlayers,
        PriceAmount = price,
        Currency = "RUB",
        Visibility = GameVisibility.Public,
        CancellationDeadlineHours = 3,
        Status = status,
        CompletedAt = status == GameStatus.Completed ? startUtc.AddMinutes(durationMinutes) : null,
        RatingsOpenAt = status == GameStatus.Completed ? startUtc.AddMinutes(durationMinutes) : null
    };

    /// <summary>
    /// Ensures the platform settings exist. The API host also seeds them on startup
    /// (PlatformSettingsBootstrapper), so only missing keys are inserted to avoid unique violations.
    /// </summary>
    private static async Task SeedSettingsAsync(GroupGameDbContext db)
    {
        var defaults = new (string Key, string Value, SystemSettingValueType Type, string Description)[]
        {
            (SystemSettingKeys.DefaultCancellationDeadlineHours, "3", SystemSettingValueType.Integer, "Срок самостоятельной отмены участия, часы"),
            (SystemSettingKeys.RatingWindowHours, "48", SystemSettingValueType.Integer, "Окно скрытия оценок до раскрытия, часы"),
            (SystemSettingKeys.DefaultMaxPlayers, "12", SystemSettingValueType.Integer, "Максимум игроков по умолчанию"),
            (SystemSettingKeys.NoShowLimitPerMonth, "3", SystemSettingValueType.Integer, "Порог неявок в месяц"),
            (SystemSettingKeys.TemplateHorizonDays, "60", SystemSettingValueType.Integer, "Горизонт генерации шаблонов, дни"),
            (SystemSettingKeys.ReminderHours, "24,12,3", SystemSettingValueType.String, "Часы напоминаний"),
            (SystemSettingKeys.PushEnabled, "true", SystemSettingValueType.Boolean, "Включить push-уведомления"),
            (SystemSettingKeys.SupportEmail, "support@groupgame.local", SystemSettingValueType.String, "Почта поддержки"),
            (SystemSettingKeys.DefaultCurrency, "RUB", SystemSettingValueType.String, "Валюта по умолчанию"),
            (SystemSettingKeys.DefaultTimeZone, "Europe/Moscow", SystemSettingValueType.String, "Часовой пояс по умолчанию")
        };

        var existingKeys = await db.SystemSettings.Select(s => s.Key).ToListAsync();
        foreach (var item in defaults)
        {
            if (existingKeys.Contains(item.Key)) continue;
            db.SystemSettings.Add(new SystemSetting
            {
                Key = item.Key,
                Value = item.Value,
                ValueType = item.Type,
                Description = item.Description
            });
        }
    }
}
