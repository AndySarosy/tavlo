namespace Tavlo.Engine.Cards;

/// <summary>Space-separated card tokens: rank (2-10 J Q K A) + suit letter (C D H S), e.g. "AS 10H KD".</summary>
public static class CardNotation
{
    public static IReadOnlyList<Card> Parse(string s) =>
        s.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(ParseOne).ToList();

    public static Card ParseOne(string token)
    {
        if (token.Length < 2) throw new FormatException($"Bad card token '{token}'.");
        var suit = char.ToUpperInvariant(token[^1]) switch
        {
            'C' => Suit.Clubs, 'D' => Suit.Diamonds, 'H' => Suit.Hearts, 'S' => Suit.Spades,
            _ => throw new FormatException($"Bad suit in card token '{token}'."),
        };
        var r = token[..^1].ToUpperInvariant();
        Rank rank = r switch
        {
            "J" => Rank.Jack, "Q" => Rank.Queen, "K" => Rank.King, "A" => Rank.Ace,
            _ when int.TryParse(r, out var n) && n is >= 2 and <= 10 => (Rank)n,
            _ => throw new FormatException($"Bad rank in card token '{token}'."),
        };
        return new Card(rank, suit);
    }

    public static string Format(Card c)
    {
        var rank = c.Rank switch
        {
            Rank.Jack => "J", Rank.Queen => "Q", Rank.King => "K", Rank.Ace => "A",
            _ => ((int)c.Rank).ToString(),
        };
        var suit = c.Suit switch { Suit.Clubs => 'C', Suit.Diamonds => 'D', Suit.Hearts => 'H', _ => 'S' };
        return rank + suit;
    }
}
