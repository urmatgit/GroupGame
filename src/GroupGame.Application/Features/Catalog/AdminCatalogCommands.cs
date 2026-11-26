using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Catalog;

// -------------------------------------------------------------------- sports

public sealed record CreateSportCommand(string? Code, string? Name, string? Description, string? IconName,
    int? SortOrder, bool? IsActive) : ICommand<AdminSportDto>;

public sealed record UpdateSportCommand(Guid SportId, string? Name, string? Description, string? IconName,
    int? SortOrder, bool? IsActive) : ICommand<AdminSportDto>;

/// <summary>Мягкое удаление: запрещено, пока вид спорта используется играми или профилями.</summary>
public sealed record DeleteSportCommand(Guid SportId) : ICommand;

// -------------------------------------------------------------------- sport levels

public sealed record CreateSportLevelCommand(Guid SportId, string? Name, string? Description, int? SortOrder,
    bool? IsActive) : ICommand<AdminSportLevelDto>;

public sealed record UpdateSportLevelCommand(Guid SportId, Guid LevelId, string? Name, string? Description,
    int? SortOrder, bool? IsActive) : ICommand<AdminSportLevelDto>;

public sealed record DeleteSportLevelCommand(Guid SportId, Guid LevelId) : ICommand;

// -------------------------------------------------------------------- cities

public sealed record CreateCityCommand(string? Name, string? Region, double? Latitude, double? Longitude,
    bool? IsActive) : ICommand<AdminCityDto>;

public sealed record UpdateCityCommand(Guid CityId, string? Name, string? Region, double? Latitude,
    double? Longitude, bool? IsActive) : ICommand<AdminCityDto>;

public sealed record DeleteCityCommand(Guid CityId) : ICommand;

// -------------------------------------------------------------------- admin venues

public sealed record CreateAdminVenueCommand(Guid CityId, string? Name, string? Address, double? Latitude,
    double? Longitude, string? Description, string? ContactInfo, bool? IsActive) : ICommand<AdminVenueDto>;

public sealed record UpdateAdminVenueCommand(Guid VenueId, Guid? CityId, string? Name, string? Address,
    double? Latitude, double? Longitude, string? Description, string? ContactInfo, bool? IsActive)
    : ICommand<AdminVenueDto>;

public sealed record DeleteAdminVenueCommand(Guid VenueId) : ICommand;

// -------------------------------------------------------------------- handlers

public sealed class CreateSportCommandHandler : ICommandHandler<CreateSportCommand, AdminSportDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public CreateSportCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<AdminSportDto> HandleAsync(CreateSportCommand command,
        CancellationToken cancellationToken)
    {
        var code = AdminCatalogValidation.RequireText(command.Code, "code", 64).ToLowerInvariant();
        var name = AdminCatalogValidation.RequireText(command.Name, "name", 128);
        if (await _db.Sports.AnyAsync(sport => sport.Code == code, cancellationToken))
        {
            throw AppExceptions.Conflict("Вид спорта с таким кодом уже существует.");
        }

        var sport = new Sport
        {
            Code = code,
            Name = name,
            Description = AdminCatalogValidation.TrimOrNull(command.Description, 2000),
            IconName = AdminCatalogValidation.TrimOrNull(command.IconName, 64),
            SortOrder = command.SortOrder
                        ?? await AdminCatalogValidation.NextSportSortOrderAsync(_db, cancellationToken),
            IsActive = command.IsActive ?? true
        };
        _db.Sports.Add(sport);
        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.sport.create", "Sport",
            sport.Id, new { sport.Code, sport.Name, sport.IsActive }, cancellationToken);

        return await AdminCatalogReads.GetSportAsync(_db, sport.Id, cancellationToken);
    }
}

public sealed class UpdateSportCommandHandler : ICommandHandler<UpdateSportCommand, AdminSportDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public UpdateSportCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<AdminSportDto> HandleAsync(UpdateSportCommand command,
        CancellationToken cancellationToken)
    {
        var sport = await _db.Sports.FirstOrDefaultAsync(item => item.Id == command.SportId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Вид спорта не найден.");

        if (command.Name is not null)
            sport.Name = AdminCatalogValidation.RequireText(command.Name, "name", 128);
        if (command.Description is not null)
            sport.Description = AdminCatalogValidation.TrimOrNull(command.Description, 2000);
        if (command.IconName is not null)
            sport.IconName = AdminCatalogValidation.TrimOrNull(command.IconName, 64);
        if (command.SortOrder is not null) sport.SortOrder = command.SortOrder.Value;
        if (command.IsActive is not null) sport.IsActive = command.IsActive.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.sport.update", "Sport",
            sport.Id, new { sport.Name, sport.IsActive, sport.SortOrder }, cancellationToken);

        return await AdminCatalogReads.GetSportAsync(_db, sport.Id, cancellationToken);
    }
}

public sealed class DeleteSportCommandHandler : ICommandHandler<DeleteSportCommand>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DeleteSportCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task HandleAsync(DeleteSportCommand command, CancellationToken cancellationToken)
    {
        var sport = await _db.Sports.FirstOrDefaultAsync(item => item.Id == command.SportId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Вид спорта не найден.");

        var used = await _db.Games.AnyAsync(game => game.SportId == command.SportId, cancellationToken)
                   || await _db.GameTemplates.AnyAsync(template => template.SportId == command.SportId,
                       cancellationToken)
                   || await _db.UserSports.AnyAsync(link => link.SportId == command.SportId, cancellationToken);
        if (used)
        {
            throw AppExceptions.Conflict(
                "Вид спорта используется играми или профилями пользователей: деактивируйте его (isActive=false) вместо удаления.");
        }

        sport.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.sport.deactivate", "Sport",
            sport.Id, new { sport.Code }, cancellationToken);
    }
}

public sealed class CreateSportLevelCommandHandler
    : ICommandHandler<CreateSportLevelCommand, AdminSportLevelDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public CreateSportLevelCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<AdminSportLevelDto> HandleAsync(CreateSportLevelCommand command,
        CancellationToken cancellationToken)
    {
        var sport = await AdminCatalogValidation.RequireSportAsync(_db, command.SportId, cancellationToken);
        var name = AdminCatalogValidation.RequireText(command.Name, "name", 128);

        if (await _db.SportLevels.AnyAsync(
                level => level.SportId == command.SportId && level.Name == name, cancellationToken))
        {
            throw AppExceptions.Conflict("Уровень с таким названием уже существует для этого вида спорта.");
        }

        var level = new SportLevel
        {
            SportId = command.SportId,
            Name = name,
            Description = AdminCatalogValidation.TrimOrNull(command.Description, 2000),
            SortOrder = command.SortOrder
                        ?? await AdminCatalogValidation.NextLevelSortOrderAsync(_db, command.SportId,
                            cancellationToken),
            IsActive = command.IsActive ?? true
        };
        _db.SportLevels.Add(level);
        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.level.create", "SportLevel",
            level.Id, new { command.SportId, sport.Code, level.Name }, cancellationToken);

        return await AdminCatalogReads.GetLevelAsync(_db, command.SportId, level.Id, cancellationToken);
    }
}

public sealed class UpdateSportLevelCommandHandler
    : ICommandHandler<UpdateSportLevelCommand, AdminSportLevelDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public UpdateSportLevelCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<AdminSportLevelDto> HandleAsync(UpdateSportLevelCommand command,
        CancellationToken cancellationToken)
    {
        var level = await _db.SportLevels.FirstOrDefaultAsync(
                        item => item.Id == command.LevelId && item.SportId == command.SportId,
                        cancellationToken)
                    ?? throw AppExceptions.NotFound("Уровень вида спорта не найден.");

        if (command.Name is not null)
            level.Name = AdminCatalogValidation.RequireText(command.Name, "name", 128);
        if (command.Description is not null)
            level.Description = AdminCatalogValidation.TrimOrNull(command.Description, 2000);
        if (command.SortOrder is not null) level.SortOrder = command.SortOrder.Value;
        if (command.IsActive is not null) level.IsActive = command.IsActive.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.level.update", "SportLevel",
            level.Id, new { command.SportId, level.Name, level.IsActive }, cancellationToken);

        return await AdminCatalogReads.GetLevelAsync(_db, command.SportId, level.Id, cancellationToken);
    }
}

public sealed class DeleteSportLevelCommandHandler : ICommandHandler<DeleteSportLevelCommand>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DeleteSportLevelCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task HandleAsync(DeleteSportLevelCommand command, CancellationToken cancellationToken)
    {
        var level = await _db.SportLevels.FirstOrDefaultAsync(
                        item => item.Id == command.LevelId && item.SportId == command.SportId,
                        cancellationToken)
                    ?? throw AppExceptions.NotFound("Уровень вида спорта не найден.");

        var used = await _db.Games.AnyAsync(game => game.LevelId == command.LevelId, cancellationToken)
                   || await _db.GameTemplates.AnyAsync(template => template.LevelId == command.LevelId,
                       cancellationToken)
                   || await _db.UserSports.AnyAsync(link => link.LevelId == command.LevelId, cancellationToken);
        if (used)
        {
            throw AppExceptions.Conflict(
                "Уровень используется играми или профилями пользователей: деактивируйте его (isActive=false) вместо удаления.");
        }

        level.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.level.deactivate",
            "SportLevel", level.Id, new { command.SportId, level.Name }, cancellationToken);
    }
}

public sealed class CreateCityCommandHandler : ICommandHandler<CreateCityCommand, AdminCityDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public CreateCityCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<AdminCityDto> HandleAsync(CreateCityCommand command, CancellationToken cancellationToken)
    {
        var name = AdminCatalogValidation.RequireText(command.Name, "name", 128);
        if (await _db.Cities.AnyAsync(city => city.Name == name, cancellationToken))
        {
            throw AppExceptions.Conflict("Город с таким названием уже существует.");
        }

        var city = new City
        {
            Name = name,
            Region = AdminCatalogValidation.TrimOrNull(command.Region, 128),
            Latitude = command.Latitude,
            Longitude = command.Longitude,
            IsActive = command.IsActive ?? true
        };
        _db.Cities.Add(city);
        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.city.create", "City", city.Id,
            new { city.Name }, cancellationToken);

        return await AdminCatalogReads.GetCityAsync(_db, city.Id, cancellationToken);
    }
}

public sealed class UpdateCityCommandHandler : ICommandHandler<UpdateCityCommand, AdminCityDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public UpdateCityCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<AdminCityDto> HandleAsync(UpdateCityCommand command, CancellationToken cancellationToken)
    {
        var city = await _db.Cities.FirstOrDefaultAsync(item => item.Id == command.CityId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Город не найден.");

        if (command.Name is not null) city.Name = AdminCatalogValidation.RequireText(command.Name, "name", 128);
        if (command.Region is not null) city.Region = AdminCatalogValidation.TrimOrNull(command.Region, 128);
        if (command.Latitude is not null) city.Latitude = command.Latitude;
        if (command.Longitude is not null) city.Longitude = command.Longitude;
        if (command.IsActive is not null) city.IsActive = command.IsActive.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.city.update", "City", city.Id,
            new { city.Name, city.IsActive }, cancellationToken);

        return await AdminCatalogReads.GetCityAsync(_db, city.Id, cancellationToken);
    }
}

public sealed class DeleteCityCommandHandler : ICommandHandler<DeleteCityCommand>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DeleteCityCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task HandleAsync(DeleteCityCommand command, CancellationToken cancellationToken)
    {
        var city = await _db.Cities.FirstOrDefaultAsync(item => item.Id == command.CityId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Город не найден.");

        var used = await _db.Venues.AnyAsync(venue => venue.CityId == command.CityId, cancellationToken)
                   || await _db.Games.AnyAsync(game => game.CityId == command.CityId, cancellationToken)
                   || await _db.GameTemplates.AnyAsync(template => template.CityId == command.CityId,
                       cancellationToken)
                   || await _db.Users.AnyAsync(user => user.CityId == command.CityId, cancellationToken);
        if (used)
        {
            throw AppExceptions.Conflict(
                "Город используется площадками, играми или профилями пользователей: деактивируйте его (isActive=false) вместо удаления.");
        }

        city.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.city.deactivate", "City",
            city.Id, new { city.Name }, cancellationToken);
    }
}

public sealed class CreateAdminVenueCommandHandler : ICommandHandler<CreateAdminVenueCommand, AdminVenueDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public CreateAdminVenueCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<AdminVenueDto> HandleAsync(CreateAdminVenueCommand command,
        CancellationToken cancellationToken)
    {
        await AdminCatalogValidation.RequireCityAsync(_db, command.CityId, cancellationToken);
        var name = AdminCatalogValidation.RequireText(command.Name, "name", 128);
        var address = AdminCatalogValidation.RequireText(command.Address, "address", 256);

        var venue = new Venue
        {
            CityId = command.CityId,
            Name = name,
            Address = address,
            Latitude = command.Latitude,
            Longitude = command.Longitude,
            Description = AdminCatalogValidation.TrimOrNull(command.Description, 2000),
            ContactInfo = AdminCatalogValidation.TrimOrNull(command.ContactInfo, 256),
            IsActive = command.IsActive ?? true
        };
        _db.Venues.Add(venue);
        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.venue.create", "Venue",
            venue.Id, new { venue.CityId, venue.Name, venue.Address }, cancellationToken);

        return await AdminCatalogReads.GetVenueAsync(_db, venue.Id, cancellationToken);
    }
}

public sealed class UpdateAdminVenueCommandHandler : ICommandHandler<UpdateAdminVenueCommand, AdminVenueDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public UpdateAdminVenueCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<AdminVenueDto> HandleAsync(UpdateAdminVenueCommand command,
        CancellationToken cancellationToken)
    {
        var venue = await _db.Venues.FirstOrDefaultAsync(item => item.Id == command.VenueId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Площадка не найдена.");

        if (command.CityId is { } cityId)
        {
            await AdminCatalogValidation.RequireCityAsync(_db, cityId, cancellationToken);
            venue.CityId = cityId;
        }

        if (command.Name is not null) venue.Name = AdminCatalogValidation.RequireText(command.Name, "name", 128);
        if (command.Address is not null)
            venue.Address = AdminCatalogValidation.RequireText(command.Address, "address", 256);
        if (command.Latitude is not null) venue.Latitude = command.Latitude;
        if (command.Longitude is not null) venue.Longitude = command.Longitude;
        if (command.Description is not null)
            venue.Description = AdminCatalogValidation.TrimOrNull(command.Description, 2000);
        if (command.ContactInfo is not null)
            venue.ContactInfo = AdminCatalogValidation.TrimOrNull(command.ContactInfo, 256);
        if (command.IsActive is not null) venue.IsActive = command.IsActive.Value;

        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.venue.update", "Venue",
            venue.Id, new { venue.CityId, venue.Name, venue.IsActive }, cancellationToken);

        return await AdminCatalogReads.GetVenueAsync(_db, venue.Id, cancellationToken);
    }
}

public sealed class DeleteAdminVenueCommandHandler : ICommandHandler<DeleteAdminVenueCommand>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DeleteAdminVenueCommandHandler(IAppDbContext db, IAuditLogger audit, ICurrentUser currentUser,
        IClock clock)
    {
        _db = db;
        _audit = audit;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task HandleAsync(DeleteAdminVenueCommand command, CancellationToken cancellationToken)
    {
        var venue = await _db.Venues.FirstOrDefaultAsync(item => item.Id == command.VenueId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Площадка не найдена.");

        var used = await _db.Games.AnyAsync(game => game.VenueId == command.VenueId, cancellationToken)
                   || await _db.GameTemplates.AnyAsync(template => template.VenueId == command.VenueId,
                       cancellationToken);
        if (used)
        {
            throw AppExceptions.Conflict(
                "Площадка используется играми или шаблонами: деактивируйте её (isActive=false) вместо удаления.");
        }

        venue.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        await AdminCatalogAudit.WriteAsync(_audit, _currentUser, _clock, "catalog.venue.deactivate", "Venue",
            venue.Id, new { venue.Name }, cancellationToken);
    }
}
