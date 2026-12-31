using System.Text.Json.Serialization;

namespace IsekaiSim;

/// <summary>What a spirit is made of: time, fire, silence. See data/concepts.</summary>
public sealed class ConceptDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Color { get; init; } = "#c9c5d2";
    /// <summary>Changes for everyone who is a part of it, once per tier.</summary>
    public Dictionary<Stat, double> Effects { get; init; } = [];
    /// <summary>What it knows by itself: the first from tier 1 on, the second from tier 2 on, and so on.</summary>
    public List<string> Skills { get; init; } = [];
    /// <summary>Kinds of mana and landscapes in which its parts are found most often.</summary>
    public List<string> Mana { get; init; } = [];
    public List<string> Biomes { get; init; } = [];
    public double Weight { get; init; } = 1;
    /// <summary>Deeds that a creature must have done before a spirit of this concept offers it a contract.</summary>
    public Dictionary<Deed, double> Seeks { get; init; } = [];
    /// <summary>What such a contract costs.</summary>
    public PriceDef? Price { get; init; }
    [JsonIgnore] public int Number { get; internal set; }
}

/// <summary>
/// Spirits stand for concepts. There is one spirit of time in this world and one of fire, but each of them has split itself so often
/// that its parts are everywhere. Parts that meet become one, large ones let small ones go, and only one can ever be whole.
/// Elementals are something else: pieces of the planes of fire, water, earth and wind that came through a gate.
/// </summary>
public sealed partial class World
{
    /// <summary>The planes that elementals come from, by their kind of mana.</summary>
    public static readonly string[] Planes = ["fire", "water", "earth", "wind"];
    public int Reunions { get; private set; }
    public int GatesOpened { get; private set; }

    /// <summary>Gives a being of ideas or elements what it is made of. For all others nothing happens.</summary>
    private void GiveNature(Creature c, int tile)
    {
        if (c.Species.Conceptual && Content.Concepts.Count > 0) TakeConcept(c, PickConcept(tile));
        else if (c.Species.Planar)
        {
            var kind = KindAt(tile);
            if (kind == null || !Planes.Contains(kind.Id)) kind = Rng.Pick(Content.ManaKinds.Where(m => Planes.Contains(m.Id)).DefaultIfEmpty(Content.ManaKinds.FirstOrDefault()).ToList()!);
            if (kind != null) (c.Attunement, c.AttunementStrength) = (kind, 1);
        }
    }

    private ConceptDef PickConcept(int tile)
    {
        var (mana, land) = (KindAt(tile)?.Id, BiomeAt(tile)?.Id);
        double total = 0;
        var chosen = Content.Concepts[0];
        foreach (var k in Content.Concepts)
        {
            double weight = k.Weight * (mana != null && k.Mana.Contains(mana) ? 5 : 1) * (land != null && k.Biomes.Contains(land) ? 3 : 1);
            total += weight;
            if (Rng.Chance(weight / total)) chosen = k;
        }
        return chosen;
    }

    private void TakeConcept(Creature c, ConceptDef k)
    {
        // What it knew as a part of something else does not belong to it any more.
        if (c.Concept is { } was && was != k) c.Skills.RemoveAll(s => s.Source == SkillSource.Species && was.Skills.Contains(s.Def.Id) && !c.Species.SkillDefs.Contains(s.Def));
        c.Concept = k;
        for (int i = 0; i < k.Skills.Count && i < c.Species.Tier; i++)
            if (Content.Skills.Find(s => s.Id == k.Skills[i]) is { } def) Give(c, def, SkillSource.Species, 1 + c.Species.Tier);
        c.SkillsChanged();
    }

    /// <summary>True if there already is one of a form that can exist only once: one whole spirit per concept, one sovereign per plane.</summary>
    private bool Taken(Creature c, SpeciesDef form) => form.OnlyOne && Creatures.Concat(_newborn).Any(o => o != c && o.Alive && (o.Species == form || o.EvolvingTo?.Target == form) && o.Concept == c.Concept && (form.Planar ? o.Attunement == c.Attunement : true));

    /// <summary>A spirit that feels another part of itself goes there, and the larger one takes the smaller one in.</summary>
    private bool SeekItself(Creature c)
    {
        if (!c.Adult || c.Master != null || c.EvolvingTo != null) return false;
        Creature? other = null;
        int near = int.MaxValue; // it feels itself across the whole floor
        foreach (var o in Creatures)
        {
            if (o == c || o.Concept != c.Concept || !o.Alive || o.Master != null || o.EvolvingTo != null || o.SealedUntil > 0) continue;
            // On its own floor it feels itself clearly, further away only like a draught under a door.
            int floors = Math.Abs(o.Floor - c.Floor), d = Dist(o.X, o.Y % FloorHeight, c.X, c.Y % FloorHeight) + 300 * floors;
            if (floors > 3 || floors > 0 && !Bears(o.Floor, ManaNeed(c))) continue;
            if (d < near) (other, near) = (o, d);
        }
        if (other == null) return false;
        if (near >= 300 && !Rng.Chance(0.1)) return false;
        if (near <= 2 && !other.Hidden) { Reunite(c, other); return true; }
        if (near <= 15 && (other.Goal is Goal.Wander or Goal.Idle)) SetGoal(other, Goal.Rest); // the other one feels it too, and waits
        return TravelTo(c, other.X, other.Y, 40000);
    }

    private void Reunite(Creature a, Creature b)
    {
        var (large, small) = a.TotalLevel > b.TotalLevel || a.TotalLevel == b.TotalLevel && a.Id < b.Id ? (a, b) : (b, a);
        Reunions++;
        large.Deeds[(int)Deed.Reunited] += 1 + small.Deeds[(int)Deed.Reunited];
        large.CoreSize += small.CoreSize * 0.6;
        // It does not learn what the other knew. It remembers it.
        foreach (var s in small.Skills.Where(s => s.Def.Rarity != Rarity.Unique && s.Source != SkillSource.Species && s.Def.Allowed[large.Species.Index] && !large.Knows(s.Def.Id)).ToList())
            if (large.SlotsUsed < large.Slots) Give(large, s.Def, SkillSource.Remembered, Math.Max(1, s.Level / 2));
        GainXp(large, 12 + small.TotalLevel * 9);
        large.Log(TickCount, $"Became one with {small.FullName}, another part of {large.Concept!.Name.ToLowerInvariant()}");
        if (small.Species.Tier >= 2 || small.Notable && small.TotalLevel >= Math.Max(7, _fame))
            Record(News("reunion", 3), $"{large.FullName} and {small.FullName} have met, and remembered that they are both {large.Concept.Name.ToLowerInvariant()}. Only one of them has left", large);
        Show("evolve", large.X, large.Y, large.Attunement);
        Vanish(small);
    }

    /// <summary>Leaves the world without dying: no body, no mourning.</summary>
    private void Vanish(Creature c)
    {
        c.LifeLog.Add((TickCount, "Became part of something larger"));
        c.CoreSize = 0;
        foreach (var i in c.Items) Drop(i, c.X, c.Y);
        c.Items.Clear();
        c.Rejoined = true;
        Die(c, "becoming whole");
    }

    /// <summary>Large spirits let small parts of themselves go, so that the concept is never gone from the world.</summary>
    private void SpiritDay()
    {
        if (Content.Concepts.Count == 0) return;
        foreach (var c in Creatures.Where(c => c.Alive && c.Concept != null && c.Species.Tier >= 2 && c.Master == null && c.EvolvingTo == null).ToList())
        {
            int parts = Creatures.Count(o => o.Alive && o.Concept == c.Concept), all = Creatures.Count(o => o.Alive && o.Concept != null);
            if (parts >= 4 + c.Species.Tier || all > 40 * Room || c.Energy < c.MaxEnergy * 0.6 || !Rng.Chance(0.05)) continue;
            c.Energy *= 0.7;
            Part(c, RandomNear(c.X, c.Y, 5));
            c.Log(TickCount, $"Let go of a small part of itself");
        }
    }

    private Creature? Part(Creature of, int tile)
    {
        var form = of.Species;
        while (form.Offspring != "" && Content.Species.Find(s => s.Id == form.Offspring) is { } less && less.Tier < form.Tier) form = less;
        if (form == of.Species && form.Tier > 0) form = Content.Species.Find(s => s.Lineage == of.Species.Lineage && s.Tier == 0) ?? form;
        var c = Spawn(form, tile, special: false);
        TakeConcept(c, of.Concept!);
        c.LifeLog.Clear();
        c.Log(TickCount, $"Was let go by {of.FullName}");
        c.MotherId = of.Id; c.MotherName = of.FullName;
        return c;
    }

    private int RandomNear(int x, int y, int reach)
    {
        for (int i = 0; i < 30; i++)
        {
            int nx = x + Rng.Between(-reach, reach), ny = y + Rng.Between(-reach, reach);
            if (Open(nx, ny) && FloorOf(ny) == FloorOf(y)) return ny * W + nx;
        }
        return y * W + x;
    }

    /// <summary>A concept cannot be killed. If its whole spirit falls, it falls into pieces.</summary>
    private void Shatter(Creature c)
    {
        int n = Rng.Between(4, 6);
        for (int i = 0; i < n; i++) Part(c, RandomNear(c.X, c.Y, 6));
        Record(Importance.Historic, $"{c.FullName}, {c.Kind}, has fallen, and {c.Concept!.Name.ToLowerInvariant()} did not end. {n} small lights fly apart, and none of them remembers being one", c);
    }

    private void BecameWhole(Creature c)
    {
        if (c.Concept != null) Record(Importance.Historic, $"All that was scattered has come together. {c.FullName} is no longer a spirit of {c.Concept.Name.ToLowerInvariant()}. It is {c.Concept.Name}", c);
        else if (c.Species.Planar && c.Attunement != null) Record(Importance.Historic, $"The plane of {c.Attunement.Name.ToLowerInvariant()} has a sovereign on this side. {c.FullName} has put on a crown that nobody made", c);
    }
}
