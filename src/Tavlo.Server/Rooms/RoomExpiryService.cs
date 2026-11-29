using Tavlo.Server.Hubs;

namespace Tavlo.Server.Rooms;

/// <summary>Once a minute, drops rooms with nobody connected for 30 minutes. Chips vanish with the room.</summary>
public sealed class RoomExpiryService(RoomRegistry rooms, RoomConnections connections, TimeProvider clock, ILogger<RoomExpiryService> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var removed = rooms.RemoveExpired(clock.GetUtcNow(), connections.Forget);
            if (removed > 0) log.LogInformation("Removed {Count} idle rooms", removed);
        }
    }
}
