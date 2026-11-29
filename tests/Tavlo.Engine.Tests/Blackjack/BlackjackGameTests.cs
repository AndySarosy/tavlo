using BJ = Tavlo.Engine.Blackjack.BlackjackIntents;

namespace Tavlo.Engine.Tests.Blackjack;

public class BlackjackGameTests
{
    internal static readonly SeatId S1 = new(1), S2 = new(2), S3 = new(3);

    // Deal order: each seat one card, dealer up, each seat a second card, dealer hole, then draws in play order.
    internal static (BlackjackGame g, GameState st) Start(string cards, string optionsJson = "{}", params SeatId[] seats) {
        var g = new BlackjackGame();
        var rules = RuleSet.FromJson($$"""{"formatVersion":1,"game":"blackjack","name":"t","options":{{optionsJson}}}""");
        var st = g.StartWithShoe(rules, seats.Length == 0 ? [S1, S2] : seats, Shoe.FromOrder(CardNotation.Parse(cards)));
        return (g, st);
    }

    internal static (BlackjackGame g, GameState st) Start2(string cards, string optionsJson = "{}") => Start(cards, optionsJson);

    internal static void Ok(ApplyResult r) => Assert.True(r.Ok, r.Error);

    internal static void Bet(BlackjackGame g, GameState st, SeatId seat, int amount) =>
        Ok(g.Apply(st, seat, new BJ.PlaceBet(amount), actorIsHost: false));

    internal static (BlackjackGame g, BlackjackState s) Dealt(string cards, string optionsJson = "{}") {
        var (g, st) = Start2(cards, optionsJson);
        Bet(g, st, S1, 10); Bet(g, st, S2, 10);
        return (g, (BlackjackState)st);
    }

    private static string Cards(IReadOnlyList<Card> cards) => string.Join(" ", cards.Select(CardNotation.Format));

    [Fact] public void Start_AllSeatsGetStartingStack_PhaseBetting() {
        var (_, st) = Start2("9C 9H 7C KD 8S 10D");
        var s = (BlackjackState)st;
        Assert.Equal(BlackjackPhase.Betting, s.Phase);
        Assert.Equal(1000, s.Seats[S1].Stack);
        Assert.Equal(1000, s.Seats[S2].Stack);
        Assert.Empty(s.DealerCards);
    }

    [Fact] public void PlaceBet_BelowMinOrAboveStack_Rejected() {
        var (g, st) = Start2("9C 9H 7C KD 8S 10D");
        var low = g.Apply(st, S1, new BJ.PlaceBet(5), false);
        var high = g.Apply(st, S1, new BJ.PlaceBet(1001), false);
        Assert.False(low.Ok); Assert.False(high.Ok);
        Assert.Equal("Bet must be between 10 and 1,000", low.Error);
        var s = (BlackjackState)st;
        Assert.Equal(1000, s.Seats[S1].Stack);
        Assert.Equal(0, s.Seats[S1].Bet);
    }

    [Fact] public void PlaceBet_Twice_Rejected() {
        var (g, st) = Start2("9C 9H 7C KD 8S 10D");
        Bet(g, st, S1, 10);
        Assert.False(g.Apply(st, S1, new BJ.PlaceBet(10), false).Ok);
        Assert.Equal(990, ((BlackjackState)st).Seats[S1].Stack);
    }

    [Fact] public void AllBetsPlaced_DealsTwoEach_PhasePlayerTurns_CurrentSeatS1() {
        var (g, st) = Start2("9C 9H 7C KD 8S 10D");
        Bet(g, st, S1, 10);
        var s = (BlackjackState)st;
        Assert.Equal(BlackjackPhase.Betting, s.Phase);
        Bet(g, st, S2, 25);
        Assert.Equal(BlackjackPhase.PlayerTurns, s.Phase);
        Assert.Equal("9C KD", Cards(s.Seats[S1].Hands[0].Cards));
        Assert.Equal("9H 8S", Cards(s.Seats[S2].Hands[0].Cards));
        Assert.Equal("7C 10D", Cards(s.DealerCards));
        Assert.Equal(S1, s.CurrentSeat);
        Assert.Equal(0, s.CurrentHandIndex);
        Assert.Equal(975, s.Seats[S2].Stack);
        Assert.Equal(25, s.Seats[S2].Hands[0].Bet);
    }

    [Fact] public void PlayerBlackjack_PaysThreeToTwo_Immediately() {
        var (g, st) = Start2("AS 9H 7C KD 8S 10D");
        Bet(g, st, S1, 10); Bet(g, st, S2, 10);
        var s = (BlackjackState)st;
        Assert.Equal(1015, s.Seats[S1].Stack);
        Assert.True(s.Seats[S1].Hands[0].Done);
        Assert.Equal(S2, s.CurrentSeat);
    }

    [Fact] public void SixToFive_PaysTwelveOnTen() {
        var (_, s) = Dealt("AS 9H 7C KD 8S 10D", """{"blackjackPays":"6:5"}""");
        Assert.Equal(1012, s.Seats[S1].Stack);
    }

    [Fact] public void ThreeToTwo_RoundsDownOddBet() {
        var (g, st) = Start2("AS 9H 7C KD 8S 10D");
        Bet(g, st, S1, 15); Bet(g, st, S2, 10);
        Assert.Equal(1000 - 15 + 15 + 22, ((BlackjackState)st).Seats[S1].Stack);   // 15 * 1.5 = 22.5 -> 22
    }

    [Fact] public void DealerBlackjack_SettlesRound_PlayerBlackjackPushes() {
        var (_, s) = Dealt("AS 9H AC KD 8S KH");
        Assert.Equal(BlackjackPhase.Settled, s.Phase);
        Assert.Equal(1000, s.Seats[S1].Stack);
        Assert.Equal(990, s.Seats[S2].Stack);
        Assert.Equal(0, s.LastResults[S1]);
        Assert.Equal(-10, s.LastResults[S2]);
        Assert.Null(s.CurrentSeat);
    }

    [Fact] public void Hit_Bust_AdvancesToNextSeat() {
        var (g, s) = Dealt("10C 9H 7C 6D 8S 10D KS");
        Ok(g.Apply(s, S1, new BJ.Hit(), false));
        Assert.Equal("10C 6D KS", Cards(s.Seats[S1].Hands[0].Cards));
        Assert.True(s.Seats[S1].Hands[0].Done);
        Assert.Equal(S2, s.CurrentSeat);
    }

    [Fact] public void Hit_Under21_StaysOnSameHand() {
        var (g, s) = Dealt("10C 9H 7C 2D 8S 10D 3S");
        Ok(g.Apply(s, S1, new BJ.Hit(), false));
        Assert.False(s.Seats[S1].Hands[0].Done);
        Assert.Equal(S1, s.CurrentSeat);
    }

    [Fact] public void Double_DrawsOneCard_DoublesBet_EndsHand() {
        var (g, s) = Dealt("5C 9H 7C 6D 8S 10D 9S");
        Ok(g.Apply(s, S1, new BJ.Double(), false));
        var hand = s.Seats[S1].Hands[0];
        Assert.Equal("5C 6D 9S", Cards(hand.Cards));
        Assert.Equal(20, hand.Bet);
        Assert.True(hand.Doubled);
        Assert.True(hand.Done);
        Assert.Equal(980, s.Seats[S1].Stack);
        Assert.Equal(S2, s.CurrentSeat);
    }

    [Fact] public void Double_WithThreeCards_Rejected() {
        var (g, s) = Dealt("2C 9H 7C 3D 8S 10D 4S 5S");
        Ok(g.Apply(s, S1, new BJ.Hit(), false));
        Assert.False(g.Apply(s, S1, new BJ.Double(), false).Ok);
        Assert.Equal(3, s.Seats[S1].Hands[0].Cards.Count);
        Assert.Equal(10, s.Seats[S1].Hands[0].Bet);
        Assert.Equal(990, s.Seats[S1].Stack);
    }

    [Fact] public void Split_EqualRanks_CreatesTwoHands_PlaysFirstThenSecond() {
        var (g, s) = Dealt("8C 9H 7C 8D 8S 10D 3S 10H");
        Ok(g.Apply(s, S1, new BJ.Split(), false));
        var hands = s.Seats[S1].Hands;
        Assert.Equal(2, hands.Count);
        Assert.Equal("8C 3S", Cards(hands[0].Cards));
        Assert.Equal("8D 10H", Cards(hands[1].Cards));
        Assert.All(hands, h => Assert.Equal(10, h.Bet));
        Assert.Equal(980, s.Seats[S1].Stack);
        Assert.Equal((S1, 0), (s.CurrentSeat!.Value, s.CurrentHandIndex));
        Ok(g.Apply(s, S1, new BJ.Stand(), false));
        Assert.Equal((S1, 1), (s.CurrentSeat!.Value, s.CurrentHandIndex));
        Ok(g.Apply(s, S1, new BJ.Stand(), false));
        Assert.Equal(S2, s.CurrentSeat);
    }

    [Fact] public void Split_UnequalRanks_Rejected() {
        var (g, s) = Dealt("KC 9H 7C QD 8S 10D 3S 10H");
        Assert.False(g.Apply(s, S1, new BJ.Split(), false).Ok);
        Assert.Single(s.Seats[S1].Hands);
    }

    [Fact] public void Split_BeyondMaxSplits_Rejected() {
        var (g, s) = Dealt("8C 9H 7C 8D 8S 10D 8H 5S 2C");
        Ok(g.Apply(s, S1, new BJ.Split(), false));
        Assert.Equal("8C 8H", Cards(s.Seats[S1].Hands[0].Cards));
        Assert.False(g.Apply(s, S1, new BJ.Split(), false).Ok);
        Assert.Equal(2, s.Seats[S1].Hands.Count);
        Assert.Equal(980, s.Seats[S1].Stack);
    }

    [Fact] public void SplitAces_OneCardEach_BothDone() {
        var (g, s) = Dealt("AC 9H 7C AD 8S 10D KS 5H");
        Ok(g.Apply(s, S1, new BJ.Split(), false));
        var hands = s.Seats[S1].Hands;
        Assert.Equal("AC KS", Cards(hands[0].Cards));
        Assert.Equal("AD 5H", Cards(hands[1].Cards));
        Assert.All(hands, h => Assert.True(h.Done));
        Assert.Equal(980, s.Seats[S1].Stack);   // split 21 is not a blackjack: no immediate payout
        Assert.Equal(S2, s.CurrentSeat);
    }

    [Fact] public void Dealer_StandsOnSoft17_ByDefault() {
        var (g, s) = Dealt("10C 10H AC 9D 8S 6D 5S");
        Ok(g.Apply(s, S1, new BJ.Stand(), false));
        Ok(g.Apply(s, S2, new BJ.Stand(), false));
        Assert.Equal(BlackjackPhase.Settled, s.Phase);
        Assert.Equal("AC 6D", Cards(s.DealerCards));
        Assert.Equal(1010, s.Seats[S1].Stack);   // 19 beats 17
        Assert.Equal(1010, s.Seats[S2].Stack);   // 18 beats 17
    }

    [Fact] public void Dealer_HitsSoft17_WhenOptionSet() {
        var (g, s) = Dealt("10C 10H AC 9D 8S 6D 5S 9C", """{"dealerHitsSoft17":true}""");
        Ok(g.Apply(s, S1, new BJ.Stand(), false));
        Ok(g.Apply(s, S2, new BJ.Stand(), false));
        Assert.Equal("AC 6D 5S 9C", Cards(s.DealerCards));   // soft 17 -> 12 hard -> 21
        Assert.Equal(990, s.Seats[S1].Stack);
        Assert.Equal(990, s.Seats[S2].Stack);
    }

    [Fact] public void Dealer_Bust_PaysStandingHands() {
        var (g, s) = Dealt("10C 10H 6C 2D 8S 10D KS");
        Ok(g.Apply(s, S1, new BJ.Stand(), false));
        Ok(g.Apply(s, S2, new BJ.Stand(), false));
        Assert.Equal("6C 10D KS", Cards(s.DealerCards));
        Assert.Equal(1010, s.Seats[S1].Stack);   // 12 wins when the dealer busts
    }

    [Fact] public void Settle_WinPushLose_StacksCorrect() {
        var (g, st) = Start("10C 10H 7S 10D QC 8S 9S 8D", "{}", S1, S2, S3);
        Bet(g, st, S1, 10); Bet(g, st, S2, 10); Bet(g, st, S3, 10);
        foreach (var seat in new[] { S1, S2, S3 }) Ok(g.Apply(st, seat, new BJ.Stand(), false));
        var s = (BlackjackState)st;
        Assert.Equal(BlackjackPhase.Settled, s.Phase);
        Assert.Equal(1010, s.Seats[S1].Stack);   // 20 vs 18: win
        Assert.Equal(1000, s.Seats[S2].Stack);   // 18 vs 18: push
        Assert.Equal(990, s.Seats[S3].Stack);    // 16 vs 18: lose
        Assert.Equal(10, s.LastResults[S1]);
        Assert.Equal(0, s.LastResults[S2]);
        Assert.Equal(-10, s.LastResults[S3]);
    }

    [Fact] public void Apply_WhenNotYourTurn_RejectedAndStateUnchanged() {
        var (g, s) = Dealt("9C 9H 7C KD 8S 10D 2S");
        var before = (s.Seats[S2].Hands[0].Cards.Count, s.Seats[S2].Stack, s.CurrentSeat);
        var r = g.Apply(s, S2, new BJ.Hit(), false);
        Assert.False(r.Ok);
        Assert.Equal("Not your turn", r.Error);
        Assert.Equal(before, (s.Seats[S2].Hands[0].Cards.Count, s.Seats[S2].Stack, s.CurrentSeat));
        Assert.Equal(1, s.ShoeRemaining);
    }

    [Fact] public void Apply_StandTwice_SecondRejected() {
        var (g, s) = Dealt("9C 9H 7C KD 8S 10D");
        Ok(g.Apply(s, S1, new BJ.Stand(), false));
        Assert.False(g.Apply(s, S1, new BJ.Stand(), false).Ok);
        Assert.Equal(S2, s.CurrentSeat);
        Assert.False(s.Seats[S2].Hands[0].Done);
    }

    [Fact] public void NextRound_NonHost_Rejected() {
        var (g, s) = Dealt("AS 9H AC KD 8S KH");
        Assert.Equal(BlackjackPhase.Settled, s.Phase);
        Assert.False(g.Apply(s, S1, new BJ.NextRound(), actorIsHost: false).Ok);
        Assert.Equal(BlackjackPhase.Settled, s.Phase);
        Ok(g.Apply(s, S1, new BJ.NextRound(), actorIsHost: true));
        Assert.Equal(BlackjackPhase.Betting, s.Phase);
        Assert.Empty(s.DealerCards);
        Assert.Empty(s.Seats[S1].Hands);
        Assert.Empty(s.LastResults);
    }

    [Fact] public void NextRound_BeforeSettled_Rejected() {
        var (g, s) = Dealt("9C 9H 7C KD 8S 10D");
        Assert.False(g.Apply(s, S1, new BJ.NextRound(), actorIsHost: true).Ok);
        Assert.Equal(BlackjackPhase.PlayerTurns, s.Phase);
    }

    [Fact] public void Rebuy_OnlyWhenBelowMinBet_SetsToStartingStack() {
        var (g, st) = Start2("9C 9H AC KD 8S KH");
        Bet(g, st, S1, 1000); Bet(g, st, S2, 10);
        var s = (BlackjackState)st;
        Assert.Equal(BlackjackPhase.Settled, s.Phase);
        Assert.Equal(0, s.Seats[S1].Stack);
        Assert.False(g.Apply(s, S1, new BJ.Rebuy(S2), actorIsHost: true).Ok);   // S2 has 990
        Assert.False(g.Apply(s, S2, new BJ.Rebuy(S1), actorIsHost: false).Ok);  // host only
        Ok(g.Apply(s, S1, new BJ.Rebuy(S1), actorIsHost: true));
        Assert.Equal(1000, s.Seats[S1].Stack);
        Assert.Equal(990, s.Seats[S2].Stack);
    }

    [Fact] public void Betting_SkipsBrokeSeats_SoTheRoundCanDeal() {
        var (g, st) = Start2("9C 9H AC KD 8S KH 2C 3C 4C 5C 6C 7C");
        Bet(g, st, S1, 1000); Bet(g, st, S2, 10);
        var s = (BlackjackState)st;
        Ok(g.Apply(s, S1, new BJ.NextRound(), actorIsHost: true));
        Bet(g, st, S2, 10);                       // S1 has 0 chips and can't bet
        Assert.Equal(BlackjackPhase.PlayerTurns, s.Phase);
        Assert.Empty(s.Seats[S1].Hands);
    }

    [Fact] public void AddSeat_MidHand_SitsOutUntilNextRound() {
        var (g, s) = Dealt("9C 9H 7C KD 8S 10D");
        g.AddSeat(s, S3);
        Assert.True(s.Seats[S3].SittingOut);
        Assert.Empty(s.Seats[S3].Hands);
        Assert.Equal(1000, s.Seats[S3].Stack);
        Assert.Equal(S1, s.CurrentSeat);
        Assert.False(g.Apply(s, S3, new BJ.PlaceBet(10), false).Ok);
        Ok(g.Apply(s, S1, new BJ.Stand(), false));
        Ok(g.Apply(s, S2, new BJ.Stand(), false));
        Assert.Equal(BlackjackPhase.Settled, s.Phase);
        Assert.False(s.LastResults.ContainsKey(S3));
        Ok(g.Apply(s, S1, new BJ.NextRound(), actorIsHost: true));
        Assert.False(s.Seats[S3].SittingOut);
        Ok(g.Apply(s, S3, new BJ.PlaceBet(10), false));
    }

    [Fact] public void AddSeat_DuringBetting_CanBetThisRound() {
        var (g, st) = Start2("9C 9H 7C KD 8S 10D 2C 3C 4C");
        g.AddSeat(st, S3);
        var s = (BlackjackState)st;
        Assert.False(s.Seats[S3].SittingOut);
        Bet(g, st, S1, 10); Bet(g, st, S2, 10);
        Assert.Equal(BlackjackPhase.Betting, s.Phase);   // waits for S3
        Bet(g, st, S3, 10);
        Assert.Equal(BlackjackPhase.PlayerTurns, s.Phase);
    }

    [Fact] public void RemoveSeat_OnTheirTurn_AdvancesTurn() {
        var (g, s) = Dealt("9C 9H 7C KD 8S 10D");
        g.RemoveSeat(s, S1);
        Assert.False(s.Seats.ContainsKey(S1));
        Assert.Equal(S2, s.CurrentSeat);
        Assert.Equal(BlackjackPhase.PlayerTurns, s.Phase);
        Ok(g.Apply(s, S2, new BJ.Stand(), false));
        Assert.Equal(BlackjackPhase.Settled, s.Phase);
        Assert.False(s.LastResults.ContainsKey(S1));
    }

    [Fact] public void RemoveSeat_LastUnbetSeat_DealsTheRound() {
        var (g, st) = Start2("9C 9H 7C KD 8S 10D");
        Bet(g, st, S1, 10);
        g.RemoveSeat(st, S2);
        var s = (BlackjackState)st;
        Assert.Equal(BlackjackPhase.PlayerTurns, s.Phase);
        Assert.Equal(S1, s.CurrentSeat);
    }

    [Fact] public void LegalIntents_OnFirstTwoCards_IncludesHitStandDouble() {
        var (g, s) = Dealt("9C 9H 7C KD 8S 10D");
        var legal = g.LegalIntents(s, S1);
        Assert.Contains(legal, i => i is BJ.Hit);
        Assert.Contains(legal, i => i is BJ.Stand);
        Assert.Contains(legal, i => i is BJ.Double);
        Assert.DoesNotContain(legal, i => i is BJ.Split);
        Assert.Empty(g.LegalIntents(s, S2));
    }

    [Fact] public void LegalIntents_Pair_IncludesSplit() {
        var (g, s) = Dealt("8C 9H 7C 8D 8S 10D");
        Assert.Contains(g.LegalIntents(s, S1), i => i is BJ.Split);
    }

    [Fact] public void Intents_DeserializeFromTypeDiscriminator() {
        var bet = JsonSerializer.Deserialize<GameIntent>("""{"type":"placeBet","amount":25}""", RuleSet.Json);
        Assert.Equal(new BJ.PlaceBet(25), bet);
        Assert.IsType<BJ.Hit>(JsonSerializer.Deserialize<GameIntent>("""{"type":"hit"}""", RuleSet.Json));
        Assert.Equal(new BJ.Rebuy(S2), JsonSerializer.Deserialize<GameIntent>("""{"type":"rebuy","target":2}""", RuleSet.Json));
    }
}
