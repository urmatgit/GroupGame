using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.SystemApi;

/// <summary>
/// Публичный /api/system/info: UI узнаёт режим запуска. В Development/Test доступны демо-доступы,
/// в Production они не отдаются (и блок «Демо-доступы» на странице входа скрыт).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SystemInfoTests : ApiTestBase
{
    public SystemInfoTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Info_IsPublicAndExposesDemoAccessOutsideProduction()
    {
        var info = await SendAndReadAsync(HttpMethod.Get, "/api/system/info");

        Assert.Equal("Development", info.Text("environment"));
        Assert.True(info.BoolOr("demoAccessEnabled", false));
        var accounts = info.GetProperty("demoAccounts").EnumerateArray().ToArray();
        Assert.Equal(3, accounts.Length);
        Assert.Contains(accounts, account => account.Text("role") == "admin");
        Assert.All(accounts, account =>
        {
            Assert.False(string.IsNullOrWhiteSpace(account.Text("email")));
            Assert.False(string.IsNullOrWhiteSpace(account.Text("password")));
        });
    }
}
