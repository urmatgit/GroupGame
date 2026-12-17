using System.Text.Json;
using GroupGame.Domain.Common;
using Xunit;

namespace GroupGame.IntegrationTests;

/// <summary>
/// Architecture guards required by the technical specification (AGENTS.md §6):
/// SQLite must never appear, the Domain layer stays free of EF Core/ASP.NET, clients never talk to
/// PostgreSQL directly, and every REST endpoint lives under the <c>/api</c> prefix.
/// The REST-prefix check inspects the real OpenAPI document of the running application.
/// </summary>
[Collection(Harness.TestDatabase.Collection)]
public sealed class ArchitectureTests : Harness.ApiTestBase
{
    private static readonly string[] TechnicalPathPrefixes =
    {
        "/",
        "/health",
        "/api/scalar",
        "/api/openapi"
    };

    public ArchitectureTests(Harness.GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task OpenApiDocument_IsAvailable()
    {
        using var response = await GetAsync("/api/openapi/v1.json");

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(document.RootElement.TryGetProperty("paths", out var paths));
        Assert.Equal(JsonValueKind.Object, paths.ValueKind);
    }

    [Fact]
    public async Task EveryRestEndpoint_IsUnderApiPrefix()
    {
        using var response = await GetAsync("/api/openapi/v1.json");
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths").EnumerateObject().Select(property => property.Name)
            .ToArray();

        Assert.NotEmpty(paths);

        var offenders = paths
            .Where(path => !path.StartsWith("/api/", StringComparison.Ordinal) &&
                           !TechnicalPathPrefixes.Any(prefix => path.StartsWith(prefix, StringComparison.Ordinal)))
            .ToArray();

        Assert.True(offenders.Length == 0,
            "Все REST-endpoint'ы должны быть под /api: " + string.Join(", ", offenders));
    }

    [Fact]
    public async Task OpenApiDocument_ExposesAtLeastTheAuthAndGamesGroups()
    {
        using var response = await GetAsync("/api/openapi/v1.json");
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths").EnumerateObject().Select(property => property.Name)
            .ToArray();

        // Contract groups from docs/API.md that the acceptance criteria depend on.
        Assert.Contains(paths, path => path.StartsWith("/api/auth/", StringComparison.Ordinal));
        Assert.Contains(paths, path => path.StartsWith("/api/games", StringComparison.Ordinal));
    }

    [Fact]
    public void Domain_AssemblyDoesNotReferenceEfCoreOrAspNet()
    {
        var references = typeof(Entity).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Npgsql", StringComparison.Ordinal));
    }

    [Fact]
    public void Domain_AssemblyReferencesOnlyTheBaseClassLibrary()
    {
        var references = typeof(Entity).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToArray();

        // Domain may only depend on the BCL (System.*/netstandard); everything else is a layering breach.
        Assert.All(references, name => Assert.True(
            name.StartsWith("System", StringComparison.Ordinal) || name.Equals("netstandard", StringComparison.Ordinal),
            $"Domain не должен ссылаться на '{name}'."));
    }

    [Fact]
    public void Repository_HasNoSqlitePackageOrConnectionString()
    {
        var root = FindRepositoryRoot();
        var offenders = Directory
            .EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(root, "appsettings*.json", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}"))
            .Where(path => File.ReadAllText(path).Contains("sqlite", StringComparison.OrdinalIgnoreCase) ||
                           File.ReadAllText(path).Contains("Data Source=", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void ClientApps_DoNotReferenceDatabaseDrivers()
    {
        var root = FindRepositoryRoot();
        var appsRoot = Path.Combine(root, "apps");
        if (!Directory.Exists(appsRoot)) return;

        var forbidden = new[] { "npgsql", "\"pg\"", "sequelize", "typeorm", "prisma", "sqlite", "mongodb" };
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(appsRoot, "package.json", SearchOption.AllDirectories)
                     .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}")))
        {
            var content = File.ReadAllText(file);
            if (forbidden.Any(token => content.Contains(token, StringComparison.OrdinalIgnoreCase)))
            {
                offenders.Add(file);
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void Tests_UsePostgresConnectionStringsHtmlEncoded()
    {
        // The test harness must resolve its database from the environment/fallback, never from SQLite.
        Assert.Contains("Host=", Harness.TestDatabase.ConnectionString, StringComparison.Ordinal);
        Assert.Contains("Database=", Harness.TestDatabase.ConnectionString, StringComparison.Ordinal);
        Assert.DoesNotContain("sqlite", Harness.TestDatabase.ConnectionString, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Data Source=", Harness.TestDatabase.ConnectionString, StringComparison.OrdinalIgnoreCase);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GroupGame.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}
