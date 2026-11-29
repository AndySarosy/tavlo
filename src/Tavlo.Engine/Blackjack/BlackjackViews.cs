using Tavlo.Engine.Cards;
using Tavlo.Engine.Core;

namespace Tavlo.Engine.Blackjack;

/// <summary>Public table state. The dealer's hole card is "??" and DealerTotal is null until it's revealed.</summary>
public sealed record BlackjackTableView(
    string Phase,
    IReadOnlyList<string> DealerCards,
    int? DealerTotal,
    IReadOnlyList<SeatPublic> Seats,
    int? CurrentSeat,
    IReadOnlyDictionary<int, int>? LastResults,
    int CurrentHandIndex,
    int MinBet);

/// <summary>Bet is this round's opening bet (0 before betting).</summary>
public sealed record SeatPublic(int Seat, int Stack, IReadOnlyList<HandPublic> Hands, bool SittingOut, int Bet);

public sealed record HandPublic(IReadOnlyList<string> Cards, int Total, int Bet, bool Done);

/// <summary>What one seat sees: the table plus the actions it may take right now.</summary>
public sealed record BlackjackSeatView(BlackjackTableView Table, int Seat, IReadOnlyList<string> LegalActions);

internal static class BlackjackViews
{
    public const string HiddenCard = "??";

    public static BlackjackTableView Table(BlackjackState s)
    {
        var dealer = s.DealerCards
            .Select((c, i) => i == 1 && !s.HoleRevealed ? HiddenCard : CardNotation.Format(c))
            .ToList();
        int? dealerTotal = s.HoleRevealed && s.DealerCards.Count > 0 ? HandValue.Of(s.DealerCards).Total : null;

        var seats = s.Seats.Select(kv => new SeatPublic(
            kv.Key.Value,
            kv.Value.Stack,
            kv.Value.Hands.Select(h => new HandPublic(h.Cards.Select(CardNotation.Format).ToList(), h.Value.Total, h.Bet, h.Done)).ToList(),
            kv.Value.SittingOut,
            kv.Value.Bet)).ToList();

        var results = s.Phase == BlackjackPhase.Settled
            ? s.LastResults.ToDictionary(kv => kv.Key.Value, kv => kv.Value)
            : null;

        return new BlackjackTableView(
            PhaseName(s.Phase), dealer, dealerTotal, seats, s.CurrentSeat?.Value, results, s.CurrentHandIndex, s.Options.MinBet);
    }

    public static BlackjackSeatView Seat(BlackjackGame game, BlackjackState s, SeatId seat) =>
        new(Table(s), seat.Value, game.LegalIntents(s, seat).Select(BlackjackIntents.NameOf).ToList());

    private static string PhaseName(BlackjackPhase p) => p switch
    {
        BlackjackPhase.Betting => "betting",
        BlackjackPhase.PlayerTurns => "playerTurns",
        BlackjackPhase.DealerTurn => "dealerTurn",
        _ => "settled",
    };
}
