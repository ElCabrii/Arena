using Arena.Core.Players;
using Arena.Core.Tournaments;

namespace Arena.App.ViewModels;

public sealed class TeamStandingViewModel : ViewModelBase
{
    public TeamStandingViewModel(Team team, TeamTournamentState state)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(state);

        TeamName = team.Name;
        Seed = state.Seed;
        LossCount = state.LossCount;
        Status = state.Status.ToString();
    }

    public int LossCount { get; }

    public int Seed { get; }

    public string Status { get; }

    public string TeamName { get; }
}