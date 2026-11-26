using System.Net;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>
/// Quartz job processors (ТЗ §8, §11, §12, §13): time-driven status transitions, reminders and the
/// rating window. Jobs must be idempotent, so every test runs the processor twice.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class GameJobsTests : GamesTestBase
{
    public GameJobsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Lifecycle_MovesOpenToInProgressToCompleted_Idempotently()
    {
        var start = DateTimeOffset.UtcNow.AddMinutes(-10);
        var gameId = await CreateGameDirectAsync(startUtc: start, durationMinutes: 60);

        Assert.Equal(1, await RunLifecycleAsync());
        Assert.Equal(GameStatus.InProgress, (await GameRowAsync(gameId)).Status);
        Assert.Equal(0, await RunLifecycleAsync());

        await MutateGameAsync(gameId, game =>
        {
            game.StartDateTimeUtc = DateTimeOffset.UtcNow.AddHours(-2);
            game.EndDateTimeUtc = DateTimeOffset.UtcNow.AddHours(-1);
        });

        Assert.Equal(1, await RunLifecycleAsync());
        var completed = await GameRowAsync(gameId);
        Assert.Equal(GameStatus.Completed, completed.Status);
        Assert.NotNull(completed.CompletedAt);
        Assert.NotNull(completed.RatingsOpenAt);
        Assert.Equal(0, await RunLifecycleAsync());

        var historyCount = await Fixture.WithDbAsync(async db => await db.GameHistory.AsNoTracking()
            .CountAsync(item => item.GameId == gameId));
        Assert.True(historyCount >= 2, "Both lifecycle transitions must be recorded in the game history.");
    }

    [Fact]
    public async Task Lifecycle_DoesNotTouchCancelledOrDraftGames()
    {
        var cancelledId = await CreateGameDirectAsync(status: GameStatus.Cancelled,
            startUtc: DateTimeOffset.UtcNow.AddHours(-2), durationMinutes: 60);
        var draftId = await CreateGameDirectAsync(status: GameStatus.Draft,
            startUtc: DateTimeOffset.UtcNow.AddHours(-2), durationMinutes: 60);

        Assert.Equal(0, await RunLifecycleAsync());
        Assert.Equal(GameStatus.Cancelled, (await GameRowAsync(cancelledId)).Status);
        Assert.Equal(GameStatus.Draft, (await GameRowAsync(draftId)).Status);
    }

    [Fact]
    public async Task Reminders_Send24hNoticeToMainListExactlyOnce()
    {
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var gameId = await CreateGameDirectAsync(startUtc: DateTimeOffset.UtcNow.AddHours(23));
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Main);

        var sent = await RunRemindersAsync();
        Assert.Equal(2, sent);

        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.Reminder24h));
        Assert.Single(await NotificationsAsync(player3.UserId, NotificationType.Reminder24h));

        Assert.Equal(0, await RunRemindersAsync());
        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.Reminder24h));
    }

    [Fact]
    public async Task Reminders_Send12hNoticeWhenGameStartsInTenHours()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(startUtc: DateTimeOffset.UtcNow.AddHours(10));
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);

        Assert.Equal(1, await RunRemindersAsync());
        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.Reminder12h));
        Assert.Empty(await NotificationsAsync(player2.UserId, NotificationType.Reminder24h));

        // The same game must never receive a second 12h reminder.
        Assert.Equal(0, await RunRemindersAsync());
        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.Reminder12h));
    }

    [Fact]
    public async Task Reminders_Send3hNoticeWhenGameIsClose()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(startUtc: DateTimeOffset.UtcNow.AddHours(2));
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);

        Assert.Equal(1, await RunRemindersAsync());
        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.Reminder3h));
        Assert.Empty(await NotificationsAsync(player2.UserId, NotificationType.Reminder24h));
    }

    [Fact]
    public async Task RatingsWindow_MakesRatingsVisibleAndNotifiesParticipantsOnce()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-3), durationMinutes: 60);
        await AddParticipantDirectAsync(gameId, player2.UserId, ParticipantStatus.Main);
        await AddParticipantDirectAsync(gameId, player3.UserId, ParticipantStatus.Main);

        await Fixture.WithDbAsync(async db =>
        {
            var rating = new GroupGame.Domain.Entities.Rating
            {
                GameId = gameId,
                FromUserId = player2.UserId,
                ToUserId = organizer.UserId,
                Score = 5,
                IsVisible = false,
                VisibleAt = DateTimeOffset.UtcNow.AddHours(48),
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-2)
            };
            db.Ratings.Add(rating);
            await db.SaveChangesAsync();
        });

        await MutateGameAsync(gameId, game => game.RatingsOpenAt = DateTimeOffset.UtcNow.AddHours(-1));

        Assert.Equal(1, await RunRatingsWindowAsync());

        var ratingVisible = await Fixture.WithDbAsync(async db => await db.Ratings.AsNoTracking()
            .SingleAsync(rating => rating.GameId == gameId));
        Assert.True(ratingVisible.IsVisible);

        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.RatingsOpen));
        Assert.Single(await NotificationsAsync(player3.UserId, NotificationType.RatingsOpen));

        Assert.Equal(0, await RunRatingsWindowAsync());
        Assert.Single(await NotificationsAsync(player2.UserId, NotificationType.RatingsOpen));
    }

    [Fact]
    public async Task RatingsWindow_NotOpenedBeforeConfiguredWindow()
    {
        var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddHours(-2), durationMinutes: 60);
        await MutateGameAsync(gameId, game =>
        {
            game.CompletedAt = DateTimeOffset.UtcNow.AddHours(-1);
            game.RatingsOpenAt = null;
        });

        Assert.Equal(0, await RunRatingsWindowAsync());
        Assert.Null((await GameRowAsync(gameId)).RatingsOpenAt);
    }
}
