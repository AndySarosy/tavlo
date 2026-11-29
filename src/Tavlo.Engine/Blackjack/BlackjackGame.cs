using System.Globalization;
using System.Text.Json;
using Tavlo.Engine.Cards;
using Tavlo.Engine.Core;
using Tavlo.Engine.Random;
using Tavlo.Engine.Rules;
using static Tavlo.Engine.Blackjack.BlackjackIntents;

namespace Tavlo.Engine.Blackjack;

public sealed class BlackjackGame : IGameModule
{
    public const string Type = "blackjack";
    public string GameType => Type;

    public ValidationResult ValidateOptions(JsonElement options) => ValidationResult.From(BlackjackOptions.Validate(options));

    public GameState Start(RuleSet rules, IReadOnlyList<SeatId> seats, IRandomSource rng)
    {
        var options = BlackjackOptions.From(rules.Options);
        return Create(options, seats, new Shoe(options.Decks, rng));
    }

    /// <summary>Test hook: start with a stacked shoe.</summary>
    public GameState StartWithShoe(RuleSet rules, IReadOnlyList<SeatId> seats, Shoe shoe) =>
        Create(BlackjackOptions.From(rules.Options), seats, shoe);

    private static BlackjackState Create(BlackjackOptions options, IReadOnlyList<SeatId> seats, Shoe shoe)
    {
        var s = new BlackjackState(options, shoe);
        foreach (var id in seats) s.SeatMap[id] = NewSeat(options);
        return s;
    }

    private static BlackjackSeat NewSeat(BlackjackOptions o) => new() { Stack = o.StartingStack, StackAtRoundStart = o.StartingStack };

    // ---------------------------------------------------------------- Apply

    public ApplyResult Apply(GameState state, SeatId actor, GameIntent intent, bool actorIsHost)
    {
        var s = (BlackjackState)state;
        return intent switch
        {
            PlaceBet b => PlaceBetOn(s, actor, b.Amount),
            Hit => OnTurn(s, actor, h => CanHit(h), (seat, h) => DoHit(s, h)),
            Stand => OnTurn(s, actor, _ => null, (seat, h) => h.Done = true),
            BlackjackIntents.Double => OnTurn(s, actor, h => CanDouble(s, s.SeatMap[actor], h), (seat, h) => DoDouble(s, seat, h)),
            Split => OnTurn(s, actor, h => CanSplit(s, s.SeatMap[actor], h), (seat, h) => DoSplit(s, seat)),
            NextRound => actorIsHost ? StartNextRound(s) : ApplyResult.Fail("Only the host can start the next round"),
            Rebuy r => actorIsHost ? DoRebuy(s, r.Target) : ApplyResult.Fail("Only the host can rebuy"),
            _ => ApplyResult.Fail("That isn't a blackjack action"),
        };
    }

    private static ApplyResult PlaceBetOn(BlackjackState s, SeatId actor, int amount)
    {
        if (s.Phase != BlackjackPhase.Betting) return ApplyResult.Fail("Betting is closed");
        if (!s.SeatMap.TryGetValue(actor, out var seat)) return ApplyResult.Fail("You're not seated");
        if (seat.SittingOut) return ApplyResult.Fail("You're sitting out this round");
        if (seat.Bet > 0) return ApplyResult.Fail("You've already bet");
        if (amount < s.Options.MinBet || amount > seat.Stack)
            return ApplyResult.Fail($"Bet must be between {N(s.Options.MinBet)} and {N(seat.Stack)}");

        seat.Stack -= amount;
        seat.Bet = amount;
        DealIfAllBet(s);
        return ApplyResult.Success;
    }

    private static string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Validates that it's the actor's turn and the check passes, then mutates and advances.</summary>
    private static ApplyResult OnTurn(BlackjackState s, SeatId actor, Func<BlackjackHand, string?> check, Action<BlackjackSeat, BlackjackHand> act)
    {
        if (s.Phase != BlackjackPhase.PlayerTurns || s.CurrentSeat != actor) return ApplyResult.Fail("Not your turn");
        var seat = s.SeatMap[actor];
        var hand = seat.HandList[s.CurrentHandIndex];
        if (check(hand) is { } error) return ApplyResult.Fail(error);
        act(seat, hand);
        Advance(s);
        return ApplyResult.Success;
    }

    private static string? CanHit(BlackjackHand h) => h.Done ? "That hand is finished" : null;

    private static string? CanDouble(BlackjackState s, BlackjackSeat seat, BlackjackHand h)
    {
        if (h.CardList.Count != 2) return "You can only double on your first two cards";
        if (!s.Options.DoubleAnyTwo && h.Value.Total is < 9 or > 11) return "You can only double on 9, 10 or 11";
        if (seat.Stack < h.Bet) return "Not enough chips to double";
        return null;
    }

    private static string? CanSplit(BlackjackState s, BlackjackSeat seat, BlackjackHand h)
    {
        if (h.CardList.Count != 2 || h.CardList[0].Rank != h.CardList[1].Rank) return "You can only split a pair";
        if (seat.SplitsUsed >= s.Options.MaxSplits) return "No more splits allowed";
        if (seat.Stack < h.Bet) return "Not enough chips to split";
        return null;
    }

    private static void DoHit(BlackjackState s, BlackjackHand h)
    {
        h.CardList.Add(s.Shoe.Draw());
        if (h.Value.Total >= 21) h.Done = true;
    }

    private static void DoDouble(BlackjackState s, BlackjackSeat seat, BlackjackHand h)
    {
        seat.Stack -= h.Bet;
        h.Bet *= 2;
        h.Doubled = true;
        h.CardList.Add(s.Shoe.Draw());
        h.Done = true;
    }

    private static void DoSplit(BlackjackState s, BlackjackSeat seat)
    {
        var first = seat.HandList[s.CurrentHandIndex];
        var moved = first.CardList[1];
        first.CardList.RemoveAt(1);
        first.IsSplit = true;
        var second = new BlackjackHand { Bet = first.Bet, IsSplit = true };
        second.CardList.Add(moved);
        seat.HandList.Insert(s.CurrentHandIndex + 1, second);
        seat.Stack -= first.Bet;
        seat.SplitsUsed++;

        bool aces = moved.Rank == Rank.Ace;
        foreach (var h in new[] { first, second })
        {
            h.CardList.Add(s.Shoe.Draw());
            if (aces || h.Value.Total >= 21) h.Done = true;
        }
    }

    private static ApplyResult StartNextRound(BlackjackState s)
    {
        if (s.Phase != BlackjackPhase.Settled) return ApplyResult.Fail("The round isn't over yet");
        if (s.Shoe.NeedsReshuffle) s.Shoe.Reshuffle();
        s.DealerList.Clear();
        s.HoleRevealed = false;
        s.Results.Clear();
        s.CurrentSeat = null;
        s.CurrentHandIndex = 0;
        foreach (var seat in s.SeatMap.Values)
        {
            seat.HandList.Clear();
            seat.Bet = 0;
            seat.SplitsUsed = 0;
            seat.SittingOut = false;
            seat.StackAtRoundStart = seat.Stack;
        }
        s.Phase = BlackjackPhase.Betting;
        return ApplyResult.Success;
    }

    private static ApplyResult DoRebuy(BlackjackState s, SeatId target)
    {
        if (!s.SeatMap.TryGetValue(target, out var seat)) return ApplyResult.Fail("No one is in that seat");
        if (seat.Stack >= s.Options.MinBet) return ApplyResult.Fail("Rebuy is only for players below the minimum bet");
        bool betInPlay = s.Phase != BlackjackPhase.Settled && seat.Bet > 0;
        if (betInPlay) return ApplyResult.Fail("Wait until the round is over");
        seat.Stack = s.Options.StartingStack;
        if (s.Phase == BlackjackPhase.Betting) seat.StackAtRoundStart = seat.Stack;
        return ApplyResult.Success;
    }

    // ---------------------------------------------------------------- Round flow

    /// <summary>Seats that must bet before the deal: active and able to cover the minimum.</summary>
    private static IEnumerable<BlackjackSeat> BettingSeats(BlackjackState s) =>
        s.SeatMap.Values.Where(x => !x.SittingOut && (x.Bet > 0 || x.Stack >= s.Options.MinBet));

    private static void DealIfAllBet(BlackjackState s)
    {
        if (s.Phase != BlackjackPhase.Betting) return;
        var bettors = BettingSeats(s).ToList();
        if (bettors.Count == 0 || bettors.Any(x => x.Bet == 0)) return;

        var inRound = s.SeatMap.Where(kv => kv.Value.Bet > 0).ToList();
        foreach (var (_, seat) in inRound)
            seat.HandList.Add(new BlackjackHand { Bet = seat.Bet });
        foreach (var (_, seat) in inRound) seat.HandList[0].CardList.Add(s.Shoe.Draw());
        s.DealerList.Add(s.Shoe.Draw());
        foreach (var (_, seat) in inRound) seat.HandList[0].CardList.Add(s.Shoe.Draw());
        s.DealerList.Add(s.Shoe.Draw());
        s.Phase = BlackjackPhase.PlayerTurns;

        int upValue = HandValue.CardValue(s.DealerList[0]);
        if (upValue >= 10 && HandValue.Of(s.DealerList).IsBlackjack)
        {
            s.HoleRevealed = true;
            foreach (var (_, seat) in inRound) seat.HandList[0].Done = true;
            Settle(s);
            return;
        }

        foreach (var (_, seat) in inRound)
        {
            var h = seat.HandList[0];
            if (!h.Value.IsBlackjack) continue;
            var (num, den) = s.Options.BlackjackPays == "6:5" ? (6, 5) : (3, 2);
            seat.Stack += h.Bet + h.Bet * num / den;
            h.Done = true;
            h.Resolved = true;
        }

        s.CurrentSeat = null;
        Advance(s);
    }

    /// <summary>Moves the turn to the next unfinished hand, or runs the dealer when none are left.</summary>
    private static void Advance(BlackjackState s)
    {
        if (s.Phase != BlackjackPhase.PlayerTurns) return;
        foreach (var (id, seat) in s.SeatMap)
        {
            if (s.CurrentSeat is { } cur && id.Value < cur.Value) continue;
            for (int i = 0; i < seat.HandList.Count; i++)
            {
                if (seat.HandList[i].Done) continue;
                s.CurrentSeat = id;
                s.CurrentHandIndex = i;
                return;
            }
        }
        s.CurrentSeat = null;
        s.CurrentHandIndex = 0;
        RunDealer(s);
    }

    private static void RunDealer(BlackjackState s)
    {
        s.Phase = BlackjackPhase.DealerTurn;
        s.HoleRevealed = true;
        bool anyLive = s.SeatMap.Values.SelectMany(x => x.HandList).Any(h => !h.Resolved && !h.Value.IsBust);
        if (anyLive)
        {
            while (true)
            {
                var v = HandValue.Of(s.DealerList);
                if (v.Total < 17 || (v.Total == 17 && v.IsSoft && s.Options.DealerHitsSoft17)) s.DealerList.Add(s.Shoe.Draw());
                else break;
            }
        }
        Settle(s);
    }

    private static void Settle(BlackjackState s)
    {
        var dealer = HandValue.Of(s.DealerList);
        foreach (var (id, seat) in s.SeatMap)
        {
            if (seat.Bet == 0) continue;
            foreach (var h in seat.HandList.Where(h => !h.Resolved))
            {
                var v = h.Value;
                if (v.IsBust) { }
                else if (dealer.IsBlackjack) { if (v.IsBlackjack) seat.Stack += h.Bet; }
                else if (dealer.IsBust || v.Total > dealer.Total) seat.Stack += h.Bet * 2;
                else if (v.Total == dealer.Total) seat.Stack += h.Bet;
                h.Resolved = true;
            }
            s.Results[id] = seat.Stack - seat.StackAtRoundStart;
        }
        s.CurrentSeat = null;
        s.Phase = BlackjackPhase.Settled;
    }

    // ---------------------------------------------------------------- Seats

    public void AddSeat(GameState state, SeatId seat)
    {
        var s = (BlackjackState)state;
        if (s.SeatMap.ContainsKey(seat)) return;
        var x = NewSeat(s.Options);
        x.SittingOut = s.Phase != BlackjackPhase.Betting;
        s.SeatMap[seat] = x;
    }

    public void RemoveSeat(GameState state, SeatId seat)
    {
        var s = (BlackjackState)state;
        if (!s.SeatMap.Remove(seat)) return;
        s.Results.Remove(seat);
        switch (s.Phase)
        {
            case BlackjackPhase.Betting:
                DealIfAllBet(s);
                break;
            case BlackjackPhase.PlayerTurns when s.CurrentSeat == seat:
                s.CurrentSeat = null;
                s.CurrentHandIndex = 0;
                Advance(s);
                break;
        }
    }

    public object ViewFor(GameState state, SeatId? seat)
    {
        var s = (BlackjackState)state;
        return seat is { } id ? BlackjackViews.Seat(this, s, id) : BlackjackViews.Table(s);
    }

    // ---------------------------------------------------------------- Legal intents

    public IReadOnlyList<GameIntent> LegalIntents(GameState state, SeatId seat)
    {
        var s = (BlackjackState)state;
        if (!s.SeatMap.TryGetValue(seat, out var x)) return [];
        if (s.Phase == BlackjackPhase.Betting)
            return !x.SittingOut && x.Bet == 0 && x.Stack >= s.Options.MinBet ? [new PlaceBet(s.Options.MinBet)] : [];
        if (s.Phase != BlackjackPhase.PlayerTurns || s.CurrentSeat != seat) return [];

        var h = x.HandList[s.CurrentHandIndex];
        var legal = new List<GameIntent> { new Hit(), new Stand() };
        if (CanDouble(s, x, h) is null) legal.Add(new BlackjackIntents.Double());
        if (CanSplit(s, x, h) is null) legal.Add(new Split());
        return legal;
    }
}
