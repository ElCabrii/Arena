namespace Arena.App.ViewModels;

public sealed class LeaderboardEntryViewModel : ViewModelBase
{
    public LeaderboardEntryViewModel(int rank, string username, int balance)
    {
        Rank = rank;
        Username = username;
        Balance = balance;
    }

    public int Balance { get; }

    public int Rank { get; }

    public string Username { get; }
}