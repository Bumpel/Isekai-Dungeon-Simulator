namespace IsekaiSim;

/// <summary>Many bodies, one stomach: a queen, her nest and everyone who works for it.</summary>
public sealed class Colony
{
    public required string Name { get; init; }
    public Creature? Queen { get; internal set; }
    public int NestX { get; internal set; }
    public int NestY { get; internal set; }
    public double Food { get; internal set; }
    public int Members { get; internal set; }
    public int Workers { get; internal set; }
    public int Soldiers { get; internal set; }
    public int Peak { get; internal set; }
    public int Cores { get; internal set; }
    public long Founded { get; init; }
    public bool Ended { get; internal set; }
    public List<int> NestTiles { get; } = [];
    /// <summary>The store is as large as the nest.</summary>
    public double FoodSpace => 60 + NestTiles.Count * 8;
    /// <summary>0 in quiet times, up to 1 after many attacks. Decides how many soldiers are raised.</summary>
    public double Threat { get; internal set; }

    /// <summary>Steps to the nest from every tile. Shared by all members, like a scent trail.</summary>
    internal int[]? HomeDist;
    internal long HomeTick = -10000;
    internal bool HomeStale;
    internal long AlarmUntil = -1, FoodUntil = -1;
    internal int AlarmX, AlarmY, FoodX, FoodY;
    internal int Diggers;
}

public sealed partial class World
{
    public List<Colony> Colonies { get; } = [];
    /// <summary>Tiles that belong to a nest.</summary>
    public bool[] Nest { get; private set; } = [];

    private void MarkNest(Colony colony, int tile)
    {
        colony.HomeStale = true;
        if (Nest[tile]) return;
        Nest[tile] = true;
        colony.NestTiles.Add(tile);
    }

    private int HomeDistance(Creature c) => Home(c.Colony!)[c.Y * W + c.X];

    private int[] Home(Colony colony)
    {
        if (colony.HomeDist != null && !(colony.HomeStale && TickCount - colony.HomeTick > 150)) return colony.HomeDist;
        var dist = colony.HomeDist is { } old && old.Length == Rock.Length ? old : new int[Rock.Length];
        Array.Fill(dist, int.MaxValue);
        int nest = colony.NestY * W + colony.NestX;
        dist[nest] = 0;
        _pathQueue.Clear();
        _pathQueue.Enqueue(nest);
        while (_pathQueue.Count > 0)
        {
            int p = _pathQueue.Dequeue(), next = dist[p] + 1;
            if (next > 220) break; // no ant walks that far
            foreach (var (dx, dy) in Dirs)
            {
                int q = p + dy * W + dx;
                if (Rock[q] || dist[q] <= next) continue;
                dist[q] = next;
                _pathQueue.Enqueue(q);
            }
            if (_link[p] != 0 && dist[_link[p] - 1] > next) { dist[_link[p] - 1] = next; _pathQueue.Enqueue(_link[p] - 1); }
        }
        (colony.HomeDist, colony.HomeTick, colony.HomeStale) = (dist, TickCount, false);
        return dist;
    }

    /// <summary>One step along the scent trail towards the nest.</summary>
    private void StepHome(Creature c)
    {
        if (c.Colony is not { Ended: false } colony) { c.Goal = Goal.Idle; return; }
        if (c.MoveBudget < 1) return;
        var dist = Home(colony);
        int here = c.Y * W + c.X, best = here;
        foreach (var (dx, dy) in Dirs)
        {
            int q = here + dy * W + dx;
            if (!Rock[q] && dist[q] < dist[best]) best = q;
        }
        if (_link[here] != 0 && dist[_link[here] - 1] < dist[best]) best = _link[here] - 1;
        if (best == here) { c.Goal = Goal.Idle; return; }
        MoveTo(c, best % W, best / W);
    }

    // ---- Founding ----

    /// <summary>Solid rock with a cave nearby. Returns the middle of the future chamber and its entrance.</summary>
    private (int Middle, int Entrance)? FindNestSite(int floor)
    {
        if (Floors[floor].Def.Town) return null;
        for (int tries = 0; tries < 300; tries++)
        {
            int entrance = RandomOpen(floor), x = entrance % W, y = entrance / W;
            var (dx, dy) = Dirs[Rng.Next(4)];
            int mx = x + dx * 5, my = y + dy * 5;
            if (Burrow[entrance] || mx < 3 || mx > W - 4 || FloorOf(my) != floor || my % FloorHeight < 3 || my % FloorHeight > FloorHeight - 4) continue;
            if (Colonies.Exists(c => !c.Ended && Dist(c.NestX, c.NestY, mx, my) < 26)) continue;
            bool solid = true;
            for (int ay = -2; ay <= 2 && solid; ay++)
                for (int ax = -2; ax <= 2 && solid; ax++) solid = Diggable((my + ay) * W + mx + ax);
            if (solid) return (my * W + mx, entrance);
        }
        return null;
    }

    private Colony Found(Creature queen, (int Middle, int Entrance) site)
    {
        var colony = new Colony
        {
            Name = $"Colony of {queen.Name}", Queen = queen, Founded = TickCount,
            NestX = site.Middle % W, NestY = site.Middle / W, Food = queen.Species.Colony!.StartFood,
        };
        Colonies.Add(colony);
        queen.Colony = colony;
        for (int ay = -1; ay <= 1; ay++)
            for (int ax = -1; ax <= 1; ax++) Carve(site.Middle + ay * W + ax);
        int ex = site.Entrance % W, ey = site.Entrance / W;
        for (int x = colony.NestX, y = colony.NestY; x != ex || y != ey; x += Math.Sign(ex - x), y += Math.Sign(ey - y)) Carve(y * W + x);
        void Carve(int tile)
        {
            if (Rock[tile]) DigOut(tile, null);
            MarkNest(colony, tile);
        }
        return colony;
    }

    /// <summary>A queen that did not come from another colony starts with a few helpers.</summary>
    private void FoundFirstColony(Creature queen)
    {
        var site = FindNestSite(FloorOf(queen.Y));
        for (int z = FirstDungeonFloor; site == null && z < Floors.Count; z++) site = FindNestSite(z);
        if (site == null || queen.Species.Colony is not { } def) return;
        if (!queen.Notable) { queen.Notable = true; queen.Name = InventName(queen.Species); }
        queen.Female = true;
        var colony = Found(queen, site.Value);
        (queen.X, queen.Y, queen.PrevX, queen.PrevY) = (colony.NestX, colony.NestY, colony.NestX, colony.NestY);
        for (int i = 0; i < def.StartWorkers + def.StartSoldiers; i++) Hatch(queen, i < def.StartWorkers ? def.Worker : def.Soldier, grown: true);
        Record(Importance.Major, $"Queen {queen.Name} has founded a colony on {FloorText(FloorOf(queen.Y))}", queen);
        CountColony(colony);
    }

    private Creature? Hatch(Creature queen, string species, bool grown = false)
    {
        if (Content.Species.Find(s => s.Id == species) is not { } s) return null;
        var c = Create(s, queen.X, queen.Y);
        c.Female = true;
        c.Genes = Genes.Mix(queen.Genes, queen.Genes, Rng);
        c.Personality = Personality.Mix(queen.Personality, queen.Personality, Rng);
        c.MotherId = queen.Id; c.MotherName = queen.FullName;
        c.Generation = queen.Generation + 1;
        c.Colony = queen.Colony;
        c.ShelterUntil = queen.ShelterUntil;
        if (grown) c.BirthTick = TickCount - (long)(s.MaturityDays * Def.TicksPerDay) - 1;
        UpdateAge(c);
        c.Energy = c.MaxEnergy * 0.8;
        c.Log(TickCount, $"Hatched in the {queen.Colony!.Name}");
        BornSkills(c, queen, null);
        c.Hp = c.MaxHp;
        c.Mp = c.MaxMp;
        _newborn.Add(c);
        return c;
    }

    private void CountColony(Colony colony)
    {
        colony.Members = colony.Workers = colony.Soldiers = colony.Diggers = 0;
        foreach (var c in Creatures.Concat(_newborn))
        {
            if (c.Colony != colony || !c.Alive) continue;
            colony.Members++;
            if (c.Species.Caste == "worker") colony.Workers++;
            if (c.Species.Caste == "soldier") colony.Soldiers++;
            if (c.Goal == Goal.Dig) colony.Diggers++;
        }
        colony.Peak = Math.Max(colony.Peak, colony.Members);
    }

    private void ColonyDay()
    {
        foreach (var colony in Colonies)
        {
            if (colony.Ended) continue;
            CountColony(colony);
            colony.Threat *= 0.85;
            if (colony.Members > 0) continue;
            colony.Ended = true;
            foreach (int tile in colony.NestTiles) Nest[tile] = false;
            Record(Importance.Major, $"The {colony.Name} is gone. Its tunnels lie empty");
        }
    }

    private void QueenDied(Creature queen)
    {
        var colony = queen.Colony!;
        colony.Queen = null;
        var heir = Creatures.Find(c => c.Alive && c != queen && c.Colony == colony && c.Species.Caste == "queen");
        if (heir != null) { Crown(heir, colony); return; }
        Record(Importance.Major, $"The queen of the {colony.Name} is dead and left no heir", queen);
    }

    private void Crown(Creature heir, Colony colony)
    {
        colony.Queen = heir;
        MakeNotable(heir, "has become queen");
        Record(Importance.Major, $"{heir.FullName} is the new queen of the {colony.Name}", heir);
    }

    // ---- Behaviour ----

    private void RaiseAlarm(Creature c, Creature enemy)
    {
        if (c.Colony is not { } colony) return;
        (colony.AlarmX, colony.AlarmY, colony.AlarmUntil) = (enemy.X, enemy.Y, TickCount + 120);
        colony.Threat = Math.Min(1, colony.Threat + 0.01);
    }

    internal static void NoteFood(Colony colony, int x, int y, long until) => (colony.FoodX, colony.FoodY, colony.FoodUntil) = (x, y, until);

    /// <summary>What an ant does when nothing threatens it.</summary>
    private void ThinkColony(Creature c, Creature? prey, double preyScore)
    {
        var colony = c.Colony!;
        if (colony.Ended) { c.Colony = null; Wander(c); return; }
        int home = HomeDistance(c);
        bool atNest = home <= 3;
        bool isQueen = colony.Queen == c;

        // Everyone eats from the common store.
        if (atNest && c.Carry > 0)
        {
            colony.Food = Math.Min(colony.FoodSpace, colony.Food + c.Carry);
            c.Deeds[(int)Deed.FoodCarried] += c.Carry;
            if (colony.Queen != null) colony.Queen.Biomass += c.Carry * 0.004; // the best morsels go to the queen
            GainXp(c, c.Carry * 0.15);
            c.Carry = 0;
        }
        if (atNest && colony.Food > 0 && c.Energy < c.MaxEnergy * 0.75)
        {
            double meal = Math.Min(colony.Food, c.MaxEnergy - c.Energy);
            colony.Food -= meal;
            Eat(c, meal);
        }

        if (isQueen) { ThinkQueen(c, colony, home); return; }
        if (c.Species.Caste == "queen" && c.Adult)
        {
            if (colony.Queen == null) { Crown(c, colony); return; }
            LeaveNest(c);
            return;
        }

        bool starving = c.Energy < c.MaxEnergy * 0.4;
        if (starving && colony.Food > 5 && !atNest) { GoHome(c); return; }
        if (c.Species.Caste == "soldier") { ThinkSoldier(c, colony, home, prey, starving); return; }

        // Workers: bring home what they carry, dig when the nest is too small, and search for food.
        if (c.Goal == Goal.Dig) return;
        if (c.Carry >= c.Species.CarryCapacity * 0.95 || home > 80 && home < int.MaxValue) { GoHome(c); return; }
        if (c.Goal == Goal.Haul && c.Carry > 0 && !atNest) return;
        if (atNest && c.Adult && colony.Diggers < 4 && colony.NestTiles.Count < Math.Min(170, 14 + colony.Members * 1.6) && Rng.Chance(0.3) && StartNestDig(c, colony)) return;
        if (SeekCore(c)) return;
        if (atNest && colony.Food >= colony.FoodSpace * 0.98 && c.Energy > c.MaxEnergy * 0.6)
        {
            // The store is full: a rare quiet moment.
            c.Feeding = false;
            if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest);
            return;
        }
        c.Feeding = true;
        if (ChooseFood(c, null, 0)) return;
        if (c.Carry > 1) { GoHome(c); return; }
        if (c.Goal is Goal.Travel or Goal.Wander && !Rng.Chance(0.05) && (c.Path is { Count: > 0 } || c.Goal == Goal.Wander && (c.X != c.GoalX || c.Y != c.GoalY))) return;
        if (colony.FoodUntil > TickCount && Rng.Chance(0.4) && FindPath(c.X, c.Y, colony.FoodX, colony.FoodY, 2500) is { Count: > 0 } way)
        { SetGoal(c, Goal.Travel); c.Path = way; return; }
        WanderOut(c, colony, home);
    }

    private void GoHome(Creature c) { if (c.Goal != Goal.Haul) SetGoal(c, Goal.Haul); }

    /// <summary>Foragers prefer steps that lead away from the nest.</summary>
    private void WanderOut(Creature c, Colony colony, int home)
    {
        var dist = Home(colony);
        int best = -1, bestHome = -1;
        for (int i = 0; i < 6; i++)
        {
            int x = c.X + Rng.Between(-9, 9), y = c.Y + Rng.Between(-9, 9);
            if (!Open(x, y) || !CanSee(c.X, c.Y, x, y)) continue;
            int d = dist[y * W + x];
            if (d > 75) continue;
            if (home > 45 || Rng.Chance(0.3)) d = Rng.Next(100);
            if (d > bestHome) (best, bestHome) = (y * W + x, d);
        }
        if (best < 0) { if (home > 3) GoHome(c); else SetGoal(c, Goal.Idle); return; }
        SetGoal(c, Goal.Wander);
        (c.GoalX, c.GoalY) = (best % W, best / W);
    }

    private void ThinkSoldier(Creature c, Colony colony, int home, Creature? prey, bool starving)
    {
        if (home > 45) { GoHome(c); return; }
        if (prey != null) { SetGoal(c, Goal.Hunt); c.Target = prey; return; }
        if (starving && ChooseFood(c, null, 0)) return;
        if (colony.AlarmUntil > TickCount && Dist(c.X, c.Y, colony.AlarmX, colony.AlarmY) is > 2 and < 40)
        {
            if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
            if (FindPath(c.X, c.Y, colony.AlarmX, colony.AlarmY, 1500) is { Count: > 0 } way) { SetGoal(c, Goal.Travel); c.Path = way; return; }
        }
        if (home > 22) { GoHome(c); return; }
        if (c.Goal == Goal.Haul && home > 6) return;
        if (c.Goal == Goal.Wander && (c.X != c.GoalX || c.Y != c.GoalY)) return;
        if (Rng.Chance(0.1)) Wander(c); else if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest);
    }

    private void ThinkQueen(Creature c, Colony colony, int home)
    {
        if (home > 1) { GoHome(c); return; }
        if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest);
        var def = c.Species.Colony!;
        if (!c.Adult || TickCount < c.NextBreed || colony.Food < def.EggCost) return;
        double crowding = Crowding(c.Species, c.Floor);
        c.NextBreed = TickCount + (long)(def.EggDays * crowding * Def.TicksPerDay);
        CountColony(colony);
        if (colony.Members >= def.MaxSize) return;
        string kind = def.Worker;
        bool princess = colony.Members >= def.PrincessAt && crowding < 2 && Colonies.Count(o => !o.Ended) < Roomy(Def.MaxColonies) && Rng.Chance(def.PrincessChance)
            && !Creatures.Exists(o => o.Colony == colony && o != c && o.Species.Caste == "queen");
        if (princess) kind = Content.Species.First(s => s.Lineage == c.Species.Lineage && s.Caste == "queen" && s.Tier == 0).Id;
        else if (colony.Soldiers < colony.Members * (0.18 + 0.3 * colony.Threat)) kind = def.Soldier;
        colony.Food -= def.EggCost;
        if (Hatch(c, kind) is not { } young) return;
        c.Children++;
        c.Deeds[(int)Deed.Children]++;
        GainXp(c, 1);
        if (princess) Record(Importance.Normal, $"A princess has hatched in the {colony.Name}", young);
    }

    private bool StartNestDig(Creature c, Colony colony)
    {
        if (colony.NestTiles.Count == 0) return false; // squeezed in between others
        // Take a random part of the nest wall. Narrow spots are better, which makes tunnels and small chambers.
        int best = -1, from = -1;
        double bestScore = double.MinValue;
        for (int i = 0; i < 24; i++)
        {
            int tile = Rng.Pick(colony.NestTiles);
            var (dx, dy) = Dirs[Rng.Next(4)];
            int wall = tile + dy * W + dx;
            if (!Diggable(wall)) continue;
            int open = 0;
            bool leak = false;
            foreach (var (ax, ay) in Dirs)
            {
                int n = wall + ay * W + ax;
                if (Rock[n]) continue;
                open++;
                leak |= !Nest[n]; // would open the nest to the cave
            }
            double score = Rng.NextDouble() * 3 - Math.Abs(open - 2) - (leak ? 6 : 0) - Dist(wall % W, wall / W, colony.NestX, colony.NestY) * 0.1;
            if (score > bestScore) (best, from, bestScore) = (wall, tile, score);
        }
        if (best < 0 || bestScore < -4 || FindPath(c.X, c.Y, from % W, from / W, 1200) is not { } way) return false;
        SetGoal(c, Goal.Dig);
        c.Path = way;
        (c.GoalX, c.GoalY, c.DigStep, c.DigLeft, c.GoalUntil) = (best % W, best / W, best - from, Rng.Next(4), TickCount + 700);
        colony.Diggers++;
        return true;
    }

    /// <summary>A grown princess leaves to found a colony of her own, often on another floor.</summary>
    private void LeaveNest(Creature c)
    {
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
        if (c.NestSite is { } site && Dist(c.X, c.Y, site.Entrance % W, site.Entrance / W) <= 1)
        {
            c.NestSite = null;
            if (!Rock[site.Middle]) return; // someone else was faster
            var old = c.Colony!;
            MakeNotable(c, "left the nest");
            Found(c, site);
            Record(Importance.Major, $"Princess {c.Name} of the {old.Name} has founded her own colony on {FloorText(FloorOf(c.Y))}", c);
            SetGoal(c, Goal.Haul);
            return;
        }
        if (c.Energy < c.MaxEnergy * 0.5) { c.Feeding = true; if (ChooseFood(c, null, 0)) return; }
        if (!Rng.Chance(0.1)) return;
        c.NestSite ??= FindNestSite(RandomDungeonFloor());
        if (c.NestSite is not { } goal) return;
        if (FindPath(c.X, c.Y, goal.Entrance % W, goal.Entrance / W, Roomy(40000)) is { Count: > 0 } way) { SetGoal(c, Goal.Travel); c.Path = way; }
        else c.NestSite = null;
    }
}
