using Arena.Core.Players;

namespace Arena.Core.Evolution;

/// <summary>
/// Applies mandatory post-round evolution decisions to a team.
/// </summary>
public sealed class EvolutionPhaseService
{
    /// <summary>
    /// Applies exactly one evolution choice per player to prepare the team for the next round.
    /// </summary>
    public void ApplyChoices(Team team, IEnumerable<EvolutionChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(choices);

        var choiceList = choices.ToList();
        if (choiceList.Count != team.Players.Count)
        {
            throw new ArgumentException("Each player must submit exactly one evolution choice.", nameof(choices));
        }

        if (choiceList.Select(choice => choice.PlayerId).Distinct().Count() != choiceList.Count)
        {
            throw new ArgumentException("Each player must submit exactly one evolution choice.", nameof(choices));
        }

        var expectedPlayerIds = team.Players.Select(player => player.PlayerId).OrderBy(id => id).ToArray();
        var submittedPlayerIds = choiceList.Select(choice => choice.PlayerId).OrderBy(id => id).ToArray();

        if (!expectedPlayerIds.SequenceEqual(submittedPlayerIds))
        {
            throw new ArgumentException("Each player must submit exactly one evolution choice.", nameof(choices));
        }

        foreach (var choice in choiceList)
        {
            team.GetPlayer(choice.PlayerId).ApplyEvolution(choice);
        }
    }
}