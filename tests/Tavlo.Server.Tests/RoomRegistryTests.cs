using Tavlo.Engine.Random;
using Tavlo.Server.Rooms;

namespace Tavlo.Server.Tests;

public class RoomRegistryTests
{
    private static (RoomRegistry reg, ManualClock clock) NewRegistry() {
        var clock = new ManualClock();
        return (new RoomRegistry(new SeededRandomSource(3), clock), clock);
    }

    [Fact] public void Create_SeatsHost_AndCanBeFound() {
        var (reg, _) = NewRegistry();
        var room = reg.Create("Andy", out var host);
        Assert.True(host.IsHost);
        Assert.Equal("Andy", host.DisplayName);
        Assert.Same(room, reg.Find(room.Code));
    }

    [Fact] public void Create_ManyRooms_UniqueCodes() {
        var (reg, _) = NewRegistry();
        var codes = Enumerable.Range(0, 300).Select(i => reg.Create("H", out _).Code).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact] public void Find_IsCaseInsensitive() {
        var (reg, _) = NewRegistry();
        var room = reg.Create("Andy", out _);
        Assert.Same(room, reg.Find(room.Code.ToLowerInvariant()));
        Assert.Null(reg.Find("ZZZZ1"));
    }

    [Fact] public void RemoveExpired_KeepsRoomsWithAConnectedSeat() {
        var (reg, clock) = NewRegistry();
        var room = reg.Create("Andy", out _);
        clock.Now += TimeSpan.FromHours(3);
        Assert.Equal(0, reg.RemoveExpired(clock.Now));
        Assert.NotNull(reg.Find(room.Code));
    }

    [Fact] public void RemoveExpired_DropsRoomIdle30Minutes() {
        var (reg, clock) = NewRegistry();
        var room = reg.Create("Andy", out var host);
        room.SetConnected(host.Id, false);
        clock.Now += TimeSpan.FromMinutes(29);
        Assert.Equal(0, reg.RemoveExpired(clock.Now));
        clock.Now += TimeSpan.FromMinutes(1);
        Assert.Equal(1, reg.RemoveExpired(clock.Now));
        Assert.Null(reg.Find(room.Code));
    }

    [Fact] public void RemoveExpired_KeepsRoomWithATableScreen() {
        var (reg, clock) = NewRegistry();
        var room = reg.Create("Andy", out var host);
        room.SetConnected(host.Id, false);
        room.TableScreenConnected();
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(0, reg.RemoveExpired(clock.Now));
    }
}
