using CommunityToolkit.Mvvm.Input;
using Arena.App.Services;
using Arena.Infrastructure.Multiplayer;

namespace Arena.App.ViewModels;

public sealed class HostLobbyViewModel : ViewModelBase
{
    public HostLobbyViewModel(
        LobbySessionService lobbySessionService,
        Action startTournament,
        Action goHome,
        HostSessionSnapshot? remoteSnapshot = null,
        string? statusMessage = null)
    {
        ArgumentNullException.ThrowIfNull(lobbySessionService);
        ArgumentNullException.ThrowIfNull(startTournament);
        ArgumentNullException.ThrowIfNull(goHome);

        var lobby = lobbySessionService.RequireCurrentLobby();
        var snapshot = remoteSnapshot ?? lobbySessionService.CurrentRemoteSnapshot;

        IsHost = lobbySessionService.IsHost;
        HostName = lobby.Host.Username;
        JoinCode = lobby.JoinCode;
        SessionModeLabel = lobbySessionService.SessionMode.ToString();
        StatusMessage = statusMessage ?? "Invite a spectator with the join code or start the seeded tournament immediately.";
        Teams = snapshot is null
            ? lobby.Teams
                .Select(
                    (team, index) => new TeamSummaryViewModel(
                        index + 1,
                        team.Name,
                        string.Join(" | ", team.Players.Select(player => $"{player.Profile.Username} ({player.Role})"))))
                .ToArray()
            : snapshot.Teams
                .Select(
                    (team, index) => new TeamSummaryViewModel(
                        index + 1,
                        team.TeamName,
                        string.Join(" | ", team.Players.Select(player => $"{player.Username} ({player.Role})"))))
                .ToArray();
        Spectators = snapshot is null
            ? lobby.Spectators
                .OrderBy(profile => profile.Username, StringComparer.Ordinal)
                .Select(profile => new SpectatorSummaryViewModel(profile.Username))
                .ToArray()
            : snapshot.Participants
                .Where(participant => participant.Role == SessionParticipantRole.Spectator && participant.IsConnected)
                .OrderBy(participant => participant.Username, StringComparer.Ordinal)
                .Select(participant => new SpectatorSummaryViewModel(participant.Username))
                .ToArray();

        CanStartTournament = lobby.CanStartTournament && IsHost;
        BackCommand = new RelayCommand(goHome);
        StartTournamentCommand = new RelayCommand(startTournament);
    }

    public IRelayCommand BackCommand { get; }

    public bool CanStartTournament { get; }

    public string HostName { get; }

    public bool IsHost { get; }

    public string JoinCode { get; }

    public string SessionModeLabel { get; }

    public IReadOnlyList<SpectatorSummaryViewModel> Spectators { get; }

    public IRelayCommand StartTournamentCommand { get; }

    public string StatusMessage { get; }

    public IReadOnlyList<TeamSummaryViewModel> Teams { get; }
}