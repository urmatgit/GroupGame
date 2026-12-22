using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroupGame.IntegrationTests.Harness;

/// <summary>
/// Boots the real API in-memory (<see cref="WebApplicationFactory{TEntryPoint}"/>) against the real
/// PostgreSQL test database. Key decisions:
/// <list type="bullet">
/// <item><c>ConnectionStrings:Default</c> comes from <c>GROUPGAME_TEST_CONNECTION</c> (groupgame_test).</item>
/// <item><c>Database:AutoMigrate=false</c> — the factory owns schema creation, so tests never depend on
/// the development seeder and never touch <c>groupgame_dev</c>.</item>
/// <item>Schema is created from the EF Core migration (data-layer agent). While the migration does not
/// exist yet, <c>EnsureCreated</c> is used as a documented temporary fallback (see
/// <see cref="UsedEnsureCreatedFallback"/>).</item>
/// <item>Between tests the data is reset with <c>TRUNCATE ... RESTART IDENTITY CASCADE</c> and the demo
/// reference data is re-seeded by <see cref="TestDataSeeder"/> — the schema itself is never altered.</item>
/// </list>
/// </summary>
public sealed class GroupGameApiFactory : WebApplicationFactory<Program>
{
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly SemaphoreSlim _resetGate = new(1, 1);
    private volatile bool _initialized;

    /// <summary>True when no EF Core migration was found and <c>EnsureCreated</c> was used instead.</summary>
    public bool UsedEnsureCreatedFallback { get; private set; }

    /// <summary>Number of EF Core migrations found in the infrastructure assembly at startup.</summary>
    public int AvailableMigrationCount { get; private set; }

    public string ConnectionString => TestDatabase.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Database:AutoMigrate", "false");
        builder.UseSetting("BackgroundJobs:Enabled", "false");
        builder.UseSetting("RateLimiting:Enabled", "false");
        builder.UseSetting("Https:Enforce", "false");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = ConnectionString,
                ["Database:AutoMigrate"] = "false",
                ["BackgroundJobs:Enabled"] = "false",
                ["RateLimiting:Enabled"] = "false",
                ["Billing:WebhookSecret"] = "integration-test-billing-webhook-secret-32chars",
                ["Demo:ExposeCredentials"] = "true",
                // Keep test output readable; failures surface through assertions, not logs.
                ["Serilog:MinimumLevel:Default"] = "Warning",
                ["Serilog:MinimumLevel:Override:Microsoft.AspNetCore"] = "Error",
                ["Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore"] = "Error",
                ["Logging:LogLevel:Default"] = "Warning",
                ["Logging:LogLevel:Microsoft.AspNetCore"] = "Error"
            });
        });

        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.SetMinimumLevel(LogLevel.Warning);
        });
    }

    /// <summary>Applies the schema once per test run (boots the host on the first call).</summary>
    public async Task EnsureInitializedAsync()
    {
        if (_initialized) return;

        await _initializationGate.WaitAsync();
        try
        {
            if (_initialized) return;

            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GroupGameDbContext>();

            var migrations = db.Database.GetMigrations().ToList();
            AvailableMigrationCount = migrations.Count;
            if (migrations.Count > 0)
            {
                await db.Database.MigrateAsync();
            }
            else
            {
                // TODO(data-layer): remove this fallback once the InitialCreate migration is merged.
                // The schema is then strictly migration-driven, as required by the acceptance criteria.
                UsedEnsureCreatedFallback = true;
                await db.Database.EnsureCreatedAsync();
            }

            await TestDataSeeder.SeedAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHasherService>());

            _initialized = true;
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    /// <summary>
    /// Test isolation: wipes every table (except the migrations history) and re-seeds the demo
    /// reference data. No schema mutations — schema is migration-owned.
    /// </summary>
    public async Task ResetDatabaseAsync()
    {
        await EnsureInitializedAsync();

        await _resetGate.WaitAsync();
        try
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GroupGameDbContext>();

            var tables = await db.Database
                .SqlQueryRaw<string>(
                    "SELECT table_name AS \"Value\" FROM information_schema.tables " +
                    "WHERE table_schema = 'public' AND table_type = 'BASE TABLE' " +
                    "AND table_name <> '__EFMigrationsHistory'")
                .ToListAsync();

            if (tables.Count > 0)
            {
                var list = string.Join(", ", tables.Select(QuoteIdentifier));
                // Table names come from information_schema and are quoted/quoted-escaped above.
                var truncateSql = "TRUNCATE TABLE " + list + " RESTART IDENTITY CASCADE";
                await db.Database.ExecuteSqlRawAsync(truncateSql);
            }

            await TestDataSeeder.SeedAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHasherService>());
        }
        finally
        {
            _resetGate.Release();
        }
    }

    /// <summary>Runs an action with a fresh DI scope (and a fresh <see cref="GroupGameDbContext"/>).</summary>
    public async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await EnsureInitializedAsync();
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    public async Task WithScopeAsync(Func<IServiceProvider, Task> action)
    {
        await EnsureInitializedAsync();
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider);
    }

    public async Task<T> WithDbAsync<T>(Func<GroupGameDbContext, Task<T>> action)
    {
        await EnsureInitializedAsync();
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<GroupGameDbContext>());
    }

    public async Task WithDbAsync(Func<GroupGameDbContext, Task> action)
    {
        await EnsureInitializedAsync();
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<GroupGameDbContext>());
    }

    /// <summary>Issues a JWT for the given user without going through the rate-limited auth endpoints.</summary>
    public async Task<IssuedToken> IssueTokenAsync(Guid userId)
    {
        return await WithScopeAsync(async services =>
        {
            var db = services.GetRequiredService<GroupGameDbContext>();
            var user = await db.Users
                .Include(item => item.Roles)
                .ThenInclude(link => link.Role)
                .SingleOrDefaultAsync(item => item.Id == userId)
                ?? throw new InvalidOperationException($"Test user {userId} was not found in the test database.");

            var roles = user.Roles.Select(link => link.Role.Name).Distinct().ToList();
            if (!roles.Contains(SystemRoles.User)) roles.Add(SystemRoles.User);

            var jwt = services.GetRequiredService<IJwtTokenService>();
            var clock = services.GetRequiredService<IClock>();
            var session = new UserSession
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                RefreshTokenHash = jwt.HashRefreshToken(jwt.CreateRefreshToken()),
                RefreshTokenExpiresAt = clock.UtcNow.Add(jwt.RefreshTokenLifetime),
                CreatedAt = clock.UtcNow,
                LastUsedAt = clock.UtcNow,
                DeviceName = "integration-test",
                IpAddress = "127.0.0.1",
                UserAgent = "GroupGame.IntegrationTests"
            };
            db.UserSessions.Add(session);
            await db.SaveChangesAsync();
            var token = jwt.CreateAccessToken(user, roles, session.Id);
            return new IssuedToken(token.Token, token.ExpiresAt, user.Id, user.Email, roles.ToArray());
        });
    }

    /// <summary>Issues a JWT for a demo account identified by e-mail.</summary>
    public async Task<IssuedToken> IssueTokenAsync(string email)
    {
        var userId = await WithDbAsync(async db => await db.Users
            .Where(user => user.Email == email)
            .Select(user => user.Id)
            .SingleOrDefaultAsync());

        if (userId == Guid.Empty)
        {
            throw new InvalidOperationException($"Demo user '{email}' was not found in the test database.");
        }

        return await IssueTokenAsync(userId);
    }

    private static string QuoteIdentifier(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
}

/// <summary>Access token issued directly through <see cref="IJwtTokenService"/> (bypasses HTTP rate limits).</summary>
public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAt, Guid UserId, string Email,
    string[] Roles);
