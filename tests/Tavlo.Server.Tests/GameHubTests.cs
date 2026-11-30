using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tavlo.Engine.Random;
using Tavlo.Server.Hubs;

namespace Tavlo.Server.Tests;

/// <summary>Makes Fisher–Yates a no-op, so the shoe is in factory order: 2C 3C 4C … AC 2D … AS.</summary>
public sealed class IdentityRandomSource : IRandomSource
{
    public int Next(int maxExclusive) => maxExclusive - 1;
}

public sealed class TavloFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IRandomSource>(new IdentityRandomSource())));
}

/// <summary>A SignalR client that records the raw JSON of every server message.</summary>
public sealed class TestClient : IAsyncDisposable
{
    private static readonly string[] Events = ["lobby", "view", "tableView", "rejected", "kicked"];
    private readonly List<(string Event, string Json)> _messages = new();

    public HubConnection Conn { get; }

    private TestClient(HubConnection conn) => Conn = conn;

    public static async Task<TestClient> Connect(TavloFactory f)
    {
        var conn = new HubConnectionBuilder()
            .WithUrl(new Uri(f.Server.BaseAddress, "/hubs/game"), o =>
            {
                o.HttpMessageHandlerFactory = _ => f.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        var client = new TestClient(conn);
        foreach (var ev in Events)
        {
            if (ev is "view" or "tableView")
                conn.On<JsonElement, long>(ev, (j, version) =>
                {
                    lock (client._messages) { client._messages.Add((ev, j.GetRawText())); client.LastVersion = version; }
                });
            else
                conn.On<JsonElement>(ev, j => { lock (client._messages) client._messages.Add((ev, j.GetRawText())); });
        }
        await conn.StartAsync();
        return client;
    }

    /// <summary>The state version stamped on the latest view or tableView.</summary>
    public long LastVersion { get; private set; }

    public IReadOnlyList<(string Event, string Json)> Messages { get { lock (_messages) return _messages.ToList(); } }
    public int Count(string ev) => Messages.Count(m => m.Event == ev);
    public string AllJson => string.Join("\n", Messages.Select(m => m.Json));

    /// <summary>Waits for a message of the given event (after the first <paramref name="skip"/>) that matches.</summary>
    public async Task<JsonElement> WaitFor(string ev, Func<JsonElement, bool>? match = null, int skip = 0)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var hit = Messages.Where(m => m.Event == ev).Skip(skip)
                .Select(m => JsonDocument.Parse(m.Json).RootElement)
                .LastOrDefault(j => match?.Invoke(j) ?? true);
            if (hit.ValueKind != JsonValueKind.Undefined) return hit;
            await Task.Delay(20);
        }
        throw new TimeoutException($"No '{ev}' message matched. Got:\n{AllJson}");
    }

    public Task<JoinResult> Create(string name) => Conn.InvokeAsync<JoinResult>("CreateRoom", name);
    public Task<JoinResult> Join(string code, string name) => Conn.InvokeAsync<JoinResult>("JoinRoom", code, name);
    public Task Intent(string json) => Conn.InvokeAsync("SendIntent", JsonDocument.Parse(json).RootElement);

    public async ValueTask DisposeAsync() => await Conn.DisposeAsync();
}

public class GameHubTests : IDisposable
{
    private readonly TavloFactory _f = new();
    public void Dispose() => _f.Dispose();

    private static bool Phase(JsonElement view, string phase) => view.GetProperty("table").GetProperty("phase").GetString() == phase;
    private static int? Current(JsonElement view) =>
        view.GetProperty("table").GetProperty("currentSeat") is { ValueKind: JsonValueKind.Number } c ? c.GetInt32() : null;

    /// <summary>Host + n guests seated, blackjack started, everyone bet 10. Shoe: 2C 3C 4C 5C 6C 7C 8C 9C 10C …</summary>
    private async Task<(TestClient host, JoinResult hostSeat, List<(TestClient c, JoinResult seat)> guests)> DealtTable(int guests)
    {
        var host = await TestClient.Connect(_f);
        var h = await host.Create("Andy");
        var list = new List<(TestClient, JoinResult)>();
        for (int i = 0; i < guests; i++)
        {
            var c = await TestClient.Connect(_f);
            list.Add((c, await c.Join(h.RoomCode, $"Guest{i + 1}")));
        }
        await host.Conn.InvokeAsync("StartGame", "blackjack");
        await host.Intent("""{"type":"placeBet","amount":10}""");
        foreach (var (c, _) in list) await c.Intent("""{"type":"placeBet","amount":10}""");
        await host.WaitFor("view", v => Phase(v, "playerTurns"));
        return (host, h, list);
    }

    [Fact] public async Task HostCreates_GuestJoins_BothReceiveLobbyWithTwoSeats()
    {
        await using var host = await TestClient.Connect(_f);
        var h = await host.Create("Andy");
        Assert.True(h.IsHost);
        Assert.Equal(4, h.RoomCode.Length);
        Assert.False(string.IsNullOrEmpty(h.SeatToken));

        await using var guest = await TestClient.Connect(_f);
        var g = await guest.Join(h.RoomCode.ToLowerInvariant(), "Sam");
        Assert.False(g.IsHost);
        Assert.Equal(h.RoomCode, g.RoomCode);

        foreach (var c in new[] { host, guest })
        {
            var lobby = await c.WaitFor("lobby", l => l.GetProperty("seats").GetArrayLength() == 2);
            Assert.Equal(h.RoomCode, lobby.GetProperty("roomCode").GetString());
            Assert.False(lobby.GetProperty("gameStarted").GetBoolean());
            Assert.Equal("Sam", lobby.GetProperty("seats")[1].GetProperty("name").GetString());
        }
    }

    [Fact] public async Task JoinUnknownRoom_ThrowsRoomNotFound()
    {
        await using var guest = await TestClient.Connect(_f);
        var ex = await Assert.ThrowsAsync<HubException>(() => guest.Join("ZZZZ", "Sam"));
        Assert.Contains("Room not found", ex.Message);
    }

    [Fact] public async Task JoinFullRoom_ThrowsRoomFull()
    {
        await using var host = await TestClient.Connect(_f);
        var h = await host.Create("Andy");
        for (int i = 2; i <= 8; i++) await host.Join(h.RoomCode, $"P{i}");   // same connection is fine for seating
        await using var late = await TestClient.Connect(_f);
        var ex = await Assert.ThrowsAsync<HubException>(() => late.Join(h.RoomCode, "Nine"));
        Assert.Contains("This room is full.", ex.Message);
    }

    [Fact] public async Task GuestStartGame_Rejected_OnlyHostCanStart()
    {
        await using var host = await TestClient.Connect(_f);
        var h = await host.Create("Andy");
        await using var guest = await TestClient.Connect(_f);
        await guest.Join(h.RoomCode, "Sam");
        var ex = await Assert.ThrowsAsync<HubException>(() => guest.Conn.InvokeAsync("StartGame", "blackjack"));
        Assert.Contains("Only the host", ex.Message);
        Assert.Equal(0, guest.Count("view"));
    }

    [Fact] public async Task StartGame_NeedsTwoPlayers()
    {
        await using var host = await TestClient.Connect(_f);
        await host.Create("Andy");
        var ex = await Assert.ThrowsAsync<HubException>(() => host.Conn.InvokeAsync("StartGame", "blackjack"));
        Assert.Contains("2 players", ex.Message);
    }

    [Fact] public async Task StartBlackjack_EachSeatReceivesOwnView_NoHoleCardInAnyPayload()
    {
        // 2 seats: S1 2C 5C, S2 3C 6C, dealer 4C + hole 7C.
        var (host, h, guests) = await DealtTable(1);
        var (guest, g) = guests[0];
        var hv = await host.WaitFor("view", v => Phase(v, "playerTurns"));
        var gv = await guest.WaitFor("view", v => Phase(v, "playerTurns"));
        Assert.Equal(h.Seat, hv.GetProperty("seat").GetInt32());
        Assert.Equal(g.Seat, gv.GetProperty("seat").GetInt32());
        Assert.Equal(["hit", "stand", "double"], hv.GetProperty("legalActions").EnumerateArray().Select(x => x.GetString()));
        Assert.Empty(gv.GetProperty("legalActions").EnumerateArray());
        Assert.Equal("??", hv.GetProperty("table").GetProperty("dealerCards")[1].GetString());
        Assert.DoesNotContain("7C", host.AllJson);
        Assert.DoesNotContain("7C", guest.AllJson);
        await host.DisposeAsync(); await guest.DisposeAsync();
    }

    [Fact] public async Task OutOfTurnIntent_SendsRejectedToCallerOnly_NoViewBroadcast()
    {
        var (host, _, guests) = await DealtTable(1);
        var guest = guests[0].c;
        await guest.WaitFor("view", v => Phase(v, "playerTurns"));
        int hostViews = host.Count("view"), guestViews = guest.Count("view");

        await guest.Intent("""{"type":"hit"}""");
        var rejected = await guest.WaitFor("rejected");
        Assert.Equal("Not your turn", rejected.GetString());

        await Task.Delay(300);
        Assert.Equal(hostViews, host.Count("view"));
        Assert.Equal(guestViews, guest.Count("view"));
        Assert.Equal(0, host.Count("rejected"));
        await host.DisposeAsync(); await guest.DisposeAsync();
    }

    [Fact] public async Task MalformedIntent_Rejected()
    {
        var (host, _, guests) = await DealtTable(1);
        await host.Intent("""{"type":"teleport"}""");
        Assert.Equal("That action isn't recognised", (await host.WaitFor("rejected")).GetString());
        await host.DisposeAsync(); await guests[0].c.DisposeAsync();
    }

    [Fact] public async Task TableScreen_ReceivesTableViewOnly_NeverSeatView()
    {
        await using var host = await TestClient.Connect(_f);
        var h = await host.Create("Andy");
        await using var guest = await TestClient.Connect(_f);
        await guest.Join(h.RoomCode, "Sam");
        await using var table = await TestClient.Connect(_f);
        await table.Conn.InvokeAsync<JoinResult?>("RegisterTableScreen", h.RoomCode);

        await host.Conn.InvokeAsync("StartGame", "blackjack");
        await host.Intent("""{"type":"placeBet","amount":10}""");
        await guest.Intent("""{"type":"placeBet","amount":10}""");

        var tv = await table.WaitFor("tableView", v => v.GetProperty("phase").GetString() == "playerTurns");
        Assert.Equal("??", tv.GetProperty("dealerCards")[1].GetString());
        Assert.False(tv.TryGetProperty("legalActions", out _));
        Assert.Equal(0, table.Count("view"));
        Assert.Equal(0, host.Count("tableView"));
        Assert.DoesNotContain("7C", table.AllJson);
    }

    [Fact] public async Task Reconnect_MidHand_ReceivesCurrentView()
    {
        var (host, h, guests) = await DealtTable(1);
        var (guest, g) = guests[0];
        await guest.DisposeAsync();                       // phone sleeps

        await using var again = await TestClient.Connect(_f);
        var back = await again.Conn.InvokeAsync<JoinResult>("Rejoin", h.RoomCode, g.SeatToken);
        Assert.Equal(g.Seat, back.Seat);
        Assert.Equal("Guest1", back.DisplayName);

        var view = await again.WaitFor("view");
        Assert.Equal(g.Seat, view.GetProperty("seat").GetInt32());
        var mine = view.GetProperty("table").GetProperty("seats").EnumerateArray().Single(s => s.GetProperty("seat").GetInt32() == g.Seat);
        Assert.Equal(["3C", "6C"], mine.GetProperty("hands")[0].GetProperty("cards").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(990, mine.GetProperty("stack").GetInt32());
        await host.DisposeAsync();
    }

    [Fact] public async Task Rejoin_BadToken_Throws()
    {
        await using var host = await TestClient.Connect(_f);
        var h = await host.Create("Andy");
        await using var other = await TestClient.Connect(_f);
        var ex = await Assert.ThrowsAsync<HubException>(() => other.Conn.InvokeAsync<JoinResult>("Rejoin", h.RoomCode, "nope"));
        Assert.Contains("Seat not found", ex.Message);
    }

    [Fact] public async Task Disconnect_MarksSeatDisconnectedInLobby()
    {
        await using var host = await TestClient.Connect(_f);
        var h = await host.Create("Andy");
        var guest = await TestClient.Connect(_f);
        await guest.Join(h.RoomCode, "Sam");
        await guest.DisposeAsync();
        await host.WaitFor("lobby", l => l.GetProperty("seats").GetArrayLength() == 2
                                         && !l.GetProperty("seats")[1].GetProperty("connected").GetBoolean());
    }

    [Fact] public async Task Kick_OnTheirTurn_AdvancesTurnForEveryone()
    {
        // 3 seats: S1 2C 6C (8), S2 3C 7C (10), S3 4C 8C (12), dealer 5C + hole 9C.
        var (host, h, guests) = await DealtTable(2);
        var (g1, s1) = guests[0];
        var (g2, s2) = guests[1];
        await host.Intent("""{"type":"stand"}""");
        await g1.WaitFor("view", v => Current(v) == s1.Seat);

        await host.Conn.InvokeAsync("Kick", s1.Seat);

        await host.WaitFor("view", v => Current(v) == s2.Seat);
        var g2View = await g2.WaitFor("view", v => Current(v) == s2.Seat);
        Assert.Equal(["hit", "stand", "double"], g2View.GetProperty("legalActions").EnumerateArray().Select(x => x.GetString()));
        await g1.WaitFor("kicked");
        await host.WaitFor("lobby", l => l.GetProperty("seats").GetArrayLength() == 2);
        await host.DisposeAsync(); await g1.DisposeAsync(); await g2.DisposeAsync();
    }

    [Fact] public async Task DoubleTap_SameVersion_SecondRejected_OnlyOneCardDrawn()
    {
        // Host: 2C 5C = 7, so two Hits would both be legal.
        var (host, h, guests) = await DealtTable(1);
        var version = host.LastVersion;
        await host.Intent($$"""{"type":"hit","expectedVersion":{{version}}}""");
        await host.Intent($$"""{"type":"hit","expectedVersion":{{version}}}""");

        Assert.Equal("That was already done", (await host.WaitFor("rejected")).GetString());
        var view = await host.WaitFor("view", v => true);
        var mine = view.GetProperty("table").GetProperty("seats").EnumerateArray().Single(s => s.GetProperty("seat").GetInt32() == h.Seat);
        Assert.Equal(3, mine.GetProperty("hands")[0].GetProperty("cards").GetArrayLength());
        Assert.True(host.LastVersion > version);
        await host.DisposeAsync(); await guests[0].c.DisposeAsync();
    }

    [Fact] public async Task Views_CarryIncreasingVersions()
    {
        var (host, _, guests) = await DealtTable(1);
        var before = host.LastVersion;
        var seen = host.Count("view");   // older betting views also have Current != 1; wait for a new one
        await host.Intent("""{"type":"stand"}""");
        await host.WaitFor("view", v => Current(v) != 1, skip: seen);
        Assert.True(host.LastVersion > before);
        await host.DisposeAsync(); await guests[0].c.DisposeAsync();
    }

    [Fact] public async Task CreatingANewRoom_LeavesTheOldOne_MarkedDisconnected()
    {
        await using var host = await TestClient.Connect(_f);
        var a = await host.Create("Andy");
        await using var guest = await TestClient.Connect(_f);
        await guest.Join(a.RoomCode, "Sam");

        await host.Create("Andy");                         // same connection hosts a second room

        await guest.WaitFor("lobby", l => l.GetProperty("seats").GetArrayLength() == 2
                                         && !l.GetProperty("seats")[0].GetProperty("connected").GetBoolean());
    }

    [Fact] public async Task TableScreen_RegisteredTwice_ThenGone_RoomCanExpire()
    {
        var registry = _f.Services.GetRequiredService<Tavlo.Server.Rooms.RoomRegistry>();
        var host = await TestClient.Connect(_f);
        var h = await host.Create("Andy");
        var table = await TestClient.Connect(_f);
        await table.Conn.InvokeAsync<JoinResult?>("RegisterTableScreen", h.RoomCode);
        await table.Conn.InvokeAsync<JoinResult?>("RegisterTableScreen", h.RoomCode);
        await table.DisposeAsync();
        await host.DisposeAsync();

        var room = registry.Find(h.RoomCode)!;
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            bool connected;
            lock (room.Lock) connected = room.HasConnections;
            if (!connected) return;
            await Task.Delay(20);
        }
        Assert.Fail("The room still thinks something is connected.");
    }

    [Fact] public async Task JoinWithDisconnectedSeatsName_ReclaimsTheSeat()
    {
        var (host, h, guests) = await DealtTable(1);
        var (guest, g) = guests[0];
        await guest.DisposeAsync();
        await host.WaitFor("lobby", l => l.GetProperty("seats").GetArrayLength() == 2
                                         && !l.GetProperty("seats")[1].GetProperty("connected").GetBoolean());

        await using var again = await TestClient.Connect(_f);
        var back = await again.Join(h.RoomCode, "Guest1");
        Assert.Equal(g.Seat, back.Seat);
        var view = await again.WaitFor("view");
        Assert.Equal(g.Seat, view.GetProperty("seat").GetInt32());
        await host.DisposeAsync();
    }

    [Fact] public async Task GuestKick_Rejected()
    {
        var (host, h, guests) = await DealtTable(1);
        var ex = await Assert.ThrowsAsync<HubException>(() => guests[0].c.Conn.InvokeAsync("Kick", h.Seat));
        Assert.Contains("Only the host", ex.Message);
        await host.DisposeAsync(); await guests[0].c.DisposeAsync();
    }
}
