using System.Numerics;
using Arena.Core.Players;

namespace Arena.Combat;

/// <summary>
/// Simulates one 2v2 combat round and exposes snapshot updates for UI consumers.
/// </summary>
public sealed class CombatMatchSimulator
{
    private const float ArenaWidth = 1160f;
    private const float ArenaHeight = 620f;
    private const float FighterRadius = 20f;
    private const float ProjectileRadius = 7f;

    private readonly List<CombatFighterState> fighters;
    private readonly List<CombatProjectileState> projectiles = [];
    private readonly CombatMatchRequest request;
    private TimeSpan elapsed;

    /// <summary>
    /// Creates a new combat simulator for a single bracket round.
    /// </summary>
    public CombatMatchSimulator(CombatMatchRequest request)
    {
        this.request = request ?? throw new ArgumentNullException(nameof(request));
        fighters = CreateInitialFighters(request);
    }

    /// <summary>
    /// Gets the current public snapshot for the round.
    /// </summary>
    public CombatMatchSnapshot Snapshot => CreateSnapshot();

    /// <summary>
    /// Gets the result once the round has been completed.
    /// </summary>
    public CombatRoundResult? Result { get; private set; }

    internal IReadOnlyList<CombatFighterState> Fighters => fighters;

    internal IReadOnlyList<CombatProjectileState> Projectiles => projectiles;

    /// <summary>
    /// Advances the combat simulation by one frame.
    /// </summary>
    public void Step(TimeSpan deltaTime, CombatInputFrame? input = null)
    {
        if (Result is not null)
        {
            return;
        }

        if (deltaTime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Delta time must be greater than zero.");
        }

        input ??= CombatInputFrame.None;

        elapsed += deltaTime;
        var deltaSeconds = (float)deltaTime.TotalSeconds;

        UpdateMovement(deltaSeconds, input);
        UpdateAttacks(deltaSeconds);
        UpdateProjectiles(deltaSeconds);
        EvaluateCompletion();
    }

    /// <summary>
    /// Forces the round to resolve using the current health totals.
    /// </summary>
    public CombatRoundResult ForceComplete()
    {
        Result ??= CreateTimeoutResult();
        return Result;
    }

    private CombatMatchSnapshot CreateSnapshot()
    {
        var remaining = request.RoundDuration - elapsed;
        if (remaining < TimeSpan.Zero)
        {
            remaining = TimeSpan.Zero;
        }

        return new CombatMatchSnapshot(
            request.MatchId,
            elapsed > request.RoundDuration ? request.RoundDuration : elapsed,
            remaining,
            CreateTeamSnapshot(request.TeamA),
            CreateTeamSnapshot(request.TeamB),
            BuildStatusText(remaining),
            Result is not null);
    }

    private CombatTeamSnapshot CreateTeamSnapshot(CombatTeamDefinition team)
    {
        var teamFighters = fighters
            .Where(fighter => fighter.TeamId == team.TeamId)
            .OrderBy(fighter => fighter.Definition.Role)
            .Select(
                fighter => new CombatFighterSnapshot(
                    fighter.Definition.PlayerId,
                    fighter.Definition.DisplayName,
                    fighter.Definition.Role,
                    fighter.Definition.AbilityId,
                    fighter.Position,
                    fighter.CurrentHealth,
                    fighter.MaxHealth,
                    fighter.IsAlive,
                    fighter.IsPlayerControlled))
            .ToArray();

        return new CombatTeamSnapshot(
            team.TeamId,
            team.TeamName,
            teamFighters,
            teamFighters.Sum(fighter => fighter.CurrentHealth),
            teamFighters.Any(fighter => fighter.IsAlive));
    }

    private string BuildStatusText(TimeSpan remaining)
    {
        if (Result is not null)
        {
            var winnerName = Result.WinnerTeamId == request.TeamA.TeamId ? request.TeamA.TeamName : request.TeamB.TeamName;
            var outcome = Result.VictoryReason == CombatVictoryReason.Elimination ? "elimination" : "timeout";
            return $"{winnerName} won by {outcome}.";
        }

        if (remaining <= TimeSpan.FromSeconds(10))
        {
            return "Final seconds. Control spacing and survive the round.";
        }

        return "Combat live. Host-authoritative round in progress.";
    }

    private void UpdateMovement(float deltaSeconds, CombatInputFrame input)
    {
        foreach (var fighter in fighters)
        {
            if (!fighter.IsAlive)
            {
                continue;
            }

            var movement = fighter.IsPlayerControlled
                ? GetPlayerMovement(fighter, input)
                : GetAiMovement(fighter);

            fighter.Position += movement * fighter.MoveSpeed * deltaSeconds;
            fighter.Position = ClampToArena(fighter.Position);
            fighter.AttackCooldownRemaining = MathF.Max(0f, fighter.AttackCooldownRemaining - deltaSeconds);
        }
    }

    private void UpdateAttacks(float deltaSeconds)
    {
        _ = deltaSeconds;

        foreach (var fighter in fighters.Where(fighter => fighter.IsAlive))
        {
            if (fighter.AttackCooldownRemaining > 0f)
            {
                continue;
            }

            var target = FindNearestEnemy(fighter);
            if (target is null)
            {
                continue;
            }

            var toTarget = target.Position - fighter.Position;
            var distance = toTarget.Length();
            if (distance <= 0.001f)
            {
                distance = 0.001f;
            }

            var direction = toTarget / distance;
            if (fighter.Definition.Role == RoleType.Melee)
            {
                if (distance > fighter.AttackRange)
                {
                    continue;
                }

                fighter.Position = ClampToArena(fighter.Position + direction * 14f);
                ApplyDamage(target, fighter.DamagePerHit);
                fighter.AttackCooldownRemaining = fighter.AttackCooldownSeconds;
                continue;
            }

            if (distance > fighter.AttackRange)
            {
                continue;
            }

            projectiles.Add(
                new CombatProjectileState(
                    fighter.TeamId,
                    fighter.Position,
                    direction * fighter.ProjectileSpeed,
                    fighter.DamagePerHit,
                    ProjectileRadius));
            fighter.AttackCooldownRemaining = fighter.AttackCooldownSeconds;
        }
    }

    private void UpdateProjectiles(float deltaSeconds)
    {
        for (var index = projectiles.Count - 1; index >= 0; index--)
        {
            var projectile = projectiles[index];
            projectile.Position += projectile.Velocity * deltaSeconds;

            if (projectile.Position.X < 0 || projectile.Position.X > ArenaWidth ||
                projectile.Position.Y < 0 || projectile.Position.Y > ArenaHeight)
            {
                projectiles.RemoveAt(index);
                continue;
            }

            var target = fighters.FirstOrDefault(
                fighter => fighter.TeamId != projectile.TeamId &&
                           fighter.IsAlive &&
                           Vector2.Distance(fighter.Position, projectile.Position) <= FighterRadius + projectile.Radius);

            if (target is null)
            {
                continue;
            }

            ApplyDamage(target, projectile.Damage);
            projectiles.RemoveAt(index);
        }
    }

    private void EvaluateCompletion()
    {
        var teamAAlive = fighters.Any(fighter => fighter.TeamId == request.TeamA.TeamId && fighter.IsAlive);
        var teamBAlive = fighters.Any(fighter => fighter.TeamId == request.TeamB.TeamId && fighter.IsAlive);

        if (!teamAAlive || !teamBAlive)
        {
            var winner = teamAAlive ? request.TeamA : request.TeamB;
            var loser = teamAAlive ? request.TeamB : request.TeamA;
            Result = new CombatRoundResult(
                request.MatchId,
                winner.TeamId,
                loser.TeamId,
                CombatVictoryReason.Elimination,
                elapsed > request.RoundDuration ? request.RoundDuration : elapsed);
            return;
        }

        if (elapsed >= request.RoundDuration)
        {
            Result = CreateTimeoutResult();
        }
    }

    private CombatRoundResult CreateTimeoutResult()
    {
        var teamAScore = CreateScore(request.TeamA.TeamId);
        var teamBScore = CreateScore(request.TeamB.TeamId);
        var winner = CompareScores(teamAScore, teamBScore) >= 0 ? request.TeamA : request.TeamB;
        var loser = winner.TeamId == request.TeamA.TeamId ? request.TeamB : request.TeamA;

        return new CombatRoundResult(
            request.MatchId,
            winner.TeamId,
            loser.TeamId,
            CombatVictoryReason.Timeout,
            elapsed > request.RoundDuration ? request.RoundDuration : elapsed);
    }

    private CombatTeamScore CreateScore(Guid teamId)
    {
        var teamFighters = fighters.Where(fighter => fighter.TeamId == teamId).ToArray();
        return new CombatTeamScore(
            teamFighters.Count(fighter => fighter.IsAlive),
            teamFighters.Sum(fighter => fighter.CurrentHealth));
    }

    private static int CompareScores(CombatTeamScore left, CombatTeamScore right)
    {
        var livingComparison = left.LivingFighters.CompareTo(right.LivingFighters);
        if (livingComparison != 0)
        {
            return livingComparison;
        }

        return left.TotalHealth.CompareTo(right.TotalHealth);
    }

    private void ApplyDamage(CombatFighterState target, float damage)
    {
        target.CurrentHealth = MathF.Max(0f, target.CurrentHealth - damage);
    }

    private CombatFighterState? FindNearestEnemy(CombatFighterState fighter)
    {
        return fighters
            .Where(candidate => candidate.TeamId != fighter.TeamId && candidate.IsAlive)
            .OrderBy(candidate => Vector2.DistanceSquared(candidate.Position, fighter.Position))
            .FirstOrDefault();
    }

    private Vector2 GetPlayerMovement(CombatFighterState fighter, CombatInputFrame input)
    {
        var requestedMovement = fighter.TeamId == request.TeamA.TeamId
            ? fighter.Definition.Role == RoleType.Melee
                ? input.TeamAMeleeMovement
                : input.TeamARangedMovement
            : fighter.Definition.Role == RoleType.Melee
                ? input.TeamBMeleeMovement
                : input.TeamBRangedMovement;

        return NormalizeOrZero(requestedMovement);
    }

    private Vector2 GetAiMovement(CombatFighterState fighter)
    {
        var target = FindNearestEnemy(fighter);
        if (target is null)
        {
            return Vector2.Zero;
        }

        var toTarget = target.Position - fighter.Position;
        var distance = toTarget.Length();
        if (distance <= 0.001f)
        {
            return Vector2.Zero;
        }

        var direction = toTarget / distance;
        if (fighter.Definition.Role == RoleType.Melee)
        {
            return distance > fighter.AttackRange * 0.8f ? direction : Vector2.Zero;
        }

        if (distance < 190f)
        {
            return -direction;
        }

        if (distance > 280f)
        {
            return direction;
        }

        return Vector2.Zero;
    }

    private static Vector2 NormalizeOrZero(Vector2 vector)
    {
        return vector.LengthSquared() > 1f ? Vector2.Normalize(vector) : vector;
    }

    private static Vector2 ClampToArena(Vector2 position)
    {
        return new Vector2(
            Math.Clamp(position.X, FighterRadius, ArenaWidth - FighterRadius),
            Math.Clamp(position.Y, FighterRadius, ArenaHeight - FighterRadius));
    }

    private static List<CombatFighterState> CreateInitialFighters(CombatMatchRequest request)
    {
        var teamAFighters = request.TeamA.Fighters.OrderBy(fighter => fighter.Role).ToArray();
        var teamBFighters = request.TeamB.Fighters.OrderBy(fighter => fighter.Role).ToArray();
        var controls = request.ControlAssignments;

        return
        [
            CreateFighterState(request.TeamA, teamAFighters[0], new Vector2(180f, 220f), controls.TeamAMeleeIsPlayerControlled),
            CreateFighterState(request.TeamA, teamAFighters[1], new Vector2(180f, 400f), controls.TeamARangedIsPlayerControlled),
            CreateFighterState(request.TeamB, teamBFighters[0], new Vector2(980f, 220f), controls.TeamBMeleeIsPlayerControlled),
            CreateFighterState(request.TeamB, teamBFighters[1], new Vector2(980f, 400f), controls.TeamBRangedIsPlayerControlled)
        ];
    }

    private static CombatFighterState CreateFighterState(
        CombatTeamDefinition team,
        CombatFighterDefinition definition,
        Vector2 position,
        bool isPlayerControlled)
    {
        var stats = definition.Role == RoleType.Melee
            ? new CombatBaseStats(150f, 250f, 24f, 0.72f, 78f, 0f)
            : new CombatBaseStats(110f, 215f, 18f, 0.9f, 430f, 520f);

        var healthBonus = definition.Buffs.Count(buff => buff == StatBuffType.Health) * 18f;
        var speedBonus = definition.Buffs.Count(buff => buff == StatBuffType.MoveSpeed) * 22f;
        var damageBonus = definition.Buffs.Count(buff => buff == StatBuffType.DamageOutput) * 4.5f;
        var cooldownReduction = definition.Buffs.Count(buff => buff == StatBuffType.CooldownReduction) * 0.07f;

        var maxHealth = stats.MaxHealth + healthBonus;
        var cooldown = MathF.Max(0.35f, stats.AttackCooldownSeconds - cooldownReduction);

        return new CombatFighterState(
            definition,
            team.TeamId,
            position,
            isPlayerControlled,
            maxHealth,
            stats.MoveSpeed + speedBonus,
            stats.DamagePerHit + damageBonus,
            cooldown,
            stats.AttackRange,
            stats.ProjectileSpeed);
    }

    private readonly record struct CombatBaseStats(
        float MaxHealth,
        float MoveSpeed,
        float DamagePerHit,
        float AttackCooldownSeconds,
        float AttackRange,
        float ProjectileSpeed);

    private readonly record struct CombatTeamScore(int LivingFighters, float TotalHealth);
}

internal sealed class CombatFighterState
{
    public CombatFighterState(
        CombatFighterDefinition definition,
        Guid teamId,
        Vector2 position,
        bool isPlayerControlled,
        float maxHealth,
        float moveSpeed,
        float damagePerHit,
        float attackCooldownSeconds,
        float attackRange,
        float projectileSpeed)
    {
        Definition = definition;
        TeamId = teamId;
        Position = position;
        IsPlayerControlled = isPlayerControlled;
        MaxHealth = maxHealth;
        CurrentHealth = maxHealth;
        MoveSpeed = moveSpeed;
        DamagePerHit = damagePerHit;
        AttackCooldownSeconds = attackCooldownSeconds;
        AttackRange = attackRange;
        ProjectileSpeed = projectileSpeed;
    }

    public CombatFighterDefinition Definition { get; }

    public Guid TeamId { get; }

    public Vector2 Position { get; set; }

    public bool IsPlayerControlled { get; }

    public float MaxHealth { get; }

    public float CurrentHealth { get; set; }

    public float MoveSpeed { get; }

    public float DamagePerHit { get; }

    public float AttackCooldownSeconds { get; }

    public float AttackCooldownRemaining { get; set; }

    public float AttackRange { get; }

    public float ProjectileSpeed { get; }

    public bool IsAlive => CurrentHealth > 0.001f;
}

internal sealed class CombatProjectileState
{
    public CombatProjectileState(Guid teamId, Vector2 position, Vector2 velocity, float damage, float radius)
    {
        TeamId = teamId;
        Position = position;
        Velocity = velocity;
        Damage = damage;
        Radius = radius;
    }

    public Guid TeamId { get; }

    public Vector2 Position { get; set; }

    public Vector2 Velocity { get; }

    public float Damage { get; }

    public float Radius { get; }
}