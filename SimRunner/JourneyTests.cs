using IsekaiSim;

/// <summary>Rivals, expeditions and promises.</summary>
static class JourneyTests
{
    public static IEnumerable<Action> All(string dataDir, Action<bool, string> check)
    {
        yield return () => Rivals(dataDir, check);
        yield return () => Expeditions(dataDir, check);
        yield return () => Promises(dataDir, check);
        yield return () => Without(dataDir, check);
        yield return () => Dreams(dataDir, check);
    }

    private static void Run(World w, int ticks) { for (int i = 0; i < ticks; i++) w.Tick(); }

    private static Creature Place(World w, string species, int level, int seed)
    {
        var rng = new Rng((ulong)seed);
        for (int i = 0; i < 4000; i++)
        {
            int x = rng.Next(w.W), y = rng.Between(w.FloorHeight, 2 * w.FloorHeight - 1), before = w.Creatures.Count;
            if (w.CreateCreature(species, x, y, level).Done && w.Creatures.Count > before) return w.Creatures[^1];
        }
        throw new InvalidOperationException("no room for " + species);
    }

    private static void Rivals(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 901, "dungeon") { Almighty = true };
        Creature a = Place(w, "goblin", 6, 1), b = Place(w, "wolf", 6, 2);
        var r = w.BecomeRivals(a, b);
        check(r is { Bouts: 1 } && w.RivalryOf(a) == r && w.RivalryOf(b) == r && World.Score(r, a.Id) == "1 to 0" && World.Score(r, b.Id) == "0 to 1", "rivals: the first fight is counted, and both know the score");
        check(a.LifeLog.Exists(l => l.Text.Contains(b.Name)) && w.BecomeRivals(a, Place(w, "goblin", 3, 3)) == null, "rivals: one at a time");
        string file = Path.Combine(Path.GetTempPath(), $"rivals{Environment.ProcessId}.isekai");
        SaveGame.Save(w, file);
        var again = SaveGame.Load(w.Content, file);
        File.Delete(file);
        check(again.Rivalries.Count == 1 && again.Creatures.Find(c => c.Id == a.Id) is { } copy && again.RivalryOf(copy)?.OtherName(copy.Id) == b.Name, "rivals: a saved world remembers them");
        w.Slay(b, a);
        check(r!.Ended.Contains(a.Name) && a.RivalId == 0 && w.RivalryOf(a) == null, $"rivals: death ends it ({r.Ended})");

        // And they come about by themselves.
        int made = 0, again2 = 0, over = 0;
        string wrong = "";
        for (ulong seed = 911; seed < 914; seed++)
        {
            var o = new World(w.Content, seed, "dungeon");
            Run(o, 110 * 600);
            made += o.RivalsMade;
            again2 += o.Rivalries.Count(x => x.Bouts > 1);
            over += o.Rivalries.Count(x => x.Ended != "");
            foreach (var c in o.Creatures) if (c.RivalId > 0 && o.RivalryOf(c) == null) wrong = $"{c.Name} has a rival who does not know it";
        }
        check(made >= 6 && again2 >= 2 && over > 0 && wrong == "", $"rivals: {made} pairs in three worlds and three years, {again2} have met again, {over} are over {wrong}");
    }

    private static void Dreams(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 971, "dungeon");
        Run(w, 600);
        int dreamt = 0;
        var before = (int[])w.Biome.Clone();
        for (int i = 0; i < 12; i++) { w.ChangeCoreMana(8000); if (w.DreamLand()) dreamt++; }
        int changed = Enumerable.Range(0, before.Length).Count(i => before[i] != w.Biome[i]), town = Enumerable.Range(0, w.W * w.FloorHeight).Count(i => before[i] != w.Biome[i]);
        string broken = GodTests.Broken(w);
        Run(w, 3 * 600);
        check(dreamt >= 8 && changed > 400 && town == 0 && broken == "" && w.Creatures.Count > 100, $"dreams: the land follows the core ({dreamt} dreams, {changed} tiles) {broken}");
    }

    /// <summary>The same world twice, once with a god in it.</summary>
    private static void Without(string dataDir, Action<bool, string> check)
    {
        // The question only has an answer if the one who is struck would have lived. Where it would have died a little later anyway, the next world is asked.
        for (ulong seed = 961; seed < 971; seed++) if (Without(dataDir, check, seed, last: seed == 970)) return;
    }

    private static bool Without(string dataDir, Action<bool, string> check, ulong seed, bool last)
    {
        var w = new World(Content.Load(dataDir), seed, "dungeon");
        Run(w, 30 * 600);
        var hit = w.Creatures.Where(c => c.Person == null && c.Notable).MaxBy(c => c.TotalLevel)!;
        w.Watched.Add(hit.Id); // whoever strikes somebody keeps an eye on them, and only the most important differences are told
        string file = Path.Combine(Path.GetTempPath(), $"without{Environment.ProcessId}.isekai");
        SaveGame.Save(w, file);
        World alone = SaveGame.Load(w.Content, file), same = SaveGame.Load(w.Content, file);
        File.Delete(file);
        long since = w.TickCount;
        w.Smite(hit.X, hit.Y, 2, 400);
        Run(alone, 40 * 600);
        if (!last && !alone.Creatures.Exists(c => c.Id == hit.Id && c.Alive)) return false;
        foreach (var o in new[] { w, same }) Run(o, 40 * 600);
        check(Glance.Compare(Glance.Of(alone), Glance.Of(same), since).Count == 0, "without you: the same world is the same world");
        var found = Glance.Compare(Glance.Of(w), Glance.Of(alone), since);
        check(found.Count >= 3 && found.Any(f => f.Contains(hit.Name)) && !found.Any(f => f.Contains('{') || f.EndsWith('.') || char.IsLower(f[0])), $"without you: {found.Count} things would be different ({string.Join(" / ", found.Take(4))})");
        return true;
    }

    private static void Expeditions(string dataDir, Action<bool, string> check)
    {
        int sent = 0, ended = 0, home = 0, lost = 0;
        string wrong = "";
        for (ulong seed = 921; seed < 924; seed++)
        {
            var w = new World(Content.Load(dataDir), seed, "dungeon");
            Run(w, 160 * 600);
            foreach (var e in w.Expeditions)
            {
                sent++;
                home += e.Home.Count;
                lost += e.Lost.Count;
                if (e.Crew.Count != e.Faces.Count || e.Crew.Count < 3 || e.Way.Count == 0 || e.Aim == "" || e.Inn == "" || e.Behind == "") wrong = $"{e.Name} is incomplete";
                if (e.Open) { if (e != w.Expeditions[^1]) wrong = $"{e.Name} never ends"; continue; }
                ended++;
                if (e.Result == "" || e.Home.Intersect(e.Lost).Any()) wrong = $"{e.Name} does not know how it ended";
                if (e.Way.Any(l => l.Text.Contains('{') || l.Text.EndsWith('.') || l.Text == "" || char.IsLower(l.Text[0]))) wrong = $"{e.Name}: {e.Way.First(l => l.Text.Contains('{') || l.Text.EndsWith('.') || l.Text == "" || char.IsLower(l.Text[0])).Text}";
            }
        }
        check(sent >= 3 && ended >= 2 && home > 0 && wrong == "", $"expeditions: {sent} in three worlds and four years, {home} people came home, {lost} did not {wrong}");
    }

    private static void Promises(string dataDir, Action<bool, string> check)
    {
        var w = new World(Content.Load(dataDir), 931, "dungeon") { Almighty = true };
        Creature a = Place(w, "goblin", 3, 4), b = Place(w, "wolf", 9, 5);
        var given = w.MakePromise(PromiseKind.Winter, a);
        check(given.Done && a.Promised && w.OpenPromise?.Who == a.Id && !w.MakePromise(PromiseKind.Winter, b).Done, $"promises: one a year ({given.Text})");
        int bent = 0;
        for (int day = 0; day < 36 && a.Alive; day++)
        {
            a.Energy = Math.Min(a.Energy, day % 9 == 8 ? 0 : a.Energy);
            Run(w, 600);
            bent = w.Promises[0].Bent;
        }
        check(a.Alive || bent >= 6 || a.LifespanTicks < w.TickCount - a.BirthTick, $"promises: whoever has your word does not die easily (luck was bent {bent} times)");
        Run(w, 6 * 600);
        check(w.OpenPromise == null && w.Promises[0].Outcome != "" && w.NextPromise == 0, $"promises: after a year it is over, and the next one is possible ({w.Promises[0].Outcome})");
        check(!w.Chronicle.Exists(e => e.Text.Contains("promise", StringComparison.OrdinalIgnoreCase)), "promises: the chronicle never says whose word it was");

        // A gift for a child.
        bool gift = false;
        // Most slimes live for two days only, promise or not: it takes about six worlds until one of them is a mother in time.
        for (int i = 0; i < 24 && !gift; i++)
        {
            var o = new World(w.Content, 941 + (ulong)i, "dungeon");
            var mother = o.Creatures.Where(c => c.Species.Id == "slime" && c.Alive).FirstOrDefault();
            if (mother == null || !o.MakePromise(PromiseKind.Gift, mother).Done) continue;
            for (int day = 0; day < 60 && o.OpenPromise != null; day++) Run(o, 600);
            gift = o.Promises[0].Kept;
        }
        check(gift, "promises: a child was born with a gift");

        // Two who will meet.
        bool met = false;
        for (int i = 0; i < 5 && !met; i++)
        {
            var o = new World(w.Content, 951 + (ulong)i, "dungeon") { Almighty = true };
            Creature x = Place(o, "goblin", 6, 6 + i), y = Place(o, "wolf", 6, 40 + i);
            if (o.BecomeRivals(x, y) == null || !o.MakePromise(PromiseKind.Enemy, x).Done) continue;
            for (int day = 0; day < 40 && o.OpenPromise != null; day++) Run(o, 600);
            met = o.Promises[0].Kept;
        }
        check(met, "promises: two enemies have met");
    }
}
