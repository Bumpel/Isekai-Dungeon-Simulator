using System.Reflection;
using IsekaiSim;

/// <summary>Whether the numbers of a world stay in balance: who is chosen, how many there are, how long people live, and how fast the dungeon grows.</summary>
static class BalanceTests
{
    public static Action[] All(string dataDir, Action<bool, string> check) =>
    [
        () => HuntersFindPrey(dataDir, check), () => MastersAgainstOne(dataDir, check), () => TheGuildLearns(dataDir, check),
        () => TiredSkills(dataDir, check), () => FloorsAreAges(dataDir, check), () => NobodyFillsTheHalls(dataDir, check),
    ];

    private static void Run(World w, int ticks) { for (int i = 0; i < ticks; i++) w.Tick(); }

    private static void HuntersFindPrey(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var likes = typeof(SpeciesDef).GetField("PreyValue", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var index = typeof(SpeciesDef).GetField("Index", BindingFlags.Instance | BindingFlags.NonPublic)!;
        static bool Grows(SpeciesDef s) => s.Diet.Moss >= 0.5 || s.Diet.Mana * 0.5 >= s.HungerPerDay * 0.65;
        var hungry = new List<string>();
        foreach (int seed in Enumerable.Range(400, 24))
        {
            var w = new World(content, (ulong)seed, "dungeon", new WorldRules { Kinds = seed % 2 == 0 ? Variety.Many : Variety.Few });
            // Single ones are guests who came with a place, not settlers.
            var here = w.Creatures.Where(c => c.Person == null).GroupBy(c => c.Species.Lineage).Where(g => g.Count() >= 3).Select(g => content.Lineages.First(l => l.Id == g.Key).Members.First(m => m.Tier == 0)).ToList();
            foreach (var s in here)
                if (!s.Undead && !s.Untouchable && !s.EatsGear && !Grows(s) && !here.Exists(p => Grows(p) && ((double[])likes.GetValue(s)!)[(int)index.GetValue(p)!] >= 0.5)) hungry.Add($"{s.Id} in world {seed}");
        }
        check(hungry.Count == 0, $"no hunter begins in a world without its prey ({string.Join(", ", hungry)})");
    }

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static void Set(object o, string name, object? value) { if (o.GetType().GetProperty(name, Any) is { } p) p.SetValue(o, value); else o.GetType().GetField(name, Any)!.SetValue(o, value); }
    private static readonly string[] Masters = ["iron_bulwark", "paladin", "archmage", "deadeye", "blade_saint"];

    private static Creature Made(World w, Blueprint b, int tile)
    {
        var answer = w.CreateBeing(b, tile % w.W, tile / w.W);
        w.Tick();
        return w.Creatures.FirstOrDefault(c => c.Name == b.Name) ?? throw new Exception($"{b.Name} was not made: {answer}");
    }

    /// <summary>The horror behind the treasure, that once killed eighty adventurers in one year because they came in one by one.</summary>
    private static Creature Horror(World w, int floor)
    {
        int tile = Enumerable.Range(w.W * w.FloorHeight * floor, w.W * w.FloorHeight).Where(t => !w.Rock[t] && !w.Burrow[t] && w.StairsTo(t) < 0 && w.Open(t % w.W + 1, t / w.W) && w.Open(t % w.W - 1, t / w.W) && w.Open(t % w.W, t / w.W + 1)).OrderBy(t => Math.Abs(t % w.W - w.W / 2) + Math.Abs(t / w.W - w.FloorHeight * floor - w.FloorHeight / 2)).First();
        var m = Made(w, new Blueprint { Species = "dead_end", Level = 45, Name = "Lockjaw", AgeDays = 900, Bravery = 1, Strength = 1.1, Endurance = 1.1 }, tile);
        Set(m, "VictimsOfGuild", 6);
        Set(m, "Notable", true);
        return m;
    }

    private static void MastersAgainstOne(string dataDir, Action<bool, string> check)
    {
        int won = 0, buried = 0;
        const int fights = 16;
        for (int i = 0; i < fights; i++)
        {
            var w = new World(Content.Load(dataDir), (ulong)(430 + i), "dungeon");
            foreach (var c in w.Creatures) if (c.Person == null) c.LifespanTicks = 0; // nobody disturbs them
            Run(w, 2);
            var horror = Horror(w, 3);
            var party = new Party { Name = "Party of Five", Started = w.TickCount };
            var five = Masters.Select((k, n) => Made(w, new Blueprint { Species = "human", Class = k, Level = 36, Rank = 4, Name = $"Master {n}" }, (horror.Y + n % 3 - 1) * w.W + horror.X + (n < 3 ? 1 : -1) is var t && !w.Rock[t] ? t : horror.Y * w.W + horror.X)).ToList();
            party.Members.AddRange(five);
            Set(party, "Leader", five[0]);
            Set(party, "State", PartyState.Hunting);
            Set(party, "TargetFloor", 3);
            Set(party, "HuntUntil", w.TickCount + 3000);
            var quest = new Quest { Kind = QuestKind.Bounty, Needed = 1, Text = "Kill Lockjaw" };
            Set(quest, "Wanted", horror);
            Set(quest, "Floor", 3);
            Set(party, "Quest", quest);
            foreach (var m in five) Set(m.Person!, "Party", party);
            w.Town!.Parties.Add(party);
            Run(w, 1800);
            if (!horror.Alive) won++;
            buried += five.Count(m => !m.Alive);
        }
        check(won >= fights * 3 / 4 && buried <= fights, $"five masters are too many for one monster of the third tier ({won} of {fights} fights won, {buried} of {5 * fights} masters dead)");
    }

    private static void TheGuildLearns(string dataDir, Action<bool, string> check)
    {
        // One terror, a full guild of good people, and a whole year.
        var results = Enumerable.Range(440, 4).AsParallel().WithDegreeOfParallelism(2).Select(seed =>
        {
            var w = new World(Content.Load(dataDir), (ulong)seed, "dungeon", new WorldRules { Kinds = Variety.Many, Newcomers = true });
            var horror = Horror(w, 4);
            Set(w.Town!, "DeepestKnown", 5);
            w.Town!.Known["mimic"] = new Knowledge { FirstReport = 0 };
            int home = w.StairTiles.First(t => t / w.W < w.FloorHeight);
            for (int n = 0; n < 15; n++) Made(w, new Blueprint { Species = "human", Class = Masters[n % 5], Level = 5 + n, Rank = 3 + n % 2, Name = $"Veteran {n}" }, home);
            for (int d = 0; d < 40; d++) { (horror.Energy, horror.LifespanTicks) = (horror.MaxEnergy, long.MaxValue / 4); Run(w, 600); }
            return (Dead: horror.VictimsOfGuild - 6, Home: w.LeftForDead, Closed: w.Chronicle.Any(e => e.Text.Contains("has closed floor")), horror.Alive, Fallen: w.Town.Fallen);
        }).ToList();
        check(results.All(r => r.Dead <= 8), $"nobody sends one party after the other to the same monster ({string.Join(", ", results.Select(r => $"{r.Dead} dead of {r.Fallen}, {r.Home} left for dead, {(r.Alive ? r.Closed ? "floor closed" : "it lives" : "it was killed")}"))})");
    }

    private static void TiredSkills(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        // The same world, once without and once with a correction every half year.
        double[] share = [.. new[] { 0, 1 }.AsParallel().AsOrdered().Select(balance =>
        {
            var w = new World(content, 450, "dungeon", new WorldRules { Kinds = Variety.Many, Newcomers = true, SystemBalance = balance, SystemYears = 1 });
            Run(w, 24000 * 3 + 600);
            if (balance == 1)
            {
                var named = w.Chronicle.Where(e => e.Text.StartsWith("The System has counted")).Select(e => e.Text[(e.Text.IndexOf("beings know ") + 12)..e.Text.IndexOf(", and the world")]).ToList();
                check(named.Count == 3 && named[0] != named[1] && named[1] != named[2], $"the System does not complain about the same skill twice in a row ({string.Join(", ", named)})");
                check(w.DeedNeeded(content.Skills.First(s => s.Name == named[2]).Id) == 2 && w.DeedNeeded("nonsense") == 1, "a named skill needs twice the deed for some years");
            }
            return w.Creatures.Count(c => c.Knows("mana_sense")) / (double)w.Creatures.Count;
        })];
        check(share[1] < share[0], $"and it becomes rarer ({share[0]:P0} know Mana Sense without the System, {share[1]:P0} with it)");
    }

    private static void FloorsAreAges(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 460, "dungeon", new WorldRules { Kinds = Variety.Many });
        var opened = new List<int>();
        bool young = true;
        for (int d = 1; d <= 200; d++)
        {
            w.Core!.Mana = 200000; // as rich as in an old world
            int before = w.Floors.Count;
            Run(w, 600);
            if (w.Floors.Count == before) continue;
            opened.Add(d);
            young &= w.Creatures.Count(c => c.Person == null && w.FloorOf(c.Y) == before && c.Species.Tier >= 2 && !c.IsGuardian && c.LifeLog.Count > 0 && w.TickCount - c.LifeLog[0].Tick <= 600) <= 6; // the places have guards of their own
        }
        var pauses = opened.Skip(1).Zip(opened, (b, a) => b - a).ToList();
        check(pauses.Count >= 2 && pauses[0] >= 30 && pauses.Zip(pauses.Skip(1), (a, b) => b > a).All(x => x), $"even the richest core lets a floor settle, and longer every time (after {string.Join(", ", pauses)} days)");
        check(young, "a new floor does not open with a court of kings");
    }

    private static void NobodyFillsTheHalls(string dataDir, Action<bool, string> check)
    {
        var results = Enumerable.Range(470, 4).AsParallel().WithDegreeOfParallelism(2).Select(seed =>
        {
            var w = new World(Content.Load(dataDir), (ulong)seed, "dungeon", new WorldRules { Kinds = Variety.Many, Newcomers = true });
            Run(w, 24000 * 3);
            var beasts = w.Creatures.Where(c => c.Person == null).ToList();
            var most = beasts.GroupBy(c => c.Species.Lineage).MaxBy(g => g.Count())!;
            return (Count: beasts.Count, Kind: most.Key, Share: most.Count() / (double)beasts.Count, High: beasts.Count(c => c.Species.Tier > 0) / (double)beasts.Count);
        }).ToList();
        check(results.Count(r => r.Share <= 0.45) >= 3 && results.All(r => r.Share < 0.6 && r.Count is > 150 and < 2500), $"no kind fills the halls alone after three years ({string.Join(", ", results.Select(r => $"{r.Count} creatures, {r.Share:P0} {r.Kind}, {r.High:P0} higher forms"))})");
    }
}
