using GroupGame.Application.Features.Identity;
using Xunit;

namespace GroupGame.UnitTests.Identity;

public sealed class PasswordPolicyTests
{
    [Theory]
    [InlineData("Player123!")]
    [InlineData("Admin123!")]
    [InlineData("longer-password-2026")]
    [InlineData("a1b2c3d4")]
    public void IsValid_AcceptsCompliantPasswords(string password) =>
        Assert.True(PasswordPolicy.IsValid(password));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ab1!")]              // too short
    [InlineData("abcdefgh")]          // no digit
    [InlineData("12345678")]          // no letter
    [InlineData("        ")]          // whitespace only
    public void IsValid_RejectsNonCompliantPasswords(string? password) =>
        Assert.False(PasswordPolicy.IsValid(password));

    [Fact]
    public void Validate_ReturnsActionableMessages()
    {
        var errors = PasswordPolicy.Validate("short");

        Assert.Contains(errors, e => e.Contains("не менее 8"));
        Assert.Contains(errors, e => e.Contains("цифру"));
    }

    [Fact]
    public void Validate_RejectsTooLongPassword()
    {
        var password = new string('a', PasswordPolicy.MaxLength) + "1x";
        var errors = PasswordPolicy.Validate(password);

        Assert.Contains(errors, e => e.Contains("не должен превышать"));
    }
}
