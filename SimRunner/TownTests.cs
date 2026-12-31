using IsekaiSim;

/// <summary>Checks of the living town, and a way to look at one over many years.</summary>
static class TownTests
{
    // ---- Tools ----

    /// <summary>A town above an almost empty dungeon. Years pass quickly here, and the test decides how rich the town is.</summary>
    public static World Quiet(Content content, ulong seed, int adventurers = 4)
    {
        var nobody = content.Species.ToDictionary(s => s.Id, _ => 0);
        content.Worlds["quiet"] = new WorldDef
        {
            Id = "quiet", Name = "Quiet", Width = 112, Height = 72, StartAdventurers = adventurers, Burrows = 0,
            Floors = [new FloorDef { Name = "Surface", Town = true, BaseMana = 0.2, LeyLines = 0, Burrows = 0, MossGrowth = 0 }, new FloorDef { Name = "Hole", BaseMana = 0.2, LeyLines = 2, Burrows = 0, StartCounts = nobody }],
        };
        return new World(content, seed, "quiet");
    }

    public static void Set(object o, string property, object value) => o.GetType().GetProperty(property)!.SetValue(o, value);
    private static void Run(World w, long ticks) { for (long i = 0; i < ticks; i++) w.Tick(); }

    /// <summary>Lets years pass with a given prosperity.</summary>
    public static void Live(World w, double years, double prosperity, Action? daily = null)
    {
        for (int d = 0; d < years * w.Def.DaysPerYear; d++) { Set(w.Town!, "Prosperity", prosperity); Run(w, w.Def.TicksPerDay); daily?.Invoke(); }
    }

    /// <summary>The rules of the place: nobody stands in a wall, every door opens, and everything can be reached. Empty if all is well.</summary>
    public static string Broken(World w)
    {
        var (t, size) = (w.Town!, w.W * w.FloorHeight);
        foreach (var b in t.Buildings) if (w.Rock[b.DoorY * w.W + b.DoorX] || w.Rock[(b.DoorY + 1) * w.W + b.DoorX]) return $"the door of the {b.Kind} at {b.DoorX},{b.DoorY} is blocked";
        var seen = new bool[size];
        var open = new Queue<int>();
        int start = t.Plan!.GateY * w.W + t.Plan.GateX, reached = 1;
        seen[start] = true;
        open.Enqueue(start);
        while (open.TryDequeue(out int i))
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int j = i + dy * w.W + dx; if (j >= 0 && j < size && !w.Rock[j] && !seen[j]) { seen[j] = true; reached++; open.Enqueue(j); } }
        for (int i = 0; i < size; i++) if (!w.Rock[i] && !seen[i]) return $"{i % w.W},{i / w.W} cannot be reached";
        foreach (var c in t.Folk) if (!w.Open(c.X, c.Y) || !c.Alive || c.Person is not { Resident: true }) return $"{c.FullName} is in a wall or not a citizen";
        foreach (var a in t.Animals) if (!w.Open(a.X, a.Y)) return $"a {a.Kind} is in a wall";
        if (t.Folk.Count > 80) return $"{t.Folk.Count} people are too many";
        if (t.Folk.Intersect(w.Creatures).Any()) return "somebody lives twice";
        for (int i = 0; i < t.Buildings.Count; i++) for (int k = i + 1; k < t.Buildings.Count; k++) { var (a, b) = (t.Buildings[i], t.Buildings[k]); if (a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H) return $"{a.Kind} and {b.Kind} stand in each other"; }
        return "";
    }

    public static string Map(World w)
    {
        var sb = new System.Text.StringBuilder();
        var folk = w.Town!.Folk.Select(c => c.Y * w.W + c.X).ToHashSet();
        for (int y = 0; y < w.FloorHeight; y++)
        {
            for (int x = 0; x < w.W; x++)
            {
                int i = y * w.W + x;
                var b = w.Town.Buildings.Find(b => b.Covers(x, y));
                sb.Append(w.StairsTo(i) >= 0 ? '>' : folk.Contains(i) ? '@' : b != null ? b.State switch { BuildingState.Ruin => b.Burnt ? '%' : ',', BuildingState.Empty => 'e', BuildingState.Site => 's', _ => b.Kind == "house" ? (char)('0' + b.Style) : b.Kind.ToUpperInvariant()[0] }
                    : w.Surface[i] switch { 1 => w.Rock[i] ? '?' : ' ', 2 => '.', 4 => '"', 5 => '~', 6 => ':', 7 => '=', 8 => '_', 9 => ';', 10 => '^', 12 => '#', 13 => 'H', 14 => '-', 15 => 'o', _ => '?' });
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>What the town could become one day. Letters are the lots in their order, digits the streets.</summary>
    public static string PlanMap(World w)
    {
        var (plan, sb) = (w.Town!.Plan!, new System.Text.StringBuilder());
        var hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        List<int> List(string name) => (List<int>)typeof(TownPlan).GetProperty(name, hidden | System.Reflection.BindingFlags.Public)!.GetValue(plan)!;
        var (streets, water, inner, outer, towers) = (List("Streets"), List("Water"), List("InnerWall"), List("OuterWall"), List("Towers"));
        var fields = (List<Area>)typeof(TownPlan).GetProperty("Fields", hidden)!.GetValue(plan)!;
        for (int y = 0; y < w.FloorHeight; y++)
        {
            for (int x = 0; x < w.W; x++)
            {
                int i = y * w.W + x, lot = plan.Lots.FindIndex(l => l.Area.Has(x, y));
                sb.Append(w.StairsTo(i) >= 0 ? '>' : plan.Square.Has(x, y) ? '+' : streets.Contains(i) ? '.' : lot >= 0 ? plan.Lots[lot].Kind == "house" ? (char)('a' + lot % 26) : plan.Lots[lot].Kind.ToUpperInvariant()[0] : water.Contains(i) ? '~' : plan.Mouth.Has(x, y) ? '*' : towers.Contains(i) ? 'O' : outer.Contains(i) ? 'H' : inner.Contains(i) ? '#' : plan.Graveyard.Has(x, y) ? '&' : plan.Yard.Has(x, y) ? '_' : fields.Exists(f => f.Has(x, y)) ? '"' : ' ');
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    public static string Line(World w)
    {
        var t = w.Town!;
        return $"year {w.Day / w.Def.DaysPerYear,4:0.0} {t.LevelName,-11} homes {t.Homes,2} (wants {t.HomesWanted,2}) of {t.Plan!.Lots.Count(l => l.Kind == "house")}, empty {t.Buildings.Count(b => b.State == BuildingState.Empty)}, ruins {t.Buildings.Count(b => b.State == BuildingState.Ruin)}, sites {t.Buildings.Count(b => b.Work != BuildingWork.None)}, styles {string.Join("/", Enumerable.Range(0, 4).Select(s => t.Buildings.Count(b => b.Style == s)))}, wall {t.Wall}, wealth {t.Wealth:0.00}, folk {t.Folk.Count} ({string.Join(" ", t.Folk.GroupBy(c => c.Person!.Job).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}), fields {t.Fields.Count}, graves {t.Graves.Count}, trees {Enumerable.Range(0, w.W * w.FloorHeight).Count(i => w.Surface[i] == World.Ground.Tree)}, stalls {t.Things.Count(o => o.Kind.StartsWith("stall"))}";
    }

    /// <summary>SimRunner town --seed 7 --years 20 [--world quiet] [--prosperity 1.2] [--file x.sav] [--every 1] [--map] [--story]. Goes on from the file if there is one, and stops after 50 seconds.</summary>
    public static int Show(Content content, Func<string, string, string> arg, bool map, bool story)
    {
        string file = arg("--file", "");
        ulong seed = ulong.Parse(arg("--seed", "7"));
        bool quiet = arg("--world", "quiet") == "quiet";
        if (quiet) Quiet(content, seed);
        var w = file != "" && File.Exists(file) ? SaveGame.Load(content, file) : quiet ? Quiet(content, seed) : new World(content, seed, arg("--world", "dungeon"));
        double years = double.Parse(arg("--years", "20")), every = double.Parse(arg("--every", "1")), prosperity = double.Parse(arg("--prosperity", "-1"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        long end = (long)(years * w.Def.DaysPerYear) * w.Def.TicksPerDay, step = Math.Max(1, (long)(every * w.Def.DaysPerYear)) * w.Def.TicksPerDay, updates = 0;
        while (w.TickCount < end && watch.Elapsed.TotalSeconds < 50)
        {
            if (prosperity >= 0 && w.TickCount % 600 == 0) Set(w.Town!, "Prosperity", prosperity);
            w.Tick();
            updates += w.Creatures.Count;
            if (w.TickCount % step != 0) continue;
            Console.WriteLine($"{Line(w)} {watch.Elapsed.TotalMilliseconds * 1e6 / updates:0} ns {Broken(w)}");
            if (file != "") SaveGame.Save(w, $"{Path.ChangeExtension(file, null)}_{w.Day / w.Def.DaysPerYear:0.#}.sav");
        }
        // --stampede 1.5: monsters break out, and the world is saved this many days later.
        if (double.Parse(arg("--stampede", "0")) is > 0 and var days)
        {
            Console.WriteLine(w.Unleash(GodPower.Stampede));
            for (int i = 0; i < days * w.Def.TicksPerDay; i++) { w.Tick(); if (i % 300 == 0) Console.WriteLine($"{i / 600.0:0.0} days: {w.Creatures.Count(m => m.Person == null && !m.Welcome && w.FloorOf(m.Y) == 0)} monsters in town, {w.Town!.Buildings.Count(w.Burning)} fires, {w.Town.Buildings.Count(b => b.Burnt)} burnt"); }
        }
        if (file != "") SaveGame.Save(w, file);
        if (map) Console.WriteLine(w.TickCount == 0 ? PlanMap(w) : Map(w));
        if (story) foreach (var e in w.Chronicle.Where(e => e.Text.Contains(w.Town!.Name))) Console.WriteLine($"{w.DateText(e.Tick)} {e.Importance}: {e.Text}");
        return w.TickCount < end ? 2 : 0;
    }

    private static string Peek(World w, Creature c)
    {
        var f = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        object V(string n) => typeof(PersonInfo).GetField(n, f)!.GetValue(c.Person)!;
        int a = (int)V("Anchor"), s = (int)V("Spot");
        return $"anchor {a % w.W},{a / w.W} spot {s % w.W},{s / w.W} {V("StayUntil")} home {c.Person!.Home?.DoorX},{c.Person.Home?.DoorY}\n" + string.Join("\n", Enumerable.Range(c.Y - 4, 9).Select(y => string.Concat(Enumerable.Range(c.X - 8, 17).Select(x => x == c.X && y == c.Y ? "@" : w.Rock[y * w.W + x] ? "#" : "."))));
    }

    // ---- Tests ----

    public static Action[] All(string dataDir, Action<bool, string> check) =>
    [
        () => Layouts(dataDir, check), () => Growth(dataDir, check), () => Families(dataDir, check), () => Routines(dataDir, check),
        () => Decline(dataDir, check), () => FireAndRepair(dataDir, check), () => Graves(dataDir, check), () => Saves(dataDir, check), () => Apart(dataDir, check),
        .. LifeTests.All(dataDir, check),
    ];

    private static void Layouts(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        string wrong = "";
        int fewest = 99;
        var shapes = new HashSet<string>();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var w = Quiet(content, seed);
            var t = w.Town!;
            if (wrong == "" && Broken(w) is { Length: > 0 } bad) wrong = $"seed {seed}: {bad}";
            foreach (string kind in new[] { "guild", "inn", "smithy", "market", "temple", "enchanter" }) if (!t.Buildings.Exists(b => b.Kind == kind)) wrong = $"seed {seed} has no {kind}";
            if (t.Plan!.Graveyard.W == 0) wrong = $"seed {seed} has no graveyard";
            if (w.StairsTo(t.Plan.GateY * w.W + t.Plan.GateX) < 0) wrong = $"seed {seed}: no stairs behind the gate";
            fewest = Math.Min(fewest, t.Plan.Lots.Count(l => l.Kind == "house"));
            // Every door has a street in front of it, or a doorstep that leads there.
            foreach (var b in t.Buildings) if (w.Surface[(b.DoorY + 1) * w.W + b.DoorX] is not (World.Ground.Path or World.Ground.Cobble)) wrong = $"seed {seed}: the {b.Kind} does not stand at a street";
            shapes.Add($"{t.Plan.GateX} {t.Plan.GateY} {t.Plan.Square.X} {t.Plan.EntryY}");
        }
        check(wrong == "", $"town: 40 plans in which every house has a street and everything can be reached {wrong}");
        check(fewest >= 20 && shapes.Count > 30, $"town: they are different, with room for at least {fewest} homes");
    }

    private static void Growth(string dataDir, Action<bool, string> check)
    {
        var w = Quiet(Content.Load(dataDir), 5);
        var t = w.Town!;
        int homes = t.Homes, trees = Enumerable.Range(0, w.W * w.FloorHeight).Count(i => w.Surface[i] == World.Ground.Tree), folk = t.Folk.Count;
        var oldest = t.Buildings.First(b => b.Heritage);
        check(t.Level == 0 && homes is >= 4 and <= 7 && folk is >= 12 and <= 30 && t.Buildings.All(b => b.Style == 0), $"town: it begins as a hamlet of {homes} wooden homes with {folk} people");
        string wrong = "";
        bool site = false, carpenter = false;
        void Look()
        {
            if (wrong == "") wrong = Broken(w);
            site |= t.Buildings.Exists(b => b.State == BuildingState.Site);
        }
        for (int d = 0; d < 240; d++)
        {
            Set(t, "Prosperity", 1.6);
            for (int i = 0; i < w.Def.TicksPerDay; i++) { w.Tick(); if (i % 50 == 0 && !carpenter) carpenter = t.Folk.Exists(c => c.Person is { Job: "carpenter", Place: "site" } && c.Goal == Goal.Work); }
            Look();
        }
        int six = t.Level, styles = t.Buildings.Select(b => b.Style).Distinct().Count();
        check(wrong == "", $"town: it grows without blocked doors or lost corners {wrong}");
        check(site && carpenter, "town: houses are built on sites, and a carpenter works there");
        check(t.Level >= 2 && t.Homes > homes + 8 && styles >= 2 && t.Wall >= 1, $"town: after six good years it is a {t.LevelName} of {t.Homes} homes in {styles} styles");
        check(t.Buildings.Exists(b => b.Kind == "bakery") && t.Buildings.First(b => b.Kind == "guild").W > 7 && w.Surface.Take(w.W * w.FloorHeight).Any(s => s == World.Ground.Cobble), "town: with a bakery, a larger guild hall and cobblestones");
        Live(w, 8, 1.8, Look);
        check(t.Level >= 3 && t.Wall == 2 && t.Buildings.Count(b => b.Style >= 2) > t.Buildings.Count / 3, $"town: later it is built of stone ({t.LevelName}, {t.Homes} homes, wall {t.Wall}, {string.Join("/", Enumerable.Range(0, 4).Select(s => t.Buildings.Count(b => b.Style == s)))})");
        check(t.Buildings.Contains(oldest) && oldest is { Style: 0, State: BuildingState.Standing }, "town: the oldest house is still there, as it was");
        check(Enumerable.Range(0, w.W * w.FloorHeight).Count(i => w.Surface[i] == World.Ground.Tree) < trees * 0.85, "town: the forest has become smaller");
        check(wrong == "" && w.Chronicle.Count(e => e.Importance >= Importance.Major && e.Text.Contains(t.Name)) > 6, $"town: the chronicle tells of it {wrong}");
    }

    private static void Families(string dataDir, Action<bool, string> check)
    {
        var w = Quiet(Content.Load(dataDir), 6);
        var t = w.Town!;
        var first = t.Folk.Select(c => c.Id).ToHashSet();
        var children = t.Folk.Where(c => c.Person!.Job == "child").ToList();
        string wrong = "";
        Live(w, 22, 1.2, () =>
        {
            if (wrong != "") return;
            foreach (var c in t.Folk)
            {
                if (c.Person!.Spouse is { } s && (s.Person?.Spouse != c || !s.Alive)) wrong = $"{c.Name} is married to nobody";
                if (c.Adult == (c.Person.Job == "child")) wrong = $"{c.Name} is a {c.Person.Job} at {c.Maturity}";
            }
        });
        var born = t.Folk.Where(c => c.MotherId >= 0 && !first.Contains(c.Id)).ToList();
        check(wrong == "", $"town: families hold together over 22 years {wrong}");
        check(born.Count > 3 && t.Folk.Count(c => first.Contains(c.MotherId)) > 2 && born.All(c => c.MotherName != ""), $"town: children are born ({born.Count} of {t.Folk.Count} people) and know their parents");
        check(children.Count(c => c.Adult) > 0 && children.Exists(c => !c.Person!.Resident || c.Person.Job is not ("child" or "villager")), $"town: those who were children at the beginning work now ({string.Join(", ", children.Where(c => c.Adult).Select(c => c.Person!.Job == "" ? "adventurer" : c.Person.Job).Distinct())})");
        var old = t.Folk.Where(c => c.Adult).MinBy(c => c.BirthTick)!;
        old.LifespanTicks = 0;
        Live(w, 0.05, 1.2);
        check(t.Graves.Exists(g => !g.Fallen && g.Name == old.FullName) && !t.Folk.Contains(old), $"town: the old are buried ({t.Graves.Count(g => !g.Fallen)} so far, the last was {old.Name})");
        check(t.Buildings.Exists(b => b.Kind == "house" && w.Residents(t, b).Any(c => c.Person!.Family == b.Family && c.Generation > 1 && c.Adult)), "town: a house has passed to the next generation");
        w.Tick(); // whoever is appointed in the night appears in the morning
        check(w.Creatures.Count(c => c.Person is { Job: not "" }) == 6, $"town: there are always six officials ({string.Join(", ", w.Creatures.Where(c => c.Person is { Job: not "" }).Select(c => c.Person!.Job))})");
    }

    private static void Routines(string dataDir, Action<bool, string> check)
    {
        var w = Quiet(Content.Load(dataDir), 9);
        var t = w.Town!;
        Run(w, 600);
        var seen = new Dictionary<int, HashSet<int>>();
        var longest = new Dictionary<int, (int Tile, long Since)>();
        double inside = 0, fields = 0, nightLooks = 0, dayLooks = 0;
        long still = 0;
        for (int i = 0; i < 3000; i++)
        {
            w.Tick();
            bool night = w.Hour is > 0 and < 4;
            foreach (var c in t.Folk)
            {
                int tile = c.Y * w.W + c.X;
                (seen.TryGetValue(c.Id, out var s) ? s : seen[c.Id] = []).Add(tile);
                if (!longest.TryGetValue(c.Id, out var l) || l.Tile != tile) longest[c.Id] = l = (tile, i);
                if (w.Hour < 8) longest[c.Id] = (tile, i); // a long sleep is no crime
                if (w.Hour is > 8 and < 20) { still = Math.Max(still, i - Math.Max(l.Since, i - 300)); if (i - l.Since > 200 && Environment.GetEnvironmentVariable("TOWN_STORY") != null && i % 50 == 0) Console.WriteLine($"STILL {w.Hour:0.0} {c.Name} {c.Person!.Job} {c.X},{c.Y} {w.DoingInTown(c)} {Peek(w, c)}"); }
                if (night && c.Person!.Job is not ("guard" or "night_guard")) { nightLooks++; if (w.Surface[tile] == World.Ground.Wood) inside++; else if (Environment.GetEnvironmentVariable("TOWN_STORY") != null && i % 100 == 0) Console.WriteLine($"{w.Hour:0.0} {c.Name} {c.Person.Job} {c.X},{c.Y} {w.DoingInTown(c)} {Peek(w, c)}"); }
                if (c.Person!.Job == "farmer" && w.Hour is > 10 and < 15.5) { dayLooks++; if (w.Surface[tile] == World.Ground.Field) fields++; else if (Environment.GetEnvironmentVariable("TOWN_STORY") != null && i % 100 == 0) Console.WriteLine($"FARMER {w.Hour:0.0} {c.Name} {c.X},{c.Y} {w.DoingInTown(c)} {Peek(w, c)} fields {string.Join(" ", t.Fields.Select(f => f.Area))}"); }
            }
        }
        check(seen.Values.All(s => s.Count > 25), $"town: everybody gets around (at least {seen.Values.Min(s => s.Count)} places in five days)");
        check(still <= 260, $"town: by day nobody stands still for long (at most {still / 25.0:0.0} hours)");
        check(inside > nightLooks * 0.85, $"town: at night they are at home ({inside / nightLooks:P0})");
        check(fields > dayLooks * 0.6, $"town: farmers are in the fields in the morning ({fields / dayLooks:P0})");
        // A hero comes home, and the children run after them.
        while (w.Hour is < 9 or > 10 || !w.Creatures.Exists(c => c.Person is { Job: "" } && w.FloorOf(c.Y) == 0)) w.Tick();
        typeof(World).GetMethod("GreetHero", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(w, [w.Creatures.First(c => c.Person is { Job: "" } && w.FloorOf(c.Y) == 0), true]);
        Run(w, 30);
        check(t.Folk.Exists(c => c.Person!.Follows != null) && t.Folk.Count(c => c.Person!.Place == "square") > t.Folk.Count / 3, $"town: children follow a hero, and people gather to celebrate ({t.Folk.Count(c => c.Person!.Follows != null)} of {t.Folk.Count(c => c.Person!.Job == "child")}, {t.Folk.Count(c => c.Person!.Place == "square")} of {t.Folk.Count}, {t.Gathering?.Place} {t.Gathering?.Reason})");
    }

    private static int Trees(World w) => Enumerable.Range(0, w.W * w.FloorHeight).Count(i => w.Surface[i] == World.Ground.Tree);

    private static void Decline(string dataDir, Action<bool, string> check)
    {
        var w = Quiet(Content.Load(dataDir), 11);
        var t = w.Town!;
        Live(w, 5, 1.6);
        int homes = t.Homes, trees = Enumerable.Range(0, w.W * w.FloorHeight).Count(i => w.Surface[i] == World.Ground.Tree);
        bool empty = false, ruin = false;
        string wrong = "";
        int least = trees;
        Live(w, 7, 0.1, () => { empty |= t.Buildings.Exists(b => b.State == BuildingState.Empty); ruin |= t.Buildings.Exists(b => b.State == BuildingState.Ruin); if (wrong == "") wrong = Broken(w); least = Math.Min(least, Trees(w)); });
        check(empty && ruin && t.Homes < homes * 0.8, $"town: in bad years families leave and houses fall in ({homes} homes, then {t.Homes})");
        // The carpenters go on felling for a while after the good years. From the lowest point on, the forest takes its ground back.
        int now = Trees(w);
        check(now > least + 40, $"town: and the forest comes back ({trees} trees, {least} at the lowest, then {now})");
        check(wrong == "", $"town: a dying town keeps the rules too {wrong}");
    }

    private static void FireAndRepair(string dataDir, Action<bool, string> check)
    {
        var w = Quiet(Content.Load(dataDir), 13);
        var t = w.Town!;
        Live(w, 4, 1.4);
        var burn = typeof(World).GetMethod("SetOnFire", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var house = t.Buildings.First(b => b is { Kind: "house", State: BuildingState.Standing, Heritage: false } && w.Residents(t, b).Count() > 1);
        string family = house.Family;
        int style = house.Style;
        burn.Invoke(w, [t, house]);
        burn.Invoke(w, [t, t.Buildings.First(b => b.Kind == "guild")]);
        Run(w, 200);
        check(house is { State: BuildingState.Ruin, Burnt: true } && w.Residents(t, house).Any(), "town: a burnt house is a ruin, and its family is still there");
        for (int d = 0; d < 80 && house.Burnt; d++) Live(w, 0.025, 1.4);
        string after = house.Family;
        for (int d = 0; d < 80 && t.Buildings.Exists(b => b.Burnt); d++) Live(w, 0.025, 1.4);
        check(!t.Buildings.Exists(b => b.Burnt) && after == family && house.State == BuildingState.Standing && house.Style >= style, $"town: it is built again for the {family} family, in the style of the day ({style} to {house.Style}), {house.State}, {house.Family}");
        check(Broken(w) == "", "town: and everything can be reached " + Broken(w));
    }

    private static void Graves(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 21, "dungeon");
        var t = w.Town!;
        var dead = new List<string>();
        for (int i = 0; i < 8; i++)
        {
            Run(w, 300);
            if (w.Creatures.FirstOrDefault(c => c.Person is { Job: "" }) is not { } c) continue;
            dead.Add(c.FullName);
            c.LifespanTicks = 0;
            Run(w, 2);
        }
        Run(w, 1200);
        check(t.Graves.Count(g => g.Fallen) == t.Fallen && dead.All(n => t.Graves.Exists(g => g.Name == n)), $"town: every fallen adventurer has a stone ({t.Graves.Count(g => g.Fallen)} of {t.Fallen})");
        check(t.Graves.All(g => t.Plan!.Graveyard.Has(g.X, g.Y) && w.Open(g.X, g.Y)) && t.Graves.Select(g => (g.X, g.Y)).Distinct().Count() == t.Graves.Count, "town: each in its own place in the graveyard");
    }

    private static void Saves(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = Quiet(content, 17);
        Live(w, 3.3, 1.5);
        string file = Path.Combine(Path.GetTempPath(), "isekai_town_" + Guid.NewGuid().ToString("N"));
        try
        {
            bool same = true;
            foreach (int ticks in new[] { 0, 333, 4111 })
            {
                Run(w, ticks);
                SaveGame.Save(w, file);
                var copy = SaveGame.Load(content, file);
                same &= copy.Fingerprint() == w.Fingerprint();
                Run(w, 6000); Run(copy, 6000);
                same &= copy.Fingerprint() == w.Fingerprint() && copy.Chronicle.SequenceEqual(w.Chronicle) && copy.Town!.Folk.Select(c => c.Name).SequenceEqual(w.Town!.Folk.Select(c => c.Name));
            }
            check(same, "town: a saved town goes on exactly like the original");
        }
        finally { File.Delete(file); }
        var again = Quiet(content, 17);
        Live(again, 1, 1.5);
        var third = Quiet(content, 17);
        Live(third, 1, 1.5);
        check(again.Fingerprint() == third.Fingerprint(), "town: same seed, same town");
    }

    /// <summary>Citizens must never show up where the dungeon counts.</summary>
    private static void Apart(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 22, "dungeon");
        var t = w.Town!;
        Run(w, 700);
        int people = w.Creatures.Count(c => c.Species.Lineage == "people");
        check(t.Folk.Count >= 12 && w.Content.Species.Where(s => s.Lineage == "people").Sum(s => w.Population[w.Content.Species.IndexOf(s)]) <= people + 3, $"town: {t.Folk.Count} citizens are not part of the {people} people the dungeon knows");
        var c = t.Folk.First(c => c.Adult);
        check(w.FindCreature(c.Id) == c && w.DoingInTown(c) != "", $"town: but one can find them ({c.Name}, {w.DoingInTown(c)})");
        int corpses = w.Corpses.Count;
        w.Slay(c, w.Creatures[0]);
        Run(w, 601);
        check(!c.Alive && !t.Folk.Contains(c) && w.Corpses.All(k => k.Body != c) && t.Graves.Exists(g => g.Name == c.FullName), "town: whoever dies is buried, not eaten");
        // A stampede.
        w.Unleash(GodPower.Stampede);
        int most = 0, outside = 0, looks = 0;
        string wrong = "";
        for (int i = 0; i < 2400 && w.Calamities.Count > 0; i++)
        {
            w.Tick();
            if (i % 50 != 0) continue;
            most = Math.Max(most, w.Creatures.Count(m => m.Person == null && !m.Welcome && w.FloorOf(m.Y) == 0));
            if (i > 100 && w.Creatures.Any(m => m.Person == null && !m.Welcome && w.FloorOf(m.Y) == 0)) { looks += t.Folk.Count; outside += t.Folk.Count(f => w.Surface[f.Y * w.W + f.X] != World.Ground.Wood); }
            if (wrong == "") wrong = Broken(w);
        }
        check(most > 5 && outside <= looks * 0.35, $"town: when {most} monsters are in the streets people stay inside ({outside} of {looks} looks)");
        check(wrong == "" && t.Folk.Count > 5, $"town: the town survives {wrong}");
    }
}
