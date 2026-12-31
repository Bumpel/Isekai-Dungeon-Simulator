namespace IsekaiSim;

/// <summary>Small deterministic random generator. Same seed, same world, on every machine.</summary>
public sealed class Rng(ulong seed)
{
    private ulong _s = seed;
    public ulong State => _s;

    public ulong NextU64()
    {
        ulong z = _s += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
    public double NextDouble() => (NextU64() >> 11) * (1.0 / (1UL << 53));
    /// <summary>Integer from 0 up to but not including n.</summary>
    public int Next(int n) => (int)(NextU64() % (ulong)n);
    /// <summary>Integer from a to b, both included.</summary>
    public int Between(int a, int b) => a + Next(b - a + 1);
    public double Range(double a, double b) => a + (b - a) * NextDouble();
    public bool Chance(double p) => NextDouble() < p;
    /// <summary>Bell-shaped value around 0, always within -1 to 1.</summary>
    public double Bell() => (NextDouble() + NextDouble() + NextDouble()) / 1.5 - 1.0;
    public T Pick<T>(IReadOnlyList<T> list) => list[Next(list.Count)];
}
