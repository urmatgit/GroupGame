namespace GroupGame.Application.Features.Legal;

/// <summary>
/// Published legal documents. Version/date are recorded with each acceptance in AuditLog;
/// the markdown bodies live in docs/legal and are copied to legal/ in the API output.
/// </summary>
public static class LegalDocumentCatalog
{
    public const string UserAgreementCode = "user-agreement";
    public const string OrganizerAgreementCode = "organizer-agreement";
    public const string Version = "1.0";
    public const string EffectiveDate = "2026-12-24";

    private static readonly IReadOnlyDictionary<string, string> Titles =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [UserAgreementCode] = "Пользовательское соглашение Group Game",
            [OrganizerAgreementCode] = "Соглашение организатора Group Game"
        };

    public static string? NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var normalized = code.Trim().ToLowerInvariant();
        return Titles.ContainsKey(normalized) ? normalized : null;
    }

    public static string TitleFor(string code) =>
        Titles.TryGetValue(code, out var title) ? title : code;
}
