using System.Text.Json.Serialization;

namespace IsekaiSim;

public enum MoodRule
{
    None,
    /// <summary>Walls break and close. Happens once, when it begins.</summary>
    Quake,
    /// <summary>Nobody hunts anybody.</summary>
    Truce,
    /// <summary>Everybody can have young again at once.</summary>
    Bloom,
    /// <summary>Things that were lost lie on the ground in the morning.</summary>
    Riches,
    /// <summary>The dead get up.</summary>
    Restless,
    /// <summary>Everyone who can looks for the stairs.</summary>
    Flight,
    /// <summary>Those who are close to it change now.</summary>
    Change,
}

/// <summary>What comes over a whole floor for a few days, like weather over a land. See data/moods.</summary>
public sealed class MoodDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>For the chronicle. {0} is the name of the floor.</summary>
    public string Begins { get; init; } = "";
    public string Ends { get; init; } = "";
    public string Color { get; init; } = "#c9c5d2";
    public double Days { get; init; } = 4;
    public double Weight { get; init; } = 1;
    public int FromFloor { get; init; } = 1;
    /// <summary>Landscapes in which it is three times as common.</summary>
    public List<string> Biomes { get; init; } = [];
    /// <summary>For everyone on the floor, except those who like it.</summary>
    public Dictionary<Stat, double> Effects { get; init; } = [];
    /// <summary>Lineages, families or species that like it, and what it does for them.</summary>
    public List<string> LikedBy { get; init; } = [];
    public Dictionary<Stat, double> LikedEffects { get; init; } = [];
    /// <summary>How fast moss grows meanwhile.</summary>
    public double MossGrowth { get; init; } = 1;
    public MoodRule Rule { get; init; }
    [JsonIgnore] internal bool[] Likes = [];
}

public sealed class Mood
{
    public required MoodDef Def { get; init; }
    public int Floor { get; internal set; }
    public long Since { get; init; }
    public long Until { get; internal set; }
}

public sealed partial class World
{
    /// <summary>What is going on on whole floors right now.</summary>
    public List<Mood> Moods { get; } = [];
    /// <summary>How often each has happened.</summary>
    public Dictionary<string, int> MoodCount { get; } = [];

    public Mood? MoodOf(int floor)
    {
        foreach (var m in Moods) if (m.Floor == floor) return m;
        return null;
    }

    private double MoodMoss(int floor) => Moods.Count == 0 ? 1 : MoodOf(floor)?.Def.MossGrowth ?? 1;
    private bool Calm(int floor) => Moods.Count > 0 && MoodOf(floor)?.Def.Rule == MoodRule.Truce;

    private void FeelMood(Creature c)
    {
        if (Moods.Count == 0 && c.Mood == null) return;
        var m = MoodOf(FloorOf(c.Y))?.Def;
        if (m == c.Mood) return;
        c.Mood = m;
        Renew(c);
    }

    private void MoodDay()
    {
        for (int i = Moods.Count - 1; i >= 0; i--)
        {
            var m = Moods[i];
            if (m.Def.Rule == MoodRule.Riches && Rng.Chance(0.6)) WashUp(m.Floor);
            if (m.Def.Rule == MoodRule.Restless) foreach (var k in _corpsesByFloor[m.Floor].Where(CanRise).ToList()) if (Rng.Chance(0.25)) Raise(k, null, "mana");
            if (TickCount < m.Until) continue;
            Moods.RemoveAt(i);
            if (m.Def.Ends != "") Record(Importance.Normal, OnFloor(m.Def.Ends, m.Floor));
        }
        if (Content.Moods.Count == 0 || TickCount < 12L * Def.TicksPerDay || Calamities.Count > 0) return;
        for (int z = FirstDungeonFloor; z < Floors.Count; z++)
        {
            if (MoodOf(z) != null || !Rng.Chance(1.0 * Law.Moods / Def.DaysPerYear)) continue;
            var land = BiomesOf(z).Select(b => b.Id).ToHashSet();
            MoodDef? chosen = null;
            double total = 0;
            foreach (var d in Content.Moods)
            {
                if (d.FromFloor > FloorNumber(z) || Moods.Exists(m => m.Def == d) || d.Rule == MoodRule.Restless && Core == null && Def.Undead.MostUndead == 0) continue;
                double weight = d.Weight * (d.Biomes.Exists(land.Contains) ? 3 : 1) / (1 + 0.5 * MoodCount.GetValueOrDefault(d.Id));
                if (weight <= 0) continue;
                total += weight;
                if (Rng.Chance(weight / total)) chosen = d;
            }
            if (chosen != null) StartMood(chosen, z);
        }
    }

    /// <summary>Puts the name of a floor into a sentence: "Echoing Halls, floor 3, has begun to". At the end of a part there is no second comma.</summary>
    private string OnFloor(string text, int z)
    {
        string floor = Floors[z].Name;
        if (floor.StartsWith("The ") && !text.StartsWith("{0}")) floor = "the " + floor[4..];
        string name = string.Format(text, $"{floor}, {FloorText(z)}\u0001");
        foreach (string end in new[] { ",", ".", ";", ":" }) name = name.Replace("\u0001" + end, end);
        return name.TrimEnd('\u0001').Replace("\u0001", ",");
    }

    /// <summary>Lets something come over a floor. Also for gods.</summary>
    public void StartMood(MoodDef d, int floor)
    {
        Moods.RemoveAll(m => m.Floor == floor);
        Moods.Add(new Mood { Def = d, Floor = floor, Since = TickCount, Until = TickCount + (long)(d.Days * Rng.Range(0.75, 1.4) * Def.TicksPerDay) });
        int before = MoodCount.GetValueOrDefault(d.Id);
        MoodCount[d.Id] = before + 1;
        Record(before == 0 ? Importance.Major : Importance.Normal, OnFloor(d.Begins != "" ? d.Begins : $"{d.Name} has come over {{0}}", floor));
        var here = Creatures.Where(c => c.Alive && FloorOf(c.Y) == floor && c.Person == null).ToList();
        switch (d.Rule)
        {
            case MoodRule.Quake: Quake(floor); break;
            case MoodRule.Bloom: foreach (var c in here) if (c.Adult && !c.Species.Undead) c.NextBreed = Math.Min(c.NextBreed, TickCount + Rng.Between(0, Def.TicksPerDay)); break;
            case MoodRule.Riches: for (int i = 0; i < 3; i++) WashUp(floor); break;
            case MoodRule.Change: foreach (var c in here) if (c.Adult && c.Species.Evolutions.Count > 0) { c.Biomass += 3 + 2 * c.Species.Tier; GainXp(c, c.XpToNext * 0.5); } break;
            case MoodRule.Flight:
                var stairs = StairTiles.Where(t => FloorOf(t / W) == floor && !(HasTown && StairsTo(t) / W < FloorHeight)).ToList();
                if (stairs.Count > 0)
                    foreach (var c in here)
                    {
                        if (!c.Adult || c.Pregnant || c.Species.Rooted || c.Species.BoundToMana > 0 || c.IsGuardian || c.IsKeeper || c.Colony != null || c.Bond != Bond.None || c.EvolvingTo != null || c.SealedUntil > 0 || c.Species.Untouchable || !Rng.Chance(0.4)) continue;
                        int goal = Rng.Pick(stairs);
                        if (!Bears(FloorOf(StairsTo(goal) / W), ManaNeed(c)) || FindPath(c.X, c.Y, goal % W, goal / W, Roomy(8000)) is not { } way) continue;
                        LeaveBurrow(c);
                        way.Insert(0, StairsTo(goal));
                        SetGoal(c, Goal.Travel);
                        c.Path = way;
                    }
                break;
        }
    }

    /// <summary>Something somebody lost long ago lies there again.</summary>
    private void WashUp(int floor)
    {
        var options = Content.Items.Where(i => i.InChests && i.Rarity <= (Rng.Chance(0.12) ? Rarity.Rare : Rarity.Uncommon)).ToList();
        if (options.Count == 0) return;
        int t = RandomOpen(floor);
        Drop(MakeItem(Rng.Pick(options), $"Washed up on {FloorText(floor)}"), t % W, t / W);
    }

    /// <summary>New ways open, old ones close.</summary>
    private void Quake(int floor)
    {
        int size = W * FloorHeight, first = floor * size;
        if (_placeAt == null || _placeAt.Length != Rock.Length) MapPlaces();
        var busy = Creatures.Concat(_newborn).Where(c => FloorOf(c.Y) == floor).Select(c => c.Y * W + c.X).Concat(Corpses.Select(k => k.Y * W + k.X)).Concat(LooseItems.Select(k => k.Y * W + k.X)).Concat(LooseCores.Select(k => k.Y * W + k.X))
            .Concat(Chests.Select(k => k.Y * W + k.X)).Concat(Shops.Select(k => k.Y * W + k.X)).Concat(Waystones).Concat(Traps.Keys).ToHashSet();
        if (Core != null) for (int dy = -3; dy <= 3; dy++) for (int dx = -3; dx <= 3; dx++) busy.Add((Core.Y + dy) * W + Core.X + dx);
        var filled = new HashSet<int>();
        for (int n = Roomy(7); n > 0; n--)
        {
            // A crack runs through the rock, and somewhere else the ceiling comes down.
            int at = RandomOpen(floor);
            double x = at % W, y = at / W, angle = Rng.Range(0, 6.28);
            for (int i = Rng.Between(14, 34); i > 0; i--)
            {
                (x, y, angle) = (x + Math.Cos(angle), y + Math.Sin(angle), angle + Rng.Range(-0.25, 0.25));
                foreach (var (dx, dy) in ((int, int)[])[(0, 0), (1, 0), (0, 1)])
                    if ((int)x + dx is > 1 and var ix && (int)y + dy is var iy && ix < W - 2 && iy > floor * FloorHeight + 1 && iy < (floor + 1) * FloorHeight - 2 && Rock[iy * W + ix] && Surface[iy * W + ix] == Ground.Cave) DigOut(iy * W + ix, null);
            }
            int fall = RandomOpen(floor), radius = Rng.Between(2, 3);
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int t = fall + dy * W + dx;
                    if (dx * dx + dy * dy > radius * radius + 1 || t < first || t >= first + size || Rock[t] || busy.Contains(t) || Burrow[t] || Nest[t] || _link[t] != 0 || _placeAt![t] != 0) continue;
                    FillUp(t);
                    filled.Add(t);
                    Show("quake", t % W, t / W);
                }
        }
        AfterFilling(filled);
        Connect(floor);
        foreach (var c in Creatures) if (c.Alive && FloorOf(c.Y) == floor && c.Person == null && c.Goal is Goal.Rest or Goal.Graze or Goal.Wander) c.Goal = Goal.Idle;
    }
}
