namespace Arena.App.Services;

public enum MultiplayerSessionMode
{
    LocalMock = 0,
    InMemoryHostAuthoritative = 1,
    LiteNetLibClient = 2,
    LiteNetLibHost = 3
}
