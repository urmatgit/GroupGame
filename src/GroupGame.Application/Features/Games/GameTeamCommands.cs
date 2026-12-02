using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Games;

public sealed record GameTeamNameRequest(string Name);

public sealed record GameTeamMembersRequest(IReadOnlyList<Guid> UserIds);

public sealed record CreateGameTeamCommand(Guid GameId, string Name) : ICommand<GameDto>;

public sealed record JoinGameTeamCommand(Guid GameId, Guid TeamId) : ICommand<GameDto>;

public sealed record AddGameTeamMembersCommand(Guid GameId, Guid TeamId, IReadOnlyList<Guid> UserIds)
    : ICommand<GameDto>;

/// <summary>Базовые проверки турнирных команд, общие для create/join/add.</summary>
internal static class GameTeamSupport
{
    public static async Task<Game> LoadTournamentAsync(IAppDbContext db, Guid gameId,
        CancellationToken cancellationToken)
    {
        var game = await db.Games.FirstOrDefaultAsync(item => item.Id == gameId, cancellationToken)
                   ?? throw AppExceptions.NotFound("Игра не найдена.");
        if (game.Format != GameFormat.Tournament)
            throw AppExceptions.Validation("Команды доступны только для турнира.");
        if (game.Status is GameStatus.Cancelled or GameStatus.Completed)
            throw AppExceptions.Validation("Турнир уже завершён или отменён.");
        return game;
    }

    public static async Task<Guid?> FindTeamOfUserAsync(IAppDbContext db, Guid gameId, Guid userId,
        CancellationToken cancellationToken)
    {
        var json = await db.Games.AsNoTracking()
            .Where(game => game.Id == gameId)
            .Select(game => game.TeamsJson)
            .FirstOrDefaultAsync(cancellationToken);
        return GameTeams.Read(json).FirstOrDefault(team => team.Members.Any(member => member.UserId == userId))?.Id;
    }

    public static async Task<Dictionary<Guid, (string Name, string? Photo)>> LoadUserNamesAsync(
        IAppDbContext db, IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .Select(user => new { user.Id, user.DisplayName, user.PhotoUrl })
            .ToDictionaryAsync(user => user.Id, user => (user.DisplayName, user.PhotoUrl), cancellationToken);
        return users;
    }
}

public sealed class CreateGameTeamHandler : ICommandHandler<CreateGameTeamCommand, GameDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public CreateGameTeamHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock, IUnitOfWork unitOfWork)
    {
        _db = db; _currentUser = currentUser; _clock = clock; _unitOfWork = unitOfWork;
    }

    public async Task<GameDto> HandleAsync(CreateGameTeamCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        GameTeams.EnsureName(command.Name);
        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(command.GameId, cancellationToken);

        var game = await GameTeamSupport.LoadTournamentAsync(_db, command.GameId, cancellationToken);
        var teams = GameTeams.RequireTournament(game, game.MaxTeams, game.MaxTeamSize);
        if (teams.Count >= game.MaxTeams!.Value)
            throw AppExceptions.Conflict("Достигнуто максимальное количество команд.");

        var isOrganizer = game.OrganizerId == userId || _currentUser.IsInRole(SystemRoles.Administrator);
        if (!isOrganizer && !game.AllowPlayerTeams)
            throw AppExceptions.Forbidden("Создатель турнира запретил игрокам создавать команды.");

        var participants = await _db.GameParticipants.AsNoTracking()
            .Where(item => item.GameId == game.Id && item.Status != ParticipantStatus.Cancelled &&
                           item.Status != ParticipantStatus.Removed)
            .Select(item => item.UserId)
            .ToListAsync(cancellationToken);
        if (!isOrganizer && !participants.Contains(userId))
            throw AppExceptions.Validation("Сначала запишитесь в турнир, затем создайте команду.");
        if (participants.Contains(userId) &&
            teams.Any(team => team.Members.Any(member => member.UserId == userId)))
            throw AppExceptions.Conflict("Вы уже находитесь в турнирной команде.");
        if (teams.Any(team => string.Equals(team.Name, command.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw AppExceptions.Conflict("Команда с таким названием уже существует.");

        var names = await GameTeamSupport.LoadUserNamesAsync(_db, new[] { userId }, cancellationToken);
        var member = names.TryGetValue(userId, out var user)
            ? new GameTeams.Member(userId, user.Name, user.Photo)
            : new GameTeams.Member(userId, "Игрок", null);
        var team = new GameTeams.Team(Guid.NewGuid(), command.Name.Trim(), userId,
            isOrganizer && !participants.Contains(userId) ? new List<GameTeams.Member>() : new List<GameTeams.Member> { member });
        teams.Add(team);
        game.TeamsJson = GameTeams.Write(teams);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GameViewFactory.LoadDtoAsync(_db, _currentUser, _clock, game.Id, cancellationToken);
    }
}

public sealed class JoinGameTeamHandler : ICommandHandler<JoinGameTeamCommand, GameDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public JoinGameTeamHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock, IUnitOfWork unitOfWork)
    {
        _db = db; _currentUser = currentUser; _clock = clock; _unitOfWork = unitOfWork;
    }

    public async Task<GameDto> HandleAsync(JoinGameTeamCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(command.GameId, cancellationToken);
        var game = await GameTeamSupport.LoadTournamentAsync(_db, command.GameId, cancellationToken);
        var teams = GameTeams.RequireTournament(game, game.MaxTeams, game.MaxTeamSize);

        if (!game.AllowPlayerTeams)
            throw AppExceptions.Forbidden("Создатель турнира запретил игрокам управлять командами.");

        var team = teams.FirstOrDefault(item => item.Id == command.TeamId)
                   ?? throw AppExceptions.NotFound("Команда не найдена.");
        if (team.Members.Count >= game.MaxTeamSize!.Value)
            throw AppExceptions.Conflict("В команде уже нет свободных мест.");
        if (teams.Any(item => item.Members.Any(member => member.UserId == userId)))
            throw AppExceptions.Conflict("Вы уже находитесь в турнирной команде.");

        var isParticipant = await _db.GameParticipants.AsNoTracking()
            .AnyAsync(item => item.GameId == game.Id && item.UserId == userId &&
                              item.Status != ParticipantStatus.Cancelled && item.Status != ParticipantStatus.Removed,
                cancellationToken);
        if (!isParticipant)
            throw AppExceptions.Validation("Сначала запишитесь в турнир, затем вступите в команду.");

        var names = await GameTeamSupport.LoadUserNamesAsync(_db, new[] { userId }, cancellationToken);
        var name = names.TryGetValue(userId, out var user) ? user.Name : "Игрок";
        team.Members.Add(new GameTeams.Member(userId, name, user.Photo));
        game.TeamsJson = GameTeams.Write(teams);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GameViewFactory.LoadDtoAsync(_db, _currentUser, _clock, game.Id, cancellationToken);
    }
}

public sealed class AddGameTeamMembersHandler : ICommandHandler<AddGameTeamMembersCommand, GameDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;

    public AddGameTeamMembersHandler(IAppDbContext db, ICurrentUser currentUser, IClock clock,
        IUnitOfWork unitOfWork)
    {
        _db = db; _currentUser = currentUser; _clock = clock; _unitOfWork = unitOfWork;
    }

    public async Task<GameDto> HandleAsync(AddGameTeamMembersCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        if (command.UserIds.Count == 0)
            throw AppExceptions.Validation("Выберите игроков для добавления.");
        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _unitOfWork.AcquireGameLockAsync(command.GameId, cancellationToken);
        var game = await GameTeamSupport.LoadTournamentAsync(_db, command.GameId, cancellationToken);
        var teams = GameTeams.RequireTournament(game, game.MaxTeams, game.MaxTeamSize);
        var team = teams.FirstOrDefault(item => item.Id == command.TeamId)
                   ?? throw AppExceptions.NotFound("Команда не найдена.");
        var isOrganizer = game.OrganizerId == userId || _currentUser.IsInRole(SystemRoles.Administrator);
        if (!isOrganizer && team.CaptainUserId != userId)
            throw AppExceptions.Forbidden("Добавлять игроков может капитан команды или организатор.");

        var ids = command.UserIds.Distinct().ToList();
        var participants = await _db.GameParticipants.AsNoTracking()
            .Where(item => item.GameId == game.Id && ids.Contains(item.UserId) &&
                           item.Status != ParticipantStatus.Cancelled && item.Status != ParticipantStatus.Removed)
            .Select(item => item.UserId)
            .ToListAsync(cancellationToken);
        if (participants.Count != ids.Count)
            throw AppExceptions.Validation("В команду можно добавлять только записавшихся в турнир игроков.");
        if (ids.Any(id => teams.Any(item => item.Members.Any(member => member.UserId == id))))
            throw AppExceptions.Conflict("Один из игроков уже находится в команде.");
        if (team.Members.Count + ids.Count > game.MaxTeamSize!.Value)
            throw AppExceptions.Conflict("Превышен максимальный размер команды.");

        var names = await GameTeamSupport.LoadUserNamesAsync(_db, ids, cancellationToken);
        foreach (var id in ids)
        {
            var name = names.TryGetValue(id, out var user) ? user.Name : "Игрок";
            team.Members.Add(new GameTeams.Member(id, name, user.Photo));
        }
        game.TeamsJson = GameTeams.Write(teams);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GameViewFactory.LoadDtoAsync(_db, _currentUser, _clock, game.Id, cancellationToken);
    }
}
