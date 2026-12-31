using IsekaiSim;

/// <summary>Special places, moods, and finding things.</summary>
static class PlaceTests
{
    public static IEnumerable<Action> All(string dataDir, Action<bool, string> check)
    {
        yield return () => Rooms(dataDir, check);
        yield return () => Building(dataDir, check);
        yield return () => Rules(dataDir, check);
        yield return () => Weather(dataDir, check);
        yield return () => Wishes(dataDir, check);
        yield return () => Tales(dataDir, check);
    }

    private static void Run(World w, int ticks) { for (int i = 0; i < ticks; i++) w.Tick(); }

    private static void Rooms(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        int all = 0, kinds = 0;
        string broken = "";
        var seen = new HashSet<string>();
        for (ulong seed = 501; seed < 507; seed++)
        {
            var w = new World(content, seed, "dungeon");
            all += w.Places.Count;
            foreach (var p in w.Places)
            {
                seen.Add(p.Def.Id);
                if (p.Tiles.Any(t => w.Rock[t])) broken = $"{p.Name} is partly rock";
                if (p.Tiles.Any(t => w.PlaceAt(t) != p)) broken = $"{p.Name} is not where it says";
                if (w.FloorNumber(w.FloorOf(p.Y)) < p.Def.FromFloor) broken = $"{p.Name} is too far up";
            }
            if (GodTests.Broken(w) is { Length: > 0 } b) broken = b;
        }
        kinds = seen.Count;
        check(broken == "" && all >= 6 * 6, $"places: new dungeons have them, {all} in six worlds of {kinds} kinds {broken}");
        check(kinds >= 12, $"places: worlds are different ({string.Join(", ", seen.Take(8))})");
    }

    private static void Building(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 511, "dungeon") { Almighty = true };
        Run(w, 300);
        var rng = new Rng(5);
        int built = 0;
        foreach (var def in content.Places)
            for (int i = 0; i < 40; i++)
            {
                int x = rng.Next(w.W), y = rng.Between(w.FloorHeight, w.Floors.Count * w.FloorHeight - 1);
                if (!w.MakePlace(x, y, def.Id).Done) continue;
                built++;
                break;
            }
        string broken = GodTests.Broken(w);
        check(built >= content.Places.Count - 4 && broken == "", $"places: a god can build them into a living dungeon ({built} of {content.Places.Count}) {broken}");
        Run(w, 3 * 600);
        broken = GodTests.Broken(w);
        check(broken == "" && w.Places.Sum(p => p.Visits) > 100, $"places: creatures walk through them ({w.Places.Sum(p => p.Visits)} visits) {broken}");
        string file = Path.Combine(Path.GetTempPath(), "isekai_places_" + Guid.NewGuid().ToString("N"));
        try
        {
            SaveGame.Save(w, file);
            var again = SaveGame.Load(content, file);
            check(again.Places.Count == w.Places.Count && again.Places.Zip(w.Places).All(p => p.First.Name == p.Second.Name && p.First.Tiles.SequenceEqual(p.Second.Tiles) && p.First.Story.Count == p.Second.Story.Count), "places: a save keeps them with their stories");
            Run(w, 900);
            Run(again, 900);
            check(again.Fingerprint() == w.Fingerprint(), "places: and the world goes on in the same way");
        }
        finally { File.Delete(file); }
    }

    private static Place? Make(World w, string id)
    {
        for (int x = 12; x < w.W - 12; x += 7)
            for (int y = w.FloorHeight * 2 + 12; y < w.FloorHeight * 5 - 12; y += 7)
                if (w.MakePlace(x, y, id).Done) return w.Places[^1];
        return null;
    }

    private static void Rules(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 517, "dungeon") { Almighty = true };
        Run(w, 10);
        // Hunter and prey on the same meadow.
        var meadow = Make(w, "truce_stone")!;
        w.Unmake(meadow.X, meadow.Y, 12, "");
        w.CreateBeing(new Blueprint { Species = "wolf", Name = "Calm Wolf", Level = 5 }, meadow.X, meadow.Y);
        w.CreateBeing(new Blueprint { Species = "rabbit", Name = "Calm Rabbit" }, meadow.X + 1, meadow.Y);
        w.Tick();
        var (wolf, rabbit) = (w.Creatures.Find(c => c.Name == "Calm Wolf")!, w.Creatures.Find(c => c.Name == "Calm Rabbit")!);
        bool hunted = false;
        for (int i = 0; i < 300; i++)
        {
            (wolf.X, wolf.Y, rabbit.X, rabbit.Y) = (meadow.X, meadow.Y, meadow.X + 1, meadow.Y);
            wolf.Energy = wolf.MaxEnergy * 0.2;
            w.Tick();
            hunted |= wolf.Target == rabbit || !rabbit.Alive;
        }
        check(!hunted, "places: nobody hunts at the truce stone, not even the hungry");

        var spring = Make(w, "warm_spring")!;
        w.CreateBeing(new Blueprint { Species = "bear", Name = "Wet Bear", Level = 5 }, spring.X, spring.Y);
        w.Tick();
        var bear = w.Creatures.Find(c => c.Name == "Wet Bear")!;
        bear.Hp = bear.MaxHp * 0.2;
        for (int i = 0; i < 400 && bear.Alive; i++) { (bear.X, bear.Y) = (spring.X, spring.Y); w.Tick(); }
        check(bear.Alive && bear.Hp > bear.MaxHp * 0.7, $"places: a warm spring heals ({bear.Hp / bear.MaxHp:P0})");
        check(bear.Place == spring && bear.Mod(Stat.Regeneration) > 1, "places: whoever is inside feels it");

        var altar = Make(w, "hungry_altar")!;
        int before = altar.Story.Count;
        for (int i = 0; i < 14; i++)
        {
            w.CreateBeing(new Blueprint { Species = "goblin", Name = $"Offering {i}", Level = 10 }, altar.X, altar.Y);
            w.Tick();
            if (w.Creatures.Find(c => c.Name == $"Offering {i}") is { } o) { (o.X, o.Y) = (altar.X, altar.Y); o.Hp = 0.01; o.Energy = 0; }
            Run(w, 3);
        }
        check(altar.Story.Count > before, $"places: an altar counts, and answers ({altar.Story.LastOrDefault().Text})");

        var forge = Make(w, "cold_forge")!;
        w.CreateBeing(new Blueprint { Species = "hobgoblin", Name = "Tired Smith", Level = 8, Items = [new BlueprintItem { Id = content.Items.First(i => i.Slot == ItemSlot.Weapon).Id }] }, forge.X, forge.Y);
        w.Tick();
        var smith = w.Creatures.Find(c => c.Name == "Tired Smith");
        if (smith is { Items.Count: > 0 })
        {
            smith.Items[0].Condition = 0.2;
            for (int i = 0; i < 400 && smith.Alive; i++) { (smith.X, smith.Y) = (forge.X, forge.Y); w.Tick(); }
            check(smith.Items.Count > 0 && smith.Items[0].Condition > 0.7, "places: a forge mends what is carried in");
        }
        check(w.WorthWatching() is { Count: > 3 } list && list.Select(e => e.Who).Distinct().Count() == list.Count, "finding: the world knows who is worth a visit");
        check(w.Creatures.All(c => w.Portrait(c) is { Length: > 8 } text && !text.Contains("  ") && !text.Contains("..")), "finding: everybody can be described");
    }

    private static void Wishes(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 531, "dungeon");
        Run(w, 5 * 600);
        var seen = new HashSet<AimKind>();
        string broken = "";
        for (int i = 0; i < 90 && (i < 40 || seen.Count < 6); i++)
        {
            w.Core!.Mana = 60000;
            if (!w.Inspire()) continue;
            seen.Add(w.Aim!.Kind);
            Run(w, 600);
            if (GodTests.Broken(w) is { Length: > 0 } b) { broken = b; break; }
        }
        check(seen.Count >= 6 && broken == "", $"wishes: a core wants different things ({string.Join(", ", seen)}) {broken}");
        for (int i = 0; i < 90 * 600 && w.AimsReached == 0; i++) { if (w.Core == null) break; w.Core.Mana = Math.Max(w.Core.Mana, 20000); if (w.Aim == null && i % 6000 == 0) w.Inspire(); w.Tick(); }
        check(w.AimsReached > 0 && GodTests.Broken(w) == "", $"wishes: and some come true ({w.AimsReached}, {w.AimsFailed} did not)");
    }

    /// <summary>Stories, the dead, and sentences that nobody should ever read.</summary>
    private static void Tales(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var worlds = new[] { 541, 547 }.Select(seed => new World(content, (ulong)seed, "dungeon")).ToArray();
        Parallel.ForEach(worlds, w => Run(w, 100 * 600));
        check(worlds.All(w => w.Dead.Count > 5) && worlds.All(w => w.Dead.Values.All(e => e.FullName != "" && e.End != "" && e.Died >= e.Born)), $"stories: the dead are not forgotten ({string.Join(" and ", worlds.Select(w => w.Dead.Count))})");
        check(worlds.Sum(w => w.Sagas.Count) >= 3 && worlds.All(w => w.Sagas.All(s => s.Title != "" && w.TellSaga(s) is { Count: > 0 } told && told.All(p => p.Trim() != ""))), $"stories: the world tells its own ({string.Join(", ", worlds.SelectMany(w => w.Sagas).Take(4).Select(s => s.Title))})");
        check(worlds.All(w => w.Sagas.Count(s => s.Open) <= 10), "stories: only so many at once");
        var great = worlds.SelectMany(w => w.Chronicle.Where(e => e.Importance >= Importance.Major)).Count() / worlds.Sum(w => 2.5);
        check(great < 110, $"stories: great events stay rare ({great:0} a year)");
        // Broken English shows itself in patterns.
        var wrong = new System.Text.RegularExpressions.Regex(@"\b1 (days|monsters|adventurers|creatures|years|levels|lives)\b|\b(?!1[123]th)\d*(1th|2th|3th)\b|\b(foxs|deers|wolfs|mouses|larvas|shamen|itselves)\b| an [bcdfgjklmnpqrstvwz]\w+ | a [aeio]\w+ | the the |  |\{\d|\.\.| ,|the The ", System.Text.RegularExpressions.RegexOptions.None);
        var texts = worlds.SelectMany(w => w.Chronicle.Select(e => e.Text).Concat(w.Creatures.SelectMany(c => c.LifeLog.Select(l => l.Text))).Concat(w.Sagas.SelectMany(w.TellSaga))).ToList();
        var bad = texts.Where(x => wrong.IsMatch(x) && !x.Contains(" a one") && !x.Contains(" a uni")).Distinct().Take(6).ToList();
        check(bad.Count == 0, $"stories: {texts.Count} sentences without broken English{(bad.Count > 0 ? ": " + string.Join(" | ", bad) : "")}");
        var (who, why) = worlds[0].SomebodyToFollow(1) ?? default;
        check(who is { Alive: true } && why.Length > 10, $"stories: somebody to follow ({why})");
    }

    private static void Weather(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 523, "dungeon");
        Run(w, 600);
        string broken = "";
        foreach (var m in content.Moods)
        {
            if (!w.CallMood(m.Id, 2).Done) broken = $"{m.Name} does not come";
            Run(w, 60);
            if (w.MoodOf(2)?.Def != m) broken = $"{m.Name} is gone at once";
            var someone = w.Creatures.Find(c => c.Alive && w.FloorOf(c.Y) == 2 && !c.Hidden && c.Goal != Goal.Rest);
            if (someone != null && someone.Mood != m && broken == "") broken = $"{someone.FullName} does not feel {m.Name}";
            if (GodTests.Broken(w) is { Length: > 0 } b) broken = $"{m.Name}: {b}";
        }
        check(broken == "", $"moods: all {content.Moods.Count} can come over a floor {broken}");
        Run(w, 12 * 600);
        Run(w, 600 - (int)(w.TickCount % 600)); // they are taken away at the end of a day
        check(w.Moods.All(m => m.Until > w.TickCount) && GodTests.Broken(w) == "", $"moods: they end by themselves {GodTests.Broken(w)}");
        // By itself, over two years.
        var own = new World(content, 527, "dungeon");
        Run(own, 80 * 600);
        check(own.MoodCount.Count >= 3, $"moods: they come by themselves ({string.Join(", ", own.MoodCount.Keys)})");
        check(own.Places.Count(p => p.FoundBy != "") >= 3, $"places: adventurers find them ({own.Places.Count(p => p.FoundBy != "")} of {own.Places.Count})");
    }
}
