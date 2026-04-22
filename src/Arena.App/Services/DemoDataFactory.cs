using Arena.App.Models;
using Arena.Core.Players;

namespace Arena.App.Services;

internal static class DemoDataFactory
{
    private static readonly string[] MeleeAbilities =
    [
        "shield-bash",
        "shockwave",
        "iron-grapple",
        "meteor-step"
    ];

    private static readonly string[] RangedAbilities =
    [
        "pulse-shot",
        "ricochet-round",
        "arc-lance",
        "flare-burst"
    ];

    private static readonly string[] SpectatorNames =
    [
        "Mika Ledger",
        "Rune Vega",
        "Paz Circuit",
        "Talon Quill"
    ];

    private static readonly string[] TeamNames =
    [
        "Northstar Union",
        "Glass Harbor",
        "Iron Vale",
        "Sable Current",
        "Ember Circuit",
        "Dawn Protocol",
        "Frost Relay",
        "Scarlet Meridian"
    ];

    public static IReadOnlyList<Team> CreateSeededTeams()
    {
        return TeamNames
            .Select(
                (teamName, index) => new Team(
                    Guid.NewGuid(),
                    teamName,
                    [
                        CreatePlayer($"{teamName} Vanguard", RoleType.Melee, MeleeAbilities[index % MeleeAbilities.Length]),
                        CreatePlayer($"{teamName} Vector", RoleType.Ranged, RangedAbilities[index % RangedAbilities.Length])
                    ]))
            .ToArray();
    }

    public static IReadOnlyList<GameHistoryRecord> CreateSampleHistory()
    {
        return
        [
            new GameHistoryRecord(
                DateTimeOffset.Now.AddDays(-7),
                "Iron Vale",
                "Glass Harbor",
                "Northstar Union",
                "Rune Vega",
                1425,
                "Local demo lobby 4812"),
            new GameHistoryRecord(
                DateTimeOffset.Now.AddDays(-3),
                "Scarlet Meridian",
                "Dawn Protocol",
                "Ember Circuit",
                "Mika Ledger",
                1310,
                "Local demo lobby 5734")
        ];
    }

    public static IReadOnlyList<string> GetReplacementAbilities(RoleType role, string currentAbilityId)
    {
        var abilityPool = role == RoleType.Melee ? MeleeAbilities : RangedAbilities;

        return abilityPool
            .Where(abilityId => !string.Equals(abilityId, currentAbilityId, StringComparison.Ordinal))
            .ToArray();
    }

    public static IReadOnlyList<UserProfile> CreateSpectators()
    {
        return SpectatorNames
            .Select(username => new UserProfile(Guid.NewGuid(), username))
            .ToArray();
    }

    private static PlayerSlot CreatePlayer(string username, RoleType role, string currentAbilityId)
    {
        return new PlayerSlot(new UserProfile(Guid.NewGuid(), username), role, currentAbilityId);
    }
}