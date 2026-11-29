using System.Collections.Concurrent;
using Tavlo.Engine.Random;

namespace Tavlo.Server.Rooms;

public sealed class RoomRegistry(IRandomSource rng, TimeProvider clock)
{
    public static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(30);

    private readonly ConcurrentDictionary<string, Room> _rooms = new(StringComparer.OrdinalIgnoreCase);

    public Room Create(string hostName, out SeatInfo host)
    {
        while (true)
        {
            var room = new Room(RoomCodeGenerator.Next(rng), rng, clock);
            host = room.Join(hostName);   // validates the name before the room is published
            if (_rooms.TryAdd(room.Code, room)) return room;
        }
    }

    public Room? Find(string code) => _rooms.TryGetValue(code.Trim(), out var room) ? room : null;

    /// <summary>Removes rooms with no connected seat or table screen for <see cref="IdleLimit"/>. Returns how many.</summary>
    public int RemoveExpired(DateTimeOffset now, Action<string>? onRemoved = null)
    {
        int removed = 0;
        foreach (var (code, room) in _rooms)
        {
            bool expired;
            lock (room.Lock) expired = !room.HasConnections && now - room.LastActivity >= IdleLimit;
            if (expired && _rooms.TryRemove(code, out _))
            {
                removed++;
                onRemoved?.Invoke(code);
            }
        }
        return removed;
    }

    public int Count => _rooms.Count;
}
