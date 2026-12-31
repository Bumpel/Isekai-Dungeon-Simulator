using IsekaiSim;

/// <summary>Large and deep dungeons: landscapes, the density of mana, waves, waystones, and whether everyone finds home.</summary>
static class DepthTests
{
    public static IEnumerable<Action> All(string dataDir, Action<bool, string> check)
    {
        yield return () => HeroFarBelow(dataDir, check);
        yield return () => Landscapes(dataDir, check);
        yield return () => Density(dataDir, check);
        yield return () => Wave(dataDir, check);
        yield return () => Sizes(dataDir, check);
        yield return () => Returning(dataDir, check);
        yield return () => Spirits(dataDir, check);
        yield return () => Sideways(dataDir, check);
        yield return () => Contracts(dataDir, check);
    }

    private static void Run(World w, int ticks) { for (int i = 0; i < ticks; i++) w.Tick(); }
    private static int Open(World w, int floor)
    {
        int size = w.W * w.FloorHeight;
        return Enumerable.Range(0, size).Select(i => floor * size + (int)(i * 7919L % size)).First(i => !w.Rock[i] && w.StairsTo(i) < 0 && !w.Burrow[i] && !w.Nest[i] && w.Surface[i] == 0);
    }

    private static void HeroFarBelow(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 401, "dungeon");
        while (w.Floors.Count < 17 && w.GrowFloor().Done) { }
        int depth = w.Floors.Count - 1, tile = Open(w, depth - 1);
        var made = w.CreateBeing(new Blueprint { Species = "human", Class = "hero", Level = 90, Rank = 6, Name = "Test Hero" }, tile % w.W, tile / w.W);
        w.Tick();
        var hero = w.Creatures.FirstOrDefault(c => c.Name == "Test Hero");
        check(made.Done && hero != null && depth >= 16, $"depth: a hero stands on floor {depth - 1} ({made.Text})");
        if (hero == null) return;
        var places = new HashSet<int>();
        bool home = false;
        for (int i = 0; i < 25 * 600 && hero.Alive && !home; i++) { w.Tick(); places.Add(hero.Y * w.W + hero.X); home = w.FloorOf(hero.Y) == 0; }
        check(places.Count > 60, $"depth: the hero does not stand still, but has seen {places.Count} places");
        check(home || !hero.Alive && hero.Energy > 0, $"depth: it comes home from there, or falls in a fight, but does not starve (home {home}, food {hero.Energy:0})");
    }

    private static void Landscapes(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 402, "dungeon", WorldRules.Usual);
        while (w.Floors.Count < w.Def.Floors.Count + w.Def.DeeperFloors.Count && w.GrowFloor().Done) { }
        check(w.Floors.Count == 21, $"depth: the dungeon can be 20 floors deep ({w.Floors.Count - 1})");
        check(content.Biomes.Count >= 15 && Enumerable.Range(1, 20).SelectMany(w.BiomesOf).Distinct().Count() >= 13, "depth: nearly all landscapes can be found in one deep dungeon");
        check(Enumerable.Range(1, 20).Count(z => w.BiomesOf(z).Count > 1) >= 15, "depth: most floors have more than one landscape");
        check(w.Biome.Length == w.Rock.Length && w.BiomesOf(0).All(b => b.Id == "cave"), "depth: the town lies in no landscape");
        // Everybody can reach everything.
        int size = w.W * w.FloorHeight;
        for (int z = 1; z < w.Floors.Count; z++)
        {
            int open = Enumerable.Range(z * size, size).Count(i => !w.Rock[i]), start = Open(w, z);
            var seen = new HashSet<int> { start }; var next = new Queue<int>([start]);
            while (next.TryDequeue(out int p)) foreach (int q in new[] { p + 1, p - 1, p + w.W, p - w.W }) if (!w.Rock[q] && seen.Add(q)) next.Enqueue(q);
            if (seen.Count < open) { check(false, $"depth: floor {z} has places nobody can reach: {open - seen.Count}"); return; }
        }
        check(true, "depth: no floor has walled in places, not even in the halls");
        Run(w, 3000);
        int home = w.Creatures.Count(c => c.Biome is { } b && b.IsHome(c.Species));
        check(home > w.Creatures.Count / 8, $"depth: many live where they belong ({home} of {w.Creatures.Count})");
        string file = Path.GetTempFileName();
        try
        {
            w.StartWave(0.7, 8);
            Run(w, 700);
            SaveGame.Save(w, file);
            var copy = SaveGame.Load(content, file);
            check(copy.Fingerprint() == w.Fingerprint() && copy.Biome.SequenceEqual(w.Biome) && copy.WaveAt(3) == w.WaveAt(3) && copy.Waystones.SequenceEqual(w.Waystones), "depth: landscapes, waves and waystones are saved");
            Run(w, 1200); Run(copy, 1200);
            check(copy.Fingerprint() == w.Fingerprint(), "depth: and the world goes on exactly the same");
        }
        finally { File.Delete(file); }
    }

    private static void Density(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 403, "dungeon");
        while (w.Floors.Count < 21 && w.GrowFloor().Done) { }
        Run(w, 600);
        check(w.DensityOf(20) > w.DensityOf(10) && w.DensityOf(10) > w.DensityOf(1) && w.DensityOf(1) > w.DensityOf(0), $"depth: the deeper, the denser the mana ({string.Join(" ", Enumerable.Range(0, 21).Select(z => $"{w.DensityOf(z):0.00}"))})");
        double before = w.DensityOf(3), below = w.DensityOf(15);
        w.Overturn(3, 15);
        check(Math.Abs(w.DensityOf(3) - before) < 0.03 && Math.Abs(w.DensityOf(15) - below) < 0.03, "depth: that stays true when floors change places");
        int tile = Open(w, 1);
        w.CreateBeing(new Blueprint { Species = "ogre_lord", Level = 45, Name = "Too Strong" }, tile % w.W, tile / w.W);
        w.Tick();
        var big = w.Creatures.First(c => c.Name == "Too Strong");
        double need = w.ManaNeed(big);
        int deepest = 1; bool gasped = false;
        for (int i = 0; i < 30 * 600 && big.Alive && w.DensityOf(deepest) < need - 0.06; i++) { (big.Hp, big.Energy, big.LifespanTicks) = (big.MaxHp, big.MaxEnergy, long.MaxValue / 4); w.Tick(); gasped |= big.ThinAir > 0; deepest = Math.Max(deepest, w.FloorOf(big.Y)); }
        check(need > 0.6 && gasped && deepest > 5, $"depth: a strong monster gasps on floor 1 and goes down (needs {need:0.00}, reached floor {deepest}, {string.Join(" / ", big.LifeLog.TakeLast(2).Select(l => l.Text))})");
        var keepers = w.Creatures.Where(c => c.IsKeeper || c.IsGuardian).ToList();
        check(keepers.All(k => w.ManaNeed(k) == 0), $"depth: keepers and guardians get their mana from the dungeon ({keepers.Count})");
    }

    private static void Wave(string dataDir, Action<bool, string> check)
    {
        World Make(double strength)
        {
            var w = new World(Content.Load(dataDir), 404, "dungeon", new WorldRules { Waves = WaveRate.Off });
            Run(w, 1200);
            for (int n = 0; n < 12; n++) { int t = Open(w, 1 + n % 3) + 0; w.CreateBeing(new Blueprint { Species = n % 2 == 0 ? "ogre" : "alpha_wolf", Level = 14, Name = $"Climber {n}", Bravery = 1 }, t % w.W, t / w.W); }
            w.Tick();
            w.StartWave(strength, 7);
            double most = 0;
            for (int i = 0; i < 9 * 600; i++) { w.Tick(); most = Math.Max(most, w.WaveAt(0)); }
            check(Math.Abs(most - strength) < 0.02 && w.WaveTop < 0, $"depth: a wave rises to its strength and passes ({most:0.00})");
            return w;
        }
        check(Make(0.3).Surfaced == 0, "depth: nobody comes up with a gentle wave");
        var great = Make(1.0);
        check(great.Surfaced > 0, $"depth: with a terrible one strong monsters reach the town ({great.Surfaced})");
        check(great.Town!.Buildings.Count > 5 && great.Creatures.Count(c => c.Person != null) > 5, "depth: the town survives it");
        Run(great, 1800);
        // Most waves are a tide that turns somewhere below.
        var low = new World(Content.Load(dataDir), 409, "dungeon", new WorldRules { Waves = WaveRate.Off });
        Run(low, 700);
        low.StartWave(1, 8, 3);
        double at4 = 0, at3 = 0, at2 = 0; int first5 = -1, first3 = -1;
        for (int i = 0; i < 9 * 600; i++) { low.Tick(); (at4, at3, at2) = (Math.Max(at4, low.WaveAt(4)), Math.Max(at3, low.WaveAt(3)), Math.Max(at2, low.WaveAt(2))); if (first5 < 0 && low.WaveAt(5) > 0) first5 = i; if (first3 < 0 && low.WaveAt(3) > 0) first3 = i; }
        check(at4 > 0.98 && at3 > 0.98 && at2 == 0 && low.Surfaced == 0 && first5 < first3, $"depth: a wave climbs from the bottom and can turn back below the town (floor 5 after {first5}, floor 3 after {first3} ticks, floor 2 stays dry)");
        check(!great.Creatures.Any(c => c.Person == null && c.Species.Lineage != "people" && !c.Welcome && great.FloorOf(c.Y) == 0), "depth: and is free of monsters afterwards");
    }

    private static void Sizes(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var all = new[] { FloorSize.Normal, FloorSize.Large, FloorSize.Huge }.AsParallel().AsOrdered().Select(s => { var w = new World(content, 405, "dungeon", new WorldRules { Size = s }); Run(w, 1800); return w; }).ToList();
        check(all[1].W > all[0].W * 1.4 && all[2].W == all[0].W * 2 && all[2].FloorHeight == all[0].FloorHeight * 2, "depth: floors can be normal, large or huge");
        check(all[1].History[0].Sum() > all[0].History[0].Sum() * 1.6 && all[2].History[0].Sum() > all[0].History[0].Sum() * 3, "depth: and larger ones begin with more life");
        check(all.All(w => w.Town is { Plan: not null } t && t.Buildings.Count > 5 && w.StairTiles.Count >= 2 * (1 + 4 * 3)), "depth: every size has its town and enough stairs");
    }

    private static void Spirits(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 407, "dungeon");
        while (w.Floors.Count < 13 && w.GrowFloor().Done) { }
        Run(w, 5);
        var spirits = w.Creatures.Where(c => c.Species.Lineage == "spirit").ToList();
        var elementals = w.Creatures.Where(c => c.Species.Lineage == "elemental").ToList();
        check(spirits.Count > 2 && spirits.All(c => c.Concept != null && c.Kind.EndsWith(c.Concept.Name) || c.Kind.EndsWith("Itself")), $"depth: every spirit is part of a concept ({string.Join(", ", spirits.Take(5).Select(c => c.Kind))})");
        check(elementals.Count > 2 && elementals.All(c => c.Concept == null && World.Planes.Contains(c.Attunement?.Id)), $"depth: elementals are made of fire, water, earth or wind ({string.Join(", ", elementals.Take(5).Select(c => c.Kind))})");
        // Two parts of one concept meet.
        int tile = Open(w, 9), x = tile % w.W, y = tile / w.W;
        Creature? first = null, second = null;
        int before = w.Reunions;
        for (int i = 0; i < 200 && second == null; i++)
        {
            w.CreateBeing(new Blueprint { Species = "spirit", Level = 12, Name = $"Part {i}" }, x, y);
            w.Tick();
            var now = w.Creatures.First(c => c.Name == $"Part {i}");
            if (first == null) first = now; else if (now.Concept == first.Concept) second = now; else { now.LifespanTicks = 0; w.Tick(); }
        }
        for (int i = 0; i < 6 * 600 && first!.Alive && second!.Alive; i++) { foreach (var c in new[] { first, second }) if (c.Hp > 0) (c.Hp, c.LifespanTicks) = (c.MaxHp, long.MaxValue / 4); w.Tick(); }
        check(w.Reunions > before && w.Creatures.Any(c => c.Concept == first!.Concept && c.Deeds[(int)Deed.Reunited] >= 1), // perhaps with a third part that lived there already
             $"depth: parts of {first!.Concept!.Name.ToLowerInvariant()} that meet become one ({w.Reunions} reunions)");
        // The whole one falls, and the concept stays.
        w.CreateBeing(new Blueprint { Species = "spirit_monarch", Level = 1, Name = "All Of It" }, x, y);
        w.Tick();
        var whole = w.Creatures.First(c => c.Name == "All Of It");
        int parts = w.Creatures.Count(c => c.Concept == whole.Concept);
        check(whole.Kind == $"{whole.Concept!.Name} Itself", $"depth: whole it is called {whole.Kind}");
        whole.LifespanTicks = 0;
        Run(w, 2);
        check(!whole.Alive && w.Creatures.Count(c => c.Concept == whole.Concept) >= parts + 3, "depth: a concept that falls breaks into pieces");
        string file = Path.GetTempFileName();
        try { SaveGame.Save(w, file); var copy = SaveGame.Load(content, file); Run(w, 900); Run(copy, 900); check(copy.Fingerprint() == w.Fingerprint(), "depth: spirits and elementals are saved"); }
        finally { File.Delete(file); }
    }

    private static void Contracts(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        check(content.Concepts.All(k => k.Price is { Text: not "" } && (k.Seeks.Count > 0 || k.Mana.Count > 0)), "depth: every concept has a price, and knows whom it looks for");
        var w = new World(content, 410, "dungeon");
        Run(w, 5);
        int tile = Open(w, 3), x = tile % w.W, y = tile / w.W;
        w.CreateBeing(new Blueprint { Species = "spirit", Level = 10, Name = "Signer" }, x, y);
        w.Tick();
        var spirit = w.Creatures.First(c => c.Name == "Signer");
        string element = spirit.Concept!.Mana.FirstOrDefault() ?? "";
        w.CreateBeing(new Blueprint { Species = "hobgoblin", Level = 15, Name = "Partner", Mind = 3, Curiosity = 1, Mana = element, ManaStrength = 1 }, x, y);
        w.Tick();
        var partner = w.Creatures.First(c => c.Name == "Partner");
        for (int i = 0; i < 20 * 600 && partner.Contract == null; i++)
        {
            foreach (var c in new[] { partner, spirit }) (c.Hp, c.Energy, c.LifespanTicks) = (c.MaxHp, c.MaxEnergy, long.MaxValue / 4);
            // A life that suits every concept.
            for (int d = 0; d < partner.Deeds.Length; d++) partner.Deeds[d] = Math.Max(partner.Deeds[d], 50);
            if (i % 50 == 0) { (spirit.X, spirit.Y) = (partner.X, partner.Y); }
            w.Tick();
        }
        check(partner.Contract == spirit && spirit.Master == partner && spirit.Bond == Bond.Contracted, $"depth: a spirit of {spirit.Concept!.Name.ToLowerInvariant()} makes a contract with a hobgoblin");
        var terms = World.Terms(spirit).ToList();
        check(terms.Count > 1 && terms.Any(t => t.Value != 0) && partner.Skills.Any(s => s.Source == SkillSource.Lent), $"depth: it lends its power and a skill, and takes a price ({string.Join(", ", terms)}; {string.Join(", ", partner.Skills.Select(s => $"{s.Def.Id} {s.Source}"))}; spirit {string.Join(", ", spirit.Skills.Select(s => s.Def.Id))} of {spirit.Concept.Id})");
        string file = Path.GetTempFileName();
        try { SaveGame.Save(w, file); var copy = SaveGame.Load(content, file); var same = copy.Creatures.First(c => c.Name.StartsWith("Partner")); check(copy.Fingerprint() == w.Fingerprint() && same.Contract?.Id == spirit.Id, "depth: contracts are saved"); }
        finally { File.Delete(file); }
        partner.LifespanTicks = 0;
        Run(w, 15);
        check(!partner.Alive && spirit.Alive && spirit.Master == null && spirit.Bond == Bond.None, "depth: when the partner dies, the spirit is free again");
        // The other way round.
        w.CreateBeing(new Blueprint { Species = "hobgoblin", Level = 15, Name = "Second", Mind = 3, Curiosity = 1, Mana = element, ManaStrength = 1 }, spirit.X, spirit.Y);
        w.Tick();
        var second = w.Creatures.First(c => c.Name == "Second");
        for (int i = 0; i < 20 * 600 && second.Contract == null; i++)
        {
            foreach (var c in new[] { second, spirit }) (c.Hp, c.Energy, c.LifespanTicks) = (c.MaxHp, c.MaxEnergy, long.MaxValue / 4);
            for (int d = 0; d < second.Deeds.Length; d++) second.Deeds[d] = Math.Max(second.Deeds[d], 50);
            if (i % 50 == 0) { (spirit.X, spirit.Y) = (second.X, second.Y); }
            w.Tick();
        }
        bool made = second.Contract == spirit;
        spirit.LifespanTicks = 0;
        Run(w, 15);
        check(made && second.Alive && second.Contract == null && !second.Skills.Any(s => s.Source == SkillSource.Lent), "depth: when the spirit is gone, so is everything it has lent");
    }

    private static void Sideways(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var side = content.Evolutions.Where(e => e.Sideways).ToList();
        check(side.Count > 30 && side.All(e => e.Biome != ""), $"depth: there are {side.Count} ways to change without rising");
        int changed = 0; Creature? one = null; int level = 0, tier = 0;
        var w = new World(content, 408, "dungeon");
        var rule = side.First(e => e.Id == "side_moss_to_cave_bear");
        int number = content.Biomes.FindIndex(b => b.Id == rule.Biome), tile = Open(w, 2);
        w.CreateBeing(new Blueprint { Species = "moss_bear", Level = 9, Name = "Wanderer" }, tile % w.W, tile / w.W);
        w.Tick();
        one = w.Creatures.First(c => c.Name == "Wanderer");
        for (int i = 0; i < 40 * 600 && changed == 0 && one.Alive; i++)
        {
            (one.Hp, one.Energy) = (one.MaxHp, one.MaxEnergy);
            if (one.LandDays.Length > number) one.LandDays[number] = 20;
            one.Parts.Clear(); // otherwise it might rise instead
            (level, tier) = (one.Level, one.Species.Tier);
            w.Tick();
            if (one.Species.Id == "cave_bear") changed++;
        }
        check(changed == 1 && one.Species.Tier == tier && one.Level == level, $"depth: a moss bear becomes a cave bear and keeps its level ({one.Species.Name}, level {one.Level})");
        check(!World.CanEvolve(one, side.First(e => e.Id == "side_cave_to_moss_bear")), "depth: nobody turns back into what it has been");
    }

    private static void Returning(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 406, "dungeon", new WorldRules { Newcomers = false });
        Run(w, 1200);
        foreach (var c in w.Creatures.Where(c => c.Species.Lineage == "bear").ToList()) c.LifespanTicks = 0;
        int most = 0, days = 0;
        for (int d = 0; d < 60; d++) { Run(w, 600); int now = w.Creatures.Count(c => c.Species.Lineage == "bear"); most = Math.Max(most, now); if (now > 0) days++; }
        check(w.Returns.GetValueOrDefault("bear") is > 0 and <= 3 && most >= 10 && days > 40, $"depth: bears that died out come back in groups and stay (brought back {w.Returns.GetValueOrDefault("bear")} times, up to {most}, seen on {days} of 60 days)");
    }
}
