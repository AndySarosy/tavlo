using Tavlo.Engine.Random;

namespace Tavlo.Server.Rooms;

public static class RoomCodeGenerator
{
    /// <summary>Consonants only (no vowels, no Y), so codes can't spell words.</summary>
    public const string Alphabet = "BCDFGHJKLMNPQRSTVWXZ";
    public const int Length = 4;

    public static string Next(IRandomSource rng) =>
        string.Create(Length, rng, static (span, r) =>
        {
            for (int i = 0; i < span.Length; i++) span[i] = Alphabet[r.Next(Alphabet.Length)];
        });
}
