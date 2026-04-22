namespace Arena.App.ViewModels;

public sealed class SpectatorChoiceViewModel : ViewModelBase
{
    public SpectatorChoiceViewModel(Guid spectatorId, string username, int balance)
    {
        SpectatorId = spectatorId;
        Username = username;
        Balance = balance;
        DisplayLabel = $"{username} ({balance})";
    }

    public int Balance { get; }

    public string DisplayLabel { get; }

    public Guid SpectatorId { get; }

    public string Username { get; }
}