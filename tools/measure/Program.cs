using System.Diagnostics;
using System.Text;
using IsekaiSim;

// Shows which conditions for evolutions and skills are fantasy.
//   Measure [--seeds 1-4] [--years 15] [--jobs 3] [--world dungeon] [--kinds All] [--size Normal] [--newcomers yes] [--mods <dir>]
//           [--only rare|all|<part of an id>] [--skills <id,id,...>]
//
// A line of the report:
//   ogre -> ogre_lord [ogre_to_lord] 41 were on the way, 0 made it
//      level 16: 3 of 41, half 4, tenth 11, best 17
//      stopped only by: kills 5 (best 96 of 220)
// "half", "tenth" and "best" are what half of them, the best tenth, and the best of all reached. "stopped only by" counts
// those who once had everything else, which is where a number should be changed first.
string root = AppContext.BaseDirectory;
while (!Directory.Exists(Path.Combine(root, "data", "species")))
    root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("data folder not found");

string Arg(string name, string fallback)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { /* optional */ }
var content = Content.Load(Path.Combine(root, "data"), Arg("--mods", Path.Combine(root, "mods")));
foreach (string p in content.Problems) Console.WriteLine("PROBLEM " + p);
var range = Arg("--seeds", "1-4").Split('-').Select(int.Parse).ToArray();
var seeds = Enumerable.Range(range[0], range[^1] - range[0] + 1).ToArray();
int years = int.Parse(Arg("--years", "15"));
string only = Arg("--only", "rare");
var wantedSkills = Arg("--skills", "").Split(',', StringSplitOptions.RemoveEmptyEntries);

// ---- What is measured
var roads = new List<Road>();
var roadsOf = new Dictionary<string, List<Road>>();
void Add(Road road, IEnumerable<SpeciesDef> from)
{
    roads.Add(road);
    foreach (var s in from)
    {
        if (!roadsOf.TryGetValue(s.Id, out var list)) roadsOf[s.Id] = list = [];
        list.Add(road);
    }
}
foreach (var s in content.Species)
    foreach (var e in s.Evolutions)
        if (e.Target != null) Add(roads.Find(r => r.Rule == e) is { } known && roads.Remove(known) ? known : Road.Of(e, content), [s]);
foreach (string id in wantedSkills)
    if (content.Skills.Find(s => s.Id == id) is { } skill && Road.Of(skill, content) is { } road)
        Add(road, content.Species.Where(s => Content.Matches(s, skill.OnlyFor)));

// ---- The worlds
var totals = roads.ToDictionary(r => r, _ => new List<Walker>());
var forms = new Dictionary<string, int>[seeds.Length];
var born = new HashSet<string>[seeds.Length];
var skills = new Dictionary<string, int>[seeds.Length];
var living = new double[seeds.Length][];
var notes = new string[seeds.Length];
Parallel.For(0, seeds.Length, new ParallelOptions { MaxDegreeOfParallelism = int.Parse(Arg("--jobs", "3")) }, i =>
{
    var watch = Stopwatch.StartNew();
    var w = new World(content, (ulong)seeds[i], Arg("--world", "dungeon"), new WorldRules
    {
        Kinds = Enum.Parse<Variety>(Arg("--kinds", "All"), true), Size = Enum.Parse<FloorSize>(Arg("--size", "Normal"), true), Newcomers = Arg("--newcomers", "") == "yes",
    });
    var walkers = new Dictionary<(int Id, Road Road), Walker>();
    var here = new HashSet<string>();
    var tiers = new double[6];
    int samples = 0;
    long ticks = (long)years * w.Def.DaysPerYear * w.Def.TicksPerDay;
    // Twice a day is enough: nobody rises in less than a day.
    for (int step = w.Def.TicksPerDay / 2; w.TickCount < ticks;)
    {
        for (int t = 0; t < step; t++) w.Tick();
        bool late = w.TickCount >= ticks / 2;
        if (late) samples++;
        foreach (var c in w.Creatures)
        {
            if (!c.Alive) continue;
            here.Add(c.Species.Id);
            if (late && c.Person == null) tiers[Math.Min(c.Species.Tier, 5)]++;
            if (!c.Adult || !roadsOf.TryGetValue(c.Species.Id, out var list)) continue;
            foreach (var road in list)
            {
                if (road.Rule is { } rule && !World.OriginFits(c, rule)) continue;
                if (!walkers.TryGetValue((c.Id, road), out var walker)) walkers[(c.Id, road)] = walker = new Walker(road.Steps.Length);
                walker.Look(c, road);
            }
        }
    }
    (forms[i], born[i]) = (new(w.EvolutionStats), here);
    skills[i] = w.SkillStats.GroupBy(k => k.Key.Skill).ToDictionary(g => g.Key, g => g.Sum(k => k.Value));
    living[i] = [.. tiers.Select(t => t / Math.Max(1, samples))];
    notes[i] = $"seed {seeds[i]}: {watch.Elapsed.TotalSeconds:0} s, {w.Creatures.Count} creatures, {w.Floors.Count} floors, tiers {string.Join(" / ", living[i].Select(t => $"{t:0.0}"))}, lineages alive {content.Lineages.Count(l => l.Members.Exists(m => w.Creatures.Exists(c => c.Species == m)))}"
        + $"\n   most deaths: {string.Join(", ", w.DeathCauses.OrderByDescending(d => d.Value).Take(12).Select(d => $"{d.Key} {d.Value}"))}";
    lock (totals) foreach (var ((_, road), walker) in walkers) totals[road].Add(walker);
});

// ---- The report
var text = new StringBuilder();
int Times(string id) => forms.Sum(f => f.GetValueOrDefault(id));
foreach (var group in roads.Where(r => r.Rule != null || r.Skill != null).GroupBy(r => r.To))
{
    int made = group.First().Skill != null ? skills.Sum(s => s.GetValueOrDefault(group.Key)) : Times(group.Key);
    bool show = group.First().Skill != null || only == "all" || (only == "rare" ? made < seeds.Length : group.Any(r => r.Id.Contains(only) || r.To.Contains(only)));
    if (!show) continue;
    text.AppendLine($"\n{group.Key} (tier {content.Species.Find(s => s.Id == group.Key)?.Tier}): {made} times in {seeds.Length} worlds");
    foreach (var road in group)
    {
        var all = totals[road];
        text.AppendLine($"  {road.From} [{road.Id}] {all.Count} were on the way, {all.Count(a => a.Made)} made it");
        if (all.Count == 0) continue;
        var parts = new List<string>();
        for (int k = 0; k < road.Steps.Length; k++)
        {
            var best = all.Select(a => a.Best[k]).OrderDescending().ToArray();
            parts.Add($"{road.Steps[k].Name} {road.Steps[k].Needed:0.##}: {all.Count(a => a.Best[k] >= road.Steps[k].Needed)}, half {best[best.Length / 2]:0.#}, tenth {best[best.Length / 10]:0.#}, best {best[0]:0.#}");
        }
        text.AppendLine("     " + string.Join(" | ", parts));
        var stopped = all.Where(a => !a.Made && a.OnlyMissing >= 0).GroupBy(a => a.OnlyMissing).OrderByDescending(g => g.Count())
            .Select(g => $"{road.Steps[g.Key].Name} {g.Count()} (best {g.Max(a => a.Closest):0.#} of {road.Steps[g.Key].Needed:0.##})");
        text.AppendLine("     stopped only by: " + string.Join(", ", stopped.DefaultIfEmpty("nobody came so close")));
    }
}
text.AppendLine();
foreach (var tier in content.Species.Where(s => roads.Exists(r => r.Skill == null && r.To == s.Id)).GroupBy(s => s.Tier).OrderBy(g => g.Key))
{
    text.AppendLine($"tier {tier.Key}: {tier.Count()} forms, {tier.Count(s => Times(s.Id) > 0)} reached; per world {string.Join(", ", forms.Select(f => $"{tier.Count(s => f.ContainsKey(s.Id))} ({tier.Sum(s => f.GetValueOrDefault(s.Id))} times)"))}");
    text.AppendLine($"   never: {string.Join(" ", tier.Where(s => Times(s.Id) == 0).Select(s => s.Id + (born.Any(b => b.Contains(s.Id)) ? "*" : "")))}");
}
text.AppendLine("   (* lived there without having evolved: placed by the core, called, or there from the start)");
var never = content.Skills.Where(s => skills.All(k => !k.ContainsKey(s.Id))).Select(s => s.Id).ToList();
text.AppendLine($"skills: {content.Skills.Count - never.Count} of {content.Skills.Count}; per world {string.Join(", ", skills.Select(s => s.Count))}\n   never: {string.Join(",", never)}");
text.AppendLine($"living per tier, second half, average: {string.Join(" / ", Enumerable.Range(0, 6).Select(t => $"{living.Average(l => l[t]):0.0}"))}");
foreach (string n in notes) text.AppendLine(n);
Console.Write(text);

/// <summary>One condition: what it is called, how much is needed, and how much somebody has.</summary>
sealed record Step(string Name, double Needed, Func<Creature, double> Has);

/// <summary>A way to a form or a skill, and everything it asks for.</summary>
sealed class Road
{
    public required string Id, From, To;
    public EvolutionDef? Rule;
    public SkillDef? Skill;
    public required Step[] Steps;

    public static Road Of(EvolutionDef e, Content content)
    {
        var steps = new List<Step> { new("level", 0, c => c.Level - World.NeededLevel(c, e)) };
        // The level cap of a creature can lower what is asked for, so the plain number is only right when there is one.
        if (e.Level > 0) steps[0] = new("level", e.Level, c => c.Level >= World.NeededLevel(c, e) ? Math.Max(c.Level, e.Level) : c.Level);
        foreach (var (kind, amount) in e.Tolls) steps.Add(new("toll " + kind, amount, c => c.Tolls.GetValueOrDefault(kind)));
        if (e.MinStrength > 0) steps.Add(new("strength", e.MinStrength, c => c.Strength));
        if (e.MinMagic > 0) steps.Add(new("magic", e.MinMagic, c => c.Magic));
        if (e.MinMind > 0) steps.Add(new("mind", e.MinMind, c => c.Mind));
        if (e.MinCore > 0) steps.Add(new("core", e.MinCore, c => c.CoreRank));
        foreach (var (deed, amount) in e.Deeds) steps.Add(new($"{deed}".ToLowerInvariant(), amount, c => c.Deeds[(int)deed]));
        foreach (var (part, level) in e.Parts) steps.Add(new("part " + part, level, c => c.Part(part)?.Level ?? 0));
        if (e.Mutation != "") steps.Add(new("mutation " + e.Mutation, 1, c => c.Parts.Exists(p => p.Mutations.Contains(e.Mutation)) ? 1 : 0));
        if (e.Attuned != "") steps.Add(new("attuned " + e.Attuned, 0.5, c => c.Attunement == null || e.Attuned != "any" && e.Attuned != c.Attunement.Id ? 0 : c.AttunementStrength));
        if (e.Biome != "" && content.Biomes.Find(b => b.Id == e.Biome) is { } land) steps.Add(new("days in " + e.Biome, e.BiomeDays, c => c.DaysIn(land)));
        foreach (var (skill, level) in e.Skills) steps.Add(new("skill " + skill, level, c => c.Find(skill)?.Level ?? 0));
        return new Road { Id = e.Id, From = string.Join("/", e.FromAny.Prepend(e.From).Where(f => f != "")), To = e.To, Rule = e, Steps = [.. steps] };
    }

    public static Road? Of(SkillDef skill, Content content)
    {
        var steps = new List<Step>();
        string from = "learned";
        if (skill.Learn is { } learn)
        {
            steps.Add(new($"{learn.Deed}".ToLowerInvariant(), learn.Amount, c => c.Deeds[(int)learn.Deed] * (1 + 2 * c.Affinity.GetValueOrDefault(skill.Id))));
            if (learn.MinMind > 0) steps.Add(new("mind", learn.MinMind, c => c.Mind));
            if (learn.Wields != "") steps.Add(new("wields " + learn.Wields, 1, c => c.Equipped(ItemSlot.Weapon)?.Def.Kind == learn.Wields ? 1 : 0));
            foreach (var (id, level) in learn.Requires) steps.Add(new("skill " + id, level, c => c.Find(id)?.Level ?? 0));
            steps.Add(new("free slots", 1, c => c.Knows(skill.Id) ? 1 : c.Slots - c.SlotsUsed));
        }
        else if (skill.MergedFrom.Count > 0)
        {
            from = "merged";
            foreach (var (id, level) in skill.MergedFrom) steps.Add(new("skill " + id, level, c => c.Knows(skill.Id) ? level : c.Find(id)?.Level ?? 0));
        }
        else if (content.Skills.Find(s => s.AdvancesTo == skill.Id) is { } before)
        {
            from = "from " + before.Id;
            steps.Add(new("skill " + before.Id, 10, c => c.Knows(skill.Id) ? 10 : c.Find(before.Id)?.Level ?? 0));
        }
        else return null;
        if (skill.Origin.Count > 0) steps.Add(new("in life", 1, c => c.InLife != null && Content.Matches(c.InLife, skill.Origin) ? 1 : 0));
        return new Road { Id = skill.Id, From = from, To = skill.Id, Skill = skill, Steps = [.. steps] };
    }
}

/// <summary>What one creature has reached on one road.</summary>
sealed class Walker(int steps)
{
    public readonly double[] Best = new double[steps];
    public bool Made;
    /// <summary>The one condition that was missing when everything else was there, and how close it came.</summary>
    public int OnlyMissing = -1;
    public double Closest;

    public void Look(Creature c, Road road)
    {
        int missing = 0, which = -1;
        double value = 0;
        for (int k = 0; k < road.Steps.Length; k++)
        {
            double has = road.Steps[k].Has(c);
            if (has > Best[k]) Best[k] = has;
            if (has < road.Steps[k].Needed) { missing++; which = k; value = has; }
        }
        if (road.Rule != null ? c.EvolvingTo == road.Rule : missing == 0) Made = true;
        if (missing == 1) (OnlyMissing, Closest) = (which, OnlyMissing == which ? Math.Max(Closest, value) : value);
    }
}
