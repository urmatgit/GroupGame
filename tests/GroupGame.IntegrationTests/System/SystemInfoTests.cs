using System.Net;
using System.Text.Json;
using GroupGame.IntegrationTests.Harness;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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

    [Fact]
    public async Task ForwardedHeaders_TrustOnlyLoopbackProxy()
    {
        var options = await Fixture.WithScopeAsync(services =>
            Task.FromResult(services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value));

        Assert.True(options.ForwardedHeaders.HasFlag(ForwardedHeaders.XForwardedFor));
        Assert.True(options.ForwardedHeaders.HasFlag(ForwardedHeaders.XForwardedProto));
        Assert.Contains(IPAddress.Loopback, options.KnownProxies);
        Assert.Contains(IPAddress.IPv6Loopback, options.KnownProxies);
        Assert.Equal(1, options.ForwardLimit);
    }

    [Fact]
    public async Task AdminInfo_RequiresAdministrator()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);

        using var response = await GetAsync("/api/admin/system/info", moderator.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminInfo_ReturnsEnvironmentMaskedConnectionAndIps()
    {
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);

        var info = await SendAndReadAsync(HttpMethod.Get, "/api/admin/system/info", null, admin.AccessToken);

        Assert.Equal("Development", info.Text("environment"));
        var connectionString = info.Text("connectionString");
        Assert.Contains("Host=", connectionString);
        Assert.Contains("Database=", connectionString);
        Assert.Contains("Password=***", connectionString);
        var envPassword = TestDatabase.ConnectionString
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(pair => pair.Length == 2 && string.Equals(pair[0].Trim(), "Password", StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair[1].Trim())
            .FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(envPassword))
        {
            Assert.DoesNotContain(envPassword, connectionString);
        }
        Assert.Equal(JsonValueKind.Array, info.Element("serverIps").ValueKind);
    }
}
