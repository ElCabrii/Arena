namespace Arena.App.ViewModels;

public sealed class PodiumEntryViewModel : ViewModelBase
{
    public PodiumEntryViewModel(int rank, string name, string detail)
    {
        Rank = rank;
        Name = name;
        Detail = detail;
    }

    public string Detail { get; }

    public string Name { get; }

    public int Rank { get; }
}