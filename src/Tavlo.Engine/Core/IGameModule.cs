using System.Text.Json;
using System.Text.Json.Serialization;
using Tavlo.Engine.Random;
using Tavlo.Engine.Rules;

namespace Tavlo.Engine.Core;

public readonly record struct SeatId(int Value)
{
    public override string ToString() => Value.ToString();
}

/// <summary>Mutable per-room game state, owned by the room and changed only through its module.</summary>
public abstract class GameState;

/// <summary>A client's request to act. Serialized with a "type" discriminator; derived types are registered in Task 4.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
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
