namespace Arena.Core.Tournaments;

/// <summary>
/// Describes whether a bracket match is waiting for teams, ready to play, or already complete.
/// </summary>
public enum BracketMatchState
{
    WaitingForParticipants = 0,
    Ready = 1,
    Completed = 2
}