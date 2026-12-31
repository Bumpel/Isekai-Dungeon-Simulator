using IsekaiSim;

/// <summary>What is believed, who built the System, and the empty chair. Tests.cs runs the tests, "SimRunner faith" shows what happens over the years.</summary>
static class FaithTests
{
    public static IEnumerable<Action> All(string dataDir, Action<bool, string> check)
    {
        yield return () => Words(dataDir, check);
        yield return () => Signs(dataDir, check);
        yield return () => LeftAlone(dataDir, check);
        yield return () => Truths(dataDir, check);
        yield return () => Chair(dataDir, check);
        yield return () => ChairRules(dataDir, check);
        yield return () => Cards(dataDir, check);
    }

    private static readonly System.Text.RegularExpressions.Regex Wrong = new(@"\b1 (days|signs|years)\b| an [bcdfgjklmnpqrstvwz]\w+ | a [aeio]\w+ | the the |  |\{\w|\.\.| ,|the The |it have|they has|They has|It have|\.""\.| \.");
    private static void Run(World w, int ticks) { for (int i = 0; i < ticks; i++) w.Tick(); }
    private static World Small(Content content, ulong seed) => new(content, seed, "dungeon", new WorldRules { Kinds = Variety.Many });
    private static Creature Near(World w, string lineage = "") => w.Creatures.Where(c => c.Alive && c.Adult && c.Person == null && w.FloorOf(c.Y) == 1 && !c.Hidden && c.EvolvingTo == null && !c.Species.Undead && !c.Species.Untouchable && c.Species.Lineage != "people" && (lineage == "" || c.Species.Lineage == lineage)).OrderBy(c => c.Id).First();

    /// <summary>Every school has something to say about everything, and every truth has enough clues.</summary>
    private static void Words(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        string[] kinds = ["blow", "gift", "hurt_us", "help_us", "touch", "making", "return", "land", "disaster", "bounty", "word", "omen"];
        var silent = content.Creeds.SelectMany(c => kinds.Where(k => !c.Readings.TryGetValue(k, out var l) || l.Count == 0).Select(k => $"{c.Id} {k}").Concat(c.Verdicts.Keys.Where(k => !c.Teachings.ContainsKey(k)).Select(k => $"{c.Id} teaching {k}"))).ToList();
        check(content.Creeds.Count >= 8 && silent.Count == 0 && content.Creeds.All(c => content.Creeds.Exists(o => o.Id == c.Against && o.Against == c.Id && o.Quiet == c.Quiet) && c.Founded != "" && c.Ended != "" && c.Silence.Count > 0 && c.Lives.Count > 0), $"faith: every school can explain everything, and has somebody who does not believe it {string.Join(", ", silent)}");
        var truths = content.Truths.Where(t => t.Weight > 0).ToList();
        check(truths.Count >= 8 && truths.All(t => t.Library.Count + t.Deep.Count + t.Core.Count + t.System.Count >= World.CluesToKnow + 2 && t.Guess != "" && t.Chair != "" && t.Confirm != "" && t.After != ""), $"truth: {truths.Count} answers, each with enough clues");
        check(content.Truths.SelectMany(t => t.System).All(s => s.Split(": ")[0].Split(' ')[0] is "birth" or "death" or "level" or "any"), "truth: the System knows when to say it");
        check(content.Decrees.Count(d => !d.Risky) >= 10 && content.Decrees.All(d => d.Text != "" && d.Note != "" && d.Group != "" && d.Reasons.Count > 0), "chair: every rule has a reason");
        var texts = content.Creeds.SelectMany(c => c.Readings.Values.SelectMany(l => l).Concat(c.Teachings.Values).Concat(c.Lives).Append(c.Founded).Append(c.Ended)).Select(x => x.Replace("{Who}", "Goblins").Replace("{who}", "goblins").Replace("{one}", "a goblin").Replace("{town}", "Mill").Replace("{head}", "Ann"))
            .Concat(content.Truths.SelectMany(t => t.Library.Concat(t.Deep).Concat(t.Core).Concat(t.System).Append(t.Chair).Append(t.Confirm).Append(t.After))).Concat(content.Decrees.SelectMany(d => d.Reasons.Values.Append(d.Text))).ToList();
        var bad = texts.Where(x => Wrong.IsMatch(x) || x.EndsWith('.')).Take(5).ToList();
        check(bad.Count == 0, $"faith: {texts.Count} sentences without broken English {string.Join(" | ", bad)}");
    }

    private static void Signs(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = Small(content, 851);
        Run(w, 700);
        var hit = Near(w);
        string lineage = hit.Species.Lineage;
        w.Smite(hit.X, hit.Y, 0, 500);
        // Something nobody can have seen.
        int deep = w.Floors.Count - 1;
        var hidden = w.Creatures.First(c => c.Alive && c.Person == null && w.FloorOf(c.Y) == deep && c.Species.Lineage != "people");
        w.GiveExperience(hidden, 5);
        Run(w, 600);
        check(w.Signs.Count == 1 && w.Signs[0].Lineage == lineage && w.Signs[0].Readings.Count == 1 && w.Ruling != null && w.UnseenDeeds == 1, $"faith: lightning is explained the next morning, and what nobody saw is not ({w.Signs.FirstOrDefault()?.Text}: {w.Signs.FirstOrDefault()?.Readings.Values.FirstOrDefault()})");
        var rule = w.Ruling?.Teachings.FirstOrDefault();
        check(rule != null && rule.Lineage == lineage && rule.Spared == content.Creeds.Find(c => c.Id == w.Ruling!.Id)!.Verdicts["blow"] > 0, $"faith: a rule comes out of it ({rule?.Text})");
        // A god who likes one kind only: sooner or later it has a shrine, or its hunters are paid.
        string loved = w.Creatures.Where(c => c.Alive && c.Person == null && w.FloorOf(c.Y) == 1 && !c.Species.Undead && !c.Species.Untouchable && c.Species.Lineage != lineage).GroupBy(c => c.Species.Lineage).MaxBy(g => g.Count())!.Key;
        for (int i = 0; i < 9; i++) { if (w.Creatures.Where(c => c.Alive && c.Person == null && c.Species.Lineage == loved && w.FloorOf(c.Y) is 1 or 2).MinBy(c => c.Id) is { } one) w.GiveExperience(one, 40); Run(w, 600 * 6); }
        var town = w.Town!;
        var about = w.Schools.SelectMany(s => s.Teachings).Where(x => x.Lineage == loved).ToList();
        bool spared = about.Exists(x => x.Spared), hunted = about.Exists(x => !x.Spared);
        check(about.Count > 0 && (!spared || w.Ruling!.Teachings.TrueForAll(x => x.Lineage != loved || !x.Spared || town.Protected.ContainsKey(loved))), $"faith: whom one feeds, one changes ({loved}: {string.Join(" / ", about.Select(x => x.Text))}; {string.Join(", ", w.Schools.Select(s => $"{s.Id} {s.Share:0.00}"))})");
        check(town.Things.Exists(o => o.Kind.StartsWith(World.ShrineKind)) || w.TempleQuests > 0, $"faith: it can be seen in town ({string.Join(", ", town.Things.Where(o => o.Kind.StartsWith(World.ShrineKind)).Select(o => o.Kind))}, {w.TempleQuests} quests)");
        check(GodTests.Broken(w) == "", $"faith: nothing is in the way {GodTests.Broken(w)}");
        SameAfterLoading(content, w, check, "faith");
        var bad = w.Chronicle.Select(e => e.Text).Concat(town.Folk.SelectMany(c => c.LifeLog.Select(l => l.Text))).Where(x => Wrong.IsMatch(x) && !x.Contains(" a one") && !x.Contains(" a uni")).Take(4).ToList();
        check(bad.Count == 0, $"faith: a year without broken English {string.Join(" | ", bad)}");
    }

    private static void SameAfterLoading(Content content, World w, Action<bool, string> check, string what)
    {
        string file = Path.Combine(Path.GetTempPath(), "isekai_faith_" + Guid.NewGuid().ToString("N"));
        try
        {
            SaveGame.Save(w, file);
            var again = SaveGame.Load(content, file);
            Run(w, 1500);
            Run(again, 1500);
            check(w.Fingerprint() == again.Fingerprint() && w.Chronicle[^1] == again.Chronicle[^1] && w.Signs.Count == again.Signs.Count && w.Clues.Count == again.Clues.Count, $"{what}: goes on in the same way after loading");
        }
        finally { File.Delete(file); }
    }

    /// <summary>Whoever only watches gets the same world as if there were no temple schools and no riddle.</summary>
    private static void LeftAlone(string dataDir, Action<bool, string> check)
    {
        var bare = Content.Load(dataDir);
        bare.Creeds.Clear();
        bare.Truths.Clear();
        World a = Small(Content.Load(dataDir), 853), b = Small(bare, 853);
        Parallel.Invoke(() => Run(a, 41 * 600), () => Run(b, 41 * 600));
        check(a.Fingerprint() == b.Fingerprint() && a.Schools.Count == 0 && a.Signs.Count == 0, "faith: a world that is left alone goes on as before");
        check(a.Chronicle.Exists(e => e.Text.Contains("without a sign")), "faith: they have noticed that nothing happens");
    }

    private static void Truths(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var ids = Enumerable.Range(1, 60).AsParallel().WithDegreeOfParallelism(3).Select(s => new World(content, (ulong)s).TruthId).ToList();
        check(ids.Distinct().Count() == content.Truths.Count(t => t.Weight > 0), $"truth: all of them occur ({string.Join(", ", ids.GroupBy(i => i).Select(g => $"{g.Key} {g.Count()}"))})");
        var w = Small(content, 861);
        check(!w.GuessTruth(w.TruthId).Done, "truth: nobody can guess without clues");
        var truth = content.Truths.Find(t => t.Id == w.TruthId)!;
        foreach (string s in truth.Library.Take(3).Concat(truth.Deep)) w.Clues.Add(new Clue { Tick = 1, Source = "library", Text = s });
        string wrong = w.Guesses.First(g => g.Id != w.TruthId).Id;
        check(w.GuessTruth(wrong).Done && !w.GuessTruth(w.TruthId).Done, "truth: one guess a year");
        Run(w, 1300);
        check(w.TruthTick == 0, "truth: a wrong guess is met with silence");
        var other = Small(content, 861);
        foreach (string s in truth.Library.Take(3).Concat(truth.Deep)) other.Clues.Add(new Clue { Tick = 1, Source = "library", Text = s });
        other.GuessTruth(other.TruthId);
        Run(other, 1300);
        check(other.TruthTick > 0 && other.Chronicle.Exists(e => e.Text == truth.Confirm) && other.GuessEcho == truth.After, $"truth: a right one gets a small sign ({truth.Confirm})");
        check(!other.Chronicle.Exists(e => content.Truths.Exists(t => t.Guess != "" && e.Text.Contains(t.Guess))), "truth: nobody ever says it outright");
    }

    private static void Chair(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = Small(content, 871);
        Run(w, 300);
        int last = w.Floors.Count - 1;
        var great = w.Creatures.Where(c => c.Alive && c.Adult && w.FloorOf(c.Y) == last && c.Person == null && !c.IsGuardian && c.Colony == null && !c.Species.Rooted).OrderByDescending(c => c.TotalLevel).First();
        check(w.FindTheStairs(great) && w.LastStairs is { } p && w.FloorOf(p.Y) == last && w.Climber == great.Id && GodTests.Broken(w) == "", $"chair: the stairs open on the last floor {GodTests.Broken(w)}");
        for (int i = 0; i < 6 * 600 && w.Climber != 0; i++) { if (great.Alive) great.Hp = great.MaxHp; w.Tick(); }
        check(w.Climber == 0 && w.Decrees.Count + w.TurnedBack + (great.Alive ? 0 : 1) > 0, $"chair: it ends one way or the other ({w.Chronicle.Last(e => e.Text.Contains("empty chair") || e.Text.Contains("last stairs")).Text})");
        var c = w.Creatures.Where(c => c.Alive && c.Person == null && c.Adult).OrderByDescending(c => c.TotalLevel).First();
        w.SitDown(c, content.Decrees.Find(d => d.Id == "no_fire")!, "There had once been a nest");
        var student = w.Creatures.First(o => o.Alive && o.Species.Id is "goblin" or "human" && !o.Knows("fireball") || o.Alive && o.Person is { Job: "" });
        var fire = content.Skills.Find(s => s.Active is { Element: Element.Fire } && w.SkillProblem(student.Species, s) == null && !student.Knows(s.Id) && s.Rule == SkillRule.None && s.Rarity < Rarity.Unique)!;
        var other = content.Skills.Find(s => s.Active is { Element: Element.Water } && w.SkillProblem(student.Species, s) == null && !student.Knows(s.Id) && s.Rule == SkillRule.None && s.Rarity < Rarity.Unique)!;
        check(!w.Give(student, fire, SkillSource.Learned) && w.Give(student, other, SkillSource.Learned), $"chair: nobody learns {fire.Name} any more, but {other.Name}");
        double law = w.Law.Undead;
        w.SitDown(c, content.Decrees.Find(d => d.Id == "restless_graves")!);
        check(w.Law.Undead > law && w.Decrees.Count(d => d.Replaced == 0) >= 2, "chair: a rule is a law from now on");
        w.SitDown(c, content.Decrees.Find(d => d.Id == "quiet_graves")!);
        check(w.Law.Undead == 0 && w.Decrees.Find(d => d.Id == "restless_graves")!.Replaced > 0, "chair: a later one takes its place");
        check(w.Character().Contains("The dead do not rise"), "chair: it stands in the window of the world");
        SameAfterLoading(content, w, check, "chair");
        var bad = w.Chronicle.Select(e => e.Text).Where(x => Wrong.IsMatch(x) && !x.Contains(" a one") && !x.Contains(" a uni")).Take(4).ToList();
        check(bad.Count == 0, $"chair: without broken English {string.Join(" | ", bad)}");
    }

    /// <summary>What the player has switched off is never said, and what is dangerous only if it was allowed.</summary>
    private static void ChairRules(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = Small(content, 873);
        check(!w.Rules.ChairOff && !WorldRules.Usual.ChairOff && w.CanBeSaid.Any() && w.CanBeSaid.All(d => !d.Risky), $"chair: by default it is there, with {w.CanBeSaid.Count()} safe rules");
        w.Rules.ChairForbidden.UnionWith(content.Decrees.Select(d => d.Id));
        w.Rules.ChairDared.Add("heirlooms");
        check(w.CanBeSaid.Select(d => d.Id).SequenceEqual(["heirlooms"]), "chair: the player chooses what can be changed");
        w.SitDown(w.Creatures.First(c => c.Alive && c.Adult), content.Decrees.Find(d => d.Id == "heirlooms")!);
        Run(w, 20 * 600);
        check(GodTests.Broken(w) == "" && !w.CanBeSaid.Any(), $"chair: children with a full head {GodTests.Broken(w)}");
    }

    private static void Cards(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = Small(content, 881);
        Run(w, 100);
        var rat = w.Creatures.Where(c => c.Alive && c.Adult && c.Person == null && !c.Species.Undead && !c.Species.Untouchable && c.Species.Reproduction.Mode == "birth").GroupBy(c => c.Species.Lineage).MaxBy(g => g.Count())!.OrderBy(c => c.Id).First();
        var other = w.Creatures.First(c => c.Alive && c != rat && c.Person == null && c.Species.Lineage != rat.Species.Lineage);
        ulong print = w.Fingerprint();
        check(w.TakeCard("one_finger").Done && w.Fingerprint() == print && !w.TakeCard("patron", rat).Done, "cards: one at a time, and the world does not notice");
        check(w.GiveExperience(rat, 5).Done && !w.GiveExperience(rat, 5).Done, $"cards: one deed a year ({w.GiveExperience(rat, 5).Text})");
        Run(w, 40 * 600 + 700);
        check(w.Card is { Deeds: 1 } && (w.Creatures.FirstOrDefault(c => c.Alive && c.Person == null && c.Adult) is not { } one || w.GiveExperience(one, 5).Done), "cards: and one in the next");
        w.PutCardBack();
        rat = w.Creatures.Where(c => c.Alive && c.Adult && c.Person == null && !c.Species.Undead && c.Species.Reproduction.Mode == "birth").GroupBy(c => c.Species.Lineage).MaxBy(g => g.Count())!.OrderByDescending(c => c.Children).ThenBy(c => c.Id).First();
        other = w.Creatures.First(c => c.Alive && c != rat && c.Person == null && c.Species.Lineage != rat.Species.Lineage);
        check(w.TakeCard("patron", rat).Done && w.GiveExperience(rat, 5).Done && !w.GiveExperience(other, 5).Done && !w.Smite(rat.X, rat.Y).Done, $"cards: only one family ({w.GiveExperience(other, 5).Text})");
        for (int day = 0; day < 60 && w.Card != null; day++) Run(w, 600);
        check(w.Card is { Generation: > 1 } || w.CardResults is [{ Won: false }] && w.CardResults[0].Text.Contains("world number"), $"cards: a house grows or ends ({(w.Card != null ? $"generation {w.Card.Generation}, {w.HouseNow.Count()} alive" : w.CardResults[0].Text)})");
        w.PutCardBack();
        check(w.TakeCard("hands_in_pockets").Done && !w.GiveExperience(other, 5).Done && !w.MakePromise(PromiseKind.Winter, w.Creatures.First(c => c.Alive && c.Person == null && !c.Species.Untouchable)).Done, "cards: hands in the pockets are in the pockets");
        SameAfterLoading(content, w, check, "cards");
    }

    /// <summary>A player who does something every few days: "none", "angry" (at goblins), "kind" (to slimes) or "moody" (anything to anybody).</summary>
    private static void Play(World w, string god, Rng dice)
    {
        if (god == "none" || w.TickCount % w.Def.TicksPerDay != 77 || !dice.Chance(0.12)) return;
        Creature? Some(string lineage) => w.Creatures.Where(c => c.Alive && c.Adult && c.Person == null && (lineage == "" || c.Species.Lineage == lineage) && w.FloorOf(c.Y) is > 0 and < 4 && c.Species.Lineage != "people").ToList() is { Count: > 0 } l ? dice.Pick(l) : null;
        int what = dice.Next(7);
        var c = Some(god == "angry" ? "goblin" : god == "kind" ? "slime" : "") ?? Some("");
        if (c == null) return;
        if (god == "angry" || god == "moody" && what < 2) w.Smite(c.X, c.Y, 1, 60);
        else if (god == "kind" || what < 5) { if (what % 2 == 0) w.GiveBiomass(c); else w.GiveExperience(c, 400); }
        else if (what == 5) w.CreateCreature(c.Species.Id, c.X, c.Y);
        else w.Unleash(GodPower.Blessings, 1);
    }

    public static int Show(Content content, Func<string, string, string> arg)
    {
        var range = arg("--seeds", "1-3").Split('-').Select(int.Parse).ToArray();
        int years = int.Parse(arg("--years", "8"));
        string god = arg("--god", "none"), decree = arg("--decree", "");
        var seeds = Enumerable.Range(range[0], range[^1] - range[0] + 1).ToArray();
        var lines = new object();
        Parallel.For(0, seeds.Length, new ParallelOptions { MaxDegreeOfParallelism = int.Parse(arg("--jobs", "3")) }, i =>
        {
            var w = new World(content, (ulong)seeds[i], arg("--world", "dungeon"), WorldRules.Usual);
            w.Rules.Size = FloorSize.Normal;
            if (arg("--from", "") is { Length: > 0 } old) w = SaveGame.Load(content, old); // goes on with a saved world, for "--years" in all
            var dice = new Rng((ulong)seeds[i] + 5);
            var sb = new System.Text.StringBuilder();
            long end = (long)years * w.Def.DaysPerYear * w.Def.TicksPerDay;
            string[] words = arg("--words", "temple|School|sign from|without a sign|Shrine|shrine|Day of the|bell of").Split('|');
            while (w.TickCount < end)
            {
                int before = w.Chronicle.Count;
                Play(w, god, dice);
                // For looking at it in the game: somebody finds the chair in the middle of the time.
                if (arg("--chair", "") != "" && w.TickCount == end / 2 && w.Creatures.Where(c => c.Alive && c.Adult && w.FloorOf(c.Y) == w.Floors.Count - 1 && !c.IsGuardian && c.Colony == null && !c.Species.Rooted).MaxBy(c => c.TotalLevel) is { } great) w.FindTheStairs(great);
                if (arg("--sit", "") is { Length: > 0 } wish && w.TickCount == end / 2 + 7 * w.Def.TicksPerDay && content.Decrees.Find(d => d.Id == wish) is { } wanted)
                    w.SitDown(w.Creatures.Where(c => c.Alive && c.Adult && w.FloorOf(c.Y) == w.Floors.Count - 1).MaxBy(c => c.TotalLevel)!, wanted, wanted.Reasons.Values.First());
                w.Tick();
                if (arg("--deep", "") != "" && w.TickCount % (w.Def.TicksPerDay * w.Def.DaysPerYear / 2) == 0)
                    sb.Append($"\n   {w.DateText(w.TickCount)} floors {w.Floors.Count} grown {w.Core?.FloorsGrown} of {w.Def.DeeperFloors.Count}, on the last: {string.Join(", ", w.Creatures.Where(c => c.Alive && w.FloorOf(c.Y) == w.Floors.Count - 1 && c.Rung >= 3).OrderByDescending(c => c.TotalLevel).Take(5).Select(c => $"{c.Species.Id}{(c.IsGuardian ? "(guardian)" : c.IsKeeper ? "(keeper)" : "")} rung {c.Rung} total {c.TotalLevel}"))}");
                for (int k = Math.Min(before, w.Chronicle.Count); k < w.Chronicle.Count; k++)
                    if (words.Any(w.Chronicle[k].Text.Contains)) sb.Append($"\n   {w.DateText(w.Chronicle[k].Tick)} [{w.Chronicle[k].Importance}] {w.Chronicle[k].Text}");
            }
            var t = w.Town;
            sb.Append($"\n   = truth {w.TruthId}, clues {w.Clues.Count} ({w.Clues.Count(c => c.Stray)} stray): {string.Join(", ", w.Clues.GroupBy(c => c.Source).Select(g => $"{g.Key} {g.Count()}"))}; sign {(w.TruthTick > 0 ? w.DateText(w.TruthTick) : "none")}; chair: stairs {string.Join(" ", w.Places.Where(p => p.Def.Id == World.StairsId).Select(p => $"site:{p.Id}"))}, turned back {w.TurnedBack}, {string.Join(", ", w.Decrees.Select(d => $"{d.Id} {w.DateText(d.Tick)} by {d.What}"))}");
            sb.Append($"\n   = {w.Fingerprint():x16} deeds {w.GodDeeds} unseen {w.UnseenDeeds} signs {w.Signs.Count} discord {w.Discord:0.00} fights {w.TempleFights} temple quests {w.TempleQuests} shrines {t?.Things.Count(o => o.Kind.StartsWith(World.ShrineKind))} feasts {string.Join(",", w.FeastsHeld.Where(f => f.Key.StartsWith("creed")).Select(f => $"{f.Key} {f.Value}"))} | {string.Join("; ", w.Schools.Select(s => $"{s.Id} {s.Share:0.00}{(s.Ended ? " ended" : "")} [{string.Join(", ", s.Teachings.Select(x => (x.Spared ? "+" : "-") + x.Lineage))}]"))}");
            lock (lines) Console.WriteLine($"seed {seeds[i]}{sb}");
            if (arg("--save", "") is { Length: > 0 } dir) SaveGame.Save(w, Path.Combine(dir, $"faith_{god}_{seeds[i]}.sav"));
        });
        return 0;
    }

    /// <summary>"SimRunner chair": lets every rule of the empty chair run over many years, beside the same worlds without it.</summary>
    public static int Decrees(Content content, Func<string, string, string> arg)
    {
        var range = arg("--seeds", "1-2").Split('-').Select(int.Parse).ToArray();
        int years = int.Parse(arg("--years", "10"));
        string only = arg("--only", "");
        var all = new[] { "" }.Concat(content.Decrees.Select(d => d.Id)).Where(id => only == "" || only.Split(',').Contains(id == "" ? "none" : id));
        var runs = all.SelectMany(id => Enumerable.Range(range[0], range[^1] - range[0] + 1).Select(seed => (Id: id, Seed: seed))).ToArray();
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(runs, true), new ParallelOptions { MaxDegreeOfParallelism = int.Parse(arg("--jobs", "3")) }, run =>
        {
            var rules = WorldRules.Usual;
            (rules.Size, rules.Law, rules.ChairOff) = (FloorSize.Normal, "none", true);
            var w = new World(content, (ulong)run.Seed, arg("--world", "dungeon"), rules);
            long year = (long)w.Def.DaysPerYear * w.Def.TicksPerDay;
            while (w.TickCount < year) w.Tick();
            if (run.Id != "") w.SitDown(w.Creatures.Where(c => c.Alive && c.Person == null).OrderByDescending(c => c.TotalLevel).First(), content.Decrees.Find(d => d.Id == run.Id)!);
            var (count, undead, folk, guild, days, least) = (0.0, 0.0, 0.0, 0.0, 0, int.MaxValue);
            int fallen = w.Town?.Fallen ?? 0;
            while (w.TickCount < years * year)
            {
                w.Tick();
                if (w.TickCount % w.Def.TicksPerDay != 0) continue;
                int monsters = w.Creatures.Count(c => c.Person == null);
                (count, undead, folk, guild, days, least) = (count + monsters, undead + w.Creatures.Count(c => c.Species.Undead), folk + (w.Town?.Folk.Count ?? 0), guild + w.Creatures.Count(c => c.Person is { Job: "" }), days + 1, Math.Min(least, monsters));
            }
            var living = w.Creatures.Where(c => c.Person == null).GroupBy(c => c.Species.Lineage).ToList();
            string broken = GodTests.Broken(w);
            Console.WriteLine($"{(run.Id == "" ? "none" : run.Id),-16} seed {run.Seed,2}: monsters {count / days,5:0} on average, least {least,5}, now {w.Creatures.Count(c => c.Person == null),5} | lineages {living.Count,2}, largest {living.Max(g => g.Count()) * 100 / Math.Max(1, living.Sum(g => g.Count())),3}% {living.MaxBy(g => g.Count())!.Key} | undead {undead / days,4:0} | citizens {folk / days,4:0}, guild {guild / days,3:0}, fallen {(w.Town?.Fallen ?? 0) - fallen,4} | best {w.Creatures.Max(c => c.TotalLevel),3}, tier 3+ {w.Creatures.Count(c => c.Species.Tier >= 3),3} | prosperity {w.Town?.Prosperity:0.0} {(broken == "" ? "" : "BROKEN " + broken)}");
        });
        return 0;
    }
}
