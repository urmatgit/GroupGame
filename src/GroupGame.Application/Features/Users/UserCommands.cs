using FluentValidation;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Identity;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Users;

/// <summary>Обновление собственного профиля (частичное: null-поля не меняются).</summary>
public sealed record UpdateProfileCommand(
    string? FirstName,
    string? LastName,
    string? PhotoUrl,
    string? PhoneNumber,
    Guid? CityId,
    string? PreferredLanguage) : ICommand<MeProfileDto>;

/// <summary>Замена списка видов спорта и уровней пользователя.</summary>
public sealed record UpdateSportsCommand(IReadOnlyList<UpdateUserSportItem> Sports) : ICommand<MeProfileDto>;

/// <summary>Загрузка фотографии профиля (multipart обрабатывается endpoint-ом, сюда приходит поток).</summary>
public sealed record UpdatePhotoCommand(Stream Content, long Length, string FileName, string ContentType)
    : ICommand<UpdatePhotoResponse>;

/// <summary>Удаление аккаунта с анонимизацией персональных данных.</summary>
public sealed record DeleteAccountCommand : ICommand;

// ----------------------------------------------------------------- update profile

public sealed class UpdateProfileCommandHandler : ICommandHandler<UpdateProfileCommand, MeProfileDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IValidator<UpdateProfileCommand> _validator;

    public UpdateProfileCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IValidator<UpdateProfileCommand> validator)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _validator = validator;
    }

    public async Task<MeProfileDto> HandleAsync(UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var userId = _currentUser.RequireUserId();
        var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();

        UserReader.EnsureAccountUsable(user);

        if (command.CityId is { } cityId)
        {
            var exists = await _db.Cities.AsNoTracking()
                .AnyAsync(city => city.Id == cityId, cancellationToken);
            if (!exists) throw AppExceptions.Validation("Указанный город не найден.");
            user.CityId = cityId;
        }

        if (command.FirstName is not null) user.FirstName = command.FirstName.Trim();
        if (command.LastName is not null) user.LastName = command.LastName.Trim();
        if (command.PreferredLanguage is not null) user.PreferredLanguage = command.PreferredLanguage.Trim();
        if (command.PhoneNumber is not null) user.PhoneNumber = UserReader.NullIfEmpty(command.PhoneNumber);
        if (command.PhotoUrl is not null) user.PhotoUrl = UserReader.NullIfEmpty(command.PhotoUrl);
        user.UpdatedAt = _clock.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        return await UserReader.ReadMeAsync(_db, user.Id, cancellationToken);
    }
}

// ------------------------------------------------------------------ update sports

public sealed class UpdateSportsCommandHandler : ICommandHandler<UpdateSportsCommand, MeProfileDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IValidator<UpdateSportsCommand> _validator;

    public UpdateSportsCommandHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IValidator<UpdateSportsCommand> validator)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _validator = validator;
    }

    public async Task<MeProfileDto> HandleAsync(UpdateSportsCommand command, CancellationToken cancellationToken)
    {
        await _validator.EnsureValidAsync(command, cancellationToken);

        var userId = _currentUser.RequireUserId();

        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();
        UserReader.EnsureAccountUsable(user);

        var requested = command.Sports ?? Array.Empty<UpdateUserSportItem>();
        var sportIds = requested.Select(item => item.SportId).Distinct().ToList();

        var sports = await _db.Sports.AsNoTracking()
            .Where(sport => sportIds.Contains(sport.Id))
            .ToDictionaryAsync(sport => sport.Id, cancellationToken);

        var missing = sportIds.Where(id => !sports.ContainsKey(id)).ToList();
        if (missing.Count > 0)
            throw AppExceptions.Validation("Указанный вид спорта не найден.");

        var levelIds = requested.Where(item => item.LevelId is not null)
            .Select(item => item.LevelId!.Value).Distinct().ToList();
        var levels = levelIds.Count == 0
            ? new Dictionary<Guid, SportLevel>()
            : await _db.SportLevels.AsNoTracking()
                .Where(level => levelIds.Contains(level.Id))
                .ToDictionaryAsync(level => level.Id, cancellationToken);

        foreach (var item in requested.Where(item => item.LevelId is not null))
        {
            if (!levels.TryGetValue(item.LevelId!.Value, out var level) || level.SportId != item.SportId)
                throw AppExceptions.Validation("Уровень не относится к выбранному виду спорта.");
        }

        var existing = await _db.UserSports
            .Where(link => link.UserId == userId)
            .ToListAsync(cancellationToken);
        _db.UserSports.RemoveRange(existing);

        var now = _clock.UtcNow;
        foreach (var item in requested)
        {
            _db.UserSports.Add(new UserSport
            {
                UserId = userId,
                SportId = item.SportId,
                LevelId = item.LevelId,
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await UserReader.ReadMeAsync(_db, userId, cancellationToken);
    }
}

// ------------------------------------------------------------------- update photo

public sealed class UpdatePhotoCommandHandler : ICommandHandler<UpdatePhotoCommand, UpdatePhotoResponse>
{
    public const long MaxPhotoBytes = 5 * 1024 * 1024;

    private static readonly HashSet<string> AllowedPhotoTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp", "image/gif"
    };

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IFileStorage _fileStorage;
    private readonly IClock _clock;

    public UpdatePhotoCommandHandler(IAppDbContext db, ICurrentUser currentUser, IFileStorage fileStorage,
        IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _fileStorage = fileStorage;
        _clock = clock;
    }

    public async Task<UpdatePhotoResponse> HandleAsync(UpdatePhotoCommand command,
        CancellationToken cancellationToken)
    {
        if (command.Length == 0)
            throw AppExceptions.Validation("Файл изображения не передан.");

        if (command.Length > MaxPhotoBytes)
            throw AppExceptions.Validation("Размер файла не должен превышать 5 МБ.");

        if (!AllowedPhotoTypes.Contains(command.ContentType))
            throw AppExceptions.Validation("Допустимы только изображения JPEG, PNG, WEBP или GIF.");

        var userId = _currentUser.RequireUserId();
        var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();
        UserReader.EnsureAccountUsable(user);

        var previousUrl = user.PhotoUrl;
        var url = await _fileStorage.SaveImageAsync(command.Content, command.FileName, command.ContentType,
            userId, cancellationToken);

        user.PhotoUrl = url;
        user.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        // Remove the replaced avatar after a successful DB update.
        await _fileStorage.DeleteAsync(previousUrl, cancellationToken);

        return new UpdatePhotoResponse(url);
    }
}

// ---------------------------------------------------------------- delete account

/// <summary>
/// Мягкое удаление с анонимизацией: персональные данные необратимо перезаписываются, сессии отзываются,
/// одноразовые токены и push-устройства удаляются, история игр сохраняет ссылочную целостность.
/// </summary>
public sealed class DeleteAccountCommandHandler : ICommandHandler<DeleteAccountCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IPasswordHasherService _passwordHasher;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;

    public DeleteAccountCommandHandler(IAppDbContext db, ICurrentUser currentUser,
        IPasswordHasherService passwordHasher, IClock clock, IAuditLogger audit)
    {
        _db = db;
        _currentUser = currentUser;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _audit = audit;
    }

    public async Task HandleAsync(DeleteAccountCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();

        var user = await _db.Users.FirstOrDefaultAsync(entity => entity.Id == userId, cancellationToken)
            ?? throw AppExceptions.Unauthorized();

        if (user.Status == AccountStatus.Deleted)
            throw AppExceptions.Conflict("Аккаунт уже удалён.");

        var now = _clock.UtcNow;
        var placeholderEmail = $"deleted-{user.Id:N}@deleted.local";

        user.Email = placeholderEmail;
        user.NormalizedEmail = placeholderEmail.ToUpperInvariant();
        user.PasswordHash = _passwordHasher.Hash(Guid.NewGuid().ToString("N"));
        user.FirstName = "Удалённый";
        user.LastName = "Пользователь";
        user.PhotoUrl = null;
        user.PhoneNumber = null;
        user.CityId = null;
        user.PreferredLanguage = "ru";
        user.Status = AccountStatus.Deleted;
        user.DeletedAt = now;
        user.UpdatedAt = now;

        await _db.UserSessions
            .Where(session => session.UserId == userId && session.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(session => session.RevokedAt, now)
                .SetProperty(session => session.RevocationReason, "account_deleted"), cancellationToken);

        var tokens = await _db.UserTokens.Where(token => token.UserId == userId).ToListAsync(cancellationToken);
        _db.UserTokens.RemoveRange(tokens);

        var devices = await _db.PushDevices.Where(device => device.UserId == userId).ToListAsync(cancellationToken);
        _db.PushDevices.RemoveRange(devices);

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("user.account_deleted", "User", userId, "{\"anonymized\":true}", cancellationToken);
    }
}
