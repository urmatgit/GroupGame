using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>
/// Минимум участников: на дедлайне отмены игра автоматически отменяется, если записано меньше
/// MinParticipants; уведомления получают все записавшиеся (Main/Waitlist) и организатор.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class MinParticipantsTests : GamesTestBase
{
    public MinParticipantsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private async Task<Guid> CreateGameAsync(int minParticipants, int cancellationDeadlineHours)
    {
        var start = DateTimeOffset.UtcNow.AddHours(2);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Open, startUtc: start,
            durationMinutes: 60, maxPlayers: 6);
        await MutateGameAsync(gameId, game =>
        {
            game.MinParticipants = minParticipants;
            game.CancellationDeadlineHours = cancellationDeadlineHours;
        });
        return gameId;
    }

    [Fact]
    public async Task UnderfilledGame_IsAutoCancelledAtDeadline_AndNotifiesPlayersAndOrganizer()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var gameId = await CreateGameAsync(minParticipants: 3, cancellationDeadlineHours: 3);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Main);

        var changed = await RunLifecycleAsync();

        Assert.True(changed >= 1);
        var game = await GameRowAsync(gameId);
        Assert.Equal(GameStatus.Cancelled, game.Status);
        Assert.NotNull(game.CancelledAt);
        Assert.Contains("Не набралось", game.CancelReason);

        var history = await Fixture.WithDbAsync(async db =>
            await db.GameHistory.Where(item => item.GameId == gameId && item.ChangeType == GameChangeType.Cancelled)
                .ToListAsync());
        Assert.Single(history);

        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.GameCancelled));
        Assert.Single(await NotificationsAsync(player3.UserId, NotificationType.GameCancelled));
        Assert.Single(await NotificationsAsync(organizer.UserId, NotificationType.GameCancelled));
    }

    [Fact]
    public async Task EnoughParticipants_GameStaysOpen()
    {
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var player4 = await PlayerAsync(4);
        var gameId = await CreateGameAsync(minParticipants: 3, cancellationDeadlineHours: 3);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player4.UserId, ParticipantStatus.Main);

        await RunLifecycleAsync();

        var game = await GameRowAsync(gameId);
        Assert.NotEqual(GameStatus.Cancelled, game.Status);
        Assert.Empty(await NotificationsAsync(player2.UserId, NotificationType.GameCancelled));
    }

    [Fact]
    public async Task BeforeDeadline_GameIsNotCancelled()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameAsync(minParticipants: 3, cancellationDeadlineHours: 1);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);

        await RunLifecycleAsync();

        var game = await GameRowAsync(gameId);
        Assert.NotEqual(GameStatus.Cancelled, game.Status);
    }
}
