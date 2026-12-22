using System.Security.Cryptography;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Persistence;
using GroupGame.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Api.Seed;

/// <summary>
/// Applies EF Core migrations and fills the database with demo data (development only, idempotent).
/// All seeded accounts use predictable passwords and exist only for demos and UI verification.
/// </summary>
public static class DatabaseInitializer
{
    public const string AdminEmail = "admin@groupgame.local";
    public const string AdminPassword = "Admin123!";
    public const string ModeratorEmail = "moderator@groupgame.local";
    public const string ModeratorPassword = "Moderator123!";
    public const string PlayerEmail = "player1@groupgame.local";
    public const string PlayerPassword = "Player123!";

    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration,
        ILogger logger, IHostEnvironment environment)
    {
        // `dotnet ef` executes the entry point too; never migrate the database from design-time tooling.
        if (IsDesignTime()) return;
        if (!configuration.GetValue("Database:AutoMigrate", true)) return;

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GroupGameDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasherService>();

        try
        {
            await db.Database.MigrateAsync();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Не удалось применить миграции EF Core");
            throw;
        }

        await EnsureActivityCategoriesAsync(db, logger);

        if (environment.IsProduction())
        {
            await SeedProductionAsync(db, hasher, configuration, logger);
            return;
        }

        var isTest = environment.IsEnvironment("Test");

        if (await db.Users.AnyAsync())
        {
            if (isTest) await RotateLegacyDemoCredentialsAsync(db, hasher, configuration, logger);
            return;
        }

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
            [EntitlementCodes.CreateGame] = new() { Code = EntitlementCodes.CreateGame, Name = "Создание игры", Description = "Право создавать и организовывать игры" },
            [EntitlementCodes.CreateRecurringGame] = new() { Code = EntitlementCodes.CreateRecurringGame, Name = "Повторяющиеся игры", Description = "Создание шаблонов регулярных игр" },
            [EntitlementCodes.AdvancedSearch] = new() { Code = EntitlementCodes.AdvancedSearch, Name = "Расширенный поиск", Description = "Расширенные фильтры и сортировка" },
            [EntitlementCodes.AdvancedStatistics] = new() { Code = EntitlementCodes.AdvancedStatistics, Name = "Расширенная статистика", Description = "Подробная статистика организатора" }
        };
        db.Entitlements.AddRange(entitlements.Values);

        var cities = new Dictionary<string, City>
        {
            ["msk"] = new() { Name = "Москва", Region = "Москва", Latitude = 55.7558, Longitude = 37.6173 },
            ["spb"] = new() { Name = "Санкт-Петербург", Region = "Ленинградская область", Latitude = 59.9343, Longitude = 30.3351 }
        };
        db.Cities.AddRange(cities.Values);

        var sports = new Dictionary<string, Sport>
        {
            ["volleyball"] = new() { Code = "volleyball", Name = "Волейбол", IconName = "volleyball", SortOrder = 1, Description = "Классический волейбол 6x6 или пляжный 2x2" },
            ["football"] = new() { Code = "football", Name = "Футбол", IconName = "football", SortOrder = 2, Description = "Мини-футбол и большой футбол" },
            ["basketball"] = new() { Code = "basketball", Name = "Баскетбол", IconName = "basketball", SortOrder = 3, Description = "Баскетбол 3x3 и 5x5" }
        };
        db.Sports.AddRange(sports.Values);

        var levels = new Dictionary<string, SportLevel>();
        void AddLevels(Sport sport, params string[] names)
        {
            for (var i = 0; i < names.Length; i++)
            {
                var level = new SportLevel { SportId = sport.Id, Name = names[i], SortOrder = i };
                levels[$"{sport.Code}:{names[i]}"] = level;
                db.SportLevels.Add(level);
            }
        }

        AddLevels(sports["volleyball"], "Beginner", "Intermediate", "Advanced");
        AddLevels(sports["football"], "Amateur", "Semi-pro", "Pro");
        AddLevels(sports["basketball"], "Beginner", "Intermediate", "Advanced");

        var venues = new List<Venue>
        {
            new() { CityId = cities["msk"].Id, Name = "СК «Юность»", Address = "ул. Ленина, 12", Latitude = 55.79, Longitude = 37.55, ContactInfo = "+7 495 000-00-01" },
            new() { CityId = cities["msk"].Id, Name = "Парк «Сокольники», площадка 3", Address = "Сокольнический вал, 1", Latitude = 55.80, Longitude = 37.67 },
            new() { CityId = cities["spb"].Id, Name = "Арена «Приморская»", Address = "Приморский пр., 40", Latitude = 59.98, Longitude = 30.20, ContactInfo = "+7 812 000-00-02" },
            new() { CityId = cities["spb"].Id, Name = "Площадка у Финского залива", Address = "наб. Финского залива, 5", Latitude = 59.94, Longitude = 30.25 }
        };
        db.Venues.AddRange(venues);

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

        var users = new List<User>
        {
            CreateUser(AdminEmail, "Анна", "Администратор", AdminPassword, hasher, SystemRoles.Administrator, cities["msk"].Id),
            CreateUser(ModeratorEmail, "Максим", "Модератор", ModeratorPassword, hasher, SystemRoles.Moderator, cities["msk"].Id),
            CreateUser(PlayerEmail, "Павел", "Игроков", PlayerPassword, hasher, SystemRoles.User, cities["msk"].Id),
            CreateUser("player2@groupgame.local", "Ольга", "Смирнова", PlayerPassword, hasher, SystemRoles.User, cities["msk"].Id),
            CreateUser("player3@groupgame.local", "Иван", "Кузнецов", PlayerPassword, hasher, SystemRoles.User, cities["spb"].Id),
            CreateUser("player4@groupgame.local", "Мария", "Петрова", PlayerPassword, hasher, SystemRoles.User, cities["spb"].Id),
            CreateUser("player5@groupgame.local", "Дмитрий", "Волков", PlayerPassword, hasher, SystemRoles.User, cities["msk"].Id),
            CreateUser("player6@groupgame.local", "Екатерина", "Орлова", PlayerPassword, hasher, SystemRoles.User, cities["spb"].Id)
        };
        db.Users.AddRange(users);

        foreach (var user in users)
        {
            db.UserRoles.Add(new UserRole { UserId = user.Id, Role = roles[SystemRoles.User] });
            if (user.Email == AdminEmail) db.UserRoles.Add(new UserRole { UserId = user.Id, Role = roles[SystemRoles.Administrator] });
            if (user.Email == ModeratorEmail) db.UserRoles.Add(new UserRole { UserId = user.Id, Role = roles[SystemRoles.Moderator] });
            db.UserSports.Add(new UserSport
            {
                UserId = user.Id,
                Sport = sports["volleyball"],
                Level = levels["volleyball:Intermediate"]
            });
        }

        // demo premium subscription for the main organizer
        db.Subscriptions.Add(new Subscription
        {
            UserId = users[2].Id,
            Plan = plans[1],
            Status = SubscriptionStatus.Active,
            StartedAt = now.AddDays(-10),
            CurrentPeriodStart = now.AddDays(-10),
            CurrentPeriodEnd = now.AddDays(20),
            Provider = PaymentProvider.Manual
        });

        var organizer = users[2];
        var volleyball = sports["volleyball"];
        var football = sports["football"];
        var basketball = sports["basketball"];
        var intermediate = levels["volleyball:Intermediate"];

        var games = new List<Game>
        {
            NewGame(organizer, volleyball, venues[0], cities["msk"], intermediate, "Волейбол на закате — средний уровень",
                now.AddDays(2).Date.AddHours(15), 120, 12, 500m, GameStatus.Open),
            NewGame(organizer, volleyball, venues[2], cities["spb"], intermediate, "Вечерний волейбол в Приморской",
                now.AddDays(4).Date.AddHours(16), 150, 4, 0m, GameStatus.Full),
            NewGame(users[3], football, venues[1], cities["msk"], null, "Мини-футбол 5x5, дружеский матч",
                now.AddDays(6).Date.AddHours(10), 90, 10, 700m, GameStatus.Open),
            NewGame(users[4], basketball, venues[3], cities["spb"], null, "Баскетбол 3x3 на набережной",
                now.AddDays(9).Date.AddHours(13), 120, 10, 400m, GameStatus.Open),
            NewGame(organizer, volleyball, venues[0], cities["msk"], intermediate, "Прошедшая игра: волейбол в «Юности»",
                now.AddDays(-3).Date.AddHours(15), 120, 6, 500m, GameStatus.Completed),
            NewGame(organizer, volleyball, venues[2], cities["spb"], intermediate, "Отменённая игра: волейбол на Приморской",
                now.AddDays(12).Date.AddHours(11), 120, 12, 500m, GameStatus.Cancelled)
        };

        var players = users.Skip(3).ToList();
        AddParticipants(games[0], new[] { organizer, players[0], players[1] });
        AddParticipants(games[1], new[] { organizer, players[0], players[1], players[2] },
            new[] { players[3], players[4] });
        AddParticipants(games[2], new[] { users[3], players[2], players[3] });
        AddParticipants(games[4], new[] { organizer, players[0], players[1], players[2] });
        db.Games.AddRange(games);

        var completed = games[4];
        completed.CompletedAt = now.AddDays(-3).AddHours(2);
        completed.RatingsOpenAt = completed.CompletedAt;
        foreach (var participant in new[] { players[0], players[1], players[2] })
        {
            db.GameAttendances.Add(new GameAttendance
            {
                GameId = completed.Id,
                UserId = participant.Id,
                MarkedByUserId = organizer.Id,
                Status = AttendanceStatus.Attended,
                MarkedAt = now.AddDays(-3).AddHours(3)
            });
        }

        db.Ratings.Add(new Rating
        {
            GameId = completed.Id,
            FromUserId = players[0].Id,
            ToUserId = organizer.Id,
            Score = 5,
            IsVisible = true,
            VisibleAt = now.AddDays(-2),
            CreatedAt = now.AddDays(-3).AddHours(3),
            Review = new Review { Text = "Отличная организация, всё прошло по расписанию!", IsHidden = false }
        });

        db.GameHistory.Add(new GameHistory
        {
            GameId = completed.Id,
            ChangeType = GameChangeType.Completed,
            Description = "Игра завершена, открыт период оценок",
            ChangedByUserId = organizer.Id,
            CreatedAt = now.AddDays(-3).AddHours(2)
        });

        db.Notifications.Add(new Notification
        {
            UserId = users[2].Id,
            Type = NotificationType.RatingsOpen,
            Title = "Оценки открыты",
            Message = "Вы можете оценить организатора и участников игры «Прошедшая игра: волейбол в «Юности»».",
            CreatedAt = now.AddDays(-2),
            DataJson = $"{{\"gameId\":\"{completed.Id}\"}}"
        });

        var notificationTypes = Enum.GetValues<NotificationType>();
        foreach (var user in users.Take(3))
        {
            foreach (var type in notificationTypes.Where(t => t is NotificationType.JoinConfirmed or NotificationType.GameCancelled or NotificationType.Reminder24h))
            {
                db.NotificationPreferences.Add(new NotificationPreference
                {
                    UserId = user.Id,
                    Type = type,
                    Channel = NotificationChannel.Push,
                    IsEnabled = true
                });
            }
        }

        // ---- moderation demo data (ТЗ §14, §18: жалобы, блокировки, журнал аудита) ----
        var moderator = users[1];
        var reportedUser = players[3];
        var otherReported = players[4];

        db.BlacklistEntries.Add(new BlacklistEntry
        {
            OwnerUserId = organizer.Id,
            BlockedUserId = players[4].Id,
            Reason = "Дважды не пришёл на игру без предупреждения",
            CreatedAt = now.AddDays(-5)
        });

        var openComplaint = new Complaint
        {
            ReporterUserId = players[0].Id,
            TargetType = ComplaintTargetType.User,
            TargetUserId = reportedUser.Id,
            Category = ComplaintCategory.NoShow,
            Description = "Участник записался и не пришёл, о резерве не предупредил.",
            Status = ComplaintStatus.New,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-2)
        };
        db.Complaints.Add(openComplaint);

        var resolvedComplaint = new Complaint
        {
            ReporterUserId = players[1].Id,
            TargetType = ComplaintTargetType.User,
            TargetUserId = otherReported.Id,
            Category = ComplaintCategory.Insult,
            Description = "Оскорбительные комментарии в чате игры.",
            Status = ComplaintStatus.Resolved,
            Resolution = ModerationResolution.Warning,
            ResolutionNote = "Проведена беседа, вынесено предупреждение.",
            ResolvedByUserId = moderator.Id,
            ResolvedAt = now.AddDays(-4),
            CreatedAt = now.AddDays(-6),
            UpdatedAt = now.AddDays(-4)
        };
        db.Complaints.Add(resolvedComplaint);

        db.ModerationActions.Add(new ModerationAction
        {
            UserId = otherReported.Id,
            Type = ModerationActionType.Warning,
            Reason = "Оскорбительное поведение в чате игры",
            ComplaintId = resolvedComplaint.Id,
            CreatedByUserId = moderator.Id,
            StartsAt = now.AddDays(-4),
            IsActive = true,
            CreatedAt = now.AddDays(-4)
        });

        db.AuditLogs.AddRange(
            new AuditLog
            {
                ActorUserId = moderator.Id,
                ActorRole = SystemRoles.Moderator,
                Action = "complaint.resolve",
                EntityType = "Complaint",
                EntityId = resolvedComplaint.Id,
                DetailsJson = "{\"resolution\":\"Warning\"}",
                CreatedAt = now.AddDays(-4)
            },
            new AuditLog
            {
                ActorUserId = users[0].Id,
                ActorRole = SystemRoles.Administrator,
                Action = "admin.user.roles_changed",
                EntityType = "User",
                EntityId = users[1].Id,
                DetailsJson = "{\"roles\":[\"User\",\"Moderator\"]}",
                CreatedAt = now.AddDays(-10)
            },
            new AuditLog
            {
                ActorUserId = users[0].Id,
                ActorRole = SystemRoles.Administrator,
                Action = "admin.plan.updated",
                EntityType = "SubscriptionPlan",
                EntityId = plans[1].Id,
                DetailsJson = "{\"priceAmount\":499}",
                CreatedAt = now.AddDays(-8)
            });

        db.Notifications.Add(new Notification
        {
            UserId = moderator.Id,
            Type = NotificationType.ComplaintResolved,
            Title = "Новая жалоба в очереди",
            Message = "Поступила жалоба категории «неявка». Требуется рассмотрение.",
            CreatedAt = now.AddDays(-2),
            DataJson = $"{{\"complaintId\":\"{openComplaint.Id}\"}}"
        });

        await db.SaveChangesAsync();

        // A Test database created by the old demo seed must not keep the published demo passwords.
        // Fresh Test seeds also go through this step: the admin password comes from Seed:AdminPassword,
        // while all other legacy demo accounts get a random password and their sessions are revoked.
        if (isTest) await RotateLegacyDemoCredentialsAsync(db, hasher, configuration, logger);

        logger.LogInformation("Демо-данные Group Game созданы: {Users} пользователей, {Games} игр", users.Count, games.Count);
    }

    /// <summary>
    /// Test-only migration: rotate every account that still uses a password from the public demo seed.
    /// The administrator receives Seed:AdminPassword (must be set in Test), other demo accounts receive
    /// an unguessable random password and all their sessions are revoked.
    /// </summary>
    private static async Task RotateLegacyDemoCredentialsAsync(GroupGameDbContext db,
        IPasswordHasherService hasher, IConfiguration configuration, ILogger logger)
    {
        var legacyByEmail = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [AdminEmail] = AdminPassword,
            [ModeratorEmail] = ModeratorPassword,
            [PlayerEmail] = PlayerPassword,
            ["player2@groupgame.local"] = PlayerPassword,
            ["player3@groupgame.local"] = PlayerPassword,
            ["player4@groupgame.local"] = PlayerPassword,
            ["player5@groupgame.local"] = PlayerPassword,
            ["player6@groupgame.local"] = PlayerPassword
        };

        var configuredAdminEmail = configuration["Seed:AdminEmail"]?.Trim();
        var configuredAdminPassword = configuration["Seed:AdminPassword"]?.TrimEnd('\r', '\n');
        var now = DateTimeOffset.UtcNow;
        var rotated = 0;

        var users = await db.Users
            .Where(user => user.Status != AccountStatus.Deleted)
            .ToListAsync();

        foreach (var user in users)
        {
            if (!legacyByEmail.TryGetValue(user.Email, out var legacyPassword)) continue;
            if (!hasher.Verify(user.PasswordHash, legacyPassword)) continue;

            var isConfiguredAdmin = !string.IsNullOrWhiteSpace(configuredAdminEmail)
                                    && string.Equals(user.Email, configuredAdminEmail, StringComparison.OrdinalIgnoreCase);
            var newPassword = isConfiguredAdmin
                              && !string.IsNullOrWhiteSpace(configuredAdminPassword)
                              && !string.Equals(configuredAdminPassword, legacyPassword, StringComparison.Ordinal)
                ? configuredAdminPassword
                : Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) + "a1";

            user.PasswordHash = hasher.Hash(newPassword);
            user.UpdatedAt = now;
            rotated++;

            var sessions = await db.UserSessions
                .Where(session => session.UserId == user.Id && session.RevokedAt == null)
                .ToListAsync();
            foreach (var session in sessions)
            {
                session.RevokedAt = now;
                session.RevocationReason = "legacy_demo_credentials_rotated";
            }

            logger.LogWarning("Test: ротирован известный демо-пароль для {Email}", user.Email);
        }

        if (rotated > 0)
        {
            await db.SaveChangesAsync();
            logger.LogWarning("Test: ротировано демо-учётных записей: {Count}", rotated);
        }

        // Test-only recovery guarantee: the administrator identified by Seed__AdminEmail is
        // always in sync with Seed__AdminPassword (and active). This makes the credentials file
        // written by update-test-from-release.sh authoritative even if an earlier CRLF updater
        // stored a value with a trailing carriage return or the admin password was rotated before.
        await EnsureConfiguredTestAdminAsync(db, hasher, configuredAdminEmail, configuredAdminPassword,
            now, logger);
    }

    private static async Task EnsureConfiguredTestAdminAsync(GroupGameDbContext db,
        IPasswordHasherService hasher, string? configuredEmail, string? configuredPassword,
        DateTimeOffset now, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(configuredEmail) || string.IsNullOrWhiteSpace(configuredPassword))
            return;

        var normalizedEmail = configuredEmail.Trim().ToLowerInvariant();
        var normalizedUpper = normalizedEmail.ToUpperInvariant();
        var admin = await db.Users.FirstOrDefaultAsync(user => user.NormalizedEmail == normalizedUpper);
        var changed = false;

        if (admin is null)
        {
            var adminRole = await db.Roles.FirstOrDefaultAsync(role => role.Name == SystemRoles.Administrator);
            if (adminRole is null)
            {
                logger.LogWarning("Test: не найдена роль Administrator — Seed-администратор не создан");
                return;
            }

            var userRole = await db.Roles.FirstOrDefaultAsync(role => role.Name == SystemRoles.User);
            admin = CreateUser(normalizedEmail, "Администратор", "Платформы", configuredPassword,
                hasher, SystemRoles.Administrator, null);
            db.Users.Add(admin);
            db.UserRoles.Add(new UserRole { UserId = admin.Id, RoleId = adminRole.Id });
            if (userRole is not null)
                db.UserRoles.Add(new UserRole { UserId = admin.Id, RoleId = userRole.Id });
            changed = true;
        }
        else
        {
            if (!hasher.Verify(admin.PasswordHash, configuredPassword))
            {
                admin.PasswordHash = hasher.Hash(configuredPassword);
                admin.UpdatedAt = now;
                changed = true;
            }

            if (admin.Status != AccountStatus.Active)
            {
                admin.Status = AccountStatus.Active;
                admin.UpdatedAt = now;
                changed = true;
            }
        }

        if (!changed) return;

        var sessions = await db.UserSessions
            .Where(session => session.UserId == admin.Id && session.RevokedAt == null)
            .ToListAsync();
        foreach (var session in sessions)
        {
            session.RevokedAt = now;
            session.RevocationReason = "test_admin_password_synced";
        }

        await db.SaveChangesAsync();
        logger.LogWarning("Test: администратор {Email} синхронизирован с Seed:AdminPassword", admin.Email);
    }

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

    private static Game NewGame(User organizer, Sport sport, Venue venue, City city, SportLevel? level, string name,
        DateTime localStart, int durationMinutes, int maxPlayers, decimal price, GameStatus status)
    {
        // Seed times are expressed in the organizer's local zone and stored as UTC.
        var startUtc = new DateTimeOffset(DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified),
            TimeSpan.FromHours(3)).ToUniversalTime();
        return new Game
        {
            OrganizerId = organizer.Id,
            Sport = sport,
            Venue = venue,
            City = city,
            Level = level,
            Name = name,
            StartDateTimeUtc = startUtc,
            EndDateTimeUtc = startUtc.AddMinutes(durationMinutes),
            TimeZoneId = "Europe/Moscow",
            MaxPlayers = maxPlayers,
            PriceAmount = price,
            Currency = "RUB",
            Description = "Дружеская игра, приходят новички и опытные игроки. Мяч и разметка есть на месте.",
            Rules = "Приходить за 10 минут до начала. Отмена не позднее чем за 3 часа.",
            Visibility = GameVisibility.Public,
            CancellationDeadlineHours = 3,
            Status = status,
            CancelledAt = status == GameStatus.Cancelled ? DateTimeOffset.UtcNow.AddDays(-1) : null,
            CancelReason = status == GameStatus.Cancelled ? "Не собралось достаточное количество участников" : null
        };
    }

    /// <summary>Adds explicit main-list and waitlist participants (demo data must match game.MaxPlayers).</summary>
    private static void AddParticipants(Game game, IReadOnlyList<User> mainUsers,
        IReadOnlyList<User>? waitlistUsers = null)
    {
        foreach (var user in mainUsers)
        {
            game.Participants.Add(new GameParticipant
            {
                GameId = game.Id,
                UserId = user.Id,
                Status = ParticipantStatus.Main,
                JoinedAt = DateTimeOffset.UtcNow.AddDays(-2)
            });
        }

        var queue = 1;
        foreach (var user in waitlistUsers ?? Array.Empty<User>())
        {
            game.Participants.Add(new GameParticipant
            {
                GameId = game.Id,
                UserId = user.Id,
                Status = ParticipantStatus.Waitlist,
                QueuePosition = queue++,
                JoinedAt = DateTimeOffset.UtcNow.AddDays(-1)
            });
        }
    }

    private static User CreateUser(string email, string firstName, string lastName, string password,
        IPasswordHasherService hasher, string role, Guid? cityId) => new()
    {
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = hasher.Hash(password),
        FirstName = firstName,
        LastName = lastName,
        CityId = cityId,
        PreferredLanguage = "ru",
        Status = AccountStatus.Active,
        EmailConfirmedAt = DateTimeOffset.UtcNow.AddDays(-30),
        CreatedAt = DateTimeOffset.UtcNow.AddDays(-30),
        UpdatedAt = DateTimeOffset.UtcNow.AddDays(-30)
    };

    private static bool IsDesignTime() =>
        Environment.CommandLine.Contains("ef.dll", StringComparison.OrdinalIgnoreCase) ||
        Environment.CommandLine.Contains("dotnet-ef", StringComparison.OrdinalIgnoreCase);
    /// <summary>
    /// Универсальные категории платформы (не только спорт): пикники/отдых и встречи/обсуждения.
    /// Добавляются идемпотентно и для существующих БД (демо-сид при наличии пользователей не запускается).
    /// </summary>
    private static async Task EnsureActivityCategoriesAsync(GroupGameDbContext db, ILogger logger)
    {
        var categories = new[]
        {
            (Code: "picnic", Name: "Пикник и отдых", SortOrder: 4,
                Description: "Пикники, выезды на природу, отдых компанией"),
            (Code: "meetup", Name: "Встречи и обсуждения", SortOrder: 5,
                Description: "Встречи, обсуждения, настольные игры и другие активности")
        };
        var added = false;
        foreach (var category in categories)
        {
            if (await db.Sports.AnyAsync(sport => sport.Code == category.Code)) continue;
            db.Sports.Add(new Sport
            {
                Code = category.Code,
                Name = category.Name,
                Description = category.Description,
                IconName = category.Code,
                SortOrder = category.SortOrder,
                IsActive = true
            });
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync();
            logger.LogInformation("Добавлены универсальные категории активностей (пикник, встречи)");
        }
    }

}
