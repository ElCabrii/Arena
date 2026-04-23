using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Arena.App.Services;

namespace Arena.App.ViewModels;

public sealed partial class JoinLobbyViewModel : ViewModelBase
{
    private readonly Action goHome;
    private readonly Action joinLobby;

    public JoinLobbyViewModel(
        string username,
        string? activeJoinCode,
        Action<string, string, JoinRole, string, int, MultiplayerSessionMode> joinLobby,
        Action goHome,
        string? statusMessage = null)
    {
        ArgumentNullException.ThrowIfNull(joinLobby);
        ArgumentNullException.ThrowIfNull(goHome);

        Username = username;
        JoinCode = activeJoinCode ?? string.Empty;
        HostAddress = "127.0.0.1";
        HostPort = "18001";
        SelectedSessionMode = MultiplayerSessionMode.LocalMock;
        ActiveJoinCodeHint = activeJoinCode is null
            ? "No local lobby detected. Use In-Memory for same-process host testing or LiteNetLib for remote endpoint joins."
            : $"Current local demo join code: {activeJoinCode}";
        StatusMessage = statusMessage ?? "Join host-authoritative sessions using in-memory or LiteNetLib transport.";
        this.joinLobby = () => joinLobby(Username, JoinCode, SelectedRole, HostAddress, ParsePort(), SelectedSessionMode);
        this.goHome = goHome;

        Roles = Enum.GetValues<JoinRole>();
        SessionModes = Enum.GetValues<MultiplayerSessionMode>();
        JoinCommand = new RelayCommand(Join);
        BackCommand = new RelayCommand(GoHome);
    }

    public string ActiveJoinCodeHint { get; }

    public IRelayCommand BackCommand { get; }

    public IRelayCommand JoinCommand { get; }

    [ObservableProperty]
    private string hostAddress;

    [ObservableProperty]
    private string hostPort;

    [ObservableProperty]
    private string joinCode;

    public IReadOnlyList<JoinRole> Roles { get; }

    public IReadOnlyList<MultiplayerSessionMode> SessionModes { get; }

    [ObservableProperty]
    private JoinRole selectedRole = JoinRole.Spectator;

    [ObservableProperty]
    private MultiplayerSessionMode selectedSessionMode;

    [ObservableProperty]
    private string statusMessage;

    [ObservableProperty]
    private string username;

    private void GoHome()
    {
        goHome();
    }

    private void Join()
    {
        if (string.IsNullOrWhiteSpace(Username))
        {
            StatusMessage = "Enter a username before joining the local lobby.";
            return;
        }

        if (string.IsNullOrWhiteSpace(JoinCode))
        {
            StatusMessage = "Enter the four-digit join code for the target lobby.";
            return;
        }

        if (!int.TryParse(HostPort, out var hostPort) || hostPort <= 0 || hostPort > 65535)
        {
            StatusMessage = "Host port must be a value between 1 and 65535.";
            return;
        }

        joinLobby();
    }

    private int ParsePort()
    {
        return int.TryParse(HostPort, out var parsedPort) ? parsedPort : 18001;
    }
}