namespace Tavlo.Engine.Tests.Cards;

public class ShoeTests
{
    [Fact] public void NewShoe_SixDecks_Has312UniqueCountedCards() {
        var shoe = new Shoe(6, new SeededRandomSource(1));
        Assert.Equal(312, shoe.Remaining);
        var cards = Enumerable.Range(0, 312).Select(_ => shoe.Draw()).ToList();
        Assert.Equal(52, cards.Distinct().Count());
        Assert.All(cards.GroupBy(c => c), g => Assert.Equal(6, g.Count()));
    }

    [Fact] public void SameSeed_SameOrder() {
        var a = new Shoe(1, new SeededRandomSource(42));
        var b = new Shoe(1, new SeededRandomSource(42));
        Assert.Equal(Enumerable.Range(0, 52).Select(_ => a.Draw()), Enumerable.Range(0, 52).Select(_ => b.Draw()));
    }

    [Fact] public void NeedsReshuffle_After75PercentDealt() {
        var shoe = new Shoe(1, new SeededRandomSource(1));
        for (int i = 0; i < 38; i++) shoe.Draw();
        Assert.False(shoe.NeedsReshuffle);
        shoe.Draw();                       // 39 of 52 dealt = 75%
        Assert.True(shoe.NeedsReshuffle);
    }

    [Fact] public void Reshuffle_RestoresFullShoe() {
        var shoe = new Shoe(1, new SeededRandomSource(1));
        for (int i = 0; i < 40; i++) shoe.Draw();
        shoe.Reshuffle();
        Assert.Equal(52, shoe.Remaining);
        Assert.False(shoe.NeedsReshuffle);
    }

    [Fact] public void FromOrder_DrawsTopFirst() {
        var shoe = Shoe.FromOrder(CardNotation.Parse("AS 10H 5D"));
        Assert.Equal(new Card(Rank.Ace, Suit.Spades), shoe.Draw());
        Assert.Equal(new Card(Rank.Ten, Suit.Hearts), shoe.Draw());
    }

    [Fact] public void FromOrder_NeverNeedsReshuffle() {
        var shoe = Shoe.FromOrder(CardNotation.Parse("AS 10H 5D 2C"));
        shoe.Draw(); shoe.Draw(); shoe.Draw(); shoe.Draw();
        Assert.False(shoe.NeedsReshuffle);
    }
}
