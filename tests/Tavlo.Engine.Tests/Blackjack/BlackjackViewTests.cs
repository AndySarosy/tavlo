using BJ = Tavlo.Engine.Blackjack.BlackjackIntents;
using static Tavlo.Engine.Tests.Blackjack.BlackjackGameTests;

namespace Tavlo.Engine.Tests.Blackjack;

public class BlackjackViewTests
{
    private static (BlackjackGame g, BlackjackState st) DealtTwoSeats(string cards) => Dealt(cards);

    [Fact] public void HoleCard_HiddenInAllViews_DuringPlayerTurns() {
        var (g, st) = DealtTwoSeats("9C 9H 7C KD 8S 10D");   // hole card 10D
        var json = JsonSerializer.Serialize(g.ViewFor(st, null)) + JsonSerializer.Serialize(g.ViewFor(st, S1))
                 + JsonSerializer.Serialize(g.ViewFor(st, S2));
        Assert.DoesNotContain("10D", json);
        Assert.Contains("??", json);
        var table = Assert.IsType<BlackjackTableView>(g.ViewFor(st, null));
        Assert.Equal(["7C", "??"], table.DealerCards);
        Assert.Null(table.DealerTotal);
    }

    [Fact] public void HoleCard_RevealedAfterDealerTurn() {
        var (g, st) = DealtTwoSeats("9C 9H 7C KD 8S 10D");
        Ok(g.Apply(st, S1, new BJ.Stand(), false));
        Ok(g.Apply(st, S2, new BJ.Stand(), false));
        var table = Assert.IsType<BlackjackTableView>(g.ViewFor(st, null));
        Assert.Equal(["7C", "10D"], table.DealerCards);
        Assert.Equal(17, table.DealerTotal);
        Assert.Equal("settled", table.Phase);
        Assert.Equal(10, table.LastResults![1]);
        Assert.Equal(0, table.LastResults![2]);    // 17 vs 17 pushes
    }

    [Fact] public void SeatView_LegalActions_OnlyForCurrentSeat() {
        var (g, st) = DealtTwoSeats("9C 9H 7C KD 8S 10D");
        var v1 = Assert.IsType<BlackjackSeatView>(g.ViewFor(st, S1));
        var v2 = Assert.IsType<BlackjackSeatView>(g.ViewFor(st, S2));
        Assert.Equal(["hit", "stand", "double"], v1.LegalActions);
        Assert.Empty(v2.LegalActions);
        Assert.Equal(1, v1.Seat);
        Assert.Equal(1, v1.Table.CurrentSeat);
    }

    [Fact] public void TableView_SeatsShowCardsTotalsAndBets() {
        var (g, st) = DealtTwoSeats("9C 9H 7C KD 8S 10D");
        var table = (BlackjackTableView)g.ViewFor(st, null);
        Assert.Equal("playerTurns", table.Phase);
        var s1 = table.Seats.Single(x => x.Seat == 1);
        Assert.Equal(990, s1.Stack);
        Assert.Equal(["9C", "KD"], s1.Hands[0].Cards);
        Assert.Equal(19, s1.Hands[0].Total);
        Assert.Equal(10, s1.Hands[0].Bet);
        Assert.False(s1.Hands[0].Done);
        Assert.Null(table.LastResults);
        Assert.Equal(10, table.MinBet);
    }

    [Fact] public void BettingView_OffersPlaceBet_AndShowsPendingBet() {
        var (g, st) = Start2("9C 9H 7C KD 8S 10D");
        Bet(g, st, S1, 25);
        var v1 = (BlackjackSeatView)g.ViewFor(st, S1);
        var v2 = (BlackjackSeatView)g.ViewFor(st, S2);
        Assert.Empty(v1.LegalActions);
        Assert.Equal(["placeBet"], v2.LegalActions);
        Assert.Equal(25, v1.Table.Seats.Single(x => x.Seat == 1).Bet);
        Assert.Empty(v1.Table.DealerCards);
    }
}
