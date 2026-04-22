using Arena.App.Services;

namespace Arena.Tests;

public sealed class LobbySessionServiceTests
{
    [Fact]
    public void CreateHostSession_WhenUsernameProvided_CreatesSeededLocalLobby()
    {
        var service = new LobbySessionService();

        var lobby = service.CreateHostSession("HostUser");

        Assert.Equal("HostUser", lobby.Host.Username);
        Assert.True(service.IsHost);
        Assert.Equal(lobby, service.RequireCurrentLobby());
        Assert.Matches("^\\d{4}$", lobby.JoinCode);
        Assert.Equal(8, lobby.Teams.Count);
        Assert.Equal(4, lobby.Spectators.Count);
        Assert.True(lobby.CanStartTournament);
        Assert.Equal(5, service.GetTournamentSpectators().Count);
    }
}