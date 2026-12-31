using IsekaiSim;

/// <summary>Tests of everything a god can do. Tests.cs runs them together with the others.</summary>
static class GodTests
{
    public static IEnumerable<Action> All(string dataDir, Action<bool, string> check)
    {
        yield return () => Creating(dataDir, check);
        yield return () => Beings(dataDir, check);
        yield return () => BlueprintFiles(dataDir, check);
        yield return () => RandomBeings(dataDir, check);
        yield return () => Souls(dataDir, check);
        yield return () => Blessings(dataDir, check);
        yield return () => Curses(dataDir, check);
        yield return () => TheDead(dataDir, check);
        yield return () => Land(dataDir, check);
        yield return () => CorePowers(dataDir, check);
        yield return () => Faith(dataDir, check);
        yield return () => Stampede(dataDir, check);
        yield return () => HeroesAndLord(dataDir, check);
        yield return () => Plague(dataDir, check);
        yield return () => SaveAndContinue(dataDir, check);
        yield return () => AllAtOnce(dataDir, check);
        yield return () => WithoutLimits(dataDir, check);
    }

    private static void Run(World w, int ticks) { for (int i = 0; i < ticks; i++) w.Tick(); }
    private static Creature First(World w, string species) => w.Creatures.First(c => c.Species.Id == species && c.Adult && c.EvolvingTo == null);

    /// <summary>A quiet open tile without anything on it.</summary>
    private static (int X, int Y) Free(World w, int floor, int seed = 1)
    {
        var r = new Rng((ulong)seed);
        int size = w.W * w.FloorHeight;
        while (true)
        {
            int t = floor * size + r.Next(size), x = t % w.W, y = t / w.W;
            if (w.Rock[t] || w.Burrow[t] || w.Nest[t] || w.StairsTo(t) >= 0 || w.Traps.ContainsKey(t) || w.Chests.Exists(k => k.X == x && k.Y == y) || w.Creatures.Exists(c => c.X == x && c.Y == y)) continue;
            if (w.Core is { } core && w.FloorOf(core.Y) == floor && Math.Abs(core.X - x) < 6 && Math.Abs(core.Y - y) < 6) continue;
            if (w.Corpses.Exists(k => Math.Abs(k.X - x) < 3 && Math.Abs(k.Y - y) < 3)) continue;
            return (x, y);
        }
    }

    /// <summary>The rules that hold whatever a god does. Empty if all is well.</summary>
    public static string Broken(World w)
    {
        foreach (var c in w.Creatures)
        {
            if (!w.Open(c.X, c.Y)) return $"{c.FullName} stands in rock";
            if (!(c.Hp > 0 && c.Hp <= c.MaxHp + 1e-6)) return $"{c.FullName} has {c.Hp} of {c.MaxHp} health, {c.Species.Id} {c.Person?.Job} {c.Person?.Resident} mask {c.Mask?.Id}: {string.Join(" | ", c.LifeLog.TakeLast(6).Select(l => l.Text))}";
            if (!(c.Energy >= 0 && c.Energy <= c.MaxEnergy + 1e-6)) return $"{c.FullName} has {c.Energy} of {c.MaxEnergy} energy";
            if (c.Items.GroupBy(i => i.Def.Slot).Any(g => g.Count() > 1)) return $"{c.FullName} uses two things in one place";
            if (c.Items.Count > 0 && !c.Species.UsesItems) return $"{c.FullName} has no hands but items";
            if (c.Skills.Select(s => s.Def.Id).Distinct().Count() != c.Skills.Count) return $"{c.FullName} knows a skill twice";
            if (!w.Almighty && c.Skills.Any(s => s.Def.OnlyFor.Count > 0 && !Content.Matches(c.Species, s.Def.OnlyFor))) return $"{c.FullName} has a skill of another body";
            if (c.SlotsUsed > c.Slots) return $"{c.FullName} uses {c.SlotsUsed} of {c.Slots} slots";
            if (c.Level < 1 || c.Level > c.LevelCap) return $"{c.FullName} is level {c.Level} of {c.LevelCap}";
            if (!(c.BloodStrength is >= 0 and <= 1) || c.Blood != null && c.BloodStage > c.Blood.Stages.Count) return $"{c.FullName} has strange blood";
            if (c.Hidden && !w.Burrow[c.Y * w.W + c.X]) return $"{c.FullName} hides where there is no burrow";
            if (WayOf(c) is { } way && way.Exists(t => w.Rock[t])) return $"{c.FullName} plans to walk through rock";
            if (c.Colony is { Ended: false } n && !w.Colonies.Contains(n)) return $"{c.FullName} belongs to a colony that does not exist";
            if (double.IsNaN(c.Threat) || c.Legacy < -0.9) return $"{c.FullName} has impossible power";
        }
        if (w.Creatures.Select(c => c.Id).Distinct().Count() != w.Creatures.Count) return "an id exists twice";
        if (w.Creatures.SelectMany(c => c.Skills).Where(s => s.Def.Rarity == Rarity.Unique).GroupBy(s => s.Def.Id).Any(g => g.Count() > 1)) return "a unique skill has two holders";
        if (w.Creatures.Where(c => c.Hidden).GroupBy(c => (c.X, c.Y)).Any(g => g.Count() > w.Def.BurrowSpace)) return "a burrow is too full";
        if (w.Moss.Any(m => !(m >= 0 && m <= 1))) return "moss outside of 0 to 1";
        if (w.Mana.Any(m => !(m >= 0 && m <= 1.7001f))) return "mana outside of its limits";
        if (w.Traps.Any(t => w.Rock[t.Key] || w.StairsTo(t.Key) >= 0)) return "a trap in rock or on stairs";
        if (w.Chests.Any(k => w.Rock[k.Y * w.W + k.X]) || w.Corpses.Any(k => w.Rock[k.Y * w.W + k.X]) || w.LooseItems.Any(k => w.Rock[k.Y * w.W + k.X])) return "something was buried in rock";
        if (w.StairTiles.Any(t => w.Rock[t]) || w.BurrowTiles.Any(t => w.Rock[t])) return "stairs or a burrow in rock";
        for (int z = 0; z < w.Floors.Count; z++) if (Parts(w, z) != 1) return $"floor {z} has {Parts(w, z)} parts";
        if (w.Town is { } town)
        {
            if (!town.Parties.All(p => p.Members.Count > 0 && p.Members.Contains(p.Leader) && p.Members.All(m => m.Alive && m.Person!.Party == p))) return "a party with wrong members";
            if (!town.Quests.All(q => q.TakenBy == null || town.Parties.Contains(q.TakenBy))) return "a quest of a lost party";
            if (town.Buildings.Any(b => w.Rock[b.DoorY * w.W + b.DoorX])) return "a blocked door";
        }
        return "";
    }

    private static readonly System.Reflection.FieldInfo WayField = typeof(Creature).GetField("Path", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
    /// <summary>The planned way. Internal to the simulation, but exactly what breaks when rock comes back.</summary>
    private static List<int>? WayOf(Creature c) => (List<int>?)WayField.GetValue(c);

    /// <summary>In how many separate parts the open ground of a floor falls.</summary>
    private static int Parts(World w, int floor) => Parts(w, floor, out _);
    public static int Parts(World w, int floor, out string sizes)
    {
        sizes = "";
        int size = w.W * w.FloorHeight, parts = 0;
        var seen = new bool[w.Rock.Length];
        var open = new Queue<int>();
        for (int i = floor * size; i < (floor + 1) * size; i++)
        {
            if (w.Rock[i] || seen[i]) continue;
            parts++;
            seen[i] = true;
            open.Enqueue(i);
            int start = i, count = 0;
            while (open.TryDequeue(out int p))
            {
                count++;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int q = p + dy * w.W + dx;
                        if (q < 0 || q >= seen.Length || w.Rock[q] || seen[q]) continue;
                        seen[q] = true;
                        open.Enqueue(q);
                    }
            }
            sizes += $"{count} at {start % w.W},{start / w.W % w.FloorHeight} ";
        }
        return parts;
    }

    private static void Creating(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 201, "dungeon");
        int before = w.Creatures.Count;
        var (x, y) = Free(w, 1);
        ulong print = w.Fingerprint();
        int rock = Enumerable.Range(w.W * w.FloorHeight, 5000).First(i => w.Rock[i]);
        check(!w.CreateCreature("rat", rock % w.W, rock / w.W).Done && !w.CreateCreature("unicorn", x, y).Done && !w.CreateCreature("rat", -3, 900).Done, "god: nothing is created in rock, outside or of an unknown kind");
        var (tx, ty) = Free(w, 0);
        check(!w.CreateCreature("goblin", tx, ty).Done && !w.CreateChest(tx, ty).Done && !w.CreateTrap("snare", tx, ty).Done, "god: no monsters, chests or traps in the town");
        check(!w.CreateCreature("rat", x, y, 1, "absorb").Done && w.Fingerprint() == print && w.Creatures.Count == before, "god: a refusal changes nothing");
        var a = w.CreateCreature("ogre", x, y, 20, "regeneration", 4);
        var ogre = w.LastCreated!;
        check(a.Done && ogre.Species.Id == "ogre" && ogre.Level == 20 && ogre.Adult && (ogre.Find("regeneration")?.Level ?? 0) >= 4 && w.Creatures.Count == before + 1 && ogre.X == x && ogre.Y == y, $"god: an ogre appears at once ({a.Text})");
        check(w.CreateCreature("rat", x, y, 999).Done && w.LastCreated!.Level == w.LastCreated.LevelCap, "god: levels stop at the cap");
        check(w.CreateCreature("human", tx, ty, 3).Done && w.LastCreated!.Person is { Job: "", Class: not null } && w.LastCreated.Items.Count > 0, "god: a human joins the guild with class and gear");

        // Unique skills have one holder.
        check(w.CreateCreature("goblin", x, y, 3, "devourer").Done && !w.CreateCreature("goblin", x, y, 3, "devourer").Done, "god: a unique skill cannot be given twice");

        // A colony, and an ant that joins it.
        int colonies = w.Colonies.Count;
        GodAnswer queen = default;
        for (int i = 1; i < 60 && !queen.Done; i++) { var (qx, qy) = Free(w, 3, i); queen = w.CreateCreature("ant_queen", qx, qy, 5); }
        var nest = w.Colonies[^1];
        check(queen.Done && w.Colonies.Count == colonies + 1 && nest.Members > 5 && nest.Queen!.Level == 5 && w.FloorOf(nest.NestY) == 3 && Broken(w) == "", $"god: a queen brings her colony ({queen.Text}) {Broken(w)}");
        var again = w.CreateCreature("ant_queen", nest.Queen!.X, nest.Queen.Y);
        check(!again.Done, $"god: two queens do not share a nest ({again.Text})");
        int members = nest.Members;
        var near = Free(w, 3, 77);
        check(w.CreateCreature("ant_worker", near.X, near.Y).Done && w.LastCreated!.Colony == nest && nest.Members == members + 1, "god: a new worker joins the nest on its floor");

        // Chests and traps.
        var (cx, cy) = Free(w, 2, 5);
        check(w.CreateChest(cx, cy, "kingsbane", "sharpness").Done && w.Chests[^1].Items[0].Def.Id == "kingsbane" && w.Chests[^1].Items[0].Enchantments.Count == 1, "god: a chest with a chosen item");
        check(!w.CreateChest(cx, cy).Done && !w.CreateTrap("snare", cx, cy).Done, "god: one thing per tile");
        var (rx, ry) = Free(w, 2, 6);
        check(!w.CreateChest(rx, ry, "leather_vest", "sharpness").Done && w.CreateChest(rx, ry).Done, "god: an enchantment must fit; a random chest works");
        var (px, py) = Free(w, 2, 8);
        check(!w.CreateTrap("nonsense", px, py).Done && w.CreateTrap("spike_pit", px, py).Done && w.Traps.ContainsKey(py * w.W + px), "god: a trap");
        int stairs = w.StairTiles.First(t => w.FloorOf(t / w.W) == 2);
        check(!w.CreateTrap("snare", stairs % w.W, stairs / w.W).Done, "god: no trap on the stairs");
        Run(w, 1200);
        check(Broken(w) == "", "god: the world lives on with all of them " + Broken(w));
    }

    private static Blueprint Hero() => new()
    {
        Species = "goblin", Name = "Tester", Title = "First", Female = true, AgeDays = 12, Shade = 0.25, Hue = 0.75, Look = 4711, Level = 7,
        Size = 1.2, Growth = 1.3, Strength = 2, Endurance = 0.8, Agility = 1.1, Magic = 1.5, Mind = 2, Spirit = 1, Bravery = 0.9, Curiosity = 0.1, Sociability = 0.5,
        Mana = "fire", ManaStrength = 0.8, Skills = [new() { Id = "fire_bolt", Level = 6 }, new() { Id = "berserker", Level = 2 }],
        Parts = [new() { Id = "hide", Level = 6, Mutations = ["thick_hide"] }], Items = [new() { Id = "iron_sword", Quality = 1.5, Enchantments = ["sharpness"] }, new() { Id = "leather_vest" }],
        CoreRank = 3, Bloodline = "emberborn", BloodStrength = 0.9, BloodStage = 2,
    };

    private static void Beings(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 202, "dungeon");
        var (x, y) = Free(w, 1);
        var b = Hero();
        var sketch = World.Sketch(w.Content, b);
        ulong print = w.Fingerprint();
        World.Sketch(w.Content, b);
        check(w.Fingerprint() == print, "creator: a sketch does not touch the world");
        var a = w.CreateBeing(b, x, y);
        var c = w.LastCreated!;
        check(a.Done && c.FullName == "Tester the First" && c.Female && c.Level == 7 && c.Shade == 0.25 && c.Hue == 0.75 && w.LookOf(c) == 4711 && c.Personality.Bravery == 0.9 && c.Genes.Size == 1.2, $"creator: name, looks and nature are as described ({a.Text})");
        check(c.Attunement?.Id == "fire" && c.AttunementStrength == 0.8 && c.Find("fire_bolt")!.Level == 6 && c.Find("berserker")!.Level == 2 && c.CoreRank == 3, "creator: element, skills and core");
        check(c.Part("hide")!.Level == 6 && c.Part("hide")!.Chosen.Single().Id == "thick_hide" && c.Items.Count == 2 && c.Equipped(ItemSlot.Weapon)!.Quality == 1.5 && c.Equipped(ItemSlot.Weapon)!.Enchantments.Count == 1, "creator: body parts and equipment");
        check(c.Blood?.Name == "the Emberborn" && c.BloodStage == 2 && c.Knows("ember_sight_2"), "creator: an awakened bloodline");
        b.Bloodline = "";
        sketch = World.Sketch(w.Content, b);
        double ratio = World.Sketch(w.Content, new Blueprint { Species = "goblin", Strength = 3 }).Strength / World.Sketch(w.Content, new Blueprint { Species = "goblin" }).Strength;
        check(Math.Abs(ratio - 3) < 0.01, $"creator: three times the strength means three times the strength ({ratio:0.00})");
        check(w.CreateBeing(b, x, y).Done && w.LastCreated!.Name == "Tester II", "creator: a second one gets a number");
        var real = w.LastCreated!;
        check(Math.Abs(real.Strength - sketch.Strength) + Math.Abs(real.Magic - sketch.Magic) + Math.Abs(real.MaxHp - sketch.MaxHp) + Math.Abs(real.Mind - sketch.Mind) < 1e-9, $"creator: the sketch shows exactly what will be created (strength {sketch.Strength:0.0}, health {sketch.MaxHp:0})");

        // People.
        var (tx, ty) = Free(w, 0);
        var saint = new Blueprint { Species = "elf", Name = "Aldara", Class = "saint", Level = 30, Rank = 5, Gold = 777, Motive = "a bet", Items = [new() { Id = "oak_staff", Quality = 1.2 }] };
        check(w.CreateBeing(saint, tx, ty).Done && w.LastCreated!.Person is { Rank: 5, Gold: 777, Motive: "a bet", Class.Id: "saint" } p && p.Mastered.Count == 2 && w.LastCreated.Rung == 3 && w.LastCreated.LevelCap == p.Class.LevelCap && w.LastCreated.TotalLevel > 40, "creator: an adventurer of tier 3 with a past");
        var hermit = new Blueprint { Species = "human", Name = "Hermit", Home = "wild", Level = 25, Strength = 3, Endurance = 3 };
        check(w.CreateBeing(hermit, x, y).Done && w.LastCreated!.Person == null && w.Hermits.Count == 1, "creator: a human can live wild");
        var wild = w.LastCreated!;
        // An old and a young one.
        check(w.CreateBeing(new Blueprint { Species = "rat", AgeDays = 0 }, x, y).Done && !w.LastCreated!.Adult && w.CreateBeing(new Blueprint { Species = "rat", AgeDays = 1e9 }, x, y).Done && w.LastCreated!.Adult, "creator: a newborn and an ancient rat");
        var old = w.LastCreated!;
        // The dead.
        check(w.CreateBeing(new Blueprint { Species = "goblin_skeleton", Name = "Bones" }, x, y).Done && w.LastCreated!.InLife?.Id == "goblin", "creator: an undead remembers what it was");
        // Homes.
        check(!w.CreateBeing(new Blueprint { Species = "rat", Home = "town" }, x, y).Done && !w.CreateBeing(new Blueprint { Species = "rat", Home = "colony" }, x, y).Done && w.CreateBeing(new Blueprint { Species = "ant_queen", Home = "wild" }, x, y).Done && w.LastCreated!.Colony == null, "creator: homes are checked");
        Run(w, 100);
        check(old.Alive, "creator: the ancient one still has some days");
        wild.LifespanTicks = long.MaxValue;
        for (int i = 0; i < 9000 && wild.Alive; i++) { (wild.Hp, wild.LifespanTicks) = (wild.MaxHp, long.MaxValue / 4); w.Tick(); }
        check(wild.Alive && wild.Energy > 0, $"creator: a hermit finds food for 15 days ({wild.Energy:0} of {wild.MaxEnergy:0}) {wild.LifeLog[^1].Text}");
        check(Broken(w) == "", "creator: everybody follows the rules " + Broken(w));
        var cave = new World(w.Content, 203, "cave");
        var (hx, hy) = Free(cave, 0);
        check(cave.CreateCreature("human", hx, hy).Done && cave.LastCreated!.Person == null && !cave.CreateBeing(new Blueprint { Species = "human", Home = "town" }, hx, hy).Done, "creator: without a town people live wild");
        Run(cave, 1200);
        check(Broken(cave) == "", "creator: also in a cave " + Broken(cave));
    }

    private static void BlueprintFiles(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var b = Hero();
        string json = b.ToJson();
        var back = Blueprint.FromJson(json, content, out var notes);
        check(back != null && notes.Count == 0 && back.ToJson() == json, $"creations: written and read again without a change {string.Join("; ", notes)}");
        check(Blueprint.FromJson("hello", content, out var n1) == null && n1.Count == 1 && Blueprint.FromJson(json[..(json.Length / 2)], content, out var n2) == null && n2.Count == 1 && Blueprint.FromJson("{}", content, out _) == null && Blueprint.FromJson("null", content, out _) == null && Blueprint.FromJson("[]", content, out _) == null, "creations: broken files are refused kindly: " + n1[0]);
        check(Blueprint.FromJson("""{ "species": "moon_cow" }""", content, out var n3) == null && n3[0].Contains("moon_cow"), "creations: an unknown creature is named: " + n3[0]);
        var odd = Blueprint.FromJson("""
            { "species": "rat", "name": "A\nvery     long name that does not end at all", "level": 9999, "strength": 1e300, "mind": -5, "age_days": -7, "shade": 12, "core_rank": 99, "future_field": 3,
              "skills": [ { "id": "absorb" }, { "id": "nonsense" }, { "id": "stealth", "level": 700 }, null, { "id": null } ], "items": [ { "id": "iron_sword" } ],
              "parts": [ { "id": "jaws", "level": 5, "mutations": ["crushing_jaws", "venom_jaws", "dread_jaws", "x"] }, { "id": "shell" } ],
              "mana": "chocolate", "bloodline": "emberborn", "class": "saint", "home": "moon", "gift": "nothing" }
            """, content, out var n4)!;
        check(odd.Level == 10 && odd.Strength == Blueprint.Most && odd.Mind == 1 && odd.AgeDays == 0 && odd.Shade == 1 && odd.CoreRank == 6 && odd.Name.Length <= 24 && !odd.Name.Contains('\n'), "creations: wild numbers are brought back to sense");
        check(odd.Skills.Count == 1 && odd.Skills[0].Level == 10 && odd.Items.Count == 0 && odd.Parts.Count == 1 && odd.Parts[0].Mutations.Count == 1 && odd.Mana == "" && odd.Bloodline == "" && odd.Class == "" && odd.Home == "" && odd.Gift == "" && n4.Count >= 11, $"creations: {n4.Count} problems are reported: {string.Join("; ", n4)}");
        var w = new World(content, 204);
        var (x, y) = Free(w, 0);
        check(w.CreateBeing(odd, x, y).Done, "creations: what is left of it can live");
        check(Blueprint.FromJson("""{ "species": "rat", "skills": null, "parts": null, "items": null, "name": null, "mana": null }""", content, out var n5) != null && n5.Count == 0, "creations: missing parts are no problem");
    }

    private static void RandomBeings(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 205, "dungeon");
        var dice = new Rng(99);
        ulong print = w.Fingerprint();
        string wrong = "";
        var kinds = new HashSet<string>();
        var ideas = Enumerable.Range(0, 300).Select(_ => w.RandomBlueprint(dice)).ToList();
        // Every single species, too.
        ideas.AddRange(w.Content.Species.Where(s => s.Pattern == null).Select(s => w.RandomBlueprint(dice, s.Id)));
        foreach (var b in ideas) { kinds.Add(b.Species); if (w.BeingProblem(b) is { } no) wrong = $"{b.Species}: {no}"; }
        check(wrong == "" && kinds.Count > 30, $"creator: random beings are always valid ({kinds.Count} kinds) {wrong}");
        check(w.Fingerprint() == print, "creator: rolling dice does not change the world");
        int made = 0;
        foreach (var b in ideas)
        {
            var at = Free(w, 1 + dice.Next(w.Floors.Count - 1), dice.Next(100000));
            var a = w.CreateBeing(b, at.X, at.Y);
            if (a.Done) made++; else if (w.Content.Species.First(s => s.Id == b.Species).Colony == null) wrong = $"{b.Species}: {a.Text}";
        }
        check(wrong == "" && Broken(w) == "", $"creator: {made} random beings live {wrong} {Broken(w)}");
        Run(w, 900);
        check(Broken(w) == "", "creator: and still do after a day and a half " + Broken(w));
    }

    private static void Souls(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 206, "dungeon");
        check(w.Content.Problems.Count == 0 && w.Content.Skills.Exists(s => s.Id == World.SoulSkill && !s.Gift), "isekai: the skill exists and is never a random gift " + string.Join("; ", w.Content.Problems));
        var (x, y) = Free(w, 1);
        var a = w.CreateBeing(new Blueprint { Species = "slime", Name = "Rim", Isekai = true, Gift = "time_sense", Story = "Remembers a stabbing and a very calm voice" }, x, y);
        var c = w.LastCreated!;
        var plain = World.Sketch(w.Content, new Blueprint { Species = "slime" });
        check(a.Done && w.IsReborn(c) && c.Knows(World.SoulSkill) && c.Knows("time_sense") && c.Mind >= 14 && c.Mind > plain.Mind * 2, $"isekai: a soul in a slime, mind {c.Mind:0} instead of {plain.Mind:0}");
        check(c.LifeLog.Any(l => l.Text.Contains("calm voice")) && w.Chronicle.Any(e => e.CreatureId == c.Id && e.Text.Contains("died before")) && c.Affinity.Values.Count(v => v >= 0.5) > 5, "isekai: it has a story, an entry in the chronicle, and learns faster");
        // Its children are ordinary slimes.
        for (int i = 0; i < 12000 && c.Alive && c.Children < 3; i++) { (c.Energy, c.Hp, c.LifespanTicks) = (c.MaxEnergy, c.MaxHp, long.MaxValue); w.Tick(); }
        check(c.Children > 0 && w.Creatures.Where(o => o.MotherId == c.Id).All(o => !w.IsReborn(o) && !o.Knows(World.SoulSkill)), $"isekai: the soul is not inherited ({c.Children} children)");
        var rat = First(w, "rat");
        check(w.GiveSoul(rat, "appraisal").Done && w.IsReborn(rat) && !w.GiveSoul(rat).Done && rat.Notable, "isekai: somebody who already lives can receive a soul, once");
        check(w.TakeSkill(rat, World.SoulSkill).Done && !w.IsReborn(rat), "isekai: and can forget it");
        // By themselves.
        w.SoulsPerYear = 0;
        int before = w.SoulsArrived;
        Run(w, 1800);
        check(w.SoulsArrived == before, "isekai: with the setting at zero nobody comes");
        w.SoulsPerYear = w.Def.DaysPerYear; // one a day
        Run(w, 600 * 5);
        check(w.SoulsArrived >= before + 3 && Broken(w) == "", $"isekai: souls find their own way ({w.SoulsArrived - before} in five days): {w.Chronicle.LastOrDefault(e => e.Text.Contains("another world") || e.Text.Contains("in which world"))?.Text} {Broken(w)}");
    }

    private static void Blessings(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 207, "dungeon");
        Run(w, 50);
        var g = First(w, "goblin");
        g.LifespanTicks = long.MaxValue;
        g.Hp *= 0.3; g.Energy *= 0.3;
        check(w.Heal(g).Done && g.Hp == g.MaxHp && g.Energy == g.MaxEnergy && !w.Heal(g).Done, "god: healing, but not twice");
        int level = g.Level;
        check(w.GiveLevels(g, 2).Done && g.Level == level + 2, "god: two levels");
        check(w.GiveExperience(g, 5).Done && !w.GiveExperience(g, -5).Done, "god: experience");
        check(w.GiveLevels(g, 500).Done && g.Level == g.LevelCap && !w.GiveLevels(g).Done && !w.GiveExperience(g, 10).Done, "god: levels end at the cap");
        check(w.GiveSkill(g, "berserker", 3).Done && g.Find("berserker")!.Level == 3 && !w.GiveSkill(g, "berserker", 2).Done && !w.GiveSkill(g, "absorb").Done && !w.GiveSkill(g, "nonsense").Done, "god: skills fit the body");
        double biomass = g.Biomass;
        check(w.GiveBiomass(g, 12).Done && g.Biomass == biomass + 12 && !w.GiveBiomass(w.Creatures.First(c => c.Person != null)).Done, "god: biomass, but not for people");
        var fresh = w.Creatures.First(c => c.Species.Id == "goblin" && c != g && c.Blood == null && c.Adult);
        check(w.AwakenBloodline(fresh, "stonevow").Done && fresh.Blood?.Name == "the Stonevow" && fresh.BloodStage == 1 && fresh.Knows("stone_vow"), "god: a new bloodline awakens");
        check(w.AwakenBloodline(fresh).Done && fresh.Knows("stone_vow_2") && !fresh.Knows("stone_vow") && !w.AwakenBloodline(fresh).Done && !w.AwakenBloodline(fresh, "veyr").Done, "god: the next stage, and then no more");
        var rat = First(w, "rat");
        rat.Skills.RemoveAll(s => s.Def.Rarity >= Rarity.Rare);
        check(!w.AwakenBloodline(rat).Done && w.GiveSkill(rat, "venom_fangs").Done && w.AwakenBloodline(rat).Done && rat.Blood != null, "god: a rare gift can found a bloodline");
        check(w.AttuneTo(g, "wind").Done && g.Attunement?.Id == "wind" && !w.AttuneTo(g, "cheese").Done, "god: attunement");
        check(w.GiveItem(g, "iron_sword").Done && w.GiveItem(g, "iron_axe").Done && g.Items.Count(i => i.Def.Slot == ItemSlot.Weapon) == 1 && g.Equipped(ItemSlot.Weapon)!.Def.Id == "iron_axe" && !w.GiveItem(rat, "iron_sword").Done, "god: one weapon at a time, none for paws");
        var mage = w.Creatures.First(c => c.Person?.Class?.Armors.Contains("heavy") == false);
        check(!w.GiveItem(mage, "plate_armor").Done, "god: nobody gets what their class cannot use");
        double damage = g.Mod(Stat.Damage);
        check(w.EnchantItems(g, "sharpness").Done && g.Mod(Stat.Damage) > damage && !w.EnchantItems(g, "sharpness").Done && !w.EnchantItems(rat).Done, "god: an enchantment works at once");
        g.Equipped(ItemSlot.Weapon)!.Condition = 0.1;
        check(w.RepairItems(g).Done && g.Equipped(ItemSlot.Weapon)!.Condition == 1 && !w.RepairItems(g).Done, "god: repair");
        double might = g.Strength;
        check(w.NameCreature(g, "  Gor   Blum ").Done && g.Name == "Gor Blum" && g.Notable && g.Strength > might && !w.NameCreature(rat, "Gor Blum").Done && !w.NameCreature(rat, "x").Done && !w.NameCreature(rat, "[b]Bob").Done, "god: a name gives strength and is given once");
        might = g.Strength;
        check(w.Strengthen(g, 1).Done && g.Strength > might * 1.3 && !w.Strengthen(g).Done, "god: a blessing");
        Run(w, 601);
        check(!g.Alive || w.Marks.Count == 0, "god: it ends by itself");
        var hob = w.Creatures.First(c => c.Species.Id == "goblin" && c.Adult && !c.Pregnant && c.EvolvingTo == null && c != g);
        hob.LifespanTicks = long.MaxValue;
        check(!w.Evolve(hob, "rat").Done && w.Evolve(hob, "hobgoblin").Done && !w.Evolve(hob).Done, "god: a chosen evolution");
        for (int i = 0; i < 3000 && hob.Alive && hob.Species.Id == "goblin"; i++) { hob.Hp = hob.MaxHp; w.Tick(); }
        check(hob.Species.Id == "hobgoblin", "god: which really happens");
        var (x, y) = Free(w, 3);
        check(w.Carry(hob, x, y).Done && hob.X == x && hob.Y == y && !w.Carry(hob, x, y).Done, "god: carried to another floor");
        var (tx, ty) = Free(w, 0);
        check(!w.Carry(hob, tx, ty).Done, "god: but not into the town");
        var hidden = w.Creatures.FirstOrDefault(c => c.Hidden);
        if (hidden != null) check(w.Carry(hidden, x, y).Done && !hidden.Hidden, "god: also out of a burrow");
        Run(w, 300);
        check(Broken(w) == "", "god: after all blessings " + Broken(w));
        var dead = w.Creatures.First(c => c.Species.Id == "rat");
        dead.LifespanTicks = 0;
        Run(w, 2);
        check(!w.Heal(dead).Done && !w.GiveLevels(dead).Done && !w.Weaken(dead).Done && !w.Carry(dead, x, y).Done && !w.GiveSoul(dead).Done && !w.NameCreature(dead, "Lazarus").Done, "god: nothing of this works on the dead");
    }

    private static void Curses(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 208, "dungeon");
        Run(w, 50);
        var g = First(w, "goblin");
        g.LifespanTicks = long.MaxValue;
        check(w.PoisonCreature(g).Done && g.Poison > 0 && w.Heal(g).Done && g.Poison == 0, "god: poison, and its cure");
        w.CreateCreature("goblin_zombie", g.X, g.Y);
        check(!w.PoisonCreature(w.LastCreated!).Done, "god: the dead cannot be poisoned");
        double before = g.Strength, legacy = g.Legacy;
        check(w.Weaken(g, 3).Done && g.Strength < before * 0.75 && g.Hp <= g.MaxHp && !w.Weaken(g).Done, "god: a curse weakens");
        check(w.Strengthen(g, 3).Done && Math.Abs(g.Legacy - legacy) > 0.1 && w.Marks.Count == 1 && w.Marks[0].Amount > 0, "god: a blessing replaces a curse");
        check(w.Weaken(g, 0.5).Done && w.Heal(g).Done && Math.Abs(g.Legacy - legacy) < 1e-9 && w.Marks.Count == 0, "god: healing breaks a curse, and nothing remains");
        w.GiveSkill(g, "devourer");
        var other = w.Creatures.First(c => c.Species.Id == "goblin" && c != g);
        check(!w.GiveSkill(other, "devourer").Done && w.TakeSkill(g, "devourer").Done && !g.Knows("devourer") && w.GiveSkill(other, "devourer").Done && !w.TakeSkill(g, "devourer").Done, "god: a unique skill that was taken away is free again");
        g.Deeds[(int)Deed.Fled] = 1000;
        g.Deeds[(int)Deed.Poisoned] = 3;
        for (int i = 0; i < 250; i++) { g.Hp = g.MaxHp; w.Tick(); }
        check(g.Knows("poison_resistance") && w.TakeSkill(g, "poison_resistance").Done, "god: a learned skill is taken");
        for (int i = 0; i < 250; i++) { g.Hp = g.MaxHp; w.Tick(); }
        check(!g.Knows("poison_resistance"), "god: and has to be earned again");
        w.GiveItem(g, "iron_sword");
        double armed = g.Mod(Stat.Damage);
        check(w.BreakItems(g).Done && g.Items.All(i => i.Condition == 0) && g.Mod(Stat.Damage) < armed && !w.BreakItems(g).Done, "god: broken equipment is useless");
        // Lightning.
        var crowd = w.Creatures.Where(c => c.Species.Id == "rat").GroupBy(c => (c.X / 3, c.Y / 3)).MaxBy(k => k.Count())!.First();
        int alive = w.Creatures.Count, corpses = w.Corpses.Count;
        var a = w.Smite(crowd.X, crowd.Y, 2, 500);
        check(a.Done && !crowd.Alive && !w.Creatures.Contains(crowd) && w.Corpses.Count > corpses && w.Creatures.Count < alive && w.Bolts.Count > 0 && w.DeathCauses.Keys.Any(k => k.Contains("wrath")), $"god: lightning ({a.Text})");
        check(!w.Smite(-1, 5).Done, "god: but not outside the world");
        Run(w, 600);
        check(Broken(w) == "", "god: after all curses " + Broken(w));
    }

    private static void TheDead(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 209, "dungeon");
        Run(w, 300);
        var (x, y) = Free(w, 2, 3);
        check(!w.RaiseUndead(x, y).Done && !w.Resurrect(x, y).Done, "god: no body, no miracle");
        w.CreateBeing(new Blueprint { Species = "goblin", Name = "Lazz", Level = 6, Skills = [new() { Id = "devourer" }, new() { Id = "regeneration", Level = 3 }], Items = [new() { Id = "iron_sword" }, new() { Id = "leather_vest" }], CoreRank = 2 }, x, y);
        var g = w.LastCreated!;
        w.Smite(x, y, 0, 9999);
        check(!g.Alive && g.Items.Count == 0, "god: dead for now");
        var a = w.Resurrect(x, y);
        check(a.Done && g.Alive && w.Creatures.Contains(g) && g.Items.Count == 2 && g.Knows("devourer") && g.CoreRank == 2 && !w.Corpses.Exists(k => k.Body == g) && w.Creatures.Count(c => c.Id == g.Id) == 1, $"god: alive again with everything it had ({a.Text})");
        w.Smite(x, y, 0, 9999);
        var heir = First(w, "goblin");
        w.GiveSkill(heir, "devourer");
        check(w.Resurrect(x, y).Done && !g.Knows("devourer") && heir.Knows("devourer") && g.Knows("regeneration"), "god: a unique skill does not come back if another has it");
        w.Smite(x, y, 0, 9999);
        a = w.RaiseUndead(x, y);
        var dead = w.LastCreated!;
        check(a.Done && dead.Species.Undead && dead.InLife?.Id == "goblin" && !w.Resurrect(x, y).Done, $"god: or as an undead ({a.Text})");
        w.Smite(x, y, 0, 99999);
        check(!w.RaiseUndead(x, y).Done && !w.Resurrect(x, y).Done, "god: but not a third time");
        // A pregnant one, an evolving one, and a member of a party.
        bool Alone(Creature c) => c.Pregnant && w.Creatures.Count(o => o.X == c.X && o.Y == c.Y) == 1 && !w.Corpses.Exists(k => Math.Abs(k.X - c.X) < 2 && Math.Abs(k.Y - c.Y) < 2);
        for (int i = 0; i < 6000 && !w.Creatures.Exists(Alone); i++) w.Tick();
        var mother = w.Creatures.First(Alone);
        w.Smite(mother.X, mother.Y, 0, 9999);
        check(w.Resurrect(mother.X, mother.Y).Done && !mother.Pregnant, "god: a pregnant one comes back alone");
        for (int i = 0; i < 20000 && w.Town!.Parties.Count == 0; i++) w.Tick();
        var hero = w.Town!.Parties[0].Leader;
        for (int i = 0; i < 3000 && w.FloorOf(hero.Y) == 0 && hero.Alive; i++) w.Tick();
        w.Smite(hero.X, hero.Y, 0, 99999);
        check(!hero.Alive && hero.Person!.Party == null, "god: an adventurer has fallen");
        check(w.Resurrect(hero.X, hero.Y).Done && hero.Alive, "god: and gets up again");
        var smith = w.Creatures.First(c => c.Person?.Job == "smith");
        w.Smite(smith.X, smith.Y, 0, 99999);
        Run(w, 601);
        check(w.Creatures.Count(c => c.Person?.Job == "smith") == 1 && w.Resurrect(smith.X, smith.Y).Done && w.Creatures.Count(c => c.Person?.Job == "smith") == 1, "god: the town never has two smiths");
        Run(w, 900);
        check(Broken(w) == "", "god: life with the returned " + Broken(w));
    }

    private static void Land(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 210, "dungeon");
        Run(w, 100);
        int size = w.W * w.FloorHeight;
        bool Edge(int t) => t % w.W is 0 || t % w.W == w.W - 1 || t / w.W % w.FloorHeight is 0 || t / w.W % w.FloorHeight == w.FloorHeight - 1;
        bool Beside(int t) => !w.Rock[t - 1] || !w.Rock[t + 1] || !w.Rock[t - w.W] || !w.Rock[t + w.W];
        int wall = Enumerable.Range(size, size).First(t => w.Rock[t] && !Edge(t) && Beside(t));
        check(w.OpenRock(wall % w.W, wall / w.W).Done && !w.Rock[wall] && !w.OpenRock(wall % w.W, wall / w.W).Done, "god: a tile opens");
        check(w.CloseRock(wall % w.W, wall / w.W).Done && w.Rock[wall], "god: and closes again");
        check(!w.OpenRock(0, w.FloorHeight + 5).Done && !w.OpenRock(5, 2 * w.FloorHeight - 1).Done, "god: the outer walls hold");
        int deep = Enumerable.Range(size, size).FirstOrDefault(t => w.Rock[t] && !Edge(t) && w.GodArea(t % w.W, t / w.W, 1).All(o => w.Rock[o]) && w.GodArea(t % w.W, t / w.W, 2).All(o => w.Rock[o]), -1);
        if (deep >= 0) check(!w.OpenRock(deep % w.W, deep / w.W).Done, "god: no holes without a way in");
        var c = w.Creatures.First(o => w.FloorOf(o.Y) == 1);
        check(!w.CloseRock(c.X, c.Y).Done, "god: nobody is buried");
        int stair = w.StairTiles.First(t => t >= size);
        check(!w.CloseRock(stair % w.W, stair / w.W).Done, "god: stairs stay free");
        check(!w.CloseRock(w.Core!.X, w.Core.Y).Done, "god: the core stays free");
        var nest = w.Colonies[0].NestTiles[0];
        check(!w.CloseRock(nest % w.W, nest / w.W).Done, "god: nests stay open");
        // A wild gardener: hundreds of random changes never cut anything off.
        var dice = new Rng(5);
        int done = 0;
        for (int i = 0; i < 500; i++)
        {
            int t = size + dice.Next(size * (w.Floors.Count - 1));
            if ((dice.Chance(0.7) ? w.CloseRock(t % w.W, t / w.W, dice.Next(6)) : w.OpenRock(t % w.W, t / w.W, dice.Next(5))).Done) done++;
            if (i % 50 == 0) Run(w, 5);
        }
        check(done > 150 && Broken(w) == "", $"god: {done} changes of the land, and every floor is still in one piece {Broken(w)}");
        Run(w, 900);
        check(Broken(w) == "", "god: the creatures find their way " + Broken(w));
        // The town.
        int tree = Enumerable.Range(0, size).First(t => w.Surface[t] == World.Ground.Tree && !Edge(t) && Beside(t));
        check(w.OpenRock(tree % w.W, tree / w.W).Done && w.Surface[tree] == World.Ground.Grass && w.CloseRock(tree % w.W, tree / w.W).Done && w.Surface[tree] == World.Ground.Tree, "god: forest is cleared and grows back");
        var guild = w.Town!.Buildings.First(b => b.Kind == "guild");
        check(!w.CloseRock(guild.X + 2, guild.Y + 2).Done && !w.CloseRock(guild.DoorX, guild.DoorY).Done && !w.OpenRock(guild.X, guild.Y).Done, "god: buildings are safe");
        // Mana and moss.
        var (mx, my) = Free(w, 2);
        int tile = my * w.W + mx;
        check(w.ShapeMana(mx, my, 3, "fire", 1).Done && w.KindAt(tile)?.Id == "fire" && w.Mana[tile] > 0.99 && w.ShapeMana(mx, my, 3, "pure", -0.5).Done && w.KindAt(tile) == null, "god: the mana of a place");
        check(!w.ShapeMana(5, 5, 3, "fire").Done && !w.ShapeMana(mx, my, 3, "soup").Done && !w.ShapeMana(mx, my, 3, null).Done, "god: mana is refused where it makes no sense");
        check(w.ShapeMoss(mx, my, 2, 1).Done && w.Moss[tile] == 1 && !w.ShapeMoss(mx, my, 2, 1).Done && w.ShapeMoss(mx, my, 2, -1).Done && w.Moss[tile] == 0 && !w.ShapeMoss(5, 5, 2, 1).Done, "god: moss grows and withers");
    }

    private static void CorePowers(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 211, "dungeon");
        double mana = w.Core!.Mana;
        check(w.ChangeCoreMana(500).Done && w.Core.Mana == mana + 500 && w.ChangeCoreMana(-1e6).Done && w.Core.Mana == 0 && !w.ChangeCoreMana(-5).Done, "god: mana for the core, and from it");
        check(!w.ChangeCoreHealth(0.5).Done && w.ChangeCoreHealth(-0.5).Done && w.Core.Hp < w.Core.MaxHp * 0.6 && w.ChangeCoreHealth(0.2).Done, "god: the core is hurt and healed");
        var temper = w.Core.Temper == Temper.Greedy ? Temper.Builder : Temper.Greedy;
        check(w.ChangeTemper(temper).Done && w.Core.Temper == temper && !w.ChangeTemper(temper).Done && !w.ChangeTemper((Temper)77).Done, "god: a new temperament");
        int floors = w.Floors.Count;
        var a = w.GrowFloor();
        check(a.Done && w.Floors.Count == floors + 1 && w.FloorOf(w.Core.Y) == floors && w.Creatures.Exists(c => w.FloorOf(c.Y) == floors) && Broken(w) == "", $"god: a floor grows now ({a.Text}) {Broken(w)}");
        for (int i = 0; i < 20 && w.GrowFloor().Done; i++) { }
        check(w.Core.FloorsGrown == w.Def.DeeperFloors.Count && !w.GrowFloor().Done, $"god: down to the bottom of the world ({w.Floors.Count} floors)");
        Run(w, 300);
        check(!w.FormCore().Done && w.ChangeCoreHealth(-5).Done && w.Core == null && w.CoreLostTick >= 0, "god: one crack too many shatters the core");
        check(!w.ChangeCoreMana(5).Done && !w.ChangeCoreHealth(1).Done && !w.GrowFloor().Done && !w.ShatterTheCore().Done && !w.ChangeTemper(Temper.Builder).Done, "god: without a core there is nothing to command");
        Run(w, 1300);
        var (x, y) = Free(w, 2);
        w.ShapeMana(x, y, 2, "fire", 1);
        float bent = w.Mana[y * w.W + x];
        Run(w, 601);
        check(Math.Abs(w.Mana[y * w.W + x] - bent) < 0.05, "god: bent mana stays bent while the dungeon fades");
        check(w.FormCore(Temper.Nurturing).Done && w.Core is { Temper: Temper.Nurturing } && !w.FormCore().Done, "god: a new core forms");
        Run(w, 700);
        check(w.ShatterTheCore().Done && w.Core == null && Broken(w) == "", "god: and shatters on command " + Broken(w));
        var cave = new World(w.Content, 212);
        check(!cave.FormCore().Done && !cave.ChangeCoreMana(5).Done && !cave.GrowFloor().Done && !cave.SummonHeroes().Done && !cave.StartStampede().Done, "god: a cave has no core, no town and no heroes");
    }

    private static void Faith(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 213, "dungeon");
        var (x, y) = Free(w, 1);
        double faith = w.Faith;
        w.CreateCreature("rat", x, y);
        check(w.Faith == faith, "god: without the limit nothing costs faith");
        w.FaithLimited = true;
        ulong print = w.Fingerprint();
        var a = w.AwakenDemonLord();
        check(!a.Done && w.Faith == faith && w.Fingerprint() == print && w.DemonLord == null, $"god: too expensive ({a.Text})");
        check(w.CreateCreature("rat", x, y).Done && w.Faith < faith, "god: a rat is affordable");
        double left = w.Faith;
        check(!w.CreateCreature("rat", -1, y).Done && w.Faith == left, "god: a refusal is free");
        for (int i = 0; i < 200 && w.CreateCreature("rat", x, y).Done; i++) { }
        check(w.Faith is >= 0 and < 10, $"god: faith runs out ({w.Faith:0.0})");
        double empty = w.Faith;
        Run(w, 1201);
        check(w.Faith > empty + 4 && w.FaithPerDay > 2, $"god: and comes back with time ({w.FaithPerDay:0.0} a day)");
    }

    private static void Stampede(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 214, "dungeon");
        Run(w, 600);
        var t = w.Town!;
        var before = t.Buildings.Select(b => (b.Kind, b.DoorX, b.DoorY)).ToList();
        var a = w.Unleash(GodPower.Stampede);
        check(a.Done && !w.StartStampede().Done, $"god: a stampede ({a.Text})");
        int most = 0;
        string wrong = "";
        bool Monster(Creature c) => c.Person == null && c.Species.Lineage != "people" && !c.Species.Untouchable && c.Bond is not (Bond.Tamed or Bond.Summoned or Bond.Contracted) && w.FloorOf(c.Y) == 0;
        bool placed = false;
        for (int i = 0; i < 2600 && w.Calamities.Count > 0; i++)
        {
            w.Tick();
            most = Math.Max(most, w.Creatures.Count(Monster));
            if (!placed && most > 3) { var (x, y) = Free(w, 0, i); placed = w.CreateCreature("goblin", x, y).Done; }
            if (i % 40 == 0 && wrong == "") wrong = Broken(w);
        }
        check(most >= 5 && placed, $"god: up to {most} monsters in the streets");
        for (int i = 0; i < 900 && w.Creatures.Any(Monster); i++) w.Tick(); // whoever has just crept out of somebody needs a moment to find the stairs
        check(w.Calamities.Count == 0 && !w.Creatures.Any(Monster), $"god: at the end the streets are empty ({w.Creatures.Find(Monster)?.FullName} {w.Creatures.Find(Monster)?.Kind} {w.Creatures.Find(Monster)?.Goal} {w.Creatures.Find(Monster)?.LifeLog.LastOrDefault().Text}): {w.Chronicle.LastOrDefault(e => e.Text.StartsWith("The stampede is over"))?.Text}");
        check(wrong == "" && Broken(w) == "", "god: rules hold in the chaos " + wrong + Broken(w));
        Run(w, 1300);
        check(before.All(o => t.Buildings.Exists(b => (b.Kind, b.DoorX, b.DoorY) == o)) && w.Creatures.Count(c => c.Person is { Job: not "" }) == 6 && w.Creatures.Exists(c => c.Person is { Job: "" }), $"god: the town lives on with all its buildings and craftsmen ({w.Creatures.Count(c => c.Person is { Job: "" })} adventurers)");
        check(!w.Creatures.Any(Monster), "god: and stays free of monsters");
        // Somebody left behind is chased out.
        w.StartStampede();
        for (int i = 0; i < 700 && !w.Creatures.Any(Monster); i++) w.Tick();
        check(w.Calm(GodPower.Stampede).Done && !w.Calm(GodPower.Famine).Done, "god: a stampede can be calmed");
        for (int i = 0; i < 1500 && (i < 700 || w.Creatures.Any(Monster)); i++) w.Tick();
        check(!w.Creatures.Any(Monster), $"god: then the monsters run home {w.Creatures.Find(Monster)?.FullName} {w.Creatures.Find(Monster)?.Goal} {w.Creatures.Find(Monster)?.Raid?.Name}");
    }

    private static void HeroesAndLord(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 215, "dungeon");
        Run(w, 100);
        check(w.Calm(GodPower.Plague).Done == false && !w.AwakenDemonLord("rat").Done, "god: a rat is no demon lord");
        var a = w.AwakenDemonLord();
        var lord = w.DemonLord!;
        check(a.Done && lord.Species.Tier >= 4 && lord.Title == "Demon Lord" && w.FloorOf(lord.Y) == w.Floors.Count - 1 && !w.AwakenDemonLord().Done, $"god: {a.Text}");
        check(w.Creatures.Where(c => c != lord).All(c => c.Threat < lord.Threat) && w.Town!.Quests.Exists(q => q.Wanted == lord), $"god: nobody is stronger ({lord.Threat:0}), and the guild offers a reward");
        a = w.SummonHeroes();
        check(a.Done && w.Heroes.Count == 4 && !w.SummonHeroes().Done && w.Heroes.All(h => h.Person!.Party == w.Heroes[0].Person!.Party) && w.Heroes[0].Person!.Party!.Quest!.Wanted == lord, $"god: heroes for the demon lord ({a.Text}, tiers {string.Join(" ", w.Heroes.Select(h => h.Rung))}, strength {string.Join(" ", w.Heroes.Select(h => $"{h.Threat:0}"))})");
        check(Broken(w) == "", "god: they follow the rules " + Broken(w));
        Run(w, 1500);
        check(!w.Heroes.Any(h => h.Alive) || w.Heroes.Any(h => h.Alive && w.FloorOf(h.Y) > 0) || w.Heroes[0].Person!.Trips > 0, $"god: they really go down (floors {string.Join(" ", w.Heroes.Select(h => w.FloorOf(h.Y)))})");
        if (w.DemonLord != null)
        {
            w.Smite(lord.X, lord.Y, 0, 1e6);
            Run(w, 2);
            check(w.DemonLord == null && w.Chronicle.Any(e => e.Importance == Importance.Historic && e.Text.Contains("has fallen")), "god: the end of a demon lord is remembered");
        }
        check(Broken(w) == "", "god: afterwards " + Broken(w));
    }

    private static void Plague(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 216, "dungeon");
        Run(w, 300);
        check(!w.Unleash(GodPower.Famine, 0).Done && !w.Unleash(GodPower.Earthquake, 0).Done && !w.Unleash(GodPower.Plague, 99).Done && !w.Unleash(GodPower.Heal).Done, "god: disasters are refused where they make no sense");
        int on1 = w.Creatures.Count(c => w.FloorOf(c.Y) == 1);
        var a = w.Unleash(GodPower.Plague, 1);
        var plague = w.Calamities[0];
        check(a.Done && plague.Members.Count >= 3 && !w.Unleash(GodPower.Plague).Done, $"god: {a.Text}");
        var sick = plague.Members[0];
        check(w.Heal(sick).Done && !plague.Members.Contains(sick), "god: one is healed");
        Run(w, 1500);
        for (int i = 0; i < 3000 && plague.Deaths == 0; i++) w.Tick();
        check(plague.Touched() > plague.Deaths && plague.Deaths > 0, $"god: it spreads and kills ({plague.Touched()} ill, {plague.Deaths} dead of {on1})");
        for (int i = 0; i < 6000 && w.Calamities.Count > 0; i++) w.Tick();
        check(w.Calamities.Count == 0 && w.Chronicle.Any(e => e.Text.StartsWith("The plague has burned out")) && w.Creatures.Any(c => w.FloorOf(c.Y) == 1), $"god: it ends, and life goes on ({w.Creatures.Count(c => w.FloorOf(c.Y) == 1)} on that floor)");
        // Famine.
        double Green(int z) => Enumerable.Range(z * w.W * w.FloorHeight, w.W * w.FloorHeight).Where(i => !w.Rock[i]).Average(i => w.Moss[i]);
        double before = Green(2);
        w.Unleash(GodPower.Famine, 2, 1);
        Run(w, 500);
        double thin = Green(2);
        w.Unleash(GodPower.Blessings, 2, 1);
        Run(w, 700);
        check(thin < before * 0.6 && Green(2) > thin && w.Calamities.Count == 0, $"god: a famine and a rain of blessings (moss {before:0.00}, {thin:0.00}, {Green(2):0.00})");
        check(Broken(w) == "", "god: rules hold " + Broken(w));
    }

    /// <summary>How many the plague has touched. Read through the log of those concerned, because the list itself is internal.</summary>
    private static int Touched(this Calamity k) => ((HashSet<int>)typeof(Calamity).GetProperty("Touched", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(k)!).Count;

    /// <summary>A bit of everything, always the same.</summary>
    private static List<string> Meddle(World w, ulong seed)
    {
        var dice = new Rng(seed);
        var said = new List<string>();
        void Say(GodAnswer a) => said.Add(a.Text);
        for (int i = 0; i < 6; i++) { var at = Free(w, w.HasTown ? 1 + dice.Next(w.Floors.Count - 1) : 0, i + 10); Say(w.CreateBeing(w.RandomBlueprint(dice), at.X, at.Y)); }
        var some = w.Creatures.Where(c => c.Alive && c.Adult).ToList();
        for (int i = 0; i < 12; i++)
        {
            var c = dice.Pick(some);
            Say(i switch
            {
                0 => w.Weaken(c, 2), 1 => w.Strengthen(c, 3), 2 => w.PoisonCreature(c), 3 => w.GiveLevels(c, 2), 4 => w.GiveSkill(c, "regeneration", 2), 5 => w.Evolve(c),
                6 => w.GiveSoul(c), 7 => w.NameCreature(c, "Fingerprint"), 8 => w.AttuneTo(c, "dark"), 9 => w.GiveBiomass(c, 30), 10 => w.BreakItems(c), _ => w.Smite(c.X, c.Y, 2),
            });
        }
        if (w.Corpses.Count > 0) { var k = w.Corpses[^1]; Say(w.Resurrect(k.X, k.Y)); }
        if (w.Corpses.Count > 0) { var k = w.Corpses[0]; Say(w.RaiseUndead(k.X, k.Y)); }
        Say(w.Unleash(GodPower.Plague));
        Say(w.Unleash(GodPower.Famine, w.Floors.Count - 1));
        Say(w.Unleash(GodPower.ManaStorm));
        Say(w.Unleash(GodPower.Earthquake));
        Say(w.Unleash(GodPower.Blessings, w.HasTown ? 1 : 0));
        Say(w.StartStampede());
        Say(w.AwakenDemonLord());
        Say(w.SummonHeroes());
        return said;
    }

    private static void SaveAndContinue(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        string file = Path.Combine(Path.GetTempPath(), "isekai_god_" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var kind in new[] { "dungeon", "crypt" })
            {
                var w = new World(content, 217, kind);
                Run(w, 700);
                Meddle(w, 7);
                Run(w, 333); // in the middle of everything
                int lasting = w.Calamities.Count;
                SaveGame.Save(w, file);
                var copy = SaveGame.Load(content, file);
                check(copy.Fingerprint() == w.Fingerprint() && copy.Calamities.Count == lasting && lasting >= (kind == "dungeon" ? 5 : 3) && copy.Marks.Count == w.Marks.Count && copy.Looks.Count == w.Looks.Count && copy.DemonLord?.Id == w.DemonLord?.Id && copy.SoulsArrived == w.SoulsArrived, $"god, {kind}: saved in the middle of {lasting} disasters");
                Run(w, 2400);
                Run(copy, 2400);
                check(copy.Fingerprint() == w.Fingerprint() && copy.Chronicle.SequenceEqual(w.Chronicle) && copy.Faith == w.Faith, $"god, {kind}: and both worlds go on exactly alike for four days");
            }
        }
        finally { File.Delete(file); }
    }

    private static void WithoutLimits(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 219, "dungeon") { Almighty = true };
        Run(w, 300);
        int size = w.W * w.FloorHeight;
        var dice = new Random(5);
        // Queens everywhere: open halls, rock, beside each other, at the edge, on the stairs.
        int queens = 0, asked = 0; string said = "";
        foreach (string kind in new[] { "ant_queen", "wasp_queen" })
            for (int z = 1; z < w.Floors.Count; z++)
                for (int n = 0; n < 6; n++)
                {
                    int tile = n switch { 0 => z * size, 1 => z * size + w.W + 1, 2 => w.StairTiles.First(t => w.FloorOf(t / w.W) == z), _ => z * size + dice.Next(size) };
                    asked++;
                    var a = w.CreateCreature(kind, tile % w.W, tile / w.W, 5);
                    if (a.Done && w.LastCreated is { Colony: { } nest } q && w.FloorOf(nest.NestY) == z && nest.Members > 5) queens++; else said = $"{kind} on floor {z}, place {n}: {a.Text}";
                }
        check(queens == asked, $"god without limits: a queen founds her colony wherever she is put ({queens} of {asked}) {said}");
        Run(w, 20);
        check(Broken(w) == "", $"god without limits: and the world is still whole {Broken(w)}");
        // Anything anywhere, also inside the rock and in the town.
        int made = 0; said = "";
        var kinds = content.Species.Where(s => s.Pattern == null && s.Colony == null).ToList();
        for (int n = 0; n < 150; n++)
        {
            var s = kinds[dice.Next(kinds.Count)];
            int tile = dice.Next(w.Rock.Length);
            var a = w.CreateCreature(s.Id, tile % w.W, tile / w.W, 1 + dice.Next(60));
            if (a.Done && w.FloorOf(w.LastCreated!.Y) == w.FloorOf(tile / w.W) && !w.Rock[w.LastCreated.Y * w.W + w.LastCreated.X]) made++; else said = $"{s.Id}: {a.Text}";
        }
        check(made == 150, $"god without limits: every kind can be put anywhere ({made} of 150) {said}");
        // Every skill in every body, and numbers beyond nature.
        var (x, y) = Free(w, 2);
        var b = new Blueprint { Species = "rat", Level = 180, Strength = 8, Mind = 9, CoreRank = 6, Unbound = true, Name = "Beyond", Skills = content.Skills.Where((_, i) => i % 9 == 0).Select(s => new BlueprintSkill { Id = s.Id, Level = 10 }).ToList() };
        b.Parts.Add(new BlueprintPart { Id = content.Parts.First(p => !content.Species.Find(s => s.Id == "rat")!.Parts.Contains(p)).Id, Level = 5 });
        var odd = w.CreateBeing(b, x, y);
        var rat = w.LastCreated!;
        check(odd.Done && rat.Level == 180 && rat.Skills.Count >= b.Skills.Count && rat.Parts.Count == 1 && rat.CoreRank == 6, $"god without limits: a rat of level {rat.Level} with {rat.Skills.Count} skills ({odd.Text})");
        // Many at once, and only one line about it.
        int lines = w.Chronicle.Count, before = w.Creatures.Count;
        var many = w.CreateMany(new Blueprint { Species = "arch_lich", Level = 20 }, x, y, 60);
        w.Tick();
        check(many.Done && w.Creatures.Count(c => c.Species.Id == "arch_lich") >= 50 && w.Chronicle.Skip(lines).Count(e => e.Text.Contains("will of a god")) == 1, $"god without limits: {many.Text}");
        var gone = w.UnmakeKind("arch_lich");
        w.Tick();
        check(gone.Done && !w.Creatures.Exists(c => c.Species.Id == "arch_lich"), $"god without limits: {gone.Text}");
        check(w.Unmake(x, y, 6).Done, "god without limits: a whole place can be emptied");
        var land = w.ShapeLand(x, y, 8, "frost");
        check(land.Done && w.BiomeAt(y * w.W + x)!.Id == "frost", $"god without limits: {land.Text}");
        check(w.CallWave(0.8, 2).Done && w.WaveReach == 2, "god without limits: a wave can be called");
        var spirit = w.CreateBeing(new Blueprint { Species = "high_spirit", Concept = "time" }, x, y);
        check(spirit.Done && w.LastCreated!.Concept!.Id == "time" && w.LastCreated.Knows("borrowed_minute"), $"god without limits: the concept of a spirit can be chosen ({w.LastCreated!.Kind})");
        for (int i = 0; i < 6 * 600; i++) w.Tick();
        check(Broken(w) == "" && w.Creatures.Count > 100, $"god without limits: six days later everything still holds {Broken(w)}");
        var guests = w.Creatures.Where(c => c.Person == null && c.Species.Lineage != "people" && !c.Species.TakesToll && !c.Welcome && w.FloorOf(c.Y) == 0).ToList();
        check(guests.Count == 0, $"god without limits: and the town has got rid of its visitors {string.Join(", ", guests.Select(c => $"{c.FullName} {c.Species.Id} {c.Goal} hp {c.Hp:0}/{c.MaxHp:0} rooted {c.Species.Rooted} evolving {c.EvolvingTo != null} raid {c.Raid != null} colony {c.Colony != null}: {string.Join(" | ", c.LifeLog.TakeLast(3).Select(l => l.Text))}"))}");
        string file = Path.GetTempFileName();
        try { SaveGame.Save(w, file); var copy = SaveGame.Load(content, file); Run(w, 600); Run(copy, 600); check(copy.Fingerprint() == w.Fingerprint(), "god without limits: such a world can be saved"); }
        finally { File.Delete(file); }
        // With limits nothing has changed.
        var strict = new World(content, 219, "dungeon");
        check(!strict.CreateBeing(new Blueprint { Species = "rat", Level = 180, Unbound = true, Skills = [new BlueprintSkill { Id = "first_word", Level = 3 }] }, x, y).Done || strict.LastCreated!.Level < 60, "god with limits: the rules of nature still count");
    }

    private static void AllAtOnce(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 218, "dungeon");
        Run(w, 900);
        var said = Meddle(w, 11);
        w.GrowFloor();
        string wrong = Broken(w);
        for (int i = 0; i < 20 * 600; i++)
        {
            w.Tick();
            if (i % 100 == 0 && wrong == "" && (wrong = Broken(w)) != "") wrong = $"day {i / 600.0:0.0}: {wrong}";
        }
        check(wrong == "", $"god: 20 days after all disasters at once every rule still holds {wrong}");
        check(w.Creatures.Count > 100 && w.Town!.Buildings.Count > 6 && w.Creatures.Count(c => c.Person is { Job: not "" }) == 6 && w.Calamities.Count == 0, $"god: life goes on ({w.Creatures.Count} creatures, {w.Creatures.Select(c => c.Species.Lineage).Distinct().Count()} lineages)");
        var stays = w.Creatures.Find(c => c.Person == null && c.Species.Lineage != "people" && !c.Species.Untouchable && c.Bond is not (Bond.Tamed or Bond.Summoned or Bond.Contracted) && !c.Stray && c.Oath == null && w.FloorOf(c.Y) == 0);
        check(stays == null, $"god: no monster is left in the town {stays?.FullName} {stays?.Kind} {stays?.Bond}");
        check(said.All(s => s.Length > 5 && !s.Contains("  ")), "god: every deed got an answer");
        if (Environment.GetEnvironmentVariable("GOD_STORY") != null) { foreach (var s in said) Console.WriteLine("   " + s); foreach (var e in w.Chronicle.Where(e => e.Importance >= Importance.Major)) Console.WriteLine($"   {w.DateText(e.Tick)}: {e.Text}"); }
    }
}
