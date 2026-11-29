namespace Tavlo.Engine.Tests.Blackjack;

public class HandValueTests
{
    [Theory]
    [InlineData("AS KH", 21, true, true, false)]
    [InlineData("AS AH 9D", 21, true, false, false)]
    [InlineData("KS QH 5D", 25, false, false, true)]
    [InlineData("AS 6H", 17, true, false, false)]
    [InlineData("AS 6H 10D", 17, false, false, false)]
    [InlineData("AS AH AD AC", 14, true, false, false)]
    [InlineData("10S 5H 6D", 21, false, false, false)]
    [InlineData("JS QH", 20, false, false, false)]
    public void Of_Computes(string cards, int total, bool soft, bool bj, bool bust) {
        var v = HandValue.Of(CardNotation.Parse(cards));
        Assert.Equal((total, soft, bj, bust), (v.Total, v.IsSoft, v.IsBlackjack, v.IsBust));
    }

    [Fact] public void SplitHand_TwoCard21_NotBlackjack() =>
        Assert.False(HandValue.Of(CardNotation.Parse("AS KH"), isSplitHand: true).IsBlackjack);
}
