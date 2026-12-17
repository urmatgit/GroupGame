using GroupGame.Application.Abstractions;
using GroupGame.Application.Features.Games.Jobs;
using GroupGame.Application.Features.Templates;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Persistence;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>Shared helpers for the games / participation / templates / attendance / ratings slice.</summary>
public abstract class GamesTestBase : ApiTestBase
{
    protected GamesTestBase(GroupGameApiFactory factory) : base(factory)
    {
    }

    protected async Task<AuthSession> OrganizerAsync() => await IssueSessionAsync(TestDataSeeder.PlayerEmail);

    protected async Task<AuthSession> PlayerAsync(int index) => await IssueSessionAsync(EmailOf(index));

    protected async Task<AuthSession> AdminAsync() => await IssueSessionAsync(TestDataSeeder.AdminEmail);

    protected static string EmailOf(int index) => index switch
    {
        1 => TestDataSeeder.PlayerEmail,
        2 => TestDataSeeder.Player2Email,
        3 => TestDataSeeder.Player3Email,
        4 => TestDataSeeder.Player4Email,
        5 => TestDataSeeder.Player5Email,
        6 => TestDataSeeder.Player6Email,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    protected async Task AddParticipantDirectAsync(Guid gameId, Guid userId, ParticipantStatus status,
        int? queuePosition = null, DateTimeOffset? joinedAt = null) => await Fixture.WithDbAsync(async db =>
    {
        db.GameParticipants.Add(new GameParticipant
        {
            GameId = gameId,
            UserId = userId,
            Status = status,
            QueuePosition = queuePosition,
            JoinedAt = joinedAt ?? DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    });

    protected async Task AddAttendanceDirectAsync(Guid gameId, Guid userId, Guid markedByUserId,
        AttendanceStatus status = AttendanceStatus.Attended, bool paid = true) => await Fixture.WithDbAsync(async db =>
    {
        db.GameAttendances.Add(new GameAttendance
        {
            GameId = gameId,
            UserId = userId,
            MarkedByUserId = markedByUserId,
            Status = status,
            IsPaid = paid,
            MarkedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    });

    protected async Task AddBlacklistDirectAsync(Guid ownerUserId, Guid blockedUserId) =>
        await Fixture.WithDbAsync(async db =>
        {
            db.BlacklistEntries.Add(new BlacklistEntry
            {
                OwnerUserId = ownerUserId,
                BlockedUserId = blockedUserId,
                Reason = "Интеграционный тест",
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        });

    protected async Task<List<GameParticipant>> ParticipantRowsAsync(Guid gameId) =>
        await Fixture.WithDbAsync(async db => await db.GameParticipants.AsNoTracking()
            .Where(participant => participant.GameId == gameId)
            .OrderBy(participant => participant.QueuePosition ?? int.MaxValue)
            .ToListAsync());

    protected async Task<List<Notification>> NotificationsAsync(Guid userId, NotificationType? type = null) =>
        await Fixture.WithDbAsync(async db =>
        {
            var query = db.Notifications.AsNoTracking().Where(notification => notification.UserId == userId);
            var items = await query.OrderByDescending(notification => notification.CreatedAt).ToListAsync();
            return type is null ? items : items.Where(notification => notification.Type == type.Value).ToList();
        });

    protected async Task<Game> GameRowAsync(Guid gameId) => await Fixture.WithDbAsync(async db =>
        await db.Games.AsNoTracking().SingleAsync(game => game.Id == gameId));

    protected async Task MutateGameAsync(Guid gameId, Action<Game> mutate) => await Fixture.WithDbAsync(async db =>
    {
        var game = await db.Games.SingleAsync(item => item.Id == gameId);
        mutate(game);
        await db.SaveChangesAsync();
    });

    protected async Task<int> RunLifecycleAsync() => await Fixture.WithScopeAsync(async services =>
        await services.GetRequiredService<GameLifecycleProcessor>().ProcessAsync(CancellationToken.None));

    protected async Task<int> RunRemindersAsync() => await Fixture.WithScopeAsync(async services =>
        await services.GetRequiredService<GameReminderProcessor>().SendRemindersAsync(CancellationToken.None));

    protected async Task<int> RunRatingsWindowAsync() => await Fixture.WithScopeAsync(async services =>
        await services.GetRequiredService<RatingsWindowProcessor>().OpenWindowsAsync(CancellationToken.None));

    protected async Task<int> RunTemplateGenerationAsync() => await Fixture.WithScopeAsync(async services =>
        await services.GetRequiredService<TemplateGenerationService>().GenerateAllAsync(CancellationToken.None));

    /// <summary>Creates an Active user with the User role directly in the database and returns a JWT session.</summary>
    protected async Task<AuthSession> CreateUserDirectAsync(string prefix = "qa")
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@groupgame.local";
        var userId = Guid.NewGuid();

        await Fixture.WithDbAsync(async db =>
        {
            var roleId = await db.Roles.Where(role => role.Name == SystemRoles.User).Select(role => role.Id)
                .SingleAsync();
            db.Users.Add(new User
            {
                Id = userId,
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                PasswordHash = "not-used-in-tests",
                FirstName = "QA",
                LastName = prefix,
                Status = AccountStatus.Active,
                EmailConfirmedAt = DateTimeOffset.UtcNow
            });
            db.UserRoles.Add(new UserRole { UserId = userId, RoleId = roleId });
            await db.SaveChangesAsync();
        });

        return ToSession(await Fixture.IssueTokenAsync(userId));
    }

    protected async Task<IReadOnlyList<AuthSession>> CreateUsersDirectAsync(int count)
    {
        var emails = Enumerable.Range(0, count).Select(_ => $"qa-{Guid.NewGuid():N}@groupgame.local").ToList();
        var ids = new List<Guid>(count);

        await Fixture.WithDbAsync(async db =>
        {
            var roleId = await db.Roles.Where(role => role.Name == SystemRoles.User).Select(role => role.Id)
                .SingleAsync();
            foreach (var email in emails)
            {
                var userId = Guid.NewGuid();
                ids.Add(userId);
                db.Users.Add(new User
                {
                    Id = userId,
                    Email = email,
                    NormalizedEmail = email.ToUpperInvariant(),
                    PasswordHash = "not-used-in-tests",
                    FirstName = "QA",
                    LastName = "Нагрузка",
                    Status = AccountStatus.Active,
                    EmailConfirmedAt = DateTimeOffset.UtcNow
                });
                db.UserRoles.Add(new UserRole { UserId = userId, RoleId = roleId });
            }

            await db.SaveChangesAsync();
        });

        var sessions = new List<AuthSession>(count);
        foreach (var id in ids)
        {
            sessions.Add(ToSession(await Fixture.IssueTokenAsync(id)));
        }

        return sessions;
    }
}
