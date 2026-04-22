namespace Arena.App.ViewModels;

public sealed class TeamSummaryViewModel : ViewModelBase
{
    public TeamSummaryViewModel(int seed, string teamName, string roster)
    {
        Seed = seed;
        TeamName = teamName;
        Roster = roster;
        SeedLabel = $"Seed {seed}";
    }

    public string Roster { get; }

    public int Seed { get; }

    public string SeedLabel { get; }

    public string TeamName { get; }
}