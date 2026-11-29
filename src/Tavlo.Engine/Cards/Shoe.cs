using Tavlo.Engine.Random;

namespace Tavlo.Engine.Cards;

/// <summary>A multi-deck shoe. Index 0 of the internal list is the top card.</summary>
public sealed class Shoe
{
    private readonly List<Card> _cards = new();
    private readonly int _decks;
    private readonly IRandomSource? _rng;
    private int _dealt;

    public Shoe(int decks, IRandomSource rng)
    {
        if (decks < 1) throw new ArgumentOutOfRangeException(nameof(decks));
        _decks = decks;
        _rng = rng;
        Reshuffle();
    }

    private Shoe(IEnumerable<Card> topFirst)
    {
        _cards.AddRange(topFirst);
    }

    /// <summary>A shoe with a fixed order, for tests. It never reports NeedsReshuffle.</summary>
    public static Shoe FromOrder(IEnumerable<Card> topFirst) => new(topFirst);

    public int Remaining => _cards.Count - _dealt;

    public bool NeedsReshuffle => _rng is not null && _dealt * 4 >= _cards.Count * 3;

    public Card Draw()
    {
        if (Remaining == 0) throw new InvalidOperationException("The shoe is empty.");
        return _cards[_dealt++];
    }

    public void Reshuffle()
    {
        if (_rng is null) return;
        _cards.Clear();
        for (int d = 0; d < _decks; d++)
            foreach (var suit in Enum.GetValues<Suit>())
                foreach (var rank in Enum.GetValues<Rank>())
                    _cards.Add(new Card(rank, suit));
        for (int i = _cards.Count - 1; i > 0; i--)
        {
            int j = _rng.Next(i + 1);
            (_cards[i], _cards[j]) = (_cards[j], _cards[i]);
        }
        _dealt = 0;
    }
}
