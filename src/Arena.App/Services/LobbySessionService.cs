using System.Globalization;
using Arena.Core.Lobbies;
using Arena.Core.Players;

namespace Arena.App.Services;

public sealed class LobbySessionService
{
    public UserProfile? CurrentUser { get; private set; }

    public Lobby? CurrentLobby { get; private set; }

    public bool IsHost { get; private set; }

    public Lobby CreateHostSession(string username)
    {
        ValidateUsername(username);

        var host = new UserProfile(Guid.NewGuid(), username.Trim());
        var lobby = new Lobby(Guid.NewGuid(), CreateJoinCode(), host);

        foreach (var team in DemoDataFactory.CreateSeededTeams())
        {
            lobby.AddTeam(team);
        }

        foreach (var spectator in DemoDataFactory.CreateSpectators())
        {
            lobby.AddSpectator(spectator);
        }

        CurrentUser = host;
        CurrentLobby = lobby;
        IsHost = true;

        return lobby;
    }

    public IReadOnlyList<UserProfile> GetTournamentSpectators()
    {
        if (CurrentLobby is null)
        {
            return Array.Empty<UserProfile>();
        }

        return CurrentLobby.Spectators
            .Append(CurrentLobby.Host)
            .DistinctBy(profile => profile.Id)
            .ToArray();
    }

    public Lobby JoinLobby(string username, string joinCode, JoinRole role)
    {
        ValidateUsername(username);

        if (CurrentLobby is null)
        {
            throw new InvalidOperationException("No local host lobby is active. Create a host session first.");
        }

        if (!string.Equals(CurrentLobby.JoinCode, joinCode?.Trim(), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The entered join code does not match the active local lobby.");
        }

        if (role == JoinRole.Player)
        {
            throw new InvalidOperationException("Phase 2 demo lobbies already use seeded teams, so player joins are unavailable.");
        }

        var user = new UserProfile(Guid.NewGuid(), username.Trim());
        CurrentLobby.AddSpectator(user);
        CurrentUser = user;
        IsHost = false;

        return CurrentLobby;
    }

    public Lobby RequireCurrentLobby()
    {
        return CurrentLobby ?? throw new InvalidOperationException("No lobby is active in the current session.");
    }

    private static string CreateJoinCode()
    {
        return Random.Shared.Next(1000, 10000).ToString(CultureInfo.InvariantCulture);
    }

    private static void ValidateUsername(string username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new ArgumentException("Username is required.", nameof(username));
        }
    }
}