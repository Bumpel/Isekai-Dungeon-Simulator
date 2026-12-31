using IsekaiSim;
using System.Text.RegularExpressions;

/// <summary>School trips, maps, bets, fixed fights and schools with a secret. And a way to read what they have written.</summary>
static class InnTests
{
    /// <summary>Set the variable INN to read what happens in the tests.</summary>
    private static readonly bool Loud = Environment.GetEnvironmentVariable("INN") != null;
    private static readonly string[] Topics =
    [
        "the moss|school trip|children down|is still down there|The search for|gone to look for .*(cups|lamps)|foot of the stairs|back to the stairs|floor one$|on floor one,|half a sandwich|had bread|given a name by|Followed a small light|the beetle lived|behind a stone|sat down opposite|Was found by|small ones|somebody small bet|Was carried up|is back\\. Has|came up the stairs after|with one finger|Stood very still|the class",
        "map of (?!Scars)|map from|[Aa] map in|drawn it in|draw maps|the maps|kitchen table|by a map|with the only map",
        "(?i)\\bbets?\\b|betting|hole into|under a door|whetstone|sharpened the blade|on the table|on the wrong side|the slate",
        "pretend|agreement with|fought on floor .* until neither|stood up to|nobody has won|had practised|rehearsed|only pretend|come along to help|has wiped them|usual place|were agreed|congratulates|new roar|longer pause|wants to help against|Everybody knows about|did not know|for other reasons|had to cough|come to help|speechless|The small ones know|evening with|warmed up",
        "school of|two schools|The schools|notebook|pupil|\\bthe (Quiet|Late|Crooked|Patient|Borrowed|Cold|Polite|Sleeping|Left|Slow|Second|Empty|Careful|Unfinished|Honest|Seventh) (Wrist|Step|Elbow|Sleeve|Breath|Door|Thumb|Candle|Cup|Heel|Spoon|Knee|Window|Coat|Chair|Bell)",
    ];

    /// <summary>SimRunner inn --seeds 1-3 --years 10 [--lives]: what stands in the chronicle about all this, and how often.</summary>
    public static int Show(Content content, Func<string, string, string> arg, bool lives)
    {
        var range = arg("--seeds", "1-3").Split('-').Select(int.Parse).ToArray();
        int years = int.Parse(arg("--years", "10")), topic = int.Parse(arg("--topic", "-1"));
        var filter = new Regex(string.Join("|", topic >= 0 ? [Topics[topic]] : Topics));
        var pages = new string[range[^1] - range[0] + 1];
        Parallel.For(0, pages.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
        {
            var w = new World(content, (ulong)(range[0] + i), arg("--world", "dungeon"), arg("--usual", "") != "" ? WorldRules.Usual : new WorldRules { Kinds = Enum.Parse<Variety>(arg("--kinds", "Many"), true), Newcomers = true, Size = Enum.Parse<FloorSize>(arg("--size", "Normal"), true) });
            var sb = new System.Text.StringBuilder($"=== world {range[0] + i}\n");
            var told = new HashSet<(int, string)>();
            long read = 0;
            void Read()
            {
                foreach (var e in w.Chronicle) if (e.Tick > read && filter.IsMatch(e.Text)) sb.AppendLine($"{w.DateText(e.Tick)} {e.Importance}: {e.Text}");
                read = w.TickCount;
                if (lives) foreach (var c in w.Creatures.Concat(w.Town?.Folk ?? [])) foreach (var l in c.LifeLog) if (l.Tick > read - 700 && filter.IsMatch(l.Text) && told.Add((c.Id, l.Text)) && !w.Chronicle.Exists(e => e.Tick == l.Tick && e.Text == l.Text)) sb.AppendLine($"      {w.DateText(l.Tick)} {c.FullName} ({World.Describe(c)}): {l.Text}");
            }
            int[] why = new int[7];
            while (w.TickCount < (long)years * w.Def.DaysPerYear * w.Def.TicksPerDay) { w.Tick(); if (arg("--save", "") is { Length: > 0 } folder && Worth(w) is { Length: > 0 } what && told.Add((-1, what))) SaveGame.Save(w, Path.Combine(folder, $"{what}_{range[0] + i}.isekai")); if (w.TickCount % 600 != 0) continue; Read(); var t = w.Town!; why[0]++; if (w.Season == 3) why[1]++; if (t.Danger.GetValueOrDefault(1) >= 0.4) why[2]++; if (t.Danger.GetValueOrDefault(1) >= 0.9) why[3]++; if (w.Creatures.Exists(c => c.Alive && c.Person == null && c.VictimsOfGuild >= 2 && w.FloorOf(c.Y) == 1)) why[4]++; if (w.Moods.Exists(m => m.Floor == 1)) why[5]++; if (w.WaveStrength > 0) why[6]++; }
            sb.AppendLine($"days {why[0]}: winter {why[1]}, danger.4 {why[2]}, danger.9 {why[3]}, feared {why[4]}, mood {why[5]}, wave {why[6]}");
            foreach (var p in w.Town?.Papers ?? []) foreach (var (head, text) in p.Parts) foreach (string line in text.Split('\n')) if (filter.IsMatch(line)) sb.AppendLine($"      Lantern, {w.DateText(p.Tick)}, {head}: {line}");
            sb.AppendLine($"--- {Counts(w)}");
            pages[i] = sb.ToString();
        });
        foreach (string p in pages) Console.WriteLine(p);
        return 0;
    }

    public static IEnumerable<Action> All(string dataDir, Action<bool, string> check)
    {
        yield return () => SchoolTrips(dataDir, check);
        yield return () => MapsAndBets(dataDir, check);
        yield return () => FixedFights(dataDir, check);
        yield return () => Schools(dataDir, check);
    }

    private static void Run(World w, int ticks) { for (int i = 0; i < ticks; i++) w.Tick(); }

    /// <summary>The same world twice, one of them saved and loaded in between: afterwards both have to be equal.</summary>
    private static bool SameAfterLoading(World w, int ticks)
    {
        string file = Path.Combine(Path.GetTempPath(), $"inn{Guid.NewGuid():N}.isekai");
        SaveGame.Save(w, file);
        var again = SaveGame.Load(w.Content, file);
        File.Delete(file);
        Run(w, ticks);
        Run(again, ticks);
        return again.Fingerprint() == w.Fingerprint() && again.Chronicle.Count == w.Chronicle.Count && again.Chronicle[^1].Text == w.Chronicle[^1].Text;
    }

    /// <summary>Texts that would make a reader stumble. Empty if there are none.</summary>
    private static string Clumsy(IEnumerable<string> texts) => texts.FirstOrDefault(t => t.Contains('{') || t.Contains("  ") || t.EndsWith('.') || t == "" || char.IsLower(t[0]) || t.Contains(" a a ") || t.Contains("the the ") || Regex.IsMatch(t, @"\ba [aeio]\w|\b1 \w+s\b|\. [a-z]")) ?? "";

    private static void SchoolTrips(string dataDir, Action<bool, string> check)
    {
        int made = 0, lost = 0, found = 0, gone = 0, below = 0;
        string wrong = "", same = "";
        for (ulong seed = 941; seed < 947; seed++)
        {
            var w = new World(Content.Load(dataDir), seed, "dungeon");
            for (int d = 0; d < 40 && w.Trip == null; d++) { Run(w, 600); w.BeginSchoolTrip(); }
            bool saved = false, gathered = false;
            int count = 0;
            for (int i = 0; i < 1500 && w.Trip is { } trip; i++)
            {
                w.Tick();
                if (trip.Phase == 2 && !gathered)
                {
                    gathered = true;
                    count = w.Town!.Folk.Count(c => w.FloorNumber(w.FloorOf(c.Y)) == 1);
                    if (count != trip.Count + 1) wrong = $"{count} of {trip.Count + 1} are among the moss";
                    if (seed % 2 == 0) w.LoseOnTrip(trip.Kids[^1]);
                }
                if (w.Town!.Folk.Exists(c => !w.Open(c.X, c.Y))) wrong = "somebody is in a wall";
                if (seed == 946 && w.Missed is { } alone) { TownTests.Set(alone, "Guide", 0); TownTests.Set(alone, "Since", w.TickCount - 10L * 600); } // nobody finds this one
                if (trip.Phase == 2 && !saved) { saved = true; if (seed == 942 && !SameAfterLoading(w, 900)) same = "a trip goes on in another way after loading"; }
            }
            if (gathered) below++;
            if (w.Trip != null) wrong = "the trip never ends";
            if (Loud && seed != 946) for (int d = 0; d < 9; d++) { Run(w, 600); if (w.Missed == null) { Console.WriteLine($"{seed} day {d}: {w.Chronicle.FindLast(e => e.Text.Contains("stairs after") || e.Text.Contains("After "))?.Text}"); break; } }
            made += w.TripsMade;
            lost += w.ChildrenLost;
            if (w.Missed == null) found += w.ChildrenFound;
            else if (w.Missed is { } missed)
            {
                if (w.Town!.Folk.Count(c => w.FloorOf(c.Y) > 0) != 1 || w.DoingBelow(missed.Who) == "") wrong = "more or less than one is missing";
                if (seed == 944 && !SameAfterLoading(w, 900)) same = "a search goes on in another way after loading";
                for (int i = 0; seed == 946 && i < 700 && w.Missed != null; i++) { TownTests.Set(missed, "Guide", 0); w.Tick(); }
                for (int d = 0; d < 14 && w.Missed != null; d++) Run(w, 600);
                if (w.Missed != null) wrong = "the search never ends";
                gone += w.LostChildren.Count(l => l.Given);
                if (w.Town.Folk.Contains(missed.Who) == missed.Given) wrong = "it is not clear where the child is";
                found += w.ChildrenFound;
                if (missed.Given) { if (missed.With == "") TownTests.Set(missed, "With", "goblins"); TownTests.Set(missed, "BackAt", w.TickCount + 700); Run(w, 1300); if (Loud) Console.WriteLine(string.Join("\n", w.Chronicle.Where(e => e.CreatureId == missed.Who.Id || e.Text.Contains("The search for")).Select(e => e.Text).Concat(missed.Who.LifeLog.Select(l => "  " + l.Text)))); if (!w.Town.Folk.Contains(missed.Who) || w.LostChildren.Count > 0) wrong = "nobody comes back after years"; }
                if (Clumsy(missed.Who.LifeLog.Select(l => l.Text)) is { Length: > 0 } text) wrong = text;
            }
            if (Clumsy(w.Chronicle.Where(e => e.Text.Contains("children") || e.Text.Contains("stairs")).Select(e => e.Text).Concat(w.Town!.Folk.Where(c => !c.Adult).SelectMany(c => c.LifeLog).Select(l => l.Text))) is { Length: > 0 } bad) wrong = bad;
        }
        check(made >= 4 && below >= 4 && wrong == "", $"school trip: {made} classes went down and came up again {wrong}");
        check(lost >= 2 && found + gone == lost, $"school trip: {lost} children were lost, {found} were found, {gone} came back later");
        check(same == "", $"school trip: goes on in the same way after loading {same}");
    }

    private static void MapsAndBets(string dataDir, Action<bool, string> check)
    {
        int drawn = 0, right = 0, wrongWay = 0, avoided = 0, open = 0, over = 0, bets = 0;
        string wrong = "", same = "";
        for (ulong seed = 951; seed < 953; seed++)
        {
            var w = new World(Content.Load(dataDir), seed, "dungeon");
            Run(w, 600 * 70);
            if (seed == 951 && !SameAfterLoading(w, 1500)) same = "not the same";
            drawn += w.MapsDrawn; right += w.MapsRight; wrongWay += w.MapsWrong; avoided += w.TrapsAvoided; bets += w.BetsPlaced;
            foreach (var m in w.Maps)
            {
                if (w.PriceOf(m) < 2 || w.TruthOf(m) is < 0 or > 1 || m.Kind == MapKind.Forged && w.TruthOf(m) > 0) wrong = $"map {m.Id} is worth {w.PriceOf(m)} and true to {w.TruthOf(m)}";
                if (Clumsy([w.MapWords(m).Capital()]) != "") wrong = w.MapWords(m);
            }
            foreach (var x in w.Wagers)
            {
                if (x.Open) open++; else over++;
                if (x.Stakes.Count == 0 || x.Stakes.Any(s => s.Gold <= 0) || x.Stakes.Select(s => s.Who).Distinct().Count() != x.Stakes.Count) wrong = $"{x.Title}: strange stakes";
                if (!x.Open && x.Result == "" || x.Open && w.TickCount - x.Since > 55 * 600) wrong = $"{x.Title} never ends";
                if (Clumsy([x.Question, x.Open ? "Open" : x.Result]) is { Length: > 0 } text && !text.EndsWith('?')) wrong = text;
            }
            if (w.Creatures.Concat(w.Town!.Folk).Any(c => c.Person is { Gold: < -0.001 } or { Gold: double.NaN })) wrong = "somebody has less than nothing";
            if (Clumsy(w.Chronicle.Where(e => e.Text.Contains(" map ") || e.Text.Contains(" bets ") || e.Text.Contains("betting")).Select(e => e.Text)) is { Length: > 0 } bad) wrong = bad;
        }
        check(drawn >= 5 && right > 0 && wrongWay > 0 && wrong == "", $"maps: {drawn} drawn in two worlds, right {right} times and wrong {wrongWay} times, {avoided} traps walked around {wrong}");
        check(bets >= 15 && over >= 3 && wrong == "", $"bets: {bets} stakes, {over} tables settled, {open} open {wrong}");
        check(same == "", $"maps and bets: go on in the same way after loading {same}");
    }

    private static void FixedFights(string dataDir, Action<bool, string> check)
    {
        int shows = 0, agreed = 0;
        string wrong = "", same = "";
        for (ulong seed = 961; seed < 964; seed++)
        {
            var w = new World(Content.Load(dataDir), seed, "dungeon");
            Run(w, 600 * 5);
            var c = w.Creatures.Where(x => x.Alive && x.Person is { Job: "", Party: null } && w.FloorOf(x.Y) == 0).MaxBy(x => x.TotalLevel);
            var m = w.Creatures.Where(x => x.Alive && x.Person == null && x.Adult && x.Species.Lineage == "goblin" && w.FloorOf(x.Y) == 1).MaxBy(x => x.TotalLevel);
            if (c == null || m == null || w.Agree(c, m) is not { } f) continue;
            agreed++;
            if (w.FixedFightOf(c) != f || w.FixedFightOf(m) != f || w.Agree(c, m) != null) wrong = "they do not both know it";
            bool seen = false;
            for (int i = 0; i < 600 * 25 && f.Shows < 2 && f.Ended == ""; i++)
            {
                w.Tick();
                if (!w.Pretending(c) || !w.Pretending(m) || seen) continue;
                seen = true;
                if (seed == 961 && !SameAfterLoading(w, 400)) same = "not the same";
            }
            shows += f.Shows;
            if (f.Ended == "") { w.Slay(m, w.Creatures.First(x => x.Alive && x != m && x != c && x.Person == null)); if (f.Ended == "" || w.FixedFightOf(c) != null) wrong = "it does not end with one of them"; }
            if (Clumsy(w.Chronicle.Where(e => e.Text.Contains(f.MonsterName)).Select(e => e.Text)) is { Length: > 0 } bad) wrong = bad;
        }
        check(agreed >= 2 && shows >= 1 && wrong == "", $"fixed fight: {agreed} pairs have pretended {shows} times {wrong}");
        check(same == "", $"fixed fight: goes on in the same way after loading {same}");
    }

    private static void Schools(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 971, "dungeon") { Almighty = true };
        Run(w, 600);
        var c = w.Creatures.Where(x => x.Alive && x.Person is { Job: "" }).MaxBy(x => x.TotalLevel)!;
        w.Give(c, w.Content.Skills.First(s => s.Id == "pain_tolerance"), SkillSource.Taught, 7);
        double before = Enum.GetValues<Stat>().Sum(c.Mod);
        var school = w.Found(c)!;
        check(school != null && w.MemberOf(c) is { Grade: 3 } && Enum.GetValues<Stat>().Sum(c.Mod) > before && Math.Abs(c.Mod(school.Stat) - World.ArtValue(school, 3)) < 5, $"schools: {c.Name} teaches {World.ArtName(school!)}, and it is worth something");
        for (int d = 0; d < 80 && school!.Members.Count < 4; d++) { c.BirthTick = w.TickCount - 24000 * 25; Run(w, 600); }
        check(school!.Members.Count >= 2 || !c.Alive, $"schools: {school.Members.Count - 1} pupils in {w.Day:0} days");
        check(SameAfterLoading(w, 900), "schools: go on in the same way after loading");
        // Dead or alive, one day there is nobody left.
        var beast = w.Creatures.First(x => x.Alive && x.Person == null);
        foreach (var m in school.Members.ToList()) if (w.FindCreature(m.Id) is { Alive: true } x) w.Slay(x, beast);
        Run(w, 650);
        check(school.Living == 0 && school.Lost > 0 && w.Chronicle.Exists(e => e.Text.Contains(World.ArtName(school))), $"schools: with the last pupil it is lost ({w.Chronicle.FindLast(e => e.Text.Contains(World.ArtName(school)))?.Text})");
        check(Clumsy(w.Chronicle.Where(e => e.Text.Contains(school.Name)).Select(e => e.Text)) is "" , $"schools: {Clumsy(w.Chronicle.Where(e => e.Text.Contains(school.Name)).Select(e => e.Text))}");
        if (!school.Notebook) return;
        for (int d = 0; d < 170 && school.Lost > 0; d++) Run(w, 600);
        check(school.Lost == 0 && school.Revived == 1, $"schools: somebody finds the notebook ({w.Chronicle.FindLast(e => e.Text.Contains("notebook"))?.Text})");
    }

    /// <summary>For looking at it in the game: the moments that are worth a picture.</summary>
    private static string Worth(World w) => w.Trip is { Phase: 2 } ? "moss" : w.Missed is { Guide: > 0 } ? "guide" : w.Creatures.Exists(w.Pretending) ? "stage" : w.Dojos.Exists(s => s.Living >= 4) ? "school" : w.Wagers.Exists(x => x.Open && x.Help != "") ? "bets" : "";

    public static string Counts(World w) => $"trips {w.TripsMade}, lost {w.ChildrenLost}, found {w.ChildrenFound}; {w.Town?.LevelName}, {w.Town?.Folk.Count} folk, guild {w.Creatures.Count(c => c.Person is { Job: "" })} with {w.Creatures.Count(c => c.Person is { Job: "", Rank: >= 4 })} of rank B or better, left {w.Town?.Left}, fallen {w.Town?.Fallen}; schools {w.Dojos.Count}: {string.Join(" | ", w.Dojos.Select(s => $"{s.Name} ({s.Skill.Name}, {s.Stat} {s.Value}) {s.Living} of {s.Members.Count} since {s.Since / 24000 + 1}{(s.Enemy > 0 ? $" enemy {s.Enemy} {s.Won}" : "")}{(s.Lost > 0 ? $" lost {s.Lost / 24000 + 1}{(s.Notebook ? " book" : "")}" : "")} revived {s.Revived}"))}; fixed {w.FixedFights.Count} shows {w.ShowsPlayed} ({string.Join(" | ", w.FixedFights.Select(x => $"{x.PersonName}+{x.MonsterName} {x.Shows}: {(x.Theatre ? "theatre " : "")}{x.Ended}"))}); bets on {w.Wagers.Count} last ({string.Join(" ", w.Wagers.GroupBy(x => x.Kind).Select(g => $"{g.Key} {g.Count()}"))}), stakes {w.BetsPlaced}, gold {w.GoldBet:0}, helped {w.LuckHelped}, found {w.CheatsFound}, last: {string.Join(" | ", w.Wagers.TakeLast(12).Select(x => $"{x.Title}: {x.Pot(true)} to {x.Pot(false)}, {x.Result}"))}; maps drawn {w.MapsDrawn}, forged {w.MapsForged}, planted {w.MapsPlanted}, right {w.MapsRight}, wrong {w.MapsWrong}, traps avoided {w.TrapsAvoided}, hanging {string.Join(" ", w.Maps.Select(m => $"{m.Floor}{m.Kind.ToString()[0]}{w.TruthOf(m):0.0}={w.PriceOf(m)}"))}";
}
