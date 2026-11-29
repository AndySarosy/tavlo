using Tavlo.Engine.Cards;

namespace Tavlo.Engine.Blackjack;

public sealed record HandValue(int Total, bool IsSoft, bool IsBlackjack, bool IsBust)
{
    /// <summary>A two-card 21 on a split hand counts as 21, not blackjack.</summary>
    public static HandValue Of(IReadOnlyList<Card> cards, bool isSplitHand = false)
    {
        int total = 0, aces = 0;
        foreach (var c in cards)
        {
            if (c.Rank == Rank.Ace) { aces++; total += 1; }
            else total += Math.Min((int)c.Rank, 10);
        }
        bool soft = aces > 0 && total + 10 <= 21;
        if (soft) total += 10;
        bool blackjack = !isSplitHand && cards.Count == 2 && total == 21;
        return new HandValue(total, soft, blackjack, total > 21);
    }

    public static int CardValue(Card c) => c.Rank == Rank.Ace ? 11 : Math.Min((int)c.Rank, 10);
}
