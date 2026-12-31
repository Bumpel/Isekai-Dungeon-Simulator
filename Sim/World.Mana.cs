namespace IsekaiSim;

/// <summary>Kinds of mana: where they flow, what they do, and how creatures become attuned to them.</summary>
public sealed partial class World
{
    /// <summary>Per tile: 0 for pure mana, otherwise the number of the kind plus 1.</summary>
    public int[] ManaKind { get; private set; } = [];
    private List<string> _manaIds = [];
    public ManaDef? KindAt(int tile) => ManaKind[tile] == 0 ? null : Content.ManaKinds[ManaKind[tile] - 1];

    /// <summary>The dead do not follow anyone into the light.</summary>
    private bool Shuns(Creature c, int tile) => c.Species.Undead && KindAt(tile) is { UndeadHarmPerDay: > 0.3 };

    /// <summary>Decides the kind of a new ley line. The world or floor can prefer some kinds.</summary>
    private int PickManaKind(FloorDef f)
    {
        var wanted = f.ManaKinds ?? Def.ManaKinds;
        double total = wanted.GetValueOrDefault("pure", Def.PureMana);
        int chosen = 0;
        for (int i = 0; i < Content.ManaKinds.Count; i++)
        {
            double weight = wanted.Count > 0 ? wanted.GetValueOrDefault(Content.ManaKinds[i].Id) : Content.ManaKinds[i].Weight;
            if (weight <= 0) continue;
            total += weight;
            if (Rng.Chance(weight / total)) chosen = i + 1;
        }
        return chosen;
    }

    /// <summary>Called whenever a creature thinks: what the mana around it does to body and soul.</summary>
    private void FeelMana(Creature c)
    {
        int tile = c.Y * W + c.X, kind = ManaKind[tile];
        var zone = kind == 0 ? null : Content.ManaKinds[kind - 1];
        var biome = BiomeAt(tile);
        if (biome != null && c.Person == null && c.Species.Evolutions.Count > 0)
        {
            if (c.LandDays.Length != Content.Biomes.Count) { var old = c.LandDays; Array.Resize(ref old, Content.Biomes.Count); c.LandDays = old; }
            c.LandDays[biome.Number] += c.ThinkSpan / (double)Def.TicksPerDay;
        }
        double thin = Thinness(c);
        if (zone != c.Zone || biome != c.Biome || thin != c.ThinAir)
        {
            c.ThinAir = thin;
            c.Zone = zone;
            c.Biome = biome;
            Renew(c);
        }
        FeelPlace(c);
        FeelMood(c);
        if (zone == null) return;
        double days = c.ThinkSpan / (double)Def.TicksPerDay;
        bool attuned = c.Attunement == zone;
        double harm = c.Species.Undead ? zone.UndeadHarmPerDay : attuned ? 0 : zone.HarmPerDay * (1 - Math.Min(1, zone.Id == "fire" ? c.Mod(Stat.FireResistance) : 0));
        if (harm > 0 && !c.IsGuardian)
        {
            if (c.Species.Undead) c.LastHurt = TickCount; // what burns does not heal
            c.Hp -= c.MaxHp * harm * days;
            if (c.Hp <= 0) { Die(c, $"{zone.Name.ToLowerInvariant()} mana"); return; }
        }
        if (c.Dwell.Length < Content.ManaKinds.Count) { var d = c.Dwell; Array.Resize(ref d, Content.ManaKinds.Count); c.Dwell = d; }
        c.Dwell[zone.Index] += days * (Mana[tile] + WaveHere(c)) * c.Species.ManaAffinity;
        if (attuned)
        {
            if (c.AttunementStrength >= 1) return;
            double before = c.AttunementEffect;
            c.AttunementStrength = Math.Min(1, c.AttunementStrength + days * 0.03 * c.Species.ManaAffinity);
            if (c.AttunementEffect != before) Renew(c);
            return;
        }
        if (c.Species.Planar) return; // it does not become something else, it is that
        double needed = c.Attunement == null ? Def.AttuneDays : Math.Max(Def.AttuneDays, c.Dwell[c.Attunement.Index] * 2);
        if (c.Dwell[zone.Index] >= needed) Attune(c, zone, 0.4, $"Became attuned to {zone.Name.ToLowerInvariant()} mana");
    }

    private void Attune(Creature c, ManaDef kind, double strength, string text)
    {
        c.Attunement = kind;
        c.AttunementStrength = strength;
        AttunementStats[kind.Id] = AttunementStats.GetValueOrDefault(kind.Id) + 1;
        c.Log(TickCount, text);
        Renew(c);
    }

    /// <summary>Recalculates a creature and keeps its wounds as they are.</summary>
    private static void Renew(Creature c)
    {
        double hurt = Math.Max(0, c.MaxHp - c.Hp);
        c.SkillsChanged();
        c.Hp = Math.Clamp(c.MaxHp - hurt, Math.Min(c.MaxHp, 0.1), c.MaxHp);
    }
    public Dictionary<string, int> AttunementStats { get; } = [];

    /// <summary>Attuned creatures with enough magic find the spell of their element.</summary>
    private void DiscoverElement(Creature c)
    {
        if (c.Attunement?.SkillDef is not { } def || c.AttunementStrength < 0.5 || c.Magic < 6 || c.Knows(def.Id) || KnowsOrOutgrew(c, def)) return;
        if (Give(c, def, SkillSource.Attuned)) Announce(c, def, "learned {0} from its element");
    }

    private int[] _elements = [];

    /// <summary>How many belong to each element. Counted once a day.</summary>
    private void CountElements()
    {
        _elements = new int[Content.ManaKinds.Count];
        foreach (var c in Creatures) if (c.Attunement is { } m && m.Index < _elements.Length) _elements[m.Index]++;
    }

    private void InheritMana(Creature c, Creature mother, Creature father)
    {
        var from = mother.AttunementStrength >= father.AttunementStrength ? mother : father;
        if (from.Attunement == null) return;
        // Where half of the world already burns, the next ones are born with some ideas of their own.
        if (_elements.Length > from.Attunement.Index && _elements[from.Attunement.Index] > Creatures.Count * 0.25 && Rng.Chance(0.6)) return;
        double strength = mother.Attunement == father.Attunement ? (mother.AttunementStrength + father.AttunementStrength) / 2 * 0.9 : from.AttunementStrength * 0.5;
        if (strength < 0.1) return;
        c.Attunement = from.Attunement;
        c.AttunementStrength = strength;
        c.SkillsChanged();
    }
}
