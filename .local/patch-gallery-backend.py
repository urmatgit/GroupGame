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

# entity
patch("src/GroupGame.Domain/Entities/Games.cs", [(
    """    public ICollection<GameParticipant> Participants { get; set; } = new List<GameParticipant>();""",
    """    public ICollection<GameParticipant> Participants { get; set; } = new List<GameParticipant>();
    /// <summary>Фотографии площадки (первая/выбранная — обложка в каталоге).</summary>
    public ICollection<GamePhoto> Photos { get; set; } = new List<GamePhoto>();""",
), (
    """public class GameParticipant : AuditableEntity""",
    """public class GamePhoto : Entity
{
    public Guid GameId { get; set; }
    public Game Game { get; set; } = null!;
    public string Url { get; set; } = null!;
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class GameParticipant : AuditableEntity""",
)])

# db context
patch("src/GroupGame.Application/Abstractions/Persistence.cs", [(
    "    DbSet<GameParticipant> GameParticipants { get; }",
    "    DbSet<GameParticipant> GameParticipants { get; }\n    DbSet<GamePhoto> GamePhotos { get; }",
)])

# EF config
patch("src/GroupGame.Infrastructure/Persistence/Configurations/GameConfigurations.cs", [(
    """        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(game => game.CancelledByUserId)
            .OnDelete(DeleteBehavior.Restrict);
""",
    """        builder.HasMany(game => game.Photos)
            .WithOne(photo => photo.Game)
            .HasForeignKey(photo => photo.GameId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(game => game.CancelledByUserId)
            .OnDelete(DeleteBehavior.Restrict);
""",
), (
    """public sealed class GameTemplateConfiguration : IEntityTypeConfiguration<GameTemplate>""",
    """public sealed class GamePhotoConfiguration : IEntityTypeConfiguration<GamePhoto>
{
    public void Configure(EntityTypeBuilder<GamePhoto> builder)
    {
        builder.ToTable("GamePhotos");
        builder.Property(photo => photo.Url).RequiredText(512);
        builder.HasIndex(photo => new { photo.GameId, photo.SortOrder })
            .HasDatabaseName("IX_GamePhotos_GameId_SortOrder");
    }
}

public sealed class GameTemplateConfiguration : IEntityTypeConfiguration<GameTemplate>""",
)])

# DTO + mapper
patch("src/GroupGame.Application/Features/Games/GameContracts.cs", [(
    """public sealed record GameDto(""",
    """public sealed record GamePhotoDto(Guid Id, string Url, bool IsCover);

public sealed record GameDto(""",
), (
    """    string? CoverImageUrl,
    GameFormat Format,""",
    """    string? CoverImageUrl,
    IReadOnlyList<GamePhotoDto> Photos,
    GameFormat Format,""",
), (
    """            game.CoverImageUrl,
            game.Format,""",
    """            game.CoverImageUrl,
            game.Photos.OrderBy(photo => photo.SortOrder)
                .Select(photo => new GamePhotoDto(photo.Id, photo.Url, photo.Url == game.CoverImageUrl))
                .ToList(),
            game.Format,""",
)])

# includes
patch("src/GroupGame.Application/Features/Games/GameQueries.cs", [(
    """        await db.Games.AsNoTracking()
            .Include(game => game.Sport)
            .Include(game => game.Venue)
            .Include(game => game.City)
            .Include(game => game.Level)
            .Include(game => game.Organizer)
            .FirstOrDefaultAsync(game => game.Id == gameId, cancellationToken);""",
    """        await db.Games.AsNoTracking()
            .Include(game => game.Sport)
            .Include(game => game.Venue)
            .Include(game => game.City)
            .Include(game => game.Level)
            .Include(game => game.Organizer)
            .Include(game => game.Photos)
            .FirstOrDefaultAsync(game => game.Id == gameId, cancellationToken);""",
), (
    """            .Include(game => game.Organizer)
            .AsQueryable();""",
    """            .Include(game => game.Organizer)
            .Include(game => game.Photos)
            .AsQueryable();""",
)])

# commands: photo upload now appends; add delete/cover commands
patch("src/GroupGame.Application/Features/Games/GameCommands.cs", [(
    """public sealed record UpdateGamePhotoCommand(Guid GameId, Stream Content, long Length, string FileName,
    string ContentType) : ICommand<string>;""",
    """public sealed record UpdateGamePhotoCommand(Guid GameId, Stream Content, long Length, string FileName,
    string ContentType) : ICommand<string>;

/// <summary>Выбрать фото площадки обложкой каталога.</summary>
public sealed record SetGameCoverCommand(Guid GameId, Guid PhotoId) : ICommand<string>;

/// <summary>Удалить фото площадки.</summary>
public sealed record DeleteGamePhotoCommand(Guid GameId, Guid PhotoId) : ICommand;
""",
), (
    """        var url = await _fileStorage.SaveImageAsync(command.Content, command.FileName, command.ContentType,
            cancellationToken);
        game.CoverImageUrl = url;
        game.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return url;""",
    """        var url = await _fileStorage.SaveImageAsync(command.Content, command.FileName, command.ContentType,
            cancellationToken);
        var sortOrder = await _db.GamePhotos.CountAsync(photo => photo.GameId == game.Id, cancellationToken);
        _db.GamePhotos.Add(new GamePhoto
        {
            GameId = game.Id,
            Url = url,
            SortOrder = sortOrder,
            CreatedAt = _clock.UtcNow
        });
        // Первое фото становится обложкой, дальше организатор может выбрать другое.
        game.CoverImageUrl ??= url;
        game.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return url;""",
)])

# append handlers for set cover/delete before end of file? after photo handler at end
p = root / "src/GroupGame.Application/Features/Games/GameCommands.cs"
text = p.read_text(encoding="utf-8")
if "class SetGameCoverHandler" not in text:
    text += """

public sealed class SetGameCoverHandler : ICommandHandler<SetGameCoverCommand, string>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public SetGameCoverHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<string> HandleAsync(SetGameCoverCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var game = await _db.Games.FirstOrDefaultAsync(item => item.Id == command.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        if (game.OrganizerId != userId && !_currentUser.IsInRole(SystemRoles.Administrator))
            throw AppExceptions.Forbidden("Менять обложку может организатор или администратор.");
        var photo = await _db.GamePhotos.FirstOrDefaultAsync(item =>
            item.Id == command.PhotoId && item.GameId == command.GameId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Фото не найдено.");
        game.CoverImageUrl = photo.Url;
        game.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return photo.Url;
    }
}

public sealed class DeleteGamePhotoHandler : ICommandHandler<DeleteGamePhotoCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DeleteGamePhotoHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task HandleAsync(DeleteGamePhotoCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var game = await _db.Games.FirstOrDefaultAsync(item => item.Id == command.GameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        if (game.OrganizerId != userId && !_currentUser.IsInRole(SystemRoles.Administrator))
            throw AppExceptions.Forbidden("Удалять фото может организатор или администратор.");
        var photo = await _db.GamePhotos.FirstOrDefaultAsync(item =>
            item.Id == command.PhotoId && item.GameId == command.GameId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Фото не найдено.");
        _db.GamePhotos.Remove(photo);
        if (game.CoverImageUrl == photo.Url)
        {
            game.CoverImageUrl = await _db.GamePhotos
                .Where(item => item.GameId == game.Id && item.Id != photo.Id)
                .OrderBy(item => item.SortOrder)
                .Select(item => item.Url)
                .FirstOrDefaultAsync(cancellationToken);
        }

        game.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }
}
"""
    p.write_text(text, encoding="utf-8")
    print("OK photo handlers")

# endpoints for delete/cover
ep = root / "src/GroupGame.Api/Endpoints/Games/GamesEndpoints.cs"
text = ep.read_text(encoding="utf-8")
if "SetGameCoverCommand" not in text:
    anchor = """        games.MapGet("/{id:guid}/participants", async (Guid id, IQueryDispatcher dispatcher,"""
    block = """        games.MapPost("/{id:guid}/photos/{photoId:guid}/cover",
                async (Guid id, Guid photoId, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    var url = await dispatcher.SendAsync<SetGameCoverCommand, string>(
                        new SetGameCoverCommand(id, photoId), cancellationToken);
                    return Results.Ok(new { url });
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("SetGameCover");

        games.MapDelete("/{id:guid}/photos/{photoId:guid}",
                async (Guid id, Guid photoId, ICommandDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                {
                    await dispatcher.SendAsync(new DeleteGamePhotoCommand(id, photoId), cancellationToken);
                    return Results.NoContent();
                })
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser)
            .WithName("DeleteGamePhoto");

        games.MapGet("/{id:guid}/participants", async (Guid id, IQueryDispatcher dispatcher,"""
    if anchor in text:
        text = text.replace(anchor, block, 1)
        ep.write_text(text, encoding="utf-8")
        print("OK photo endpoints")
    else:
        print("WARN photo endpoints")
print("backend gallery patched")
