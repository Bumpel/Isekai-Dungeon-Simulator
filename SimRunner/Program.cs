using System.Diagnostics;
using IsekaiSim;

// Usage:
//   SimRunner run  [--seeds 1-8] [--years 10] [--mods <dir>] [--jobs 8] [--world cave] [--skills] [--rules] [--trace] [--story]
//   SimRunner test [core|stories|god|town|depth|places|rules]
string root = AppContext.BaseDirectory;
while (!Directory.Exists(Path.Combine(root, "data", "species")))
    root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("data folder not found");
string dataDir = Path.Combine(root, "data");

string Arg(string name, string fallback)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { /* optional */ }
if (args.FirstOrDefault() == "inn") return InnTests.Show(Content.Load(dataDir, Arg("--mods", Path.Combine(root, "mods"))), Arg, args.Contains("--lives"));
if (args.FirstOrDefault() == "town") return TownTests.Show(Content.Load(dataDir, Arg("--mods", Path.Combine(root, "mods"))), Arg, args.Contains("--map"), args.Contains("--story"));
if (args.FirstOrDefault() == "faith") return FaithTests.Show(Content.Load(dataDir, Path.Combine(root, "mods")), Arg);
if (args.FirstOrDefault() == "chair") return FaithTests.Decrees(Content.Load(dataDir, Path.Combine(root, "mods")), Arg);
if (args.FirstOrDefault() == "load")
{
    // For checking that old saves still work: load a world, let it run for ten days, save and load it again.
    foreach (string file in args.Skip(1))
    {
        var content = Content.Load(dataDir, Path.Combine(root, "mods"));
        var w = SaveGame.Load(content, file);
        int before = w.Creatures.Count;
        for (int i = 0; i < 10 * w.Def.TicksPerDay; i++) w.Tick();
        string temp = Path.Combine(Path.GetTempPath(), "isekai_load_" + Guid.NewGuid().ToString("N"));
        try { SaveGame.Save(w, temp); var again = SaveGame.Load(content, temp); Console.WriteLine($"{Path.GetFileName(file)}: {before} creatures, {w.Creatures.Count} after ten days, saved and loaded again {(again.Fingerprint() == w.Fingerprint() ? "without a difference" : "WITH DIFFERENCES")}"); }
        finally { File.Delete(temp); }
    }
    return 0;
}
return args.FirstOrDefault() == "test" ? Tests.Run(dataDir, args.Length > 1 ? args[1] : "") : RunMany();

int RunMany()
{
    var content = Content.Load(dataDir, Arg("--mods", Path.Combine(root, "mods")));
    foreach (var p in content.Problems) Console.WriteLine("PROBLEM " + p);
    var range = Arg("--seeds", "1-8").Split('-').Select(int.Parse).ToArray();
    int years = int.Parse(Arg("--years", "10"));
    var seeds = Enumerable.Range(range[0], range[^1] - range[0] + 1).ToArray();
    var lines = new string[seeds.Length];
    int alive = 0;
    // Half the processor cores, so the computer stays usable.
    Parallel.For(0, seeds.Length, new ParallelOptions { MaxDegreeOfParallelism = int.Parse(Arg("--jobs", $"{Math.Max(1, Environment.ProcessorCount / 2)}")) }, i =>
    {
        var watch = Stopwatch.StartNew();
        var w = new World(content, (ulong)seeds[i], Arg("--world", "cave"), new WorldRules { Kinds = Enum.Parse<Variety>(Arg("--kinds", "All"), true), Newcomers = Arg("--newcomers", "") == "yes", SystemBalance = int.Parse(Arg("--balance", "0")), Size = Enum.Parse<FloorSize>(Arg("--size", "Normal"), true) });
        var told = new List<string>();
        if (args.Contains("--rules")) w.RuleTold = (rule, text) => told.Add($"{w.DateText(w.TickCount)} {rule}: {text}");
        long ticks = (long)years * w.Def.DaysPerYear * w.Def.TicksPerDay;
        long updates = 0;
        while (w.TickCount < ticks) { w.Tick(); updates += w.Creatures.Count; }
        if (content.Lineages.All(l => l.Members[0].Undead || w.History[0].Where((_, k) => l.Members.Contains(content.Species[k])).Sum() == 0 || l.Members.Sum(s => w.Population[content.Species.IndexOf(s)]) > 0)) Interlocked.Increment(ref alive);
        var sb = new System.Text.StringBuilder();
        sb.Append($"seed {seeds[i],3}  {watch.Elapsed.TotalSeconds,5:0.0}s {watch.Elapsed.TotalMilliseconds * 1e6 / Math.Max(1, updates),4:0}ns/upd {w.Fingerprint():x16}  ");
        foreach (var (id, members) in content.Lineages)
        {
            var ks = members.Select(s => content.Species.IndexOf(s)).ToArray();
            int Sum(int[] r) => ks.Sum(k => r[k]);
            var h = w.History.Skip(w.Def.DaysPerYear).Select(Sum).DefaultIfEmpty(0).ToArray();
            int gone = members[0].Undead ? -1 : w.History.FindIndex(r => Sum(r) == 0);
            sb.Append($"{id} {Sum(w.Population)} [{h.Min()}-{h.Average():0}-{h.Max()}]{(gone == 0 ? " never" : gone > 0 && id != "cat" ? $" EXTINCT day {gone}" : "")}  ");
        }
        sb.Append($"\n     born {w.TotalBorn}, top level {(w.Creatures.Count > 0 ? w.Creatures.Max(c => c.Level) : 0)}, notable alive {w.Creatures.Count(c => c.Notable)}, deaths: ");
        sb.Append(string.Join(", ", w.DeathCauses.OrderByDescending(d => d.Value).Select(d => $"{d.Key} {d.Value}")));
        sb.Append($"\n     corpses eaten by: {string.Join(", ", w.CorpseStats.OrderByDescending(e => e.Value).Select(e => $"{e.Key} {e.Value / w.CorpseStats.Values.Sum():P0}"))} | evolved: {string.Join(", ", w.EvolutionStats.Select(e => $"{e.Key} {e.Value}"))} | risen: {string.Join(", ", w.RisenStats.Select(e => $"{e.Key} {e.Value}"))} | bloodlines: {string.Join(", ", w.Bloodlines.Select(b => $"{b.Name} {b.Living}"))}");
        if (w.Town is { } town)
        {
            var guild = w.Creatures.Where(c => c.Person is { Job: "" }).ToList();
            sb.Append($"\n     {town.Name}: {guild.Count} adventurers ({string.Join(" ", guild.GroupBy(c => c.Person!.RankName).OrderBy(g => g.Key).Select(g => $"{g.Key}{g.Count()}"))}), best total level {guild.Select(c => c.TotalLevel).DefaultIfEmpty(0).Max()}, classes [{string.Join(", ", w.ClassStats.OrderByDescending(k => k.Value).Take(8).Select(k => $"{k.Key} {k.Value}"))}] | arrived {town.Arrived}, fallen {town.Fallen}, left {town.Left}, retired {town.Retired} | trips {town.TripsHome}, quests {town.QuestsDone}, deepest {town.DeepestKnown} | traded {town.Traded:0}, prosperity {town.Prosperity:0.00}, renown {town.Renown:0} (level {town.RenownLevel}), gold avg {guild.Select(c => c.Person!.Gold).DefaultIfEmpty(0).Average():0} | smith {town.SmithLevel}, shop {town.Shop.Count}, stock {town.Stock.Values.Sum()} | parties {town.Parties.Count}: {string.Join(", ", town.Parties.Select(p => $"{p.Members.Count}@{p.TargetFloor} {p.State}"))}\n     known: {string.Join(", ", town.Known.Select(k => $"{k.Key} {k.Value.Killed}"))} | protected: {string.Join(", ", town.Protected.Keys)} | prices: {string.Join(", ", content.Materials.Select(m => $"{m.Id} {town.PriceFactor(m.Id):0.0}"))}");
        }
        if (w.Core != null)
            sb.Append($"\n     floors {w.Floors.Count} [{string.Join(" ", Enumerable.Range(0, w.Floors.Count).Select(z => w.Creatures.Count(c => w.FloorOf(c.Y) == z)))}] | dug {w.TilesDug} by {string.Join(", ", w.Creatures.Where(c => c.Deeds[(int)Deed.TilesDug] > 0).GroupBy(c => c.Species.Lineage).Select(g => g.Key + " " + g.Sum(c => c.Deeds[(int)Deed.TilesDug])))} | core {w.Core.Mana:0} mana, +{w.Core.EarnedYesterday:0}/day: {string.Join(", ", w.Core.Acts.Select(a => $"{a.Key} {a.Value}"))} | level {w.Core.Level} {w.Core.Temper} keepers {w.Core.Keepers.Values.Count(k => k.Alive)} | tamed {w.Tamed}, summoned {w.Summoned}, companions now {w.Creatures.Count(c => c.Bond is Bond.Tamed or Bond.Summoned)} | avenged {w.Avenged}, feud {w.LongestFeud}, saved {w.LivesSaved}, grudges {w.Creatures.Sum(c => c.Memories.Count(m => m.Feeling <= World.Hatred))}, friends {w.Creatures.Sum(c => c.Memories.Count(m => m.Feeling >= World.Trust))}, crowns {w.CrownLine.Count}, firsts {string.Join("/", w.Firsts.Keys)} | tales {(w.Town?.Rumours.Count(r => r.Tale != "") ?? 0)}, adopted {w.Adopted}, oaths kept {w.OathsKept}, tolls {w.TollsPaid:0} | faces {w.FacesTaken}/{w.FacesFound}, gear eaten {w.ItemsEaten}, awake {w.ThingsAwake}, newcomers {w.NewcomersCame}, corrections {w.Corrections} | raids {w.RaidsDone}, shops {w.Shops.Count} sold {w.Shops.Sum(s => s.Sold)}, captured {w.Captured} freed {w.Freed} | pages {w.PagesRead}, bird {w.BirdLives}, coins eaten {w.CoinsEaten}, appointments {w.Appointments} | worms {w.HostsTaken}, crabs {string.Join("/", w.Creatures.Where(c => c.Species.Hoards).Select(c => c.Species.Id).GroupBy(x => x).Select(g => $"{g.Key} {g.Count()}"))}, second hearts {w.RivalsRisen}{(w.Rival != null ? $" holds {w.Rival.Floors.Count}" : "")} | feuds {w.Feuds.Count} longest {w.Feuds.Select(f => f.Lives).DefaultIfEmpty(0).Max()} peace {w.Feuds.Count(f => f.Ended.Contains("peace"))}, seals {w.Seals}/{w.SealsBroken}, called {w.CalledAway}, overturned {w.Overturns} | meals {w.Meals}, pawned {w.SkillsPawned} sold {w.SkillsSold}, brought home {w.BroughtHome}, guild cards {w.GuildCards} (friends helped {w.FriendsHelped}, saved people: {w.Creatures.Sum(c => c.PeopleSaved)}, asked {w.Chronicle.Count(e => e.Text.Contains("has asked the guild") || e.Text.Contains("has voted"))}) | mimics opened {w.MimicsOpened} | duels {w.DuelsFought}, posts taken {w.PostsTaken} | absorbed cores {w.CoresAbsorbed}, best rank {w.Creatures.Max(c => c.CoreRank)}, pickaxes {w.Creatures.Count(c => c.HasPickaxe)}\n     {string.Join("; ", w.Colonies.Select(c => $"{c.Name}: {(c.Ended ? "ended" : $"{c.Workers}w {c.Soldiers}s, food {c.Food:0}, nest {c.NestTiles.Count}")}, peak {c.Peak}"))}");
        var parts = w.Creatures.Where(c => c.Parts.Count > 0).ToList();
        sb.Append($"\n     body parts: {parts.Count} improved, best {parts.SelectMany(c => c.Parts).Select(p => p.Level).DefaultIfEmpty(0).Max()} [{string.Join(", ", w.MutationStats.OrderByDescending(m => m.Value).Take(8).Select(m => $"{m.Key} {m.Value}"))}] | chests opened {w.ChestsOpened}, waiting {w.Chests.Count(k => !k.Opened)}, equipped {w.Creatures.Sum(c => c.Items.Count)}, on ground {w.LooseItems.Count}, named {w.NamedItems} | traps {w.Traps.Count}: caught {w.Traps.Values.Sum(t => t.Caught)}, killed {w.Traps.Values.Sum(t => t.Killed)}");
        if (w.FormedStats.Count > 0) sb.Append($"\n     formed: {string.Join(", ", w.FormedStats.Select(f => $"{f.Key} {f.Value}"))}");
        sb.Append($"\n     attuned now: {string.Join(", ", w.Creatures.Where(c => c.Attunement != null).GroupBy(c => c.Attunement!.Id).Select(g => $"{g.Key} {g.Count()}"))} | made {w.ItemsCrafted}, repaired {w.ItemsRepaired}, broken {w.ItemsBroken}, enchanted {w.Creatures.SelectMany(c => c.Items).Count(i => i.Enchantments.Count > 0)}");
        if (args.Contains("--skills"))
            sb.Append($"\n     skills: {string.Join(", ", w.SkillStats.Where(e => e.Key.Source != SkillSource.Species).OrderByDescending(e => e.Value).Select(e => $"{e.Key.Skill}/{e.Key.Source} {e.Value}"))}");
        if (args.Contains("--skills"))
            sb.Append($"\n     named weapons {w.NamedItems}\n     rules: {string.Join(", ", w.RuleUses.OrderByDescending(e => e.Value).Select(e => $"{e.Key} {e.Value}"))} | known: {string.Join(", ", w.Creatures.SelectMany(c => c.Skills).Where(s => s.Def.Rule != SkillRule.None).GroupBy(s => s.Def.Rule).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"))}");
        if (args.Contains("--rules"))
            foreach (var line in told) sb.Append($"\n     {line}");
        if (args.Contains("--trace"))
            for (int d = 0; d < w.History.Count; d += Math.Max(1, w.History.Count / 40))
                sb.Append($"\n     day {d,4}: {string.Join(" / ", w.History[d])}");
        if (args.Contains("--story"))
            foreach (var e in w.Chronicle.Where(e => e.Importance >= Importance.Major).TakeLast(12))
                sb.Append($"\n     {w.DateText(e.Tick)}: {e.Text}");
        lines[i] = sb.ToString();
    });
    foreach (var l in lines) Console.WriteLine(l);
    Console.WriteLine($"All species alive after {years} years: {alive} of {seeds.Length} worlds  (now [min-average-max from year 2 on])");
    return 0;
}
