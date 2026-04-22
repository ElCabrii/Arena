namespace Arena.App.ViewModels;

public sealed class SpectatorSummaryViewModel : ViewModelBase
{
    public SpectatorSummaryViewModel(string username)
    {
        Username = username;
    }

    public string Username { get; }
}