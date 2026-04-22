namespace Arena.Core.Tournaments;

/// <summary>
/// Tracks where a team stands in the tournament lifecycle.
/// </summary>
public enum TeamTournamentStatus
{
    Active = 0,
    Eliminated = 1,
    ThirdPlace = 2,
    RunnerUp = 3,
    Champion = 4
}