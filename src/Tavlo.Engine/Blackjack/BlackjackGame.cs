using System.Text.Json;
using Tavlo.Engine.Core;
using Tavlo.Engine.Random;
using Tavlo.Engine.Rules;

namespace Tavlo.Engine.Blackjack;

public sealed class BlackjackGame : IGameModule
{
    public const string Type = "blackjack";
    public string GameType => Type;

    public ValidationResult ValidateOptions(JsonElement options) => ValidationResult.From(BlackjackOptions.Validate(options));

    public GameState Start(RuleSet rules, IReadOnlyList<SeatId> seats, IRandomSource rng) => throw new NotImplementedException();
    public ApplyResult Apply(GameState state, SeatId actor, GameIntent intent, bool actorIsHost) => throw new NotImplementedException();
    public IReadOnlyList<GameIntent> LegalIntents(GameState state, SeatId seat) => throw new NotImplementedException();
    public object ViewFor(GameState state, SeatId? seat) => throw new NotImplementedException();
    public void AddSeat(GameState state, SeatId seat) => throw new NotImplementedException();
    public void RemoveSeat(GameState state, SeatId seat) => throw new NotImplementedException();
}
