namespace GroupGame.Application.Common;

/// <summary>
/// Локализованные тексты ошибок по machine-readable коду (<c>ProblemDetails.title</c>).
/// Серверные сообщения на русском остаются fallback'ом; клиенты также могут переводить по коду сами.
/// </summary>
public static class ErrorLocalization
{
    private static readonly Dictionary<string, Dictionary<string, string>> Messages = new(StringComparer.OrdinalIgnoreCase)
    {
        [ErrorCodes.Validation] = new()
        {
            ["en"] = "Please check the submitted data.",
            ["ky"] = "Жөнөтүлгөн маалыматты текшериңиз."
        },
        [ErrorCodes.Unauthorized] = new()
        {
            ["en"] = "Authentication is required.",
            ["ky"] = "Авторизация талап кылынат."
        },
        [ErrorCodes.Forbidden] = new()
        {
            ["en"] = "You do not have permission to perform this action.",
            ["ky"] = "Бул аракетти аткарууга уруксатыңыз жок."
        },
        [ErrorCodes.NotFound] = new()
        {
            ["en"] = "The requested item was not found.",
            ["ky"] = "Суралган жазуу табылган жок."
        },
        [ErrorCodes.Conflict] = new()
        {
            ["en"] = "The operation conflicts with existing data.",
            ["ky"] = "Операция учурдагы маалыматтар менен карама-каршы келет."
        },
        [ErrorCodes.AlreadyJoined] = new()
        {
            ["en"] = "You have already joined this game.",
            ["ky"] = "Сиз бул оюнга мурунтан жазылгансыз."
        },
        [ErrorCodes.SlotUnavailable] = new()
        {
            ["en"] = "No free places are available.",
            ["ky"] = "Бош орун жок."
        },
        [ErrorCodes.GameNotJoinable] = new()
        {
            ["en"] = "This game is no longer accepting participants.",
            ["ky"] = "Бул оюнга катышуучуларды кабыл алуу жабылган."
        },
        [ErrorCodes.Blacklisted] = new()
        {
            ["en"] = "The organizer has restricted you from joining this game.",
            ["ky"] = "Уюштуруучу сизге бул оюнга жазылууга тыюу салган."
        },
        [ErrorCodes.CancellationDeadlinePassed] = new()
        {
            ["en"] = "The cancellation deadline for this game has passed.",
            ["ky"] = "Бул оюндан баш тартуу мөөнөтү өтүп кетти."
        },
        [ErrorCodes.EntitlementRequired] = new()
        {
            ["en"] = "Your plan does not include this feature. Please upgrade.",
            ["ky"] = "Сиздин тариф бул функцияны камтыбайт. Тарифти жаңыртыңыз."
        },
        [ErrorCodes.AccountNotActive] = new()
        {
            ["en"] = "Your account is not active. Please contact support.",
            ["ky"] = "Аккаунтуңуз активдүү эмес. Колдоо кызматына кайрылыңыз."
        },
        [ErrorCodes.VenueTimeConflict] = new()
        {
            ["en"] = "This venue is already booked for the selected time. Choose another time or venue.",
            ["ky"] = "Бул аянтча тандалган убакытка ээленген. Башка убакытты же аянтчаны тандаңыз."
        },
        [ErrorCodes.VenueInUse] = new()
        {
            ["en"] = "This venue has upcoming games and cannot be removed yet.",
            ["ky"] = "Бул аянтчада келечектеги оюндар бар, азырынча өчүрүү мүмкүн эмес."
        },
        [ErrorCodes.RateLimited] = new()
        {
            ["en"] = "Too many requests. Please try again later.",
            ["ky"] = "Сурамдар өтө көп. Кийинчерээк кайталап көрүңүз."
        },
        [ErrorCodes.PaymentUnavailable] = new()
        {
            ["en"] = "Online payment is not available. Contact support or ask an administrator to activate the subscription.",
            ["ky"] = "Онлайн төлөм жеткиликтүү эмес. Колдоо кызматына кайрылыңыз же администраторго жазылууну активдештирүүнү сураныңыз."
        },
        [ErrorCodes.Internal] = new()
        {
            ["en"] = "Internal server error.",
            ["ky"] = "Сервердин ички катасы."
        }
    };

    /// <summary>Локализованный текст по коду; null — перевода нет (используем исходное сообщение).</summary>
    public static string? TryTranslate(string? code, string? language)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var normalized = UserLanguages.Normalize(language);
        if (normalized == UserLanguages.Russian) return null;
        return Messages.TryGetValue(code, out var translations) &&
               translations.TryGetValue(normalized, out var message)
            ? message
            : null;
    }

    /// <summary>Текст для ProblemDetails.detail: локализованное общее сообщение или исходный текст.</summary>
    public static string Detail(string? code, string? language, string fallback) =>
        TryTranslate(code, language) ?? fallback;
}
