using System.Numerics;
using Arena.Core.Players;

namespace Arena.Combat;

/// <summary>
/// Describes one combat round request emitted by the Avalonia shell.
/// </summary>
public sealed class CombatMatchRequest
{
    /// <summary>
    /// Creates a new combat match request using the local Phase 3 control layout.
    /// </summary>
    public CombatMatchRequest(string matchId, CombatTeamDefinition teamA, CombatTeamDefinition teamB, TimeSpan roundDuration)
        : this(matchId, teamA, teamB, roundDuration, CombatControlAssignments.LocalDemo)
    {
    }

    /// <summary>
    /// Creates a new combat match request.
    /// </summary>
    public CombatMatchRequest(
        string matchId,
        CombatTeamDefinition teamA,
        CombatTeamDefinition teamB,
        TimeSpan roundDuration,
        CombatControlAssignments controlAssignments)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        ArgumentNullException.ThrowIfNull(teamA);
        ArgumentNullException.ThrowIfNull(teamB);
        ArgumentNullException.ThrowIfNull(controlAssignments);

        if (teamA.TeamId == teamB.TeamId)
        {
            throw new ArgumentException("Combat teams must be different.", nameof(teamB));
        }

        if (roundDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(roundDuration), "Round duration must be greater than zero.");
        }

        MatchId = matchId.Trim();
        TeamA = teamA;
        TeamB = teamB;
        RoundDuration = roundDuration;
        ControlAssignments = controlAssignments;
    }

    /// <summary>
    /// Gets the bracket match id associated with the combat round.
    /// </summary>
    public string MatchId { get; }

    /// <summary>
    /// Gets the left-side team definition.
    /// </summary>
    public CombatTeamDefinition TeamA { get; }

    /// <summary>
    /// Gets the right-side team definition.
    /// </summary>
    public CombatTeamDefinition TeamB { get; }

    /// <summary>
    /// Gets the time limit for the round.
    /// </summary>
    public TimeSpan RoundDuration { get; }

    /// <summary>
    /// Gets which fighters should accept player input instead of AI control.
    /// </summary>
    public CombatControlAssignments ControlAssignments { get; }
}

/// <summary>
/// Describes which fighter slots should consume player input during a round.
/// </summary>
public sealed record CombatControlAssignments(
    bool TeamAMeleeIsPlayerControlled,
    bool TeamARangedIsPlayerControlled,
    bool TeamBMeleeIsPlayerControlled,
    bool TeamBRangedIsPlayerControlled)
{
    /// <summary>
    /// Gets the existing local control layout used by the desktop combat window.
    /// </summary>
    public static CombatControlAssignments LocalDemo { get; } = new(true, true, false, false);

    /// <summary>
    /// Gets a control layout where all four fighter slots accept player input.
    /// </summary>
    public static CombatControlAssignments AllPlayers { get; } = new(true, true, true, true);
}

/// <summary>
/// Defines one team entering a combat round.
/// </summary>
public sealed class CombatTeamDefinition
{
    /// <summary>
    /// Creates a new combat team definition.
    /// </summary>
    public CombatTeamDefinition(Guid teamId, string teamName, IEnumerable<CombatFighterDefinition> fighters)
    {
        if (teamId == Guid.Empty)
        {
            throw new ArgumentException("Team id must be a non-empty GUID.", nameof(teamId));
        }

        if (string.IsNullOrWhiteSpace(teamName))
        {
            throw new ArgumentException("Team name is required.", nameof(teamName));
        }

        ArgumentNullException.ThrowIfNull(fighters);

        var fighterList = fighters.ToArray();
        if (fighterList.Length != 2)
        {
            throw new ArgumentException("Combat teams must contain exactly two fighters.", nameof(fighters));
        }

        if (fighterList.Select(fighter => fighter.PlayerId).Distinct().Count() != 2)
        {
            throw new ArgumentException("Combat teams cannot contain duplicate fighters.", nameof(fighters));
        }

        if (fighterList.Count(fighter => fighter.Role == RoleType.Melee) != 1 ||
            fighterList.Count(fighter => fighter.Role == RoleType.Ranged) != 1)
        {
            throw new ArgumentException("Combat teams must contain exactly one melee and one ranged fighter.", nameof(fighters));
        }

        TeamId = teamId;
        TeamName = teamName.Trim();
        Fighters = fighterList;
    }

    /// <summary>
    /// Gets the unique team id.
    /// </summary>
    public Guid TeamId { get; }

    /// <summary>
    /// Gets the display name shown in the combat overlay.
    /// </summary>
    public string TeamName { get; }

    /// <summary>
    /// Gets the fighters assigned to the team.
    /// </summary>
    public IReadOnlyList<CombatFighterDefinition> Fighters { get; }
}

/// <summary>
/// Defines one fighter entering a combat round.
/// </summary>
public sealed class CombatFighterDefinition
{
    /// <summary>
    /// Creates a new combat fighter definition.
    /// </summary>
    public CombatFighterDefinition(
        Guid playerId,
        string displayName,
        RoleType role,
        string abilityId,
        IEnumerable<StatBuffType> buffs)
    {
        if (playerId == Guid.Empty)
        {
            throw new ArgumentException("Player id must be a non-empty GUID.", nameof(playerId));
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("Display name is required.", nameof(displayName));
        }

        if (string.IsNullOrWhiteSpace(abilityId))
        {
            throw new ArgumentException("Ability id is required.", nameof(abilityId));
        }

        ArgumentNullException.ThrowIfNull(buffs);

        PlayerId = playerId;
        DisplayName = displayName.Trim();
        Role = role;
        AbilityId = abilityId.Trim();
        Buffs = buffs.ToArray();
    }

    /// <summary>
    /// Gets the unique player id.
    /// </summary>
    public Guid PlayerId { get; }

    /// <summary>
    /// Gets the player name shown in the combat overlay.
    /// </summary>
    public string DisplayName { get; }

    /// <summary>
    /// Gets the fixed role used to select the fighter archetype.
    /// </summary>
    public RoleType Role { get; }

    /// <summary>
    /// Gets the currently equipped tournament ability id.
    /// </summary>
    public string AbilityId { get; }

    /// <summary>
    /// Gets the persistent tournament buffs active for the fighter.
    /// </summary>
    public IReadOnlyList<StatBuffType> Buffs { get; }
}

/// <summary>
/// Supplies per-frame movement input for the player-controlled team.
/// </summary>
public sealed class CombatInputFrame
{
    /// <summary>
    /// Creates a new movement input frame using the original Team A-only control layout.
    /// </summary>
    public CombatInputFrame(Vector2 teamAMeleeMovement, Vector2 teamARangedMovement)
        : this(teamAMeleeMovement, teamARangedMovement, Vector2.Zero, Vector2.Zero)
    {
    }

    /// <summary>
    /// Creates a new movement input frame.
    /// </summary>
    public CombatInputFrame(
        Vector2 teamAMeleeMovement,
        Vector2 teamARangedMovement,
        Vector2 teamBMeleeMovement,
        Vector2 teamBRangedMovement)
    {
        TeamAMeleeMovement = teamAMeleeMovement;
        TeamARangedMovement = teamARangedMovement;
        TeamBMeleeMovement = teamBMeleeMovement;
        TeamBRangedMovement = teamBRangedMovement;
    }

    /// <summary>
    /// Gets a zero-input frame.
    /// </summary>
    public static CombatInputFrame None { get; } = new(Vector2.Zero, Vector2.Zero);

    /// <summary>
    /// Gets the movement vector for the player-controlled melee fighter.
    /// </summary>
    public Vector2 TeamAMeleeMovement { get; }

    /// <summary>
    /// Gets the movement vector for the player-controlled ranged fighter.
    /// </summary>
    public Vector2 TeamARangedMovement { get; }

    /// <summary>
    /// Gets the movement vector for the Team B melee fighter when that slot is player-controlled.
    /// </summary>
    public Vector2 TeamBMeleeMovement { get; }

    /// <summary>
    /// Gets the movement vector for the Team B ranged fighter when that slot is player-controlled.
    /// </summary>
    public Vector2 TeamBRangedMovement { get; }
}

/// <summary>
/// Represents the public combat HUD state for one round.
/// </summary>
public sealed record CombatMatchSnapshot(
    string MatchId,
    TimeSpan Elapsed,
    TimeSpan Remaining,
    CombatTeamSnapshot TeamA,
    CombatTeamSnapshot TeamB,
    string StatusText,
    bool IsCompleted);

/// <summary>
/// Represents one team within a combat HUD snapshot.
/// </summary>
public sealed record CombatTeamSnapshot(
    Guid TeamId,
    string TeamName,
    IReadOnlyList<CombatFighterSnapshot> Fighters,
    float TotalHealth,
    bool HasLivingFighters);

/// <summary>
/// Represents one fighter within a combat HUD snapshot.
/// </summary>
public sealed record CombatFighterSnapshot(
    Guid PlayerId,
    string DisplayName,
    RoleType Role,
    string AbilityId,
    Vector2 Position,
    float CurrentHealth,
    float MaxHealth,
    bool IsAlive,
    bool IsPlayerControlled);

/// <summary>
/// Describes how a combat round was decided.
/// </summary>
public enum CombatVictoryReason
{
    Elimination = 0,
    Timeout = 1
}

/// <summary>
/// Represents the authoritative outcome of a combat round.
/// </summary>
public sealed class CombatRoundResult
{
    /// <summary>
    /// Creates a new combat round result.
    /// </summary>
    public CombatRoundResult(
        string matchId,
        Guid winnerTeamId,
        Guid loserTeamId,
        CombatVictoryReason victoryReason,
        TimeSpan duration)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            throw new ArgumentException("Match id is required.", nameof(matchId));
        }

        if (winnerTeamId == Guid.Empty)
        {
            throw new ArgumentException("Winner team id must be a non-empty GUID.", nameof(winnerTeamId));
        }

        if (loserTeamId == Guid.Empty)
        {
            throw new ArgumentException("Loser team id must be a non-empty GUID.", nameof(loserTeamId));
        }

        if (winnerTeamId == loserTeamId)
        {
            throw new ArgumentException("Winner and loser must be different teams.");
        }

        if (duration < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), "Duration cannot be negative.");
        }

        MatchId = matchId.Trim();
        WinnerTeamId = winnerTeamId;
        LoserTeamId = loserTeamId;
        VictoryReason = victoryReason;
        Duration = duration;
    }

    /// <summary>
    /// Gets the bracket match id associated with the combat round.
    /// </summary>
    public string MatchId { get; }

    /// <summary>
    /// Gets the winning team id.
    /// </summary>
    public Guid WinnerTeamId { get; }

    /// <summary>
    /// Gets the losing team id.
    /// </summary>
    public Guid LoserTeamId { get; }

    /// <summary>
    /// Gets how the round winner was decided.
    /// </summary>
    public CombatVictoryReason VictoryReason { get; }

    /// <summary>
    /// Gets the elapsed combat duration.
    /// </summary>
    public TimeSpan Duration { get; }
}