using System.Text.Json;
using System.Text.Json.Serialization;
using Tavlo.Engine.Random;
using Tavlo.Engine.Rules;

namespace Tavlo.Engine.Core;

/// <summary>A seat number. Serialized as a plain JSON number.</summary>
[JsonConverter(typeof(SeatIdJsonConverter))]
public readonly record struct SeatId(int Value)
{
    public override string ToString() => Value.ToString();
}

public sealed class SeatIdJsonConverter : JsonConverter<SeatId>
{
    public override SeatId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetInt32());
    public override void Write(Utf8JsonWriter writer, SeatId value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Value);
}

/// <summary>Mutable per-room game state, owned by the room and changed only through its module.</summary>
public abstract class GameState;

/// <summary>A client's request to act. Serialized with a "type" discriminator.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Blackjack.BlackjackIntents.PlaceBet), "placeBet")]
[JsonDerivedType(typeof(Blackjack.BlackjackIntents.Hit), "hit")]
[JsonDerivedType(typeof(Blackjack.BlackjackIntents.Stand), "stand")]
[JsonDerivedType(typeof(Blackjack.BlackjackIntents.Double), "double")]
[JsonDerivedType(typeof(Blackjack.BlackjackIntents.Split), "split")]
[JsonDerivedType(typeof(Blackjack.BlackjackIntents.NextRound), "nextRound")]
[JsonDerivedType(typeof(Blackjack.BlackjackIntents.Rebuy), "rebuy")]
public abstract record GameIntent;

public sealed record ApplyResult(bool Ok, string? Error)
{
    public static readonly ApplyResult Success = new(true, null);
    public static ApplyResult Fail(string error) => new(false, error);
}

public interface IGameModule
{
    string GameType { get; }
    ValidationResult ValidateOptions(JsonElement options);
    GameState Start(RuleSet rules, IReadOnlyList<SeatId> seats, IRandomSource rng);
    /// <summary>Mutates <paramref name="state"/> only when the result is Ok.</summary>
    ApplyResult Apply(GameState state, SeatId actor, GameIntent intent, bool actorIsHost);
    IReadOnlyList<GameIntent> LegalIntents(GameState state, SeatId seat);
    /// <summary>null seat = table view (public information only).</summary>
    object ViewFor(GameState state, SeatId? seat);
    void AddSeat(GameState state, SeatId seat);
    void RemoveSeat(GameState state, SeatId seat);
}
