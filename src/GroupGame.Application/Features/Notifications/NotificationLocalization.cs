using System.Text.RegularExpressions;
using GroupGame.Application.Common;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Notifications;

/// <summary>
/// Локализация in-app уведомлений на язык получателя (ru/ky/en). Тексты создаются на сервере:
/// при создании уведомления выбирается шаблон типа события и подставляются параметры из
/// <c>data</c> (gameId → название игры, participantName, позиция в резерве и т.д.).
/// Если перевода нет — остаётся исходный русский текст из handler'а.
/// </summary>
public static class NotificationLocalization
{
    private sealed record Template(string Title, string Body);

    private static readonly Dictionary<NotificationType, Dictionary<string, Template>> Templates = new()
    {
        [NotificationType.JoinConfirmed] = new()
        {
            ["en"] = new("You are registered", "You are on the main list of the game “{gameName}”."),
            ["ky"] = new("Сиз жазылдыңыз", "«{gameName}» оюнунун негизги тизмесиндесиз.")
        },
        [NotificationType.WaitlistJoined] = new()
        {
            ["en"] = new("You are on the waitlist", "No free places — you are on the waitlist of “{gameName}” (position {position})."),
            ["ky"] = new("Сиз резервдесиз", "Бош орун жок — «{gameName}» оюнунун резервиндесиз (орду {position}).")
        },
        [NotificationType.PromotedFromWaitlist] = new()
        {
            ["en"] = new("You are on the main list", "A place became free: you were moved from the waitlist to the main list of “{gameName}”."),
            ["ky"] = new("Сиз негизги тизмедесиз", "Орун бошоду: «{gameName}» оюнунун резервден негизги тизмеге которулдуңуз.")
        },
        [NotificationType.GameCancelled] = new()
        {
            ["en"] = new("Game cancelled", "The game “{gameName}” was cancelled."),
            ["ky"] = new("Оюн жокко чыгарылды", "«{gameName}» оюну жокко чыгарылды.")
        },
        [NotificationType.GameChanged] = new()
        {
            ["en"] = new("Game changed", "The game “{gameName}” has been changed. Please check the details."),
            ["ky"] = new("Оюн өзгөрдү", "«{gameName}» оюну өзгөрдү. Жаңы маалыматты текшериңиз.")
        },
        [NotificationType.Reminder24h] = new()
        {
            ["en"] = new("Game tomorrow", "The game “{gameName}” starts in 24 hours."),
            ["ky"] = new("Эртең оюн", "«{gameName}» оюну 24 сааттан кийин башталат.")
        },
        [NotificationType.Reminder12h] = new()
        {
            ["en"] = new("Game in 12 hours", "The game “{gameName}” starts in 12 hours."),
            ["ky"] = new("Оюн 12 сааттан кийин", "«{gameName}» оюну 12 сааттан кийин башталат.")
        },
        [NotificationType.Reminder3h] = new()
        {
            ["en"] = new("Game soon", "The game “{gameName}” starts in 3 hours."),
            ["ky"] = new("Оюн жакында", "«{gameName}» оюну 3 сааттан кийин башталат.")
        },
        [NotificationType.RatingsOpen] = new()
        {
            ["en"] = new("Ratings are open", "You can now rate the organizer and participants of “{gameName}”."),
            ["ky"] = new("Баалар ачылды", "«{gameName}» оюнунун уюштуруучусун жана катышуучуларын баалай аласыз.")
        },
        [NotificationType.NewRating] = new()
        {
            ["en"] = new("New rating", "You received a new rating ({score}/5) for “{gameName}”."),
            ["ky"] = new("Жаңы баа", "«{gameName}» үчүн жаңы баа алдыңыз ({score}/5).")
        },
        [NotificationType.SubscriptionChanged] = new()
        {
            ["en"] = new("Subscription changed", "Your subscription has been updated."),
            ["ky"] = new("Жазылуу өзгөрдү", "Жазылууңуз жаңыртылды.")
        },
        [NotificationType.ModerationAction] = new()
        {
            ["en"] = new("Moderation action", "A moderation decision has been applied to your account."),
            ["ky"] = new("Модерация аракети", "Аккаунтуңузга модерация чечими колдонулду.")
        },
        [NotificationType.ComplaintResolved] = new()
        {
            ["en"] = new("Complaint reviewed", "Your complaint has been reviewed by the moderation team."),
            ["ky"] = new("Даттануу каралды", "Даттанууңуз модерация тарабынан каралды.")
        },
        [NotificationType.GameFull] = new()
        {
            ["en"] = new("Game is full", "There are no free places left in “{gameName}”."),
            ["ky"] = new("Оюн толду", "«{gameName}» оюнунда бош орун калбады.")
        },
        [NotificationType.RemovedFromGame] = new()
        {
            ["en"] = new("Participation cancelled", "The organizer removed you from the game “{gameName}”."),
            ["ky"] = new("Катышуу жокко чыгарылды", "Уюштуруучу сизди «{gameName}» оюнунан чыгарды.")
        },
        [NotificationType.AttendanceMarked] = new()
        {
            ["en"] = new("Attendance marked", "Your attendance for “{gameName}” has been marked."),
            ["ky"] = new("Катышуу белгиленди", "«{gameName}» оюнундагы катышууңуз белгиленди.")
        },
        [NotificationType.ParticipantJoined] = new()
        {
            ["en"] = new("New participant", "{participantName} joined {participantStatus} of “{gameName}”."),
            ["ky"] = new("Жаңы катышуучу", "{participantName} «{gameName}» оюнунун {participantStatus} бөлүгүнө жазылды.")
        },
        [NotificationType.ParticipantLeft] = new()
        {
            ["en"] = new("Participation cancelled", "{participantName} cancelled participation in “{gameName}”."),
            ["ky"] = new("Катышуу жокко чыгарылды", "{participantName} «{gameName}» оюнундагы катышуусун жокко чыгарды.")
        }
    };



    /// <summary>Переводит уведомление; возвращает false, если перевода/языка нет.</summary>
    public static bool TryLocalize(NotificationType type, string? language,
        IReadOnlyDictionary<string, string?> parameters, out string title, out string message)
    {
        title = string.Empty;
        message = string.Empty;

        var normalized = UserLanguages.Normalize(language);
        if (normalized == UserLanguages.Russian) return false;
        if (!Templates.TryGetValue(type, out var byLanguage) ||
            !byLanguage.TryGetValue(normalized, out var template))
        {
            return false;
        }

        var values = new Dictionary<string, string?>(parameters, StringComparer.OrdinalIgnoreCase);
        if (values.TryGetValue("participantStatus", out var status) && !string.IsNullOrWhiteSpace(status))
        {
            values["participantStatus"] = status switch
            {
                "Main" => normalized == UserLanguages.English ? "the main list" : "негизги тизме",
                "Waitlist" => normalized == UserLanguages.English ? "the waitlist" : "резерв",
                _ => status
            };
        }

        title = Format(template.Title, values);
        message = Format(template.Body, values);
        return true;
    }

    private static readonly Regex QuotedPlaceholder = new(@"[“«]\s*\{[a-zA-Z]+\}\s*[”»]", RegexOptions.Compiled);
    private static readonly Regex UnquotedPlaceholder = new(@"\{[a-zA-Z]+\}", RegexOptions.Compiled);
    private static readonly Regex MultipleSpaces = new(@"\s{2,}", RegexOptions.Compiled);

    private static string Format(string template, IReadOnlyDictionary<string, string?> values)
    {
        var result = template;
        foreach (var (key, value) in values)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            result = result.Replace("{" + key + "}", value);
        }

        // Незаполненные параметры: убираем «{gameName}» вместе с кавычками, прочие — как «—».
        result = QuotedPlaceholder.Replace(result, string.Empty);
        result = UnquotedPlaceholder.Replace(result, "—");
        result = MultipleSpaces.Replace(result, " ").Trim();
        return result.TrimStart(':', '—', ' ').Trim();
    }
}
