using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Games;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Templates;

/// <summary>
/// Idempotent expansion of recurring templates into concrete games. A transaction-scoped advisory lock
/// keyed by the template id serialises the hourly job and the manual endpoint, while the unique index
/// (TemplateId, StartDateTimeUtc) is the database-level guarantee against duplicates.
/// </summary>
public sealed class TemplateGenerationService
{
    private readonly IAppDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ISystemSettings _settings;

    public TemplateGenerationService(IAppDbContext db, IUnitOfWork unitOfWork, IClock clock,
        ISystemSettings settings)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _settings = settings;
    }

    public async Task<GenerateTemplateResult> GenerateAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var horizonDays = await ResolveHorizonDaysAsync(cancellationToken);

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(templateId, cancellationToken);

        var template = await _db.GameTemplates.FirstOrDefaultAsync(entity => entity.Id == templateId,
                           cancellationToken)
                       ?? throw AppExceptions.NotFound("Шаблон не найден.");

        if (template.Status != TemplateStatus.Active)
        {
            await transaction.CommitAsync(cancellationToken);
            return new GenerateTemplateResult(templateId, 0, 0, Array.Empty<Guid>());
        }

        var timeZone = RecurrenceRules.ResolveTimeZone(template.TimeZoneId);
        var horizonEnd = now.AddDays(horizonDays);
        var occurrences = RecurrenceRules.EnumerateStartTimes(template, now, horizonEnd, timeZone);

        var existing = await _db.Games.AsNoTracking()
            .Where(game => game.TemplateId == templateId)
            .Select(game => game.StartDateTimeUtc)
            .ToListAsync(cancellationToken);
        var existingSet = existing.Select(DateTimeOffsetToKey).ToHashSet(StringComparer.Ordinal);

        var createdIds = new List<Guid>();
        var skipped = 0;
        var createdAt = _clock.UtcNow;

        foreach (var startUtc in occurrences)
        {
            if (!existingSet.Add(DateTimeOffsetToKey(startUtc)))
            {
                skipped++;
                continue;
            }

            var game = new Game
            {
                OrganizerId = template.OrganizerId,
                SportId = template.SportId,
                LevelId = template.LevelId,
                VenueId = template.VenueId,
                CityId = template.CityId,
                TemplateId = template.Id,
                Name = template.Name,
                CustomAddress = template.CustomAddress,
                StartDateTimeUtc = startUtc,
                EndDateTimeUtc = startUtc.AddMinutes(template.DurationMinutes),
                TimeZoneId = template.TimeZoneId,
                MaxPlayers = template.MaxPlayers,
                PriceAmount = template.PriceAmount,
                Currency = template.Currency,
                Description = template.Description,
                Rules = template.Rules,
                Visibility = template.Visibility,
                CancellationDeadlineHours = template.CancellationDeadlineHours,
                Status = GameStatus.Open
            };

            _db.Games.Add(game);
            _db.GameHistory.Add(new GameHistory
            {
                GameId = game.Id,
                ChangeType = GameChangeType.Created,
                Description = $"Экземпляр создан по шаблону «{template.Name}»",
                CreatedAt = createdAt
            });

            createdIds.Add(game.Id);
        }

        if (createdIds.Count > 0)
        {
            template.GeneratedUntil = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(horizonEnd, timeZone).DateTime);
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Someone generated the same slot in parallel despite the lock: the unique index won.
                // The whole transaction is rolled back by the caller; the next run is a no-op.
                throw AppExceptions.Conflict("Экземпляры шаблона уже генерируются параллельно.",
                    ErrorCodes.Conflict);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new GenerateTemplateResult(templateId, createdIds.Count, skipped, createdIds);
    }

    /// <summary>Job entry point: generates instances for every active template.</summary>
    public async Task<int> GenerateAllAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var horizonDays = await ResolveHorizonDaysAsync(cancellationToken);
        var horizonEnd = DateOnly.FromDateTime(now.AddDays(horizonDays).UtcDateTime);

        var templateIds = await _db.GameTemplates.AsNoTracking()
            .Where(template => template.Status == TemplateStatus.Active &&
                               template.StartDate <= horizonEnd &&
                               (template.EndDate == null || template.EndDate >= DateOnly.FromDateTime(now.UtcDateTime)))
            .OrderBy(template => template.StartDate)
            .Select(template => template.Id)
            .ToListAsync(cancellationToken);

        var total = 0;
        foreach (var templateId in templateIds)
        {
            try
            {
                var result = await GenerateAsync(templateId, cancellationToken);
                total += result.Created;
            }
            catch (AppException)
            {
                // One broken template must never stop the hourly generation for the others.
            }
        }

        return total;
    }

    private async Task<int> ResolveHorizonDaysAsync(CancellationToken cancellationToken)
    {
        var configured = await _settings.GetIntAsync(SystemSettingKeys.TemplateHorizonDays, 60, cancellationToken);
        return Math.Clamp(configured, 1, RecurrenceRules.MaxHorizonDays);
    }

    /// <summary>Stable key for the (TemplateId, StartDateTimeUtc) idempotency check (second precision).</summary>
    private static string DateTimeOffsetToKey(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss");
}
