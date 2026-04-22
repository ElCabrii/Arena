using Arena.Core.Players;

namespace Arena.App.ViewModels;

public sealed class EvolutionTeamViewModel : ViewModelBase
{
    public EvolutionTeamViewModel(Team team)
    {
        ArgumentNullException.ThrowIfNull(team);

        TeamId = team.Id;
        TeamName = team.Name;
        Players = team.Players.Select(player => new EvolutionPlayerChoiceViewModel(player)).ToArray();
    }

    public IReadOnlyList<EvolutionPlayerChoiceViewModel> Players { get; }

    public Guid TeamId { get; }

    public string TeamName { get; }
}