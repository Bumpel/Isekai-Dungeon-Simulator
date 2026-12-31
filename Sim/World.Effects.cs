namespace IsekaiSim;

public sealed partial class World
{
    /// <summary>Something worth seeing: the name of the effect, where it happened, and the kind of mana behind it.</summary>
    public readonly record struct Effect(long Number, string Id, int X, int Y, ManaDef? Kind);
    /// <summary>The latest effects, for display only. They have no influence on the world.</summary>
    public List<Effect> Effects { get; } = [];
    private long _effectNumber;

    /// <summary>Known names: hit, burst, heal, levelup, evolve, death, rise, lightning, bless, curse, summon, quake.</summary>
    internal void Show(string id, int x, int y, ManaDef? kind = null)
    {
        if (Effects.Count >= 160) Effects.RemoveRange(0, 80);
        Effects.Add(new Effect(++_effectNumber, id, x, y, kind));
    }
}
