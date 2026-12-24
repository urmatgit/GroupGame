using System.Net;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Persistence;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GroupGame.IntegrationTests.Auth;

/// <summary>
/// End-to-end authentication flow (ТЗ §5, §22): registration, login, refresh rotation, logout,
/// password recovery, e-mail confirmation and session management.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AuthFlowTests : ApiTestBase
{
    public AuthFlowTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    // ------------------------------------------------------------------ register

    [Fact]
    public async Task Register_CreatesActiveUserWithTokensAndDefaultRole()
    {
        var email = NewEmail();

        using var response = await PostAsync("/api/auth/register", new
        {
            email,
            password = TestJson.DefaultPassword,
            firstName = "Иван",
            lastName = "Тестов",
            preferredLanguage = "ru",
            acceptTerms = true
        });

        await AssertSuccessAsync(response, HttpStatusCode.Created);
        var root = await TestJson.ReadRootAsync(response);
        var session = TestJson.ParseAuth(root);

        Assert.Equal(email, session.Email);
        Assert.Contains(SystemRoles.User, session.Roles);
        Assert.Equal(900, root.IntOr("expiresIn", 0));
        Assert.False(root.Element("user").BoolOr("emailConfirmed", true));
        Assert.Equal("Active", root.Element("user").Text("accountStatus"));

        // The refresh token is persisted only as a hash.
        var storedHashes = await Fixture.WithDbAsync(async db => await db.UserSessions
            .Where(sessionRow => sessionRow.UserId == session.UserId)
            .Select(sessionRow => sessionRow.RefreshTokenHash)
            .ToListAsync());
        Assert.Single(storedHashes);
        Assert.NotEqual(session.RefreshToken, storedHashes[0]);
        Assert.DoesNotContain(TestJson.DefaultPassword, storedHashes[0]);

        // Confirmation e-mail is produced by the dev stub (no real delivery).
        Assert.Equal(email, Infrastructure.Services.DevEmailSender.LastTo(email)?.To);
    }

    [Fact]
    public async Task Register_WithoutAcceptTerms_ReturnsValidationError()
    {
        using var response = await PostAsync("/api/auth/register", new
        {
            email = NewEmail(),
            password = TestJson.DefaultPassword,
            firstName = "Без",
            lastName = "Согласия",
            acceptTerms = false
        });

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.True(problem.TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task Register_WithAcceptedTerms_WritesAuditRecord()
    {
        var email = NewEmail();
        var session = await RegisterAsync(email);
        var audited = await Fixture.WithDbAsync(async db => await db.AuditLogs
            .AnyAsync(log => log.Action == "legal.user_agreement.accepted"
                             && log.EntityId == session.UserId));
        Assert.True(audited);
    }

    [Fact]
    public async Task Register_DuplicateNormalizedEmail_ReturnsConflict()
    {
        var email = NewEmail();
        await RegisterAsync(email);

        using var response = await PostAsync("/api/auth/register", new
        {
            email = email.ToUpperInvariant(),
            password = TestJson.DefaultPassword,
            firstName = "Дубль",
            lastName = "Тестов",
            acceptTerms = true
        });

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "CONFLICT");
    }

    [Fact]
    public async Task Register_WeakPassword_ReturnsValidationError()
    {
        using var response = await PostAsync("/api/auth/register", new
        {
            email = NewEmail(),
            password = "weak",
            firstName = "Слабый",
            lastName = "Пароль",
            acceptTerms = true
        });

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.True(problem.TryGetProperty("errors", out _));
    }

    // --------------------------------------------------------------------- login

    [Fact]
    public async Task Login_SeededUser_ReturnsTokensAndRoles()
    {
        using var response = await PostAsync("/api/auth/login", new
        {
            email = TestDataSeeder.PlayerEmail,
            password = TestDataSeeder.PlayerPassword,
            deviceName = "integration-test"
        });

        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var root = await TestJson.ReadRootAsync(response);
        var session = TestJson.ParseAuth(root);

        Assert.Equal(TestDataSeeder.PlayerEmail, session.Email);
        Assert.Contains(SystemRoles.User, session.Roles);
        Assert.NotNull(session.RefreshToken);

        var device = await Fixture.WithDbAsync(async db => await db.UserSessions
            .Where(sessionRow => sessionRow.UserId == session.UserId)
            .Select(sessionRow => sessionRow.DeviceName)
            .FirstOrDefaultAsync());
        Assert.Equal("integration-test", device);
    }

    [Fact]
    public async Task Login_WrongPassword_ReturnsUnauthorized()
    {
        using var response = await PostAsync("/api/auth/login", new
        {
            email = TestDataSeeder.PlayerEmail,
            password = "WrongPass123"
        });

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    [Fact]
    public async Task Login_BlockedAccount_ReturnsAccountNotActive()
    {
        var session = await CreateUserDirectAsync(status: AccountStatus.Blocked);

        using var response = await PostAsync("/api/auth/login", new
        {
            email = session.Email,
            password = TestJson.DefaultPassword
        });

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ACCOUNT_NOT_ACTIVE");
    }

    // ------------------------------------------------------------------- refresh

    [Fact]
    public async Task Refresh_RotatesToken_AndRejectsReplay()
    {
        var session = await RegisterAsync();

        using var first = await PostAsync("/api/auth/refresh", new { refreshToken = session.RefreshToken });
        await AssertSuccessAsync(first, HttpStatusCode.OK);
        var refreshed = TestJson.ParseAuth(await TestJson.ReadRootAsync(first));

        Assert.NotEqual(session.RefreshToken, refreshed.RefreshToken);

        // Replaying the consumed token must fail (rotation, not reuse).
        using var replay = await PostAsync("/api/auth/refresh", new { refreshToken = session.RefreshToken });
        await AssertProblemAsync(replay, HttpStatusCode.Unauthorized, "UNAUTHORIZED");

        // The new token still works.
        using var second = await PostAsync("/api/auth/refresh", new { refreshToken = refreshed.RefreshToken });
        await AssertSuccessAsync(second, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_UnknownToken_ReturnsUnauthorized()
    {
        using var response = await PostAsync("/api/auth/refresh", new { refreshToken = "not-a-real-token" });

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    // -------------------------------------------------------------------- logout

    [Fact]
    public async Task Logout_RevokesCurrentSession()
    {
        var session = await RegisterAsync();

        using var logout = await PostAsync("/api/auth/logout", new { refreshToken = session.RefreshToken });
        await AssertSuccessAsync(logout, HttpStatusCode.NoContent);

        using var refresh = await PostAsync("/api/auth/refresh", new { refreshToken = session.RefreshToken });
        await AssertProblemAsync(refresh, HttpStatusCode.Unauthorized, "UNAUTHORIZED");

        // Logout is idempotent.
        using var repeat = await PostAsync("/api/auth/logout", new { refreshToken = session.RefreshToken });
        await AssertSuccessAsync(repeat, HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task LogoutAll_RevokesEverySession()
    {
        var email = NewEmail();
        var firstSession = await RegisterAsync(email);
        using var client = CreateApiClient(firstSession.AccessToken);

        using var login = await PostAsync("/api/auth/login",
            new { email, password = TestJson.DefaultPassword });
        await AssertSuccessAsync(login, HttpStatusCode.OK);
        var secondSession = TestJson.ParseAuth(await TestJson.ReadRootAsync(login));

        using var logoutAll = await client.PostAsync("/api/auth/logout-all", null);
        await AssertSuccessAsync(logoutAll, HttpStatusCode.NoContent);

        foreach (var token in new[] { firstSession.RefreshToken, secondSession.RefreshToken })
        {
            using var refresh = await PostAsync("/api/auth/refresh", new { refreshToken = token });
            await AssertProblemAsync(refresh, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        }
    }

    // ------------------------------------------------------------------ sessions

    [Fact]
    public async Task Sessions_ListAndRevoke()
    {
        var session = await RegisterAsync();
        using var client = CreateApiClient(session.AccessToken);

        using var listResponse = await client.GetAsync("/api/auth/sessions");
        await AssertSuccessAsync(listResponse, HttpStatusCode.OK);
        var list = await TestJson.ReadRootAsync(listResponse);

        Assert.Equal(1, list.GetArrayLength());
        var sessionId = list[0].GuidId("id");
        Assert.NotEqual(Guid.Empty, sessionId);
        Assert.True(list[0].BoolOr("isActive", false));

        using var revoke = await client.DeleteAsync($"/api/auth/sessions/{sessionId}");
        await AssertSuccessAsync(revoke, HttpStatusCode.NoContent);

        // Access token is bound to the revoked session and must stop working immediately.
        using var afterRevoke = await client.GetAsync("/api/auth/sessions");
        await AssertProblemAsync(afterRevoke, HttpStatusCode.Unauthorized, "UNAUTHORIZED");

        using var refresh = await PostAsync("/api/auth/refresh", new { refreshToken = session.RefreshToken });
        await AssertProblemAsync(refresh, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    // --------------------------------------------------------- password recovery

    [Fact]
    public async Task ForgotPassword_AlwaysAccepted_EvenForUnknownEmail()
    {
        using var unknown = await PostAsync("/api/auth/forgot-password",
            new { email = "nobody@groupgame.local" });
        await AssertSuccessAsync(unknown, HttpStatusCode.Accepted);

        using var known = await PostAsync("/api/auth/forgot-password",
            new { email = TestDataSeeder.PlayerEmail });
        await AssertSuccessAsync(known, HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task ResetPassword_WithValidOneTimeToken_ChangesPasswordAndRevokesSessions()
    {
        var email = NewEmail();
        var session = await RegisterAsync(email);
        var rawToken = $"reset-token-{Guid.NewGuid():N}";

        await Fixture.WithScopeAsync(async services =>
        {
            var db = services.GetRequiredService<GroupGameDbContext>();
            var jwt = services.GetRequiredService<IJwtTokenService>();
            db.UserTokens.Add(new Domain.Entities.UserToken
            {
                UserId = session.UserId,
                Purpose = UserTokenPurpose.PasswordReset,
                TokenHash = jwt.HashRefreshToken(rawToken),
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
            });
            await db.SaveChangesAsync();
        });

        using var reset = await PostAsync("/api/auth/reset-password", new
        {
            email,
            token = rawToken,
            newPassword = "NewStrong123"
        });
        await AssertSuccessAsync(reset, HttpStatusCode.NoContent);

        // Sessions are revoked by the password change.
        using var refresh = await PostAsync("/api/auth/refresh", new { refreshToken = session.RefreshToken });
        await AssertProblemAsync(refresh, HttpStatusCode.Unauthorized, "UNAUTHORIZED");

        using var oldLogin = await PostAsync("/api/auth/login",
            new { email, password = TestJson.DefaultPassword });
        await AssertProblemAsync(oldLogin, HttpStatusCode.Unauthorized, "UNAUTHORIZED");

        using var newLogin = await PostAsync("/api/auth/login", new { email, password = "NewStrong123" });
        await AssertSuccessAsync(newLogin, HttpStatusCode.OK);

        // The one-time token cannot be reused.
        using var reuse = await PostAsync("/api/auth/reset-password", new
        {
            email,
            token = rawToken,
            newPassword = "AnotherPass123"
        });
        await AssertProblemAsync(reuse, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task ConfirmEmail_WithValidToken_ConfirmsAddress()
    {
        var session = await RegisterAsync();
        var rawToken = $"confirm-token-{Guid.NewGuid():N}";

        await Fixture.WithScopeAsync(async services =>
        {
            var db = services.GetRequiredService<GroupGameDbContext>();
            var jwt = services.GetRequiredService<IJwtTokenService>();
            db.UserTokens.Add(new Domain.Entities.UserToken
            {
                UserId = session.UserId,
                Purpose = UserTokenPurpose.EmailConfirmation,
                TokenHash = jwt.HashRefreshToken(rawToken),
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(24)
            });
            await db.SaveChangesAsync();
        });

        using var confirm = await PostAsync("/api/auth/confirm-email", new
        {
            userId = session.UserId,
            token = rawToken
        });
        await AssertSuccessAsync(confirm, HttpStatusCode.NoContent);

        using var client = CreateApiClient(session.AccessToken);
        using var meResponse = await client.GetAsync("/api/users/me");
        await AssertSuccessAsync(meResponse, HttpStatusCode.OK);
        var me = await TestJson.ReadRootAsync(meResponse);
        Assert.True(me.BoolOr("emailConfirmed", false));
    }

    [Fact]
    public async Task ResendConfirmation_ForUnconfirmedUser_IsAccepted()
    {
        var session = await RegisterAsync();

        using var response = await PostAsync("/api/auth/resend-confirmation", new { email = session.Email });

        await AssertSuccessAsync(response, HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task ProtectedEndpoints_WithoutToken_ReturnUnauthorized()
    {
        using var me = await GetAsync("/api/users/me");
        await AssertProblemAsync(me, HttpStatusCode.Unauthorized);

        using var sessions = await GetAsync("/api/auth/sessions");
        await AssertProblemAsync(sessions, HttpStatusCode.Unauthorized);
    }
}
