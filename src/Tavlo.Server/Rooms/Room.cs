using System.Buffers.Text;
using System.Security.Cryptography;
using Tavlo.Engine.Core;
using Tavlo.Engine.Random;
using Tavlo.Engine.Rules;

namespace Tavlo.Server.Rooms;

public sealed record SeatInfo(SeatId Id, string DisplayName, string Token, bool IsHost, bool Connected);

public sealed class RoomFullException() : Exception("This room is full.");

/// <summary>
/// One game room. Not thread-safe on its own: callers hold <see cref="Lock"/> around every call.
/// </summary>
public sealed class Room
{
    public const int MaxSeats = 8;
    public const int MaxNameLength = 20;

    private readonly List<SeatInfo> _seats = new();
    private readonly IRandomSource _rng;
    private readonly TimeProvider _clock;
    private int _nextSeat = 1;
    private int _tableScreens;

    public Room(string code, IRandomSource rng, TimeProvider clock)
    {
        Code = code;
        _rng = rng;
        _clock = clock;
        LastActivity = clock.GetUtcNow();
    }

    public string Code { get; }
    public object Lock { get; } = new();
    public IReadOnlyList<SeatInfo> Seats => _seats;
    public SeatId HostSeat { get; private set; }
    public GameState? State { get; private set; }
    public IGameModule? Module { get; private set; }
    public DateTimeOffset LastActivity { get; private set; }
    public bool HasConnections => _tableScreens > 0 || _seats.Any(s => s.Connected);

    /// <summary>Bumped each time views are broadcast. Clients echo it on intents so a stale or repeated tap is refused.</summary>
    public long Version { get; private set; }
    public void BumpVersion() => Version++;

    /// <summary>Seats a new player. The first seat is the host. Throws ArgumentException for a bad name.</summary>
    public SeatInfo Join(string displayName)
    {
        var name = (displayName ?? "").Trim();
        if (name.Length == 0 || name.Length > MaxNameLength)
            throw new ArgumentException($"Name must be 1 to {MaxNameLength} characters.", nameof(displayName));

        // Spec §6.1: re-entering your name gets a disconnected seat back (lost token, private browsing).
        int reclaim = _seats.FindIndex(s => !s.Connected && string.Equals(s.DisplayName, name, StringComparison.OrdinalIgnoreCase));
        if (reclaim >= 0)
        {
            _seats[reclaim] = _seats[reclaim] with { Connected = true };
            Touch();
            return _seats[reclaim];
        }

        if (_seats.Count >= MaxSeats) throw new RoomFullException();

        var seat = new SeatInfo(new SeatId(_nextSeat++), UniqueName(name), NewToken(), IsHost: _seats.Count == 0, Connected: true);
        if (seat.IsHost) HostSeat = seat.Id;
        _seats.Add(seat);
        if (State is not null) Module!.AddSeat(State, seat.Id);
        Touch();
        return seat;
    }

    private string UniqueName(string name)
    {
        bool Taken(string n) => _seats.Any(s => string.Equals(s.DisplayName, n, StringComparison.OrdinalIgnoreCase));
        if (!Taken(name)) return name;
        for (int i = 2; ; i++)
        {
            var candidate = $"{name} ({i})";
            if (!Taken(candidate)) return candidate;
        }
    }

    private static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public SeatInfo? Rejoin(string token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        var tokenBytes = System.Text.Encoding.UTF8.GetBytes(token);
        var seat = _seats.FirstOrDefault(s =>
            CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(s.Token), tokenBytes));
        if (seat is null) return null;
        Touch();
        return seat;
    }

    public SeatInfo? Find(SeatId id) => _seats.FirstOrDefault(s => s.Id == id);

    public void Kick(SeatId id)
    {
        if (id == HostSeat) throw new InvalidOperationException("The host can't be removed.");
        int index = _seats.FindIndex(s => s.Id == id);
        if (index < 0) return;
        _seats.RemoveAt(index);
        if (State is not null) Module!.RemoveSeat(State, id);
        Touch();
    }

    public void SetConnected(SeatId id, bool connected)
    {
        int index = _seats.FindIndex(s => s.Id == id);
        if (index < 0) return;
        _seats[index] = _seats[index] with { Connected = connected };
        Touch();
    }

    public void TableScreenConnected() { _tableScreens++; Touch(); }
    public void TableScreenDisconnected() { _tableScreens = Math.Max(0, _tableScreens - 1); Touch(); }

    public void StartGame(RuleSet rules, IGameModule module, IRandomSource rng)
    {
        Module = module;
        State = module.Start(rules, _seats.Select(s => s.Id).ToList(), rng);
        Touch();
    }

    private void Touch() => LastActivity = _clock.GetUtcNow();
}
