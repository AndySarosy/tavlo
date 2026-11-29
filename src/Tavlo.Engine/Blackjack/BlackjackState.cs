using Tavlo.Engine.Cards;
using Tavlo.Engine.Core;

namespace Tavlo.Engine.Blackjack;

public enum BlackjackPhase { Betting, PlayerTurns, DealerTurn, Settled }

public sealed class BlackjackHand
{
    internal readonly List<Card> CardList = new();
    public IReadOnlyList<Card> Cards => CardList;
    public int Bet { get; internal set; }
    public bool Done { get; internal set; }
    public bool Doubled { get; internal set; }
    public bool IsSplit { get; internal set; }
    /// <summary>True once the hand's bet has been paid out or taken (blackjacks are paid at once).</summary>
    internal bool Resolved { get; set; }
    public HandValue Value => HandValue.Of(CardList, IsSplit);
}

public sealed class BlackjackSeat
{
    internal readonly List<BlackjackHand> HandList = new();
    public int Stack { get; internal set; }
    /// <summary>This round's opening bet; 0 when the seat hasn't bet.</summary>
    public int Bet { get; internal set; }
    public IReadOnlyList<BlackjackHand> Hands => HandList;
    public bool SittingOut { get; internal set; }
    internal int SplitsUsed { get; set; }
    internal int StackAtRoundStart { get; set; }
}

public sealed class BlackjackState : GameState
{
    internal BlackjackState(BlackjackOptions options, Shoe shoe)
    {
        Options = options;
        Shoe = shoe;
    }

    public BlackjackOptions Options { get; }
    internal Shoe Shoe { get; }
    public int ShoeRemaining => Shoe.Remaining;

    public BlackjackPhase Phase { get; internal set; } = BlackjackPhase.Betting;

    internal readonly SortedDictionary<SeatId, BlackjackSeat> SeatMap = new(Comparer<SeatId>.Create((a, b) => a.Value.CompareTo(b.Value)));
    /// <summary>Seats in turn order (ascending seat number).</summary>
    public IReadOnlyDictionary<SeatId, BlackjackSeat> Seats => SeatMap;

    internal readonly List<Card> DealerList = new();
    public IReadOnlyList<Card> DealerCards => DealerList;
    public bool HoleRevealed { get; internal set; }

    public SeatId? CurrentSeat { get; internal set; }
    public int CurrentHandIndex { get; internal set; }

    internal readonly Dictionary<SeatId, int> Results = new();
    /// <summary>Net chip change per seat for the last settled round; empty until a round settles.</summary>
    public IReadOnlyDictionary<SeatId, int> LastResults => Results;
}
