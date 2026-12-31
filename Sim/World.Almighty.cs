namespace IsekaiSim;

/// <summary>
/// A god without limits. While "Almighty" is on, nothing is refused because of a rule of nature: beings can be put anywhere,
/// bodies can hold any skill, and numbers may go far beyond what is born. What cannot be done as asked is done as near as possible.
/// </summary>
public sealed partial class World
{
    /// <summary>No limits for the god. A setting of the player, off for tests and simulations.</summary>
    public bool Almighty { get; set; }
    /// <summary>While a god gives something, bodies and unique skills do not object.</summary>
    [NotSaved] private bool _free;
    /// <summary>While many are made at once, only one line is written.</summary>
    [NotSaved] private bool _quiet;

    private bool OutOfWorld(int x, int y) => x < 0 || y < 0 || x >= W || y >= H;

    /// <summary>Finds room for something at a place, or makes it. Changes the place to the one that was found. Returns why not, or null.</summary>
    private string? MakeRoom(ref int x, ref int y, Func<int, bool>? also = null)
    {
        if (OutOfWorld(x, y)) return "There is nothing out there";
        if (!Almighty) return GroundProblem(x, y);
        int tile = y * W + x, floor = FloorOf(y);
        bool edge = IsEdge(x, y % FloorHeight);
        if (Rock[tile] && !TownRow(y) && !edge && Surface[tile] == Ground.Cave)
        {
            // Inside the rock a small chamber opens.
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (!IsEdge(x + dx, y % FloorHeight + dy) && Rock[tile + dy * W + dx] && Surface[tile + dy * W + dx] == Ground.Cave) DigOut(tile + dy * W + dx, null);
            Connect(floor);
        }
        for (int r = 0; r < Math.Max(W, FloorHeight); r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 1 || nx >= W - 1 || ny < 0 || ny >= H || FloorOf(ny) != floor || !Open(nx, ny) || also != null && !also(ny * W + nx)) continue;
                    (x, y) = (nx, ny);
                    return null;
                }
        return "There is no room on this floor";
    }

    /// <summary>The nest of a queen who was put somewhere by a god: in the nearest rock, however crowded, and if there is none, in rock that grows for her.</summary>
    private (int Middle, int Entrance) NestAt(int x, int y)
    {
        // Rock nearby is best, then any on this floor.
        if (NestSiteNear(x, y, out _) is { } near) return near;
        int floor = FloorOf(y), top = floor * FloorHeight;
        int mx = Math.Clamp(x, 7, W - 8), my = Math.Clamp(y - top, 7, FloorHeight - 8) + top;
        var filled = new HashSet<int>();
        // A hill of stone, with the queen in its heart and one way out. Whatever is in the way stays free.
        for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int t = (my + dy) * W + mx + dx;
                if (dx * dx + dy * dy > 12 || Rock[t] || Surface[t] != Ground.Cave || _link[t] != 0 || Burrow[t] || Nest[t] || Traps.ContainsKey(t) || Waystones.Contains(t) || Corpses.Exists(k => k.Y * W + k.X == t) || LooseItems.Exists(l => l.Y * W + l.X == t)
                    || Chests.Exists(k => k.Y * W + k.X == t) || Core != null && Dist(t % W, t / W, Core.X, Core.Y) <= 3 || Creatures.Exists(c => c.Y * W + c.X == t) || _newborn.Exists(c => c.Y * W + c.X == t)) continue;
                FillUp(t);
                filled.Add(t);
            }
        AfterFilling(filled);
        Connect(floor);
        int ex = mx, ey = my + 5 < top + FloorHeight - 1 ? my + 5 : my - 5;
        for (int r = 4; r < 40; r++)
        {
            var way = Dirs.Select(d => (X: mx + d.X * r, Y: my + d.Y * r)).FirstOrDefault(p => p.X > 0 && p.X < W - 1 && p.Y > top && p.Y < top + FloorHeight - 1 && Open(p.X, p.Y));
            if (way != default) { (ex, ey) = way; break; }
        }
        return (my * W + mx, ey * W + ex);
    }

    /// <summary>Makes sure that everything open on a floor can be reached: from every cut off part a narrow tunnel leads to the rest.</summary>
    private void Connect(int floor)
    {
        int size = W * FloorHeight, first = floor * size;
        for (int guard = 0; guard < 40; guard++)
        {
            var part = new int[size];
            var sizes = new List<int>();
            var open = new Queue<int>();
            for (int i = 0; i < size; i++)
            {
                if (part[i] != 0 || Rock[first + i]) continue;
                int id = sizes.Count + 1, n = 0;
                part[i] = id;
                open.Enqueue(i);
                while (open.TryDequeue(out int p))
                {
                    n++;
                    foreach (var (dx, dy) in Dirs) { int q = p + dy * W + dx; if (q >= 0 && q < size && part[q] == 0 && !Rock[first + q]) { part[q] = id; open.Enqueue(q); } }
                }
                sizes.Add(n);
            }
            if (sizes.Count <= 1) return;
            // From the smallest part through the rock to anything else.
            int small = sizes.IndexOf(sizes.Min()) + 1;
            var from = new int[size];
            Array.Fill(from, -2);
            for (int i = 0; i < size; i++) if (part[i] == small) { from[i] = -1; open.Enqueue(i); }
            int end = -1;
            while (end < 0 && open.TryDequeue(out int p))
                foreach (var (dx, dy) in Dirs)
                {
                    int q = p + dy * W + dx;
                    if (q < 0 || q >= size || from[q] != -2 || IsEdge(q % W, q / W) || Rock[first + q] && Surface[first + q] != Ground.Cave) continue;
                    from[q] = p;
                    if (part[q] != 0) { end = q; break; }
                    open.Enqueue(q);
                }
            if (end < 0) return;
            for (int p = from[end]; p >= 0 && part[p] != small; p = from[p]) if (Rock[first + p]) DigOut(first + p, null);
        }
    }

    /// <summary>A monster that a god puts into the town is not a guest. The town takes up arms, and whoever survives runs home in the end.</summary>
    private void StormTown(Creature c)
    {
        if (!HasTown || !TownRow(c.Y) || !Invader(c)) return;
        var storm = Calamities.Find(k => k.Kind == GodPower.Stampede && !k.Retreating);
        if (storm == null)
        {
            Calamities.RemoveAll(k => k.Kind == GodPower.Stampede);
            storm = new Calamity { Kind = GodPower.Stampede, Floor = 0, Started = TickCount };
            Calamities.Add(storm);
            GodRecord(Importance.Major, $"Something stands between the houses of {Town!.Name} that has not come up the stairs", c);
        }
        storm.Until = Math.Max(storm.Until, TickCount + 2L * Def.TicksPerDay);
        if (!storm.Members.Contains(c)) storm.Members.Add(c);
    }

    /// <summary>Several beings of one kind at once, around a place.</summary>
    public GodAnswer CreateMany(Blueprint blueprint, int x, int y, int count)
    {
        count = Math.Clamp(count, 1, 500);
        if (count == 1) return CreateBeing(blueprint, x, y);
        int made = 0, colonies = Colonies.Count, reach = (int)Math.Ceiling(Math.Sqrt(count) * 0.8);
        GodAnswer last = default;
        Creature? first = null;
        _quiet = true;
        try
        {
            for (int i = 0; i < count; i++)
            {
                int nx = x, ny = y;
                for (int t = 0; t < 12 && i > 0; t++)
                {
                    int tx = x + Rng.Between(-reach, reach), ty = y + Rng.Between(-reach, reach);
                    if (OutOfWorld(tx, ty) || FloorOf(ty) != FloorOf(y) || !Open(tx, ty)) continue;
                    (nx, ny) = (tx, ty);
                    break;
                }
                last = CreateBeing(blueprint, nx, ny);
                if (!last.Done) break;
                made++;
                first ??= LastCreated;
            }
        }
        finally { _quiet = false; }
        if (made == 0) return last;
        LastCreated = first;
        var s = first!.Species;
        string what = Colonies.Count > colonies ? $"{Colonies.Count - colonies} queens with their colonies" : $"{made} {Many(s)}";
        GodRecord(s.Tier >= 3 || made >= 50 ? Importance.Major : Importance.Normal, $"Out of nothing, by the will of a god, {what} appear {Where(y)}", first);
        return Done($"{what.Capital()} open their eyes{(made < count ? $". For more {last.Text}" : "")}");
    }

    /// <summary>Takes creatures out of the world without a trace: no bodies, no grief. With a species only those.</summary>
    public GodAnswer Unmake(int x, int y, int radius, string speciesId = "")
    {
        if (OutOfWorld(x, y)) return No("There is nothing out there");
        var gone = Creatures.Where(c => c.Alive && FloorOf(c.Y) == FloorOf(y) && (c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y) <= (radius + 0.5) * (radius + 0.5) && (speciesId == "" || c.Species.Id == speciesId || c.Species.MadeFrom == speciesId)).ToList();
        return UnmakeAll(gone, Where(y));
    }

    /// <summary>The same for a whole kind, wherever it is.</summary>
    public GodAnswer UnmakeKind(string speciesId) => UnmakeAll(Creatures.Where(c => c.Alive && (c.Species.Id == speciesId || c.Species.MadeFrom == speciesId)).ToList(), "everywhere");

    private GodAnswer UnmakeAll(List<Creature> gone, string where)
    {
        if (gone.Count == 0) return No("Nobody is there who could be unmade");
        if (Unpaid(GodPower.Smite, gone.Count * 0.5, out var poor)) return poor;
        foreach (var c in gone)
        {
            if (c.Hidden) LeaveBurrow(c);
            foreach (var i in c.Items) Drop(i, c.X, c.Y);
            c.Items.Clear();
            c.CoreSize = 0;
            c.Unmade = true;
            if (gone.Count <= 40) Show("burst", c.X, c.Y);
            Die(c, "being unmade by a god");
        }
        var kinds = gone.GroupBy(c => c.Species).OrderByDescending(g => g.Count()).ToList();
        string who = gone.Count == 1 ? gone[0].FullName : kinds.Count == 1 ? $"{gone.Count} {Many(kinds[0].Key)}" : $"{gone.Count} creatures";
        GodRecord(gone.Count >= 50 ? Importance.Major : Importance.Normal, $"{who.Capital()} {(gone.Count == 1 ? "has" : "have")} stopped existing {where}. Nobody quite remembers what was there");
        _deed = GodPower.Unmake;
        foreach (var c in gone) _struck[c.Species.Lineage] = _struck.GetValueOrDefault(c.Species.Lineage) + 1;
        return Done($"{who.Capital()} {(gone.Count == 1 ? "is" : "are")} gone", gone[0]);
    }

    /// <summary>Turns the ground around a place into another landscape. The walls stay.</summary>
    public GodAnswer ShapeLand(int x, int y, int radius, string biomeId)
    {
        if (OutOfWorld(x, y)) return No("There is nothing out there");
        if (TownRow(y)) return No("The town likes its meadows as they are");
        if (Content.Biomes.Find(b => b.Id == biomeId) is not { } land) return No("Nobody has ever seen such a landscape");
        var area = GodArea(x, y, Math.Clamp(radius, 0, 40)).ToList();
        if (area.Count == 0) return No("There is nothing out there");
        if (Unpaid(GodPower.Moss, Math.Max(0.5, area.Count / 40.0), out var poor)) return poor;
        var f = Floors[FloorOf(y)].Def;
        foreach (int t in area) { Biome[t] = land.Number; _growth[t] = GrowthAt(t, f); }
        GodRecord(Importance.Minor, $"The land {Where(y)} has changed. It is {land.Name} now");
        return Done($"{land.Name} spreads here", y: y);
    }

    /// <summary>Calls a wave of mana from the depths. It rises to the given floor, 0 is the surface.</summary>
    /// <summary>Builds a special place around a spot.</summary>
    public GodAnswer MakePlace(int x, int y, string id)
    {
        if (OutOfWorld(x, y)) return No("There is nothing out there");
        if (TownRow(y)) return No("The people of the town would ask questions");
        if (Content.Places.Find(p => p.Id == id) is not { } def) return No("Nobody has ever seen such a place");
        if (!Almighty && FloorNumber(FloorOf(y)) < def.FromFloor) return No($"Such a place belongs deeper, to floor {def.FromFloor} at least");
        if (Unpaid(GodPower.OpenRock, 4, out var poor)) return poor;
        if (BuildPlace(def, x, y, "a god") is not { } p) return No("There is another special place too close by");
        p.Tell(TickCount, "Appeared from one moment to the next");
        GodRecord(Importance.Normal, $"{p.Name.Capital()} has appeared {Where(y)}, and looks as if it had always been there");
        return Done($"{p.Name.Capital()} stands {Where(y)}", y: y);
    }

    public GodAnswer CallMood(string id, int floor)
    {
        if (Content.Moods.Find(m => m.Id == id) is not { } def) return No("Nobody knows that mood");
        if (floor == -1)
        {
            if (Unpaid(GodPower.Blessings, Floors.Count - FirstDungeonFloor, out var none)) return none;
            for (int z = FirstDungeonFloor; z < Floors.Count; z++) StartMood(def, z);
            _deed = null; // weather is weather
            return Done($"{def.Name} comes over the whole dungeon");
        }
        if (floor < FirstDungeonFloor || floor >= Floors.Count) return No("Only the dungeon has moods like that");
        if (Unpaid(GodPower.Blessings, 1, out var poor)) return poor;
        StartMood(def, floor);
        _deed = null; // weather is weather
        return Done($"{def.Name} comes over {FloorText(floor)}");
    }

    public GodAnswer CallWave(double strength, int reach)
    {
        if (Floors.Count < 2) return No("A wave needs depths to rise from");
        if (WaveStrength > 0 && !Almighty) return No("A wave is already rising");
        if (Unpaid(GodPower.ManaStorm, 1 + strength, out var poor)) return poor;
        StartWave(strength, 7, reach);
        _deed = null; // weather is weather
        return Done($"Far below, the mana begins to move. It will rise to {(reach == 0 && HasTown ? Town!.Name : FloorText(Math.Clamp(reach, 0, Floors.Count - 1)))}");
    }
}
