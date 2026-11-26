using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Catalog;

// -------------------------------------------------------------------- admin DTOs

public sealed record AdminSportDto(Guid Id, string Code, string Name, string? Description, string? IconName,
    int SortOrder, bool IsActive, int LevelsCount, int GamesCount, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AdminSportLevelDto(Guid Id, Guid SportId, string Name, string? Description, int SortOrder,
    bool IsActive, int GamesCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record AdminCityDto(Guid Id, string Name, string? Region, double? Latitude, double? Longitude,
    bool IsActive, int VenuesCount, int GamesCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record AdminVenueDto(Guid Id, Guid CityId, string CityName, string Name, string Address,
    double? Latitude, double? Longitude, string? Description, string? ContactInfo, bool IsActive,
    int GamesCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

// -------------------------------------------------------------------- validation helpers

/// <summary>Общие правила справочников для админ-команд: тексты, сортировка и обязательные связи.</summary>
internal static class AdminCatalogValidation
{
    public static string RequireText(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw AppExceptions.Validation($"Поле «{field}» обязательно.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw AppExceptions.Validation($"Поле «{field}» не должно превышать {maxLength} символов.");
        }

        return trimmed;
    }

    public static string? TrimOrNull(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength) trimmed = trimmed[..maxLength];
        return trimmed;
    }

    public static async Task<City> RequireCityAsync(IAppDbContext db, Guid cityId,
        CancellationToken cancellationToken) =>
        await db.Cities.FirstOrDefaultAsync(city => city.Id == cityId, cancellationToken)
        ?? throw AppExceptions.NotFound("Город не найден.");

    public static async Task<Sport> RequireSportAsync(IAppDbContext db, Guid sportId,
        CancellationToken cancellationToken) =>
        await db.Sports.FirstOrDefaultAsync(sport => sport.Id == sportId, cancellationToken)
        ?? throw AppExceptions.NotFound("Вид спорта не найден.");

    public static async Task<int> NextSportSortOrderAsync(IAppDbContext db, CancellationToken cancellationToken) =>
        await db.Sports.AnyAsync(cancellationToken)
            ? await db.Sports.MaxAsync(sport => sport.SortOrder, cancellationToken) + 1
            : 1;

    public static async Task<int> NextLevelSortOrderAsync(IAppDbContext db, Guid sportId,
        CancellationToken cancellationToken) =>
        await db.SportLevels.AnyAsync(level => level.SportId == sportId, cancellationToken)
            ? await db.SportLevels.Where(level => level.SportId == sportId)
                .MaxAsync(level => level.SortOrder, cancellationToken) + 1
            : 1;
}

/// <summary>Единый формат записи админского действия в AuditLog для справочников.</summary>
internal static class AdminCatalogAudit
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public static Task WriteAsync(IAuditLogger audit, ICurrentUser currentUser, IClock clock, string action,
        string entityType, Guid entityId, object details, CancellationToken cancellationToken) =>
        audit.LogAsync(action, entityType, entityId,
            JsonSerializer.Serialize(new { actorUserId = currentUser.UserId, at = clock.UtcNow, details },
                AuditJson), cancellationToken);
}
