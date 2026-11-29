using Tavlo.Engine.Core;

namespace Tavlo.Engine.Rules;

public sealed record ValidationResult(bool IsValid, IReadOnlyList<string> Errors)
{
    public static readonly ValidationResult Valid = new(true, Array.Empty<string>());
    public static ValidationResult From(IReadOnlyList<string> errors) => errors.Count == 0 ? Valid : new(false, errors);
}

public static class RuleSetValidator
{
    public static ValidationResult Validate(RuleSet rs, GameRegistry registry)
    {
        if (rs.FormatVersion != RuleSet.CurrentFormatVersion)
            return ValidationResult.From([$"formatVersion {rs.FormatVersion} isn't supported (expected {RuleSet.CurrentFormatVersion})."]);
        if (!registry.Has(rs.Game))
            return ValidationResult.From([$"Game '{rs.Game}' isn't supported."]);
        return registry.Get(rs.Game).ValidateOptions(rs.Options);
    }
}
