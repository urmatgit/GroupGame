using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Application.Features.Catalog;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Venues;

/// <summary>Создание личного зала организатора (только Premium: entitlement CREATE_GAME).</summary>
public sealed record CreateVenueCommand(
    Guid CityId,
    string Name,
    string Address,
    double? Latitude = null,
    double? Longitude = null,
    string? Description = null,
    string? ContactInfo = null,
    decimal? RentalCost = null) : ICommand<VenueDto>;

/// <summary>Изменение личного зала (владелец или администратор).</summary>
public sealed record UpdateVenueCommand(
    Guid VenueId,
    Guid? CityId = null,
    string? Name = null,
    string? Address = null,
    double? Latitude = null,
    double? Longitude = null,
    string? Description = null,
    string? ContactInfo = null,
    bool? IsActive = null,
    decimal? RentalCost = null) : ICommand<VenueDto>;

/// <summary>Мягкое удаление личного зала; зал с будущими играми не удаляется.</summary>
public sealed record DeleteVenueCommand(Guid VenueId) : ICommand;

public sealed class CreateVenueHandler : ICommandHandler<CreateVenueCommand, VenueDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IEntitlementService _entitlements;

    public CreateVenueHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IEntitlementService entitlements)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _entitlements = entitlements;
    }

    public async Task<VenueDto> HandleAsync(CreateVenueCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();

        // Личные залы, как и создание игр, доступны только Premium.
        await _entitlements.EnsureEntitlementAsync(userId, EntitlementCodes.CreateGame, cancellationToken);

        var city = await VenueQueries.RequireCityAsync(_db, command.CityId, cancellationToken);
        var name = VenueValidation.RequireName(command.Name);
        var address = VenueValidation.RequireAddress(command.Address);
        VenueValidation.ValidateCoordinates(command.Latitude, command.Longitude);

        var venue = new Venue
        {
            OwnerUserId = userId,
            CityId = city.Id,
            Name = name,
            Address = address,
            Latitude = command.Latitude,
            Longitude = command.Longitude,
            Description = VenueValidation.OptionalText(command.Description, 1000, "Описание"),
            ContactInfo = VenueValidation.OptionalText(command.ContactInfo, 300, "Контакты"),
            RentalCost = VenueValidation.NormalizeRentalCost(command.RentalCost),
            IsActive = true,
            CreatedAt = _clock.UtcNow,
            UpdatedAt = _clock.UtcNow
        };

        _db.Venues.Add(venue);
        await _db.SaveChangesAsync(cancellationToken);

        return VenueMappings.ToDto(venue, city.Name);
    }
}

public sealed class UpdateVenueHandler : ICommandHandler<UpdateVenueCommand, VenueDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public UpdateVenueHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<VenueDto> HandleAsync(UpdateVenueCommand command, CancellationToken cancellationToken)
    {
        var venue = await _db.Venues.Include(entity => entity.City)
            .FirstOrDefaultAsync(entity => entity.Id == command.VenueId, cancellationToken)
            ?? throw AppExceptions.NotFound("Площадка не найдена.");

        VenueAccess.EnsureCanEdit(venue, _currentUser);

        if (command.CityId is { } cityId)
        {
            var city = await VenueQueries.RequireCityAsync(_db, cityId, cancellationToken);
            venue.CityId = city.Id;
        }

        if (command.Name is not null) venue.Name = VenueValidation.RequireName(command.Name);
        if (command.Address is not null) venue.Address = VenueValidation.RequireAddress(command.Address);
        if (command.Description is not null)
            venue.Description = VenueValidation.OptionalText(command.Description, 1000, "Описание");
        if (command.ContactInfo is not null)
            venue.ContactInfo = VenueValidation.OptionalText(command.ContactInfo, 300, "Контакты");
        if (command.Latitude is not null || command.Longitude is not null)
        {
            venue.Latitude = command.Latitude ?? venue.Latitude;
            venue.Longitude = command.Longitude ?? venue.Longitude;
            VenueValidation.ValidateCoordinates(venue.Latitude, venue.Longitude);
        }

        if (command.IsActive is { } isActive) venue.IsActive = isActive;
        if (command.RentalCost is { } rentalCost) venue.RentalCost = VenueValidation.NormalizeRentalCost(rentalCost);

        venue.UpdatedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        var cityName = venue.City?.Name
                       ?? await _db.Cities.AsNoTracking()
                           .Where(city => city.Id == venue.CityId).Select(city => city.Name)
                           .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;
        return VenueMappings.ToDto(venue, cityName);
    }
}

public sealed class DeleteVenueHandler : ICommandHandler<DeleteVenueCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DeleteVenueHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task HandleAsync(DeleteVenueCommand command, CancellationToken cancellationToken)
    {
        var venue = await _db.Venues.FirstOrDefaultAsync(entity => entity.Id == command.VenueId, cancellationToken)
                    ?? throw AppExceptions.NotFound("Площадка не найдена.");
        VenueAccess.EnsureCanEdit(venue, _currentUser);

        var now = _clock.UtcNow;
        var hasFutureGames = await _db.Games.AsNoTracking().AnyAsync(game =>
            game.VenueId == command.VenueId
            && game.Status != GameStatus.Cancelled
            && game.Status != GameStatus.Completed
            && game.StartDateTimeUtc > now, cancellationToken);
        if (hasFutureGames)
        {
            throw AppExceptions.Conflict(
                "На площадке есть будущие игры — сначала перенесите или отмените их.", ErrorCodes.VenueInUse);
        }

        venue.IsActive = false;
        venue.UpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Права на изменение площадки: владелец или администратор.</summary>
internal static class VenueAccess
{
    public static void EnsureCanEdit(Venue venue, ICurrentUser currentUser)
    {
        var userId = currentUser.RequireUserId();
        var isAdmin = currentUser.IsInRole(SystemRoles.Administrator);
        if (isAdmin) return;
        if (venue.OwnerUserId is null)
        {
            throw AppExceptions.Forbidden("Изменять общие площадки платформы может только администратор.");
        }

        if (venue.OwnerUserId != userId)
        {
            throw AppExceptions.NotFound("Площадка не найдена.");
        }
    }
}

internal static class VenueMappings
{
    public static VenueDto ToDto(Venue venue, string cityName) =>
        new(venue.Id, venue.CityId, cityName, venue.Name, venue.Address, venue.Latitude, venue.Longitude,
            venue.Description, venue.ContactInfo, venue.IsActive, venue.OwnerUserId, venue.RentalCost);
}
