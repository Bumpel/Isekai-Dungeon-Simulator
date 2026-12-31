namespace IsekaiSim;

/// <summary>
/// How the town changes. Prosperity becomes wealth over many weeks, and wealth decides how many homes the town can feed. When there
/// are fewer, carpenters build. When there are more, families leave, houses are boarded up, fall in and disappear in the grass.
/// Nothing is ever simply replaced: old houses stay until somebody renews them, and burnt ones come back in the style of the day.
/// </summary>
public sealed partial class World
{
    private static readonly int[] HomesForLevel = [0, 9, 15, 21, 27, 44, 66];

    // ---- Tiles ----

    private void TownChanged()
    {
        Town!.Version++;
        _ways?.Clear();
        _holes = true;
    }
    private bool _holes;

    /// <summary>What the changes of this hour have cut off becomes forest, so nobody is ever locked in.</summary>
    private void CloseHoles(Town t)
    {
        if (!_holes) return;
        _holes = false;
        var seen = new bool[W * FloorHeight];
        var open = new Queue<int>();
        int start = t.Plan!.GateY * W + t.Plan.GateX, reached = 1;
        seen[start] = true;
        open.Enqueue(start);
        while (open.TryDequeue(out int i))
            foreach (var (dx, dy) in Dirs) { int n = i + dy * W + dx; if (n >= 0 && n < seen.Length && !Rock[n] && !seen[n]) { seen[n] = true; reached++; open.Enqueue(n); } }
        if (reached == _openTiles[0]) return;
        var lost = new HashSet<int>();
        for (int i = 0; i < seen.Length; i++) if (!Rock[i] && !seen[i]) lost.Add(i);
        foreach (int i in lost) Block(i, Ground.Tree);
        MakeRoom(t, lost);
        _ways?.Clear();
    }

    private void Block(int tile, int ground)
    {
        if (!Rock[tile]) { Rock[tile] = true; _openTiles[0]--; }
        Surface[tile] = ground;
        _ways?.Clear();
    }

    private void Unblock(int tile, int ground)
    {
        if (Rock[tile]) { Rock[tile] = false; _openTiles[0]++; }
        Surface[tile] = ground;
        _ways?.Clear(); // another ground, other ways. A single tree that is cut for firewood counts too
    }

    /// <summary>Whoever and whatever stands or lies on these tiles moves to the nearest free place.</summary>
    private void MakeRoom(Town t, HashSet<int> tiles)
    {
        int Beside(int tile)
        {
            for (int r = 1; r < 12; r++)
                foreach (var (x, y) in Rim(new Area(tile % W - r, tile / W - r, 2 * r + 1, 2 * r + 1)))
                    if (InPlan(x, y) && !Rock[y * W + x] && !tiles.Contains(y * W + x) && _link[y * W + x] == 0) return y * W + x;
            return (t.Plan!.Square.Y + 1) * W + t.Plan.Square.MiddleX;
        }
        foreach (var c in Creatures.Concat(_newborn).Concat(t.Folk))
        {
            int at = c.Y * W + c.X;
            if (!tiles.Contains(at)) continue;
            int to = Beside(at);
            (c.PrevX, c.PrevY, c.X, c.Y, c.LastMoveTick) = (c.X, c.Y, to % W, to / W, TickCount);
            Note(c);
        }
        foreach (var a in t.Animals) if (tiles.Contains(a.Y * W + a.X)) { int to = Beside(a.Y * W + a.X); (a.PrevX, a.PrevY, a.X, a.Y) = (to % W, to / W, to % W, to / W); }
        foreach (var k in Corpses) if (tiles.Contains(k.Y * W + k.X)) { int to = Beside(k.Y * W + k.X); (k.X, k.Y) = (to % W, to / W); }
        foreach (var k in LooseItems) if (tiles.Contains(k.Y * W + k.X)) { int to = Beside(k.Y * W + k.X); (k.X, k.Y) = (to % W, to / W); }
        foreach (var k in LooseCores) if (tiles.Contains(k.Y * W + k.X)) { int to = Beside(k.Y * W + k.X); (k.X, k.Y) = (to % W, to / W); }
        foreach (int tile in tiles) Traps.Remove(tile);
        Chests.RemoveAll(k => tiles.Contains(k.Y * W + k.X));
        AfterFilling(tiles);
    }

    /// <summary>Sets a piece of wall or fence, unless it would lock somebody in or something is in the way.</summary>
    private bool WallUp(int tile, int ground, bool ring)
    {
        if (!InPlan(tile % W, tile / W) || _link[tile] != 0 || Rock[tile] && Surface[tile] is not (Ground.Tree or Ground.Palisade)) return false;
        if (Surface[tile] is Ground.Wood or Ground.Bridge) return false;
        // People want to walk along both sides of a great wall.
        if (ring) foreach (var (dx, dy) in Dirs) { int n = tile + dy * W + dx; if (InPlan(n % W, n / W) && Surface[n] == Ground.Tree) Unblock(n, Ground.Grass); }
        if (!Rock[tile])
        {
            if (WouldSplit(tile)) return false;
            foreach (var o in Town!.Things.Where(o => o.Wide == 0 && o.X == tile % W && o.Y == tile / W).ToList()) Town.Things.Remove(o);
            MakeRoom(Town, [tile]);
        }
        Block(tile, ground);
        return true;
    }

    // ---- Things that stand around ----

    private TownThing? Put(Town t, string kind, int x, int y, int wide, string text = "")
    {
        for (int i = 0; i < Math.Max(1, wide); i++)
        {
            int tile = y * W + x + i;
            if (!InPlan(x + i, y) || Rock[tile] || _link[tile] != 0 || Surface[tile] == Ground.Wood || t.Things.Exists(o => o.Y == y && x + i >= o.X && x + i < o.X + Math.Max(1, o.Wide))) return null;
            if (wide > 0 && t.Buildings.Exists(b => b.DoorX == x + i && b.DoorY == y - 1)) return null; // never in front of a door
        }
        var under = new int[wide];
        for (int i = 0; i < wide; i++)
        {
            int tile = y * W + x + i;
            if (WouldSplit(tile)) { for (int k = 0; k < i; k++) Unblock(tile - i + k, under[k]); return null; }
            under[i] = Surface[tile];
            MakeRoom(t, [tile]);
            Block(tile, Ground.Thing);
        }
        var thing = new TownThing { Kind = kind, X = x, Y = y, Wide = wide, Text = text, Since = TickCount, Under = under };
        t.Things.Add(thing);
        t.Version++;
        return thing;
    }

    private void TakeAway(Town t, TownThing thing)
    {
        t.Things.Remove(thing);
        t.Version++;
        for (int i = 0; i < thing.Wide; i++) Unblock(thing.Y * W + thing.X + i, thing.Under[i]);
    }

    private static readonly (int X, int Y)[] StallPlaces = [(2, 1), (11, 1), (2, 4), (11, 4), (5, 1), (8, 1), (5, 4), (8, 4)];
    private static readonly string[] StallKinds = ["stall_red", "stall_blue", "stall_green"];
    private static bool IsStall(TownThing o) => o.Kind.StartsWith("stall_", StringComparison.Ordinal);

    private bool AddStall(Town t)
    {
        var s = t.Plan!.Square;
        int n = t.Things.Count(IsStall);
        foreach (var (x, y) in StallPlaces) if (x < s.W - 1 && Put(t, StallKinds[n % 3], s.X + x, s.Y + y, 2) != null) return true;
        return false;
    }

    // ---- Buildings ----

    public BuildingDef? DefOf(Building b) => Content.Buildings.Find(d => d.Id == b.Kind);

    /// <summary>What a building is called, for example "House of the Alderwood family".</summary>
    public string NameOf(Building b) => b.Name != "" ? b.Name : StageOf(DefOf(b), b) is { } stage ? stage.Name : b.Kind != "house" ? DefOf(b)?.Name ?? b.Kind.Capital() : b.Family != "" ? $"House of the {b.Family} family" : "Empty house";

    private Building Found(Town t, Lot lot, int w, int h)
    {
        var def = Content.Buildings.Find(d => d.Id == lot.Kind);
        if (def != null) (w, h) = def.SizeAt(t.Level);
        var b = new Building { Kind = lot.Kind, DoorX = lot.DoorX, DoorY = lot.DoorY, Lot = t.Plan!.Lots.IndexOf(lot), Built = TickCount, Changed = TickCount };
        Shape(b, lot, w, h);
        if (def is { Names.Count: > 0 }) b.Name = Rng.Pick(def.Names);
        lot.Taken = true;
        t.Buildings.Add(b);
        return b;
    }

    /// <summary>The door never moves, so the way to it stays the same.</summary>
    private static void Shape(Building b, Lot lot, int w, int h)
    {
        (b.W, b.H) = (Math.Min(w, lot.Area.W), Math.Min(h, lot.Area.H));
        b.X = Math.Clamp(lot.DoorX - b.W / 2, lot.Area.X, lot.Area.X + lot.Area.W - b.W);
        // The door may not end up in a corner.
        if (b.DoorX <= b.X) b.X = b.DoorX - 1; else if (b.DoorX >= b.X + b.W - 1) b.X = b.DoorX - b.W + 2;
        b.Y = lot.DoorY - b.H + 1;
    }

    /// <summary>Puts up the walls. Everything around them is cleared, so that one can always walk around a house.</summary>
    private void Raise(Town t, Building b)
    {
        ClearGround(t, new Area(b.X, b.Y, b.W, b.H), 1);
        var walls = new HashSet<int>();
        for (int y = b.Y; y < b.Y + b.H; y++)
            for (int x = b.X; x < b.X + b.W; x++)
            {
                int tile = y * W + x;
                if (b.Inside(x, y) || x == b.DoorX && y == b.DoorY) Unblock(tile, Ground.Wood);
                else walls.Add(tile);
            }
        MakeRoom(t, walls);
        foreach (int tile in walls) Block(tile, Ground.House);
        TownChanged();
    }

    private void ClearGround(Town t, Area a, int gap)
    {
        foreach (var f in t.Fields.Where(f => f.Area.Touches(a, gap)).ToList()) RemoveField(t, f);
        var wide = new Area(a.X - gap, a.Y - gap, a.W + 2 * gap, a.H + 2 * gap);
        foreach (var o in t.Things.Where(o => wide.Touches(new Area(o.X, o.Y, Math.Max(1, o.Wide), 1))).ToList())
            if (o.Y < a.Y + a.H || o.Kind != "notice_board") TakeAway(t, o);
        for (int y = wide.Y; y < wide.Y + wide.H; y++)
            for (int x = wide.X; x < wide.X + wide.W; x++)
                if (InPlan(x, y) && Surface[y * W + x] is Ground.Tree or Ground.Fence or Ground.Garden) Unblock(y * W + x, Ground.Grass);
    }

    private static bool IsStreet(int ground) => ground is Ground.Path or Ground.Cobble or Ground.Bridge;

    /// <summary>The planned street from a door to the nearest one that is already there.</summary>
    private List<int> WayToStreet(Lot lot)
    {
        var (use, way) = (Uses(), new List<int>());
        int start = (lot.DoorY + 1) * W + lot.DoorX;
        var from = new Dictionary<int, int> { [start] = -1 };
        var open = new Queue<int>();
        open.Enqueue(start);
        while (open.TryDequeue(out int i))
        {
            if (IsStreet(Surface[i]))
            {
                for (int k = from[i]; k >= 0; k = from[k])
                {
                    if (!way.Contains(k)) way.Add(k);
                    // The whole width of the street, not only a trail.
                    foreach (int n in (ReadOnlySpan<int>)[k + 1, k - 1, k + W, k - W]) if (use[n] == Use.Street && !IsStreet(Surface[n]) && !way.Contains(n)) way.Add(n);
                }
                return way;
            }
            foreach (int n in (ReadOnlySpan<int>)[i + 1, i - 1, i + W, i - W]) if (use[n] is Use.Street or Use.Square && from.TryAdd(n, i)) open.Enqueue(n);
        }
        return way;
    }

    private void Pave(Town t, List<int> way)
    {
        foreach (int i in way)
        {
            foreach (var o in t.Things.Where(o => o.Y == i / W && i % W >= o.X && i % W < o.X + Math.Max(1, o.Wide)).ToList()) TakeAway(t, o);
            foreach (var f in t.Fields.Where(f => f.Area.Has(i % W, i / W)).ToList()) RemoveField(t, f);
            Unblock(i, t.Plan!.Water.Contains(i) ? Ground.Bridge : Ground.Path);
        }
        // Trees do not stand directly at the edge.
        foreach (int i in way) foreach (var (dx, dy) in Dirs) { int n = i + dy * W + dx; if (InPlan(n % W, n / W) && Surface[n] == Ground.Tree) Unblock(n, Ground.Grass); }
        if (way.Count > 0) TownChanged();
    }

    private int StyleNow(Town t) => t.Level switch { 0 => 0, 1 => Rng.Chance(0.35) ? 1 : 0, 2 => Rng.Chance(0.25) ? 2 : 1, 3 => Rng.Chance(0.75) ? 2 : 1, _ => Rng.Chance(0.45) ? 3 : 2 };

    private void BeginBuilding(Town t, Lot lot)
    {
        CutTrees(t, 7);
        var b = Found(t, lot, Rng.Between(5, 6), Rng.Chance(0.25 + 0.15 * t.Level) ? 5 : 4);
        (b.Style, b.State, b.Work) = (StyleNow(t), BuildingState.Site, BuildingWork.Build);
        ClearGround(t, lot.Area, 1);
        for (int y = b.Y; y < b.Y + b.H; y++) for (int x = b.X; x < b.X + b.W; x++) Unblock(y * W + x, Ground.Sand);
        Pave(t, WayToStreet(lot));
        if (DefOf(b) is { } def) Record(Importance.Normal, $"{t.Name} is building {A(def.Name.ToLowerInvariant())}");
        TownChanged();
    }

    private void FinishWork(Town t, Building b)
    {
        var work = b.Work;
        (b.Work, b.Progress) = (BuildingWork.None, 0);
        void Tell(string text) => b.Story.Add((TickCount, text));
        switch (work)
        {
            case BuildingWork.Build:
                (b.State, b.Built, b.Changed) = (BuildingState.Standing, TickCount, TickCount);
                Raise(t, b);
                Tell("Built");
                if (b.Kind == "house") MoveIn(t, b); else if (!HallStands(t, b)) { Record(Importance.Major, $"{t.Name} has {A(DefOf(b)?.Name.ToLowerInvariant() ?? b.Kind)} now"); OpenedPlace(b.Kind); }
                Decorate(t, b);
                break;
            case BuildingWork.Enlarge when DefOf(b) is { } def:
                var (w, h) = def.SizeAt(t.Level);
                for (int y = b.Y; y < b.Y + b.H; y++) for (int x = b.X; x < b.X + b.W; x++) Unblock(y * W + x, Ground.Grass);
                Shape(b, t.Plan!.Lots[b.Lot], w, h);
                b.Style = Math.Max(b.Style, StyleNow(t));
                Raise(t, b);
                Tell("Rebuilt, larger than before");
                Record(b.Kind is "guild" or "temple" ? Importance.Major : Importance.Normal, $"The {def.Name.ToLowerInvariant()} of {t.Name} has been rebuilt, larger than before");
                OpenedPlace(b.Kind);
                break;
            case BuildingWork.Rise: HallRises(t, b); break;
            case BuildingWork.Storey: StoreyStands(t, b); break;
            case BuildingWork.Renew:
                b.Style = Math.Min(3, b.Style + 1);
                Tell(b.Style switch { 1 => "Renewed with plaster and shingles", 2 => "Renewed in stone, with a tiled roof", _ => "Renewed in fine stone, with a roof of slate" });
                HouseRenewed(t, b);
                break;
            case BuildingWork.Repair:
                Tell(b.Burnt ? "Built again after the fire" : "Built again from the ruin");
                bool fire = b.Burnt;
                (b.Style, b.State, b.Heritage, b.Burnt, b.Changed) = (Math.Max(b.Style, StyleNow(t)), BuildingState.Standing, false, false, TickCount);
                Raise(t, b);
                if (b.Kind == "house" && !Residents(t, b).Any()) MoveIn(t, b); else if (fire) HouseStandsAgain(t, b);
                if (fire && !t.Buildings.Exists(o => o.Burnt)) Record(Importance.Major, $"The last ruin of the fire is gone. {t.Name} is whole again");
                break;
        }
        TownChanged();
    }

    /// <summary>A few things around a new house: wood, flowers, a bed of vegetables.</summary>
    private void Decorate(Town t, Building b)
    {
        for (int i = 0; i < 4; i++)
        {
            bool side = Rng.Chance(0.5);
            int x = side ? Rng.Chance(0.5) ? b.X - 1 : b.X + b.W : Rng.Between(b.X, b.X + b.W - 1), y = side ? Rng.Between(b.Y + 2, b.Y + b.H - 1) : b.Y + b.H;
            if (Surface[y * W + x] != Ground.Grass || Uses()[y * W + x] == Use.Street) continue;
            string kind = Rng.Pick(side ? new[] { "firewood", "bush", "barrel", "crates" } : ["flowerbed", "flowerbed", "bench"]);
            Put(t, kind, x, y, kind is "firewood" or "barrel" or "crates" ? 1 : 0);
        }
        // A garden behind the house, if there is room between it and the next street.
        if (b.Kind != "house" || !Rng.Chance(0.6)) return;
        int gy = b.Y - 2, length = Rng.Between(3, 4);
        for (int x = b.X; x < b.X + length; x++)
            if (InPlan(x, gy) && Surface[gy * W + x] == Ground.Grass && Uses()[gy * W + x] is Use.Free or Use.Lot) Surface[gy * W + x] = Ground.Garden;
        _ways?.Clear(); // another ground, other ways
    }

    // ---- Trees and fields ----

    /// <summary>The carpenters take the trees that are nearest to the town. So the grove shrinks from the inside.</summary>
    private void CutTrees(Town t, int count)
    {
        var (s, near) = (t.Plan!.Square, new List<(int Far, int Tile)>());
        for (int i = W; i < W * (FloorHeight - 1); i++)
        {
            if (Surface[i] != Ground.Tree || !InPlan(i % W, i / W)) continue;
            bool edge = false;
            foreach (var (dx, dy) in Dirs) edge |= !Rock[i + dy * W + dx];
            if (edge) near.Add((Math.Abs(i % W - s.MiddleX) + Math.Abs(i / W - s.MiddleY) * 5 / 4 + Fixed(i) % 9, i));
        }
        foreach (var (_, tile) in near.OrderBy(n => n.Far).ThenBy(n => n.Tile).Take(count)) Unblock(tile, Ground.Grass);
    }

    /// <summary>A number that is always the same for one tile.</summary>
    private static int Fixed(int tile) { uint h = (uint)tile * 2654435761u; return (int)((h ^ (h >> 15)) & 0x7fffffff); }

    /// <summary>Forest comes back where nobody lives.</summary>
    private void GrowTrees(Town t, int tries)
    {
        var use = Uses();
        HashSet<int>? used = null;
        for (; tries > 0; tries--)
        {
            int i = Rng.Next(W * FloorHeight), x = i % W, y = i / W;
            if (Rock[i] || Surface[i] != Ground.Grass || use[i] is Use.Square or Use.Mouth or Use.Yard or Use.Graves || t.Plan!.Road.Contains(i)) continue;
            int trees = 0;
            foreach (var (dx, dy) in Dirs) if (Surface[i + dy * W + dx] == Ground.Tree) trees++;
            if (trees < 2 && !Rng.Chance(0.04) || t.Buildings.Exists(b => new Area(b.X, b.Y, b.W, b.H).Touches(new Area(x, y, 1, 1), b.State is BuildingState.Empty or BuildingState.Ruin ? 2 : t.Wealth < 0.5 ? 4 : 7))) continue;
            used ??= Occupied(t);
            if (used.Contains(i) || t.Things.Exists(o => o.X == x && o.Y == y) || _link[i] != 0 || WouldSplit(i)) continue;
            Block(i, Ground.Tree);
            AfterFilling([i]);
            TownChanged();
        }
    }

    private HashSet<int> Occupied(Town t)
    {
        var used = Occupied();
        foreach (var c in t.Folk) used.Add(c.Y * W + c.X);
        foreach (var a in t.Animals) used.Add(a.Y * W + a.X);
        return used;
    }

    private void PlantField(Town t, Area a)
    {
        for (int y = a.Y; y < a.Y + a.H; y++) for (int x = a.X; x < a.X + a.W; x++) if (!Rock[y * W + x] && Surface[y * W + x] == Ground.Grass) Surface[y * W + x] = Ground.Field;
        t.Fields.Add(new TownField { Area = a, Crop = Rng.Next(3) });
        _ways?.Clear();
    }

    private void RemoveField(Town t, TownField f)
    {
        t.Fields.Remove(f);
        for (int y = f.Area.Y; y < f.Area.Y + f.Area.H; y++) for (int x = f.Area.X; x < f.Area.X + f.Area.W; x++) if (Surface[y * W + x] == Ground.Field) Surface[y * W + x] = Ground.Grass;
        TownChanged();
    }

    private void FieldDay(Town t)
    {
        int wanted = Math.Clamp(t.Folk.Count(c => c.Person!.Job == "farmer") * 3 / 4, 1, 14);
        if (t.Fields.Count > wanted + 1 && Rng.Chance(0.1)) RemoveField(t, t.Fields[^1]);
        if (t.Fields.Count < wanted && Rng.Chance(0.2) && NewField(t) && t.Fields.Count > 3) Record(Importance.Minor, $"The farmers of {t.Name} have cleared a piece of forest for a new field");
    }

    private bool NewField(Town t)
    {
        // While the town is small there is room between the houses and the forest. These fields are the first to be built over.
        if (t.Level < 2 && t.Fields.Count < 4)
        {
            var (use, square) = (Uses(), t.Plan!.Square);
            Area best = default;
            int near = 30;
            for (int tries = 0; tries < 200; tries++)
            {
                var a = new Area(square.MiddleX + Rng.Between(-34, 34), square.MiddleY + Rng.Between(-20, 20), Rng.Between(6, 8), Rng.Between(4, 5));
                int far = Math.Abs(a.MiddleX - square.MiddleX) + Math.Abs(a.MiddleY - square.MiddleY), trees = 0;
                if (far >= near || !InPlan(a.X - 1, a.Y - 1) || !InPlan(a.X + a.W, a.Y + a.H) || t.Buildings.Exists(b => new Area(b.X, b.Y, b.W, b.H).Touches(a, 2)) || t.Fields.Exists(f => f.Area.Touches(a, 1))) continue;
                for (int y = a.Y; y < a.Y + a.H; y++) for (int x = a.X; x < a.X + a.W; x++) trees += use[y * W + x] is not (Use.Free or Use.Lot) || Surface[y * W + x] is not (Ground.Grass or Ground.Tree) ? 99 : Surface[y * W + x] == Ground.Tree ? 1 : 0;
                if (trees < 12 && FieldWay(a) != null) (best, near) = (a, far);
            }
            if (best.W > 0)
            {
                foreach (int i in FieldWay(best)!) if (Surface[i] == Ground.Tree) Unblock(i, Ground.Grass);
                for (int y = best.Y; y < best.Y + best.H; y++) for (int x = best.X; x < best.X + best.W; x++) if (Surface[y * W + x] == Ground.Tree) Unblock(y * W + x, Ground.Grass);
                PlantField(t, best);
                TownChanged();
                return true;
            }
        }
        foreach (var a in t.Plan!.Fields)
        {
            if (t.Fields.Exists(f => f.Area == a) || t.Buildings.Exists(b => new Area(b.X, b.Y, b.W, b.H).Touches(a, 2)) || FieldWay(a) is not { } way) continue;
            // A trail through the forest, so that the farmers can reach it.
            foreach (int i in way) if (Surface[i] == Ground.Tree) Unblock(i, Ground.Grass);
            for (int y = a.Y - 1; y <= a.Y + a.H; y++) for (int x = a.X - 1; x <= a.X + a.W; x++) if (InPlan(x, y) && Surface[y * W + x] == Ground.Tree) Unblock(y * W + x, Ground.Grass);
            PlantField(t, a);
            TownChanged();
            return true;
        }
        return false;
    }

    /// <summary>Shortest way from a street to a field through grass and forest, or null if walls or water are in between.</summary>
    private List<int>? FieldWay(Area a)
    {
        int start = a.MiddleY * W + a.MiddleX;
        var from = new Dictionary<int, int> { [start] = -1 };
        var open = new Queue<int>();
        open.Enqueue(start);
        while (open.TryDequeue(out int i))
        {
            if (IsStreet(Surface[i]))
            {
                var way = new List<int>();
                for (int k = from[i]; k >= 0; k = from[k]) way.Add(k);
                return way;
            }
            foreach (int n in (ReadOnlySpan<int>)[i + 1, i - 1, i + W, i - W])
                if (InPlan(n % W, n / W) && (!Rock[n] || Surface[n] == Ground.Tree) && Surface[n] != Ground.Wood && from.TryAdd(n, i)) open.Enqueue(n);
        }
        return null;
    }

    // ---- Every day ----

    private void TownGrowth(Town t)
    {
        if (t.Plan is not { } plan) return;
        // Prosperity becomes wealth slowly. Fame helps, because people who come for the dungeon sleep and eat here.
        t.Wealth += (t.Prosperity - t.Wealth) * 0.02;
        double years = Day / Def.DaysPerYear;
        t.HomesWanted = (int)((4 + 9 * t.Wealth + 2 * t.RenownLevel + Math.Min(1, t.Wealth) * Math.Min(years, 12) + Math.Clamp(t.Wealth - 0.4, 0, 1) * Math.Clamp((years - 3) * 1.6, 0, 40)) * (1 + 0.35 * Math.Min(2, Room - 1)) * LawFactor("homes") * TownSpeed);
        t.HomesWanted = Math.Min(t.HomesWanted, plan.Lots.Count(l => l.Kind == "house") * (t.Level < 2 ? 1 : Math.Min(4, t.Level)));
        FolkDay(t);
        int homes = t.Homes;
        LevelDay(t, homes);
        DecayDay(t, homes);
        FieldDay(t);
        if (Rng.Chance(homes / 70.0)) CutTrees(t, 1); // firewood
        GrowTrees(t, homes > t.HomesWanted + 1 || t.Wealth < 0.5 ? 250 : 12);
        WallDay(t);
        StreetDay(t);
        RememberDay(t);
        PlanWork(t, homes);
        BuryDay(t);
        CloseHoles(t);
        t.Version++; // seasons and stones
    }

    private void LevelDay(Town t, int homes)
    {
        if (t.Level < HomesForLevel.Length - 1 && homes >= HomesForLevel[t.Level + 1])
        {
            t.Level++;
            Record(t.Level >= 2 ? Importance.Historic : Importance.Major, t.Level switch
            {
                1 => $"{t.Name} is no longer a hamlet. Nine families live here, and people call it a village",
                2 => $"{t.Name} has been given the right to hold a market. Traders come from everywhere",
                3 => $"{t.Name} is a town now. New houses are built of stone",
                4 => $"{t.Name} calls itself a city, and nobody laughs",
                5 => $"{t.Name} is a great city now. There are people here who have never seen the stairs to the dungeon, and some who do not believe in them",
                _ => $"{t.Name} is the capital now. The king has sent a letter that asks, politely, for a room with a view",
            });
        }
        else if (t.Level > 0 && homes < HomesForLevel[t.Level] - 4)
        {
            t.Level--;
            Record(Importance.Major, $"So many have left that {t.Name} is only a {t.LevelName} now");
        }
    }

    private void PlanWork(Town t, int homes)
    {
        var plan = t.Plan!;
        int busy = t.Buildings.Count(b => b.Work != BuildingWork.None), crews = (int)((1 + (t.Level + 1) / 2) * LawFactor("crews") + 0.5);
        void Start(Building b, BuildingWork work) => (b.Work, b.Progress) = (work, 0);
        // After a fire everyone helps. The houses of those who still have a family come first.
        foreach (var b in t.Buildings.Where(b => b is { State: BuildingState.Ruin, Burnt: true, Work: BuildingWork.None } && TickCount > b.BurnsUntil + 3L * Def.TicksPerDay).OrderBy(b => b.Kind == "house").ThenBy(b => !Residents(t, b).Any()).ToList())
        {
            if (busy >= crews + 1) return;
            if (b.Kind == "house" && (homes >= t.HomesWanted && !Residents(t, b).Any() || !Rng.Chance(0.25))) continue;
            Start(b, BuildingWork.Repair);
            busy++;
        }
        if (busy >= crews) return;
        // Things the town has become large enough for.
        foreach (var def in Content.Buildings)
        {
            if (def.Vanishes || def.City || def.FromLevel > t.Level || t.Buildings.Exists(b => b.Kind == def.Id) || plan.Lots.Find(l => l.Kind == def.Id && !l.Taken) is not { } lot || !Rng.Chance(0.12)) continue;
            BeginBuilding(t, lot);
            return;
        }
        bool Bigger(Building b, BuildingDef d) { var (w, h) = d.SizeAt(t.Level); var a = plan.Lots[b.Lot].Area; return Math.Min(w, a.W) > b.W || Math.Min(h, a.H) > b.H; }
        if (Rng.Chance(0.1) && t.Buildings.Find(b => b is { Work: BuildingWork.None, State: BuildingState.Standing } && DefOf(b) is { } d && Bigger(b, d)) is { } small)
        {
            Start(small, BuildingWork.Enlarge);
            CutTrees(t, 6);
            return;
        }
        if (homes < t.HomesWanted)
        {
            // Empty houses first. A new family brings light into them again.
            if (t.Buildings.Find(b => b is { Kind: "house", State: BuildingState.Empty }) is { } empty) { if (Rng.Chance(0.15)) MoveIn(t, empty); return; }
            // Then the floors that have become quiet.
            if (Rng.Chance(0.05) && t.Buildings.Find(b => b is { Kind: "house", State: BuildingState.Standing, Work: BuildingWork.None, MoreFloors: > 0 } && FamiliesIn(t, b) < b.Storeys) is { } quiet) { MoveInAbove(t, quiet); return; }
            if (GrowUpwards(t, full: !plan.Lots.Exists(l => l.Kind == "house" && !l.Taken))) return;
            if (TickCount >= t.NextHouse && Rng.Chance((0.08 + 0.05 * t.Wealth) * Math.Clamp(1 + (t.HomesWanted - homes) / 14.0, 1, 3) * TownSpeed) && plan.Lots.Find(l => l.Kind == "house" && !l.Taken) is { } free)
            {
                t.NextHouse = TickCount + (t.HomesWanted - homes > 12 ? 1L : 3L) * Def.TicksPerDay;
                BeginBuilding(t, free);
                return;
            }
        }
        // Renew what is older than the taste of the time, one step at a time. The oldest houses stay as they are, and some families do not care for fashion.
        int best = t.Level switch { 0 => 0, 1 => 1, 2 => 1, 3 => 2, _ => 3 };
        if (t.Wealth < 0.8 || !Rng.Chance(0.03 + 0.03 * t.Level)) return;
        var old = t.Buildings.Where(b => b is { State: BuildingState.Standing, Heritage: false, Work: BuildingWork.None } && b.Style < (b.Kind != "house" ? Math.Min(3, best + 1) : Fixed(b.DoorX * 7 + b.DoorY) % 4 == 0 ? best - 1 : best) && TickCount - b.Built > 1.5 * Def.DaysPerYear * Def.TicksPerDay).ToList();
        if (old.Count > 0) Start(old.OrderBy(b => b.Kind == "house").ThenBy(b => b.Style).ThenBy(b => b.Built).First(), BuildingWork.Renew);
    }

    /// <summary>What nobody cares for falls apart: boarded windows first, then the roof, then the walls.</summary>
    private void DecayDay(Town t, int homes)
    {
        long day = Def.TicksPerDay;
        if (homes > t.HomesWanted + 2 && Rng.Chance(0.1))
        {
            // Those who came last leave first. The old families stay longest.
            var leaving = t.Buildings.Where(b => b is { Kind: "house", State: BuildingState.Standing, Work: BuildingWork.None, Heritage: false }).MaxBy(b => b.Built + Rng.Next(200) * day);
            if (leaving != null && Missed?.Who.Person!.Home != leaving) MoveOut(t, leaving); // nobody moves away while a child is looked for
        }
        foreach (var b in t.Buildings.ToList())
        {
            if (b.Kind != "house" || b.Work != BuildingWork.None) continue;
            if (b.State == BuildingState.Empty && TickCount - b.Changed > 45 * day && Rng.Chance(0.015))
            {
                (b.State, b.Changed) = (BuildingState.Ruin, TickCount);
                b.Story.Add((TickCount, "The roof has fallen in"));
                Record(Importance.Minor, $"The roof of the old {b.Family} house in {t.Name} has fallen in");
                TownChanged();
            }
            else if (b.State == BuildingState.Ruin && TickCount - b.Changed > 80 * day && Rng.Chance(0.02) && !Residents(t, b).Any())
            {
                for (int y = b.Y; y < b.Y + b.H; y++) for (int x = b.X; x < b.X + b.W; x++) Unblock(y * W + x, Ground.Grass);
                t.Buildings.Remove(b);
                t.Plan!.Lots[b.Lot].Taken = false;
                TownChanged();
            }
        }
        // Market stalls come and go with the money.
        int stalls = t.Things.Count(IsStall), wanted = Math.Clamp(t.Level + (int)(1.6 * t.Wealth + 0.4), 1, 8);
        if (stalls < wanted && Rng.Chance(0.12)) { if (AddStall(t)) TownChanged(); }
        else if (stalls > wanted && Rng.Chance(0.06)) { TakeAway(t, t.Things.Last(IsStall)); TownChanged(); }
    }

    // ---- Streets and walls ----

    private void StreetDay(Town t)
    {
        var plan = t.Plan!;
        // Cobblestones spread from the square, a few steps each day.
        int laid = 0, reach = Math.Min(plan.Streets.Count, t.Level switch { < 2 => 0, 2 => 140, 3 => 420, _ => 9999 });
        for (int k = 0; k < reach && laid < 4 && t.Wealth > 0.6; k++)
            if (Surface[plan.Streets[k]] == Ground.Path) { Surface[plan.Streets[k]] = Ground.Cobble; laid++; }
        // Also below what stands there, so that no hole is left when it goes.
        foreach (var o in t.Things) for (int k = 0; k < o.Wide; k++) if (o.Under[k] == Ground.Path && Surface[(o.Y + 1) * W + o.X + k] == Ground.Cobble) o.Under[k] = Ground.Cobble;
        // Where nobody walks any more, grass grows over the path.
        for (int k = 0; k < 4; k++)
        {
            int i = Rng.Pick(plan.Streets);
            if (Surface[i] != Ground.Path || plan.Road.Contains(i) || plan.Square.Has(i % W, i / W) || t.Buildings.Exists(b => b.State != BuildingState.Ruin && Math.Abs(b.DoorX - i % W) < 9 && Math.Abs(b.DoorY - i / W) < 9)) continue;
            Surface[i] = Ground.Grass;
            _ways?.Clear();
        }
        // Lanterns along the streets in use.
        int lanterns = t.Things.Count(o => o.Kind == "lantern"), wanted = 2 + t.Level * 4 + (t.Level > 1 ? 4 : 0);
        for (int tries = 0; lanterns < wanted && tries < 12; tries++)
        {
            int i = plan.Streets[Rng.Next(Math.Min(plan.Streets.Count, 200 + 120 * t.Level))], x = i % W, y = i / W + (Rng.Chance(0.5) ? -1 : 1);
            if (!InPlan(x, y) || !IsStreet(Surface[i]) || Surface[y * W + x] != Ground.Grass || Uses()[y * W + x] is Use.Street or Use.Lot || t.Things.Exists(o => o.Kind == "lantern" && Dist(o.X, o.Y, x, y) < 7) || Put(t, "lantern", x, y, 1) == null) continue;
            TownChanged();
            break;
        }
        // Trees between the houses, where nothing will be built.
        if (Rng.Chance(0.25) && t.Things.Count(o => o.Kind.StartsWith("tree_", StringComparison.Ordinal)) < 4 + t.Homes * 3 / 2)
            for (int tries = 0; tries < 20; tries++)
            {
                int i = Rng.Next(W * FloorHeight), x = i % W, y = i / W;
                if (!InPlan(x, y) || Surface[i] != Ground.Grass || Rock[i] || Uses()[i] != Use.Free || !t.Buildings.Exists(b => Dist(b.DoorX, b.DoorY, x, y) < 12) || t.Buildings.Exists(b => new Area(b.X, b.Y, b.W, b.H).Touches(new Area(x, y, 1, 1), 2)) || t.Things.Exists(o => o.Wide > 0 && Dist(o.X, o.Y, x, y) < 3)) continue;
                if (Put(t, Rng.Pick(new[] { "tree_oak", "tree_birch", "tree_oak", "tree_pine" }), x, y, 1) == null) continue;
                if (Rng.Chance(0.4)) Put(t, "bush", x + (Rng.Chance(0.5) ? 2 : -2), y, 0);
                TownChanged();
                break;
            }
        if (t.Level >= 2 && Rng.Chance(0.05) && t.Things.Find(o => o.Kind == "well" && plan.Square.Has(o.X, o.Y)) is { } well)
        {
            TakeAway(t, well);
            Put(t, "fountain", well.X, well.Y, 1);
            Record(Importance.Normal, $"A fountain stands on the market square of {t.Name}, where the old well has been");
            TownChanged();
        }
    }

    private void WallDay(Town t)
    {
        var plan = t.Plan!;
        bool Way(int i) => IsStreet(Surface[i]) || Surface[i] == Ground.Water;
        double Built(List<int> tiles, int what) => tiles.Count == 0 ? 1 : tiles.Count(i => Surface[i] == what || Way(i) || what == Ground.Palisade && Surface[i] == Ground.CityWall) / (double)tiles.Count;
        if (t.Wall == 0 && t.Level >= 2 && t.Wealth > 0.7 && Rng.Chance(0.05))
        {
            t.Wall = 1;
            Record(Importance.Major, $"{t.Name} has begun to build a palisade. Not everything that lives below will always stay there");
        }
        else if (t.Wall == 1 && t.Level >= 3 && t.Wealth > 0.8 && Rng.Chance(0.03) && Built(plan.InnerWall, Ground.Palisade) > 0.9)
        {
            t.Wall = 2;
            Record(Importance.Historic, $"The first stone of a city wall has been laid in {t.Name}. The children of today will see it finished");
        }
        if (t.Wall == 0) return;
        var (ring, ground, pace) = t.Wall == 1 ? (plan.InnerWall, Ground.Palisade, 6) : (plan.OuterWall, Ground.CityWall, 3);
        double before = Built(ring, ground), now = before;
        // While the market is empty, nobody carries stones.
        if (t.Wealth > 0.55 && t.Prosperity > 0.3 && before < 1)
        {
            int start = Rng.Chance(0.7) ? 0 : Rng.Next(ring.Count);
            for (int k = 0, done = 0, failed = 0; k < ring.Count && done < pace && failed < 6; k++)
            {
                int i = ring[(start + k) % ring.Count];
                if (Surface[i] == ground || Way(i)) continue;
                if (WallUp(i, ground, ring: true)) done++; else failed++;
            }
            now = Built(ring, ground);
            if (now > before) TownChanged();
            if (before < 0.97 && now >= 0.97) Record(t.Wall == 2 ? Importance.Historic : Importance.Major, t.Wall == 2 ? $"The city wall of {t.Name} is finished" : $"The palisade around {t.Name} is closed");
        }
        // Around the stairs stone comes first of all.
        if (t.Level >= 3) foreach (var (x, y) in Rim(plan.Mouth)) if (Surface[y * W + x] == Ground.Palisade && Rng.Chance(0.1)) { Surface[y * W + x] = Ground.CityWall; t.Version++; }
        // A wall that nobody repairs loses its stones.
        if (t.Wall == 2 && t.Wealth < 0.4 && Rng.Chance(0.2) && Rng.Pick(plan.OuterWall) is var loose && Surface[loose] == Ground.CityWall && !plan.Towers.Contains(loose)) { Unblock(loose, Ground.Grass); TownChanged(); }
        // The palisade is in the way once the stone wall stands. In poor years it simply rots.
        bool old = t.Wall == 2 && now > 0.95;
        if (!old && !(t.Wall == 1 && t.Wealth < 0.45 && Rng.Chance(0.3))) return;
        var left = plan.InnerWall.Where(i => Surface[i] == Ground.Palisade).ToList();
        for (int k = 0; k < (old ? 5 : 1) && left.Count > 0; k++)
        {
            int i = old ? left[0] : Rng.Pick(left);
            left.Remove(i);
            Unblock(i, Ground.Grass);
            TownChanged();
        }
    }

    // ---- Memory in stone ----

    /// <summary>A great dead gets a statue, or the inn takes their name.</summary>
    private void RememberDay(Town t)
    {
        if (t.Legends.Count == 0 || t.Level < 1) return;
        long year = (long)Def.DaysPerYear * Def.TicksPerDay;
        var (g, s) = (t.Legends[0], t.Plan!.Square);
        if (TickCount >= t.NextStatue && t.Things.Count(o => o.Kind == "statue_hero") < 4 && t.Wealth > 0.6 && Rng.Chance(0.06))
        {
            t.Legends.RemoveAt(0);
            foreach (var (x, y) in new[] { (4, 2), (10, 2), (1, 3), (13, 3), (4, 3), (10, 3) })
            {
                if (Put(t, "statue_hero", s.X + x, s.Y + y, 1, $"{g.Name}, {g.Text}") == null) continue;
                t.NextStatue = TickCount + 2 * year;
                Record(Importance.Major, $"{t.Name} has put up a statue of {g.Name}, {g.Text}");
                TownChanged();
                break;
            }
        }
        else if (TickCount >= t.NextInnName && t.Buildings.Find(b => b is { Kind: "inn", State: BuildingState.Standing }) is { } inn && Rng.Chance(0.04))
        {
            t.Legends.RemoveAt(0);
            t.NextInnName = TickCount + 5 * year;
            string old = NameOf(inn);
            inn.Name = string.Format(Rng.Pick(new[] { "{0}'s Rest", "The Last Cup of {0}", "At {0}'s Table", "The Empty Chair of {0}" }), g.Name.Split(' ')[0]);
            inn.Story.Add((TickCount, $"Called {inn.Name} from now on, before that {old}"));
            Record(Importance.Major, $"The inn {old} in {t.Name} is called {inn.Name} now, so that nobody forgets {g.Name}");
        }
        if (t.Legends.Count > 6) t.Legends.RemoveAt(0);
    }

    /// <summary>Somebody has died whose name should be in stone.</summary>
    private void Engrave(Creature c, string text, bool fallen, bool great)
    {
        if (Town is not { Plan: not null } t) return;
        var g = new Grave { Name = c.FullName, Text = text, Tick = TickCount, Fallen = fallen, Great = great, Who = c.Id };
        t.Mourned.Add(g);
        if (great) t.Legends.Add(g);
        if (c.Person != null) WriteObituary(t, c, fallen);
        Grieve(t, c, fallen);
    }

    /// <summary>The stones are set in the morning. When the graveyard is full, the oldest of those nobody talks about any more make room.</summary>
    private void BuryDay(Town t)
    {
        if (t.Mourned.Count == 0) return;
        var places = GravePlaces(t.Plan!);
        foreach (var g in t.Mourned)
        {
            var taken = t.Graves.Select(o => o.Y * W + o.X).ToHashSet();
            int at = places.Find(p => !taken.Contains(p));
            if (at == 0 && t.Graves.Count > 0)
            {
                // A great name keeps its stone ten years longer. But a third of the ground belongs to those who have died in bed: in a town where
                // heroes fall every week, the baker would otherwise lose hers the next morning.
                bool full = t.Graves.Count(o => !o.Fallen) * 3 > t.Graves.Count;
                var old = t.Graves.Where(o => o.Fallen || full).DefaultIfEmpty(t.Graves[0]).MinBy(o => o.Tick + (o.Great ? 10L * Def.DaysPerYear * Def.TicksPerDay : 0))!;
                at = old.Y * W + old.X;
                t.Graves.Remove(old);
            }
            if (at == 0) continue;
            (g.X, g.Y) = (at % W, at / W);
            t.Graves.Add(g);
        }
        string names = string.Join(", ", t.Mourned.Take(3).Select(g => g.Name)) + (t.Mourned.Count > 3 ? " and others" : "");
        long At(int hour) => (hour - MorningHour) * Def.TicksPerDay / 24;
        t.Gathering = new Gathering { Place = "graveyard", Reason = $"mourns {names}", From = TickCount + At(9), Until = TickCount + At(t.Mourned.Exists(g => g.Great || g.Fallen) ? 12 : 11) };
        t.Mourned.Clear();
    }

    /// <summary>Rows of stones with a way between them. When all are taken, the ways are used too.</summary>
    private List<int> GravePlaces(TownPlan plan)
    {
        var (g, list) = (plan.Graveyard, new List<int>());
        foreach (int y in Enumerable.Range(g.Y + 1, Math.Max(0, g.H - 2)).OrderBy(y => (y - g.Y) % 2 == 0))
            for (int x = g.X + 1; x < g.X + g.W - 1; x++)
                if (x != g.MiddleX && !Rock[y * W + x]) list.Add(y * W + x);
        return list;
    }

    // ---- Every hour: work, fire and the monsters in the streets ----

    private void TownHour(Town t)
    {
        if (Hour is >= 7 and < 19)
        {
            double hands = 0.7 + 0.15 * Math.Min(4, t.Folk.Count(c => c.Person!.Job == "carpenter"));
            foreach (var b in t.Buildings.Where(b => b.Work != BuildingWork.None).ToList())
            {
                double days = b.Work switch { BuildingWork.Build => 5 + b.Style, BuildingWork.Enlarge => 6, BuildingWork.Rise => 5 + b.Stage, BuildingWork.Repair => 4, _ => 3 };
                b.Progress += hands / (days * 12);
                if (b.Progress >= 1) FinishWork(t, b);
            }
        }
        if (StampedeNow) Rampage(t);
        LifeHour(t);
        foreach (var b in t.Buildings.Where(Burning).ToList())
            // The fire jumps to the neighbours.
            foreach (var o in t.Buildings.ToList())
                if (o != b && !o.Burnt && o.State != BuildingState.Site && new Area(b.X, b.Y, b.W, b.H).Touches(new Area(o.X, o.Y, o.W, o.H), 4) && Rng.Chance(o.Style >= 2 ? 0.04 : 0.09)) SetOnFire(t, o);
        CloseHoles(t);
    }

    public bool Burning(Building b) => b.BurnsUntil > TickCount;

    private void Rampage(Town t)
    {
        foreach (var c in Creatures)
        {
            if (!c.Alive || !InTown(c) || !Invader(c)) continue;
            // Lamps fall over, and thatch burns well.
            if (Rng.Chance(0.06) && t.Buildings.Count(b => b.Burnt) < t.Buildings.Count * 0.35
                && t.Buildings.Find(b => !b.Burnt && b.State != BuildingState.Site && new Area(b.X, b.Y, b.W, b.H).Touches(new Area(c.X, c.Y, 1, 1), 2)) is { } house && Rng.Chance(house.Style >= 2 ? 0.5 : 1)) SetOnFire(t, house);
            foreach (var p in t.Folk.ToList()) if (Dist(p, c) <= 1 && Surface[p.Y * W + p.X] != Ground.Wood && Rng.Chance(0.12)) FolkDies(t, p, $"being killed by {A(c.Species.Name.ToLowerInvariant())} in the streets");
        }
    }

    private void SetOnFire(Town t, Building b)
    {
        (b.State, b.Burnt, b.Changed, b.BurnsUntil, b.Work) = (BuildingState.Ruin, true, TickCount, TickCount + (long)(Rng.Range(0.25, 0.5) * Def.TicksPerDay), BuildingWork.None);
        b.Story.Add((TickCount, "Burnt down"));
        Record(b.Kind == "house" ? Importance.Normal : Importance.Major, b.Kind == "house" ? $"The house of the {b.Family} family in {t.Name} is on fire" : $"The {DefOf(b)?.Name.ToLowerInvariant()} of {t.Name} is on fire");
        HouseBurns(t, b);
        foreach (var c in t.Folk.Where(c => b.Covers(c.X, c.Y)).ToList()) if (Rng.Chance(0.06)) FolkDies(t, c, "the fire");
        TownChanged();
    }
}
