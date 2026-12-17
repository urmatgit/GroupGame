using System.Net;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>
/// Надёжность игрока: пересчёт по истории посещаемости, авто-чёрный список и снятие блокировки.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ReliabilityTests : GamesTestBase
{
    public ReliabilityTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task AttendanceHistory_RecalculatesReliability_AndAutoBlacklists()
    {
        var organizer = await OrganizerAsync();
        var player6 = await PlayerAsync(6);
        var statuses = new[]
        {
            AttendanceStatus.NoShow, AttendanceStatus.NoShow,
            AttendanceStatus.Attended, AttendanceStatus.Attended, AttendanceStatus.Attended,
            AttendanceStatus.Attended, AttendanceStatus.Attended, AttendanceStatus.Attended,
            AttendanceStatus.NoShow, AttendanceStatus.NoShow,
        };

        for (var index = 0; index < statuses.Length; index++)
        {
            var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
                startUtc: DateTimeOffset.UtcNow.AddDays(-20 + index), durationMinutes: 60, maxPlayers: 6);
            await AddParticipantDirectAsync(gameId, player6.UserId, ParticipantStatus.Main);
            await AddAttendanceDirectAsync(gameId, player6.UserId, organizer.UserId, statuses[index]);
        }

        var finalGame = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-1), durationMinutes: 60, maxPlayers: 6);
        await AddParticipantDirectAsync(finalGame, player6.UserId, ParticipantStatus.Main);

        using var response = await PostAsync($"/api/games/{finalGame}/attendance",
            new { marks = new[] { new { userId = player6.UserId, status = "NoShow" } } },
            organizer.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);

        var user = await Fixture.WithDbAsync(async db =>
            await db.Users.AsNoTracking().SingleAsync(item => item.Id == player6.UserId));
        Assert.Equal(70, user.Reliability);
        Assert.True(user.IsBlacklisted);
        Assert.Equal(3, user.ConsecutiveNoShow);

        var automaticEntry = await Fixture.WithDbAsync(async db =>
            await db.BlacklistEntries.AsNoTracking().SingleAsync(entry => entry.BlockedUserId == player6.UserId));
        Assert.True(automaticEntry.IsAutomatic);
        Assert.Null(automaticEntry.OwnerUserId);
        Assert.Contains("Надёжность 70", automaticEntry.Reason);

        // Админ видит автоматическую блокировку в журнале и может снять её.
        var admin = await AdminAsync();
        var adminBlacklist = await SendAndReadAsync(HttpMethod.Get, "/api/admin/blacklist?page=1&pageSize=20",
            null, admin.AccessToken);
        var entryJson = adminBlacklist.Element("items").EnumerateArray()
            .Single(item => item.GuidId("id") == automaticEntry.Id);
        Assert.Equal("Система", entryJson.Text("ownerName"));

        using var remove = await DeleteAsync($"/api/admin/blacklist/{automaticEntry.Id}", admin.AccessToken);
        await AssertSuccessAsync(remove, HttpStatusCode.NoContent);

        var unblocked = await Fixture.WithDbAsync(async db =>
            await db.Users.AsNoTracking().SingleAsync(item => item.Id == player6.UserId));
        Assert.False(unblocked.IsBlacklisted);

        // После снятия блокировки запись снова доступна (контакт подтверждён).
        var joinGame = await CreateGameDirectAsync(maxPlayers: 6, startUtc: DateTimeOffset.UtcNow.AddDays(3));
        using var join = await JoinAsync(joinGame, player6.AccessToken);
        await AssertSuccessAsync(join, HttpStatusCode.Created);
    }

    [Fact]
    public async Task UnblockedAfterRecovery_IsNotAutoBlacklistedAgain()
    {
        var organizer = await OrganizerAsync();
        var player6 = await PlayerAsync(6);

        // 3 неявки подряд → автоблокировка (надёжность 70).
        for (var index = 0; index < ReliabilityRules.ConsecutiveNoShowLimit; index++)
        {
            var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
                startUtc: DateTimeOffset.UtcNow.AddDays(-20 + index), durationMinutes: 60, maxPlayers: 6);
            await AddParticipantDirectAsync(gameId, player6.UserId, ParticipantStatus.Main);
            using var mark = await PostAsync($"/api/games/{gameId}/attendance",
                new { marks = new[] { new { userId = player6.UserId, status = "NoShow" } } },
                organizer.AccessToken);
            await AssertSuccessAsync(mark, HttpStatusCode.OK);
        }

        var blockedEntry = await Fixture.WithDbAsync(async db =>
            await db.BlacklistEntries.AsNoTracking()
                .SingleAsync(entry => entry.BlockedUserId == player6.UserId && entry.IsAutomatic));

        // Админ снимает автоблокировку.
        var admin = await AdminAsync();
        using var remove = await DeleteAsync($"/api/admin/blacklist/{blockedEntry.Id}", admin.AccessToken);
        await AssertSuccessAsync(remove, HttpStatusCode.NoContent);

        // Игрок посещает 3 игры подряд: надёжность возвращается к 80, повторной блокировки нет.
        for (var index = 0; index < ReliabilityRules.ConsecutiveAttendedForBonus; index++)
        {
            var gameId = await CreateGameDirectAsync(status: GameStatus.Completed,
                startUtc: DateTimeOffset.UtcNow.AddDays(-10 + index), durationMinutes: 60, maxPlayers: 6);
            await AddParticipantDirectAsync(gameId, player6.UserId, ParticipantStatus.Main);
            using var mark = await PostAsync($"/api/games/{gameId}/attendance",
                new { marks = new[] { new { userId = player6.UserId, status = "Attended" } } },
                organizer.AccessToken);
            await AssertSuccessAsync(mark, HttpStatusCode.OK);
        }

        var recovered = await Fixture.WithDbAsync(async db =>
            await db.Users.AsNoTracking().SingleAsync(item => item.Id == player6.UserId));
        Assert.Equal(80, recovered.Reliability);
        Assert.Equal(0, recovered.ConsecutiveNoShow);
        Assert.False(recovered.IsBlacklisted);

        var automaticEntriesAfterRecovery = await Fixture.WithDbAsync(async db =>
            await db.BlacklistEntries.AsNoTracking()
                .CountAsync(entry => entry.BlockedUserId == player6.UserId && entry.IsAutomatic));
        Assert.Equal(0, automaticEntriesAfterRecovery);

        // Новая неявка, опускающая надёжность ниже 71, снова блокирует игрока.
        var lastGame = await CreateGameDirectAsync(status: GameStatus.Completed,
            startUtc: DateTimeOffset.UtcNow.AddDays(-1), durationMinutes: 60, maxPlayers: 6);
        await AddParticipantDirectAsync(lastGame, player6.UserId, ParticipantStatus.Main);
        using var lastMark = await PostAsync($"/api/games/{lastGame}/attendance",
            new { marks = new[] { new { userId = player6.UserId, status = "NoShow" } } },
            organizer.AccessToken);
        await AssertSuccessAsync(lastMark, HttpStatusCode.OK);

        var reblocked = await Fixture.WithDbAsync(async db =>
            await db.Users.AsNoTracking().SingleAsync(item => item.Id == player6.UserId));
        Assert.Equal(70, reblocked.Reliability);
        Assert.True(reblocked.IsBlacklisted);
        var newEntry = await Fixture.WithDbAsync(async db =>
            await db.BlacklistEntries.AsNoTracking()
                .SingleAsync(entry => entry.BlockedUserId == player6.UserId && entry.IsAutomatic));
        Assert.Null(newEntry.OwnerUserId);
    }

    [Fact]
    public async Task Migration_ReliabilityDefaultAndBackfill_AreApplied()
    {
        var columnDefault = await Fixture.WithDbAsync(async db => await db.Database
            .SqlQueryRaw<string>(
                "SELECT column_default AS \"Value\" FROM information_schema.columns " +
                "WHERE table_name = 'Users' AND column_name = 'Reliability'")
            .SingleAsync());
        Assert.Equal("100", columnDefault);

        var script = await Fixture.WithDbAsync(async db =>
        {
            var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
            return migrator.GenerateScript("20261217124720_ReliabilityAndAutoBlacklist",
                "20261217180000_ReliabilityDefault100");
        });
        Assert.Contains("UPDATE \"Users\" SET \"Reliability\" = 100 WHERE \"Reliability\" = 0", script);
        Assert.Contains("SET DEFAULT 100", script);
    }

    [Fact]
    public async Task BlacklistedUser_Join_Returns403Blacklisted()
    {
        var player6 = await PlayerAsync(6);
        var gameId = await CreateGameDirectAsync(maxPlayers: 6, startUtc: DateTimeOffset.UtcNow.AddDays(3));
        await Fixture.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == player6.UserId);
            user.IsBlacklisted = true;
            user.BlacklistedAt = DateTimeOffset.UtcNow;
            user.BlacklistReason = "Надёжность 60";
            await db.SaveChangesAsync();
        });

        using var response = await JoinAsync(gameId, player6.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "BLACKLISTED");
    }

    [Fact]
    public void ReliabilityRules_DefaultIs100()
    {
        Assert.Equal(ReliabilityRules.InitialReliability, ReliabilityRules.Recalculate([]).Reliability);
    }
}
