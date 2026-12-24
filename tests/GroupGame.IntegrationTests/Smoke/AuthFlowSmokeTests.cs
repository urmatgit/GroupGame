using System.Net;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.Smoke;

/// <summary>Acceptance scenario §25: register, login, refresh (with rotation) and logout.</summary>
[Collection(TestDatabase.Collection)]
public sealed class AuthFlowSmokeTests : ApiTestBase
{
    public AuthFlowSmokeTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Register_Login_Refresh_Rotate_Logout_WorksEndToEnd()
    {
        var email = NewEmail();

        // 1. Registration issues the first token pair and the profile.
        var registered = await RegisterAsync(email);
        Assert.NotEqual(Guid.Empty, registered.UserId);
        Assert.Equal(email, registered.Email, ignoreCase: true);
        Assert.False(string.IsNullOrWhiteSpace(registered.RefreshToken));

        // 2. Login with the same credentials.
        var login = await LoginAsync(email, TestJson.DefaultPassword);
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(login.RefreshToken));

        // 3. Refresh rotates the refresh token.
        using var refreshResponse = await PostAsync("/api/auth/refresh", new { refreshToken = login.RefreshToken });
        await AssertSuccessAsync(refreshResponse, HttpStatusCode.OK);
        var refreshed = TestJson.ParseAuth(await TestJson.ReadRootAsync(refreshResponse));
        Assert.NotEqual(login.RefreshToken, refreshed.RefreshToken);
        Assert.NotEqual(login.AccessToken, refreshed.AccessToken);

        // 4. The rotated (old) refresh token must not be reusable.
        using var reused = await PostAsync("/api/auth/refresh", new { refreshToken = login.RefreshToken });
        Assert.True(reused.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest,
            $"Повторный refresh должен быть отклонён, получен {(int)reused.StatusCode}.");

        // 5. The new access token authorises a protected endpoint.
        using var me = await GetAsync("/api/users/me", refreshed.AccessToken);
        await AssertSuccessAsync(me, HttpStatusCode.OK);
        var profile = await TestJson.ReadRootAsync(me);
        Assert.Equal(email, profile.Text("email"), ignoreCase: true);

        // 6. Logout revokes the session; the refresh token stops working.
        using var logout = await PostAsync("/api/auth/logout", new { refreshToken = refreshed.RefreshToken },
            refreshed.AccessToken);
        await AssertSuccessAsync(logout, HttpStatusCode.NoContent, HttpStatusCode.OK);

        using var afterLogout = await PostAsync("/api/auth/refresh", new { refreshToken = refreshed.RefreshToken });
        Assert.True(afterLogout.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest,
            $"Refresh после logout должен быть отклонён, получен {(int)afterLogout.StatusCode}.");
    }

    [Fact]
    public async Task Login_WithWrongPassword_IsRejectedWithoutTokens()
    {
        var user = await CreateUserDirectAsync();

        using var response = await PostAsync("/api/auth/login", new { email = user.Email, password = "Wrong-Passw0rd!" });

        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Неверный пароль должен давать 401/403, получен {(int)response.StatusCode}.");
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Register_WithDuplicateEmail_IsRejected()
    {
        var user = await CreateUserDirectAsync();

        using var response = await PostAsync("/api/auth/register", new
        {
            email = user.Email,
            password = TestJson.DefaultPassword,
            firstName = "QA",
            lastName = "Дубль",
            preferredLanguage = "ru",
            acceptTerms = true
        });

        Assert.True(response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest,
            $"Дубль e-mail должен давать 409/400, получен {(int)response.StatusCode}.");
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_Returns401()
    {
        using var response = await GetAsync("/api/users/me");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }
}
