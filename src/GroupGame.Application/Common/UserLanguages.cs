namespace GroupGame.Application.Common;

/// <summary>
/// Поддерживаемые языки интерфейса/уведомлений: русский, кыргызский, английский.
/// Клиенты присылают <c>Accept-Language</c>, а язык пользователя хранится в <c>User.PreferredLanguage</c>.
/// </summary>
public static class UserLanguages
{
    public const string Russian = "ru";
    public const string Kyrgyz = "ky";
    public const string English = "en";

    public const string Default = Russian;

    public static IReadOnlyList<string> All { get; } = new[] { Russian, Kyrgyz, English };

    /// <summary>Нормализует код языка: <c>kg</c> (старый ISO) → <c>ky</c>, регион отбрасывается.</summary>
    public static string Normalize(string? language)
    {
        if (string.IsNullOrWhiteSpace(language)) return Default;
        var primary = language.Trim().Split('-', '_')[0].ToLowerInvariant();
        return primary switch
        {
            "kg" or "kir" or "kyrgyz" => Kyrgyz,
            "ru" or "russian" => Russian,
            "en" or "english" => English,
            _ => All.Contains(primary) ? primary : Default
        };
    }

    public static bool IsSupported(string? language) =>
        language is not null && All.Contains(Normalize(language));

    /// <summary>Первый поддерживаемый язык из заголовка <c>Accept-Language</c>; иначе русский.</summary>
    public static string FromAcceptLanguage(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return Default;
        foreach (var part in header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var code = part.Split(';')[0];
            if (string.IsNullOrWhiteSpace(code)) continue;
            var normalized = Normalize(code);
            if (All.Contains(normalized)) return normalized;
        }

        return Default;
    }

    /// <summary>BCP-47 тег для форматирования дат/чисел.</summary>
    public static string ToLocaleTag(string? language) => Normalize(language) switch
    {
        Kyrgyz => "ky-KG",
        English => "en-US",
        _ => "ru-RU"
    };
}
