using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Arena.App.Services;
using Arena.Core.Players;

namespace Arena.App.ViewModels;

public sealed partial class EvolutionPhaseViewModel : ViewModelBase
{
    private readonly Action afterApply;
    private readonly TournamentFlowService tournamentFlowService;

    public EvolutionPhaseViewModel(TournamentFlowService tournamentFlowService, Action afterApply)
    {
        this.tournamentFlowService = tournamentFlowService ?? throw new ArgumentNullException(nameof(tournamentFlowService));
        this.afterApply = afterApply ?? throw new ArgumentNullException(nameof(afterApply));

        Teams = tournamentFlowService.PendingEvolutionTeams
            .Select(team => new EvolutionTeamViewModel(team))
            .ToArray();
        StatusMessage = "Each player must replace the current ability and lock one persistent buff before the bracket can continue.";
        ApplyEvolutionCommand = new RelayCommand(ApplyEvolution);
    }

    public IRelayCommand ApplyEvolutionCommand { get; }

    [ObservableProperty]
    private string statusMessage;

    public IReadOnlyList<EvolutionTeamViewModel> Teams { get; }

    private void ApplyEvolution()
    {
        try
        {
            foreach (var team in Teams)
            {
                tournamentFlowService.ApplyEvolution(
                    team.TeamId,
                    team.Players.Select(
                        player => new EvolutionChoice(
                            player.PlayerId,
                            player.SelectedAbility,
                            player.SelectedBuff)));
            }

            afterApply();
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
    }
}