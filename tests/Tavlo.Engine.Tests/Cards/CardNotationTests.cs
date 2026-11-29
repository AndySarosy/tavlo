namespace Tavlo.Engine.Tests.Cards;

public class CardNotationTests
{
    [Fact] public void Parse_RoundTripsFormat() =>
        Assert.Equal("KC 10D 2H", string.Join(" ", CardNotation.Parse("KC 10D 2H").Select(CardNotation.Format)));

    [Fact] public void Parse_BadToken_Throws() => Assert.Throws<FormatException>(() => CardNotation.Parse("ZZ"));

    [Fact] public void Parse_AllRanksAndSuits() {
        var cards = CardNotation.Parse("2C 3D 4H 5S 6C 7D 8H 9S 10C JD QH KS AC");
        Assert.Equal(13, cards.Count);
        Assert.Equal(new Card(Rank.Jack, Suit.Diamonds), cards[9]);
        Assert.Equal(new Card(Rank.Ace, Suit.Clubs), cards[12]);
    }
}
