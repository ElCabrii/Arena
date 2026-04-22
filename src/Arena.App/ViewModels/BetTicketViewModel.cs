namespace Arena.App.ViewModels;

public sealed class BetTicketViewModel : ViewModelBase
{
    public BetTicketViewModel(string spectatorName, string predictedWinnerName, int amount)
    {
        SpectatorName = spectatorName;
        PredictedWinnerName = predictedWinnerName;
        Amount = amount;
    }

    public int Amount { get; }

    public string PredictedWinnerName { get; }

    public string SpectatorName { get; }
}