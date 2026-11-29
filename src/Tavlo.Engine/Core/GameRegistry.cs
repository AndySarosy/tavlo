namespace Tavlo.Engine.Core;

public sealed class GameRegistry
{
    private readonly Dictionary<string, IGameModule> _modules = new(StringComparer.Ordinal);

    public void Register(IGameModule m) => _modules[m.GameType] = m;

    public IGameModule Get(string gameType) =>
        _modules.TryGetValue(gameType, out var m) ? m : throw new KeyNotFoundException($"Game '{gameType}' isn't registered.");

    public bool Has(string gameType) => _modules.ContainsKey(gameType);
}
