namespace Arena.App.ViewModels;

public sealed class TeamChoiceViewModel : ViewModelBase
{
    public TeamChoiceViewModel(Guid teamId, string teamName)
    {
        TeamId = teamId;
        TeamName = teamName;
    }

    public Guid TeamId { get; }

    public string TeamName { get; }
}