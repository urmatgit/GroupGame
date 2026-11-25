using System.Text.RegularExpressions;
using Xunit;

namespace GroupGame.UnitTests.Architecture;

/// <summary>
/// Fast repository-wide architecture guards (file scans only, no network/database):
/// SQLite must never appear, the Domain layer must stay free of EF/ASP.NET, and client apps must not
/// talk to PostgreSQL directly. The slower endpoint/schema checks live in the integration project.
/// </summary>
public sealed class RepositoryArchitectureTests
{
    private static readonly Lazy<DirectoryInfo> RepositoryRoot = new(FindRoot);

    private static DirectoryInfo FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GroupGame.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!;
    }

    private static IEnumerable<string> ProjectFiles() =>
        Directory.EnumerateFiles(RepositoryRoot.Value.FullName, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path));

    private static IEnumerable<string> ConfigFiles() =>
        Directory.EnumerateFiles(RepositoryRoot.Value.FullName, "appsettings*.json", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path));

    private static IEnumerable<string> SourceFiles(string relativeDirectory, string pattern) =>
        Directory.EnumerateFiles(Path.Combine(RepositoryRoot.Value.FullName, relativeDirectory), pattern,
                SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path));

    private static bool IsBuildOutput(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
        path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void Repository_HasNoSqlitePackages()
    {
        var offenders = ProjectFiles()
            .Where(path => File.ReadAllText(path).Contains("sqlite", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void CentralPackageVersions_HaveNoSqlite()
    {
        var packages = Path.Combine(RepositoryRoot.Value.FullName, "Directory.Packages.props");

        Assert.True(File.Exists(packages));
        Assert.DoesNotContain("sqlite", File.ReadAllText(packages), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AppSettings_HaveNoSqliteOrDataDirectories()
    {
        foreach (var file in ConfigFiles())
        {
            var content = File.ReadAllText(file);

            Assert.DoesNotContain("sqlite", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Data Source=", content, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Domain_ProjectHasNoPackageReferences()
    {
        var domainProject = Path.Combine(RepositoryRoot.Value.FullName, "src", "GroupGame.Domain",
            "GroupGame.Domain.csproj");
        var content = File.ReadAllText(domainProject);

        Assert.DoesNotContain("PackageReference", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("FrameworkReference", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Domain_SourcesHaveNoEfCoreOrAspNetUsings()
    {
        var offenders = new List<string>();

        foreach (var file in SourceFiles(Path.Combine("src", "GroupGame.Domain"), "*.cs"))
        {
            var content = File.ReadAllText(file);
            if (content.Contains("using Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
                content.Contains("using Microsoft.AspNetCore", StringComparison.Ordinal) ||
                content.Contains("Microsoft.EntityFrameworkCore", StringComparison.Ordinal))
            {
                offenders.Add(file);
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void Domain_EntitiesHaveNoEfAttributes()
    {
        var pattern = new Regex(@"\[(Key|Table|Column|ForeignKey|Required|MaxLength|NotMapped|Index)\b", RegexOptions.Compiled);
        var offenders = SourceFiles(Path.Combine("src", "GroupGame.Domain"), "*.cs")
            .Where(file => pattern.IsMatch(File.ReadAllText(file)))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Clients_HaveNoDatabaseDrivers()
    {
        var appsRoot = Path.Combine(RepositoryRoot.Value.FullName, "apps");
        if (!Directory.Exists(appsRoot)) return;

        var forbidden = new[] { "npgsql", "\"pg\"", "sequelize", "typeorm", "prisma", "sqlite", "mongodb" };
        var packageFiles = Directory.EnumerateFiles(appsRoot, "package.json", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path))
            .ToArray();

        foreach (var file in packageFiles)
        {
            var content = File.ReadAllText(file);
            foreach (var token in forbidden)
            {
                Assert.DoesNotContain(token, content, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Tests_DoNotReferenceSqlite()
    {
        var integrationProject = Path.Combine(RepositoryRoot.Value.FullName, "tests",
            "GroupGame.IntegrationTests", "GroupGame.IntegrationTests.csproj");
        var unitProject = Path.Combine(RepositoryRoot.Value.FullName, "tests",
            "GroupGame.UnitTests", "GroupGame.UnitTests.csproj");

        foreach (var project in new[] { integrationProject, unitProject })
        {
            Assert.True(File.Exists(project), $"Project file not found: {project}");
            Assert.DoesNotContain("sqlite", File.ReadAllText(project), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Solution_DoesNotContainSqlitePackage()
    {
        var solution = Path.Combine(RepositoryRoot.Value.FullName, "GroupGame.sln");

        Assert.True(File.Exists(solution));
        Assert.DoesNotContain("sqlite", File.ReadAllText(solution), StringComparison.OrdinalIgnoreCase);
    }
}
