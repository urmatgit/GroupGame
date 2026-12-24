using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GroupGame.IntegrationTests.Harness;

/// <summary>
/// Base class for API integration tests against the real PostgreSQL test database.
/// <para>
/// Usage: put <c>[Collection(TestDatabase.Collection)]</c> on the concrete test class and accept
/// <see cref="GroupGameApiFactory"/> in its constructor (<c>: base(factory)</c>). Every test gets a
/// clean database (TRUNCATE + demo seed) and an anonymous <see cref="Client"/>.
/// </para>
/// </summary>
public abstract class ApiTestBase : IAsyncLifetime
{
    protected ApiTestBase(GroupGameApiFactory factory) => Fixture = factory;

    protected GroupGameApiFactory Fixture { get; }

    /// <summary>Anonymous HTTP client. Authenticate per-call via <see cref="SendAsync"/> or use <see cref="CreateApiClient"/>.</summary>
    protected HttpClient Client { get; private set; } = null!;

    public virtual async Task InitializeAsync()
    {
        await Fixture.EnsureInitializedAsync();
        await Fixture.ResetDatabaseAsync();
        Client = CreateApiClient();
    }

    public virtual Task DisposeAsync()
    {
        Client?.Dispose();
        return Task.CompletedTask;
    }

    protected HttpClient CreateApiClient(string? accessToken = null)
    {
        var client = Fixture.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("http://localhost")
        });

        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client;
    }

    // ---------- HTTP plumbing ----------

    protected Task<HttpResponseMessage> GetAsync(string url, string? accessToken = null, HttpClient? client = null) =>
        SendAsync(HttpMethod.Get, url, null, accessToken, client);

    protected Task<HttpResponseMessage> PostAsync(string url, object? body = null, string? accessToken = null,
        HttpClient? client = null) => SendAsync(HttpMethod.Post, url, body, accessToken, client);

    protected Task<HttpResponseMessage> PutAsync(string url, object? body = null, string? accessToken = null,
        HttpClient? client = null) => SendAsync(HttpMethod.Put, url, body, accessToken, client);

    protected Task<HttpResponseMessage> DeleteAsync(string url, string? accessToken = null, HttpClient? client = null) =>
        SendAsync(HttpMethod.Delete, url, null, accessToken, client);

    protected async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null,
        string? accessToken = null, HttpClient? client = null)
    {
        var target = client ?? Client;
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = TestJson.Body(body);
        }

        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await target.SendAsync(request);
    }

    // ---------- Assertions ----------

    protected static async Task AssertSuccessAsync(HttpResponseMessage response, params HttpStatusCode[] expected)
    {
        var allowed = expected.Length > 0
            ? expected
            : new[] { HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.NoContent };

        if (!allowed.Contains(response.StatusCode))
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.Fail($"Expected one of [{string.Join(", ", allowed)}], " +
                        $"got {(int)response.StatusCode} {response.StatusCode}. Body: {Truncate(body)}");
        }
    }

    protected static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response,
        HttpStatusCode expectedStatus, params string[] allowedErrorCodes)
    {
        var root = await TestJson.ReadRootAsync(response);
        var body = root.ValueKind == JsonValueKind.Undefined ? "<empty body>" : root.GetRawText();

        Assert.True(expectedStatus == response.StatusCode,
            $"Expected {(int)expectedStatus} {expectedStatus}, got {(int)response.StatusCode} {response.StatusCode}. " +
            $"Body: {Truncate(body)}");

        if (allowedErrorCodes.Length > 0)
        {
            var code = root.Text("title");
            Assert.True(code is not null && allowedErrorCodes.Contains(code, StringComparer.OrdinalIgnoreCase),
                $"Expected problem title one of [{string.Join(", ", allowedErrorCodes)}], got '{code}'. " +
                $"Body: {Truncate(body)}");
        }

        return root;
    }

    private static string Truncate(string value) => value.Length <= 2000 ? value : value[..2000] + "…";

    // ---------- Auth ----------

    protected static string NewEmail() => $"qa-{Guid.NewGuid():N}@groupgame.local";

    protected async Task<AuthSession> RegisterAsync(string? email = null, string password = TestJson.DefaultPassword,
        string firstName = "QA", string lastName = "Тестов")
    {
        email ??= NewEmail();
        using var response = await PostAsync("/api/auth/register", new
        {
            email,
            password,
            firstName,
            lastName,
            preferredLanguage = "ru",
            acceptTerms = true
        });

        await AssertSuccessAsync(response, HttpStatusCode.OK, HttpStatusCode.Created);
        var session = TestJson.ParseAuth(await TestJson.ReadRootAsync(response));
        Assert.False(string.IsNullOrWhiteSpace(session.AccessToken));
        return session;
    }

    protected async Task<AuthSession> LoginAsync(string email, string password)
    {
        using var response = await PostAsync("/api/auth/login", new { email, password });
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        return TestJson.ParseAuth(await TestJson.ReadRootAsync(response));
    }

    /// <summary>Issues a valid access token directly through the JWT service (no rate-limited auth call).</summary>
    protected async Task<AuthSession> IssueSessionAsync(string email) => ToSession(await Fixture.IssueTokenAsync(email));

    protected async Task<AuthSession> IssueSessionAsync(Guid userId) => ToSession(await Fixture.IssueTokenAsync(userId));

    protected static AuthSession ToSession(IssuedToken token) =>
        new(token.AccessToken, null, token.UserId, token.Email, token.Roles);

    protected async Task<Guid> GetUserIdAsync(string email) => await Fixture.WithDbAsync(async db =>
    {
        var id = await db.Users.Where(user => user.Email == email).Select(user => user.Id).SingleOrDefaultAsync();
        if (id == Guid.Empty) throw new InvalidOperationException($"User '{email}' does not exist in the test database.");
        return id;
    });

    /// <summary>Creates a normal user directly in the database (no rate-limited registration call) and issues a token.</summary>
    protected async Task<AuthSession> CreateUserDirectAsync(string? email = null,
        AccountStatus status = AccountStatus.Active)
    {
        email ??= NewEmail();
        var userId = await Fixture.WithScopeAsync(async services =>
        {
            var db = services.GetRequiredService<GroupGameDbContext>();
            var hasher = services.GetRequiredService<IPasswordHasherService>();
            var userRole = await db.Roles.SingleAsync(role => role.Name == SystemRoles.User);

            var user = new User
            {
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                PasswordHash = hasher.Hash(TestJson.DefaultPassword),
                FirstName = "QA",
                LastName = "Пользователь",
                Status = status,
                PreferredLanguage = "ru",
                EmailConfirmedAt = DateTimeOffset.UtcNow
            };

            db.Users.Add(user);
            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = userRole.Id });
            await db.SaveChangesAsync();
            return user.Id;
        });

        return ToSession(await Fixture.IssueTokenAsync(userId));
    }

    // ---------- Subscriptions / entitlements ----------

    /// <summary>Gives the user an active Premium subscription (CREATE_GAME etc.) directly in the database.</summary>
    protected async Task GrantPremiumAsync(Guid userId) => await Fixture.WithDbAsync(async db =>
    {
        var plan = await db.SubscriptionPlans.SingleAsync(item => item.Code == TestDataSeeder.PremiumPlanCode);
        var now = DateTimeOffset.UtcNow;
        var subscription = await db.Subscriptions
            .FirstOrDefaultAsync(item => item.UserId == userId &&
                                         (item.Status == SubscriptionStatus.Active ||
                                          item.Status == SubscriptionStatus.Pending));

        if (subscription is null)
        {
            db.Subscriptions.Add(new Subscription
            {
                UserId = userId,
                PlanId = plan.Id,
                Status = SubscriptionStatus.Active,
                StartedAt = now,
                CurrentPeriodStart = now,
                CurrentPeriodEnd = now.AddDays(30),
                Provider = PaymentProvider.Manual
            });
        }
        else
        {
            subscription.PlanId = plan.Id;
            subscription.Status = SubscriptionStatus.Active;
            subscription.CurrentPeriodStart = now;
            subscription.CurrentPeriodEnd = now.AddDays(30);
        }

        await db.SaveChangesAsync();
    });

    protected async Task GrantPremiumAsync(string email) => await GrantPremiumAsync(await GetUserIdAsync(email));

    // ---------- Demo data helpers ----------

    protected async Task<DemoCatalog> GetCatalogAsync() => await Fixture.WithDbAsync(async db => new DemoCatalog(
        await db.Sports.Where(sport => sport.Code == TestDataSeeder.VolleyballCode).Select(sport => sport.Id)
            .SingleAsync(),
        await db.Cities.Where(city => city.Name == TestDataSeeder.MoscowCityName).Select(city => city.Id).SingleAsync(),
        await db.Venues.Where(venue => venue.Name == TestDataSeeder.MoscowVenueName).Select(venue => venue.Id)
            .SingleAsync(),
        await db.SportLevels.Where(level => level.Name == "Intermediate").Select(level => level.Id).FirstAsync()));

    protected async Task<Guid> GetDemoGameIdAsync(string name) => await Fixture.WithDbAsync(async db =>
    {
        var id = await db.Games.Where(game => game.Name == name).Select(game => game.Id).SingleOrDefaultAsync();
        if (id == Guid.Empty) throw new InvalidOperationException($"Demo game '{name}' is missing.");
        return id;
    });

    // ---------- Games ----------

    protected async Task<GameSummary> CreateGameAsync(string accessToken, string? name = null, int maxPlayers = 12,
        DateTimeOffset? startUtc = null, decimal price = 500m, Guid? sportId = null, Guid? venueId = null,
        Guid? levelId = null)
    {
        var body = await CreateGameBodyAsync(name, maxPlayers, startUtc, price, sportId, venueId, levelId);
        using var response = await PostAsync("/api/games", body, accessToken);

        await AssertSuccessAsync(response, HttpStatusCode.Created);
        return TestJson.ParseGame(await TestJson.ReadRootAsync(response));
    }

    /// <summary>Body of POST /api/games based on the seeded catalogue (re-usable by negative tests).</summary>
    protected async Task<object> CreateGameBodyAsync(string? name = null, int maxPlayers = 12,
        DateTimeOffset? startUtc = null, decimal price = 500m, Guid? sportId = null, Guid? venueId = null,
        Guid? levelId = null)
    {
        var catalog = await GetCatalogAsync();
        return new
        {
            sportId = sportId ?? catalog.SportId,
            name = name ?? $"QA-игра {Guid.NewGuid():N}",
            levelId = levelId ?? catalog.LevelId,
            venueId = venueId ?? catalog.VenueId,
            startDateTimeUtc = startUtc ?? DateTimeOffset.UtcNow.AddDays(3),
            durationMinutes = 120,
            timeZoneId = "Europe/Moscow",
            maxPlayers,
            priceAmount = price,
            currency = "RUB",
            description = "Интеграционный тест",
            rules = "Правила тестовой игры",
            visibility = GameVisibility.Public,
            cancellationDeadlineHours = 3
        };
    }

    /// <summary>Creates a game straight in the database (needed for past/cancelled states and fixed organizers).</summary>
    protected async Task<Guid> CreateGameDirectAsync(GameStatus status = GameStatus.Open,
        string organizerEmail = TestDataSeeder.PlayerEmail, string? name = null, DateTimeOffset? startUtc = null,
        int durationMinutes = 120, int maxPlayers = 12, decimal price = 500m)
    {
        return await Fixture.WithDbAsync(async db =>
        {
            var organizer = await db.Users.SingleAsync(user => user.Email == organizerEmail);
            var catalog = await db.Sports.Where(sport => sport.Code == TestDataSeeder.VolleyballCode)
                .Select(sport => sport.Id).SingleAsync();
            var venue = await db.Venues.Where(item => item.Name == TestDataSeeder.MoscowVenueName)
                .Select(item => new { item.Id, item.CityId }).SingleAsync();
            var level = await db.SportLevels.Where(item => item.Name == "Intermediate").Select(item => item.Id)
                .FirstAsync();

            var start = (startUtc ?? DateTimeOffset.UtcNow.AddDays(3)).ToUniversalTime();
            var game = new Game
            {
                OrganizerId = organizer.Id,
                SportId = catalog,
                VenueId = venue.Id,
                CityId = venue.CityId,
                LevelId = level,
                Name = name ?? $"QA-игра (direct) {Guid.NewGuid():N}",
                Description = "Интеграционный тест",
                Rules = "Правила тестовой игры",
                StartDateTimeUtc = start,
                EndDateTimeUtc = start.AddMinutes(durationMinutes),
                TimeZoneId = "Europe/Moscow",
                MaxPlayers = maxPlayers,
                PriceAmount = price,
                Currency = "RUB",
                Visibility = GameVisibility.Public,
                CancellationDeadlineHours = 3,
                Status = status,
                CompletedAt = status == GameStatus.Completed ? start.AddMinutes(durationMinutes) : null,
                RatingsOpenAt = status == GameStatus.Completed ? start.AddMinutes(durationMinutes) : null
            };

            db.Games.Add(game);
            await db.SaveChangesAsync();
            return game.Id;
        });
    }

    protected async Task<GameSummary> GetGameAsync(Guid gameId, string? accessToken = null)
    {
        using var response = await GetAsync($"/api/games/{gameId}", accessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        return TestJson.ParseGame(await TestJson.ReadRootAsync(response));
    }

    protected async Task<ParticipantsSnapshot> GetParticipantsAsync(Guid gameId, string? accessToken = null)
    {
        using var response = await GetAsync($"/api/games/{gameId}/participants", accessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        return TestJson.ParseParticipants(await TestJson.ReadRootAsync(response));
    }

    protected Task<HttpResponseMessage> JoinAsync(Guid gameId, string accessToken) =>
        PostAsync($"/api/games/{gameId}/join", new { }, accessToken);

    protected Task<HttpResponseMessage> LeaveAsync(Guid gameId, string accessToken, string? reason = null) =>
        PostAsync($"/api/games/{gameId}/leave", new { reason }, accessToken);

    protected Task<HttpResponseMessage> CancelGameAsync(Guid gameId, string accessToken, string reason = "Тестовая отмена") =>
        PostAsync($"/api/games/{gameId}/cancel", new { reason }, accessToken);

    // ---------- Misc ----------

    protected async Task<JsonElement> GetCatalogPageAsync(string query = "") =>
        await SendAndReadAsync(HttpMethod.Get, $"/api/games{query}");

    protected async Task<JsonElement> SendAndReadAsync(HttpMethod method, string url, object? body = null,
        string? accessToken = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await SendAsync(method, url, body, accessToken);
        await AssertSuccessAsync(response, expected);
        return await TestJson.ReadRootAsync(response);
    }

    protected async Task SetGameStatusDirectAsync(Guid gameId, GameStatus status)
    {
        await Fixture.WithDbAsync(async db =>
        {
            var game = await db.Games.SingleAsync(item => item.Id == gameId);
            game.Status = status;
            await db.SaveChangesAsync();
        });
    }

    // ---------- Participation (direct database reads used to verify concurrency invariants) ----------

    protected async Task<(int Main, int Waitlist)> CountParticipantsDirectAsync(Guid gameId) =>
        await Fixture.WithDbAsync(async db => (
            await db.GameParticipants.CountAsync(item =>
                item.GameId == gameId && item.Status == ParticipantStatus.Main),
            await db.GameParticipants.CountAsync(item =>
                item.GameId == gameId && item.Status == ParticipantStatus.Waitlist)));

    protected async Task<IReadOnlyList<GameParticipant>> GetParticipantsDirectAsync(Guid gameId) =>
        await Fixture.WithDbAsync(async db => await db.GameParticipants
            .AsNoTracking()
            .Where(item => item.GameId == gameId)
            .OrderBy(item => item.QueuePosition)
            .ThenBy(item => item.JoinedAt)
            .ToListAsync());

    /// <summary>Registers a participant directly (needed for past/completed games that cannot be joined via HTTP).</summary>
    protected async Task AddParticipantDirectAsync(Guid gameId, Guid userId,
        ParticipantStatus status = ParticipantStatus.Main, int? queuePosition = null) =>
        await Fixture.WithDbAsync(async db =>
        {
            db.GameParticipants.Add(new GameParticipant
            {
                GameId = gameId,
                UserId = userId,
                Status = status,
                QueuePosition = queuePosition,
                JoinedAt = DateTimeOffset.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        });

    protected async Task AddAttendanceDirectAsync(Guid gameId, Guid userId, AttendanceStatus status,
        Guid markedByUserId) => await Fixture.WithDbAsync(async db =>
    {
        db.GameAttendances.Add(new GameAttendance
        {
            GameId = gameId,
            UserId = userId,
            MarkedByUserId = markedByUserId,
            Status = status,
            MarkedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    });

    // ---------- Blacklist ----------

    protected Task<HttpResponseMessage> AddBlacklistAsync(string ownerToken, Guid blockedUserId,
        string? reason = null) =>
        PostAsync("/api/blacklist", new { blockedUserId, reason = reason ?? "QA blacklist test" }, ownerToken);

    // ---------- Recurring templates ----------

    protected async Task<Guid> CreateTemplateAsync(string accessToken, string? name = null,
        RecurrenceType recurrence = RecurrenceType.Daily, DateOnly? startDate = null, int? occurrencesCount = 3,
        IReadOnlyList<int>? daysOfWeek = null, int maxPlayers = 6, decimal price = 0)
    {
        var catalog = await GetCatalogAsync();
        using var response = await PostAsync("/api/game-templates", new
        {
            sportId = catalog.SportId,
            name = name ?? $"QA-шаблон {Guid.NewGuid():N}",
            levelId = catalog.LevelId,
            venueId = catalog.VenueId,
            cityId = catalog.CityId,
            durationMinutes = 120,
            startTimeLocal = new TimeOnly(18, 0),
            recurrence,
            daysOfWeek = daysOfWeek ?? Array.Empty<int>(),
            startDate = startDate ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)),
            endDate = (DateOnly?)null,
            occurrencesCount,
            maxPlayers,
            priceAmount = price,
            currency = "RUB",
            timeZoneId = "Europe/Moscow",
            visibility = GameVisibility.Public,
            cancellationDeadlineHours = 3
        }, accessToken);

        await AssertSuccessAsync(response, HttpStatusCode.Created);
        var root = await TestJson.ReadRootAsync(response);
        var id = root.GuidId("id");
        Assert.NotEqual(Guid.Empty, id);
        return id;
    }

    protected async Task<JsonElement> GenerateTemplateAsync(Guid templateId, string accessToken)
    {
        using var response = await PostAsync($"/api/game-templates/{templateId}/generate", new { }, accessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        return await TestJson.ReadRootAsync(response);
    }

    protected async Task<JsonElement> GetTemplateGamesAsync(Guid templateId, string accessToken) =>
        await SendAndReadAsync(HttpMethod.Get,
            $"/api/game-templates/{templateId}/games?page=1&pageSize=100", null, accessToken);

    // ---------- Attendance & ratings ----------

    protected Task<HttpResponseMessage> MarkAttendanceAsync(Guid gameId, string accessToken,
        params (Guid UserId, AttendanceStatus Status)[] marks) =>
        PostAsync($"/api/games/{gameId}/attendance", new
        {
            marks = marks.Select(mark => new
            {
                userId = mark.UserId,
                status = mark.Status,
                comment = (string?)null
            }).ToArray()
        }, accessToken);

    protected Task<HttpResponseMessage> SubmitRatingsAsync(Guid gameId, string accessToken,
        params (Guid ToUserId, int Score, string? Comment)[] ratings) =>
        PostAsync($"/api/games/{gameId}/ratings", new
        {
            ratings = ratings.Select(rating => new
            {
                toUserId = rating.ToUserId,
                score = rating.Score,
                comment = rating.Comment
            }).ToArray()
        }, accessToken);

    protected async Task<JsonElement> GetGameRatingsAsync(Guid gameId, string accessToken) =>
        await SendAndReadAsync(HttpMethod.Get, $"/api/games/{gameId}/ratings", null, accessToken);

    // ---------- Notifications ----------

    protected async Task<JsonElement> GetNotificationsAsync(string accessToken, bool unreadOnly = false) =>
        await SendAndReadAsync(HttpMethod.Get,
            $"/api/notifications?page=1&pageSize=50{(unreadOnly ? "&unreadOnly=true" : string.Empty)}", null,
            accessToken);

    protected async Task<int> GetUnreadNotificationCountAsync(string accessToken)
    {
        var root = await SendAndReadAsync(HttpMethod.Get, "/api/notifications/unread-count", null, accessToken);
        return root.IntOr("count", -1);
    }
}
