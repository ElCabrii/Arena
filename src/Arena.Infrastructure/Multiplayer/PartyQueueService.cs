using System.Globalization;
using Arena.Core.Players;

namespace Arena.Infrastructure.Multiplayer;

/// <summary>
/// Represents one queued two-player team ready for matchmaking.
/// </summary>
public sealed class QueuedTeamTicket
{
    /// <summary>
    /// Creates a new queued team ticket.
    /// </summary>
    public QueuedTeamTicket(Guid ticketId, string? partyCode, DateTimeOffset queuedAtUtc, IReadOnlyList<QueuedTeamPlayer> players)
    {
        if (ticketId == Guid.Empty)
        {
            throw new ArgumentException("Ticket id must be a non-empty GUID.", nameof(ticketId));
        }

        if (partyCode is not null)
        {
            var trimmedCode = partyCode.Trim();
            if (trimmedCode.Length != PartyQueueService.PartyCodeLength || !trimmedCode.All(char.IsDigit))
            {
                throw new ArgumentException("Party code must be a six-digit numeric value.", nameof(partyCode));
            }

            PartyCode = trimmedCode;
        }

        ArgumentNullException.ThrowIfNull(players);

        if (players.Count != 2)
        {
            throw new ArgumentException("Queued teams must contain exactly two players.", nameof(players));
        }

        if (players.Select(player => player.ParticipantId).Distinct().Count() != 2)
        {
            throw new ArgumentException("Queued teams cannot contain duplicate participants.", nameof(players));
        }

        if (players.Count(player => player.Role == RoleType.Melee) != 1 ||
            players.Count(player => player.Role == RoleType.Ranged) != 1)
        {
            throw new ArgumentException("Queued teams must contain exactly one melee and one ranged role assignment.", nameof(players));
        }

        TicketId = ticketId;
        QueuedAtUtc = queuedAtUtc;
        Players = players.ToArray();
    }

    /// <summary>
    /// Gets the unique queued team ticket id.
    /// </summary>
    public Guid TicketId { get; }

    /// <summary>
    /// Gets the originating party code when the team came from party queueing.
    /// </summary>
    public string? PartyCode { get; }

    /// <summary>
    /// Gets when the team was queued.
    /// </summary>
    public DateTimeOffset QueuedAtUtc { get; }

    /// <summary>
    /// Gets the two role assignments for the queued team.
    /// </summary>
    public IReadOnlyList<QueuedTeamPlayer> Players { get; }
}

/// <summary>
/// Represents one participant role assignment in a queued team.
/// </summary>
public sealed record QueuedTeamPlayer(Guid ParticipantId, RoleType Role);

/// <summary>
/// Handles pre-match party lifecycle and queueing rules for solo and duo players.
/// </summary>
public sealed class PartyQueueService
{
    /// <summary>
    /// Gets the fixed party code length.
    /// </summary>
    public const int PartyCodeLength = 6;

    private const int MaxPartyCodeGenerationAttempts = 10000;

    private readonly object gate = new();
    private readonly Dictionary<string, PartyState> partiesByCode = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, string> partyCodeByParticipant = [];
    private readonly LinkedList<QueuedTeamTicket> readyTeamQueue = [];
    private readonly Dictionary<Guid, LinkedListNode<QueuedTeamTicket>> readyTeamNodes = [];
    private readonly Dictionary<string, Guid> queuedPartyTicketIds = new(StringComparer.Ordinal);
    private readonly LinkedList<Guid> soloQueue = [];
    private readonly Dictionary<Guid, LinkedListNode<Guid>> soloQueueNodes = [];
    private readonly Dictionary<Guid, Guid> ticketIdByParticipant = [];
    private readonly Random random;
    private readonly TimeProvider timeProvider;

    /// <summary>
    /// Creates a new party and queue service.
    /// </summary>
    public PartyQueueService(TimeProvider? timeProvider = null, Random? random = null)
    {
        this.timeProvider = timeProvider ?? TimeProvider.System;
        this.random = random ?? new Random();
    }

    /// <summary>
    /// Gets the number of queued solo participants waiting to be paired.
    /// </summary>
    public int PendingSoloCount
    {
        get
        {
            lock (gate)
            {
                return soloQueue.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of ready queued team tickets waiting for dequeue.
    /// </summary>
    public int ReadyTeamCount
    {
        get
        {
            lock (gate)
            {
                return readyTeamQueue.Count;
            }
        }
    }

    /// <summary>
    /// Creates a new party for one leader participant.
    /// </summary>
    public string CreateParty(Guid leaderParticipantId)
    {
        EnsureParticipantId(leaderParticipantId, nameof(leaderParticipantId));

        lock (gate)
        {
            EnsureParticipantNotAlreadyInPartyLocked(leaderParticipantId);
            EnsureParticipantNotQueuedLocked(leaderParticipantId);

            var partyCode = GeneratePartyCodeLocked();
            partiesByCode.Add(partyCode, new PartyState(partyCode, leaderParticipantId));
            partyCodeByParticipant.Add(leaderParticipantId, partyCode);

            return partyCode;
        }
    }

    /// <summary>
    /// Removes a participant from all party and queue state.
    /// </summary>
    public void ClearParticipant(Guid participantId)
    {
        EnsureParticipantId(participantId, nameof(participantId));

        lock (gate)
        {
            RemoveFromSoloQueueLocked(participantId);
            RemoveReadyTicketByParticipantLocked(participantId);

            if (!partyCodeByParticipant.ContainsKey(participantId))
            {
                return;
            }

            LeavePartyLocked(participantId);
        }
    }

    /// <summary>
    /// Gets the current party code for one participant when available.
    /// </summary>
    public string? GetPartyCode(Guid participantId)
    {
        EnsureParticipantId(participantId, nameof(participantId));

        lock (gate)
        {
            return partyCodeByParticipant.TryGetValue(participantId, out var partyCode)
                ? partyCode
                : null;
        }
    }

    /// <summary>
    /// Gets the participants currently in a party.
    /// </summary>
    public IReadOnlyList<Guid> GetPartyMembers(string partyCode)
    {
        lock (gate)
        {
            var normalizedCode = NormalizePartyCode(partyCode);
            if (!partiesByCode.TryGetValue(normalizedCode, out var party))
            {
                throw new InvalidOperationException("The selected party code was not found.");
            }

            return party.MemberIds.ToArray();
        }
    }

    /// <summary>
    /// Gets whether a participant is currently in a party.
    /// </summary>
    public bool IsInParty(Guid participantId)
    {
        EnsureParticipantId(participantId, nameof(participantId));

        lock (gate)
        {
            return partyCodeByParticipant.ContainsKey(participantId);
        }
    }

    /// <summary>
    /// Joins an existing party using a numeric party code.
    /// </summary>
    public void JoinParty(Guid participantId, string partyCode)
    {
        EnsureParticipantId(participantId, nameof(participantId));

        lock (gate)
        {
            var normalizedCode = NormalizePartyCode(partyCode);

            EnsureParticipantNotAlreadyInPartyLocked(participantId);
            EnsureParticipantNotQueuedLocked(participantId);

            if (!partiesByCode.TryGetValue(normalizedCode, out var party))
            {
                throw new InvalidOperationException("The selected party code was not found.");
            }

            if (party.MemberIds.Count >= 2)
            {
                throw new InvalidOperationException("The selected party already has two participants.");
            }

            if (party.IsQueued)
            {
                throw new InvalidOperationException("Participants cannot join a party that is already queued.");
            }

            party.MemberIds.Add(participantId);
            partyCodeByParticipant.Add(participantId, party.Code);
        }
    }

    /// <summary>
    /// Leaves a party. If the leader leaves, the party is disbanded immediately.
    /// </summary>
    public bool LeaveParty(Guid participantId)
    {
        EnsureParticipantId(participantId, nameof(participantId));

        lock (gate)
        {
            return LeavePartyLocked(participantId);
        }
    }

    /// <summary>
    /// Queues one participant for FIFO solo pairing.
    /// </summary>
    public void QueueSolo(Guid participantId)
    {
        EnsureParticipantId(participantId, nameof(participantId));

        lock (gate)
        {
            EnsureParticipantNotAlreadyInPartyLocked(participantId);
            EnsureParticipantNotQueuedLocked(participantId);

            soloQueueNodes.Add(participantId, soloQueue.AddLast(participantId));
            PromoteSoloPairsLocked();
        }
    }

    /// <summary>
    /// Queues a party leader and partner as one duo team.
    /// </summary>
    public void QueueParty(Guid partyLeaderParticipantId)
    {
        EnsureParticipantId(partyLeaderParticipantId, nameof(partyLeaderParticipantId));

        lock (gate)
        {
            if (!partyCodeByParticipant.TryGetValue(partyLeaderParticipantId, out var partyCode) ||
                !partiesByCode.TryGetValue(partyCode, out var party))
            {
                throw new InvalidOperationException("The selected participant is not in an active party.");
            }

            if (party.LeaderParticipantId != partyLeaderParticipantId)
            {
                throw new InvalidOperationException("Only the party leader can queue the party.");
            }

            if (party.IsQueued)
            {
                throw new InvalidOperationException("The party is already queued.");
            }

            if (party.MemberIds.Count != 2)
            {
                throw new InvalidOperationException("A party must have exactly two participants before queueing.");
            }

            foreach (var participantId in party.MemberIds)
            {
                EnsureParticipantNotQueuedLocked(participantId);
            }

            var ticket = CreateTeamTicketLocked(party.Code, party.MemberIds[0], party.MemberIds[1]);
            EnqueueReadyTeamLocked(ticket);

            queuedPartyTicketIds[party.Code] = ticket.TicketId;
            party.IsQueued = true;
        }
    }

    /// <summary>
    /// Attempts to dequeue the next ready team ticket.
    /// </summary>
    public bool TryDequeueReadyTeam(out QueuedTeamTicket? queuedTeam)
    {
        lock (gate)
        {
            if (readyTeamQueue.First is null)
            {
                queuedTeam = null;
                return false;
            }

            var node = readyTeamQueue.First;
            readyTeamQueue.RemoveFirst();
            readyTeamNodes.Remove(node.Value.TicketId);

            foreach (var player in node.Value.Players)
            {
                ticketIdByParticipant.Remove(player.ParticipantId);
            }

            if (node.Value.PartyCode is not null)
            {
                queuedPartyTicketIds.Remove(node.Value.PartyCode);

                if (partiesByCode.TryGetValue(node.Value.PartyCode, out var party))
                {
                    party.IsQueued = false;
                }
            }

            queuedTeam = node.Value;
            return true;
        }
    }

    private static void EnsureParticipantId(Guid participantId, string parameterName)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException("Participant id must be a non-empty GUID.", parameterName);
        }
    }

    private static string NormalizePartyCode(string partyCode)
    {
        if (string.IsNullOrWhiteSpace(partyCode))
        {
            throw new ArgumentException("Party code is required.", nameof(partyCode));
        }

        var normalizedCode = partyCode.Trim();
        if (normalizedCode.Length != PartyCodeLength || !normalizedCode.All(char.IsDigit))
        {
            throw new ArgumentException("Party code must be a six-digit numeric value.", nameof(partyCode));
        }

        return normalizedCode;
    }

    private QueuedTeamTicket CreateTeamTicketLocked(string? partyCode, Guid participantA, Guid participantB)
    {
        var assignMeleeToParticipantA = random.Next(0, 2) == 0;
        var players = assignMeleeToParticipantA
            ? new[]
            {
                new QueuedTeamPlayer(participantA, RoleType.Melee),
                new QueuedTeamPlayer(participantB, RoleType.Ranged)
            }
            : new[]
            {
                new QueuedTeamPlayer(participantA, RoleType.Ranged),
                new QueuedTeamPlayer(participantB, RoleType.Melee)
            };

        return new QueuedTeamTicket(Guid.NewGuid(), partyCode, timeProvider.GetUtcNow(), players);
    }

    private bool LeavePartyLocked(Guid participantId)
    {
        if (!partyCodeByParticipant.TryGetValue(participantId, out var partyCode) ||
            !partiesByCode.TryGetValue(partyCode, out var party))
        {
            return false;
        }

        if (party.LeaderParticipantId == participantId)
        {
            DisbandPartyLocked(party);
            return true;
        }

        party.MemberIds.Remove(participantId);
        partyCodeByParticipant.Remove(participantId);

        if (party.IsQueued)
        {
            RemoveQueuedPartyTicketLocked(party.Code);
            party.IsQueued = false;
        }

        return false;
    }

    private void DisbandPartyLocked(PartyState party)
    {
        if (party.IsQueued)
        {
            RemoveQueuedPartyTicketLocked(party.Code);
            party.IsQueued = false;
        }

        foreach (var memberId in party.MemberIds)
        {
            partyCodeByParticipant.Remove(memberId);
        }

        partiesByCode.Remove(party.Code);
    }

    private void EnqueueReadyTeamLocked(QueuedTeamTicket ticket)
    {
        var node = readyTeamQueue.AddLast(ticket);
        readyTeamNodes.Add(ticket.TicketId, node);

        foreach (var player in ticket.Players)
        {
            ticketIdByParticipant[player.ParticipantId] = ticket.TicketId;
        }
    }

    private void EnsureParticipantNotAlreadyInPartyLocked(Guid participantId)
    {
        if (partyCodeByParticipant.ContainsKey(participantId))
        {
            throw new InvalidOperationException("The participant is already in a party.");
        }
    }

    private void EnsureParticipantNotQueuedLocked(Guid participantId)
    {
        if (soloQueueNodes.ContainsKey(participantId) || ticketIdByParticipant.ContainsKey(participantId))
        {
            throw new InvalidOperationException("The participant is already queued.");
        }
    }

    private string GeneratePartyCodeLocked()
    {
        for (var attempt = 0; attempt < MaxPartyCodeGenerationAttempts; attempt++)
        {
            var partyCode = random.Next(0, 1_000_000).ToString($"D{PartyCodeLength}", CultureInfo.InvariantCulture);
            if (!partiesByCode.ContainsKey(partyCode))
            {
                return partyCode;
            }
        }

        throw new InvalidOperationException("Unable to generate a unique numeric party code.");
    }

    private void PromoteSoloPairsLocked()
    {
        while (soloQueue.Count >= 2)
        {
            var participantA = soloQueue.First!.Value;
            soloQueue.RemoveFirst();
            soloQueueNodes.Remove(participantA);

            var participantB = soloQueue.First!.Value;
            soloQueue.RemoveFirst();
            soloQueueNodes.Remove(participantB);

            var ticket = CreateTeamTicketLocked(null, participantA, participantB);
            EnqueueReadyTeamLocked(ticket);
        }
    }

    private void RemoveFromSoloQueueLocked(Guid participantId)
    {
        if (!soloQueueNodes.TryGetValue(participantId, out var node))
        {
            return;
        }

        soloQueue.Remove(node);
        soloQueueNodes.Remove(participantId);
    }

    private void RemoveQueuedPartyTicketLocked(string partyCode)
    {
        if (!queuedPartyTicketIds.TryGetValue(partyCode, out var ticketId) ||
            !readyTeamNodes.TryGetValue(ticketId, out var node))
        {
            queuedPartyTicketIds.Remove(partyCode);
            return;
        }

        foreach (var player in node.Value.Players)
        {
            ticketIdByParticipant.Remove(player.ParticipantId);
        }

        readyTeamQueue.Remove(node);
        readyTeamNodes.Remove(ticketId);
        queuedPartyTicketIds.Remove(partyCode);
    }

    private void RemoveReadyTicketByParticipantLocked(Guid participantId)
    {
        if (!ticketIdByParticipant.TryGetValue(participantId, out var ticketId) ||
            !readyTeamNodes.TryGetValue(ticketId, out var node))
        {
            return;
        }

        if (node.Value.PartyCode is not null)
        {
            queuedPartyTicketIds.Remove(node.Value.PartyCode);

            if (partiesByCode.TryGetValue(node.Value.PartyCode, out var party))
            {
                party.IsQueued = false;
            }
        }

        foreach (var player in node.Value.Players)
        {
            ticketIdByParticipant.Remove(player.ParticipantId);
        }

        readyTeamQueue.Remove(node);
        readyTeamNodes.Remove(ticketId);
    }

    private sealed class PartyState
    {
        public PartyState(string code, Guid leaderParticipantId)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("Party code is required.", nameof(code));
            }

            if (leaderParticipantId == Guid.Empty)
            {
                throw new ArgumentException("Leader participant id must be a non-empty GUID.", nameof(leaderParticipantId));
            }

            Code = code;
            LeaderParticipantId = leaderParticipantId;
            MemberIds = [leaderParticipantId];
        }

        public string Code { get; }

        public bool IsQueued { get; set; }

        public Guid LeaderParticipantId { get; }

        public List<Guid> MemberIds { get; }
    }
}