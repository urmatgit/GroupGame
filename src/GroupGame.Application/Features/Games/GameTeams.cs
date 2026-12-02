using System.Text.Json;
using GroupGame.Application.Common;

namespace GroupGame.Application.Features.Games;

/// <summary>MVP-хранение турнирных команд в jsonb-поле Game.TeamsJson.</summary>
internal static class GameTeams
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    internal sealed record Member(Guid UserId, string DisplayName, string? PhotoUrl);
    internal sealed record Team(Guid Id, string Name, Guid CaptainUserId, List<Member> Members);

    public static List<Team> Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<Team>();
        try
        {
            return JsonSerializer.Deserialize<List<Team>>(json, Options) ?? new List<Team>();
        }
        catch (JsonException)
        {
            return new List<Team>();
        }
    }

    public static string Write(IEnumerable<Team> teams) =>
        JsonSerializer.Serialize(teams.ToList(), Options);

    public static IReadOnlyList<GameTeamDto> Parse(string? json, int? maxTeamSize)
    {
        var limit = maxTeamSize ?? 0;
        return Read(json)
            .Select(team =>
            {
                var members = team.Members
                    .Select(member => new GameTeamMemberDto(member.UserId, member.DisplayName, member.PhotoUrl))
                    .ToList();
                var captain = members.FirstOrDefault(member => member.UserId == team.CaptainUserId);
                return new GameTeamDto(team.Id, team.Name, team.CaptainUserId,
                    captain?.DisplayName ?? string.Empty, members.Count, limit, limit > 0 && members.Count >= limit,
                    members);
            })
            .ToList();
    }

    public static List<Team> RequireTournament(
        GroupGame.Domain.Entities.Game game, int? maxTeams, int? maxTeamSize)
    {
        if (game.Format != GroupGame.Domain.Enums.GameFormat.Tournament)
            throw AppExceptions.Validation("Команды доступны только для турнира.");
        if (maxTeams is null or < 2 or > 64)
            throw AppExceptions.Validation("Укажите количество команд от 2 до 64.");
        if (maxTeamSize is null or < 2 or > 50)
            throw AppExceptions.Validation("Укажите размер команды от 2 до 50 игроков.");
        return Read(game.TeamsJson);
    }

    public static void EnsureName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw AppExceptions.Validation("Укажите название команды.");
        if (name.Trim().Length > 80)
            throw AppExceptions.Validation("Название команды не должно превышать 80 символов.");
    }
}
