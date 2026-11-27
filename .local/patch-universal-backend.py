from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:70].replace("\n", " "))
            continue
        text = text.replace(old, new, 1)
        print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# 1) enum
patch("src/GroupGame.Domain/Enums/DomainEnums.cs", [(
    """public enum GameVisibility
{
    Public = 0,
    Unlisted = 1,
    Private = 2
}""",
    """public enum GameVisibility
{
    Public = 0,
    Unlisted = 1,
    Private = 2
}

/// <summary>Формат события: игра, тренировка, отдых (пикник и т.п.) или встреча/обсуждение.</summary>
public enum GameFormat
{
    Game = 0,
    Training = 1,
    Leisure = 2,
    Meetup = 3
}""",
)])

# 2) entity
patch("src/GroupGame.Domain/Entities/Games.cs", [(
    """    public string? Description { get; set; }
    public string? Rules { get; set; }
    public GameVisibility Visibility { get; set; } = GameVisibility.Public;""",
    """    public string? Description { get; set; }
    public string? Rules { get; set; }
    /// <summary>Формат события: игра/тренировка/отдых/встреча (универсальная платформа, не только спорт).</summary>
    public GameFormat Format { get; set; } = GameFormat.Game;
    /// <summary>Обложка/фото площадки, загруженное организатором (URL).</summary>
    public string? CoverImageUrl { get; set; }
    public GameVisibility Visibility { get; set; } = GameVisibility.Public;""",
)])

# 3) EF config
patch("src/GroupGame.Infrastructure/Persistence/Configurations/GameConfigurations.cs", [(
    """        builder.Property(game => game.Description).OptionalText(2000);
        builder.Property(game => game.Rules).OptionalText(2000);
        builder.Property(game => game.Visibility).EnumAsString();""",
    """        builder.Property(game => game.Description).OptionalText(2000);
        builder.Property(game => game.Rules).OptionalText(2000);
        builder.Property(game => game.CoverImageUrl).OptionalText(512);
        builder.Property(game => game.Format).EnumAsString();
        builder.Property(game => game.Visibility).EnumAsString();""",
)])

# 4) DTO + mapper
patch("src/GroupGame.Application/Features/Games/GameContracts.cs", [(
    """    string? Description,
    string? Rules,
    GameVisibility Visibility,
    GameStatus Status,""",
    """    string? Description,
    string? Rules,
    string? CoverImageUrl,
    GameFormat Format,
    GameVisibility Visibility,
    GameStatus Status,""",
), (
    """    public bool? FreeOnly { get; set; }
    public GameStatus? Status { get; set; }""",
    """    public bool? FreeOnly { get; set; }
    public GameStatus? Status { get; set; }
    /// <summary>Фильтр по формату события: Game/Training/Leisure/Meetup.</summary>
    public GameFormat? Format { get; set; }""",
), (
    """            game.Description,
            game.Rules,
            game.Visibility,
            game.Status,""",
    """            game.Description,
            game.Rules,
            game.CoverImageUrl,
            game.Format,
            game.Visibility,
            game.Status,""",
)])

# 5) commands
patch("src/GroupGame.Application/Features/Games/GameCommands.cs", [(
    """    string? Description,
    string? Rules,
    GameVisibility Visibility = GameVisibility.Public,
    int? CancellationDeadlineHours = null,
    Guid? CityId = null) : ICommand<GameDto>;""",
    """    string? Description,
    string? Rules,
    GameVisibility Visibility = GameVisibility.Public,
    int? CancellationDeadlineHours = null,
    Guid? CityId = null,
    GameFormat Format = GameFormat.Game,
    string? CoverImageUrl = null) : ICommand<GameDto>;""",
), (
    """    string? Description = null,
    string? Rules = null,
    GameVisibility? Visibility = null,
    int? CancellationDeadlineHours = null,
    Guid? CityId = null) : ICommand<GameDto>;""",
    """    string? Description = null,
    string? Rules = null,
    GameVisibility? Visibility = null,
    int? CancellationDeadlineHours = null,
    Guid? CityId = null,
    GameFormat? Format = null,
    string? CoverImageUrl = null) : ICommand<GameDto>;""",
), (
    """public sealed record CancelGameCommand(Guid GameId, string? Reason = null) : ICommand<GameDto>;""",
    """public sealed record CancelGameCommand(Guid GameId, string? Reason = null) : ICommand<GameDto>;

/// <summary>Загрузка фото площадки/обложки игры организатором или администратором.</summary>
public sealed record UpdateGamePhotoCommand(Guid GameId, Stream Content, long Length, string FileName,
    string ContentType) : ICommand<string>;""",
), (
    """            Description = string.IsNullOrWhiteSpace(command.Description) ? null : command.Description.Trim(),
            Rules = string.IsNullOrWhiteSpace(command.Rules) ? null : command.Rules.Trim(),
            Visibility = command.Visibility,""",
    """            Description = string.IsNullOrWhiteSpace(command.Description) ? null : command.Description.Trim(),
            Rules = string.IsNullOrWhiteSpace(command.Rules) ? null : command.Rules.Trim(),
            Format = command.Format,
            CoverImageUrl = string.IsNullOrWhiteSpace(command.CoverImageUrl) ? null : command.CoverImageUrl.Trim(),
            Visibility = command.Visibility,""",
), (
    """        if (command.Visibility is { } visibility)
        {
            game.Visibility = visibility;
        }
""",
    """        if (command.Visibility is { } visibility)
        {
            game.Visibility = visibility;
        }

        if (command.Format is { } format)
        {
            game.Format = format;
        }

        if (command.CoverImageUrl is not null)
        {
            game.CoverImageUrl = string.IsNullOrWhiteSpace(command.CoverImageUrl)
                ? null
                : command.CoverImageUrl.Trim();
        }
""",
)])

# photo handler appended after UpdateGameHandler? insert before CancelGameHandler class or end; append to file end
p = root / "src/GroupGame.Application/Features/Games/GameCommands.cs"
text = p.read_text(encoding="utf-8")
if "class UpdateGamePhotoHandler" not in text:
    text += """

/// <summary>Загрузка фото площадки: изображение сохраняется через IFileStorage, URL пишется в игру.</summary>
public sealed class UpdateGamePhotoHandler : ICommandHandler<UpdateGamePhotoCommand, string>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IFileStorage _fileStorage;
    private readonly IClock _clock;

    public UpdateGamePhotoHandler(IAppDbContext db, ICurrentUser currentUser, IFileStorage fileStorage, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _fileStorage = fileStorage;
        _clock = clock;
    }

    public async Task<string> HandleAsync(UpdateGamePhotoCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var game = await _db.Games.FirstOrDefaultAsync(entity => entity.Id == command.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        if (game.OrganizerId != userId && !_currentUser.IsInRole(SystemRoles.Administrator))
            throw AppExceptions.Forbidden("Загружать фото может организатор игры или администратор.");

        if (command.Length <= 0)
            throw AppExceptions.Validation("Файл изображения пуст.");
        if (command.Length > 5 * 1024 * 1024)
            throw AppExceptions.Validation("Максимальный размер фото — 5 МБ.");

        var url = await _fileStorage.SaveImageAsync(command.Content, command.FileName, command.ContentType,
            cancellationToken);
        game.CoverImageUrl = url;
        game.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return url;
    }
}
"""
    p.write_text(text, encoding="utf-8")
    print("OK photo handler")

# 6) catalog filter
patch("src/GroupGame.Application/Features/Games/GameQueries.cs", [(
    """        if (query.SportId is { } sportId) source = source.Where(game => game.SportId == sportId);""",
    """        if (query.SportId is { } sportId) source = source.Where(game => game.SportId == sportId);
        if (query.Format is { } format) source = source.Where(game => game.Format == format);""",
)])

# 7) participants DTO + handler
patch("src/GroupGame.Application/Features/Games/GameContracts.cs", [(
    """    ParticipantStatus Status,
    int? QueuePosition,
    DateTimeOffset JoinedAt,
    bool IsOrganizer,
    double? Rating,
    int RatingCount);""",
    """    ParticipantStatus Status,
    int? QueuePosition,
    DateTimeOffset JoinedAt,
    bool IsOrganizer,
    double? Rating,
    int RatingCount,
    string? LevelName,
    int? Reliability);""",
)])
patch("src/GroupGame.Application/Features/Games/GameQueries.cs", [(
    """        var userIds = participants.Select(participant => participant.UserId).Distinct().ToList();
        var ratings = await GameViewFactory.LoadVisibleRatingsAsync(_db, userIds, cancellationToken);

        GameParticipantDto Map(GameParticipant participant)
        {
            ratings.TryGetValue(participant.UserId, out var rating);
            return new GameParticipantDto(
                participant.UserId,
                participant.User?.DisplayName ?? string.Empty,
                participant.User?.PhotoUrl,
                participant.Status,
                participant.QueuePosition,
                participant.JoinedAt,
                participant.UserId == game.OrganizerId,
                rating.Average,
                rating.Count);
        }""",
    """        var userIds = participants.Select(participant => participant.UserId).Distinct().ToList();
        var ratings = await GameViewFactory.LoadVisibleRatingsAsync(_db, userIds, cancellationToken);
        var levels = await _db.UserSports.AsNoTracking()
            .Where(link => userIds.Contains(link.UserId) && link.SportId == game.SportId)
            .Select(link => new { link.UserId, LevelName = link.Level != null ? link.Level.Name : null })
            .ToListAsync(cancellationToken);
        var attendance = await _db.GameAttendance.AsNoTracking()
            .Where(mark => userIds.Contains(mark.UserId))
            .GroupBy(mark => mark.UserId)
            .Select(group => new
            {
                UserId = group.Key,
                Attended = group.Count(mark => mark.Status == AttendanceStatus.Attended),
                NoShow = group.Count(mark => mark.Status == AttendanceStatus.NoShow)
            })
            .ToListAsync(cancellationToken);

        GameParticipantDto Map(GameParticipant participant)
        {
            ratings.TryGetValue(participant.UserId, out var rating);
            var level = levels.FirstOrDefault(item => item.UserId == participant.UserId)?.LevelName;
            var stats = attendance.FirstOrDefault(item => item.UserId == participant.UserId);
            int? reliability = stats is { Attended: > 0 } || stats is { NoShow: > 0 }
                ? (int)Math.Round(stats.Attended * 100.0 / (stats.Attended + stats.NoShow))
                : null;
            return new GameParticipantDto(
                participant.UserId,
                participant.User?.DisplayName ?? string.Empty,
                participant.User?.PhotoUrl,
                participant.Status,
                participant.QueuePosition,
                participant.JoinedAt,
                participant.UserId == game.OrganizerId,
                rating.Average,
                rating.Count,
                level,
                reliability);
        }""",
)])

# 8) endpoint upload photo
ep = root / "src/GroupGame.Api/Endpoints/Games/GamesEndpoints.cs"
text = ep.read_text(encoding="utf-8")
if "UpdateGamePhotoCommand" not in text:
    anchor = """        games.MapGet("/{id:guid}/participants", async (Guid id, IQueryDispatcher dispatcher,"""
    block = """        games.MapPost("/{id:guid}/photo",
                async (Guid id, IFormFile file, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    if (file is null) throw GroupGame.Application.Common.AppExceptions.Validation(
                        "Файл изображения не передан.");
                    await using var stream = file.OpenReadStream();
                    var url = await dispatcher.SendAsync(
                        new UpdateGamePhotoCommand(id, stream, file.Length, file.FileName, file.ContentType),
                        cancellationToken);
                    return Results.Ok(new { url });
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("UploadGamePhoto")
            .WithSummary("Загрузить фото площадки/обложку игры");

        games.MapGet("/{id:guid}/participants", async (Guid id, IQueryDispatcher dispatcher,"""
    if anchor in text:
        text = text.replace(anchor, block, 1)
        ep.write_text(text, encoding="utf-8")
        print("OK photo endpoint")
    else:
        print("WARN photo endpoint anchor")

# 9) initializer: ensure universal categories
patch("src/GroupGame.Api/Seed/DatabaseInitializer.cs", [(
    """        if (environment.IsProduction())
        {
            await SeedProductionAsync(db, hasher, configuration, logger);
            return;
        }

        if (await db.Users.AnyAsync()) return;""",
    """        await EnsureActivityCategoriesAsync(db, logger);

        if (environment.IsProduction())
        {
            await SeedProductionAsync(db, hasher, configuration, logger);
            return;
        }

        if (await db.Users.AnyAsync()) return;""",
)])
p2 = root / "src/GroupGame.Api/Seed/DatabaseInitializer.cs"
text = p2.read_text(encoding="utf-8")
if "EnsureActivityCategoriesAsync" not in text.split("private static async Task SeedProductionAsync")[0]:
    # append helper before final closing brace of class: insert before SeedProduction summary comment
    marker = "    /// <summary>\n    /// Production bootstrap: только справочные данные"
    helper = """    /// <summary>
    /// Универсальные категории платформы (не только спорт): пикники/отдых и встречи/обсуждения.
    /// Добавляются идемпотентно для существующих баз (демо-сид при наличии пользователей не запускается).
    /// </summary>
    private static async Task EnsureActivityCategoriesAsync(GroupGameDbContext db, ILogger logger)
    {
        var categories = new[]
        {
            (Code: "picnic", Name: "Пикник и отдых", SortOrder: 4,
                Description: "Пикники, выезды на природу, отдых компанией"),
            (Code: "meetup", Name: "Встречи и обсуждения", SortOrder: 5,
                Description: "Встречи, обсуждения, настольные игры и другие активности")
        };
        var added = false;
        foreach (var category in categories)
        {
            if (await db.Sports.AnyAsync(sport => sport.Code == category.Code)) continue;
            db.Sports.Add(new Sport
            {
                Code = category.Code,
                Name = category.Name,
                Description = category.Description,
                IconName = category.Code,
                SortOrder = category.SortOrder,
                IsActive = true
            });
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync();
            logger.LogInformation("Добавлены универсальные категории активностей (пикник, встречи)");
        }
    }

"""
    if marker in text:
        text = text.replace(marker, helper + marker, 1)
        p2.write_text(text, encoding="utf-8")
        print("OK categories helper")
    else:
        print("WARN categories marker")
print("backend core patched")
