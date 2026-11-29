using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Tavlo.Engine.Blackjack;
using Tavlo.Engine.Core;
using Tavlo.Engine.Random;
using Tavlo.Engine.Rules;
using Tavlo.Server.Rooms;

namespace Tavlo.Server.Hubs;

/// <summary>
/// Room traffic. The server is authoritative: clients send intents, and each connection is sent only its own view.
/// Every mutation runs under the room's gate (ordering) and Lock (state); messages are sent after the lock is released.
/// "view" and "tableView" carry a second argument, the room's state version; intents may echo it as "expectedVersion"
/// so a repeated or stale tap is refused instead of applied twice.
/// </summary>
public sealed class GameHub(RoomRegistry rooms, GameRegistry games, RoomConnections connections, IRandomSource rng) : Hub
{
    private const string RoomKey = "room", SeatKey = "seat", TableKey = "table";
    private const string StaleIntent = "That was already done";

    private string? RoomCode => Context.Items.TryGetValue(RoomKey, out var v) ? v as string : null;
    private SeatId? MySeat => Context.Items.TryGetValue(SeatKey, out var v) && v is int n ? new SeatId(n) : null;

    // ------------------------------------------------------------ joining

    public async Task<JoinResult> CreateRoom(string displayName)
    {
        await LeaveCurrentRoom();
        Room room;
        SeatInfo host;
        try { room = rooms.Create(displayName, out host); }
        catch (ArgumentException e) { throw new HubException(e.Message); }

        return await InRoom(room, () =>
        {
            Attach(room, host.Id);
            return Result(room, host);
        }, lobby: true, views: false);
    }

    public async Task<JoinResult> JoinRoom(string roomCode, string displayName)
    {
        var room = FindRoom(roomCode);
        await LeaveCurrentRoom();
        return await InRoom(room, () =>
        {
            SeatInfo seat;
            try { seat = room.Join(displayName); }
            catch (RoomFullException e) { throw new HubException(e.Message); }
            catch (ArgumentException e) { throw new HubException(e.Message); }
            Attach(room, seat.Id);
            return Result(room, seat);
        }, lobby: true, views: true);
    }

    public async Task<JoinResult> Rejoin(string roomCode, string seatToken)
    {
        var room = FindRoom(roomCode);
        await LeaveCurrentRoom();
        return await InRoom(room, () =>
        {
            var seat = room.Rejoin(seatToken) ?? throw new HubException("Seat not found");
            Attach(room, seat.Id);
            room.SetConnected(seat.Id, true);
            return Result(room, room.Find(seat.Id)!);
        }, lobby: true, views: true);
    }

    public async Task<JoinResult?> RegisterTableScreen(string roomCode)
    {
        var room = FindRoom(roomCode);
        await LeaveCurrentRoom();
        return await InRoom<JoinResult?>(room, () =>
        {
            Context.Items[RoomKey] = room.Code;
            Context.Items[TableKey] = true;
            connections.Add(room.Code, Context.ConnectionId, null);
            room.TableScreenConnected();
            return new JoinResult(room.Code, -1, "Table", "", false);
        }, lobby: true, views: true);
    }

    // ------------------------------------------------------------ host actions

    public async Task StartGame(string gameType)
    {
        var (room, seat) = Mine();
        await InRoom(room, () =>
        {
            RequireHost(room, seat);
            if (room.State is not null) throw new HubException("The game has already started");
            if (gameType != BlackjackGame.Type || !games.Has(gameType)) throw new HubException("That game isn't available yet");
            if (room.Seats.Count < 2) throw new HubException("You need at least 2 players to start");
            room.StartGame(BlackjackOptions.BuiltIn(), games.Get(gameType), rng);
            return true;
        }, lobby: true, views: true);
    }

    public async Task Kick(int seat)
    {
        var (room, me) = Mine();
        var target = new SeatId(seat);
        var kickedConnections = new List<string>();
        await InRoom(room, () =>
        {
            RequireHost(room, me);
            if (target == room.HostSeat) throw new HubException("The host can't be removed");
            if (room.Find(target) is null) throw new HubException("No one is in that seat");
            room.Kick(target);
            foreach (var (id, s) in connections.In(room.Code))
                if (s == target) { kickedConnections.Add(id); connections.Remove(room.Code, id); }
            return true;
        }, lobby: true, views: true);
        foreach (var id in kickedConnections)
            await Clients.Client(id).SendAsync(HubEvents.Kicked, "You were removed from the room");
    }

    // ------------------------------------------------------------ play

    public async Task SendIntent(JsonElement intent)
    {
        var (room, seat) = Mine();
        GameIntent? parsed;
        try { parsed = intent.Deserialize<GameIntent>(RuleSet.Json); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { parsed = null; }
        if (parsed is null)
        {
            await Clients.Caller.SendAsync(HubEvents.Rejected, "That action isn't recognised");
            return;
        }
        long? expected = intent.ValueKind == JsonValueKind.Object
                         && intent.TryGetProperty("expectedVersion", out var ev)
                         && ev.ValueKind == JsonValueKind.Number && ev.TryGetInt64(out var n) ? n : null;

        string? error = null;
        await InRoom(room, () =>
        {
            if (room.State is null || room.Module is null) { error = "The game hasn't started"; return false; }
            if (expected is { } v && v != room.Version) { error = StaleIntent; return false; }
            var result = room.Module.Apply(room.State, seat, parsed, actorIsHost: seat == room.HostSeat);
            error = result.Ok ? null : result.Error ?? "Not allowed";
            return result.Ok;
        }, lobby: false, views: true, broadcastWhen: ok => ok);

        if (error is not null) await Clients.Caller.SendAsync(HubEvents.Rejected, error);
    }

    // ------------------------------------------------------------ connection lifecycle

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await LeaveCurrentRoom();
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>
    /// Takes this connection out of the room it was in: drops the mapping, marks its seat disconnected
    /// (unless another connection holds it) or releases its table-screen slot, and tells the room.
    /// Called before joining another room and on disconnect, never while holding a room lock.
    /// </summary>
    private async Task LeaveCurrentRoom()
    {
        var code = RoomCode;
        var seat = MySeat;
        bool wasTable = Context.Items.ContainsKey(TableKey);
        Context.Items.Remove(RoomKey);
        Context.Items.Remove(SeatKey);
        Context.Items.Remove(TableKey);
        if (code is null || rooms.Find(code) is not { } room) return;

        await InRoom(room, () =>
        {
            connections.Remove(room.Code, Context.ConnectionId);
            if (seat is { } s)
            {
                if (!connections.SeatHasConnection(room.Code, s)) room.SetConnected(s, false);
            }
            else if (wasTable) room.TableScreenDisconnected();
            return true;
        }, lobby: true, views: false);
    }

    // ------------------------------------------------------------ helpers

    private Room FindRoom(string roomCode) =>
        rooms.Find(roomCode ?? "") ?? throw new HubException("Room not found");

    private (Room room, SeatId seat) Mine()
    {
        if (RoomCode is not { } code || MySeat is not { } seat) throw new HubException("Join a room first");
        return (rooms.Find(code) ?? throw new HubException("Room not found"), seat);
    }

    private static void RequireHost(Room room, SeatId seat)
    {
        if (seat != room.HostSeat) throw new HubException("Only the host can do that");
    }

    private void Attach(Room room, SeatId seat)
    {
        Context.Items[RoomKey] = room.Code;
        Context.Items[SeatKey] = seat.Value;
        connections.Add(room.Code, Context.ConnectionId, seat);
    }

    private static JoinResult Result(Room room, SeatInfo seat) =>
        new(room.Code, seat.Id.Value, seat.DisplayName, seat.Token, seat.IsHost);

    /// <summary>
    /// Runs <paramref name="mutate"/> under the room's gate and lock, snapshots every connection's payload,
    /// then sends them in order after the lock is released.
    /// </summary>
    private async Task<T> InRoom<T>(Room room, Func<T> mutate, bool lobby, bool views, Func<T, bool>? broadcastWhen = null)
    {
        var gate = connections.Gate(room.Code);
        await gate.WaitAsync();
        try
        {
            T result;
            List<(string Conn, string Event, object?[] Args)> outbox;
            lock (room.Lock)
            {
                result = mutate();
                outbox = broadcastWhen is null || broadcastWhen(result) ? Snapshot(room, lobby, views) : [];
            }
            foreach (var (conn, ev, args) in outbox)
                await Clients.Client(conn).SendCoreAsync(ev, args);
            return result;
        }
        finally { gate.Release(); }
    }

    private List<(string, string, object?[])> Snapshot(Room room, bool lobby, bool views)
    {
        var outbox = new List<(string, string, object?[])>();
        var targets = connections.In(room.Code);
        if (lobby)
        {
            var view = new LobbyView(
                room.Code,
                room.Seats.Select(s => new LobbySeat(s.Id.Value, s.DisplayName, s.IsHost, s.Connected)).ToList(),
                room.State is not null,
                room.Module?.GameType);
            foreach (var (conn, _) in targets) outbox.Add((conn, HubEvents.Lobby, [view]));
        }
        if (views && room.State is { } state && room.Module is { } module)
        {
            room.BumpVersion();
            long version = room.Version;
            object? table = null;
            foreach (var (conn, seat) in targets)
            {
                if (seat is { } s) outbox.Add((conn, HubEvents.View, [module.ViewFor(state, s), version]));
                else outbox.Add((conn, HubEvents.TableView, [table ??= module.ViewFor(state, null), version]));
            }
        }
        return outbox;
    }
}
