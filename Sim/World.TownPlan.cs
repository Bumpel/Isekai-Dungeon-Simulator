namespace IsekaiSim;

/// <summary>
/// The shape of the town. A plan is made once from the seed: a road that comes out of the forest, crosses the market square and
/// ends at the mouth of the dungeon, streets beside it, lots for houses with their doors to the street, a stream or a pond.
/// At first most of it is still forest. World.TownGrowth.cs fills it over the years.
/// </summary>
public sealed partial class World
{
    /// <summary>What the plan wants to do with a tile.</summary>
    private enum Use : byte { Free, Street, Lot, Water, Square, Yard, Graves, Mouth, Wall }
    [NotSaved] private Use[]? _use;

    private Use[] Uses()
    {
        if (_use != null) return _use;
        var (use, plan) = (new Use[W * FloorHeight], Town!.Plan!);
        void Mark(Area a, Use u) { for (int y = a.Y; y < a.Y + a.H; y++) for (int x = a.X; x < a.X + a.W; x++) if (x >= 0 && y >= 0 && x < W && y < FloorHeight) use[y * W + x] = u; }
        foreach (var l in plan.Lots) Mark(l.Area, Use.Lot);
        Mark(plan.Graveyard, Use.Graves);
        Mark(plan.Yard, Use.Yard);
        Mark(plan.Mouth, Use.Mouth);
        foreach (int t in plan.InnerWall) use[t] = Use.Wall;
        foreach (int t in plan.OuterWall) use[t] = Use.Wall;
        foreach (int t in plan.Water) use[t] = Use.Water;
        foreach (int t in plan.Streets) use[t] = Use.Street; // a street crosses water on a bridge, and a wall through a gate
        Mark(plan.Square, Use.Square);
        return _use = use;
    }

    private bool InPlan(int x, int y) => x > 0 && y > 0 && x < W - 1 && y < FloorHeight - 1;

    /// <summary>Makes the plan and the first houses. The floor below has to exist, because the stairs decide where the street ends.</summary>
    private void LayOutTown()
    {
        var t = Town!;
        var plan = t.Plan = new TownPlan();
        _use = null;
        int size = W * FloorHeight;
        bool mirror = Rng.Chance(0.5);
        int Side(int u) => mirror ? W - 1 - u : u;
        Area Turned(int u, int y, int w, int h) => new(mirror ? W - u - w : u, y, w, h);

        // ---- The road, the square and the mouth of the dungeon ----
        int sq = W / 2 + Rng.Between(-5, 1), y0 = FloorHeight / 2 + Rng.Between(-5, -3), wish = sq + Rng.Between(22, 27);
        int gate = -1, best = int.MaxValue;
        for (int i = 0; i < size; i++)
        {
            int x = i % W, y = i / W, off = Math.Abs(Side(x) - wish) + 3 * Math.Abs(y - y0);
            if (!InPlan(x, y) || Side(x) < sq + 14 || Side(x) > W - 8 || y < 8 || y > FloorHeight - 9 || off >= best) continue;
            if (Floors.Count > 1 && (Rock[i + size] || Burrow[i + size])) continue;
            (gate, best) = (i, off);
        }
        if (gate < 0) gate = y0 * W + Side(Math.Min(wish, W - 8)); // no way down there: the stairs will be somewhere else
        int gu = Side(gate % W), gy = gate / W;
        (plan.GateX, plan.GateY) = (gate % W, gy);
        plan.Mouth = Turned(gu - 3, gy - 3, 7, 7);
        plan.Square = Turned(sq - 7, y0 - 1, 15, 6);

        var street = new List<int>();
        var streets = new HashSet<int>();
        void Street(int u, int y) { int x = Side(u); if (InPlan(x, y) && streets.Add(y * W + x)) street.Add(y * W + x); }
        void Line(int u0, int u1, Func<int, int> at, int wide)
        {
            for (int u = u0; u <= u1; u++)
            {
                int y = at(u), last = u > u0 ? at(u - 1) : y;
                for (int k = Math.Min(y, last); k <= Math.Max(y, last); k++) for (int d = 0; d < wide; d++) Street(u, k + d);
            }
        }
        int entry = Math.Clamp(y0 + Rng.Between(-6, 6), 8, FloorHeight - 10), bend = Rng.Between(8, 16), turn = gu - Rng.Between(5, 7);
        int Main(int u) => u >= turn ? gy : u >= bend + Math.Abs(entry - y0) ? y0 : u <= bend ? entry : entry + Math.Sign(y0 - entry) * (u - bend);
        Line(0, gu, Main, 2);
        plan.Road.AddRange(street);
        (plan.EntryX, plan.EntryY) = (Side(1), entry);

        // ---- Side streets, each with one or two small bends ----
        // The outermost two only fit where the floors are large. They lie before the walls.
        int Far(int r) => r switch { -3 => -30, 4 => 43, -2 => -20, -1 => -11, 1 => 13, 2 => 22, 3 => 32, _ => 0 };
        var rows = new SortedDictionary<int, (int From, int To, Func<int, int> At)> { [0] = (3, turn - 1, Main) };
        foreach (int r in new[] { -1, 1, 2, -2, 3, -3, 4 })
        {
            int y = y0 + Far(r);
            bool wide = r is 1 or -1 or 2;
            if (y - 8 < 3 || y + 3 > FloorHeight - 4) continue;
            int from = Math.Max(12, sq - (wide ? Rng.Between(28, 32) : Rng.Between(23, 28))), to = Math.Min(W - 14, sq + (wide ? Rng.Between(29, 33) : Rng.Between(23, 28)));
            int b1 = Rng.Between(from + 4, sq - 6), b2 = Rng.Between(sq + 6, to - 4), left = r is -2 or 2 ? 0 : Rng.Between(-1, 0) * Math.Sign(r), right = r is -2 or 2 ? 0 : Rng.Between(-1, 0) * Math.Sign(r);
            int At(int u) => y + (u < b1 ? left : u > b2 ? right : 0);
            rows[r] = (from, to, At);
            Line(from, to, At, r is 1 or -1 ? 2 : 1);
        }

        // ---- Water ----
        var water = new HashSet<int>();
        int kind = Rng.Next(3), waterAt = kind == 0 ? sq - Rng.Between(27, 30) : gu + Rng.Between(10, 11);
        double phase = Rng.Range(0, 6), swing = Rng.Range(1.5, 2.6);
        if (kind == 2)
        {
            int px = sq - Rng.Between(16, 22), py = y0 + (Rng.Chance(0.5) ? 5 : Far(1) + 6);
            for (int y = py - 2; y <= py + 2; y++) for (int u = px - 5; u <= px + 5; u++)
                if (Math.Pow((u - px) / 5.0, 2) + Math.Pow((y - py) / 2.6, 2) < 1.05 + 0.12 * Math.Sin(u * 1.7 + phase)) Wet(u, y);
        }
        else for (int y = 1; y < FloorHeight - 1; y++)
        {
            int u = waterAt + (int)Math.Round(swing * Math.Sin(y / 8.0 + phase)), next = waterAt + (int)Math.Round(swing * Math.Sin((y + 1) / 8.0 + phase));
            for (int k = Math.Min(u, next); k <= Math.Max(u, next) + 1; k++) Wet(k, y);
        }
        void Wet(int u, int y) { int x = Side(u); if (InPlan(x, y) && !plan.Mouth.Has(x, y) && !plan.Square.Has(x, y)) water.Add(y * W + x); }

        // ---- Walls: a palisade around the middle, later a city wall around everything ----
        int inLeft = kind == 0 ? waterAt - 6 : sq - Rng.Between(20, 23), inRight = gu + 6;
        int top = Math.Max(3, y0 + Far(-1) - 8), bottom = Math.Min(FloorHeight - 4, y0 + (rows.ContainsKey(2) ? Far(2) + 2 : Far(1) + 3));
        plan.InnerWall.AddRange(Ring([(inLeft, top), (inRight, top), (inRight, bottom), (inLeft, bottom)]));
        int outLeft = Math.Max(4, rows.Where(r => r.Key is not (0 or -3 or 4)).Select(r => r.Value.From).DefaultIfEmpty(inLeft).Min() - 4), outRight = Math.Min(W - 5, Math.Max(rows.Where(r => r.Key is not (0 or -3 or 4)).Select(r => r.Value.To).DefaultIfEmpty(inRight).Max() + 3, gu + 6 + (kind == 1 ? 9 : 2)));
        outLeft = Math.Min(outLeft, inLeft - 2);
        int outTop = Math.Max(3, y0 + Far(-2) - 8), outBottom = Math.Min(FloorHeight - 4, y0 + Far(3) + 3), step1 = Math.Max(outTop, y0 + Far(-1) - 8), step2 = Math.Min(outBottom, y0 + Far(2) + 2);
        int Edge(int r, bool left) => rows.TryGetValue(r, out var row) ? left ? Math.Max(outLeft, row.From - 3) : Math.Min(outRight, row.To + 3) : left ? outLeft : outRight;
        plan.OuterWall.AddRange(Ring([(Edge(-2, true), outTop), (Edge(-2, false), outTop), (Edge(-2, false), step1), (outRight, step1), (outRight, step2), (Edge(3, false), step2), (Edge(3, false), outBottom), (Edge(3, true), outBottom), (Edge(3, true), step2), (outLeft, step2), (outLeft, step1), (Edge(-2, true), step1)]));
        List<int> Ring((int U, int Y)[] corners)
        {
            var ring = new List<int>();
            for (int i = 0; i < corners.Length; i++)
            {
                var (u, y) = corners[i];
                var (toU, toY) = corners[(i + 1) % corners.Length];
                while (u != toU || y != toY)
                {
                    if (InPlan(Side(u), y) && (ring.Count == 0 || ring[^1] != y * W + Side(u))) ring.Add(y * W + Side(u));
                    if (u != toU) u += Math.Sign(toU - u); else y += Math.Sign(toY - y);
                }
            }
            return ring;
        }
        HashSet<int> walls = [.. plan.InnerWall, .. plan.OuterWall];

        // ---- Lots ----
        var taken = new bool[size];
        foreach (int i in streets) taken[i] = true;
        foreach (int i in water) taken[i] = true;
        void Take(Area a, int gap = 0) { for (int y = a.Y - gap; y < a.Y + a.H + gap; y++) for (int x = a.X - gap; x < a.X + a.W + gap; x++) if (InPlan(x, y)) taken[y * W + x] = true; }
        bool Fits(Area a, int gap = 1)
        {
            // Beside a house there has to be room to walk, and a street is just that.
            for (int y = a.Y - gap; y < a.Y + a.H; y++) for (int x = a.X - gap; x < a.X + a.W + gap; x++) if (x < 3 || y < 3 || x > W - 4 || y > FloorHeight - 4 || taken[y * W + x] && (a.Has(x, y) || !streets.Contains(y * W + x)) || walls.Contains(y * W + x)) return false;
            return true;
        }
        Take(plan.Mouth, 1);
        Take(plan.Square);

        // The lowest row of a lot is two rows above its street, so everyone has a doorstep.
        bool Place(string what, int r, int u, int w, int h, bool force = false)
        {
            if (!rows.TryGetValue(r, out var row)) return false;
            int middle = u + w / 2, front = row.At(middle) - 2;
            if (middle < row.From || middle > row.To) return false;
            for (int k = u; k < u + w; k++) front = Math.Min(front, row.At(Math.Clamp(k, row.From, row.To)) - 2);
            var a = Turned(u, front - h + 1, w, h);
            if (!Fits(a, force ? 0 : 1)) return false;
            plan.Lots.Add(new Lot { Kind = what, Area = a, DoorX = Side(middle) });
            Take(a);
            for (int y = front + 1; y < row.At(middle); y++) Street(middle, y);
            return true;
        }
        void Somewhere(string what, int r, int u)
        {
            int w = 5, h = 4;
            if (Content.Buildings.Find(b => b.Id == what) is { } def) foreach (var s in def.Sizes) (w, h) = (Math.Max(w, s[0]), Math.Max(h, s[1]));
            foreach (int row in new[] { r, 0, 1, -1, 2, -2, 3 })
                for (int d = 0; d < 60; d++)
                    if (Place(what, row, u - w / 2 + (d % 2 == 0 ? d / 2 : -d / 2 - 1), w, h)) return;
        }
        // Lanes beside the great houses of the square, so they are laid first.
        void Lane(int r, int u, bool straight = false)
        {
            if (!rows.TryGetValue(r, out var a) || !rows.TryGetValue(r + 1, out var b)) return;
            for (int d = 0; d < 9; d++)
            {
                int at = u + (d % 2 == 0 ? d / 2 : -d / 2 - 1), jog = straight ? 0 : Rng.Between(-1, 1), y1 = a.At(at), y2 = b.At(at), half = (y1 + y2) / 2;
                if (at < Math.Max(a.From, b.From) || at > Math.Min(a.To, b.To) - 1 || Enumerable.Range(y1 + 2, Math.Max(0, y2 - y1 - 2)).Any(y => Math.Min(Side(at), Side(at + jog)) is var x && (taken[y * W + x] || taken[y * W + x + 1]) && !streets.Contains(y * W + x))) continue;
                for (int y = y1; y <= y2; y++)
                {
                    int now = y < half ? at : at + jog;
                    Street(now, y);
                    if (y == half) Street(at, y);
                }
                foreach (int i in street) taken[i] = true;
                return;
            }
        }
        bool graveLeft = kind == 1 || Rng.Chance(0.5);
        Lane(-1, sq - 11, straight: true);
        Lane(-1, sq + 12, straight: true);
        Place("guild", 0, sq - 9, 9, 6);
        Somewhere("market", 0, sq + 6);
        Somewhere("inn", 0, sq - 17);
        Somewhere("smithy", 0, sq + 17);
        Somewhere("temple", 1, sq);
        // The dead lie beside the temple.
        for (int w = 13; w >= 8 && plan.Graveyard.W == 0; w--)
            foreach (int u in graveLeft ? new[] { sq - 8 - w, sq + 8 } : [sq + 8, sq - 8 - w])
            {
                if (!rows.TryGetValue(1, out var row)) break;
                var a = Turned(u, y0 + 3, w, row.At(u + w / 2) - y0 - 5);
                if (a.H < 4 || !Fits(a, 0)) continue;
                plan.Graveyard = a;
                Take(a, 1);
                break;
            }
        foreach (int r in new[] { 2, -1, 3, -2 })
            for (int u = rows.TryGetValue(r, out var row) ? row.From + 1 : W; plan.Graveyard.W == 0 && u + 11 < row.To; u++)
                if (Turned(u, row.At(u + 5) - 8, 11, 6) is var a && Fits(a, 0)) { plan.Graveyard = a; Take(a, 1); }
        // Where there is no room along the streets, the dead get the nearest quiet place.
        if (plan.Graveyard.W == 0)
        {
            var (quiet, shortest) = (default(Area), int.MaxValue);
            for (int y = 6; y < FloorHeight - 12; y++)
                for (int u = 6; u < W - 16; u++)
                    if (Math.Abs(u - sq) + 2 * Math.Abs(y - y0) is var far && far < shortest && Turned(u, y, 9, 5) is var a && Fits(a, 0)) (quiet, shortest) = (a, far);
            if (quiet.W > 0) { plan.Graveyard = quiet; Take(quiet, 1); }
        }
        for (int d = 0; d < 60 && plan.Yard.W == 0; d++)
        {
            var (r, u) = (new[] { 0, -1, 1 }[d % 3], sq + 21 - d / 3);
            if (!rows.TryGetValue(r, out var row) || u + 7 > row.To) continue;
            var a = Turned(u, row.At(u + 3) - 7, 7, 5);
            if (Fits(a, 0)) { plan.Yard = a; Take(a, 1); }
        }
        Lane(0, sq - 18);
        Lane(0, sq + 13);
        Lane(0, sq - 7);
        Lane(-1, sq - 21);
        Lane(-1, sq + 19);
        Lane(-2, sq - Rng.Between(4, 9));
        Lane(-2, sq + Rng.Between(5, 11));
        Lane(1, sq - Rng.Between(6, 11));
        Lane(1, sq + Rng.Between(4, 10));
        Lane(1, sq - Rng.Between(20, 25));
        Lane(1, sq + Rng.Between(20, 25));
        Lane(2, sq - Rng.Between(8, 14));
        Lane(2, sq + Rng.Between(6, 13));
        if (rows.ContainsKey(-3)) { Lane(-3, sq - Rng.Between(6, 14)); Lane(-3, sq + Rng.Between(6, 14)); }
        if (rows.ContainsKey(4)) { Lane(3, sq - Rng.Between(6, 14)); Lane(3, sq + Rng.Between(6, 14)); }
        Somewhere("enchanter", 1, sq - 14);
        // Whatever else data or mods want to build.
        foreach (var b in Content.Buildings) if (b.Id != "house" && !b.Vanishes && (!b.City || b.Id == "town_hall") && !plan.Lots.Exists(l => l.Kind == b.Id)) Somewhere(b.Id, Rng.Pick(new[] { 0, 1, -1 }), sq + Rng.Between(-16, 16));
        foreach (var (r, row) in rows)
            for (int u = r == 0 ? sq - 34 : row.From; u < Math.Min(row.To, r == 0 ? gu - 4 : W) - 4;)
            {
                int w = Rng.Between(5, 6);
                bool placed = Place("house", r, u, w, Rng.Chance(0.6) ? 5 : 4) || Place("house", r, u, w = 5, 4) || Place("house", r, u, w = 4, 4);
                u += placed ? w + (Rng.Chance(0.3) ? 2 : 1) : 1;
            }

        // Towers at the corners of the city wall and beside its gates.
        for (int i = 0; i < plan.OuterWall.Count; i++)
        {
            int before = plan.OuterWall[(i + plan.OuterWall.Count - 1) % plan.OuterWall.Count], here = plan.OuterWall[i], after = plan.OuterWall[(i + 1) % plan.OuterWall.Count];
            bool corner = Math.Abs(after - before) != 2 && Math.Abs(after - before) != 2 * W;
            if (streets.Contains(here) || water.Contains(here)) continue;
            if ((corner || streets.Contains(before) || streets.Contains(after)) && !plan.Towers.Exists(o => Dist(o % W, o / W, here % W, here / W) < 4)) plan.Towers.Add(here);
        }

        // ---- Fields: a few inside, which will be built over one day, and many outside of the walls ----
        void Field(int u, int y, int w, int h)
        {
            var a = Turned(u, y, w, h);
            if (a.X < 2 || a.Y < 2 || a.X + a.W > W - 2 || a.Y + a.H > FloorHeight - 2 || plan.Fields.Exists(o => o.Touches(a, 1)) || a.Touches(plan.Mouth, 2) || a.Touches(plan.Square, 1)) return;
            for (int yy = a.Y; yy < a.Y + h; yy++) for (int x = a.X; x < a.X + w; x++) if (streets.Contains(yy * W + x) || water.Contains(yy * W + x) || plan.OuterWall.Contains(yy * W + x)) return;
            plan.Fields.Add(a);
        }
        int near = kind == 0 ? waterAt + 4 : sq - 19;
        foreach (var (u, y) in new[] { (near, y0 + 4), (near + 1, y0 - 8), (sq + 6, y0 + Far(1) + 4), (sq - 8, y0 + Far(-1) - 7), (sq + 2, y0 + Far(-1) - 7) }) for (int w = 8; w >= 6; w--) Field(u, y, w, 5);
        var outside = new List<(int U, int Y)>();
        for (int y = 4; y < FloorHeight - 8; y += 7) { for (int u = outLeft - 10; u > 2; u -= 10) outside.Add((u, y)); for (int u = outRight + 3; u < W - 10; u += 10) outside.Add((u, y)); }
        foreach (var (u, y) in outside.OrderBy(o => Math.Abs(o.U - sq) + Math.Abs(o.Y - y0) + Rng.Next(8))) for (int w = 9; w >= 6; w--) Field(u, y, w, 5);

        // ---- Order: from the square outwards along the streets, first inside the palisade ----
        plan.Water.AddRange(water);
        var steps = new Dictionary<int, int>();
        var open = new Queue<int>();
        void Reach(int i, int d) { if (streets.Contains(i) && steps.TryAdd(i, d)) open.Enqueue(i); }
        for (int y = plan.Square.Y; y < plan.Square.Y + plan.Square.H; y++) for (int x = plan.Square.X; x < plan.Square.X + plan.Square.W; x++) { Street(Side(x), y); Reach(y * W + x, 0); }
        while (open.TryDequeue(out int i)) foreach (int j in (ReadOnlySpan<int>)[i + 1, i - 1, i + W, i - W]) Reach(j, steps[i] + 1);
        plan.Streets.AddRange(street.Where(steps.ContainsKey).OrderBy(i => steps[i]).ThenBy(i => i));
        plan.Lots.RemoveAll(l => !steps.ContainsKey((l.DoorY + 1) * W + l.DoorX));
        var (inner, outer) = (Turned(inLeft, top, inRight - inLeft, bottom - top), Turned(outLeft, outTop, outRight - outLeft, outBottom - outTop));
        foreach (var l in plan.Lots) l.Order = (inner.Has(l.DoorX, l.DoorY) ? 0 : outer.Has(l.DoorX, l.DoorY) ? 40 : 90) + steps[(l.DoorY + 1) * W + l.DoorX] + Rng.Between(0, 8);
        plan.Lots.Sort((a, b) => a.Order != b.Order ? a.Order - b.Order : a.DoorX != b.DoorX ? a.DoorX - b.DoorX : a.DoorY - b.DoorY);
        _use = null;
        FirstHouses(t, plan);
    }

    /// <summary>The land as the first settlers have found it, and what they built in the first weeks.</summary>
    private void FirstHouses(Town t, TownPlan plan)
    {
        int size = W * FloorHeight;
        var use = Uses();
        // Forest everywhere, except for a clearing along the way from the square to the stairs.
        double ax = plan.Square.MiddleX, ay = plan.Square.MiddleY, bx = plan.GateX, by = plan.GateY, p1 = Rng.Range(0, 6), p2 = Rng.Range(0, 6);
        for (int i = 0; i < size; i++)
        {
            int x = i % W, y = i / W;
            double along = Math.Clamp(((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / Math.Max(1, (bx - ax) * (bx - ax) + (y - ay) * 0 + (by - ay) * (by - ay)), -0.35, 1);
            double dx = x - ax - along * (bx - ax), dy = (y - ay - along * (by - ay)) * 1.25;
            double far = Math.Sqrt(dx * dx + dy * dy) + 2.2 * Math.Sin(x * 0.31 + p1) + 1.8 * Math.Sin(y * 0.43 + p2) + 1.2 * Math.Sin((x + y) * 0.19);
            double wood = !InPlan(x, y) ? 1 : Math.Clamp((far - 12.5) / 4, 0.02, 0.86);
            bool tree = use[i] is not (Use.Water or Use.Square or Use.Mouth or Use.Yard or Use.Graves) && Rng.Chance(wood);
            (Rock[i], Surface[i]) = (tree, tree ? Ground.Tree : Ground.Grass);
        }
        foreach (int i in plan.Water) (Rock[i], Surface[i]) = (true, Ground.Water);

        void Clear(Area a, int gap = 0)
        {
            for (int y = a.Y - gap; y < a.Y + a.H + gap; y++)
                for (int x = a.X - gap; x < a.X + a.W + gap; x++)
                    if (InPlan(x, y) && Surface[y * W + x] == Ground.Tree) (Rock[y * W + x], Surface[y * W + x]) = (false, Ground.Grass);
        }
        // The road and the square are there first.
        foreach (int i in plan.Streets)
        {
            int y = i / W, x = i % W;
            bool road = plan.Square.Has(x, y) || plan.Road.Contains(i);
            if (!road) continue;
            Clear(new Area(x, y, 1, 1), 1);
            (Rock[i], Surface[i]) = (false, plan.Water.Contains(i) ? Ground.Bridge : Ground.Path);
        }
        Clear(plan.Mouth, 1);
        Clear(plan.Yard, 1);
        Clear(plan.Graveyard, 1);
        for (int y = plan.Mouth.Y + 1; y < plan.Mouth.Y + 6; y++) for (int x = plan.Mouth.X + 1; x < plan.Mouth.X + 6; x++) Surface[y * W + x] = Ground.Path;
        for (int y = plan.Yard.Y; y < plan.Yard.Y + plan.Yard.H; y++) for (int x = plan.Yard.X; x < plan.Yard.X + plan.Yard.W; x++) Surface[y * W + x] = Ground.Sand;

        // The buildings nobody can do without, and a handful of homes.
        int homes = Rng.Between(5, 6);
        foreach (var lot in plan.Lots.ToList())
        {
            var def = Content.Buildings.Find(b => b.Id == lot.Kind);
            if (lot.Kind == "house" ? homes-- <= 0 : def is not { FromLevel: 0, Vanishes: false }) continue;
            Clear(lot.Area, 1);
            var b = Found(t, lot, Rng.Between(4, 5), 4);
            b.Built = 0;
            b.Heritage = lot.Kind == "house" && t.Buildings.Count(o => o.Heritage) < 2;
            foreach (int i in WayToStreet(lot)) { Clear(new Area(i % W, i / W, 1, 1), 1); (Rock[i], Surface[i]) = (false, plan.Water.Contains(i) ? Ground.Bridge : Ground.Path); }
            for (int y = b.Y; y < b.Y + b.H; y++)
                for (int x = b.X; x < b.X + b.W; x++)
                {
                    bool inside = b.Inside(x, y) || x == b.DoorX && y == b.DoorY;
                    (Rock[y * W + x], Surface[y * W + x]) = (!inside, inside ? Ground.Wood : Ground.House);
                }
        }

        // Nobody is ever locked in: what cannot be reached from the square is forest.
        var seen = new bool[size];
        var open = new Queue<int>();
        int start = (plan.Square.Y + 1) * W + plan.Square.MiddleX;
        seen[start] = true;
        open.Enqueue(start);
        while (open.TryDequeue(out int i)) foreach (var (dx, dy) in Dirs) { int j = i + dy * W + dx; if (!Rock[j] && !seen[j]) { seen[j] = true; open.Enqueue(j); } }
        for (int i = 0; i < size; i++) if (!seen[i] && !Rock[i]) (Rock[i], Surface[i]) = (true, Ground.Tree);
        _openTiles[0] = Enumerable.Range(0, size).Count(i => !Rock[i]);

        while (t.Fields.Count < 2 && NewField(t)) { }
        Furnish(t, plan);
        TownChanged();
    }

    /// <summary>What stands around from the first day.</summary>
    private void Furnish(Town t, TownPlan plan)
    {
        var s = plan.Square;
        Put(t, "well", s.MiddleX, s.Y + 4, 1);
        for (int i = 0; i < 2; i++) AddStall(t);
        Put(t, "lantern", s.X, s.Y + 3, 1);
        Put(t, "lantern", s.X + s.W - 1, s.Y + 3, 1);
        Put(t, "bench", s.MiddleX - 3, s.Y + 6, 0);
        Put(t, "bench", s.MiddleX + 3, s.Y + 6, 0);
        if (t.Buildings.Find(b => b.Kind == "guild") is { } guild) Put(t, "notice_board", guild.DoorX + 2, guild.DoorY + 1, 1);
        if (t.Buildings.Find(b => b.Kind == "inn") is { } inn) { Put(t, "barrel", inn.X + inn.W - 1, inn.DoorY + 1, 1); Put(t, "bench", inn.DoorX + 1, inn.DoorY + 1, 0); }
        if (t.Buildings.Find(b => b.Kind == "smithy") is { } smithy) Put(t, "firewood", smithy.X, smithy.DoorY + 1, 1);
        if (t.Buildings.Find(b => b.Kind == "market") is { } market) { Put(t, "crates", market.X + market.W - 1, market.DoorY + 1, 1); Put(t, "cart", market.X, market.DoorY + 1, 1); }
        if (plan.Yard.W > 0) for (int i = 0; i < 3; i++) Put(t, "dummy", plan.Yard.X + 1 + 2 * i, plan.Yard.Y + 1, 1);
        // A fence keeps the children away from the stairs. The way in lies towards the street.
        if (plan.Mouth.W > 0) foreach (var (x, y) in Rim(plan.Mouth)) if (Uses()[y * W + x] == Use.Mouth) WallUp(y * W + x, Ground.Palisade, ring: false);
        if (plan.Graveyard.W > 0) foreach (var (x, y) in Rim(plan.Graveyard)) if (Math.Abs(x - plan.Graveyard.MiddleX) > 1 && Surface[y * W + x] == Ground.Grass) WallUp(y * W + x, Ground.Fence, ring: false);
        for (int i = 0; i < 14; i++) { int tile = RandomOpen(0); if (Surface[tile] == Ground.Grass && Uses()[tile] == Use.Free) Put(t, "bush", tile % W, tile / W, 0); }
    }

    private static IEnumerable<(int X, int Y)> Rim(Area a)
    {
        for (int x = a.X; x < a.X + a.W; x++) { yield return (x, a.Y); yield return (x, a.Y + a.H - 1); }
        for (int y = a.Y + 1; y < a.Y + a.H - 1; y++) { yield return (a.X, y); yield return (a.X + a.W - 1, y); }
    }

    /// <summary>
    /// A town from a save that is older than all this. Its houses and paths stay where they are, a plan is laid around them,
    /// families move in, and from now on it grows like any other.
    /// </summary>
    private void AdoptTown()
    {
        var t = Town!;
        var plan = t.Plan = new TownPlan();
        _use = null;
        int size = W * FloorHeight, stairs = StairTiles.Find(i => i / W < FloorHeight), cx = W / 2, cy = FloorHeight / 2;
        (plan.GateX, plan.GateY) = (stairs % W, stairs / W);
        plan.Square = new Area(cx - 5, cy - 3, 11, 7);
        var taken = new bool[size];
        void Take(Area a) { for (int y = a.Y; y < a.Y + a.H; y++) for (int x = a.X; x < a.X + a.W; x++) taken[y * W + x] = true; }
        bool Fits(Area a) => a.X > 7 && a.Y > 7 && a.X + a.W < W - 7 && a.Y + a.H < FloorHeight - 7
            && Enumerable.Range(a.Y - 1, a.H + 2).All(y => Enumerable.Range(a.X - 1, a.W + 2).All(x => !taken[y * W + x] && (!a.Has(x, y) || Surface[y * W + x] is Ground.Grass or Ground.Tree or Ground.Field)));
        foreach (var b in t.Buildings)
        {
            var a = new Area(b.X, b.Y, b.W, b.H);
            b.Lot = plan.Lots.Count;
            b.Heritage = b.Kind == "house" && t.Buildings.Count(o => o.Heritage) < 2;
            plan.Lots.Add(new Lot { Kind = b.Kind, Area = a, DoorX = b.DoorX, Taken = true });
            Take(a);
        }
        Take(plan.Square);
        for (int i = 0; i < size; i++) if (Surface[i] == Ground.Path) plan.Streets.Add(i);
        var streets = plan.Streets.ToHashSet();

        // A road into the world, on the side where the forest is nearest.
        List<int>? Join(int from, Func<int, bool> there, int limit, bool forest)
        {
            var came = new Dictionary<int, int> { [from] = -1 };
            var open = new Queue<int>();
            open.Enqueue(from);
            while (open.TryDequeue(out int i) && came.Count < limit)
            {
                if (there(i)) { var way = new List<int>(); for (int k = i; k >= 0; k = came[k]) way.Add(k); return way; }
                foreach (int n in (ReadOnlySpan<int>)[i + 1, i - 1, i + W, i - W])
                    if (InPlan(n % W, n / W) && (!taken[n] || streets.Contains(n)) && (forest || !Rock[n]) && came.TryAdd(n, i)) open.Enqueue(n);
            }
            return null;
        }
        bool left = Rng.Chance(0.5);
        foreach (int i in Join(cy * W + cx + (left ? -6 : 6), i => i % W == (left ? 1 : W - 2), size, forest: true) ?? [])
        {
            if (Surface[i] is Ground.Tree or Ground.Grass or Ground.Field) { Unblock(i, Ground.Path); if (streets.Add(i)) plan.Streets.Add(i); }
            plan.Road.Add(i);
            if (i % W == (left ? 1 : W - 2)) (plan.EntryX, plan.EntryY) = (i % W, i / W);
        }
        if (plan.EntryX == 0) (plan.EntryX, plan.EntryY) = (cx, cy);

        // Room for the dead, for those who train, and for new houses, each with a way to the next street.
        Area Room(int w, int h, int reach)
        {
            for (int tries = 0; tries < 1500; tries++)
            {
                var a = new Area(cx + Rng.Between(-reach - tries / 50, reach + tries / 50), cy + Rng.Between(-reach - tries / 80, reach / 2 + tries / 80), w, h);
                if (Fits(a) && Enumerable.Range(0, a.H).All(y => Enumerable.Range(0, a.W).All(x => !streets.Contains((a.Y + y) * W + a.X + x)))) { Take(a); return a; }
            }
            return default;
        }
        plan.Graveyard = Room(13, 7, 14);
        plan.Yard = Room(7, 5, 12);
        var kinds = Content.Buildings.Where(d => !t.Buildings.Exists(b => b.Kind == d.Id)).Select(d => d.Id).Concat(Enumerable.Repeat("house", 26));
        foreach (string kind in kinds)
            for (int tries = 0; tries < 12; tries++)
            {
                var (w, h) = kind == "house" ? (Rng.Between(5, 6), Rng.Between(4, 5)) : Content.Buildings.Find(d => d.Id == kind)!.SizeAt(4);
                var a = Room(w, h, 16);
                if (a.W == 0) break;
                int door = (a.Y + a.H) * W + a.X + w / 2;
                if (Join(door, streets.Contains, 500, forest: true) is not { } way) { for (int y = a.Y; y < a.Y + a.H; y++) for (int x = a.X; x < a.X + a.W; x++) taken[y * W + x] = false; continue; }
                foreach (int i in way) if (streets.Add(i)) plan.Streets.Add(i);
                plan.Lots.Add(new Lot { Kind = kind, Area = a, DoorX = a.X + w / 2, Order = way.Count + Dist(a.MiddleX, a.MiddleY, cx, cy) });
                break;
            }
        int old = t.Buildings.Count;
        plan.Lots.Sort(old, plan.Lots.Count - old, Comparer<Lot>.Create((a, b) => a.Order != b.Order ? a.Order - b.Order : (a.DoorY * W + a.DoorX) - (b.DoorY * W + b.DoorX)));
        plan.Streets.Sort((a, b) => Dist(a % W, a / W, cx, cy) is var x && Dist(b % W, b / W, cx, cy) is var y && x != y ? x - y : a - b);
        plan.OuterWall.AddRange(Rim(new Area(5, 5, W - 10, FloorHeight - 10)).Select(p => p.Y * W + p.X));
        foreach (var (x, y) in new[] { (5, 5), (W - 6, 5), (5, FloorHeight - 6), (W - 6, FloorHeight - 6) }) plan.Towers.Add(y * W + x);
        t.Wall = 1; // no palisade here: the first wall will be the great one

        // The old fields, and room for more.
        for (int i = 0; i < size; i++)
        {
            if (Surface[i] != Ground.Field || t.Fields.Exists(f => f.Area.Has(i % W, i / W))) continue;
            int w = 1, h = 1;
            while (w < 9 && Surface[i + w] == Ground.Field) w++;
            while (h < 6 && Surface[i + h * W] == Ground.Field) h++;
            var a = new Area(i % W, i / W, w, h);
            if (t.Buildings.Exists(b => new Area(b.X, b.Y, b.W, b.H).Touches(a, 1)))
            {
                // Somebody once ploughed right up to a house.
                for (int y = a.Y; y < a.Y + h; y++) for (int x = a.X; x < a.X + w; x++) if (Surface[y * W + x] == Ground.Field) Surface[y * W + x] = Ground.Grass;
                continue;
            }
            plan.Fields.Add(a);
            t.Fields.Add(new TownField { Area = a, Crop = Rng.Next(3) });
        }
        for (int k = 0; k < 8; k++) if (Room(8, 5, 26) is { W: > 0 } a) plan.Fields.Add(a);

        foreach (var a in new[] { plan.Yard, plan.Graveyard })
            for (int y = a.Y; y < a.Y + a.H; y++) for (int x = a.X; x < a.X + a.W; x++) Unblock(y * W + x, a == plan.Yard ? Ground.Sand : Ground.Grass);
        t.Wealth = t.Prosperity;
        t.Level = Enumerable.Range(0, HomesForLevel.Length).Last(l => t.Homes >= HomesForLevel[l]);
        Furnish(t, plan);
        SettleFolk(t);
        _use = null;
        TownChanged();
        CloseHoles(t);
        Record(Importance.Major, $"Families have settled in {t.Name}. From now on it is more than a camp above a dungeon");
    }
}
