using System.Text.Json;
using Tavlo.Engine.Blackjack;
using Tavlo.Engine.Core;
using Tavlo.Engine.Random;
using Tavlo.Engine.Rules;
using Tavlo.Server.Rooms;

namespace Tavlo.Server.Tests;

public sealed class ManualClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Records seat calls so room behaviour can be checked without a real game.</summary>
public sealed class RecordingModule : IGameModule
{
    public sealed class State : GameState { }
    public List<string> Calls { get; } = new();
    public string GameType => "recording";
    public ValidationResult ValidateOptions(JsonElement options) => ValidationResult.Valid;
    public GameState Start(RuleSet rules, IReadOnlyList<SeatId> seats, IRandomSource rng) {
        Calls.Add("start:" + string.Join(",", seats.Select(s => s.Value)));
        return new State();
    }
    public ApplyResult Apply(GameState state, SeatId actor, GameIntent intent, bool actorIsHost) => ApplyResult.Success;
    public IReadOnlyList<GameIntent> LegalIntents(GameState state, SeatId seat) => [];
    public object ViewFor(GameState state, SeatId? seat) => new { };
    public void AddSeat(GameState state, SeatId seat) => Calls.Add($"add:{seat.Value}");
    public void RemoveSeat(GameState state, SeatId seat) => Calls.Add($"remove:{seat.Value}");
}

public class RoomTests
{
    private static Room NewRoom() => new("BCDF", new SeededRandomSource(1), new ManualClock());

    [Fact] public void Code_FourCharsFromAlphabet() {
        var rng = new SeededRandomSource(7);
        for (int i = 0; i < 200; i++) {
            var code = RoomCodeGenerator.Next(rng);
            Assert.Equal(4, code.Length);
            Assert.All(code, c => Assert.Contains(c, RoomCodeGenerator.Alphabet));
        }
        Assert.DoesNotContain(RoomCodeGenerator.Alphabet, c => "AEIOUY".Contains(c));
    }

    [Fact] public void FirstJoin_IsHost() {
        var room = NewRoom();
        var host = room.Join("Andy");
        var guest = room.Join("Sam");
        Assert.True(host.IsHost);
        Assert.False(guest.IsHost);
        Assert.Equal(host.Id, room.HostSeat);
        Assert.NotEqual(host.Id, guest.Id);
    }

    [Fact] public void Join_UpToEight_NinthThrowsRoomFull() {
        var room = NewRoom();
        for (int i = 1; i <= 8; i++) room.Join($"P{i}");
        var ex = Assert.Throws<RoomFullException>(() => room.Join("P9"));
        Assert.Equal("This room is full.", ex.Message);
        Assert.Equal(8, room.Seats.Count);
    }

    [Fact] public void Join_DuplicateName_GetsSuffix() {
        var room = NewRoom();
        Assert.Equal("Sam", room.Join("Sam").DisplayName);
        Assert.Equal("Sam (2)", room.Join("Sam").DisplayName);
        Assert.Equal("sam (3)", room.Join("sam").DisplayName);   // matching is case-insensitive; the typed spelling is kept
    }

    // Spec §6.1: a guest gets their seat back "by re-entering their name and the code".
    [Fact] public void Join_SameNameAsDisconnectedSeat_ReclaimsIt() {
        var room = NewRoom();
        var module = new RecordingModule();
        room.Join("Andy"); var sam = room.Join("Sam");
        room.StartGame(BlackjackOptions.BuiltIn(), module, new SeededRandomSource(1));
        room.SetConnected(sam.Id, false);
        var back = room.Join(" sam ");
        Assert.Equal(sam.Id, back.Id);
        Assert.Equal("Sam", back.DisplayName);
        Assert.Equal(sam.Token, back.Token);
        Assert.True(back.Connected);
        Assert.Equal(2, room.Seats.Count);
        Assert.DoesNotContain(module.Calls, c => c.StartsWith("add:"));
    }

    [Fact] public void Join_ReclaimWorksWhenRoomIsFull() {
        var room = NewRoom();
        for (int i = 1; i <= 8; i++) room.Join($"P{i}");
        room.SetConnected(room.Seats[7].Id, false);
        Assert.Equal(room.Seats[7].Id, room.Join("P8").Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTU")]   // 21 chars
    public void Join_TrimsName_RejectsEmptyOrOver20Chars(string name) {
        var room = NewRoom();
        Assert.Throws<ArgumentException>(() => room.Join(name));
        Assert.Empty(room.Seats);
    }

    [Fact] public void Join_TrimsWhitespace() =>
        Assert.Equal("Sam", NewRoom().Join("  Sam  ").DisplayName);

    [Fact] public void Join_TokenIs32BytesBase64Url() {
        var seat = NewRoom().Join("Sam");
        Assert.Equal(43, seat.Token.Length);   // 32 bytes, base64url without padding
        Assert.DoesNotContain(seat.Token, c => c is '+' or '/' or '=');
    }

    [Fact] public void Rejoin_WithSeatToken_RestoresSameSeat() {
        var room = NewRoom();
        room.Join("Andy");
        var sam = room.Join("Sam");
        room.SetConnected(sam.Id, false);
        var back = room.Rejoin(sam.Token);
        Assert.NotNull(back);
        Assert.Equal(sam.Id, back!.Id);
        Assert.Equal("Sam", back.DisplayName);
        Assert.Equal(2, room.Seats.Count);
    }

    [Fact] public void Rejoin_UnknownToken_ReturnsNull() =>
        Assert.Null(NewRoom().Rejoin("not-a-token"));

    [Fact] public void Join_AfterGameStarted_CallsModuleAddSeat() {
        var room = NewRoom();
        var module = new RecordingModule();
        var a = room.Join("Andy"); var b = room.Join("Sam");
        room.StartGame(BlackjackOptions.BuiltIn(), module, new SeededRandomSource(1));
        Assert.Equal($"start:{a.Id.Value},{b.Id.Value}", module.Calls[0]);
        var c = room.Join("Lee");
        Assert.Equal($"add:{c.Id.Value}", module.Calls[1]);
        Assert.NotNull(room.State);
        Assert.Same(module, room.Module);
    }

    [Fact] public void Kick_CallsModuleRemoveSeat_AndInvalidatesToken() {
        var room = NewRoom();
        var module = new RecordingModule();
        room.Join("Andy"); var sam = room.Join("Sam");
        room.StartGame(BlackjackOptions.BuiltIn(), module, new SeededRandomSource(1));
        room.Kick(sam.Id);
        Assert.Contains($"remove:{sam.Id.Value}", module.Calls);
        Assert.Null(room.Rejoin(sam.Token));
        Assert.Single(room.Seats);
    }

    [Fact] public void Kick_Host_Throws() {
        var room = NewRoom();
        var host = room.Join("Andy");
        Assert.Throws<InvalidOperationException>(() => room.Kick(host.Id));
    }

    [Fact] public void Kick_FreesASpotForANewJoin() {
        var room = NewRoom();
        for (int i = 1; i <= 8; i++) room.Join($"P{i}");
        room.Kick(room.Seats[^1].Id);
        var n = room.Join("New");
        Assert.DoesNotContain(room.Seats.Take(7), s => s.Id == n.Id);
    }

    [Fact] public void SetConnected_UpdatesSeat() {
        var room = NewRoom();
        var sam = room.Join("Sam");
        Assert.True(room.Seats[0].Connected);
        room.SetConnected(sam.Id, false);
        Assert.False(room.Seats[0].Connected);
    }
}
