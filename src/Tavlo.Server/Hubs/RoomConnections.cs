using System.Collections.Concurrent;
using Tavlo.Engine.Core;

namespace Tavlo.Server.Hubs;

/// <summary>Which connections are in which room, and as what (a seat, or a table screen when Seat is null).</summary>
public sealed class RoomConnections
{
    private readonly ConcurrentDictionary<string, Dictionary<string, SeatId?>> _byRoom = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Serializes each room's mutate-then-broadcast so clients never get views out of order.</summary>
    public SemaphoreSlim Gate(string code) => _gates.GetOrAdd(code, _ => new SemaphoreSlim(1, 1));

    // All methods below are called with the room's Lock held.

    public void Add(string code, string connectionId, SeatId? seat) =>
        _byRoom.GetOrAdd(code, _ => new())[connectionId] = seat;

    public void Remove(string code, string connectionId)
    {
        if (_byRoom.TryGetValue(code, out var map)) map.Remove(connectionId);
    }

    public IReadOnlyList<(string ConnectionId, SeatId? Seat)> In(string code) =>
        _byRoom.TryGetValue(code, out var map) ? map.Select(kv => (kv.Key, kv.Value)).ToList() : [];

    public bool SeatHasConnection(string code, SeatId seat) =>
        _byRoom.TryGetValue(code, out var map) && map.Values.Any(s => s == seat);

    public void Forget(string code)
    {
        _byRoom.TryRemove(code, out _);
        _gates.TryRemove(code, out _);
    }
}
