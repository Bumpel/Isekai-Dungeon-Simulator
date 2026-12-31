namespace IsekaiSim;

public enum Importance { Minor, Normal, Major, Historic }
public sealed record ChronicleEntry(long Tick, Importance Importance, string Text, int CreatureId);

/// <summary>One cave and everything living in it. Knows nothing about graphics or input.</summary>
public sealed partial class World
{
    public Content Content { get; private set; }
    public WorldDef Def { get; private set; }
    public ulong Seed { get; }
    public Rng Rng { get; }
    public int W => Def.Width;
    /// <summary>Rows of all floors together. See World.Floors.cs.</summary>
    public int H => Def.Height * Math.Max(1, Floors.Count);
    public long TickCount { get; private set; }

    public bool[] Rock { get; private set; } = [];
    public float[] Mana { get; private set; } = [];
    public float[] Moss { get; private set; } = [];
    public bool[] Burrow { get; private set; } = [];
    public List<int> BurrowTiles { get; } = [];
    private int[] _burrowUse = [];
    public List<Creature> Creatures { get; } = [];
    public List<Corpse> Corpses { get; } = [];
    public List<ChronicleEntry> Chronicle { get; } = [];
    /// <summary>One row per day, one column per species.</summary>
    public List<int[]> History { get; } = [];
    public int[] Population { get; private set; }
    /// <summary>Counts such as "rat: starvation".</summary>
    public Dictionary<string, int> DeathCauses { get; } = [];
    public int TotalBorn { get; private set; }
    /// <summary>Food value of corpses by who ate them, plus "rotted".</summary>
    public Dictionary<string, double> CorpseStats { get; } = [];

    private readonly List<Creature> _newborn = [];
    private int _savedWidth;
    private int[] _recordLevel;
    private readonly HashSet<string> _usedNames = [];
    private int _nextId = 1;

    public double Day => TickCount / (double)Def.TicksPerDay;
    public string DateText(long tick)
    {
        long day = tick / Def.TicksPerDay;
        return $"Year {day / Def.DaysPerYear + 1}, Day {day % Def.DaysPerYear + 1}";
    }

    public World(Content content, ulong seed, string worldId = "cave", WorldRules? rules = null)
    {
        _rules = rules;
        Content = content;
        Def = Sized(content.Worlds[worldId], Rules.Size);
        _savedWidth = Def.Width;
        _told["life begins"] = 1;
        Seed = seed;
        Rng = new Rng(seed);
        ChooseLineages();
        ChooseLaw();
        Population = new int[content.Species.Count];
        _recordLevel = new int[content.Species.Count];
        Generate();
        Record(Importance.Historic, Core != null ? "A dungeon core has awoken deep below, and with it everything that slept there" : "A cave rich in mana has formed. Life begins");
        int Beginners(SpeciesDef s, int z) => StartNumber(s, Floors[z].Def.StartCounts.GetValueOrDefault(s.Id, Def.Floors.Count == 0 ? s.StartCount : 0));
        MeasureCrowd(s => Enumerable.Range(0, Floors.Count).Sum(z => Beginners(s, z)));
        foreach (var s in content.Species)
            for (int z = 0; z < Floors.Count; z++)
                for (int i = Thinned(s, Beginners(s, z)); i > 0; i--) SpawnFirst(s, z);
        // Species that no floor mentions, for example from mods, appear on random floors.
        if (Def.Floors.Count > 0)
            foreach (var s in content.Species.Where(s => !Def.Floors.Exists(f => f.StartCounts.ContainsKey(s.Id))))
                for (int i = StartNumber(s, s.StartCount); i > 0; i--) SpawnFirst(s, Rng.Next(Floors.Count));
        foreach (var p in Places) PutGuards(p);
        foreach (var queen in _newborn.Where(c => c.Species.Colony != null).ToList()) FoundFirstColony(queen);
        SettleTown();
        FoundStartingBloodlines();
        FlushNewborn();
        if (Law.Name != "") Record(Importance.Major, $"{Law.Name}. {Law.Text.TrimEnd('.')}");
        MeasureMana();
        CountPopulation();
        History.Add((int[])Population.Clone());
    }

    public void Tick()
    {
        TickCount++;
        Bolts.RemoveAll(b => TickCount - b.Tick > 6);
        RebuildBuckets();
        GodTick();
        GrowMoss();
        foreach (var c in Creatures)
            if (c.Alive) Update(c);
        UpdateCorpses();
        TownTick();
        foreach (var c in Creatures)
        {
            if (c.Alive) continue;
            // The dead let go of the living, so that nobody is kept in memory forever.
            c.Target = c.LastAttacker = c.Poisoner = c.PendingFather = c.Master = c.Contract = null;
            c.TargetCorpse = null;
            c.Path = null;
            if (c.Duel is { } duel) EndDuel(duel, duel.Challenger == c ? duel.Holder : duel.Challenger, "killed");
        }
        Creatures.RemoveAll(c => !c.Alive);
        FlushNewborn();
        if (TickCount % PlaceBeat == 0) PlacesTurn();
        if (TickCount % 100 == 0) { DefendCore(); ExpeditionTurn(); FixedTurn(); SchoolTurn(); }
        if (TickCount % Def.TicksPerDay == 0) EndDay();
    }

    private void EndDay()
    {
        CountPopulation();
        CountElements();
        CountCrowds();
        History.Add((int[])Population.Clone());
        foreach (var (id, members) in Content.Lineages)
        {
            if (members.Sum(s => Population[s.Index]) > 0 || members.Sum(s => History[^2][s.Index]) == 0) continue;
            if (members[0].Undead) Record(News("dead rest", 2), "The last undead has fallen. The dead rest again");
            else if (members[0].Lineage != "people" && IsNative(members[0]) && !members.Exists(m => m.Forms != null)) Record(News("gone any", 3, Importance.Historic, News($"gone {id}", 1, Importance.Normal, Importance.Minor)), $"The last {id.Replace('_', ' ')} has died. The species is extinct here{(Core != null && _told.GetValueOrDefault($"gone {id}") > 1 ? ", for now" : "")}");
        }
        CountBloodlines();
        RuleDay();
        ColonyDay();
        FadeCores();
        FadeItems();
        ItemDay();
        CoreDay();
        AimDay();
        DreamDay();
        FadingDay();
        DuelDay();
        OriginDay();
        MemoryDay();
        RivalDay();
        PromiseDay();
        CrownDay();
        NextLives();
        StoryDay();
        StrangerDay();
        DealingsDay();
        RarityDay();
        HeartsDay();
        TurnsDay();
        WaveDay();
        WaystoneDay();
        OldWorldsDay();
        MoodDay();
        EchoDay();
        SagaDay();
        AgeDay();
        SpiritDay();
        CustomsDay();
        NewcomerDay();
        LarderDay();
        SystemDay();
        TownDay();
        CreedDay();
        TruthDay();
        ChairDay();
        CardDay();
        TripDay();
        MapDay();
        BetDay();
        FixedDay();
        SchoolDay();
        PaperDay();
        WandererDay();
    }

    /// <summary>In some places newcomers drift in from outside when a kind has become rare.</summary>
    private void WandererDay()
    {
        foreach (var (id, chance) in Def.Wanderers)
        {
            if (Content.Species.Find(s => s.Id == id) is not { } s || Creatures.Count(c => c.Species.Lineage == s.Lineage) >= 8 || !Rng.Chance(chance)) continue;
            int tile = RandomOpen(RandomDungeonFloor());
            for (int i = 0; i < 30 && KindAt(tile) is { UndeadHarmPerDay: <= 0.3 }; i++) tile = RandomOpen(RandomDungeonFloor()); // they come by the safest way
            for (int i = 0; i < 2; i++) { var c = Spawn(s, tile, special: false, female: i == 0); c.LifeLog.Clear(); c.Log(TickCount, "Wandered in from outside"); }
        }
    }

    private void CountPopulation()
    {
        Array.Clear(Population);
        foreach (var c in Creatures) Population[c.Species.Index]++;
    }

    /// <summary>What has happened often enough is no news any more: the first times are great events, later ones are only noted.</summary>
    private Importance News(string kind, int times, Importance great = Importance.Major, Importance later = Importance.Normal)
    {
        int told = _told[kind] = _told.GetValueOrDefault(kind) + 1;
        return told <= times ? great : later;
    }
    private readonly Dictionary<string, int> _told = [];
    /// <summary>The highest total level that has been news.</summary>
    private int _farthest;
    /// <summary>The total level of the thirtieth strongest. Whoever is above it is known everywhere, and the death of such a being is news.</summary>
    private double _fame;

    public void Record(Importance importance, string text, Creature? c = null)
    {
        importance = Weigh(importance, text, c);
        bool nobody = c != null && Has(c, SkillRule.SideCharacter); // a side character: the chronicle does not know who that was
        Chronicle.Add(new ChronicleEntry(TickCount, importance, nobody ? Somebody(c!, text) : text, c?.Id ?? -1));
        c?.Log(TickCount, text);
        if (!nobody) Weave(importance, text, c);
        if (c != null && CurrentExpedition is { } way) Report(way, text, c);
        if (Chronicle.Count > 6000)
        {
            // Forget the oldest unimportant half; history keeps what mattered.
            int half = Chronicle.Count / 2;
            var kept = Chronicle.Take(half).Where(e => e.Importance >= Importance.Major).ToList();
            kept.AddRange(Chronicle.Skip(half));
            Chronicle.Clear();
            Chronicle.AddRange(kept);
        }
    }

    /// <summary>A number that is equal only if two worlds are in the same state. Used by tests.</summary>
    public ulong Fingerprint()
    {
        ulong h = Rng.State ^ (ulong)TickCount;
        void Mix(ulong v) { h ^= v; h *= 1099511628211UL; }
        foreach (var c in Creatures)
        {
            Mix((ulong)c.Id); Mix((ulong)(c.Y * W + c.X));
            Mix(BitConverter.DoubleToUInt64Bits(c.Energy)); Mix(BitConverter.DoubleToUInt64Bits(c.Hp));
        }
        foreach (var m in Moss) Mix(BitConverter.SingleToUInt32Bits(m));
        if (Town == null) return h;
        foreach (var c in Town.Folk) { Mix((ulong)c.Id); Mix((ulong)(c.Y * W + c.X)); }
        foreach (var a in Town.Animals) Mix((ulong)(a.Y * W + a.X));
        foreach (var b in Town.Buildings) Mix((ulong)((b.DoorY * W + b.DoorX) * 256 + (int)b.State * 16 + b.Style));
        for (int i = 0; i < W * FloorHeight; i++) Mix((ulong)Surface[i]);
        return h;
    }

    // ---- Terrain ----

    private void Generate()
    {
        if (Def.Floors.Count == 0) AddFloor(new FloorDef { Name = Def.Name, StartCounts = Def.StartCounts });
        foreach (var f in Def.Floors) AddFloor(f);
        if (Town is { Plan: null }) LayOutTown();
        PlaceCore();
    }

    private bool IsEdge(int x, int y) => x <= 0 || y <= 0 || x >= W - 1 || y >= FloorHeight - 1;

    private bool[] Smooth(bool[] rock)
    {
        var next = new bool[rock.Length];
        for (int y = 0; y < FloorHeight; y++)
            for (int x = 0; x < W; x++)
            {
                if (IsEdge(x, y)) { next[y * W + x] = true; continue; }
                int around = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (rock[(y + dy) * W + x + dx]) around++;
                next[y * W + x] = around >= 5;
            }
        return next;
    }

    /// <summary>Fills every cave except the largest, so nobody is ever walled in.</summary>
    private int KeepLargestCave(bool[] rock)
    {
        var label = new int[rock.Length];
        var stack = new Stack<int>();
        int best = 0, bestSize = 0, current = 0;
        for (int i = 0; i < rock.Length; i++)
        {
            if (rock[i] || label[i] != 0) continue;
            label[i] = ++current;
            int size = 0;
            stack.Push(i);
            while (stack.Count > 0)
            {
                int p = stack.Pop();
                size++;
                foreach (int q in (ReadOnlySpan<int>)[p - 1, p + 1, p - W, p + W])
                    if (!rock[q] && label[q] == 0) { label[q] = current; stack.Push(q); }
            }
            if (size > bestSize) { bestSize = size; best = current; }
        }
        for (int i = 0; i < rock.Length; i++) if (label[i] != best) rock[i] = true;
        return bestSize;
    }

    private const int MossSlices = 60;
    private void GrowMoss()
    {
        // Each tick updates one slice of the map; every tile gets its turn once per MossSlices ticks.
        double dt = MossSlices / (double)Def.TicksPerDay;
        var (moss, rock, spread) = (Moss, Rock, Def.MossSpread);
        int size = W * FloorHeight, floorEnd = 0, z = -1;
        double grow = dt;
        for (int i = (int)(TickCount % MossSlices); i < moss.Length; i += MossSlices)
        {
            while (i >= floorEnd) (z, floorEnd, grow) = (z + 1, floorEnd + size, dt * (1 + WaveAt(z + 1)) * MoodMoss(z + 1) * Law.Moss);
            double m = moss[i];
            if (m >= 1 || rock[i]) continue;
            moss[i] = (float)Math.Min(1, m + grow * _growth[i] * Mana[i] * (m + spread) * (1 - m));
        }
    }

    // ---- Creation, names, death ----

    private Creature Create(SpeciesDef s, int x, int y)
    {
        var c = new Creature
        {
            Id = _nextId++, Species = s, X = x, Y = y, PrevX = x, PrevY = y, Lives = s.Lives,
            BirthTick = TickCount, Female = Rng.Chance(0.5),
            LifespanTicks = (long)(s.LifespanDays * Def.TicksPerDay * (1 + Rng.Bell() * 0.3)),
        };
        c.HomeFloor = y / FloorHeight;
        c.Law = Law;
        c.LifespanTicks = (long)(c.LifespanTicks * Law.Lifespan);
        c.LevelCap = s.LevelCap;
        // An evolved form that appears from nothing is as strong as one that has grown into it.
        if (s.Tier > 0) c.Legacy = 0.35 * s.Tier;
        c.Name = s.NamedAtBirth ? InventName(s) : $"{s.Name} {c.Id}";
        if (s.Book) { c.Name = BookTitles[(int)((uint)(c.Id * 7919) % BookTitles.Length)]; if (!_usedNames.Add(c.Name)) c.Name += ", Volume Two"; }
        if (s.Conceptual || s.Planar) GiveNature(c, y * W + x);
        return c;
    }

    private static readonly string[] BookTitles =
    [
        "Notes on Falling", "What the Moss Said", "A Short History of This Corridor", "Do Not Open", "Forty Ways to Leave a Room", "The Good Knife", "On the Habits of Doors", "Letters to a Slime",
        "The Second Candle", "Everything I Know About Rats", "A Map of Somewhere Else", "Songs for One Hand", "The Quiet Trade", "How to Be Polite to Dragons", "The Long Recipe", "Names I Have Tried",
    ];

    /// <summary>One of several ways to say it, without touching the dice of the world.</summary>
    private string Pun(string[] ways) => ways[(int)((ulong)(TickCount / 7) % (ulong)ways.Length)];

    /// <summary>Not everybody who has killed sixty rats is called the same.</summary>
    private string SlayerName(Creature killer, SpeciesDef victim)
    {
        string many = string.Join(' ', Many(victim).Split(' ').Select(w => w.Capital()));
        string[] ways = [victim.SlayerTitle, victim.SlayerTitle, $"Bane of {many}", $"End of {many}", "Patient", $"Reason {many} Lock Their Doors", "Tireless", "One Who Counts", victim.SlayerTitle];
        return ways[(int)((uint)(killer.Id * 2654435761u >> 8) % ways.Length)];
    }

    private void SpawnFirst(SpeciesDef s, int floor)
    {
        int i = RandomHome(floor, s);
        var c = Create(s, i % W, i / W);
        c.Female = _newborn.Count(o => o.Species == s) % 2 == 0; // both sexes from the start
        c.Genes = Genes.Random(Rng);
        c.Personality = Personality.Random(Rng);
        // Start with mixed ages so they do not all die in the same week.
        c.BirthTick = -(long)(c.LifespanTicks * Rng.Range(0, 0.5));
        c.Level = Math.Min(c.LevelCap, Rng.Between(1, Math.Max(1, Floors[floor].Def.MonsterLevel)));
        UpdateAge(c);
        c.Energy = c.MaxEnergy * Rng.Range(0.6, 1);
        BornSkills(c, null, null);
        c.Hp = c.MaxHp;
        c.Mp = c.MaxMp;
        c.NextBreed = (long)(Rng.NextDouble() * s.Reproduction.CooldownDays * Def.TicksPerDay);
        c.Log(TickCount, "Formed from the mana of the cave");
        _newborn.Add(c);
    }

    private void FlushNewborn()
    {
        // The young of a companion, born in the town.
        if (!StampedeNow) foreach (var n in _newborn) if (n.Person == null && n.Master == null && InTown(n)) n.Stray = true;
        Creatures.AddRange(_newborn);
        TotalBorn += _newborn.Count;
        _newborn.Clear();
    }

    private string InventName(SpeciesDef s)
    {
        if (!Content.Names.TryGetValue(s.NameList, out var list)) return $"{s.Name} {_nextId}";
        string name = "";
        for (int i = 0; i < 20; i++)
        {
            name = Rng.Pick(list.Start) + Rng.Pick(list.End);
            if (_usedNames.Add(name)) return name;
        }
        for (int i = 2; ; i++)
            if (_usedNames.Add($"{name} {Roman(i)}")) return $"{name} {Roman(i)}";
    }

    private static string Roman(int n)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var (v, s) in new[] { (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
            while (n >= v) { sb.Append(s); n -= v; }
        return sb.ToString();
    }

    /// <summary>"a rat", "an ant".</summary>
    private static string A(string name) => name.EndsWith(" Itself", StringComparison.OrdinalIgnoreCase) || name.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? name : ("aeiou".Contains(char.ToLowerInvariant(name[0])) ? "an " : "a ") + name;

    private void Die(Creature c, string cause, Creature? killer = null)
    {
        if (!c.Alive) return;
        if (c.Person is { Resident: true }) { FolkDies(Town!, c, cause); return; } // no part of the food chain
        LeaveBurrow(c);
        if (c.Rules != 0 || c.RuleState != null || c.Bond == Bond.Summoned) RuleDeath(c); // skill rules
        ForgetUnique(c);
        Mourn(c, killer);
        if (c.RivalId != 0) RivalFell(c, killer);
        if (FixedFights.Count > 0) PartnerFell(c, killer);
        if (c.Art != null) PupilFell(c);
        if (c.Species.Lives > 1) LoseLife(c);
        if (c.Master is { } master) { master.Minions--; if (c.Bond == Bond.Contracted) EndContract(c, master); }
        if (c.EvolvingTo != null) c.Log(TickCount, "Died before the evolution was complete");
        foreach (var o in Creatures)
            if (o.Species.LineageIndex == c.Species.LineageIndex && o != c && o.Alive && Dist(o, c) <= 8) o.Deeds[(int)Deed.DeathsWitnessed]++;
        if (c.Colony?.Queen == c) QueenDied(c);
        if (c.IsKeeper) Record(Importance.Major, $"{c.FullName} has fallen. {FloorText(Core?.Keepers.FirstOrDefault(k => k.Value == c) is { Value: not null } post ? post.Key : FloorOf(c.Y)).Capital()} has no master now", c);
        if (c.IsGuardian) Record(Importance.Major, $"{c.FullName}, guardian of the dungeon, has fallen", c);
        if (Core != null) Earn(c.Species.BodyEnergy * c.Maturity * Def.Core!.DeathShare);
        c.DeathTick = TickCount;
        Note(c);
        RecentDeaths += c.Person != null ? 3 : c.Species.BodyEnergy >= 60 ? 1 : 0.02;
        if (c.Notable || c.Person != null) Show("death", c.X, c.Y, c.Attunement);
        string key = $"{c.Species.Lineage}: {cause}";
        DeathCauses[key] = DeathCauses.GetValueOrDefault(key) + 1;
        if (c.Items.Count > 0) Inherit(c, killer); // while everybody still knows who belonged to whom
        if (c.Person != null)
        {
            PersonDied(c, killer);
            c.Items.AddRange(c.Person.Spares); // lies with the rest beside the body
            c.Person.Spares.Clear();
        }
        string text = c.Rejoined ? $"{c.FullName} has found the rest of itself, and is not a part any more" : killer != null ? $"{c.FullName} was killed by {killer.FullName}" : $"{c.FullName} {(cause.StartsWith("a ") || cause.StartsWith("an ") && !cause.StartsWith("an appointment") ? "was killed by" : "died of")} {cause}";
        Record(c.Notable && c.TotalLevel >= Math.Max(7, _fame) || c.Person is { Rank: >= 4 } ? Importance.Major : c.Notable ? Importance.Normal : Importance.Minor, text + (c.Notable && !c.Rejoined ? $" at level {c.TotalLevel}" : ""), c);
        // A click on the entry should lead to someone who can still be watched.
        if (killer != null) Chronicle[^1] = Chronicle[^1] with { CreatureId = killer.Id };
        string how = text.StartsWith(c.FullName) ? text[c.FullName.Length..].Trim() : text;
        Remember(c, how, killer);
        SagaKill(c, killer, how);
        PlacesSeeDeath(c, killer);
        PassCrown(c, killer);
        if (c.Species.Reborn) BurnDown(c);
        if (c.Guest != null) LeaveHost(c);
        if (Rival?.Body == c) EndRival(Rival, $"{c.FullName}, the second heart of the dungeon, has stopped beating. Its floors turn back to the old core");
        if (c.Raid is { } raid) { raid.Members.Remove(c); raid.Lost++; c.Raid = null; }
        if (c.Prisoner != null) SetFree(c.Prisoner, $"{c.Name} is dead, and the door stands open");
        if (c.Captor != null) { c.Captor.Prisoner = null; c.Captor = null; }
        if (c.Items.Count > 0) ThingWalks(c);
        if (c.Concept != null && c.Species.OnlyOne && !c.Rejoined && !c.Unmade) Shatter(c);
        double left = c.Rejoined || c.Unmade ? 0 : c.Species.BodyEnergy * c.Genes.Size * c.Maturity;
        if (left > 0)
            Corpses.Add(new Corpse
            {
                X = c.X, Y = c.Y, Body = c, KillerId = killer?.Id ?? 0, Energy = left, FullEnergy = left,
                Core = c.CoreSize >= 1 ? c.CoreSize : 0, HasPickaxe = c.HasPickaxe,
                SmellTick = TickCount + (long)(Def.SmellDays * Def.TicksPerDay),
                RotTick = TickCount + (long)(Def.CorpseDays * Def.TicksPerDay),
            });
        if (left > 0) _corpsesByFloor[FloorOf(c.Y)].Add(Corpses[^1]);
        if (left > 0) foreach (var (id, count) in c.Bag) Corpses[^1].Bag[id] = count;
        c.Bag.Clear();
        if (c.Items.Count == 0) return;
        if (left > 0) Corpses[^1].Items.AddRange(c.Items);
        else foreach (var item in c.Items) Drop(item, c.X, c.Y);
        foreach (var item in c.Items) { item.Log(TickCount, $"Lost when {c.FullName} died"); item.LastOwner = c.FullName; }
        c.Items.Clear();
    }

    private void GainXp(Creature c, double xp)
    {
        c.Xp += xp * (1 + c.Mod(Stat.Xp)) * (c.RivalId != 0 ? 1.2 : 1); // somebody has to be beaten
        while (c.Level < c.LevelCap && c.Xp >= c.XpToNext)
        {
            c.Xp -= c.XpToNext;
            double hurt = c.MaxHp - c.Hp;
            c.Level++;
            c.Deeds[(int)Deed.Levels]++;
            c.Refresh();
            c.Hp = c.MaxHp - hurt;
            c.Log(TickCount, $"Reached level {c.Level}");
            if (c.TotalLevel >= 5) Show("levelup", c.X, c.Y);
            if (c.Level >= 8) MakeNotable(c, $"reached level {c.Level}");
            if (c.Level > _recordLevel[c.Species.Index] && c.Level % 5 == 0)
            {
                _recordLevel[c.Species.Index] = c.Level;
                // The first of its kind is a note in the margin. Only who goes further than anyone before is talked about.
                bool farthest = c.TotalLevel >= _farthest + 10;
                if (farthest) _farthest = c.TotalLevel;
                Record(farthest ? Importance.Major : c.Level >= 15 ? Importance.Normal : Importance.Minor, $"{c.FullName} is the first {c.Kind.ToLowerInvariant()} to reach level {c.Level}", c);
            }
        }
        if (c.Level >= c.LevelCap) c.Xp = Math.Min(c.Xp, c.XpToNext);
    }

    private void MakeNotable(Creature c, string reason, bool quiet = false)
    {
        if (c.Notable) return;
        c.Notable = true;
        string old = c.Name;
        // Only numbered creatures need a name. The risen keep the one they had in life.
        if (c.Name == $"{c.Species.Name} {c.Id}") c.Name = InventName(c.Species);
        if (quiet) return;
        Record(Importance.Normal, old == c.Name ? $"{c.Name} {reason}. The name is worth remembering"
                                                : $"{old} {reason} and is now called {c.Name}", c);
    }

    private const int TitleKills = 60;
    private void CreditKill(Creature killer, Creature victim)
    {
        killer.Kills++;
        // The dead do not eat. They grow on what they take from the living.
        if (killer.Species.Undead) GainBiomass(killer, victim, 0.6);
        CountWeaponKill(killer, victim);
        if (killer.RuleState != null || victim.RuleState != null) RuleKill(killer, victim); // skill rules
        SettleScores(killer, victim);
        if (victim.Species.Lineage == "dragon" && victim.Species.Tier >= 2) FirstEver(killer, "slay_dragon");
        if (killer.Person != null) GrowIntoTheLie(killer, victim);
        if (killer.Person != null) PersonKilled(killer, victim);
        if (killer.Master is { Alive: true } master && killer.Bond is Bond.Tamed or Bond.Summoned or Bond.Contracted)
        {
            // What a companion does is also the deed of its master.
            GainXp(master, 1 + victim.Species.Attributes.Endurance * 0.15 * victim.Level);
            if (master.Person != null) PersonKilled(master, victim);
        }
        if (killer.Contract is { Alive: true } spirit) GainXp(spirit, 1 + victim.Species.Attributes.Endurance * 0.12 * victim.Level); // it has its share
        if (killer.Colony != null) NoteFood(killer.Colony, victim.X, victim.Y, TickCount + 400);
        killer.Deeds[(int)Deed.Kills]++;
        if (victim.Threat0 > killer.Threat0 * 0.7) killer.Deeds[(int)Deed.StrongKills]++;
        if (killer.Species.LifeDrain > 0) Eat(killer, victim.Species.BodyEnergy * victim.Maturity * killer.Species.LifeDrain);
        string id = victim.Species.Id;
        int n = killer.KillsBySpecies[id] = killer.KillsBySpecies.GetValueOrDefault(id) + 1;
        GainXp(killer, 3 + victim.Species.Attributes.Endurance * 0.4 * (victim.Level + victim.PastLevels * 0.5));
        if (victim.Notable) killer.Log(TickCount, $"Killed {victim.FullName}, level {victim.Level}");
        // Small ones that are everywhere count half.
        if (n == (victim.Species.Tier == 0 && victim.Species.BodyEnergy < 25 ? 2 * TitleKills : TitleKills) && killer.Title == "")
        {
            MakeNotable(killer, $"has killed {n} {Many(victim.Species)}");
            killer.Title = SlayerName(killer, victim.Species);
            Record(Importance.Normal, $"{killer.Name} earned the title {killer.Title}", killer);
        }
    }
}
