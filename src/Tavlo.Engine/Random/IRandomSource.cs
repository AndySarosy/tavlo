using System.Security.Cryptography;

namespace Tavlo.Engine.Random;

public interface IRandomSource
{
    /// <summary>Uniform integer in [0, maxExclusive).</summary>
    int Next(int maxExclusive);
}

public sealed class CryptoRandomSource : IRandomSource
{
    public int Next(int maxExclusive) => RandomNumberGenerator.GetInt32(maxExclusive);
}

/// <summary>Deterministic source. For tests only — never used for live games.</summary>
public sealed class SeededRandomSource(int seed) : IRandomSource
{
    private readonly System.Random _random = new(seed);
    public int Next(int maxExclusive) => _random.Next(maxExclusive);
}
