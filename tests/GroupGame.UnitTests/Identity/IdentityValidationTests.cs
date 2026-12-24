using GroupGame.Application.Features.Identity;
using Xunit;

namespace GroupGame.UnitTests.Identity;

public sealed class EmailNormalizerTests
{
    [Theory]
    [InlineData("  Player@Example.COM ", "PLAYER@EXAMPLE.COM")]
    [InlineData("player2@groupgame.local", "PLAYER2@GROUPGAME.LOCAL")]
    public void Normalize_TrimsAndUppercases(string input, string expected) =>
        Assert.Equal(expected, EmailNormalizer.Normalize(input));

    [Fact]
    public void TrimForStorage_KeepsCaseButRemovesSpaces() =>
        Assert.Equal("Player@Example.com", EmailNormalizer.TrimForStorage("  Player@Example.com  "));

    [Theory]
    [InlineData("deleted-1234@deleted.local", true)]
    [InlineData("player@groupgame.local", false)]
    [InlineData(null, true)]
    public void LooksLikePlaceholder_DetectsAnonymisedAccounts(string? email, bool expected) =>
        Assert.Equal(expected, EmailNormalizer.LooksLikePlaceholder(email));
}

public sealed class IdentityValidatorsTests
{
    private readonly RegisterCommandValidator _register = new();
    private readonly LoginCommandValidator _login = new();
    private readonly ResetPasswordCommandValidator _reset = new();

    private static RegisterCommand ValidRegister() =>
        new("player@groupgame.local", "Player123!", "Павел", "Игроков", AcceptTerms: true);

    [Fact]
    public void Register_ValidRequest_Passes()
    {
        var result = _register.Validate(ValidRegister());

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Register_WithoutTerms_Fails()
    {
        var result = _register.Validate(
            new RegisterCommand("player@groupgame.local", "Player123!", "Павел", "Игроков"));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(RegisterCommand.AcceptTerms));
    }

    [Theory]
    [InlineData("not-an-email", "Player123!")]
    [InlineData("player@groupgame.local", "short")]
    [InlineData("player@groupgame.local", "nodigitshere")]
    [InlineData("", "Player123!")]
    public void Register_InvalidFields_Fail(string email, string password)
    {
        var request = new RegisterCommand(email, password, "Павел", "Игроков", AcceptTerms: true);

        var result = _register.Validate(request);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Register_TooLongName_Fails()
    {
        var request = new RegisterCommand("player@groupgame.local", "Player123!", new string('a', 101), "Игроков", AcceptTerms: true);

        Assert.False(_register.Validate(request).IsValid);
    }

    [Fact]
    public void Login_RequiresEmailAndPassword()
    {
        Assert.True(_login.Validate(new LoginCommand("player@groupgame.local", "Player123!")).IsValid);
        Assert.False(_login.Validate(new LoginCommand("", "Player123!")).IsValid);
        Assert.False(_login.Validate(new LoginCommand("player@groupgame.local", "")).IsValid);
    }

    [Fact]
    public void ResetPassword_EnforcesPasswordPolicyAndToken()
    {
        Assert.True(_reset.Validate(new ResetPasswordCommand("player@groupgame.local", "token", "NewPass123"))
            .IsValid);
        Assert.False(_reset.Validate(new ResetPasswordCommand("player@groupgame.local", "", "NewPass123"))
            .IsValid);
        Assert.False(_reset.Validate(new ResetPasswordCommand("player@groupgame.local", "token", "weak"))
            .IsValid);
    }
}
