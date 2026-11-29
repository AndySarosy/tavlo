namespace Tavlo.Engine.Cards;

public enum Suit { Clubs, Diamonds, Hearts, Spades }

public enum Rank { Two = 2, Three, Four, Five, Six, Seven, Eight, Nine, Ten, Jack, Queen, King, Ace }

public sealed record Card(Rank Rank, Suit Suit)
{
    public override string ToString() => CardNotation.Format(this);
}
