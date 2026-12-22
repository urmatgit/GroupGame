using Xunit;

namespace GroupGame.IntegrationTests.Harness;

/// <summary>
/// Connection settings for the real PostgreSQL instance used by integration tests.
/// SQLite is forbidden by the technical requirements, so tests run against
/// <c>groupgame_test</c> on the local cluster (127.0.0.1:55432).
/// </summary>
public static class TestDatabase
{
    /// <summary>Name of the shared xUnit collection: one API host + sequential tests per database.</summary>
    public const string Collection = "groupgame-api-database";

    public static string ConnectionString
    {
        get
        {
            var fromEnvironment = Environment.GetEnvironmentVariable("GROUPGAME_TEST_CONNECTION");
            return !string.IsNullOrWhiteSpace(fromEnvironment)
                ? fromEnvironment
                : throw new InvalidOperationException(
                    "GROUPGAME_TEST_CONNECTION не задана. Запускайте тесты через scripts\\test.ps1 " +
                    "или создайте .local/db.env с локальной строкой подключения.");
        }
    }
}

/// <summary>
/// Shared collection: all API integration tests use one <see cref="GroupGameApiFactory"/> and run
/// sequentially (see <c>AssemblySettings.cs</c>), resetting data through <c>ApiTestBase.ResetAsync</c>.
/// </summary>
[CollectionDefinition(TestDatabase.Collection, DisableParallelization = true)]
public sealed class ApiDatabaseCollection : ICollectionFixture<GroupGameApiFactory>
{
}
