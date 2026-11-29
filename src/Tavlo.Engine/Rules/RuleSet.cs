using System.Text.Json;

namespace Tavlo.Engine.Rules;

/// <summary>The common rule-set envelope (spec §6.3): { formatVersion, game, name, options }.</summary>
public sealed record RuleSet(int FormatVersion, string Game, string Name, JsonElement Options)
{
    public const int CurrentFormatVersion = 1;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static RuleSet FromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new FormatException("A rule set must be a JSON object.");
        int version = root.TryGetProperty("formatVersion", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;
        string game = root.TryGetProperty("game", out var g) && g.ValueKind == JsonValueKind.String ? g.GetString()! : "";
        string name = root.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String ? nm.GetString()! : "";
        JsonElement options = root.TryGetProperty("options", out var o) ? o.Clone() : EmptyObject();
        return new RuleSet(version, game, name, options);
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static JsonElement EmptyObject() => JsonDocument.Parse("{}").RootElement.Clone();
}
