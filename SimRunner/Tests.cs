using IsekaiSim;

static class Tests
{
    private static int _failed;
    private static void Check(bool ok, string what)
    {
        lock (typeof(Tests)) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) _failed++; }
    }

    /// <summary>All tests, or only "core", "stories", "town", "god", "depth", "places", "journeys" or "rules", so that the parts can run at the same time.</summary>
    public static int Run(string dataDir, string part = "")
    {
        Action[] tests =
        [
            () => SameSeed(dataDir), () => Invariants(dataDir), () => Heredity(dataDir),
            () => Mods(dataDir), () => ExampleMod(dataDir),
            () => Learning(dataDir), () => Evolving(dataDir), () => SkillRules(dataDir), () => Undead(dataDir), () => SkillMod(dataDir),
            () => FloorsAndDigging(dataDir), () => MonsterCores(dataDir), () => DungeonCoreActs(dataDir), () => AntColony(dataDir), () => DungeonSameSeed(dataDir),
            () => Bodies(dataDir), () => LootAndTraps(dataDir), () => SaveAndLoad(dataDir), () => BrokenSaves(dataDir), () => ChangedMods(dataDir), () => CoreAccident(dataDir),
            () => ManaKinds(dataDir), () => WearAndCraft(dataDir), () => TownLife(dataDir), () => TownRules(dataDir), () => CoreLife(dataDir), () => Tiers(dataDir), () => GuardianDuels(dataDir), () => Bonds(dataDir),
        ];
        Action[] stories =
        [
            () => Memories(dataDir), () => Legends(dataDir), () => Stories(dataDir), () => Mixes(dataDir), () => Dealings(dataDir), () => Rarities(dataDir), () => Hearts(dataDir), () => Turns(dataDir), () => Customs(dataDir),
        ];
        if (part is "god" or "stories" or "town" or "depth" or "places" or "balance" or "rules" or "journeys" or "faith" or "inn") tests = [];
        if (part is "" or "stories") tests = [.. tests, .. stories];
        if (part is "" or "god") tests = [.. tests, .. GodTests.All(dataDir, Check)];
        if (part is "" or "town") tests = [.. tests, .. TownTests.All(dataDir, Check)];
        if (part is "" or "depth") tests = [.. tests, .. DepthTests.All(dataDir, Check)];
        if (part is "" or "journeys") tests = [.. tests, .. JourneyTests.All(dataDir, Check)];
        if (part is "" or "places") tests = [.. tests, .. PlaceTests.All(dataDir, Check)];
        if (part is "" or "balance") tests = [.. tests, .. BalanceTests.All(dataDir, Check)];
        if (part is "" or "faith") tests = [.. tests, .. FaithTests.All(dataDir, Check)];
        if (part is "" or "inn") tests = [.. tests, .. InnTests.All(dataDir, Check)];
        if (part is "" or "rules") tests = [.. tests, .. RuleTests.All(dataDir, Check)];
        Parallel.ForEach(tests, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, t =>
        {
            try { t(); } catch (Exception e) { Check(false, e.ToString()); }
        });
        Console.WriteLine(_failed == 0 ? "All tests passed" : $"{_failed} checks failed");
        return _failed == 0 ? 0 : 1;
    }

    private static void SameSeed(string dataDir)
    {
        var content = Content.Load(dataDir);
        ulong Final(ulong seed) { var w = new World(content, seed); for (int i = 0; i < 12000; i++) w.Tick(); return w.Fingerprint(); }
        ulong a = Final(7);
        Check(a == Final(7), "same seed gives the same world after 20 days");
        Check(a != Final(8), "another seed gives another world");
    }

    private static void Invariants(string dataDir)
    {
        var content = Content.Load(dataDir);
        Check(content.Problems.Count == 0, "base content loads without problems " + string.Join("; ", content.Problems));
        bool inRock = false, badEnergy = false, badMoss = false, jumped = false, crowded = false;
        var w = new World(content, 3);
        var last = new Dictionary<int, (int, int)>();
        for (int i = 0; i < 20000; i++)
        {
            w.Tick();
            foreach (var c in w.Creatures)
            {
                inRock |= !w.Open(c.X, c.Y);
                badEnergy |= !(c.Energy >= 0 && c.Energy <= c.MaxEnergy + 1e-6) || !(c.Hp > 0 && c.Hp <= c.MaxHp + 1e-6);
                if (last.TryGetValue(c.Id, out var p)) jumped |= Math.Max(Math.Abs(p.Item1 - c.X), Math.Abs(p.Item2 - c.Y)) > 1;
                last[c.Id] = (c.X, c.Y);
            }
            if (i % 500 == 0) crowded |= w.Creatures.Where(c => c.Hidden).GroupBy(c => (c.X, c.Y))
                .Any(g => g.Count() > w.Def.BurrowSpace || !w.Burrow[g.Key.Y * w.W + g.Key.X]);
            if (i % 500 == 0) badMoss |= w.Moss.Any(m => !(m >= 0 && m <= 1));
        }
        Check(!inRock, "nobody stands inside rock");
        Check(!jumped, "nobody moves more than one tile per tick");
        Check(!badEnergy, "energy and health stay within their limits");
        Check(!crowded, "burrows never hold more than they have space for");
        Check(!badMoss, "moss stays between 0 and 1");
        Check(w.Creatures.Select(c => c.Id).Distinct().Count() == w.Creatures.Count, "ids are unique");
    }

    private static void Heredity(string dataDir)
    {
        var r = new Rng(1);
        var strong = Genes.Random(r); strong.Strength = 1.4;
        var weak = Genes.Random(r); weak.Strength = 0.7;
        double Average(Genes a) => Enumerable.Range(0, 2000).Average(_ => Genes.Mix(a, a, r).Strength);
        Check(Average(strong) > 1.35 && Average(weak) < 0.75, "children take after their parents");
        var w = new World(Content.Load(dataDir), 5);
        for (int i = 0; i < 12000; i++) w.Tick();
        Check(w.Creatures.Any(c => c.MotherId > 0 && c.FatherId > 0 && c.Generation > 1), "births record both parents");
        Check(w.Creatures.Any(c => c.Species.Id == "slime" && c.MotherId > 0 && c.FatherId < 0), "slimes split with one parent");
    }

    private static Creature First(World w, string species) => w.Creatures.First(c => c.Species.Id == species && c.Adult);
    private static SkillDef SkillOf(World w, string id) => w.Content.Skills.First(s => s.Id == id);
    private static void Run(World w, int ticks) { for (int i = 0; i < ticks; i++) w.Tick(); }

    private static void Learning(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 11);
        var g = First(w, "goblin");
        var r = First(w, "rat");
        g.Deeds[(int)Deed.Poisoned] = 0.6;
        Check(!g.Knows("poison_resistance"), "a skill is not known before it is earned");
        Run(w, 110);
        Check(g.Knows("poison_resistance"), "surviving poison teaches Poison Resistance");
        g.Deeds[(int)Deed.Poisoned] += 5;
        Run(w, 110);
        Check(g.Find("poison_resistance")!.Level > 2, "more of the same raises its level");
        Check(!w.Give(r, SkillOf(w, "absorb"), SkillSource.Gift), "a rat cannot have the slime skill Absorb");
        w.Give(g, SkillOf(w, "tough_hide"), SkillSource.Learned, 5);
        w.Give(g, SkillOf(w, "pain_tolerance"), SkillSource.Learned, 5);
        double hp = g.MaxHp;
        Run(w, 110);
        Check(g.Knows("iron_body") && !g.Knows("tough_hide"), "two mastered skills merge into a new one");
        Check(w.Give(g, SkillOf(w, "devourer"), SkillSource.Gift) && !w.Give(r, SkillOf(w, "devourer"), SkillSource.Gift), "a unique skill has only one holder");
    }

    private static int NeededForGoblin(World w) => First(w, "goblin") is var g ? g.Species.Evolutions.Min(e => World.NeededLevel(g, e)) : 0;

    private static void Evolving(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 12);
        var g = First(w, "goblin");
        int needed = NeededForGoblin(w);
        g.Level = needed - 1;
        g.Genes.Strength = 1.5;
        g.Deeds[(int)Deed.Kills] = 100;
        g.Energy = g.MaxEnergy;
        Run(w, 700);
        Check(g.Species.Id == "goblin", "nobody evolves below the needed level");
        g.Level = needed + 1;
        for (int i = 0; i < 3000 && g.Species.Id == "goblin" && g.Alive; i++) { g.Energy = g.MaxEnergy; w.Tick(); }
        Check(g.Species.Lineage == "goblin" && g.Species.Tier == 1 && g.Level < 5 && g.LevelCap >= 20, $"a proven goblin evolves (now {g.Species.Name})");
        Check(g.FormerForms.SequenceEqual(["Goblin"]), "it remembers its old form");
        var all = w.Content.Species.Where(s => s.Tier > 0 && s.Origin == "" || s.Tier > 0 && !s.Undead).ToList();
        Check(all.All(s => s.Forms != null || s.Lineage is "hollow" or "thing" or "firebird" or "book" or "collector" or "thread" || w.Content.Evolutions.Any(e => e.To == s.Id)), "every evolved form can be reached");
    }

    private static void SkillRules(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 13);
        bool slots = false, twice = false, wrongBody = false, badBlood = false, lost = false;
        for (int i = 0; i < 60000; i++)
        {
            w.Tick();
            if (i % 600 != 0) continue;
            foreach (var c in w.Creatures)
            {
                slots |= c.SlotsUsed > c.Slots;
                twice |= c.Skills.Select(s => s.Def.Id).Distinct().Count() != c.Skills.Count;
                wrongBody |= c.Skills.Any(s => s.Def.OnlyFor.Count > 0 && !s.Def.OnlyFor.Contains(c.Species.Id) && !s.Def.OnlyFor.Contains(c.Species.Lineage));
                badBlood |= !(c.BloodStrength is >= 0 and <= 1) || c.Blood == null && c.BloodStrength > 0;
            }
            lost |= w.Creatures.SelectMany(c => c.Skills).Where(s => s.Def.Rarity == Rarity.Unique).GroupBy(s => s.Def.Id).Any(g => g.Count() > 1);
        }
        Check(!slots, "nobody has more learned skills than slots");
        Check(!twice, "nobody knows a skill twice");
        Check(!wrongBody, "body-bound skills stay with their species");
        Check(!badBlood, "blood strength stays between 0 and 1");
        Check(!lost, "unique skills stay unique in a long run");
        int gifts = w.SkillStats.Where(s => s.Key.Source == SkillSource.Gift).Sum(s => s.Value);
        double share = gifts / (double)w.TotalBorn;
        Check(share is > 0.012 and < 0.028, $"about 1 in 50 is born with a gift ({share:P1} of {w.TotalBorn})");
        bool blood = w.SkillStats.Any(s => s.Key.Source == SkillSource.Inherited);
        for (ulong seed = 14; seed < 18 && !blood; seed++) { var o = new World(w.Content, seed); Run(o, 48000); blood = o.SkillStats.Any(s => s.Key.Source == SkillSource.Inherited); }
        Check(blood, "some skills become hereditary");
        Check(w.Creatures.Any(c => c.Affinity.Count > 0), "children learn faster what their parents knew");
        Check(w.Bloodlines.Count >= 2, "bloodlines exist");
    }

    private static void Undead(string dataDir)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 14);
        Run(w, 12000);

        // Natural enemies. In some crypts one side dies out early, so more than one gets a chance.
        int bySlime = 0, byUndead = 0;
        for (ulong seed = 21; seed < 26 && (bySlime == 0 || byUndead == 0); seed++)
        {
            var crypt0 = new World(content, seed, "crypt");
            Run(crypt0, 15000);
            bySlime += crypt0.DeathCauses.Where(d => d.Key.StartsWith("undead") && d.Key.Contains("slime")).Sum(d => d.Value);
            byUndead += crypt0.DeathCauses.Where(d => d.Key.StartsWith("slime") && content.Species.Exists(s => s.Undead && d.Key.EndsWith(" " + s.Name.ToLowerInvariant()))).Sum(d => d.Value);
        }
        Check(bySlime > 0 && byUndead > 0, $"slimes and undead kill each other ({bySlime} undead, {byUndead} slimes)");

        // A goblin that can raise the dead.
        var g = First(w, "goblin");
        w.Give(g, SkillOf(w, "raise_dead"), SkillSource.Gift);
        for (int i = 0; i < 12000 && w.RisenStats.GetValueOrDefault("raised") == 0; i++)
        {
            g.Mp = 20; g.Energy = g.MaxEnergy; g.Hp = g.MaxHp; g.LifespanTicks = long.MaxValue;
            w.Tick();
        }
        var risen = w.Creatures.Find(c => c.Master == g);
        Check(risen != null && risen.Species.Undead, "Raise Dead turns a corpse into an undead servant");
        Check(risen != null && risen.FormerForms.Count > 0 && risen.Name.StartsWith("Risen "), "the undead remembers who it was");
        Check(w.Creatures.Where(c => c.Species.Undead && c.FormerForms.Count > 0).All(c => c.Name.StartsWith("Risen ")), "the risen keep their old names");

        World Quick(string world) { var x = new World(content, 15, world); Run(x, 24000); return x; }
        World cave = null!, crypt = null!;
        Parallel.Invoke(() => cave = Quick("cave"), () => crypt = Quick("crypt"));
        int a = cave.RisenStats.Values.Sum(), b = crypt.RisenStats.Values.Sum();
        Check(a <= 5 && b >= 10 && b > 5 * a, $"undead are rare in a cave ({a}) and common in a crypt ({b}) within a year");
        double eaten = cave.CorpseStats.GetValueOrDefault("slime") / cave.CorpseStats.Values.Sum();
        Check(eaten > 0.15, $"slimes clean up a good part of all corpses ({eaten:P0})");
        var slime = First(cave, "slime");
        Check(!World.CanRise(new Corpse { Body = slime, Energy = 10, FullEnergy = 10 }), "slimes never rise");
    }

    private static void FloorsAndDigging(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 31, "dungeon");
        Check(w.Floors.Count == 6 && w.HasTown && w.H == 6 * w.FloorHeight, "a town and five floors");
        Check(w.StairTiles.Count == 2 + 4 * 2 * w.Def.StairsPerFloor && w.StairTiles.All(t => !w.Rock[t] && w.StairsTo(w.StairsTo(t)) == t && Math.Abs(w.FloorOf(t / w.W) - w.FloorOf(w.StairsTo(t) / w.W)) == 1), "stairs connect neighbouring floors both ways");
        // The miner lives in a cave without adventurers, so that it can work in peace.
        var quiet = new World(w.Content, 31);
        var miner = First(quiet, "goblin");
        miner.Genes.Strength = 1.5;
        quiet.Give(miner, SkillOf(w, "toolmaking"), SkillSource.Gift);
        quiet.Give(miner, SkillOf(w, "mana_heart"), SkillSource.Gift, 5);
        bool jumped = false, inRock = false, crossedSight = false;
        var last = new Dictionary<int, int>();
        for (int i = 0; i < 9000; i++)
        {
            if (miner.Alive) { miner.Energy = miner.MaxEnergy; miner.Hp = miner.MaxHp; }
            quiet.Tick();
            w.Tick();
            foreach (var c in w.Creatures)
            {
                int tile = c.Y * w.W + c.X;
                inRock |= w.Rock[tile];
                // The one exception is a place whose doors lead to another place.
                bool door = c.LifeLog.Count > 0 && c.LifeLog[^1].Text.StartsWith("Opened a door in");
                if (last.TryGetValue(c.Id, out int old) && w.StairsTo(old) != tile && !door) jumped |= Math.Max(Math.Abs(old % w.W - c.X), Math.Abs(old / w.W - c.Y)) > 1;
                last[c.Id] = tile;
            }
        }
        for (int x = 0; x < w.W; x++) crossedSight |= w.CanSee(x, w.FloorHeight - 2, x, w.FloorHeight + 1);
        Check(!jumped && !inRock, "nobody walks through rock or jumps between floors without stairs");
        Check(!crossedSight, "nobody can see through the ground between floors");
        Check(w.StairsUsed > 0, $"creatures use the stairs ({w.StairsUsed} times in 15 days)");
        Check(miner.HasPickaxe && miner.Deeds[(int)Deed.TilesDug] > 0, $"a toolmaker makes a pickaxe and digs ({miner.Deeds[(int)Deed.TilesDug]} tiles)");
        Check(w.Creatures.Where(c => c.Deeds[(int)Deed.TilesDug] > 0).All(c => c.HasPickaxe || c.Mod(Stat.Dig) > 0), "nobody digs without a tool or a skill");
        bool border = true;
        for (int y = 0; y < w.H; y++)
            for (int x = 0; x < w.W; x++)
                if (x == 0 || x == w.W - 1 || y % w.FloorHeight == 0 || y % w.FloorHeight == w.FloorHeight - 1) border &= w.Rock[y * w.W + x];
        Check(border, "the outer walls of every floor hold");
    }

    private static void MonsterCores(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 32);
        var g = First(w, "goblin");
        g.Level = 9;
        g.CoreSize = 5;
        Run(w, 10);
        double strength = g.Strength;
        g.CoreSize = 80;
        Run(w, 10);
        Check(g.CoreRank == 4 && g.Strength > strength * 1.05, "a stronger core makes its owner stronger");
        w.LooseCores.Add(new LooseCore { X = g.X, Y = g.Y, Size = 100, From = "a test", FadeTick = long.MaxValue });
        double before = g.CoreSize;
        for (int i = 0; i < 2000 && w.LooseCores.Count > 0 && g.Alive; i++) { g.Energy = g.MaxEnergy; g.Hp = g.MaxHp; w.Tick(); }
        Check(w.LooseCores.Count == 0 && w.CoresAbsorbed == 1, "a core on the ground is found and absorbed");
        var weak = w.Creatures.First(c => c.Species.Id == "goblin" && c.Adult && c != g);
        weak.Level = 5;
        weak.CoreSize = 2;
        w.LooseCores.Add(new LooseCore { X = weak.X, Y = weak.Y, Size = 500, From = "a legend", FadeTick = long.MaxValue });
        double size = 0;
        for (int i = 0; i < 2000 && w.LooseCores.Count > 0; i++) { weak.Energy = weak.MaxEnergy; w.Tick(); }
        size = w.Creatures.SelectMany(c => c.LifeLog).Count(l => l.Text.Contains("cracked"));
        Check(size >= 1 || w.DeathCauses.Keys.Any(k => k.Contains("shattered core")), "too much foreign mana cracks a core");
    }

    private static void DungeonCoreActs(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 33, "dungeon");
        Run(w, 600);
        w.Core!.Mana = 700;
        Run(w, 600);
        Check(w.Core.Guardian is { Alive: true, IsGuardian: true } && w.FloorOf(w.Core.Guardian.Y) == w.FloorOf(w.Core.Y), "the core creates a guardian beside it");
        var rock = (bool[])w.Rock.Clone();
        var mana = (float[])w.Mana.Clone();
        w.Core.Mana = 100000;
        Run(w, 600);
        Check(w.Floors.Count == 7 && w.FloorOf(w.Core.Y) == 6 && w.StairTiles.Count == 2 + 5 * 2 * w.Def.StairsPerFloor, "with enough mana the dungeon grows a floor and the core sinks into it");
        Check((w.Core.Acts.ContainsKey("ley lines bent") || mana.AsSpan().SequenceEqual(w.Mana.AsSpan(0, mana.Length))) && w.Rock.Take(rock.Length).Zip(rock).Skip(w.W * w.FloorHeight).All(p => !p.First || p.Second), "the older floors stay as they were");
        foreach (var c in w.Creatures.Where(c => c.Species.Lineage == "slime")) c.LifespanTicks = 0;
        Run(w, 5);
        foreach (var c in w.Creatures.Where(c => c.Species.Lineage == "slime")) c.LifespanTicks = 0;
        w.Core.Mana = 100000;
        Run(w, 1800);
        Check(w.Core.Acts.GetValueOrDefault("species restored") == 1 && w.Creatures.Any(c => c.Species.Lineage == "slime"), "the core brings back a lineage that died out");
    }

    private static void AntColony(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 35, "dungeon"); // in world 34 she is killed early
        var colony = w.Colonies.Single(c => c.Queen!.Species.Lineage == "ant");
        int members = colony.Members, nest = colony.NestTiles.Count;
        Check(members >= 10 && colony.Queen != null, "a colony starts with a queen and helpers");
        int soldiers = 0, largest = 0; // what it has reached counts, a war may cost it half of that again
        for (int i = 0; i < 25; i++) { Run(w, 600); (soldiers, largest) = (Math.Max(soldiers, colony.Soldiers), Math.Max(largest, colony.Members)); }
        Check(largest > members * 1.5, $"it grows ({members} to {largest} ants)");
        Check(colony.NestTiles.Count > nest && w.Creatures.Any(c => c.Colony == colony && c.Deeds[(int)Deed.TilesDug] > 0), $"it digs its nest ({nest} to {colony.NestTiles.Count} tiles)");
        Check(w.Creatures.Where(c => c.Colony == colony).Sum(c => c.Deeds[(int)Deed.FoodCarried]) > 100, "workers carry food home");
        Check(soldiers > 0 && colony.Food <= colony.FoodSpace, "it raises soldiers, and its store has a limit");
        foreach (var c in w.Creatures.Where(c => c.Colony == colony && c.Species.Caste == "queen")) c.LifespanTicks = 0;
        Run(w, 5);
        Check(colony.Queen == null, "the queen can die");
        int left = w.Creatures.Count(c => c.Colony == colony);
        Run(w, 3000);
        Check(w.Creatures.Count(c => c.Colony == colony) <= left, "without a queen nobody hatches");
        foreach (var c in w.Creatures.Where(c => c.Colony == colony)) c.LifespanTicks = 0;
        Run(w, 700);
        Check(colony.Ended && colony.NestTiles.All(t => !w.Nest[t]), "a colony without members ends");
    }

    private static void Bodies(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 41);
        var g = First(w, "goblin");
        double hp = g.MaxHp, threat = g.Threat;
        for (int i = 0; i < 24000 && g.Parts.Sum(p => p.Level) < 12; i++)
        {
            (g.Energy, g.Hp, g.LifespanTicks) = (g.MaxEnergy * 0.5, g.MaxHp, long.MaxValue); // always hungry
            w.Tick();
        }
        Check(g.Parts.Sum(p => p.Level) >= 5, $"eating builds up body parts ({string.Join(", ", g.Parts.Select(p => $"{p.Def.Name} {p.Level}"))})");
        Check(g.Parts.All(p => g.Species.Parts.Contains(p.Def) && p.Level <= p.Def.MaxLevel), "only parts of its own family, up to their limit");
        Check(g.Threat > threat, "better parts make it stronger");
        Run(w, 24000);
        var changed = w.Creatures.SelectMany(c => c.Parts).Where(p => p.Mutations.Count > 0).ToList();
        Check(changed.Count > 0 && changed.All(p => p.Chosen.All(m => m.At <= p.Level)), $"parts mutate at the right level ({w.MutationStats.Values.Sum()} mutations)");
    }

    private static void LootAndTraps(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 42, "dungeon");
        Run(w, 1200);
        // The story of the sword happens in a quiet cave, where no adventurer is faster.
        var cave = new World(w.Content, 42);
        var g = First(cave, "goblin");
        var sword = new Item { Def = w.Content.Items.First(i => i.Id == "iron_sword") };
        var chest = new Chest { X = g.X, Y = g.Y };
        chest.Items.Add(sword);
        cave.Chests.Add(chest);
        for (int i = 0; i < 3000 && !chest.Opened; i++) { (g.Energy, g.Hp) = (g.MaxEnergy, g.MaxHp); cave.Tick(); }
        var owner = cave.Creatures.Find(c => c.Items.Contains(sword));
        Check(chest.Opened && owner != null && owner.Mod(Stat.Damage) >= 0.2, "a goblin opens a chest and takes the sword");
        if (owner != null)
        {
            owner.LifespanTicks = 0;
            Run(cave, 2);
            bool kept = cave.Corpses.Any(k => k.Items.Contains(sword)) || cave.LooseItems.Any(l => l.Item == sword) || cave.Creatures.Any(c => c.Items.Contains(sword));
            Check(!owner.Alive && kept, "the sword outlives its owner");
            Check(sword.History.Count >= 2, "and remembers its story");
        }
        Run(w, 24000);
        Check(w.Core!.Acts.GetValueOrDefault("chests placed") > 0 && w.Core.Acts.GetValueOrDefault("traps set") > 0, $"the core places chests and traps ({string.Join(", ", w.Core.Acts.Select(a => a.Key + " " + a.Value))}; {w.Core.EarnedYesterday:0} mana a day)");
        Check(w.Traps.All(t => !w.Rock[t.Key] && w.StairsTo(t.Key) < 0 && t.Value.Y * w.W + t.Value.X == t.Key), "traps lie on open ground, never on stairs");
        Check(w.Creatures.All(c => c.Items.Count == 0 || c.Species.UsesItems), "only those with hands carry items");
        Check(w.Creatures.All(c => c.Items.GroupBy(i => i.Def.Slot).All(s => s.Count() == 1)), "one item per slot");
        // A floor full of traps catches somebody.
        var spike = w.Content.Traps.First(t => t.Id == "spike_pit");
        for (int i = w.W * w.FloorHeight; i < 2 * w.W * w.FloorHeight; i++)
            if (!w.Rock[i] && w.StairsTo(i) < 0) w.Traps.TryAdd(i, new Trap { X = i % w.W, Y = i / w.W, Def = spike });
        Run(w, 600);
        Check(w.Traps.Values.Sum(t => t.Caught) > 10, $"traps catch the careless ({w.Traps.Values.Sum(t => t.Caught)})");
    }

    private static void SaveAndLoad(string dataDir)
    {
        var content = Content.Load(dataDir);
        string dir = Path.Combine(Path.GetTempPath(), "isekai_save_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Parallel.ForEach(new[] { ("dungeon", 15000), ("crypt", 18000), ("cave", 15000) }, x =>
            {
                var (kind, ticks) = x;
                string file = Path.Combine(dir, kind + ".isekai");
                var w = new World(content, 51, kind);
                Run(w, ticks + 37);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                SaveGame.Save(w, file);
                long saved = watch.ElapsedMilliseconds;
                var copy = SaveGame.Load(content, file);
                Check(copy.Fingerprint() == w.Fingerprint(), $"{kind}: a loaded world equals the saved one ({w.Creatures.Count} creatures, {new FileInfo(file).Length / 1024} KB, {saved} + {watch.ElapsedMilliseconds - saved} ms)");
                Run(w, 6000);
                Run(copy, 6000);
                Check(copy.Fingerprint() == w.Fingerprint(), $"{kind}: and continues exactly like the original for 10 days");
                Check(copy.Chronicle.SequenceEqual(w.Chronicle) && copy.Bloodlines.Count == w.Bloodlines.Count && copy.History.Count == w.History.Count
                    && copy.Creatures.Zip(w.Creatures).All(p => p.First.FullName == p.Second.FullName && p.First.Skills.Count == p.Second.Skills.Count && p.First.Items.Count == p.Second.Items.Count),
                    $"{kind}: chronicle, bloodlines, names, skills and items match");
                var info = SaveGame.Peek(file);
                Check(info.Seed == 51 && info.Creatures > 0 && info.World == w.Def.Name, $"{kind}: the save can be listed without loading it");
            });
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void BrokenSaves(string dataDir)
    {
        var content = Content.Load(dataDir);
        string dir = Path.Combine(Path.GetTempPath(), "isekai_broken_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "mods", "m", "species"));
        try
        {
            string good = Path.Combine(dir, "good.isekai"), bad = Path.Combine(dir, "bad.isekai");
            var w = new World(content, 52);
            Run(w, 600);
            SaveGame.Save(w, good);
            string Error(Content c, string file) { try { SaveGame.Load(c, file); return ""; } catch (SaveException e) { return e.Message; } }
            File.WriteAllText(bad, "hello");
            Check(Error(content, bad).Contains("not a saved world"), "a foreign file is refused");
            var bytes = File.ReadAllBytes(good);
            File.WriteAllBytes(bad, bytes[..(bytes.Length / 2)]);
            Check(Error(content, bad) != "", "a cut-off save is refused: " + Error(content, bad));
            // Flip single bits everywhere: every result must be a clear refusal or the untouched world.
            var random = new Random(1);
            int wrong = 0, refused = 0;
            for (int i = 0; i < 160; i++)
            {
                var broken = (byte[])bytes.Clone();
                broken[i < 60 ? i : random.Next(bytes.Length)] ^= (byte)(1 << random.Next(8));
                File.WriteAllBytes(bad, broken);
                try { SaveGame.Peek(bad); } catch (SaveException) { } catch { wrong++; }
                try { if (SaveGame.Load(content, bad).Fingerprint() != w.Fingerprint()) wrong++; } catch (SaveException) { refused++; } catch { wrong++; }
            }
            Check(wrong == 0 && refused > 80, $"damaged saves are always refused cleanly ({refused} of 160, {wrong} wrong)");

            // A mod that changes the order of species, and one that is missing later.
            File.WriteAllText(Path.Combine(dir, "mods", "m", "mod.json"), """{ "id": "m" }""");
            File.WriteAllText(Path.Combine(dir, "mods", "m", "species", "a.json"), """{ "id": "bat", "copy_from": "rat", "name": "Bat", "lineage": "bat", "start_count": 20 }""");
            var modded = Content.Load(dataDir, Path.Combine(dir, "mods"));
            var old = SaveGame.Load(modded, good);
            Run(old, 700);
            Check(old.Population.Length == modded.Species.Count && old.History.All(h => h.Length == modded.Species.Count), "an old world can be loaded after adding a mod");
            var withBats = new World(modded, 53);
            Run(withBats, 600);
            SaveGame.Save(withBats, bad);
            Check(Error(content, bad).Contains("needs the mod m"), "a missing mod is named: " + Error(content, bad));
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void ChangedMods(string dataDir)
    {
        string dir = Path.Combine(Path.GetTempPath(), "isekai_changed_" + Guid.NewGuid().ToString("N"));
        Content With(string name, string folder, string json)
        {
            string mod = Path.Combine(dir, name, "m");
            Directory.CreateDirectory(Path.Combine(mod, folder));
            File.WriteAllText(Path.Combine(mod, "mod.json"), """{ "id": "m" }""");
            File.WriteAllText(Path.Combine(mod, folder, "a.json"), json);
            return Content.Load(dataDir, Path.Combine(dir, name));
        }
        try
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "w.isekai");
            var w = new World(Content.Load(dataDir), 61, "dungeon");
            Run(w, 1300);
            SaveGame.Save(w, file);

            var more = SaveGame.Load(With("floors", "worlds", """{ "id": "dungeon", "floors": [ { "name": "A" }, { "name": "B" }, { "name": "C" }, { "name": "D" } ] }"""), file);
            more.Core!.Mana = 100000;
            Run(more, 1300);
            Check(more.Floors.Count > 6, "a world still grows after a mod changed its floors");

            var heartless = SaveGame.Load(With("heartless", "worlds", """{ "id": "dungeon", "core": null }"""), file);
            foreach (var c in heartless.Creatures.Take(20)) c.LifespanTicks = 0;
            Run(heartless, 1300);
            Check(heartless.Core == null, "a world runs on after a mod removed its core");

            var strong = SaveGame.Load(With("strong", "skills", """{ "id": "burrowing", "effects": { "armor": 5 } }"""), file);
            Check(strong.Creatures.Where(c => c.Species.Id == "ant_worker").All(c => c.Mod(Stat.Armor) >= 5), "changed skills work at once in an old world");

            var clumsy = new World(With("clumsy", "species", """[{ "id": "hobgoblin", "uses_items": false }, { "id": "goblin_scout", "uses_items": false }, { "id": "goblin_shaman", "uses_items": false }]"""), 62);
            var g = First(clumsy, "goblin");
            var item = new Item { Def = clumsy.Content.Items.First(i => i.Id == "iron_sword") };
            g.Items.Add(item);
            (g.Level, g.Genes.Strength) = (10, 1.5);
            g.Deeds[(int)Deed.Kills] = 100;
            for (int i = 0; i < 3000 && g.Species.Id == "goblin" && g.Alive; i++) { (g.Energy, g.Hp) = (g.MaxEnergy, g.MaxHp); clumsy.Tick(); }
            bool somewhere = clumsy.LooseItems.Any(l => l.Item == item) || clumsy.Creatures.Any(c => c != g && c.Items.Contains(item));
            Check(g.Species.Id != "goblin" && g.Items.Count == 0 && somewhere, "a form without hands drops its things");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void CoreAccident(string dataDir)
    {
        // A hungry, wounded goblin finds a body with a core that is far too strong, and a sword.
        bool died = false, kept = true;
        for (ulong seed = 71; seed < 77 && !died; seed++)
        {
            var w = new World(Content.Load(dataDir), seed);
            var g = First(w, "goblin");
            (g.Level, g.Energy, g.CoreSize) = (5, g.MaxEnergy * 0.3, 2);
            var sword = new Item { Def = w.Content.Items.First(i => i.Id == "iron_sword") };
            var k = new Corpse { X = g.X, Y = g.Y, Body = First(w, "rat"), Energy = 60, FullEnergy = 60, RotTick = 100000, Core = 50 };
            k.Items.Add(sword);
            w.Corpses.Add(k);
            for (int i = 0; i < 300 && g.Alive; i++) { g.Hp = Math.Min(g.Hp, g.MaxHp * 0.4); w.Tick(); }
            died |= w.DeathCauses.Keys.Any(c => c.Contains("shattered core"));
            kept &= w.Corpses.Any(c => c.Items.Contains(sword)) || w.LooseItems.Any(l => l.Item == sword) || w.Creatures.Any(c => c.Items.Contains(sword));
        }
        Check(died && kept, "nothing is lost when a shattered core kills someone while looting");
    }

    private static void ManaKinds(string dataDir)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 81, "crypt");
        int Tiles(string id) => Enumerable.Range(0, w.Rock.Length).Count(i => !w.Rock[i] && w.KindAt(i)?.Id == id);
        Check(Tiles("dark") > 50 && Tiles("light") > 20, $"the crypt has dark mana and a spring of light ({Tiles("dark")} and {Tiles("light")} tiles)");
        Run(w, 15000);
        Check(w.Creatures.Any(c => c.Attunement != null) && w.Creatures.All(c => c.AttunementStrength is >= 0 and <= 1), "creatures become attuned to the mana around them");
        Check(w.Creatures.Any(c => c.MotherId > 0 && c.Attunement != null && c.LifeLog.All(l => !l.Text.Contains("attuned"))), "and pass it on to their young");
        int inLight = Enumerable.Range(0, w.Rock.Length).First(i => !w.Rock[i] && w.KindAt(i)?.Id == "light");
        var rat = First(w, "rat");
        Check(w.KindAt(inLight)!.Rising == 0, "the dead do not rise in the light");
        var bone = w.Creatures.FirstOrDefault(c => c.Species.Undead);
        if (bone != null)
        {
            double hp = bone.Hp = bone.MaxHp;
            for (int i = 0; i < 60 && bone.Alive; i++) { (bone.X, bone.Y) = (inLight % w.W, inLight / w.W); w.Tick(); }
            Check(!bone.Alive || bone.Hp < hp, "light burns the undead");
        }
        // The same slime in fire: harmed at first, at home once attuned.
        var cave = new World(content, 82);
        var slime = First(cave, "slime");
        int fire = Enumerable.Range(0, cave.Rock.Length).FirstOrDefault(i => !cave.Rock[i] && cave.KindAt(i)?.Id == "fire", -1);
        for (ulong seed = 83; fire < 0 && seed < 99; seed++)
        {
            cave = new World(content, seed);
            slime = First(cave, "slime");
            fire = Enumerable.Range(0, cave.Rock.Length).FirstOrDefault(i => !cave.Rock[i] && cave.KindAt(i)?.Id == "fire", -1);
        }
        for (int i = 0; i < 9000 && slime.Attunement == null; i++) { (slime.X, slime.Y, slime.Energy, slime.Hp, slime.LifespanTicks) = (fire % cave.W, fire / cave.W, slime.MaxEnergy * 0.7, slime.MaxHp, long.MaxValue); cave.Tick(); }
        Check(slime.Attunement?.Id == "fire" && slime.Mod(Stat.FireResistance) > 0, "a slime that lives in fire becomes a creature of fire");
    }

    private static void WearAndCraft(string dataDir)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 91);
        var g = First(w, "goblin");
        var club = new Item { Def = content.Items.First(i => i.Id == "iron_sword") };
        g.Items.Add(club);
        w.Give(g, SkillOf(w, "night_vision"), SkillSource.Gift);
        double armed = g.Mod(Stat.Damage);
        club.Condition = 0.0001;
        for (int i = 0; i < 6000 && club.Condition > 0; i++) { (g.Energy, g.Hp, g.LifespanTicks) = (g.MaxEnergy * 0.4, g.MaxHp, long.MaxValue); w.Tick(); }
        Check(club.Condition == 0 && club.Strength == 0 && g.Mod(Stat.Damage) < armed, "a worn weapon breaks and is useless then");
        club.Enchantments.Add(content.Enchantments.First(e => e.Id == "renewal"));
        g.Items.RemoveAll(i => i != club);
        if (!g.Items.Contains(club)) g.Items.Add(club);
        Run(w, 601);
        Check(club.Condition > 0.3, $"an enchanted item mends itself ({club.Condition:P0} after a day)");

        var smith = w.Creatures.First(c => c.Species.Id == "goblin" && c.Adult && c != g);
        w.Give(smith, SkillOf(w, "toolmaking"), SkillSource.Learned, 2);
        smith.Items.Clear();
        smith.Bag["bone"] = 6;
        for (int i = 0; i < 6000 && smith.Items.Count == 0; i++) { (smith.Energy, smith.Hp, smith.LifespanTicks) = (smith.MaxEnergy, smith.MaxHp, long.MaxValue); w.Tick(); }
        Check(smith.Items.Exists(i => i.Def.Recipe.ContainsKey("bone")), $"a goblin makes a weapon from bones ({string.Join(", ", smith.Items.Select(i => i.FullName))})");
        Check(content.Items.Where(i => i.CraftedWith != "").All(i => i.Recipe.Count > 0), "everything that can be made has a recipe");
        Check(w.Creatures.All(c => c.Bag.Values.All(n => n > 0) && c.Bag.Values.Sum() <= 24), "bags hold only what fits");
    }

    private static void TownLife(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 101, "dungeon");
        var t = w.Town!;
        Check(t.Buildings.Select(b => b.Kind).Distinct().Count() == 7 && t.Buildings.All(b => !w.Rock[b.DoorY * w.W + b.DoorX]), $"the town has every kind of building, each with a door ({t.Buildings.Count})");
        Check(w.Creatures.Count(c => c.Person?.Job != "" && c.Person != null) == 6 && w.Creatures.Count(c => c.Person?.Job == "") == w.Def.StartAdventurers, "six craftsmen and the first adventurers live there");
        Check(t.Known.Count == 0, "at first nobody knows what is below");
        bool invaded = false, slots = false;
        string intruder = "";
        for (int i = 0; i < 24000; i++)
        {
            w.Tick();
            if (i % 100 != 0) continue;
            if (!invaded && w.Creatures.Find(c => c.Person == null && c.Master == null && !c.Welcome && c.Raid == null && w.FloorOf(c.Y) == 0) is { } guest)
            {
                invaded = true;
                intruder = $": {guest.FullName}, {guest.Kind}, {guest.Bond}, {guest.Goal}: {string.Join(" | ", guest.LifeLog.TakeLast(5).Select(l => l.Text))}";
            }
            slots |= w.Creatures.Any(c => c.Person is { Spares.Count: > 6 } || c.Person is { Gold: < -0.01 });
        }
        Check(!invaded, $"monsters stay out of the town{intruder}");
        Check(!slots, "nobody carries too much or spends gold they do not have");
        Check(t.TripsHome > 3 && t.Known.Count > 0, $"parties come home and report ({t.TripsHome} trips, known: {string.Join(", ", t.Known.Keys)})");
        Check(t.Traded > 50 && t.Stock.Count > 0, $"loot becomes gold ({t.Traded:0}) and stock");
        Check(w.ItemsRepaired > 0, $"the smith repairs ({w.ItemsRepaired} repairs, level {t.SmithLevel})");
        Check(t.Parties.All(p => p.Members.Count > 0 && p.Members.Contains(p.Leader) && p.Members.All(m => m.Alive && m.Person!.Party == p)), "every party has living members and a leader");
        Check(t.Quests.All(q => q.TakenBy == null || t.Parties.Contains(q.TakenBy)), "no quest is held by a party that is gone");
        Check(w.Creatures.Where(c => c.Person?.Class != null).All(c => c.Items.All(i => i.Def.Kind == "" || (i.Def.Slot == ItemSlot.Weapon ? c.Person!.Class!.Weapons : c.Person!.Class!.Armors).Contains(i.Def.Kind))), "everyone uses what fits their class");
        Check(w.ManaFromVisitors > 20, $"visitors feed the dungeon core ({w.ManaFromVisitors:0} mana in 40 days)");
        Check(w.Creatures.Where(c => c.Species.Lineage == "people").All(c => c.CoreSize == 0), "people do not grow monster cores");
    }

    private static void TownRules(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 102, "dungeon");
        var t = w.Town!;
        double usual = t.PriceFactor("rat_hide");
        for (int i = 0; i < 40000 && t.Parties.Count == 0; i++) w.Tick();
        var party = t.Parties[0];
        // A party that dies to the last member leaves no report.
        int known = t.Known.Count, fallen = t.Fallen;
        foreach (var m in party.Members.ToList()) m.LifespanTicks = 0;
        Run(w, 3);
        Check(!t.Parties.Contains(party) && t.Fallen > fallen && t.Known.Count == known, "a lost party leaves the guild without a report");
        Check(w.Chronicle.Any(e => e.Text.Contains("has not returned")), "and the chronicle notes it");
        // A flooded market.
        var seller = w.Creatures.First(c => c.Person is { Job: "", Party: null } && w.FloorOf(c.Y) == 0);
        double gold = seller.Person!.Gold;
        for (int i = 0; i < 30 && seller.Alive; i++) { seller.Bag["rat_hide"] = 20; (seller.Hp, seller.Energy, seller.LifespanTicks) = (seller.MaxHp, seller.MaxEnergy, long.MaxValue); Run(w, 400); }
        Check(t.PriceFactor("rat_hide") < usual, $"too much of one thing lowers its price ({usual:0.00} to {t.PriceFactor("rat_hide"):0.00})");
    }

    private static void CoreLife(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 111, "dungeon");
        string[] kinds = ["chambers dug", "moss grown", "champions raised", "keepers appointed", "ley lines bent", "treasures made"];
        for (int d = 0; d < 25 || d < 70 && (kinds.Count(a => w.Core!.Acts.ContainsKey(a)) < 2 || w.Core!.Level == 1); d++) { w.Core!.Mana = 1200; Run(w, 600); }
        string[] own = ["chambers dug", "moss grown", "champions raised", "keepers appointed", "ley lines bent", "treasures made"];
        Check(own.Count(a => w.Core!.Acts.ContainsKey(a)) >= 2, $"the core follows its nature ({w.Core!.Temper}: {string.Join(", ", w.Core.Acts.Select(a => a.Key + " " + a.Value))})");
        Check(w.Core.Level > 1 && w.Core.Hp <= w.Core.MaxHp, $"it grows with what it spends (level {w.Core.Level})");
        double before = w.Mana.Sum(m => (double)m);
        var hero = w.Creatures.First(c => c.Person is { Job: "" });
        w.ShatterCore(hero);
        Check(w.Core == null && w.CoreLostBy.Contains(hero.Name) && w.Creatures.All(c => !c.IsGuardian && !c.IsKeeper), "a core can be destroyed, and its servants are free");
        Check(hero.Items.Exists(i => i.Def.Id == "core_shard") || hero.Person!.Spares.Exists(i => i.Def.Id == "core_shard"), "the victor takes a shard of it");
        int floors = w.Floors.Count;
        Run(w, 9000);
        Check(w.ManaLeft < 0.9 && w.Mana.Sum(m => (double)m) < before && w.Floors.Count == floors, $"without a core the mana fades ({w.ManaLeft:P0} after 15 days) and nothing grows");
        string file = Path.Combine(Path.GetTempPath(), "isekai_core_" + Guid.NewGuid().ToString("N"));
        try
        {
            SaveGame.Save(w, file);
            var copy = SaveGame.Load(w.Content, file);
            Run(w, 1300); Run(copy, 1300);
            Check(copy.Fingerprint() == w.Fingerprint(), "a dying dungeon can be saved too");
        }
        finally { File.Delete(file); }
        for (int d = 0; d < 400 && w.Core == null; d++)
        {
            if (d == 0) { var strong = w.Creatures.First(c => c.Person == null && c.Species.Lineage == "goblin" && c.Adult); strong.CoreSize = 900; }
            foreach (var c in w.Creatures) if (c.CoreSize >= 900) (c.LifespanTicks, c.Hp, c.Energy) = (long.MaxValue / 4, c.MaxHp, c.MaxEnergy);
            if (w.Creatures.Count > 900) foreach (var c in w.Creatures.Where(c => c.Species.Id == "rat").Take(300)) c.LifespanTicks = 0; // keeps the test short
            Run(w, 600);
        }
        Check(w.Core != null && w.CoresReborn == 1, $"in time a new core forms ({w.Core?.Name})");
    }

    private static void Memories(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 141);
        var g = First(w, "goblin");
        var child = w.Creatures.First(c => c.Species.Id == "goblin" && c != g);
        var beast = w.Creatures.First(c => c.Species.Id == "rat");
        (child.MotherId, child.MotherName) = (g.Id, g.Name);
        (child.X, child.Y, beast.X, beast.Y) = (g.X, g.Y, g.X, g.Y);
        w.Tick();
        w.Slay(g, beast);
        Check(child.Memories.Exists(m => m.Id == beast.Id && m.Feeling <= World.Hatred && m.About.Contains("mother")), "a child does not forget who killed its mother");
        Check(!beast.Memories.Exists(m => m.Feeling != 0), "a rat does not think about it");
        int before = w.Avenged;
        w.Slay(beast, child);
        Check(w.Avenged == before + 1 && !child.Memories.Exists(m => m.Id == beast.Id) && w.Chronicle.Any(e => e.Text.Contains("has taken revenge")), "and one day it takes revenge");
        var d = new World(w.Content, 143, "dungeon");
        Run(d, 24000);
        int avenged = d.Avenged;
        for (ulong seed = 144; seed < 148 && avenged == 0; seed++) { var o = new World(w.Content, seed, "dungeon"); Run(o, 24000); avenged = o.Avenged; }
        Check(avenged > 0 && d.Creatures.All(c => c.Memories.Count <= 6 && c.Memories.Select(m => m.Id).Distinct().Count() == c.Memories.Count), $"grudges are settled by themselves ({d.Avenged} in a year, {d.LivesSaved} lives saved)");
        Check(d.Town!.Papers.Count == 4 && d.Town.Papers.All(p => p.Parts.Count >= 3), "a newspaper comes out every ten days");
    }

    private static void Legends(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 143, "dungeon");
        for (int i = 0; i < 200 * 600 && w.CrownHolder == null; i++) w.Tick();
        Check(w.CrownHolder is { } h && h.Knows("heavy_crown"), $"the Heavy Crown finds a head ({w.CrownHolder?.FullName})");
        var next = w.Creatures.First(c => c.Alive && c != w.CrownHolder && c.Adult && c.Person == null && c.Species.Lineage != w.CrownHolder!.Species.Lineage && !c.Species.Untouchable);
        var old = w.CrownHolder!;
        w.Slay(old, next);
        Check(w.CrownHolder == next && next.Knows("heavy_crown") && w.CrownLine.Count >= 2, "and belongs to whoever kills its holder");
        next.LifespanTicks = 0;
        w.Tick();
        Check(w.CrownHolder == null && !w.CrownBroken, "without a killer it waits for another head");
        var cat = w.Creatures.Find(c => c.Species.Untouchable);
        for (int i = 0; i < 2000 && cat == null; i++) { w.Tick(); cat = w.Creatures.Find(c => c.Species.Untouchable); }
        int lives = cat!.Lives;
        cat.LifespanTicks = 0;
        Run(w, 1300);
        var back = w.Creatures.Find(c => c.Species.Untouchable);
        Check(back != null && back != cat && back.Name == cat.Name && back.Lives == lives - 1 && w.Creatures.Count(c => c.Species.Untouchable) == 1, $"the cat comes back, with {back?.Lives} lives left");
        Check(w.Creatures.All(c => c.Target == null || !c.Target.Species.Untouchable), "and nobody has a quarrel with it");
    }

    private static void Stories(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 151, "dungeon");
        Run(w, 600);
        // What people say comes true, and fades again.
        var beast = w.Creatures.First(c => c.Species.Id == "rat" && c.Adult);
        beast.Genes.Endurance = 4; // it has to live long enough to become famous
        double strength = beast.Strength;
        for (int d = 0; d < 4; d++) { w.Gossip(beast, 5); beast.LifespanTicks = long.MaxValue / 4; for (int i = 0; i < 600; i++) { (beast.Hp, beast.Energy) = (beast.MaxHp, beast.MaxEnergy); w.Tick(); } }
        Check(beast.Alive && beast.Knows("as_they_say", 5) && beast.Strength > strength * 1.05 && beast.Title.Contains(" of "), $"a rat becomes what people say ({beast.FullName}, strength {strength:0.0} to {beast.Strength:0.0}, level {beast.Find("as_they_say")?.Level})");
        // An adventurer with an open quest dies and rises.
        Creature? dead = null;
        for (int i = 0; i < 24000 && dead == null; i++) { w.Tick(); dead = w.Creatures.Find(c => c.Person?.Party is { Quest: { Complete: false, Kind: QuestKind.Hunt or QuestKind.Gather }, State: PartyState.Hunting, Members.Count: > 1 } && w.FloorOf(c.Y) > 0); }
        Check(dead != null, "a party is on a quest");
        if (dead != null)
        {
            w.Slay(dead, w.Creatures.First(c => c.Species.Id == "rat" && c != beast));
            var risen = w.Raise(w.Corpses.Last(k => k.Body == dead), null, "mana");
            Check(risen?.Oath != null, "death does not end the quest");
            for (int i = 0; i < 1100 && w.OathsKept == 0; i++) w.Tick();
            Check(w.OathsKept == 1 && !risen!.Alive && w.Chronicle.Any(e => e.Text.Contains("put a finished quest on the table")), "the dead walks into the guild, delivers it, and is gone");
        }
        // A troll at the stairs.
        int stairs = w.StairTiles.First(t => w.FloorOf(t / w.W) == 2);
        int spot = Enumerable.Range(-1, 3).SelectMany(y => Enumerable.Range(-1, 3).Select(x => stairs + y * w.W + x)).First(t => t != stairs && !w.Rock[t] && w.StairsTo(t) < 0);
        w.CreateCreature("toll_troll", spot % w.W, spot / w.W);
        for (int d = 0; d < 40 && w.TollsPaid == 0; d++) Run(w, 600);
        var troll = w.Creatures.Find(c => c.Species.TakesToll);
        Check(troll != null && w.TollsPaid > 0 && Math.Max(Math.Abs(troll.X - spot % w.W), Math.Abs(troll.Y - spot / w.W)) <= 1, $"the troll sits at the stairs and is paid ({(troll == null ? "" : string.Join(", ", troll.Tolls.Select(k => $"{k.Value:0} {k.Key}")))})");
        // Orphans, in worlds where there is time for it.
        int adopted = 0;
        World o = w;
        for (ulong seed = 152; seed < 158 && adopted == 0; seed++) { o = new World(w.Content, seed, "dungeon"); Run(o, 24000); adopted = o.Adopted; }
        Check(adopted > 0 && o.Chronicle.Any(e => e.Text.Contains("does not eat it")), $"an orphan is taken in by another kind ({adopted})");
    }

    private static void Mixes(string dataDir)
    {
        var content = Content.Load(dataDir);
        WorldRules Rules() => new() { Kinds = Variety.Many, Newcomers = true, SystemBalance = 2, SystemYears = 1 };
        var mixes = Enumerable.Range(200, 40).Select(s => new World(content, (ulong)s, "dungeon", Rules())).Select(w => w.Creatures.Where(c => c.Person == null).Select(c => c.Species.Lineage).ToHashSet()).ToList();
        var always = mixes.Aggregate((a, b) => a.Intersect(b).ToHashSet());
        Check(always.Count == 0, $"no monster is certain to be in a dungeon ({string.Join(", ", always)})");
        Check(mixes.All(m => m.Count >= 3) && mixes.Select(m => string.Join(",", m.Order())).Distinct().Count() > 35, $"every dungeon has its own mix ({mixes.Min(m => m.Count)} to {mixes.Max(m => m.Count)} kinds)");
        Check(mixes.Exists(m => !m.Contains("goblin")) && mixes.Exists(m => !m.Contains("ant")) && mixes.Exists(m => !m.Contains("rat")) && mixes.Exists(m => !m.Contains("undead")), "some have no goblins, no ants, no rats or no undead");
        var w = new World(content, 203, "dungeon", Rules());
        Check(w.Floors.All(f => f.Name != "Goblin Halls" || w.Creatures.Any(c => c.Species.Lineage == "goblin")), "no hall is named after somebody who is not there");
        Run(w, 24600);
        Check(w.Corrections == 1 && w.SkillWorth.Values.Any(v => v < 1) && w.Creatures.SelectMany(c => c.Skills).Any(s => s.Power < 1), "the System corrects what everybody uses");
        string file = Path.Combine(Path.GetTempPath(), "isekai_mix_" + Guid.NewGuid().ToString("N"));
        try
        {
            SaveGame.Save(w, file);
            var copy = SaveGame.Load(content, file);
            Run(w, 1300); Run(copy, 1300);
            Check(copy.Fingerprint() == w.Fingerprint() && copy.Rules.SystemBalance == 2, "the rules of a world are saved with it");
        }
        finally { File.Delete(file); }
        // After some years the halls are not empty, whoever lives in them.
        var later = Enumerable.Range(210, 4).AsParallel().Select(s => { var x = new World(content, (ulong)s, "dungeon", Rules()); Run(x, 48000); return x.Creatures.Count(c => c.Person == null) / (double)(x.Floors.Count - 1); }).ToList();
        Check(later.Min() > 25 && later.Average() > 60, $"the halls stay alive over the years ({string.Join(", ", later.Select(x => $"{x:0}"))} creatures per floor)");
        // The hardest case: only hunters.
        var few = Enumerable.Range(300, 12).Select(s => new World(content, (ulong)s, "dungeon", new WorldRules { Kinds = Variety.Few, Newcomers = true })).MinBy(x => x.Creatures.Count(c => c.Species.Diet.Moss > 0.5))!;
        Run(few, 15000);
        Check(few.Creatures.Count(c => c.Person == null) > 15, $"even a dungeon without prey lives on ({few.Creatures.Count(c => c.Person == null)} creatures: {string.Join(", ", few.Creatures.Where(c => c.Person == null).GroupBy(c => c.Species.Lineage).Select(g => $"{g.Key} {g.Count()}"))})");
    }

    private static void Dealings(string dataDir)
    {
        // These things need the right people at the right moment, so several worlds get a chance.
        int raids = 0, sold = 0, shops = 0, captured = 0, freed = 0;
        bool order = true, saved = true;
        for (ulong seed = 161; seed < 181 && (raids == 0 || sold == 0 || freed == 0); seed++)
        {
            var w = new World(Content.Load(dataDir), seed, "dungeon", new WorldRules { Kinds = Variety.Many, Newcomers = true });
            for (int d = 0; d < 70; d++)
            {
                Run(w, 600);
                foreach (var c in w.Creatures)
                {
                    order &= c.Captor == null || c.Captor.Prisoner == c && c.Captor.Alive;
                    order &= c.Prisoner == null || c.Prisoner.Captor == c && c.Prisoner.Alive;
                    order &= c.Raid == null || w.Raids.Contains(c.Raid) && c.Raid.Members.Contains(c);
                    order &= !c.Sneaking || c.Raid != null;
                    order &= c.Shop == null || w.Shops.Contains(c.Shop);
                }
                order &= w.Raids.All(r => r.Members.All(m => m.Alive));
            }
            (raids, sold, shops, captured, freed) = (raids + w.RaidsDone, sold + w.Shops.Sum(s => s.Sold), shops + w.Shops.Count, captured + w.Captured, freed + w.Freed);
            // Customers are rare. If nobody has come by so far, somebody with wounds and a purse is set down in front of the blanket.
            if (sold == 0 && w.Shops.Find(s => s.Keeper.Alive) is { } shop)
                foreach (var guest in w.Creatures.Where(c => c.Person is { Job: "", Party.State: PartyState.Hunting or PartyState.Travelling } && w.FloorOf(c.Y) > 0).ToList())
                {
                    guest.Person!.Party!.Leader.Hp = guest.Person.Party.Leader.MaxHp;
                    for (int i = 0; i < 200 && guest.Alive && shop.Keeper.Alive && shop.Sold == 0; i++) { (guest.X, guest.Y, guest.Hp) = (shop.X, shop.Y, guest.MaxHp * 0.7); w.Tick(); }
                    if ((sold += shop.Sold) > 0) break;
                }
            if (seed > 162) continue;
            string file = Path.Combine(Path.GetTempPath(), "isekai_deal_" + Guid.NewGuid().ToString("N"));
            try { SaveGame.Save(w, file); var copy = SaveGame.Load(w.Content, file); Run(w, 700); Run(copy, 700); saved &= copy.Fingerprint() == w.Fingerprint(); }
            finally { File.Delete(file); }
        }
        Check(raids > 0, $"monsters raid the dungeon upstairs and come home ({raids})");
        Check(shops > 0 && sold > 0, $"a monster sells to adventurers ({shops} shops, {sold} sold)");
        Check(captured > 0 && freed > 0, $"prisoners are taken and get free again ({captured} taken, {freed} free)");
        Check(order, "guards, prisoners, raiders and shops belong together");
        Check(saved, "all of that can be saved");
    }

    private static void Rarities(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 181, "dungeon");
        Run(w, 600);
        int tile = Enumerable.Range(w.W * w.FloorHeight * 2, w.W * w.FloorHeight).First(t => !w.Rock[t] && w.StairsTo(t) < 0);
        // The bird dies and comes back, also when somebody has carried its ash away.
        Check(w.CreateCreature("ashbird", tile % w.W, tile / w.W).Done, "a bird of fire can be made");
        w.Tick();
        var bird = w.Creatures.First(c => c.Species.Reborn);
        bird.LifespanTicks = 0;
        w.Tick(); w.Tick();
        var ash = w.LooseItems.FirstOrDefault(l => l.Item.Def.Id == "ash");
        Check(!bird.Alive && ash != null, "it burns down to ash");
        if (ash != null) { w.LooseItems.Remove(ash); w.Town!.Shop.Add(ash.Item); }
        // Somebody may buy the ash and carry it off. Then it rises wherever that is.
        bool sold = false;
        for (int i = 0; i < 9 * 600 && !w.Creatures.Exists(c => c.Species.Reborn); i++) { sold = !w.Town!.Shop.Contains(ash!.Item) && !w.Creatures.Exists(c => c.Species.Reborn); w.Tick(); }
        var again = w.Creatures.Find(c => c.Species.Reborn);
        Check(again != null && (sold || again.Species.Id == "hearthbird" && w.FloorOf(again.Y) == 0) && !w.Town!.Shop.Contains(ash!.Item), $"and rises where the ash was carried ({again?.Species.Name}{(sold ? ", sold before" : "")})");
        // A book teaches whoever catches it.
        Check(w.CreateCreature("walking_grimoire", tile % w.W, tile / w.W).Done, "a book can walk");
        w.Tick();
        var book = w.Creatures.First(c => c.Species.Book);
        for (int i = 0; i < 60 * 600 && w.PagesRead == 0; i++) { book.Hp = book.MaxHp; w.Tick(); }
        Check(book.Pages.Count > 0 && w.PagesRead > 0, $"it writes down skills and is read ({book.Pages.Count} pages, {w.PagesRead} read)");
        // The Collector comes for those who returned.
        var dead = w.Creatures.Where(c => c.Person == null && c.Species.BodyEnergy > 20 && c.Colony == null && c.Adult && !c.Species.Undead).Take(3).ToList();
        foreach (var c in dead) { w.Slay(c, w.Creatures.First(o => o != c && o.Alive)); var k = w.Corpses.LastOrDefault(k => k.Body == c); if (k != null) w.Resurrect(k.X, k.Y); w.Tick(); }
        int returned = w.Creatures.Count(c => c.Returned);
        foreach (var c in w.Creatures.Where(c => c.Returned)) c.Genes.Endurance = 4;
        for (int d = 0; d < 6000 && !w.Creatures.Exists(c => c.Species.Collects); d++) { foreach (var c in w.Creatures.Where(c => c.Returned)) (c.Hp, c.Energy, c.LifespanTicks) = (c.MaxHp, c.MaxEnergy, long.MaxValue / 4); Run(w, 20); }
        Check(returned >= 2 && w.Chronicle.Any(e => e.Text.Contains("calm grey figure")), $"somebody keeps count ({returned} returned)");
        for (int d = 0; d < 40 && w.Creatures.Exists(c => c.Species.Collects); d++) Run(w, 600);
        Check(w.Appointments > 0 && !w.Creatures.Exists(c => c.Species.Collects), $"keeps the appointments and leaves ({w.Appointments})");
        Check(!w.Chronicle.Any(e => e.Text.StartsWith("The dungeon spends its mana and brings back the") && (e.Text.Contains("book") || e.Text.Contains("bird") || e.Text.Contains("grey") || e.Text.Contains("cat"))), "no core can make such guests");
    }

    private static void Hearts(string dataDir)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 191, "dungeon");
        Run(w, 20 * 600);
        Check(w.Peace, "once a year there is a night without hunger");
        var food = w.Creatures.Where(c => c.Alive).ToDictionary(c => c.Id, c => c.Energy);
        int kills = w.Creatures.Sum(c => c.Kills);
        Run(w, 500);
        Check(w.Creatures.Where(c => food.ContainsKey(c.Id) && c.Colony == null && c.Species.Reproduction.Mode == "none" && !c.Species.Undead && c.Person == null).All(c => c.Energy >= food[c.Id] - 0.01) && w.Creatures.Sum(c => c.Kills) <= kills + 12, $"nobody gets hungry in it, and hardly anybody dies ({w.Creatures.Sum(c => c.Kills) - kills} killed)");
        // A crab moves house.
        int tile = Enumerable.Range(w.W * w.FloorHeight * 2, w.W * w.FloorHeight).First(t => !w.Rock[t] && w.StairsTo(t) < 0);
        w.CreateCreature("skull_crab", tile % w.W, tile / w.W);
        w.Tick();
        var crab = w.Creatures.First(c => c.Species.Hoards);
        for (int d = 0; d < 90 && crab.Tolls.GetValueOrDefault("shell") == 0; d++)
        {
            if (!crab.Alive) { w.CreateCreature("skull_crab", tile % w.W, tile / w.W); w.Tick(); crab = w.Creatures.First(c => c.Species.Hoards); } // somebody passed by
            for (int i = 0; i < 600; i++) { (crab.Hp, crab.Energy) = (crab.MaxHp, crab.MaxEnergy); w.Tick(); }
        }
        Check(crab.Tolls.GetValueOrDefault("shell") > 0 && crab.Knows("borrowed_shell"), $"a crab moves into something better ({crab.LifeLog[^1].Text})");
        // A worm looks for a host.
        var host = w.Creatures.First(c => c.Alive && c.Adult && c.Mind >= 8 && !c.Species.Undead && !c.Species.Bloodless && c.Colony == null && !c.Hidden && !c.Species.Untouchable && !c.Species.Hoards && w.FloorOf(c.Y) > 0);
        for (int n = 0; n < 12 && w.HostsTaken == 0; n++) { if (host.Alive) w.CreateCreature("threadling", host.X, host.Y); Run(w, 500); }
        Check(w.HostsTaken > 0 && w.Creatures.Any(c => c.Guest != null), $"a worm moves into somebody ({w.Creatures.Find(c => c.Guest != null && !c.Species.Worm)?.FullName})");
        // Two hearts, in whichever world it happens.
        int risen = 0;
        bool order = true;
        for (ulong seed = 192; seed < 204 && risen == 0; seed++)
        {
            w = new World(content, seed, "dungeon", new WorldRules { Kinds = Variety.Many, Newcomers = true });
            for (int d = 0; d < 170 && w.RivalsRisen == 0; d++)
            {
                Run(w, 600);
                order &= w.Rival == null || w.Rival.Body.Alive && w.Rival.Floors.Count > 0 && !w.Rival.Floors.Contains(0) && (w.Core == null || !w.Rival.Floors.Contains(w.FloorOf(w.Core.Y)));
            }
            risen += w.RivalsRisen;
        }
        Check(risen > 0 && order, $"a mighty monster becomes a second heart ({risen})");
        string file = Path.Combine(Path.GetTempPath(), "isekai_heart_" + Guid.NewGuid().ToString("N"));
        try { SaveGame.Save(w, file); var copy = SaveGame.Load(w.Content, file); Run(w, 1300); Run(copy, 1300); Check(copy.Fingerprint() == w.Fingerprint(), "two hearts can be saved"); }
        finally { File.Delete(file); }
    }

    private static void Turns(string dataDir)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 211, "dungeon");
        Run(w, 3000);
        // Two floors change places, with everybody on them.
        string upper = w.Floors[2].Name, lower = w.Floors[4].Name;
        int onUpper = w.Creatures.Count(c => w.FloorOf(c.Y) == 2), all = w.Creatures.Count, chests = w.Chests.Count, corpses = w.Corpses.Count;
        w.Overturn(2, 4);
        Check(w.Floors[4].Name == upper && w.Floors[2].Name == lower && w.Creatures.Count(c => w.FloorOf(c.Y) == 4) == onUpper && w.Creatures.Count == all, $"two floors change places with everybody on them ({upper} and {lower})");
        string Bad() => w.Creatures.Find(c => w.Rock[c.Y * w.W + c.X]) is { } c1 ? $"{c1.FullName} stands in rock"
            : w.Chests.Exists(k => w.Rock[k.Y * w.W + k.X]) ? "a chest in rock" : w.Corpses.Exists(k => w.Rock[k.Y * w.W + k.X]) ? "a corpse in rock"
            : w.Traps.Any(k => k.Key != k.Value.Y * w.W + k.Value.X || w.Rock[k.Key]) ? "a trap in the wrong place" : w.StairTiles.Exists(t => w.Rock[t]) ? "stairs in rock"
            : w.Colonies.Exists(k => !k.Ended && k.NestTiles.Exists(t => !w.Nest[t])) ? "a nest without ground" : w.Creatures.Find(c => c.Hidden && !w.Burrow[c.Y * w.W + c.X]) is { } c2 ? $"{c2.FullName} hides nowhere" : "";
        string wrong = Bad();
        // Everybody can still reach every stair.
        var seen = new HashSet<int> { w.StairTiles[0] };
        var open = new Queue<int>(seen);
        while (open.TryDequeue(out int t)) foreach (int n in new[] { t + 1, t - 1, t + w.W, t - w.W, w.StairsTo(t) }) if (n >= 0 && n < w.Rock.Length && !w.Rock[n] && seen.Add(n)) open.Enqueue(n);
        Check(wrong == "" && w.StairTiles.All(seen.Contains), $"nothing is stuck, and all stairs can be reached {wrong}");
        for (int i = 0; i < 40 && wrong == ""; i++) { Run(w, 300); wrong = Bad(); }
        Check(wrong == "" && w.Creatures.Count > all / 3, $"and life goes on in it {wrong}");
        string file = Path.Combine(Path.GetTempPath(), "isekai_turn_" + Guid.NewGuid().ToString("N"));
        try { SaveGame.Save(w, file); var copy = SaveGame.Load(content, file); Run(w, 1300); Run(copy, 1300); Check(copy.Fingerprint() == w.Fingerprint(), "a dungeon that has turned over can be saved"); }
        finally { File.Delete(file); }
        // The rest needs time, so it is looked for in several worlds at once.
        var others = Enumerable.Range(212, 6).AsParallel().WithDegreeOfParallelism(3).Select(s => { var o = new World(content, (ulong)s, "dungeon", new WorldRules { Kinds = Variety.Many, Newcomers = true }); bool ok = true; for (int d = 0; d < 110; d++) { Run(o, 600); ok &= o.Creatures.All(c => c.SealedUntil == 0 || c.Goal == Goal.Rest); } return (o.Feuds.Count, o.Seals, o.CalledAway, ok); }).ToList();
        int feuds = others.Sum(o => o.Item1), seals = others.Sum(o => o.Item2), called = others.Sum(o => o.Item3);
        bool order = others.All(o => o.ok);
        // Whether two families meet twice in 110 days is luck, so this feud is staged: a death, the revenge for it, and somebody who remembers both.
        var scene = new World(content, 212, "dungeon");
        Run(scene, 10);
        var guild = scene.Creatures.Where(c => c.Person is { Job: "" } && c.Alive).Take(5).ToList();
        for (int i = 0; i < guild.Count; i++) guild[i].MotherId = i < 2 ? 9_000_001 : 9_000_002;
        scene.Slay(guild[0], guild[2]);
        int first = scene.Feuds.Count;
        scene.Slay(guild[2], guild[1]);
        Check(guild.Count == 5 && first == 0 && scene.Feuds is [{ Lives: 2 } feud] && guild[3].Memories.Exists(m => m.Id == guild[1].Id && m.FeudId == feud.Id), $"killings grow into feuds ({scene.Feuds.Count} staged, {feuds} by themselves)");
        Check(order, $"whatever is sealed stays where it is ({seals} sealed, {called} called away by themselves)");
        var away = new World(content, 219, "dungeon");
        Run(away, 1200);
        var hero = away.Creatures.First(c => c.Person is { Job: "" });
        int before = hero.TotalLevel;
        Check(away.CallAway(hero), "another world calls a hero away");
        Run(away, 1200);
        bool gone = !away.Creatures.Contains(hero);
        for (int d = 0; d < 170 && !away.Creatures.Contains(hero); d++) Run(away, 600);
        Check(gone && hero.Alive && hero.TotalLevel > before && hero.Title == "Twice-Summoned" && away.Chronicle.Any(e => e.Text.StartsWith(hero.Name) && e.Text.Contains("is back")), $"and gives them back, changed ({hero.FullName}, level {before} to {hero.TotalLevel})");
    }

    private static void Customs(string dataDir)
    {
        var content = Content.Load(dataDir);
        var worlds = Enumerable.Range(221, 4).AsParallel().WithDegreeOfParallelism(4).Select(s => { var x = new World(content, (ulong)s, "dungeon"); Run(x, 90 * 600); return x; }).ToList();
        Check(worlds.Sum(x => x.Meals) > 20 && worlds.Any(x => x.Chronicle.Any(e => e.Text.Contains("has invented"))), $"the inn cooks what the hunters bring ({worlds.Sum(x => x.Meals)} meals)");
        Check(worlds.Sum(x => x.SkillsPawned) > 0 && worlds.All(x => x.Town!.Pawns.All(q => content.Skills.Exists(s => s.Id == q.Skill))), $"skills can be pawned ({worlds.Sum(x => x.SkillsPawned)} left, {worlds.Sum(x => x.SkillsSold)} sold)");
        // Few die down there now, and not everybody who does is found. So a few more worlds may have to show it.
        int home = worlds.Sum(x => x.BroughtHome);
        for (int s = 231; s < 243 && home == 0; s += 4) home += Enumerable.Range(s, 4).AsParallel().WithDegreeOfParallelism(4).Select(n => { var x = new World(content, (ulong)n, "dungeon"); for (int d = 0; d < 120 && x.BroughtHome == 0; d++) Run(x, 600); return x.BroughtHome; }).Sum();
        Check(home > 0, $"some of the dead are brought home ({home})");
        // A slime asks for a card, in a world where everybody likes it.
        // There has to be somebody who can vote: now and then a bad week leaves the guild empty.
        var w = worlds.MaxBy(x => Math.Min(5, x.Creatures.Count(c => c.Person is { Job: "" })))!;
        var slime = w.Creatures.First(c => c.Alive && c.Species.Lineage == "slime" && c.Adult && !c.IsGuardian && !c.IsKeeper);
        foreach (var c in w.Creatures) if (c.Person != null) c.Personality.Sociability = 1;
        bool yes = false;
        for (int i = 0; i < 40 && !yes; i++) yes = w.AskForCard(slime);
        Check(yes && slime.Person is { Rank: 0, Job: "" }, "a slime gets a guild card");
        for (int i = 0; i < 6000 && slime.Alive; i++) { (slime.Hp, slime.LifespanTicks, slime.Genes.Endurance) = (slime.MaxHp, long.MaxValue / 4, 4); w.Tick(); }
        bool byGuild = w.Creatures.Any(c => c.Person != null && w.Chronicle.Any(e => e.Text.StartsWith($"{slime.FullName} was killed by {c.FullName}")));
        Check(slime.Person != null && !byGuild && w.Creatures.Where(c => c.Person != null).All(c => c.Target != slime || c.Goal is not (Goal.Fight or Goal.Hunt)), $"and nobody in the guild attacks it ({slime.Person?.Trips} trips) {w.Creatures.Find(c => c.Person != null && c.Target == slime)?.FullName}");
        string file = Path.Combine(Path.GetTempPath(), "isekai_custom_" + Guid.NewGuid().ToString("N"));
        try { SaveGame.Save(w, file); var copy = SaveGame.Load(content, file); Run(w, 1300); Run(copy, 1300); Check(copy.Fingerprint() == w.Fingerprint(), "customs can be saved"); }
        finally { File.Delete(file); }
    }

    private static void Bonds(string dataDir)
    {
        var w = new World(Content.Load(dataDir), 131);
        var g = First(w, "goblin");
        void Keep() => (g.Hp, g.Energy, g.LifespanTicks) = (g.MaxHp, g.MaxEnergy * 0.5, long.MaxValue / 4);
        w.Give(g, SkillOf(w, "tame_beast"), SkillSource.Gift, 9);
        g.Genes.Strength = 1.2;
        Creature? pet = null;
        for (int i = 0; i < 12000 && pet == null; i++) { Keep(); g.Mp = 30; w.Tick(); pet = w.Creatures.Find(c => c.Master == g); }
        Check(pet is { Bond: Bond.Tamed }, $"a goblin tames a beast ({pet?.FullName}, {pet?.Kind})");
        if (pet != null)
        {
            int near = 0, looks = 0;
            for (int i = 0; i < 3000 && pet.Alive && pet.Master == g; i++) { Keep(); pet.LifespanTicks = long.MaxValue / 4; g.Mp = 0; w.Tick(); if (i % 20 == 0) { looks++; if (Math.Max(Math.Abs(pet.X - g.X), Math.Abs(pet.Y - g.Y)) <= 14) near++; } }
            Check(looks < 10 || near > looks / 2, $"and it stays with its master ({near} of {looks} looks)");
            bool lives = pet.Alive && pet.Master == g;
            g.LifespanTicks = 0;
            Run(w, 3);
            Check(!lives || !pet.Alive || pet.Master == null && pet.Bond == Bond.None, "without its master it is wild again");
        }
        var h = w.Creatures.First(c => c.Species.Id == "goblin" && c.Adult && c.Alive && c != g);
        w.Give(h, SkillOf(w, "call_slime"), SkillSource.Gift, 1);
        Creature? guest = null;
        for (int i = 0; i < 9000 && guest == null; i++) { (h.Hp, h.Energy, h.Mp, h.LifespanTicks) = (h.MaxHp, h.MaxEnergy * 0.4, 30, long.MaxValue / 4); w.Tick(); guest = w.Creatures.Find(c => c.Master == h && c.Bond == Bond.Summoned); }
        Check(guest != null, "a summoner calls a helper when it is needed");
        int corpses = 0;
        for (int i = 0; i < 1500 && guest is { Alive: true }; i++) { (h.Hp, h.Energy, h.Mp) = (h.MaxHp, h.MaxEnergy, 0); guest.Hp = guest.MaxHp; w.Tick(); }
        corpses = w.Corpses.Count(k => k.Body == guest);
        Check(guest is not { Alive: true } && corpses == 0, "which goes home after its time, without a corpse");
        Check(w.Creatures.All(c => c.Minions == w.Creatures.Count(m => m.Master == c)), "everyone knows how many follow them");
    }

    private static void GuardianDuels(string dataDir)
    {
        // Whether somebody dares depends on who lives there, so more than one dungeon gets a chance.
        for (ulong seed = 121; seed < 125; seed++) if (GuardianDuels(dataDir, seed, last: seed == 124)) return;
    }

    private static bool GuardianDuels(string dataDir, ulong seed, bool last)
    {
        var w = new World(Content.Load(dataDir), seed, "dungeon");
        w.Core!.Mana = 1000;
        Run(w, 1200);
        var old = w.Core.Guardian!;
        Check(old is { Alive: true, IsGuardian: true }, "there is a guardian to challenge");
        // Bold and strong monsters around the core.
        int home = w.FloorOf(w.Core.Y);
        for (int d = 0; d < 60 && w.PostsTaken == 0; d++)
        {
            foreach (var c in w.Creatures.Where(c => c.Person == null && c.Colony == null && c.Species.Tier > 0 && !c.IsGuardian && w.FloorOf(c.Y) == home).Take(4))
            { c.Personality.Bravery = 1; c.Genes.Strength = c.Genes.Endurance = 4; (c.Energy, c.LifespanTicks) = (c.MaxEnergy, long.MaxValue / 4); }
            Run(w, 600);
        }
        var now = w.Core?.Guardian;
        if (!last && w.PostsTaken == 0) return false;
        Check(w.DuelsFought > 0 && w.PostsTaken > 0, $"monsters fight for the post of guardian ({w.DuelsFought} duels, {w.PostsTaken} won)");
        Check(w.Creatures.Count(c => c.IsGuardian) <= 1 && (now is not { Alive: true } || now.IsGuardian) && w.Core!.Keepers.All(k => !k.Value.Alive || k.Value.IsKeeper), "each post has one holder");
        Check(!old.Alive || old.IsGuardian || old.LifespanTicks < long.MaxValue / 8, "whoever loses the post ages again");
        Check(w.Creatures.All(c => c.Duel == null || w.Duels.Contains(c.Duel)), "no duel is left hanging");
        return true;
    }

    private static void Tiers(string dataDir)
    {
        var content = Content.Load(dataDir);
        // A deadly dungeon becomes famous and attracts the strong.
        double renown = 0;
        int level = 0, strongest = 0;
        World deadly = null!;
        for (ulong seed = 114; seed < 117 && strongest < 2; seed++) // who comes is also a matter of luck
        {
            deadly = new World(content, seed, "dungeon");
            for (int i = 0; i < 14 && deadly.Creatures.FirstOrDefault(x => x.Person is { Job: "" }) is { } victim; i++) { victim.LifespanTicks = 0; Run(deadly, 60); }
            (renown, level) = (deadly.Town!.Renown, deadly.Town.RenownLevel);
            Run(deadly, 12000);
            strongest = deadly.Creatures.Where(x => x.Person?.Class != null).Select(x => x.Person!.Class!.Tier).DefaultIfEmpty(0).Max();
        }
        Check(renown > 15 && level >= 1, $"deaths make a dungeon famous (renown {renown:0}, level {level})");
        Check(deadly.Chronicle.Any(e => e.Text.Contains("Drawn by the name of the dungeon")) || strongest >= 2, $"and fame brings stronger adventurers (up to tier {strongest})");
        Check(deadly.Creatures.Where(x => x.Person?.Class != null).All(x => x.Items.All(i => i.Def.Kind == "" || i.Def.Slot == ItemSlot.Trinket || (i.Def.Slot == ItemSlot.Weapon ? x.Person!.Class!.Weapons : x.Person!.Class!.Armors) is var list && (list.Count == 0 || list.Contains(i.Def.Kind)))), "their gear fits their class");
        Check(content.Classes.Where(k => k.Tier > 1).All(k => k.From.Count > 0) && content.Classes.Where(k => k.Tier is > 0 and < 5).All(k => k.Options.Count > 0), "every class leads somewhere, up to the last tier");
        Check(content.Classes.Where(k => k.Tier < 5).All(k => k.Options.Exists(o => o.Rarity < Rarity.Epic || k.Tier >= 2)), "every beginner has a common way up");
        var w = new World(content, 112, "dungeon");
        var c = w.Creatures.First(c => c.Person?.Class?.Id == "warrior");
        double strength = 0;
        for (int i = 0; i < 6000 && c.Person!.Class!.Tier == 1 && c.Alive; i++) { (c.Level, c.Hp, c.Energy) = (c.LevelCap, c.MaxHp, c.MaxEnergy); if (i == 20) strength = c.Strength; w.Tick(); }
        Check(c.Person!.Class!.Tier == 2 && c.Person.Mastered.Count == 1 && c.LevelCap > 15, $"a mastered class leads to the next tier ({c.Person.Mastered.FirstOrDefault()?.Name} to {c.Person.Class.Name})");
        Check(c.Level < 5 && c.TotalLevel >= 15 && c.Strength > strength * 0.6, $"the level starts again, the strength mostly stays ({strength:0} to {c.Strength:0})");

        // Undead stay what they were.
        var risen = new List<Creature>();
        for (ulong seed = 113; seed < 117 && risen.Count == 0; seed++)
        {
            var crypt = new World(content, seed, "crypt");
            Run(crypt, 6000);
            risen = crypt.Creatures.Where(x => x.InLife != null).ToList();
        }
        Check(risen.Count > 0 && risen.Where(x => x.Evolved == x.InLife!.Tier).All(x => x.Species.Origin == x.InLife!.Id), $"the risen are undead of their own kind ({string.Join(", ", risen.Select(x => x.Kind).Distinct().Take(5))})");
        var lich = content.Evolutions.First(e => e.To == "lich");
        var rat = content.Species.First(s => s.Id == "rat");
        Check(!Content.Matches(rat, lich.Origin) && content.Evolutions.Any(e => e.Origin.Contains("rat")), "a rat never becomes a lich, but has a way of its own");
        Check(content.Species.Where(s => s.Lineage != "people").All(s => s.Parts.Count > 0), "every monster has body parts to improve: " + string.Join(", ", content.Species.Where(s => s.Lineage != "people" && s.Parts.Count == 0).Select(s => s.Id)));
    }

    private static void DungeonSameSeed(string dataDir)
    {
        var content = Content.Load(dataDir);
        ulong a = 0, b = 0;
        ulong Final() { var w = new World(content, 35, "dungeon"); Run(w, 7200); return w.Fingerprint(); }
        Parallel.Invoke(() => a = Final(), () => b = Final());
        Check(a == b, "the same seed gives the same dungeon");
    }

    private static void SkillMod(string dataDir)
    {
        string dir = Path.Combine(Path.GetTempPath(), "isekai_skill_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var d in new[] { "skills", "evolutions", "species" }) Directory.CreateDirectory(Path.Combine(dir, "m", d));
            File.WriteAllText(Path.Combine(dir, "m", "mod.json"), """{ "id": "m" }""");
            File.WriteAllText(Path.Combine(dir, "m", "skills", "a.json"), """{ "id": "moon_howl", "name": "Moon Howl", "rarity": "epic", "effects": { "fear": 0.1 }, "gift": true }""");
            File.WriteAllText(Path.Combine(dir, "m", "species", "a.json"), """{ "id": "moon_rat", "copy_from": "rat", "name": "Moon Rat", "lineage": "rat", "tier": 1, "skills": ["moon_howl"] }""");
            File.WriteAllText(Path.Combine(dir, "m", "evolutions", "a.json"), """[{ "id": "x", "from": "rat", "to": "moon_rat", "level": 3 }, { "id": "y", "from": "rat", "to": "nowhere" }]""");
            File.WriteAllText(Path.Combine(dir, "m", "skills", "b.json"), """{ "id": "odd", "effects": { "strenght": 1 } }""");
            var c = Content.Load(dataDir, dir);
            var moon = c.Species.Find(s => s.Id == "moon_rat");
            Check(moon != null && moon.StartCount == 0 && moon.Speed == c.Species.Find(s => s.Id == "rat")!.Speed, "copy_from copies a species");
            Check(c.Skills.Exists(s => s.Id == "moon_howl") && c.Evolutions.Exists(e => e.Id == "x"), "a mod adds skills and evolutions");
            Check(c.Problems.Count == 2 && c.Problems.Exists(p => p.Contains("nowhere")) && c.Problems.Exists(p => p.Contains("b.json")), "unknown names are reported: " + string.Join(" | ", c.Problems));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private static void Mods(string dataDir)
    {
        string dir = Path.Combine(Path.GetTempPath(), "isekai_mod_test_" + Guid.NewGuid().ToString("N"));
        void Put(string path, string text)
        {
            path = Path.Combine(dir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        try
        {
            Put("a/mod.json", """{ "id": "a", "order": 1 }""");
            Put("a/species/x.json", """[{ "id": "rat", "speed": 9 }, { "id": "bat", "name": "Bat", "start_count": 3, "diet": { "moss": 1, "prey": { "nothing": 1 } } }]""");
            Put("b/mod.json", """{ "id": "b", "order": 2 }""");
            Put("b/species/x.json", """{ "id": "rat", "speed": 7, "attributes": { "strength": 4 } }""");
            Put("b/species/typo.json", """{ "id": "rat", "sped": 1 }""");
            Put("b/species/broken.json", """{ "id": """);
            Put("off/mod.json", """{ "id": "off", "enabled": false }""");
            Put("off/species/x.json", """{ "id": "ghost" }""");
            var before = Content.Load(dataDir).Species.Find(s => s.Id == "rat")!;
            var c = Content.Load(dataDir, dir);
            var rat = c.Species.Find(s => s.Id == "rat")!;
            Check(rat.Speed == 7, "the later mod wins");
            Check(rat.Attributes.Strength == 4 && rat.Attributes.Agility == before.Attributes.Agility && rat.MaxEnergy == before.MaxEnergy, "a mod changes only the fields it names");
            Check(c.Species.Exists(s => s.Id == "bat"), "a mod adds a species");
            Check(!c.Species.Exists(s => s.Id == "ghost"), "a disabled mod is ignored");
            Check(c.Problems.Count == 3 && c.Problems.Exists(p => p.Contains("typo.json") && p.Contains("sped")), "mistakes are reported and skipped: " + c.Problems.Count);
            var w = new World(c, 1);
            for (int i = 0; i < 600; i++) w.Tick();
            Check(true, "a world with mods runs");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void ExampleMod(string dataDir)
    {
        // The shipped example is switched off, so test a copy that is switched on.
        string source = Path.Combine(dataDir, "..", "mods", "example_cave_spider");
        string dir = Path.Combine(Path.GetTempPath(), "isekai_example_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "m", "species"));
            File.WriteAllText(Path.Combine(dir, "m", "mod.json"),
                File.ReadAllText(Path.Combine(source, "mod.json")).Replace("\"enabled\": false", "\"enabled\": true"));
            foreach (var f in Directory.GetFiles(Path.Combine(source, "species")))
                File.Copy(f, Path.Combine(dir, "m", "species", Path.GetFileName(f)));
            var c = Content.Load(dataDir, dir);
            Check(c.Problems.Count == 0 && c.Mods.Count == 1, "the example mod loads " + string.Join("; ", c.Problems));
            var goblin = c.Species.Find(s => s.Id == "goblin")!;
            Check(new World(c, 1, "dungeon").Creatures.Any(x => x.Species.Id == "cave_spider"), "a species from a mod also appears in a dungeon with floors");
            Check(goblin.Diet.Prey.ContainsKey("cave_spider") && goblin.Diet.Prey.ContainsKey("rat"), "the example extends the goblin diet");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
