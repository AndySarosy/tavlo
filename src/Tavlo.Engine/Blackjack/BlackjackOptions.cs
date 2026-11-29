using System.Text.Json;
using Tavlo.Engine.Rules;

namespace Tavlo.Engine.Blackjack;

public sealed record BlackjackOptions(
    int Decks = 6,
    string BlackjackPays = "3:2",
    bool DealerHitsSoft17 = false,
    bool DoubleAnyTwo = true,
    int MaxSplits = 1,
    bool Surrender = false,
    int StartingStack = 1000,
    int MinBet = 10)
{
    public static RuleSet BuiltIn() =>
        new(RuleSet.CurrentFormatVersion, BlackjackGame.Type, "Blackjack",
            JsonSerializer.SerializeToElement(new BlackjackOptions(), RuleSet.Json));

    /// <summary>Reads options; missing fields take defaults. Throws FormatException on invalid input.</summary>
    public static BlackjackOptions From(JsonElement options)
    {
        var errors = Validate(options);
        if (errors.Count > 0) throw new FormatException(string.Join(" ", errors));
        return Read(options);
    }

    private static BlackjackOptions Read(JsonElement options) =>
        options.Deserialize<BlackjackOptions>(RuleSet.Json) ?? new BlackjackOptions();

    private enum Kind { Int, Bool, Text }

    private static readonly Dictionary<string, Kind> Fields = new(StringComparer.Ordinal)
    {
        ["decks"] = Kind.Int,
        ["blackjackPays"] = Kind.Text,
        ["dealerHitsSoft17"] = Kind.Bool,
        ["doubleAnyTwo"] = Kind.Bool,
        ["maxSplits"] = Kind.Int,
        ["surrender"] = Kind.Bool,
        ["startingStack"] = Kind.Int,
        ["minBet"] = Kind.Int,
    };

    public static IReadOnlyList<string> Validate(JsonElement options)
    {
        if (options.ValueKind != JsonValueKind.Object) return ["options must be an object."];

        var errors = new List<string>();
        foreach (var p in options.EnumerateObject())
        {
            if (!Fields.TryGetValue(p.Name, out var kind)) { errors.Add($"Unknown option '{p.Name}'."); continue; }
            bool ok = kind switch
            {
                Kind.Bool => p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                Kind.Int => p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out _),
                _ => p.Value.ValueKind == JsonValueKind.String,
            };
            if (!ok) errors.Add($"Option '{p.Name}' has the wrong type.");
        }
        if (errors.Count > 0) return errors;

        var o = Read(options);
        if (o.Decks is < 1 or > 8) errors.Add("decks must be between 1 and 8.");
        if (o.BlackjackPays is not ("3:2" or "6:5")) errors.Add("blackjackPays must be 3:2 or 6:5.");
        if (o.MaxSplits is < 0 or > 3) errors.Add("maxSplits must be between 0 and 3.");
        if (o.StartingStack is < 1 or > 1_000_000) errors.Add("startingStack must be between 1 and 1,000,000.");
        if (o.MinBet < 1) errors.Add("minBet must be at least 1.");
        else if (o.MinBet > o.StartingStack) errors.Add("minBet can't be more than startingStack.");
        if (o.Surrender) errors.Add("surrender isn't supported yet.");
        return errors;
    }
}
