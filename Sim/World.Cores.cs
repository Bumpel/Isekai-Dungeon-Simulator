namespace IsekaiSim;

/// <summary>A monster core lying on the ground.</summary>
public sealed class LooseCore
{
    public int X, Y;
    public double Size;
    public string From = "";
    public long FadeTick;
}

/// <summary>The heart of the dungeon. It earns mana and decides what to spend it on.</summary>
public sealed class DungeonCore
{
    public int X, Y;
    public double Mana;
    public double EarnedToday, EarnedYesterday;
    public Creature? Guardian;
    /// <summary>What it did so far, for display and balancing.</summary>
    public Dictionary<string, int> Acts { get; } = [];
    public string Plan = "";
    /// <summary>Only a core that was once a creature has a name.</summary>
    public string Name = "";
    public Temper Temper;
    /// <summary>What kind of people it has swallowed. In the end it becomes like them.</summary>
    public Dictionary<Temper, double> Eaten { get; } = [];
    public double Spent;
    public int LevelSeen = 1;
    public int Level => 1 + (int)Math.Sqrt(Spent / 2500);
    public double MaxHp => 400 + 250 * Level;
    public double Hp = 650;
    internal long NextDefence;
    /// <summary>The strongest monster of each floor, chosen by the core.</summary>
    public Dictionary<int, Creature> Keepers { get; } = [];
    /// <summary>How many of the deeper floors it has already added.</summary>
    public int FloorsGrown;
    /// <summary>When the last floor was opened. A new one has to settle before the core digs on.</summary>
    public long LastGrown;
    /// <summary>Mana set aside for chests and traps.</summary>
    public double Furnishing;
    /// <summary>Mana set aside for the next floor, so that a core with many wishes still grows.</summary>
    public double Digging;
}

public sealed partial class World
{
    // ---- Monster cores ----

    public List<LooseCore> LooseCores { get; } = [];
    public int CoresAbsorbed { get; private set; }

    /// <summary>Strong monsters slowly grow a core out of the mana around them.</summary>
    private void GrowCore(Creature c)
    {
        c.CoreStrain *= 0.93;
        if (c.Species.Undead || c.Species.Lineage == "people" || c.Level < 5 && c.Species.Tier == 0 && c.CoreSize <= 0) return;
        int rank = c.CoreRank;
        c.CoreSize += 0.006 * (c.Level + 4) * (Mana[c.Y * W + c.X] + WaveHere(c)) * (1 + 0.5 * c.Species.Tier);
        if (c.CoreRank > rank) CoreRose(c);
    }

    private void CoreRose(Creature c)
    {
        double hurt = c.MaxHp - c.Hp;
        c.Refresh();
        c.Hp = Math.Max(0.1, c.MaxHp - hurt);
        c.Log(TickCount, $"Its core is now {c.CoreName}");
        if (c.CoreRank < 4) return;
        MakeNotable(c, $"has formed a {c.CoreName} core");
        Record(c.CoreRank >= 6 ? Importance.Major : c.CoreRank == 5 ? News("core 5", 3) : News("core 4", 1, later: Importance.Minor), $"{c.FullName} carries a {c.CoreName} core", c);
    }

    /// <summary>Taking in a foreign core brings power, but too much at once can break the own one.</summary>
    private void AbsorbCore(Creature c, double size, string from)
    {
        // A colony brings its cores to the queen.
        if (c.Colony?.Queen is { Alive: true } queen && queen != c) { c.Colony.Cores++; c = queen; }
        int rank = c.CoreRank;
        c.CoreStrain += size / Math.Max(1.5, c.CoreSize);
        c.CoreSize += size * 0.3;
        c.Deeds[(int)Deed.CoresAbsorbed]++;
        CoresAbsorbed++;
        c.Log(TickCount, $"Absorbed the core of {from}");
        GainXp(c, size * 3);
        if (c.CoreRank > rank) CoreRose(c);
        if (c.CoreStrain <= 3) return;
        c.CoreStrain = 0;
        c.CoreSize *= 0.6;
        c.Refresh();
        c.Hp -= c.MaxHp * 0.5;
        c.Log(TickCount, "Its core cracked from too much foreign mana");
        if (c.Hp <= 0) Die(c, "a shattered core");
    }

    private bool WantsCore(Creature c) => c.Person == null && !c.Species.Undead && c.Level >= 3 && !(c.CoreStrain > 1.5 && c.Mind >= 10);

    /// <summary>Goes for a core on the ground if one is in sight.</summary>
    private bool SeekCore(Creature c)
    {
        if (LooseCores.Count == 0 || !WantsCore(c)) return false;
        foreach (var k in LooseCores)
        {
            if (Dist(c.X, c.Y, k.X, k.Y) > c.Sight || !CanSee(c.X, c.Y, k.X, k.Y)) continue;
            SetGoal(c, Goal.TakeCore);
            (c.GoalX, c.GoalY, c.GoalUntil) = (k.X, k.Y, TickCount + 200);
            return true;
        }
        return false;
    }

    private void TakeCore(Creature c)
    {
        var k = LooseCores.Find(k => k.X == c.GoalX && k.Y == c.GoalY);
        if (k == null || TickCount > c.GoalUntil) { c.Goal = Goal.Idle; return; }
        if (Dist(c.X, c.Y, k.X, k.Y) > 1) { StepTowards(c, k.X, k.Y); return; }
        LooseCores.Remove(k);
        c.Goal = Goal.Idle;
        AbsorbCore(c, k.Size, k.From);
    }

    private void DropCore(Corpse k)
    {
        if (k.Core < 1) return;
        LooseCores.Add(new LooseCore { X = k.X, Y = k.Y, Size = k.Core, From = k.Body.FullName, FadeTick = TickCount + 12L * Def.TicksPerDay });
        k.Core = 0;
    }

    private void FadeCores()
    {
        foreach (var k in LooseCores)
            if (k.FadeTick <= TickCount && Core != null) Earn(k.Size * 15); // the dungeon takes back what is left lying
        LooseCores.RemoveAll(k => k.FadeTick <= TickCount);
    }

    // ---- The dungeon core ----

    public DungeonCore? Core { get; private set; }
    private readonly HashSet<string> _knownLineages = [];

    private void Earn(double mana)
    {
        if (Core == null) return;
        Core.Mana += mana;
        Core.EarnedToday += mana;
    }

    private void PlaceCore()
    {
        if (Def.Core == null) return;
        int z = Floors.Count - 1;
        Core ??= new DungeonCore { Mana = Def.Core.StartMana, Temper = (Temper)Rng.Next(5) };
        // As far as possible from every staircase.
        int best = -1, bestDist = -1;
        for (int i = 0; i < 400; i++)
        {
            int tile = RandomOpen(z);
            int d = StairTiles.Where(t => FloorOf(t / W) == z).Select(t => Dist(t % W, t / W, tile % W, tile / W)).DefaultIfEmpty(50).Min();
            if (d <= bestDist || Burrow[tile]) continue;
            (best, bestDist) = (tile, d);
        }
        (Core.X, Core.Y) = (best % W, best / W);
        for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int tile = best + dy * W + dx;
                if (dx * dx + dy * dy <= 10 && tile > 0 && tile < Rock.Length && FloorOf(tile / W) == z && Math.Abs(tile % W - Core.X) <= 3 && Diggable(tile)) DigOut(tile, null);
            }
    }

    private int RandomOpen(int floor)
    {
        int size = W * FloorHeight, i;
        do i = floor * size + Rng.Next(size); while (Rock[i]);
        return i;
    }

    /// <summary>Creates a grown monster out of mana.</summary>
    private Creature Spawn(SpeciesDef s, int tile, bool special, bool? female = null)
    {
        var c = Create(s, tile % W, tile / W);
        if (female != null) c.Female = female.Value;
        c.Genes = Genes.Random(Rng);
        c.Personality = Personality.Random(Rng);
        c.BirthTick = TickCount - (long)(s.MaturityDays * Def.TicksPerDay) - 1;
        UpdateAge(c);
        c.Energy = c.MaxEnergy;
        BornSkills(c, null, null);
        if (special)
        {
            var choices = Content.Gifts.Where(g => g.Rarity is >= Rarity.Rare and < Rarity.Unique && g.Allowed[s.Index] && !c.Knows(g.Id)).ToList();
            if (choices.Count > 0)
            {
                var gift = Rng.Pick(choices);
                if (Give(c, gift, SkillSource.Gift, 2)) Announce(c, gift, "was created by the dungeon with");
            }
        }
        c.Hp = c.MaxHp;
        c.Mp = c.MaxMp;
        c.Log(TickCount, "Created by the dungeon core");
        if (Core != null && s.Lineage != "people") Show("summon", c.X, c.Y);
        _newborn.Add(c);
        return c;
    }

    private void Did(string act) => Core!.Acts[act] = Core.Acts.GetValueOrDefault(act) + 1;

    /// <summary>Once a day the core counts its mana and acts. The most urgent matter comes first.</summary>
    private void CoreDay()
    {
        if (Core == null || Def.Core is not { } d) return;
        Earn(d.IncomePerFloor * FloorNumber(Floors.Count - 1) + d.LeakPerCreature * Creatures.Count);
        (Core.EarnedYesterday, Core.EarnedToday) = (Core.EarnedToday, 0);
        foreach (var c in Creatures) _knownLineages.Add(c.Species.Lineage);

        Core.Hp = Math.Min(Core.MaxHp, Core.Hp + Core.MaxHp * 0.05);
        bool grows = Core.FloorsGrown < Def.DeeperFloors.Count;
        double aside = grows ? Math.Clamp(Core.EarnedYesterday * d.GrowthShare, 0, Math.Max(0, Core.Mana)) : -Core.Digging;
        (Core.Mana, Core.Digging) = (Core.Mana - aside, Core.Digging + aside);
        FurnishDungeon(d);
        FollowTemper();

        // 1. Bring back a lineage that died out.
        foreach (var (id, members) in Content.Lineages)
        {
            if (members[0].Undead || id == "people" || members.Exists(m => m.Forms != null) || !IsNative(members[0]) || !_knownLineages.Contains(id) || members.Any(m => Population[m.Index] > 0) || !ReadyToReturn(id)) continue;
            Core.Plan = $"Saving mana to bring back the {members[0].Name.ToLowerInvariant()}";
            if (!CanSpare(d.RestoreCost)) return;
            Spend(d.RestoreCost);
            Did("species restored");
            Restore(id, members[0]);
            return;
        }

        // 2. A guardian for the heart.
        if (Core.Guardian is not { Alive: true })
        {
            var forms = Content.Species.Where(s => d.Guardians.Contains(s.Id) && _knownLineages.Contains(s.Lineage)).ToList();
            if (forms.Count > 0)
            {
                Core.Plan = "Saving mana for a guardian";
                if (!CanSpare(d.GuardianCost)) return;
                Spend(d.GuardianCost);
                Did("guardians");
                var g = Spawn(Rng.Pick(forms), Core.Y * W + Core.X, special: true);
                g.Level = Math.Min(g.LevelCap, 3 + 2 * FloorNumber(Floors.Count - 1));
                g.CoreSize = 4;
                TakePost(g, -1);
                MakeNotable(g, "was made guardian of the dungeon");
                Record(Importance.Major, $"The dungeon has created a guardian: {g.Name}, {A(g.Species.Name.ToLowerInvariant())}", g);
                return;
            }
        }

        // 3. Grow.
        int extra = Core.FloorsGrown;
        if (extra < Def.DeeperFloors.Count)
        {
            double cost = NextFloorCost(d);
            bool settled = Core.LastGrown == 0 || TickCount - Core.LastGrown >= (long)SettlingDays(FloorNumber(Floors.Count - 1)) * Def.TicksPerDay;
            double saved = Core.Mana + Core.Digging;
            Core.Plan = saved >= cost && !settled ? $"Waiting until floor {FloorNumber(Floors.Count - 1)} has settled, then digging on" : $"Growing towards floor {FloorNumber(Floors.Count)}: {saved:0} of {cost:0} mana";
            if (saved >= cost && settled)
            {
                // First what was set aside, then the rest.
                double own = Math.Min(cost, Core.Digging);
                (Core.Mana, Core.Digging) = (Core.Mana + own, Core.Digging - own);
                Spend(cost);
                Did("floors grown");
                Core.FloorsGrown++;
                Core.LastGrown = TickCount;
                var f = Def.DeeperFloors[extra];
                AddFloor(f);
                PlaceCore();
                PeopleNewFloor(f);
                if (Core.Guardian is { Alive: true } g) (g.X, g.Y, g.PrevX, g.PrevY, g.Path) = (Core.X, Core.Y, Core.X, Core.Y, null);
                Record(Importance.Historic, $"The dungeon has grown. Floor {FloorNumber(Floors.Count - 1)}, {Floors[^1].Name}, opens below, and the core sinks into it");
                return;
            }
        }
        else Core.Plan = "Fully grown. Watching over its monsters";

        // 4. Now and then something special.
        bool grown = Core.FloorsGrown >= Def.DeeperFloors.Count;
        // Empty halls make a core restless. It fills them with the kinds it has, a few at a time.
        int room = Roomy(70) * Math.Max(1, Floors.Count - FirstDungeonFloor);
        if (Settled.Count > 0 && Creatures.Count < room && Core.Mana > d.SpecialCost * 1.5 && Rng.Chance(0.35))
        {
            var kinds = Content.Species.Where(s => s.Tier == 0 && !s.Undead && IsNative(s) && s.Caste == "" && s.Reproduction.Mode is "birth" or "split" or "spores" && _knownLineages.Contains(s.Lineage)).ToList();
            // First somebody who can be eaten, then somebody who eats.
            if (Barren && kinds.Where(s => s.Grazes).ToList() is { Count: > 0 } food) kinds = food;
            else if (kinds.Where(s => Content.Lineages[s.LineageIndex].Members.Sum(m => Population[m.Index]) < Creatures.Count * FairShare).ToList() is { Count: > 0 } rare) kinds = rare;
            if (kinds.Count > 0)
            {
                var s = Rng.Pick(kinds);
                int tile = RandomOpen(RandomDungeonFloor());
                for (int i = 0; i < (s.Grazes ? 10 : 4); i++) Spawn(s, tile, special: false, female: i % 2 == 0);
                Spend(d.SpecialCost);
                Did("halls filled");
                return;
            }
        }
        if (Core.Mana < d.SpecialCost || !Rng.Chance(grown ? d.SpecialChance * 3 : d.SpecialChance)) return;
        var known = Content.Species.Where(s => s.Tier == 0 && !s.Undead && IsNative(s) && s.Caste == "" && Population[s.Index] > 0).ToList();
        if (known.Count == 0) return;
        Spend(d.SpecialCost);
        Did("special monsters");
        var kind = Rng.Pick(known);
        var home = Creatures.Where(c => c.Species == kind).ToList();
        var near = Rng.Pick(home);
        Spawn(kind, near.Y * W + near.X, special: true);
    }

    /// <summary>For the most urgent matters the core also takes what it has set aside for the next floor.</summary>
    private bool CanSpare(double mana)
    {
        double missing = mana - Core!.Mana;
        if (missing <= 0) return true;
        if (Core.Digging < missing) return false;
        (Core.Mana, Core.Digging) = (Core.Mana + missing, Core.Digging - missing);
        return true;
    }

    /// <summary>A floor is an age, not a month: each costs clearly more than the one before.</summary>
    private double NextFloorCost(DungeonCoreDef d)
    {
        int deep = FloorNumber(Floors.Count - 1);
        return d.FloorCost * deep * Math.Pow(d.FloorGrowth, Math.Max(0, deep - 5)) * (Core!.Temper == Temper.Builder ? 0.8 : 1);
    }

    /// <summary>However rich the core is, the deepest floor has to come to rest before it digs on: more than a year at first, three and four years far below.</summary>
    private static int SettlingDays(int deepest) => Math.Max(38 + 3 * deepest, 9 * deepest - 5);

    /// <summary>A new floor begins young: those who feed the others, a few hunters, and one or two who have been waiting down there. Everything else has to grow.</summary>
    private void PeopleNewFloor(FloorDef f)
    {
        var kinds = f.StartCounts.Select(k => (Kind: Content.Species.Find(s => s.Id == k.Key)!, Count: k.Value)).Where(k => k.Kind is { } s && (s.Undead || _knownLineages.Contains(s.Lineage) || Settled.Contains(s.Lineage))).ToList();
        var waiting = kinds.Where(k => k.Kind.Tier >= 2).Select(k => k.Kind).ToList();
        for (int n = Rng.Between(1, 2); n > 0 && waiting.Count > 0; n--)
        {
            var s = Rng.Pick(waiting);
            waiting.Remove(s);
            Bring(s, n % 2 == 0, f.MonsterLevel);
        }
        foreach (var (s, count) in kinds)
            for (int i = s.Tier >= 2 ? 0 : s.Tier == 0 || count > 1 ? Roomy(count) : count; i > 0; i--) Bring(s, i % 2 == 0, s.Tier == 0 ? f.MonsterLevel / 2 : f.MonsterLevel);

        void Bring(SpeciesDef s, bool female, int level)
        {
            var c = Spawn(s, RandomHome(Floors.Count - 1, s), false, female);
            c.Level = Math.Min(c.LevelCap, Rng.Between(1, Math.Max(1, level)));
            c.Refresh();
            c.Hp = c.MaxHp;
            if (s.Colony != null) FoundFirstColony(c);
        }
    }

    /// <summary>A guardian needs no food, never flees and always returns to the core.</summary>
    private void ThinkGuardian(Creature c, Creature? danger, Creature? prey)
    {
        var enemy = danger ?? prey ?? (c.LastAttacker is { Alive: true } a && Dist(a, c) <= c.Sight ? a : null);
        if (enemy != null && !enemy.Hidden && Dist(enemy.X, enemy.Y, Core!.X, Core.Y) <= 14) { SetGoal(c, Goal.Fight); c.Target = enemy; return; }
        if (Dist(c.X, c.Y, Core!.X, Core.Y) > 5)
        {
            if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
            if (FindPath(c.X, c.Y, Core.X, Core.Y, Roomy(8000)) is { } way) { SetGoal(c, Goal.Travel); c.Path = way; }
            return;
        }
        if (c.Goal != Goal.Wander || c.X == c.GoalX && c.Y == c.GoalY)
        {
            SetGoal(c, Goal.Rest);
            int x = Core.X + Rng.Between(-3, 3), y = Core.Y + Rng.Between(-3, 3);
            if (Rng.Chance(0.05) && Open(x, y)) { SetGoal(c, Goal.Wander); (c.GoalX, c.GoalY) = (x, y); }
        }
    }
}
