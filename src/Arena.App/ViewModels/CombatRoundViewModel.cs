using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Arena.App.Services;
using Arena.Combat;

namespace Arena.App.ViewModels;

public sealed partial class CombatRoundViewModel : ViewModelBase
{
    private readonly Action goBack;
    private readonly Action<CombatRoundResult> roundCompleted;
    private readonly CombatSessionService sessionService;
    private readonly string matchId;
    private readonly Dictionary<Guid, CombatFighterStatusViewModel> fighterLookup;

    public CombatRoundViewModel(
        CombatSessionService sessionService,
        string matchId,
        Action<CombatRoundResult> roundCompleted,
        Action goBack)
    {
        this.sessionService = sessionService ?? throw new ArgumentNullException(nameof(sessionService));
        this.roundCompleted = roundCompleted ?? throw new ArgumentNullException(nameof(roundCompleted));
        this.goBack = goBack ?? throw new ArgumentNullException(nameof(goBack));
        this.matchId = string.IsNullOrWhiteSpace(matchId) ? throw new ArgumentException("Match id is required.", nameof(matchId)) : matchId.Trim();

        var request = sessionService.CreateMatchRequest(this.matchId);
        MatchTitle = $"{request.TeamA.TeamName} vs {request.TeamB.TeamName}";
        MatchSubtitle = $"{request.MatchId} · Live Combat";
        TeamAName = request.TeamA.TeamName;
        TeamBName = request.TeamB.TeamName;
        TimeRemaining = request.RoundDuration.ToString(@"mm\:ss");
        StatusMessage = "Launch the MonoGame combat window to resolve this round.";
        ControlsMessage = "Controls: WASD moves the melee fighter, Arrow keys move the ranged fighter. Attacks trigger automatically when enemies are in range.";

        TeamAFighters = new ObservableCollection<CombatFighterStatusViewModel>(
            request.TeamA.Fighters.Select(fighter => new CombatFighterStatusViewModel(fighter.PlayerId, fighter.DisplayName, fighter.Role, true)));
        TeamBFighters = new ObservableCollection<CombatFighterStatusViewModel>(
            request.TeamB.Fighters.Select(fighter => new CombatFighterStatusViewModel(fighter.PlayerId, fighter.DisplayName, fighter.Role, false)));

        fighterLookup = TeamAFighters.Concat(TeamBFighters).ToDictionary(fighter => fighter.PlayerId);

        BackCommand = new RelayCommand(GoBack, () => !IsRunning);
        LaunchCombatCommand = new AsyncRelayCommand(LaunchCombatAsync, () => !IsRunning);
    }

    public IRelayCommand BackCommand { get; }

    public string ControlsMessage { get; }

    [ObservableProperty]
    private bool isRunning;

    public IAsyncRelayCommand LaunchCombatCommand { get; }

    public string MatchSubtitle { get; }

    public string MatchTitle { get; }

    [ObservableProperty]
    private string statusMessage;

    public ObservableCollection<CombatFighterStatusViewModel> TeamAFighters { get; }

    public string TeamAName { get; }

    public ObservableCollection<CombatFighterStatusViewModel> TeamBFighters { get; }

    public string TeamBName { get; }

    [ObservableProperty]
    private string timeRemaining;

    partial void OnIsRunningChanged(bool value)
    {
        BackCommand.NotifyCanExecuteChanged();
        LaunchCombatCommand.NotifyCanExecuteChanged();
    }

    private void ApplySnapshot(CombatMatchSnapshot snapshot)
    {
        TimeRemaining = snapshot.Remaining.ToString(@"mm\:ss");
        StatusMessage = snapshot.StatusText;

        foreach (var fighter in snapshot.TeamA.Fighters.Concat(snapshot.TeamB.Fighters))
        {
            if (fighterLookup.TryGetValue(fighter.PlayerId, out var fighterViewModel))
            {
                fighterViewModel.Update(fighter);
            }
        }
    }

    private void GoBack()
    {
        goBack();
    }

    private async Task LaunchCombatAsync()
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        StatusMessage = "Combat window running. Finish the round to advance the bracket.";

        try
        {
            var progress = new Progress<CombatMatchSnapshot>(ApplySnapshot);
            var result = await sessionService.RunMatchAsync(matchId, progress).ConfigureAwait(true);
            roundCompleted(result);
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
        finally
        {
            IsRunning = false;
        }
    }
}