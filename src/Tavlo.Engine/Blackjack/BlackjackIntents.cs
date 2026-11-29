using Tavlo.Engine.Core;

namespace Tavlo.Engine.Blackjack;

/// <summary>
/// Blackjack intents. Nested in a static class so <c>Double</c> doesn't collide with <see cref="System.Double"/>.
/// JSON discriminators ("placeBet", "hit", …) are registered on <see cref="GameIntent"/>.
/// </summary>
public static class BlackjackIntents
{
    public sealed record PlaceBet(int Amount) : GameIntent;
    public sealed record Hit : GameIntent;
    public sealed record Stand : GameIntent;
    public sealed record Double : GameIntent;
    public sealed record Split : GameIntent;
    /// <summary>Host only.</summary>
    public sealed record NextRound : GameIntent;
    /// <summary>Host only.</summary>
    public sealed record Rebuy(SeatId Target) : GameIntent;

    /// <summary>The JSON "type" name of an intent, e.g. "hit".</summary>
    public static string NameOf(GameIntent intent) => intent switch
    {
        PlaceBet => "placeBet",
        Hit => "hit",
        Stand => "stand",
        Double => "double",
        Split => "split",
        NextRound => "nextRound",
        Rebuy => "rebuy",
        _ => throw new ArgumentOutOfRangeException(nameof(intent)),
    };
}
