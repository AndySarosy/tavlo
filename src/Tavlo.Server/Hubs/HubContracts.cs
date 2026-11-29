namespace Tavlo.Server.Hubs;

/// <summary>Returned by CreateRoom / JoinRoom / Rejoin. A table screen gets Seat = -1 and an empty token.</summary>
public sealed record JoinResult(string RoomCode, int Seat, string DisplayName, string SeatToken, bool IsHost);

public sealed record LobbySeat(int Seat, string Name, bool IsHost, bool Connected);

public sealed record LobbyView(string RoomCode, IReadOnlyList<LobbySeat> Seats, bool GameStarted, string? GameType);

/// <summary>Server-to-client event names.</summary>
public static class HubEvents
{
    public const string Lobby = "lobby";
    public const string View = "view";
    public const string TableView = "tableView";
    public const string Rejected = "rejected";
    public const string Kicked = "kicked";
}
