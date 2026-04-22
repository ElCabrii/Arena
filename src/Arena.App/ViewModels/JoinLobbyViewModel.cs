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
        Action<string, string, JoinRole> joinLobby,
        Action goHome,
        string? statusMessage = null)
    {
        ArgumentNullException.ThrowIfNull(joinLobby);
        ArgumentNullException.ThrowIfNull(goHome);

        Username = username;
        JoinCode = activeJoinCode ?? string.Empty;
        ActiveJoinCodeHint = activeJoinCode is null
            ? "No host lobby is active in this local demo yet. Create one from Home first."
            : $"Current local demo join code: {activeJoinCode}";
        StatusMessage = statusMessage ?? "Spectator join is fully wired in Phase 2 mock mode.";
        this.joinLobby = () => joinLobby(Username, JoinCode, SelectedRole);
        this.goHome = goHome;

        Roles = Enum.GetValues<JoinRole>();
        JoinCommand = new RelayCommand(Join);
        BackCommand = new RelayCommand(GoHome);
    }

    public string ActiveJoinCodeHint { get; }

    public IRelayCommand BackCommand { get; }

    public IRelayCommand JoinCommand { get; }

    [ObservableProperty]
    private string joinCode;

    public IReadOnlyList<JoinRole> Roles { get; }

    [ObservableProperty]
    private JoinRole selectedRole = JoinRole.Spectator;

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
            StatusMessage = "Enter the four-digit join code for the active local lobby.";
            return;
        }

        joinLobby();
    }
}