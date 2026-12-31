namespace IsekaiSim;

public enum Variety { All, Many, Few }
/// <summary>How large every floor is. Normal is what the file of the world says.</summary>
public enum FloorSize { Normal, Large, Huge }

/// <summary>What the player decides about a world. Can be changed while it runs, except for the kinds at the start.</summary>
public sealed class WorldRules
{
    /// <summary>How many of the possible lineages live here at the start.</summary>
    public Variety Kinds { get; set; }
    /// <summary>How large the floors are. Only counts when a world is made.</summary>
    public FloorSize Size { get; set; }
    /// <summary>How often a wave of mana rises through the dungeon.</summary>
    public WaveRate Waves { get; set; }
    /// <summary>Other lineages find their way in over the years.</summary>
    public bool Newcomers { get; set; }
    /// <summary>The System makes overused skills weaker and forgotten ones stronger: 0 never, 1 gently, 2 strongly.</summary>
    public int SystemBalance { get; set; }
    /// <summary>Years between two corrections.</summary>
    public int SystemYears { get; set; } = 3;

    /// <summary>What a new world of the game starts with. Tests and simulations use the plain rules above.</summary>
    public static WorldRules Usual => new() { Kinds = Variety.Many, Size = FloorSize.Large, Newcomers = true, SystemBalance = 1, SystemYears = 3 };
}

public sealed partial class World
{
    private WorldRules? _rules;
    public WorldRules Rules => _rules ??= new WorldRules();

    // ---- Size ----

    /// <summary>A floor of this world compared with one of the usual size: 2 means twice the ground, and so twice of everything on it.</summary>
    private double Room => _room > 0 ? _room : _room = Content.Worlds.TryGetValue(Def.Id, out var usual) ? Math.Max(1, Def.Width * Def.Height / (double)(usual.Width * usual.Height)) : 1;
    [NotSaved] private double _room;
    private int Roomy(int count) => (int)Math.Round(count * Room);

    private static WorldDef Sized(WorldDef def, FloorSize size)
    {
        double side = size switch { FloorSize.Large => 1.45, FloorSize.Huge => 2, _ => 1 };
        return side == 1 ? def : def.Resized((int)Math.Round(def.Width * side / 2) * 2, (int)Math.Round(def.Height * side / 2) * 2);
    }

    // ---- Who lives here ----

    /// <summary>Lineages that belong to this world. Empty means all of them.</summary>
    private HashSet<string> Settled { get; } = [];
    public int NewcomersCame { get; private set; }

    /// <summary>True if a lineage may be here. Worlds without a selection have room for everyone.</summary>
    private bool Belongs(SpeciesDef s) => Settled.Count == 0 || Settled.Contains(s.Lineage) || s.Lineage == "people";

    /// <summary>All lineages that could live in a world of this kind.</summary>
    private List<string> PossibleLineages()
    {
        var ids = Def.Floors.Concat(Def.DeeperFloors).SelectMany(f => f.StartCounts.Keys).Concat(Def.StartCounts.Keys).ToHashSet();
        return Content.Lineages.Where(l => l.Members[0].Lineage != "people" && !l.Members.Exists(m => m.Untouchable) && l.Members.Exists(m => ids.Contains(m.Id) || m.Forms != null || m.Worm || Def.Floors.Count == 0 && m.StartCount > 0)).Select(l => l.Id).ToList();
    }

    [NotSaved] private HashSet<string>? _native;
    /// <summary>True for kinds that belong into dungeons. False for guests such as cats, books and things that woke up: no core can make them.</summary>
    private bool IsNative(SpeciesDef s) => (_native ??= [.. PossibleLineages(), "undead"]).Contains(s.Lineage) && !s.TakesToll && !s.EatsGear && !s.Worm;

    /// <summary>Lives on moss or mana, and so is food for others.</summary>
    private bool IsGrazer(string lineage) => Content.Species.Exists(s => s.Lineage == lineage && s.Tier == 0 && !s.Undead && s.Diet.Moss + s.Diet.Mana / 20 >= 0.8 && s.Reproduction.Mode is "birth" or "split" && s.Lineage == lineage);

    /// <summary>Every world gets its own mix, and nobody is certain to be in it. The same seed gives the same mix.</summary>
    private void ChooseLineages()
    {
        if (Rules.Kinds == Variety.All) return;
        var all = PossibleLineages();
        int wanted = Rules.Kinds == Variety.Few ? Rng.Between(4, 6) : Rng.Between(9, 13);
        if (all.Count <= wanted) return;
        for (int i = 0; i < wanted; i++) { string l = Rng.Pick(all); all.Remove(l); Settled.Add(l); }
        foreach (var cat in Content.Species.Where(s => s.Untouchable)) if (Rng.Chance(0.5)) Settled.Add(cat.Lineage);
    }

    /// <summary>True while there is hardly any prey. Then the dungeon keeps its creatures alive with its own mana.</summary>
    public bool Barren { get; private set; }

    /// <summary>1 in a crowded dungeon, up to 5 in an empty one. Life spreads where there is room.</summary>
    public double Emptiness { get; private set; }

    private void LarderDay()
    {
        if (Settled.Count == 0) return;
        double here = Creatures.Count(c => c.Person == null), full = 150.0 * Room * Math.Max(1, Floors.Count - FirstDungeonFloor);
        Emptiness = Math.Clamp(full / Math.Max(1, here), 1, 5);
        bool before = Barren;
        int prey = Creatures.Count(c => c.Species.Diet.Moss + c.Species.Diet.Mana / 20 >= 0.8);
        Barren = prey < Math.Max(30 * Room, Creatures.Count * 0.25);
        if (Barren && !before && Core != null) Record(Importance.Major, "There is hardly any prey left. The dungeon begins to feed its creatures with its own mana, just enough to keep them alive");
        if (Barren && Core != null) Core.Mana = Math.Max(0, Core.Mana - Creatures.Count * 0.05);
    }

    /// <summary>With fewer kinds there is more room for each of them.</summary>
    private int StartNumber(SpeciesDef s, int count)
    {
        if (count <= 0) return count;
        if (count > 1 || s.Tier == 0 || s.Colony != null) count = Roomy(count);
        if (Settled.Count == 0) return count;
        if (!Belongs(s)) return 0;
        double room = Math.Clamp(PossibleLineages().Count / (double)Settled.Count, 1, 2.2);
        return s.Colony != null ? count : (int)Math.Round(count * (IsGrazer(s.Lineage) ? room : Math.Sqrt(room)));
    }

    /// <summary>Now and then something new finds its way into the dungeon.</summary>
    private void NewcomerDay()
    {
        if (!Rules.Newcomers || Settled.Count == 0 || TickCount < (Barren ? 8L : 20L) * Def.TicksPerDay || !Rng.Chance((Barren ? 6 : 1.3) / Def.DaysPerYear)) return;
        var missing = PossibleLineages().Where(l => !Settled.Contains(l) && !Content.Species.Exists(s => s.Lineage == l && Population[s.Index] > 0) && !Content.Species.Exists(s => s.Lineage == l && s.Worm)).ToList();
        // Where nobody grazes there is green moss everywhere, and that does not stay unnoticed.
        if (Barren && missing.Where(IsGrazer).ToList() is { Count: > 0 } hungry) missing = hungry;
        if (missing.Count == 0) return;
        string lineage = Rng.Pick(missing);
        var members = Content.Lineages.First(l => l.Id == lineage).Members;
        // Those who are used to the floors they come to. Undead and beings from elsewhere bring their own way in.
        var floors = Def.Floors.Concat(Def.DeeperFloors).Where(f => f.StartCounts.Keys.Any(id => members.Exists(m => m.Id == id && m.Tier == 0))).ToList();
        var kind = members.Find(m => m.Colony != null && m.Tier == 0) ?? members.Find(m => m.Tier == 0 && m.Pattern == null && m.Caste == "") ?? members.Find(m => m.Pattern == null);
        if (kind == null) return;
        int floor = Floors.FindIndex(f => floors.Exists(o => o.Name == f.Def.Name)); // by name, because a loaded world has copies of its own
        if (floor < 0) floor = Enumerable.Range(FirstDungeonFloor, Floors.Count - FirstDungeonFloor).MaxBy(z => HomeShare(z, kind));
        Settled.Add(lineage);
        _knownLineages.Add(lineage);
        NewcomersCame++;
        Creature first;
        int place = RandomHome(floor, kind);
        if (kind.Colony != null) FoundFirstColony(first = Spawn(kind, place, special: false, female: true));
        else
        {
            first = Spawn(kind, place, special: true, female: true);
            int more = kind.Forms != null ? 1 : IsGrazer(lineage) ? 9 : 5;
            Shelter(first);
            for (int i = 0; i < more; i++) Shelter(Spawn(kind, place, special: false, female: i % 2 == 1));
        }
        Record(Importance.Historic, $"Something new has found its way in. The first {Many(kind)} have been seen on {FloorText(floor)}", first);
    }

    private static string Many(SpeciesDef s) => s.Name.ToLowerInvariant().Plural();

    // ---- The System corrects itself ----

    /// <summary>What the last correction has done to each skill. 1 means unchanged.</summary>
    public Dictionary<string, double> SkillWorth { get; } = [];
    public int Corrections { get; private set; }

    private void SystemDay()
    {
        if (Rules.SystemBalance <= 0 || TickCount % ((long)Def.TicksPerDay * Def.DaysPerYear * Math.Max(1, Rules.SystemYears)) != 0) return;
        var use = new Dictionary<SkillDef, int>();
        int minds = 0;
        foreach (var c in Creatures)
        {
            minds++;
            foreach (var s in c.Skills) if (s.Source is not (SkillSource.Species or SkillSource.Granted)) use[s.Def] = use.GetValueOrDefault(s.Def) + s.Level;
        }
        if (use.Count < 8) return;
        double step = Rules.SystemBalance >= 2 ? 0.2 : 0.08, limit = Rules.SystemBalance >= 2 ? 0.5 : 0.25;
        var ordered = use.OrderByDescending(u => u.Value).ThenBy(u => u.Key.Id, StringComparer.Ordinal).ToList();
        int tenth = Math.Max(2, ordered.Count / 10);
        foreach (var (def, _) in ordered.Take(tenth)) Shift(def, -step);
        // Forgotten: hardly anybody alive still knows it.
        var rare = Content.Skills.Where(d => d.Learn != null && use.GetValueOrDefault(d) <= 3).OrderBy(d => use.GetValueOrDefault(d)).ThenBy(d => d.Id, StringComparer.Ordinal).ToList();
        var forgotten = new List<SkillDef>();
        for (int i = 0; i < tenth && rare.Count > 0; i++) { var d = Rng.Pick(rare); rare.Remove(d); forgotten.Add(d); Shift(d, step); }
        // Everything else slowly returns to normal.
        foreach (string id in SkillWorth.Keys.ToList())
            if (!ordered.Take(tenth).Any(o => o.Key.Id == id) && !forgotten.Exists(d => d.Id == id)) SkillWorth[id] += (1 - SkillWorth[id]) * 0.5;
        Corrections++;
        foreach (var c in Creatures)
        {
            foreach (var s in c.Skills) s.Worth = SkillWorth.GetValueOrDefault(s.Def.Id, 1);
            Renew(c);
        }
        string most = ordered[0].Key.Name;
        int knows = Creatures.Count(c => c.Knows(ordered[0].Key.Id));
        Record(Importance.Historic, $"The System has counted all skills. {knows} of {minds} beings know {most}, and the world is tired of it: it is worth less from today{(forgotten.Count > 0 ? $". {forgotten[0].Name}, almost forgotten, has become stronger" : "")}");

        void Shift(SkillDef def, double by) => SkillWorth[def.Id] = Math.Clamp(SkillWorth.GetValueOrDefault(def.Id, 1) + by, 1 - limit, 1 + limit);
    }
}
