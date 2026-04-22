using Arena.Core.Players;
using Arena.Infrastructure.Multiplayer;

namespace Arena.Tests;

public sealed class PartyQueueServiceTests
{
    [Fact]
    public void CreateParty_WhenCalled_ReturnsSixDigitNumericCode()
    {
        var service = new PartyQueueService();

        var partyCode = service.CreateParty(Guid.NewGuid());

        Assert.Matches("^\\d{6}$", partyCode);
    }

    [Fact]
    public void QueueSolo_WhenFourParticipantsAreQueued_PairsPlayersInFifoOrder()
    {
        var service = new PartyQueueService();
        var participantA = Guid.NewGuid();
        var participantB = Guid.NewGuid();
        var participantC = Guid.NewGuid();
        var participantD = Guid.NewGuid();

        service.QueueSolo(participantA);
        service.QueueSolo(participantB);
        service.QueueSolo(participantC);
        service.QueueSolo(participantD);

        Assert.True(service.TryDequeueReadyTeam(out var firstTeam));
        Assert.True(service.TryDequeueReadyTeam(out var secondTeam));

        Assert.Collection(
            firstTeam!.Players,
            first => Assert.Equal(participantA, first.ParticipantId),
            second => Assert.Equal(participantB, second.ParticipantId));

        Assert.Collection(
            secondTeam!.Players,
            first => Assert.Equal(participantC, first.ParticipantId),
            second => Assert.Equal(participantD, second.ParticipantId));

        Assert.Contains(firstTeam.Players, player => player.Role == RoleType.Melee);
        Assert.Contains(firstTeam.Players, player => player.Role == RoleType.Ranged);
        Assert.Contains(secondTeam.Players, player => player.Role == RoleType.Melee);
        Assert.Contains(secondTeam.Players, player => player.Role == RoleType.Ranged);
    }

    [Fact]
    public void QueueParty_WhenPartyContainsTwoParticipants_AssignsOneMeleeAndOneRangedRole()
    {
        var service = new PartyQueueService();
        var leaderParticipantId = Guid.NewGuid();
        var friendParticipantId = Guid.NewGuid();

        var partyCode = service.CreateParty(leaderParticipantId);
        service.JoinParty(friendParticipantId, partyCode);

        service.QueueParty(leaderParticipantId);

        Assert.True(service.TryDequeueReadyTeam(out var queuedTeam));
        Assert.Contains(queuedTeam!.Players, player => player.ParticipantId == leaderParticipantId);
        Assert.Contains(queuedTeam.Players, player => player.ParticipantId == friendParticipantId);
        Assert.Contains(queuedTeam.Players, player => player.Role == RoleType.Melee);
        Assert.Contains(queuedTeam.Players, player => player.Role == RoleType.Ranged);
    }

    [Fact]
    public void LeaveParty_WhenLeaderLeaves_DisbandsImmediatelyAndOldCodeCannotBeReused()
    {
        var service = new PartyQueueService();
        var leaderParticipantId = Guid.NewGuid();
        var friendParticipantId = Guid.NewGuid();

        var firstPartyCode = service.CreateParty(leaderParticipantId);
        service.JoinParty(friendParticipantId, firstPartyCode);

        var leaderDisbandedParty = service.LeaveParty(leaderParticipantId);

        var thirdParticipantId = Guid.NewGuid();
        Assert.True(leaderDisbandedParty);
        Assert.False(service.IsInParty(friendParticipantId));
        Assert.Throws<InvalidOperationException>(() => service.JoinParty(thirdParticipantId, firstPartyCode));

        var secondPartyCode = service.CreateParty(leaderParticipantId);
        Assert.NotEqual(firstPartyCode, secondPartyCode);
    }

    [Fact]
    public void LeaveParty_WhenQueuedLeaderLeaves_RemovesQueuedTeamTicket()
    {
        var service = new PartyQueueService();
        var leaderParticipantId = Guid.NewGuid();
        var friendParticipantId = Guid.NewGuid();

        var partyCode = service.CreateParty(leaderParticipantId);
        service.JoinParty(friendParticipantId, partyCode);
        service.QueueParty(leaderParticipantId);

        var leaderDisbandedParty = service.LeaveParty(leaderParticipantId);

        Assert.True(leaderDisbandedParty);
        Assert.False(service.TryDequeueReadyTeam(out _));
    }
}