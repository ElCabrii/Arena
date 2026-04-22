using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Arena.App.ViewModels;

public sealed partial class HomeViewModel : ViewModelBase
{
    private readonly Action createHostSession;
    private readonly Action exitApplication;
    private readonly Action openHistory;
    private readonly Action openJoinLobby;

    public HomeViewModel(
        string username,
        string? statusMessage,
        Action<string> createHostSession,
        Action<string> openJoinLobby,
        Action openHistory,
        Action exitApplication)
    {
        ArgumentNullException.ThrowIfNull(createHostSession);
        ArgumentNullException.ThrowIfNull(openJoinLobby);
        ArgumentNullException.ThrowIfNull(openHistory);
        ArgumentNullException.ThrowIfNull(exitApplication);

        Username = username;
        StatusMessage = statusMessage ?? "Run the Phase 2 tournament flow locally with in-memory lobbies, betting, and evolution.";
        this.createHostSession = () => createHostSession(Username);
        this.openJoinLobby = () => openJoinLobby(Username);
        this.openHistory = openHistory;
        this.exitApplication = exitApplication;

        NewGameCommand = new RelayCommand(StartNewGame);
        JoinGameCommand = new RelayCommand(OpenJoinLobby);
        ViewHistoryCommand = new RelayCommand(OpenHistory);
        ExitCommand = new RelayCommand(ExitApplication);
    }

    public string Heading => "ARENA";

    public string Description => "Host a seeded eight-team tournament, inspect the bracket, place pooled bets, apply evolution choices, and reach a final podium without leaving the desktop shell.";

    [ObservableProperty]
    private string statusMessage;

    [ObservableProperty]
    private string username;

    public IRelayCommand ExitCommand { get; }

    public IRelayCommand JoinGameCommand { get; }

    public IRelayCommand NewGameCommand { get; }

    public IRelayCommand ViewHistoryCommand { get; }

    private void ExitApplication()
    {
        exitApplication();
    }

    private void OpenHistory()
    {
        openHistory();
    }

    private void OpenJoinLobby()
    {
        if (string.IsNullOrWhiteSpace(Username))
        {
            StatusMessage = "Enter a username before joining a local lobby.";
            return;
        }

        openJoinLobby();
    }

    private void StartNewGame()
    {
        if (string.IsNullOrWhiteSpace(Username))
        {
            StatusMessage = "Enter a username before creating a host session.";
            return;
        }

        createHostSession();
    }
}