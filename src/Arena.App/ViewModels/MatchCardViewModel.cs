using CommunityToolkit.Mvvm.Input;
using Arena.Core.Tournaments;

namespace Arena.App.ViewModels;

public sealed class MatchCardViewModel : ViewModelBase
{
    public MatchCardViewModel(TournamentBracket bracket, BracketMatch match, Action<string> openMatch, bool navigationBlocked)
    {
        ArgumentNullException.ThrowIfNull(bracket);
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(openMatch);

        MatchId = match.Id;
        StageLabel = match.Side switch
        {
            BracketSide.Winners => $"Winners Round {match.Round}",
            BracketSide.Losers => $"Losers Round {match.Round}",
            _ => "Grand Final"
        };
        TeamAName = match.TeamAId.HasValue ? bracket.Teams[match.TeamAId.Value].Name : "Waiting";
        TeamBName = match.TeamBId.HasValue ? bracket.Teams[match.TeamBId.Value].Name : "Waiting";
        HeaderLabel = $"{match.Id} · {StageLabel}";
        PairingLabel = $"{TeamAName} vs {TeamBName}";
        StatusLabel = match.State switch
        {
            BracketMatchState.Ready => "Ready",
            BracketMatchState.Completed => $"Complete - {bracket.Teams[match.Result!.WinnerTeamId].Name} advanced",
            _ => "Waiting for participants"
        };
        CanOpen = match.State == BracketMatchState.Ready && !navigationBlocked;
        OpenMatchCommand = new RelayCommand(() => openMatch(match.Id));
    }

    public bool CanOpen { get; }

    public string HeaderLabel { get; }

    public string MatchId { get; }

    public IRelayCommand OpenMatchCommand { get; }

    public string PairingLabel { get; }

    public string StageLabel { get; }

    public string StatusLabel { get; }

    public string TeamAName { get; }

    public string TeamBName { get; }
}