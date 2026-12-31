namespace IsekaiSim;

/// <summary>
/// Floors, stairs and digging. Floors are stacked along Y: floor 0 has the rows 0 to FloorHeight - 1, floor 1 the
/// next ones, and so on. A border of solid rock separates them, so sight and movement never cross except by stairs.
/// </summary>
public sealed partial class World
{
    public sealed record Floor(string Name, FloorDef Def);
    public List<Floor> Floors { get; } = [];
    public int FloorHeight => Def.Height;
    public int FloorOf(int y) => y / Def.Height;
    /// <summary>For stairs: the tile at the other end, otherwise -1.</summary>
    public int StairsTo(int tile) => _link[tile] - 1;
    public List<int> StairTiles { get; } = [];
    public int TilesDug { get; private set; }
    public int StairsUsed { get; private set; }
    private int[] _link = [];
    private float[] _digProgress = [];
    private float[] _growth = [];
    private int[] _openTiles = [];

    /// <summary>Builds one more floor below the others. Existing tiles keep their numbers.</summary>
    private void AddFloor(FloorDef f)
    {
        int z = Floors.Count, size = W * FloorHeight, start = z * size;
        string name = f.NamedAfter != "" && f.OtherName != "" && Settled.Count > 0 && !Settled.Contains(f.NamedAfter) ? f.OtherName : f.Name;
        Floors.Add(new Floor(name != "" ? name : $"Floor {z + 1}", f));
        T[] Grow<T>(T[] a) { Array.Resize(ref a, start + size); return a; }

        Surface = Grow(Surface);
        bool[] rock = [];
        var biomes = new int[size];
        List<(PlaceDef Def, int X, int Y, List<int> Inside)> places = [];
        if (f.Town) rock = BuildTown(size);
        else for (int attempt = 0; ; attempt++)
        {
            double share = (f.RockShare ?? Def.RockShare) - Math.Min(attempt, 10) * 0.01; // more open space if a layout fails
            biomes = LayBiomes(f, z, Rng);
            rock = new bool[size];
            for (int i = 0; i < size; i++) rock[i] = IsEdge(i % W, i / W) || Rng.Chance(Content.Biomes.Count > 0 ? share + Content.Biomes[biomes[i]].Rock : share);
            for (int pass = 0; pass < 5; pass++) rock = Smooth(rock);
            if (Content.Biomes.Count > 0) BuildHalls(rock, biomes);
            places = DrawPlaces(f, z, rock, biomes);
            if (KeepLargestCave(rock) > size * 0.4 || attempt >= 30) break;
        }
        Rock = Grow(Rock);
        rock.CopyTo(Rock, start);
        Biome = Grow(Biome);
        biomes.CopyTo(Biome, start);
        if (_biomeIds.Count == 0) _biomeIds = Content.Biomes.Select(b => b.Id).ToList();

        Mana = Grow(Mana);
        Moss = Grow(Moss);
        ManaKind = Grow(ManaKind);
        if (_manaIds.Count == 0) _manaIds = Content.ManaKinds.Select(m => m.Id).ToList();
        _growth = Grow(_growth);
        var ley = new (double X, double Y, double R, int Kind)[Roomy(f.LeyLines ?? Def.LeyLines)];
        for (int i = 0; i < ley.Length; i++)
            ley[i] = (Rng.Range(4, W - 4), Rng.Range(4, FloorHeight - 4), Rng.Range(5, 12), i < Def.CertainMana.Count ? Math.Max(0, Content.ManaKinds.FindIndex(m => m.Id == Def.CertainMana[i]) + 1) : PickManaKind(f));
        for (int i = 0; i < size; i++)
        {
            double m = (f.BaseMana ?? Def.BaseMana) + (BiomeAt(start + i)?.Mana ?? 0), strongest = 0.2;
            foreach (var l in ley)
            {
                double dx = i % W - l.X, dy = i / W - l.Y;
                double flow = 0.9 * Math.Exp(-(dx * dx + dy * dy) / (l.R * l.R));
                m += flow;
                if (flow > strongest) (strongest, ManaKind[start + i]) = (flow, l.Kind);
            }
            _growth[start + i] = GrowthAt(start + i, f);
            Mana[start + i] = (float)Math.Min(m, Math.Max(1.3, (f.BaseMana ?? Def.BaseMana) + 0.3));
            if (!rock[i] && !f.Town) Moss[start + i] = (float)Rng.Range(0.3, 0.9);
        }

        // Burrows lie along the cave walls.
        Burrow = Grow(Burrow);
        _burrowUse = Grow(_burrowUse);
        int wanted = BurrowTiles.Count + Roomy(f.Burrows ?? Def.Burrows);
        for (int tries = 0; BurrowTiles.Count < wanted && tries < Roomy(20000); tries++)
        {
            int i = start + Rng.Next(size);
            if (Rock[i] || Burrow[i] || !(Rock[i - 1] || Rock[i + 1] || Rock[i - W] || Rock[i + W])) continue;
            Burrow[i] = true;
            BurrowTiles.Add(i);
        }

        _link = Grow(_link);
        _digProgress = Grow(_digProgress);
        Nest = Grow(Nest);
        Array.Resize(ref _openTiles, z + 1);
        _openTiles[z] = rock.Count(r => !r);
        InitGrid();
        if (z == 1 && Town is { Plan: null }) LayOutTown();
        if (z > 0) BuildStairs(z - 1);
        foreach (var colony in Colonies) colony.HomeDist = null;
        foreach (var p in places)
        {
            var tiles = p.Inside.Where(i => !rock[i]).Select(i => start + i).ToList();
            if (tiles.Count >= p.Inside.Count * 0.6) Settle(p.Def, p.X, z * FloorHeight + p.Y, tiles, ""); // the others were cut off from the caves
        }
        if (places.Count > 0 && Population.Length > 0) foreach (var p in Places) if (FloorOf(p.Y) == z) PutGuards(p);
    }

    /// <summary>Connects a floor with the one below at places that are open on both.</summary>
    private void BuildStairs(int upper)
    {
        int size = W * FloorHeight, built = 0;
        bool town = Floors[upper].Def.Town;
        for (int tries = 0; built < (town ? 1 : Roomy(Def.StairsPerFloor)) && tries < 40000; tries++)
        {
            int a = upper * size + Rng.Next(size), b = a + size;
            // The town has one entrance, as close to its square as the cave below allows.
            if (town && tries == 0 && Town!.Plan is { } plan) { a = plan.GateY * W + plan.GateX; b = a + size; }
            else if (town) { int reach = 2 + tries / 40; a = (FloorHeight / 2 + Rng.Between(-reach, reach)) * W + W / 2 + Rng.Between(-reach, reach); b = a + size; }
            if (a < 0 || b >= Rock.Length || a / W / FloorHeight != upper || town && Surface[a] is Ground.Wood or Ground.House or Ground.Tree) continue;
            if (Rock[a] || Rock[b] || Burrow[a] || Burrow[b] || _link[a] != 0 || _link[b] != 0) continue;
            if (Traps.ContainsKey(a) || Chests.Exists(k => k.Y * W + k.X == a)) continue;
            // Spread them out, unless that turns out to be impossible.
            if (tries < 20000 && !town && StairTiles.Exists(t => Dist(t % W, t / W, a % W, a / W) < 18)) continue;
            _link[a] = b + 1;
            _link[b] = a + 1;
            StairTiles.Add(a);
            StairTiles.Add(b);
            built++;
        }
    }

    /// <summary>Now and then creatures move to another floor: when hungry, crowded, or strong enough to go deeper.</summary>
    private bool ConsiderTravel(Creature c, int crowd)
    {
        int floor = FloorOf(c.Y);
        if (!c.Adult || c.Pregnant || c.Species.BoundToMana > 0 || c.IsGuardian || c.IsKeeper || c.Person != null || c.Bond is Bond.Tamed or Bond.Summoned or Bond.Contracted) return false;
        double chance = c.Feeding ? 0.006 : crowd >= c.Species.Reproduction.CrowdLimit ? 0.003 : 0.0004;
        double need = ManaNeed(c);
        bool gasps = need > 0.25 && !Bears(floor, need), calm = need <= 0.25;
        if (c.Species.Tier > 0) chance += 0.001;
        if (gasps) chance = Math.Max(chance, 0.04); // it cannot stay where the mana is this thin
        else if (WaveAt(floor) > 0.15 && !calm) chance += 0.004 * c.Personality.Bravery; // now is the time to see what is above
        if (!Rng.Chance(chance)) return false;
        var stairs = StairTiles.Where(t => FloorOf(t / W) == floor && !(HasTown && StairsTo(t) / W < FloorHeight)).ToList(); // monsters stay out of the town
        if (stairs.Count == 0) return false;
        // The strong go where there is enough mana for them: mostly down, and up only as far as they can breathe. A wave changes that.
        var down = stairs.Where(t => StairsTo(t) > t).ToList();
        var up = stairs.Where(t => StairsTo(t) < t && Bears(FloorOf(StairsTo(t) / W), need)).ToList();
        if (gasps && down.Count == 0) return false;
        if (down.Count + up.Count == 0) return false;
        bool sink = down.Count > 0 && (gasps || up.Count == 0 || (calm ? Rng.Chance(down.Count / (double)(down.Count + up.Count)) : Rng.Chance(WaveAt(floor) > 0.15 ? 0.25 : DensityOf(floor) > need + 0.25 ? 0.45 : 0.6)));
        int goal = Rng.Pick(sink ? down : up);
        if (FindPath(c.X, c.Y, goal % W, goal / W, Roomy(8000)) is not { } way) return false;
        way.Insert(0, StairsTo(goal));
        SetGoal(c, Goal.Travel);
        c.Path = way;
        return true;
    }

    // ---- Digging ----

    /// <summary>Work per tick. Zero without a tool or a skill.</summary>
    private static double DigPower(Creature c) => (c.Mod(Stat.Dig) + (c.HasPickaxe ? 0.8 : 0)) * (0.7 + c.Strength * 0.04);

    /// <summary>Deeper rock is harder.</summary>
    private double Hardness(int tile) => 45 * (1 + 0.5 * FloorOf(tile / W));

    /// <summary>True for rock that may be removed. The outer walls of a floor always hold.</summary>
    public bool Diggable(int tile) => Rock[tile] && Surface[tile] == Ground.Cave && !IsEdge(tile % W, tile / W % FloorHeight)
        && _openTiles[FloorOf(tile / W)] < W * FloorHeight * Def.MaxOpenShare;

    private void DigOut(int tile, Creature? by)
    {
        Rock[tile] = false;
        Moss[tile] = 0;
        _digProgress[tile] = 0;
        _openTiles[FloorOf(tile / W)]++;
        if (tile / W < FloorHeight) _ways?.Clear();
        if (by == null) return;
        TilesDug++;
        by.Deeds[(int)Deed.TilesDug]++;
        FindInRock(by, tile);
        GainXp(by, 0.5);
        if (by.Colony is not { } colony) return;
        MarkNest(colony, tile);
    }

    /// <summary>One tick of work on the chosen rock.</summary>
    private void Dig(Creature c)
    {
        int tile = c.GoalY * W + c.GoalX;
        if (!Diggable(tile) || TickCount > c.GoalUntil) { c.Goal = Goal.Idle; return; }
        if (Dist(c.X, c.Y, c.GoalX, c.GoalY) > 1)
        {
            if (c.Path is { Count: > 0 }) FollowPath(c, Goal.Dig); else StepTowards(c, c.GoalX, c.GoalY);
            return;
        }
        _digProgress[tile] += (float)DigPower(c);
        if (_digProgress[tile] < Hardness(tile)) return;
        DigOut(tile, c);
        // Keep going in the same direction for a while: this makes tunnels instead of holes.
        int next = tile + c.DigStep;
        if (c.DigLeft-- > 0 && c.DigStep != 0 && Diggable(next))
        { c.GoalX = next % W; c.GoalY = next / W; c.GoalUntil = TickCount + 500; }
        else c.Goal = Goal.Idle;
    }

    /// <summary>Someone with a pickaxe looks for a wall worth breaking, best of all one with a cave behind it.</summary>
    private bool StartTunnel(Creature c)
    {
        if (DigPower(c) <= 0 || !Rng.Chance(0.02)) return false;
        int best = -1, bestStep = 0, bestLength = 0;
        double bestScore = 0;
        for (int i = 0; i < 30; i++)
        {
            int x = c.X + Rng.Between(-6, 6), y = c.Y + Rng.Between(-6, 6);
            if (!Open(x, y) || Nest[y * W + x] || !CanSee(c.X, c.Y, x, y)) continue;
            var (dx, dy) = Dirs[Rng.Next(4)];
            int step = dy * W + dx, first = y * W + x + step, length = 0;
            if (!Diggable(first)) continue;
            while (length < 9 && Diggable(first + length * step)) length++;
            bool opens = !Rock[first + length * step] && !Nest[first + length * step];
            double score = opens ? 20 - length : Rng.NextDouble();
            if (score <= bestScore) continue;
            (best, bestStep, bestLength, bestScore) = (first, step, opens ? length : Rng.Between(1, 4), score);
        }
        if (best < 0) return false;
        SetGoal(c, Goal.Dig);
        (c.GoalX, c.GoalY, c.DigStep, c.DigLeft, c.GoalUntil) = (best % W, best / W, bestStep, bestLength - 1, TickCount + 500);
        return true;
    }

    private bool _toolSeen;
    /// <summary>Clever hands make a pickaxe once they know how.</summary>
    private void ConsiderTools(Creature c)
    {
        if (c.HasPickaxe || !c.Knows("toolmaking") || !Rng.Chance(0.05)) return;
        c.HasPickaxe = true;
        c.Log(TickCount, "Made a pickaxe from stone and bone");
        if (_toolSeen) return;
        _toolSeen = true;
        Record(Importance.Normal, $"{c.FullName} has made the first tool of this world: a pickaxe", c);
    }
}
