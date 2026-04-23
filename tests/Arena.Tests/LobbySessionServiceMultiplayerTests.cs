using Arena.App.Services;

namespace Arena.Tests;

public sealed class LobbySessionServiceMultiplayerTests
{
    [Fact]
    public void CreateHostSession_WhenCalled_InitializesRemoteSnapshotAndHostAuthoritativeMode()
    {
        var service = new LobbySessionService();

        var lobby = service.CreateHostSession("HostUser");

        Assert.NotNull(lobby);
        Assert.Equal(MultiplayerSessionMode.InMemoryHostAuthoritative, service.SessionMode);
        Assert.True(service.IsRemoteSessionActive);
        Assert.NotNull(service.CurrentRemoteSnapshot);
        Assert.Equal(lobby.JoinCode, service.CurrentRemoteSnapshot!.JoinCode);
    }

    [Fact]
    public void JoinRemoteLobby_WhenInMemoryHostExists_ConnectsAndBuildsReplicatedLobby()
    {
        var hostService = new LobbySessionService();
        var hostLobby = hostService.CreateHostSession("HostUser");

        var joinResult = hostService.JoinRemoteLobby(
            "SpecOne",
            hostLobby.JoinCode,
            JoinRole.Spectator,
            "127.0.0.1",
            18001,
            MultiplayerSessionMode.InMemoryHostAuthoritative);

        Assert.NotNull(joinResult);
        Assert.NotNull(hostService.CurrentRemoteSnapshot);
        Assert.Contains(
            hostService.CurrentRemoteSnapshot!.Participants,
            participant => participant.Username == "SpecOne" && participant.IsConnected);
    }
}
