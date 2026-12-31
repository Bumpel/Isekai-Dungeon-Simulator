using System.Reflection;
using IsekaiSim;

/// <summary>Checks of the lives of the citizens, their feasts and their newspaper.</summary>
static class LifeTests
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static object? Call(World w, string method, params object?[] with) => typeof(World).GetMethod(method, Hidden)!.Invoke(w, with);
    private static object NotesOf(World w, Creature c) => Call(w, "NotesOf", c)!;
    private static object Note(World w, Creature c, string field) => NotesOf(w, c).GetType().GetField(field, Hidden)!.GetValue(NotesOf(w, c))!;
    private static void Note(World w, Creature c, string field, object value) => NotesOf(w, c).GetType().GetField(field, Hidden)!.SetValue(NotesOf(w, c), value);
    private static void Run(World w, long ticks) { for (long i = 0; i < ticks; i++) w.Tick(); }
    /// <summary>To this hour of this day of the year.</summary>
    private static void Until(World w, int day, double hour) { do w.Tick(); while ((int)w.Day % w.Def.DaysPerYear + 1 != day || w.Hour < hour || w.Hour > hour + 0.5); }

    public static Action[] All(string dataDir, Action<bool, string> check) =>
    [
        () => Lives(dataDir, check), () => Weddings(dataDir, check), () => SignsUp(dataDir, check), () => OldNames(dataDir, check), () => Feasts(dataDir, check), () => ModFeast(dataDir, check), () => Paper(dataDir, check), () => Goes(dataDir, check), () => Ways(dataDir, check),
    ];

    private static void Lives(string dataDir, Action<bool, string> check)
    {
        var w = TownTests.Quiet(Content.Load(dataDir), 31);
        var all = new Dictionary<int, Creature>();
        TownTests.Live(w, 9, 1.3, () => { foreach (var c in w.Town!.Folk) all[c.Id] = c; });
        var settled = all.Values.Where(c => c.Alive && c.Person!.Resident && w.TickCount - c.BirthTick > 5 * 24000).ToList();
        double Years(Creature c) => Math.Min(9, (w.TickCount - c.LifeLog[0].Tick) / 24000.0);
        check(settled.All(c => c.LifeLog.Count > 0), $"lives: nobody in town has an empty life ({settled.Count} people)");
        double rate = settled.Where(c => Years(c) > 3).Average(c => c.LifeLog.Count / Years(c));
        check(rate is > 1.4 and < 4, $"lives: two or three entries a year ({rate:0.0})");
        var odd = settled.SelectMany(c => c.LifeLog).Select(l => l.Text).FirstOrDefault(x => x.Contains('{') || x.Contains('}') || x.Contains("  ") || x == "" || char.IsLower(x[0]) || x.EndsWith(' '));
        check(odd == null, $"lives: every sentence is complete {odd}");
        var twice = settled.Where(c => c.LifeLog.GroupBy(l => l.Text).Any(g => g.Count() > 1)).ToList();
        check(twice.Count <= settled.Count / 10, $"lives: hardly anybody lives the same day twice ({twice.Count} of {settled.Count})");
        // What a reader sees who goes from house to house: in one year hardly any sentence comes twice, however large the town is.
        double same = all.Values.SelectMany(c => c.LifeLog).GroupBy(l => l.Tick / 24000).Where(g => g.Count() > 30).Select(g => g.Select(l => l.Text).Distinct().Count() / (double)g.Count()).DefaultIfEmpty(1).Min();
        check(same > 0.8, $"lives: in every year at least {same:P0} of the sentences are different");
        check(w.Town!.Folk.Any(c => w.KnownAs(c) != ""), $"lives: some become known ({string.Join(", ", w.Town!.Folk.Select(w.KnownAs).Where(k => k != ""))})");
    }

    /// <summary>Two who are free fall in love, marry some weeks later, and live together. One of them comes from the guild.</summary>
    private static void Weddings(string dataDir, Action<bool, string> check)
    {
        foreach (bool guild in new[] { false, true })
        {
            var w = TownTests.Quiet(Content.Load(dataDir), 35);
            var t = w.Town!;
            Run(w, 700);
            var grown = t.Folk.Where(c => c.Adult && c.Person!.Job != "elder").ToList();
            var a = grown[0];
            var b = guild ? w.Creatures.First(c => c.Person is { Job: "" } && w.FloorOf(c.Y) == 0) : grown.First(c => c.Person!.Family != a.Person!.Family);
            foreach (var c in new[] { a, b }) { if (c.Person!.Spouse is { } old) TownTests.Set(old.Person!, "Spouse", null!); TownTests.Set(c.Person, "Spouse", null!); }
            (a.Female, b.Female) = (true, false);
            Call(w, "FallInLove", a, b, false);
            for (int i = 0; i < 50 * 600 && a.Person!.Spouse == null; i++) w.Tick();
            check(a.Person!.Spouse == b && b.Person!.Spouse == a && a.Person.Home == b.Person.Home && a.LifeLog.Exists(l => l.Text.StartsWith("Married")) && b.LifeLog.Exists(l => l.Text.StartsWith("Married")),
                $"lives: {a.Name} and {b.Name}{(guild ? " from the guild" : "")} fall in love, marry and share a house");
        }
    }

    /// <summary>A child that ran after a hero becomes one, and somebody waits when it does not come up again.</summary>
    private static void SignsUp(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 24, "dungeon");
        var t = w.Town!;
        Run(w, 100);
        var child = t.Folk.First(c => c.Person!.Job == "child" && c.MotherId >= 0 && t.Folk.Exists(o => o.Id == c.MotherId && o.Person!.Job is not ("guard" or "night_guard")));
        var mother = t.Folk.First(o => o.Id == child.MotherId);
        child.BirthTick = w.TickCount - 24000 * 10;
        child.Personality.Bravery = 0.9;
        var hero = w.Creatures.First(c => c.Person is { Job: "" });
        for (int i = 0; i < 8; i++) { Call(w, "RanAfter", child, hero); if (i == 3) Note(w, child, "HeroSince", -24000L); }
        check((bool)Note(w, child, "Dreams") && child.LifeLog.Exists(l => l.Text.Contains(hero.Name.Split(' ')[0])), $"lives: {child.Name} runs after {hero.Name} and wants to join the guild");
        // Years pass, and one day it is time.
        child.BirthTick = w.TickCount - (long)(child.Species.MaturityDays + 1) * 600;
        Run(w, 600);
        var hopeful = (List<Creature>)typeof(Town).GetProperty("Hopeful", Hidden)!.GetValue(t)!;
        if (!hopeful.Contains(child)) hopeful.Add(child);
        for (int i = 0; i < 60 && child.Person!.Resident; i++) Call(w, "Arrive", false, 1, "");
        check(!child.Person!.Resident && child.Person is { Job: "", Class: not null } && child.Level >= 7 && w.Creatures.Concat((List<Creature>)typeof(World).GetField("_newborn", Hidden)!.GetValue(w)!).Contains(child), $"lives: the child is a member of the guild now, {World.Describe(child)}, level {child.Level}");
        check(mother.LifeLog.Exists(l => l.Text.Contains(child.Name.Split(' ')[0])) && w.Chronicle.Exists(e => e.Importance == Importance.Major && e.CreatureId == child.Id), "lives: the mother knows it, and so does the chronicle");
        Run(w, 2);
        for (int i = 0; i < 40 && (string)Note(w, mother, "WaitsFor") == ""; i++) { Call(w, "Grieve", t, child, true); Run(w, 25); }
        check((string)Note(w, mother, "WaitsFor") == child.Name, $"lives: {mother.Name} waits at the stairs");
        while (w.Hour is < 18 or > 18.5) w.Tick();
        check(mother.Person!.Place == "gate" || !mother.Alive, $"lives: every evening ({mother.Person.Place}, {w.DoingInTown(mother)})");
    }

    private static void OldNames(string dataDir, Action<bool, string> check)
    {
        var w = TownTests.Quiet(Content.Load(dataDir), 33);
        var t = w.Town!;
        TownTests.Live(w, 0.2, 1.2);
        var mother = t.Folk.First(c => c.Adult && c.Female && c.Person!.Spouse is { Female: false });
        var father = mother.Person!.Spouse!;
        var old = t.Folk.First(c => c.Adult && c != mother && c != father);
        (mother.MotherId, father.MotherId, old.Female) = (old.Id, old.Id, true);
        old.LifespanTicks = 0;
        TownTests.Live(w, 0.05, 1.2);
        int named = 0, twins = 0;
        for (int i = 0; i < 12; i++)
        {
            var baby = (Creature)Call(w, "NewCitizen", t, mother.Species, mother.Y * w.W + mother.X, 0.0, true, mother.Person.Family, mother.Person.Home, "child")!;
            baby.MotherId = mother.Id;
            baby.FatherId = father.Id;
            Call(w, "WelcomeChild", t, baby, mother, father);
            if (baby.Name.Split(' ')[0] == old.Name.Split(' ')[0]) { named++; check(baby.LifeLog.Exists(l => l.Text.Contains("grandmother")), $"names: {baby.LifeLog[^1].Text}"); }
            if (t.Folk.Count(c => c.Name == baby.Name) > 1) twins++;
        }
        check(named == 1 && twins == 0, $"names: one granddaughter carries the name of {old.Name}, and no two in the family are called the same ({named}, {twins})");
    }

    /// <summary>In a town above an empty dungeon, so that it does not depend on who has died or gone down on that day. Whoever is needed is called.</summary>
    private static void Feasts(string dataDir, Action<bool, string> check)
    {
        var w = TownTests.Quiet(Content.Load(dataDir), 25);
        var t = w.Town!;
        check(w.FeastsOfYear.Count() == 4 && w.NextFeast is { Days: > 0 }, $"feasts: {string.Join(", ", w.FeastsOfYear.Select(f => $"{f.Def.Name} on day {f.Def.Day}"))}");
        // All who are at the place of the feast, standing there or going from one group to another.
        int Crowd(string place, int x, int y) => t.Folk.Count(c => c.Person!.Place == place && Math.Max(Math.Abs(c.X - x), Math.Abs(c.Y - y)) <= 14);
        var square = t.Plan!.Square;
        Until(w, 9, 12);
        check(Crowd("square", square.MiddleX, square.MiddleY) > t.Folk.Count / 3 && t.Folk.Exists(c => w.DoingInTown(c).Contains("second breakfast")), $"feasts: Second Breakfast on the square ({Crowd("square", square.MiddleX, square.MiddleY)} of {t.Folk.Count})");

        // Six members of the guild are in town on the evening before, in good health. A party that wants to leave in the night unpacks again.
        Until(w, 18, 20);
        for (int i = 0; i < 6; i++) Call(w, "Arrive", false, 1, "");
        Until(w, 19, 7);
        List<Creature> Guild() => w.Creatures.Where(c => c.Alive && c.Person is { Job: "" } && w.FloorOf(c.Y) == 0).ToList();
        var above = Guild();
        bool left = above.Exists(c => c.Person!.Party != null);
        var places = above.ToDictionary(c => c.Id, _ => new HashSet<(int, int)>());
        while (w.Hour < 21.5) { w.Tick(); foreach (var c in above) { left |= c.Person!.Party != null || w.FloorOf(c.Y) != 0; places[c.Id].Add((c.X, c.Y)); } }
        check(above.Count >= 5 && !left && places.Values.All(p => p.Count > 5), $"feasts: nobody goes down on Quiet Day, and nobody stands still ({above.Count} members of the guild, at least {places.Values.Select(p => p.Count).DefaultIfEmpty(0).Min()} places)");

        foreach (string id in t.Glut.Keys.ToList()) t.Glut[id] = 0.9;
        Until(w, 29, 13);
        foreach (string id in t.Glut.Keys.ToList()) t.Glut[id] = 0.9;
        Until(w, 29, 16);
        check(w.Chronicle.Exists(e => e.Text.Contains("Counting Day")) && t.Glut.Count > 0 && t.Glut.Values.All(g => Math.Abs(g) < 0.5), "feasts: Counting Day, and prices are nearly usual again");
        Until(w, 38, 21);
        int lamps = Crowd("gate", t.Plan.GateX, t.Plan.GateY);
        check(lamps > t.Folk.Count / 3 && t.Folk.Count(w.CarriesLamp) >= lamps, $"feasts: lamps at the stairs ({lamps} of {t.Folk.Count}) {TownTests.Broken(w)}");
        Until(w, 1, 12);
        check(w.FeastsHeld.Count == 4 && w.FeastsHeld.Values.All(n => n == 1) && w.Feast == null, "feasts: each once in the year");
        // The day after a day of rest is like any other.
        for (int i = 0; i < 6; i++) Call(w, "Arrive", false, 1, "");
        bool again = false;
        for (int i = 0; i < 3 * 600 && !again; i++) { w.Tick(); again = w.Creatures.Exists(c => c.Person?.Party != null); }
        check(again, "feasts: and then everything goes on");
    }

    private static long StayUntil(this PersonInfo p) => (long)typeof(PersonInfo).GetField("StayUntil", Hidden)!.GetValue(p)!;

    private static void ModFeast(string dataDir, Action<bool, string> check)
    {
        string dir = Path.Combine(Path.GetTempPath(), "isekai_feast_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "m", "buildings"));
            File.WriteAllText(Path.Combine(dir, "m", "mod.json"), """{ "id": "m" }""");
            File.WriteAllText(Path.Combine(dir, "m", "buildings", "x.json"), """{ "id": "inn", "feasts": { "bun_day": { "name": "Bun Day", "day": 2, "from": 10, "until": 14, "begins": ["Bun Day in {town}. {people} people, and one bun too few"] } } }""");
            var content = Content.Load(dataDir, dir);
            var w = TownTests.Quiet(content, 34);
            Until(w, 2, 12);
            check(content.Problems.Count == 0 && w.FeastsOfYear.Count() == 5 && w.Chronicle.Exists(e => e.Text.StartsWith($"Bun Day in {w.Town!.Name}. ")), $"feasts: a mod can add one {string.Join("; ", content.Problems)}");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private static void Paper(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 26, "dungeon");
        var twin = new World(w.Content, 26, "dungeon");
        var pages = new List<NewsPage>();
        for (int d = 0; d < 130; d++)
        {
            Run(w, 600);
            Run(twin, 600);
            if (w.Town!.Papers.Count > 0 && (pages.Count == 0 || pages[^1] != w.Town.Papers[0])) pages.Add(w.Town.Papers[0]);
            // The other town has a paper that forgets everything it has printed.
            twin.Town!.Papers.Clear();
            typeof(World).GetField("_letters", Hidden)!.SetValue(twin, "");
        }
        check(w.Fingerprint() == twin.Fingerprint(), "paper: what it prints does not change the world");
        List<string> Small(NewsPage p) => [.. p.Parts.First(x => x.Head == "Small notices").Text.Split('\n')];
        string again = "";
        for (int i = 0; i < pages.Count; i++) for (int k = Math.Max(0, i - 5); k < i; k++) if (Small(pages[i]).Intersect(Small(pages[k])).FirstOrDefault() is { } x) again = x;
        check(again == "" && pages.All(p => Small(p).Count == 3), $"paper: no small notice comes back within five issues ({pages.Count} issues) {again}");
        check(pages.All(p => p.Parts.Count <= 8 && p.Parts.All(x => x.Text != "" && !x.Text.Contains('{') && !x.Text.Contains("..") && !x.Text.Contains("  "))), "paper: every page is short and complete");
        var trade = pages.Select(p => p.Parts.First(x => x.Head == "Market and weather").Text).ToList();
        check(!Enumerable.Range(0, trade.Count).Any(i => trade.Skip(i + 1).Take(5).Contains(trade[i])), "paper: market and weather do not repeat themselves within five issues");
        // Letters answer each other.
        check(pages.Count(p => p.Parts.Exists(x => x.Head.StartsWith("Letters"))) >= 4, "paper: letters run over several issues");
    }

    /// <summary>The lives, the paper and the feasts of a saved town go on as in the original.</summary>
    private static void Goes(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 27, "dungeon");
        Run(w, 36 * 600 + 77);
        string file = Path.Combine(Path.GetTempPath(), "isekai_lives_" + Guid.NewGuid().ToString("N"));
        try
        {
            // Once before a feast, once in the middle of it.
            foreach (int ticks in new[] { 0, 600 + 350 })
            {
                Run(w, ticks);
                SaveGame.Save(w, file);
                var copy = SaveGame.Load(content, file);
                Run(w, 25 * 600);
                Run(copy, 25 * 600);
                static string Told(World w) => string.Join("\n", w.Town!.Folk.Concat(w.Creatures.Where(c => c.Person != null)).SelectMany(c => c.LifeLog.Select(l => $"{c.Id} {l.Tick} {l.Text}")).Concat(w.Town.Papers.SelectMany(p => p.Parts.Select(x => x.Head + x.Text))).Concat(w.Chronicle.Select(e => e.Text)));
                check(w.Fingerprint() == copy.Fingerprint() && Told(w) == Told(copy), $"lives: a saved town tells the same stories (day {w.Day:0}, {w.Feast?.Name})");
            }
        }
        finally { File.Delete(file); }
    }

    /// <summary>Ways that are remembered must be those that would be found now. Otherwise a loaded town walks differently.</summary>
    private static void Ways(string dataDir, Action<bool, string> check)
    {
        var w = TownTests.Quiet(Content.Load(dataDir), 17);
        var field = typeof(World).GetField("_ways", Hidden)!;
        string stale = "";
        int looked = 0;
        TownTests.Live(w, 4, 1.4, () =>
        {
            if (stale != "" || field.GetValue(w) is not Dictionary<int, ushort[]> { Count: > 0 } known) return;
            field.SetValue(w, null);
            foreach (var (goal, way) in known) { looked++; if (!((ushort[])Call(w, "WaysTo", goal)!).AsSpan().SequenceEqual(way)) stale = $"day {w.Day:0}, to {goal % w.W},{goal / w.W}"; }
            field.SetValue(w, known);
        });
        check(stale == "", $"town: remembered ways follow every change of the ground ({looked} looked at) {stale}");
    }
}
