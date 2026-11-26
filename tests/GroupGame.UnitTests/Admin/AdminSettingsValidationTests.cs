using GroupGame.Application.Common;
using GroupGame.Application.Features.Admin;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using Xunit;

namespace GroupGame.UnitTests.Admin;

/// <summary>Unit tests for admin system-settings type validation (ТЗ §18: значения валидировать по типу).</summary>
public sealed class AdminSettingsValidationTests
{
    [Fact]
    public void KnownKeys_ContainEveryPlatformSetting()
    {
        Assert.Equal(10, AdminSettingsValidation.KnownKeys.Count);
        Assert.Contains(SystemSettingKeys.DefaultCancellationDeadlineHours, AdminSettingsValidation.KnownKeys);
        Assert.Contains(SystemSettingKeys.PushEnabled, AdminSettingsValidation.KnownKeys);
    }

    [Theory]
    [InlineData(SystemSettingKeys.DefaultCancellationDeadlineHours, SystemSettingValueType.Integer, "3", "3")]
    [InlineData(SystemSettingKeys.DefaultCancellationDeadlineHours, SystemSettingValueType.Integer, "0", null)]
    [InlineData(SystemSettingKeys.DefaultCancellationDeadlineHours, SystemSettingValueType.Integer, "999", null)]
    [InlineData(SystemSettingKeys.DefaultCancellationDeadlineHours, SystemSettingValueType.Integer, "abc", null)]
    [InlineData(SystemSettingKeys.RatingWindowHours, SystemSettingValueType.Integer, "48", "48")]
    [InlineData(SystemSettingKeys.DefaultMaxPlayers, SystemSettingValueType.Integer, "12", "12")]
    [InlineData(SystemSettingKeys.PushEnabled, SystemSettingValueType.Boolean, "TRUE", "true")]
    [InlineData(SystemSettingKeys.PushEnabled, SystemSettingValueType.Boolean, "yes", null)]
    [InlineData(SystemSettingKeys.SupportEmail, SystemSettingValueType.String, "support@groupgame.local",
        "support@groupgame.local")]
    [InlineData(SystemSettingKeys.SupportEmail, SystemSettingValueType.String, "not-an-email", null)]
    [InlineData(SystemSettingKeys.DefaultCurrency, SystemSettingValueType.String, "rub", "RUB")]
    [InlineData(SystemSettingKeys.DefaultCurrency, SystemSettingValueType.String, "RU", null)]
    [InlineData(SystemSettingKeys.DefaultTimeZone, SystemSettingValueType.String, "Europe/Moscow",
        "Europe/Moscow")]
    [InlineData(SystemSettingKeys.DefaultTimeZone, SystemSettingValueType.String, "Mars/Olympus", null)]
    [InlineData(SystemSettingKeys.ReminderHours, SystemSettingValueType.String, "3,24,3", "24,3")]
    [InlineData(SystemSettingKeys.ReminderHours, SystemSettingValueType.String, "soon", null)]
    public void Describe_ValidatesValueByDeclaredType(string key, SystemSettingValueType expectedType, string input,
        string? expectedNormalized)
    {
        var descriptor = AdminSettingsValidation.Describe(key);

        Assert.Equal(expectedType, descriptor.Type);
        if (expectedNormalized is null)
        {
            var exception = Assert.Throws<AppException>(() => descriptor.Validate(input));
            Assert.Equal(ErrorCodes.Validation, exception.Code);
        }
        else
        {
            Assert.Equal(expectedNormalized, descriptor.Validate(input));
        }
    }

    [Fact]
    public void Describe_RejectsUnknownKey()
    {
        var exception = Assert.Throws<AppException>(() => AdminSettingsValidation.Describe("hacker.flag"));
        Assert.Equal(ErrorCodes.Validation, exception.Code);
        Assert.Contains("Неизвестный ключ", exception.Message);
    }
}
