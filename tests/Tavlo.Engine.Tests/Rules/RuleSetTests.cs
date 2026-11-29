namespace Tavlo.Engine.Tests.Rules;

public class RuleSetTests
{
    private static GameRegistry Registry() {
        var r = new GameRegistry();
        r.Register(new BlackjackGame());
        return r;
    }

    private static void AssertInvalid(string json, string field) {
        var result = RuleSetValidator.Validate(RuleSet.FromJson(json), Registry());
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains(field, StringComparison.OrdinalIgnoreCase));
    }

    [Fact] public void BuiltIn_RoundTripsAndValidates() {
        var rs = RuleSet.FromJson(BlackjackOptions.BuiltIn().ToJson());
        Assert.Equal(1, rs.FormatVersion); Assert.Equal("blackjack", rs.Game); Assert.Equal("Blackjack", rs.Name);
        Assert.True(RuleSetValidator.Validate(rs, Registry()).IsValid);
    }

    [Fact] public void ToJson_UsesCamelCaseEnvelope() {
        var json = BlackjackOptions.BuiltIn().ToJson();
        Assert.Contains("\"formatVersion\":1", json);
        Assert.Contains("\"game\":\"blackjack\"", json);
        Assert.Contains("\"blackjackPays\":\"3:2\"", json);
    }

    [Fact] public void MissingOptions_TakeDefaults() {
        var rs = RuleSet.FromJson("""{"formatVersion":1,"game":"blackjack","name":"x","options":{"decks":2}}""");
        Assert.True(RuleSetValidator.Validate(rs, Registry()).IsValid);
        var o = BlackjackOptions.From(rs.Options);
        Assert.Equal(2, o.Decks);
        Assert.Equal(1000, o.StartingStack);
        Assert.Equal(10, o.MinBet);
    }

    [Fact] public void WrongFormatVersion_Invalid() =>
        AssertInvalid("""{"formatVersion":2,"game":"blackjack","name":"x","options":{}}""", "formatVersion");

    [Fact] public void UnknownGame_Invalid() =>
        AssertInvalid("""{"formatVersion":1,"game":"hearts","name":"x","options":{}}""", "hearts");

    [Fact] public void UnknownOption_Invalid() =>
        AssertInvalid("""{"formatVersion":1,"game":"blackjack","name":"x","options":{"jokers":true}}""", "jokers");

    [Fact] public void WrongOptionType_Invalid() =>
        AssertInvalid("""{"formatVersion":1,"game":"blackjack","name":"x","options":{"decks":"six"}}""", "decks");

    [Theory]
    [InlineData("""{"decks":0}""", "decks")]
    [InlineData("""{"decks":9}""", "decks")]
    [InlineData("""{"blackjackPays":"2:1"}""", "blackjackPays")]   // allowed: "3:2", "6:5"
    [InlineData("""{"startingStack":0}""", "startingStack")]
    [InlineData("""{"minBet":2000}""", "minBet")]                  // must be <= startingStack
    [InlineData("""{"maxSplits":4}""", "maxSplits")]               // allowed 0..3
    public void BadBlackjackOption_Invalid(string options, string field) =>
        AssertInvalid($$"""{"formatVersion":1,"game":"blackjack","name":"x","options":{{options}}}""", field);
}
