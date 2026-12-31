using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>
/// Draws the town. The ground lies in a layer of its own that is only painted again when something has changed. Houses, trees,
/// things and people are drawn from the back to the front, and the light of the hour lies over everything.
/// Nothing here may ever change the simulation: it only looks at it, with dice of its own.
/// </summary>
public partial class MapView
{
    /// <summary>A layer that calls back to be drawn.</summary>
    private sealed partial class Layer : Control
    {
        public Action<Layer> Paint = _ => { };
        public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; SetAnchorsPreset(LayoutPreset.FullRect); }
        public override void _Draw() => Paint(this);
    }

    private Layer _ground = null!, _light = null!, _over = null!, _air = null!;
    private (int, Vector2, float, Vector2, int, int, bool, bool) _groundKey;
    private int _sceneVersion = -1;
    private World? _sceneWorld;
    private bool ShowsTown => Floor == 0 && !Main.Letters && Main.World?.Town is { Plan: not null };

    private void ReadyTown()
    {
        AddChild(_ground = new Layer { Paint = PaintTownGround, ShowBehindParent = true, TextureFilter = TextureFilterEnum.Nearest });
        AddChild(_light = new Layer { Paint = PaintLight, TextureFilter = TextureFilterEnum.Linear, Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Mul } });
        AddChild(_over = new Layer { Paint = PaintOver });
        AddChild(_air = new Layer { Paint = PaintAir });
    }

    private void ProcessTown(double delta)
    {
        bool on = ShowsTown;
        _ground.Visible = _light.Visible = _over.Visible = on;
        _air.Visible = !on;
        if (!on) _air.QueueRedraw();
        if (!on) return;
        var w = Main.World;
        var key = (Main.World.Town!.Version, _offset, _zoom, Size, (int)(Time.GetTicksMsec() / 700) % 2, Main.World.Town.Things.Count, ShowMana, w == _sceneWorld);
        if (key != _groundKey) { _groundKey = key; PrepareScene(w); _ground.QueueRedraw(); }
        UpdateLight(w, delta);
        _over.QueueRedraw();
        // Roofs open slowly.
        var mouse = TileAt(GetLocalMousePosition());
        foreach (var b in w.Town!.Buildings)
        {
            bool open = b.Covers(mouse.X, mouse.Y) || Main.Selected is { Alive: true } s && b.Covers(s.X, s.Y);
            float now = _roofs.GetValueOrDefault(b, open ? 0 : 1), next = Mathf.MoveToward(now, open ? 0 : 1, (float)delta * 4);
            _roofs[b] = next;
        }
        if (_roofs.Count > w.Town.Buildings.Count + 20) _roofs.Clear();
    }

    private readonly Dictionary<Building, float> _roofs = new(ReferenceEqualityComparer.Instance);

    // ---- Seasons ----

    /// <summary>The new season does not come in one night: every place changes on its own day.</summary>
    private static int SeasonAt(World w, int tile)
    {
        double at = w.YearPart * 4;
        int season = (int)at;
        return (at - season) * 4 < Fixed(tile + 77) % 97 / 97.0 ? (season + 3) % 4 : season;
    }

    /// <summary>For things that change all together, such as the grass: the season before, the new one, and how far it has come.</summary>
    private static (int Before, int Now, float Share) Turning(World w)
    {
        double at = w.YearPart * 4;
        int season = (int)at;
        return ((season + 3) % 4, season, (float)Math.Min(1, (at - season) * 4));
    }

    private static readonly string[] SeasonEnd = ["", "", "_autumn", "_winter"];
    private readonly Dictionary<(string, int), string> _seasonal = [];
    private string Seasonal(string id, int season)
    {
        if (season < 2) return id;
        if (_seasonal.TryGetValue((id, season), out var known)) return known;
        string name = id + SeasonEnd[season];
        return _seasonal[(id, season)] = Main.Sprites.Has(name) ? name : id;
    }

    private static Look Variant(int tile) => new(0.4f, 0.4f, Fixed(tile), Colors.White, 0);

    // ---- The ground ----

    private int[] _looks = [];

    /// <summary>What the ground looks like. Under a market stall it is still the pavement of the square.</summary>
    private void ReadGround(World w)
    {
        int size = w.W * w.FloorHeight;
        if (_looks.Length != size) _looks = new int[size];
        Array.Copy(w.Surface, _looks, size);
        foreach (var o in w.Town!.Things) for (int i = 0; i < o.Wide; i++) _looks[o.Y * w.W + o.X + i] = o.Ground;
        foreach (var b in w.Town.Buildings) if (b.State == BuildingState.Ruin ? !b.Burnt : b.State != BuildingState.Site && PictureOf(b, Fixed(b.DoorY * w.W + b.DoorX)) != null) for (int y = b.Y; y < b.Y + b.H; y++) for (int x = b.X; x < b.X + b.W; x++) _looks[y * w.W + x] = World.Ground.Grass;
    }

    private static bool Green(int ground) => ground is World.Ground.Grass or World.Ground.Tree or World.Ground.Palisade or World.Ground.CityWall or World.Ground.Fence or World.Ground.Garden or World.Ground.Thing;
    private static readonly (string Name, int X, int Y)[] Sides = [("n", 0, -1), ("s", 0, 1), ("w", -1, 0), ("e", 1, 0), ("nw", -1, -1), ("ne", 1, -1), ("sw", -1, 1), ("se", 1, 1)];
    private static readonly string[] GrassEdge = Sides.Select(s => $"edge_grass_{s.Name}").ToArray(), ShoreEdge = Sides.Select(s => $"edge_shore_{s.Name}").ToArray();

    private void PaintTownGround(Layer on)
    {
        if (!ShowsTown) return;
        var (w, book) = (Main.World, Main.Sprites);
        int x0 = Math.Max(0, (int)(-_offset.X / _zoom)), x1 = Math.Min(w.W - 1, (int)((Size.X - _offset.X) / _zoom)), y0 = Math.Max(0, (int)(-_offset.Y / _zoom)), y1 = Math.Min(Rows - 1, (int)((Size.Y - _offset.Y) / _zoom));
        bool wave = _groundKey.Item5 == 1;
        var (before, now, share) = Turning(w);
        int most = share > 0.5f ? now : before;
        float snowed = now == 3 ? share : before == 3 ? 1 - share : 0;
        bool mixed = share < 1 && Seasonal("tile_grass", before) != Seasonal("tile_grass", now);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = y * w.W + x, look = _looks[i];
                var p = Tile(x, y);
                void Put(string id, float alpha = 1) => book.Draw(on, id, p, _zoom, Variant(i), alpha);
                switch (look)
                {
                    case World.Ground.Path or World.Ground.Sand: Put("tile_path"); break;
                    case World.Ground.Cobble: Put("tile_cobble"); break;
                    case World.Ground.Water: Put(wave ? "tile_water_a" : "tile_water_b"); break;
                    case World.Ground.Bridge: Put(wave ? "tile_water_a" : "tile_water_b"); Put("prop_bridge"); break;
                    case World.Ground.Wood: Put(Wood[Fixed(i) % 3]); break;
                    case World.Ground.House: Put(House[Fixed(i) % 3]); break;
                    case World.Ground.Field or World.Ground.Garden: Put(Crop(w, i, look)); break;
                    default: if (mixed) Put(Seasonal("tile_grass", before)); Put(Seasonal("tile_grass", now), mixed ? share : 1); break;
                }
                if (snowed > 0 && look is World.Ground.Field or World.Ground.Garden or World.Ground.Sand) on.DrawRect(new Rect2(p - Vector2.One * _zoom / 2, Vector2.One * _zoom), new Color(0.88f, 0.91f, 0.96f, 0.5f * snowed));
                if (look is not (World.Ground.Path or World.Ground.Cobble or World.Ground.Water or World.Ground.Sand or World.Ground.Field)) continue;
                var edge = look == World.Ground.Water ? ShoreEdge : GrassEdge;
                int around = 0;
                for (int k = 0; k < 8; k++)
                {
                    int nx = x + Sides[k].X, ny = y + Sides[k].Y;
                    if (nx < 0 || ny < 0 || nx >= w.W || ny >= Rows || !Green(_looks[ny * w.W + nx])) continue;
                    // A corner only counts if both sides next to it are open.
                    if (k >= 4 && ((around & (Sides[k].Y < 0 ? 1 : 2)) != 0 || (around & (Sides[k].X < 0 ? 4 : 8)) != 0)) continue;
                    if (k < 4) around |= 1 << k;
                    Put(Seasonal(edge[k], most));
                }
            }
        foreach (var b in w.Town!.Buildings)
        {
            if (b.State == BuildingState.Site || b.State == BuildingState.Ruin && !b.Burnt) continue;
            for (int x = b.X; x < b.X + b.W; x++) book.Draw(on, "house_shadow_s", Tile(x, b.Y + b.H), _zoom, default);
            for (int y = b.Y + 1; y < b.Y + b.H; y++) book.Draw(on, "house_shadow_e", Tile(b.X + b.W, y), _zoom, default);
            book.Draw(on, "house_shadow_ne", Tile(b.X + b.W, b.Y), _zoom, default);
            book.Draw(on, "house_shadow_se", Tile(b.X + b.W, b.Y + b.H), _zoom, default);
        }
        foreach (var s in _deep) DrawStanding(on, book, s);
        if (ShowMana && _haze != null) on.DrawTextureRect(_haze, new Rect2(_offset, new Vector2(w.W, Rows) * _zoom), false);
    }

    /// <summary>Sown in spring, green in summer, golden in autumn, and then harvested one field after the other.</summary>
    private static string Crop(World w, int tile, int look)
    {
        double year = w.YearPart * 4;
        if (look == World.Ground.Garden) return year < 0.4 || year >= 3 ? "tile_soil" : year < 1.4 ? "tile_crop_1" : "tile_crop_2";
        var f = w.Town!.Fields.Find(f => f.Area.Has(tile % w.W, tile / w.W));
        double late = (f?.Crop ?? 0) * 0.18 + tile / w.W % 5 * 0.03;
        return year < 0.35 + late || year > 2.55 + late ? "tile_soil" : year < 1 + late ? "tile_crop_1" : year < 1.95 + late ? "tile_crop_2" : "tile_crop_3";
    }

    // ---- What stands on it ----

    /// <summary>Something that does not move, with the row its lower edge stands on.</summary>
    private readonly record struct Standing(float Row, float X, string Id, int Variant, float High, float Wide);

    private readonly List<Standing> _standing = [], _deep = [];
    private static readonly string[] Trees = ["prop_tree_oak", "prop_tree_birch", "prop_tree_pine"];

    private void Add(List<Standing> to, string id, float x, float y, int variant, float row = -1)
    {
        var size = Main.Sprites.SizeOf(id);
        if (size.X > 0) to.Add(new Standing(row < 0 ? y : row, x, id, variant, y + 0.5f - size.Y / 2, size.X));
    }

    private void DrawStanding(CanvasItem on, SpriteBook book, in Standing s)
    {
        var p = Tile(s.X, s.High);
        if (p.X < -3 * _zoom || p.Y < -3 * _zoom || p.X > Size.X + 3 * _zoom || p.Y > Size.Y + 3 * _zoom) return;
        book.Draw(on, s.Id, p, _zoom, new Look(0.4f, 0.4f, s.Variant, Colors.White, 0), 1, s.Wide is > 0 and < 0.7f ? s.Wide : 1); // only those in a shrine are that small
    }

    /// <summary>A small roof, and one of those it is for under it.</summary>
    private void AddShrine(World w, TownThing o)
    {
        Add(_standing, "prop_shrine", o.X, o.Y, 0);
        string lineage = o.Kind[World.ShrineKind.Length..];
        if (w.Content.Lineages.Find(l => l.Id == lineage).Members is { } kin && kin.Where(m => Main.Sprites.Has(m.Id)).OrderBy(m => m.Tier).ThenBy(m => m.Colony != null).FirstOrDefault() is { } one)
            _standing.Add(new Standing(o.Y + 0.01f, o.X, one.Id, Fixed(o.X * 31 + o.Y), o.Y - 0.52f, 0.62f));
    }

    /// <summary>Collects everything that stands still. Done again whenever the town changes.</summary>
    private void PrepareScene(World w)
    {
        var t = w.Town!;
        if (_sceneVersion == t.Version && _sceneWorld == w) return;
        (_sceneVersion, _sceneWorld) = (t.Version, w);
        ReadGround(w);
        _standing.Clear();
        _deep.Clear();
        bool At(int x, int y, int ground) => x >= 0 && y >= 0 && x < w.W && y < Rows && w.Surface[y * w.W + x] == ground;
        for (int y = 0; y < Rows; y++)
            for (int x = 0; x < w.W; x++)
            {
                int i = y * w.W + x, ground = w.Surface[i], h = Fixed(i);
                switch (ground)
                {
                    case World.Ground.Tree:
                        // In the deep forest not every tile needs a whole tree.
                        bool open = false, all = true;
                        for (int dy = -3; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { bool tree = At(x + dx, y + dy, ground) || y + dy < 0 || y + dy >= Rows || x + dx < 0 || x + dx >= w.W; all &= tree; open |= !tree && dy < 1; }
                        if (all && (x + y * 2) % 3 != 0 && h % 11 != 0) break;
                        float loose = all ? 0.22f : 0.09f;
                        // Kinds of trees stand together in groups.
                        double group = Math.Sin(x * 0.21 + w.Seed % 7) + Math.Sin(y * 0.33 + x * 0.09 + w.Seed % 5);
                        int kind = h % 5 == 0 ? h / 5 % 3 : group > 0.5 ? 2 : group > -0.7 ? 0 : 1;
                        Add(open ? _standing : _deep, Seasonal(Trees[kind], SeasonAt(w, i)), x + (h / 16 % 5 - 2) * loose, y + (h / 128 % 5 - 2) * loose * 0.8f, h);
                        break;
                    case World.Ground.Palisade or World.Ground.CityWall:
                        if (t.Plan!.Towers.Contains(i) && ground == World.Ground.CityWall) { Add(_standing, "prop_tower", x, y, h); break; }
                        bool across = At(x - 1, y, ground) || At(x + 1, y, ground);
                        Add(_standing, $"prop_{(ground == World.Ground.Palisade ? "palisade" : "citywall")}_{(across ? "h" : "v")}", x, y, h);
                        break;
                    case World.Ground.Fence: Add(_standing, At(x - 1, y, ground) || At(x + 1, y, ground) ? "prop_fence_h" : "prop_fence_v", x, y, h); break;
                    // A gate wherever a lane leads through the city wall.
                    case World.Ground.Path or World.Ground.Cobble when At(x - 1, y, World.Ground.CityWall) && At(x + 1, y, World.Ground.CityWall): Add(_standing, "prop_gate", x, y, h, y - 0.6f); break;
                }
            }
        foreach (var o in t.Things)
            if (o.Kind.StartsWith("tree_")) Add(_standing, Seasonal($"prop_{o.Kind}", SeasonAt(w, o.Y * w.W + o.X)), o.X, o.Y, Fixed(o.Y * w.W + o.X));
            else if (o.Kind is "bush") Add(_standing, Seasonal("prop_bush", SeasonAt(w, o.Y * w.W + o.X)), o.X, o.Y, Fixed(o.Y * w.W + o.X));
            else if (o.Kind.StartsWith(World.ShrineKind)) AddShrine(w, o);
            else if (o.Kind != "lantern") Add(_standing, $"prop_{o.Kind}", o.X + (Math.Max(1, o.Wide) - 1) / 2f, o.Y, 0);
        foreach (var g in t.Graves) Add(_standing, w.TickCount - g.Tick < 4L * w.Def.TicksPerDay || g.Great ? "prop_grave_new" : "prop_grave", g.X, g.Y, 0);
        if (w.YearPart is > 0.6 and < 0.95) foreach (var f in t.Fields.Where(f => w.YearPart * 4 > 2.6 + f.Crop * 0.18)) for (int k = 0; k < 3; k++) Add(_standing, "prop_haystack", f.Area.X + 1.5f + k * 2.3f, f.Area.Y + 1 + (k * 7 + f.Crop) % 3, 0);
        // Where nobody lives, bushes grow: first around the house, then inside.
        foreach (var b in t.Buildings.Where(b => b.State is BuildingState.Empty or BuildingState.Ruin && !b.Burnt))
        {
            bool fallen = b.State == BuildingState.Ruin;
            for (int k = 0; k < (fallen ? 7 : 4); k++)
            {
                int h = Fixed(b.DoorX * 31 + b.DoorY * 7 + k * 131), x = fallen && k < 4 ? b.X + h % b.W : k % 2 == 0 ? b.X - 1 : b.X + b.W, y = fallen && k < 4 ? b.Y + 1 + h / 16 % (b.H - 1) : b.Y + 1 + h / 16 % b.H, i = y * w.W + x;
                if (x < 0 || x >= w.W || y >= Rows || !fallen && !Green(_looks[i])) continue;
                Add(_standing, Seasonal(k == 5 ? "prop_tree_birch" : "prop_bush", SeasonAt(w, i)), x, y, h, fallen ? Math.Max(y, b.Y + b.H - 0.9f) : y);
            }
        }
        _standing.Sort((a, b) => a.Row.CompareTo(b.Row));
        _deep.Sort((a, b) => a.Row.CompareTo(b.Row));
    }

    private readonly List<(float Row, int Kind, object What)> _moving = [];

    private void DrawTownScene(World w, SpriteBook book, Rect2 screen)
    {
        PrepareScene(w);
        var t = w.Town!;
        _labels.Clear();
        _smoke.Clear();
        _moving.Clear();
        foreach (var c in w.Creatures) if (c.Y < Rows) _moving.Add((RowOf(c), 0, c));
        foreach (var c in t.Folk) if (c.Y < Rows) _moving.Add((RowOf(c), 0, c));
        foreach (var a in t.Animals) _moving.Add((a.Y - 0.05f, 1, a));
        foreach (var b in t.Buildings) _moving.Add((b.Y + b.H - 1 + 0.02f, 2, b));
        foreach (var o in t.Things) if (o.Kind == "lantern") _moving.Add((o.Y, 3, o));
        _moving.Sort((a, b) => a.Row.CompareTo(b.Row));
        int next = 0;
        foreach (var (row, kind, what) in _moving)
        {
            while (next < _standing.Count && _standing[next].Row <= row) DrawStanding(this, book, _standing[next++]);
            switch (kind)
            {
                case 0:
                    // Whoever is under a closed roof cannot be seen, and neither can their name.
                    var c = (Creature)what;
                    if (w.Surface[c.Y * w.W + c.X] != World.Ground.Wood || t.Buildings.Find(b => b.Covers(c.X, c.Y)) is not { } roof || _roofs.GetValueOrDefault(roof, 1) < 0.95f || roof.State == BuildingState.Ruin && !roof.Burnt) DrawCreature(c, w, book, true, screen);
                    break;
                case 1: DrawAnimal((TownAnimal)what, w, book); break;
                case 2: DrawBuilding((Building)what, w, book); break;
                case 3: var o = (TownThing)what; DrawStanding(this, book, new Standing(o.Y, o.X, _dark > 0.25f ? "prop_lantern_lit" : "prop_lantern", 0, o.Y + 0.5f - Main.Sprites.SizeOf("prop_lantern").Y / 2, 1)); break;
            }
        }
        while (next < _standing.Count) DrawStanding(this, book, _standing[next++]);
        foreach (var (at, id, alpha) in _smoke) book.Draw(this, id, at, _zoom, default, alpha);
    }

    private float RowOf(Creature c) => (PositionOf(c).Y - _offset.Y) / _zoom - 0.5f;
    private readonly List<(Vector2 At, string Id, float Alpha)> _smoke = [];

    private void DrawAnimal(TownAnimal a, World w, SpriteBook book)
    {
        var to = new Vector2(a.X, a.Y);
        float way = Main.Speed is > 0 and <= 5 ? (float)((w.TickCount - a.LastMoveTick + Main.TickFraction) / 4.0) : 1;
        bool walks = way < 1;
        if (walks) to = new Vector2(a.PrevX, a.PrevY).Lerp(to, way);
        float time = Time.GetTicksMsec() / 1000f + a.GetHashCode() % 100;
        // Chickens pick, everyone else breathes.
        float bob = walks ? -Math.Abs(Mathf.Sin(time * 11)) * 0.12f : a.Kind == "chicken" && Mathf.Sin(time * 0.9f) > 0.3f ? Math.Max(0, Mathf.Sin(time * 9)) * 0.08f : 0;
        book.Draw(this, a.Kind, Tile(to.X, to.Y + bob), _zoom, new Look((Fixed(a.Name.Length * 7 + a.Kind.Length) % 100) / 100f, 0.4f, a.Name.Length * 13 + (a.Home?.DoorX ?? 0), Colors.White, 0), 1, a.Kind == "chicken" ? 0.85f : 0.95f, a.PrevX > a.X);
    }

    // ---- Houses ----

    private static readonly string[] Roofs = ["thatch", "shingle", "tile", "slate"], RoofParts = ["nw", "n", "ne", "w", "c", "e", "sw", "s", "se", "back_nw", "back_n", "back_ne", "back_w", "back_c", "back_e", "ridge_w", "ridge_c", "ridge_e"];
    private static readonly string[] WallParts = ["w", "c", "e", "door", "window", "window_lit", "boarded"];
    private static readonly Dictionary<string, string[]> RoofIds = Roofs.Append("burnt").Append("snow").ToDictionary(r => r, r => RoofParts.Select(p => $"roof_{r}_{p}").ToArray());
    private static readonly Dictionary<string, string[]> WallIds = new[] { "wood", "plaster", "stone" }.ToDictionary(k => k, k => WallParts.Select(p => $"wall_{k}_{p}").ToArray());

    private static string WallOf(Building b, int hash) => b.Style switch { 0 => "wood", 1 => hash % 3 == 0 ? "wood" : "plaster", 2 => hash % 3 == 0 ? "stone" : "plaster", _ => hash % 3 == 0 ? "plaster" : "stone" };

    private void DrawBuilding(Building b, World w, SpriteBook book)
    {
        var p = Tile(b.X + (b.W - 1) / 2f, b.Y + b.H / 2f);
        if (p.X < -8 * _zoom || p.Y < -8 * _zoom || p.X > Size.X + 8 * _zoom || p.Y > Size.Y + 8 * _zoom) return;
        int hash = Fixed(b.DoorY * w.W + b.DoorX);
        double done = b.State == BuildingState.Site ? b.Progress : 1;
        float alpha = b.State == BuildingState.Site ? 1 : Mathf.Lerp(0.12f, 1, _roofs.GetValueOrDefault(b, 1));
        bool ruin = b.State == BuildingState.Ruin, burnt = ruin && b.Burnt, fallen = ruin && !b.Burnt;
        string wall = WallOf(b, hash), roof = burnt ? "burnt" : Roofs[b.Style];
        var (roofs, walls, snow) = (RoofIds[roof], WallIds[wall], RoofIds["snow"]);
        var (before, now, share) = Turning(w);
        float snowed = now == 3 ? share : before == 3 ? 1 - share : 0;
        int n = b.H - 1, ridge = n >= 5 ? n / 2 : -1, bottom = b.Y + b.H - 1;

        // Most houses are one whole picture. What follows below is for ruins, and for what mods add without a picture.
        if (!ruin && PictureOf(b, hash) is { } whole) { DrawWhole(b, w, book, whole, hash, done, alpha, snowed, walls); return; }

        if (done > 0.62)
        {
            // While it is being built, the roof grows from the eaves upwards.
            int from = done >= 1 ? 0 : (int)Math.Round((1 - (done - 0.62) / 0.33) * n);
            for (int j = Math.Max(0, from); j < n; j++)
                for (int i = 0; i < b.W; i++)
                {
                    int side = i == 0 ? 0 : i == b.W - 1 ? 2 : 1, plain = (j == 0 ? 0 : j == n - 1 ? 6 : 3) + side;
                    int part = ridge < 0 ? plain : j == 0 ? 9 + side : j < ridge ? 12 + side : j == ridge ? 15 + side : plain;
                    int tile = (b.Y + j) * w.W + b.X + i;
                    if (fallen && (Fixed(tile) % 7 < 3 || i > 0 && i < b.W - 1 && j > 0 && Fixed(tile) % 7 < 5)) continue; // the roof has fallen in
                    var at = Tile(b.X + i, b.Y + j);
                    book.Draw(this, roofs[part], at, _zoom, Variant(tile), alpha);
                    if (!burnt && done >= 1 && snowed > 0) book.Draw(this, snow[plain], at, _zoom, default, alpha * snowed);
                }
        }
        if (done > 0.3)
            for (int i = 0; i < b.W; i++)
            {
                if (done < 0.62 && i > (done - 0.3) / 0.3 * b.W) break; // one post after the other
                int x = b.X + i, from = Math.Abs(x - b.DoorX);
                bool window = i > 0 && i < b.W - 1 && from > 0 && (b.W < 6 || from % 2 == 0);
                if (fallen && Fixed(hash + i) % 3 == 0) continue; // holes in the old wall
                int part = i == 0 ? 0 : i == b.W - 1 ? 2 : x == b.DoorX ? b.State == BuildingState.Empty ? 6 : 3 : !window || done < 1 ? 1 : b.State != BuildingState.Standing ? 6 : Lit(b, w, hash + i) ? 5 : 4;
                book.Draw(this, walls[part], Tile(x, bottom), _zoom, default, fallen ? 0.8f : Math.Max(alpha, 0.45f));
            }

        if (b.State == BuildingState.Site || b.Work != BuildingWork.None)
        {
            double part = b.State == BuildingState.Site ? done : 0.5;
            if (part is > 0.1 and < 0.95) for (int i = 0; i < b.W; i += 2) if (b.X + i != b.DoorX) DrawStanding(this, book, new Standing(0, b.X + i + 0.2f, "prop_scaffold", 0, bottom + 0.1f, 1));
            if (b.State == BuildingState.Site && part < 0.7) { DrawStanding(this, book, new Standing(0, b.X + 1, "prop_firewood", 0, b.Y + 1.2f, 1)); DrawStanding(this, book, new Standing(0, b.X + b.W - 1.5f, "prop_crates", 0, b.Y + 1.4f, 1)); }
        }
        if (w.Burning(b))
        {
            for (int k = 0; k < b.W * 2; k++)
            {
                float x = b.X + Fixed(hash + k) % 100 / 100f * (b.W - 0.6f), y = b.Y + Fixed(hash + k * 3) % 100 / 100f * (b.H - 0.8f);
                book.Draw(this, Frame("fx_fire", ((int)(Time.GetTicksMsec() / 110) + k) % 3), Tile(x, y), _zoom, default, 0.95f, 1 + 0.3f * Mathf.Sin(Time.GetTicksMsec() / 170f + k));
            }
            for (int k = 0; k < 3; k++) Smoke(b.X + 1 + k * (b.W - 2) / 2f, b.Y - 0.5f, k, 0.9f);
        }
        if (ruin || done < 1) return;

        int chimney = hash % 2 == 0 ? b.X + b.W - 2 : b.X + 1;
        float top = b.Y + Math.Max(0, ridge) - 0.25f;
        book.Draw(this, "roof_chimney", Tile(chimney, top), _zoom, default, alpha);
        if (b.State == BuildingState.Standing && Cooks(b, w, hash)) Smoke(chimney, top - 1.1f, hash % 7, 0.75f * alpha);
        if (b.Kind == "house") return;
        string sign = $"sign_{w.DefOf(b)?.Sign}";
        if (sign != "sign_") book.Draw(this, book.Has(sign) ? sign : $"sign_{b.Kind}", Tile(b.DoorX + 1, bottom - 0.45f), _zoom, default, Math.Max(alpha, 0.5f));
    }

    private readonly Dictionary<(string, int, int, int), (string Id, string Snow, string Lit, int Wide)?> _pictures = [];

    /// <summary>The picture of a whole house: "house_temple_3_7" is a temple of stage 3 that is 7 tiles wide, "house_home_2_3_1_5" a home of style 2 with three floors.</summary>
    private (string Id, string Snow, string Lit, int Wide)? PictureOf(Building b, int hash)
    {
        bool home = b.Kind == "house";
        var key = home ? ("house", b.Style, b.W, b.Storeys * 3 + hash % 3) : (b.Kind, b.Stage, b.W, 0);
        if (_pictures.TryGetValue(key, out var known)) return known;
        (string, string, string, int)? found = null;
        for (int stage = home ? b.Storeys : b.Stage; stage >= 0 && found == null; stage--)
            for (int wide = b.W; wide >= 3 && found == null; wide--)
            {
                string id = home ? $"house_home_{b.Style}_{stage}_{hash % 3}_{wide}" : $"house_{b.Kind}_{stage}_{wide}";
                if (Main.Sprites.Has(id)) found = (id, $"{id}_snow", $"{id}_lit", wide);
            }
        return _pictures[key] = found;
    }

    /// <summary>How far from the middle a chimney is, in tiles, and how far below the top.</summary>
    private static (float X, float Down)? ChimneyOf(Building b) => b.Kind switch
    {
        "house" => (b.W / 2f - 1, 0.3f), "inn" => (b.W / 2f - 1.05f, 0.4f), "smithy" => (b.W / 2f - 0.85f, b.Stage >= 2 ? 0.5f : 0.3f), "bakery" => (b.W / 2f - 1.15f, 0.3f), "apothecary" when b.Stage > 0 => (b.W / 2f - 0.75f, 1.6f), _ => null,
    };

    private void DrawWhole(Building b, World w, SpriteBook book, (string Id, string Snow, string Lit, int Wide) picture, int hash, double done, float alpha, float snowed, string[] walls)
    {
        float bottom = b.Y + b.H - 0.5f, middle = picture.Wide == b.W ? b.X + (b.W - 1) / 2f : b.DoorX;
        var size = book.SizeOf(picture.Id);
        bool flip = b.Kind == "house" && b.W % 2 == 0 && b.DoorX - b.X < b.W / 2;
        bool gone = b.State == BuildingState.Empty;
        // The ground behind it is a yard. Its rooms only show when one looks inside.
        if (done >= 1 && alpha < 0.95f)
            for (int y = b.Y; y < b.Y + b.H; y++)
                for (int x = b.X; x < b.X + b.W; x++)
                {
                    int i = y * w.W + x;
                    book.Draw(this, w.Surface[i] == World.Ground.Wood ? Wood[Fixed(i) % 3] : House[Fixed(i) % 3], Tile(x, y), _zoom, Variant(i), 1 - alpha);
                }
        // Whoever looks inside still sees where the front is.
        if (alpha < 0.95f)
            for (int i = 0; i < b.W; i++) book.Draw(this, walls[i == 0 ? 0 : i == b.W - 1 ? 2 : b.X + i == b.DoorX ? 3 : 1], Tile(b.X + i, b.Y + b.H - 1), _zoom, default, 0.45f * (1 - alpha));
        var at = Tile(middle, bottom - size.Y / 2);
        float risen = done >= 1 ? 1 : (float)Math.Clamp((done - 0.15) / 0.8, 0, 1);
        if (risen > 0) book.Draw(this, picture.Id, at, _zoom, default, alpha * (gone ? 0.82f : 1), 1, flip, risen);
        if (done >= 1 && snowed > 0) book.Draw(this, picture.Snow, at, _zoom, default, alpha * snowed, 1, flip);
        if (done >= 1 && !gone && Lit(b, w, hash)) book.Draw(this, picture.Lit, at, _zoom, default, alpha, 1, flip);
        if (gone && b.Kind != "house" || gone && alpha > 0.5f) book.Draw(this, walls[6], Tile(b.DoorX, b.Y + b.H - 1), _zoom, default, alpha);

        if (b.State == BuildingState.Site || b.Work != BuildingWork.None)
        {
            for (int i = 0; i < b.W; i += 2) if (b.X + i != b.DoorX) DrawStanding(this, book, new Standing(0, b.X + i + 0.2f, "prop_scaffold", 0, bottom - 0.4f, 1));
            if (b.State == BuildingState.Site && done < 0.7) { DrawStanding(this, book, new Standing(0, b.X + 1, "prop_firewood", 0, b.Y + 1.2f, 1)); DrawStanding(this, book, new Standing(0, b.X + b.W - 1.5f, "prop_crates", 0, b.Y + 1.4f, 1)); }
        }
        if (w.Burning(b))
        {
            float high = size.Y - 0.6f;
            for (int k = 0; k < b.W * 3; k++) book.Draw(this, Frame("fx_fire", ((int)(Time.GetTicksMsec() / 110) + k) % 3), Tile(b.X + Fixed(hash + k) % 100 / 100f * (b.W - 0.6f), bottom - Fixed(hash + k * 3) % 100 / 100f * high), _zoom, default, 0.95f, 1 + 0.3f * Mathf.Sin(Time.GetTicksMsec() / 170f + k));
            for (int k = 0; k < 3; k++) Smoke(b.X + 1 + k * (b.W - 2) / 2f, bottom - size.Y, k, 0.9f);
        }
        if (done >= 1 && b.State == BuildingState.Standing && ChimneyOf(b) is { } pipe && Cooks(b, w, hash)) Smoke(middle + (flip ? -pipe.X : pipe.X), bottom - size.Y + pipe.Down - 0.8f, hash % 7, 0.75f * alpha);
    }

    private void Smoke(float x, float y, int phase, float alpha) => _smoke.Add((Tile(x, y), Frame("fx_smoke", (int)(Time.GetTicksMsec() / 260 + (ulong)phase) % 4), alpha));

    private static bool Cooks(Building b, World w, int hash)
    {
        if (b.Kind is "inn" or "smithy" or "bakery") return w.Hour is > 5.5 and < 23;
        if (b.Kind != "house") return w.Season == 3 && w.Hour is > 6 and < 21;
        double h = w.Hour + hash % 10 / 10.0;
        return h is > 6 and < 9 or > 11.3 and < 13.5 or > 17.5 and < 22 || w.Season == 3 && hash % 3 != 0;
    }

    /// <summary>People go to bed at different times, and the inn stays open longest.</summary>
    private bool Lit(Building b, World w, int hash)
    {
        if (_dark < 0.3f) return false;
        double h = w.Hour, bed = b.Kind == "inn" ? 25.5 : b.Kind == "house" ? 21.3 + Fixed(hash) % 100 / 45.0 : 20 + Fixed(hash) % 100 / 60.0, up = b.Kind == "bakery" ? 3.5 : 5.2 + Fixed(hash) % 100 / 70.0;
        if (h < 12) return h > up || h + 24 < bed;
        return h < bed && Fixed(hash * 3) % 5 != 0;
    }

    // ---- Light ----

    private float _dark, _calm = 1;                   // how dark it is, and how much the hour counts at this speed
    private Image? _lightImage;
    private ImageTexture? _lightMap;
    private byte[] _lightPixels = [];
    private (float, int, int, int) _lightKey;
    private const int Fine = 2;                       // points of light per tile

    private static readonly (float Hour, Color Light)[] Day =
    [
        (0, new(0.39f, 0.44f, 0.64f)), (4.6f, new(0.40f, 0.44f, 0.64f)), (5.8f, new(0.78f, 0.66f, 0.76f)), (7, new(1, 0.92f, 0.84f)), (8.5f, new(1, 1, 1)),
        (16.5f, new(1, 1, 1)), (18.3f, new(1, 0.88f, 0.70f)), (19.6f, new(0.82f, 0.62f, 0.66f)), (21, new(0.49f, 0.49f, 0.67f)), (22.5f, new(0.39f, 0.44f, 0.64f)), (24, new(0.39f, 0.44f, 0.64f)),
    ];

    private static Color LightAt(double hour)
    {
        for (int i = 1; i < Day.Length; i++)
            if (hour <= Day[i].Hour) return Day[i - 1].Light.Lerp(Day[i].Light, (float)((hour - Day[i - 1].Hour) / (Day[i].Hour - Day[i - 1].Hour)));
        return Day[^1].Light;
    }

    private void UpdateLight(World w, double delta)
    {
        // Days that fly by would only flicker, so fast time has an even daylight.
        if (Main.Speed > 0 || Main.Skipping)
        {
            float wish = Main.Skipping || Main.Speed >= 20 ? 0 : Main.Speed <= 5 ? 1 : 1 - (float)(Main.Speed - 5) / 15;
            _calm = Mathf.MoveToward(_calm, wish, (float)delta * 1.2f);
        }
        // Winter days are short, summer days are long.
        double hour = w.Hour, late = -0.9 * Math.Cos((w.YearPart - 0.375) * Math.Tau + Math.PI);
        hour = Math.Clamp(hour > 12 ? hour - late : hour + late, 0, 24);
        var sky = Colors.White.Lerp(LightAt(hour), _calm);
        _dark = Mathf.Clamp((1 - sky.V * 0.35f - (sky.R + sky.G + sky.B) / 3 * 0.65f) * 2.1f, 0, 1);
        _light.Visible = sky.R + sky.G + sky.B < 2.97f || w.Town!.Buildings.Exists(w.Burning);
        if (!_light.Visible) return;
        var key = (Mathf.Round((sky.R + sky.G * 3 + sky.B * 7) * 60), w.Town!.Version, w.Town.Things.Count, (int)(Time.GetTicksMsec() / 200));
        if (key != _lightKey) { _lightKey = key; MakeLight(w, sky); }
        _light.QueueRedraw();
    }

    private void MakeLight(World w, Color sky)
    {
        int width = w.W * Fine, height = Rows * Fine;
        var sum = _lightSum.Length == width * height ? _lightSum : _lightSum = new float[width * height];
        Array.Clear(sum);
        void Shine(float x, float y, float reach, float strength)
        {
            float cx = (x + 0.5f) * Fine, cy = (y + 0.5f) * Fine, r = reach * Fine;
            for (int py = Math.Max(0, (int)(cy - r)); py <= Math.Min(height - 1, (int)(cy + r)); py++)
                for (int px = Math.Max(0, (int)(cx - r)); px <= Math.Min(width - 1, (int)(cx + r)); px++)
                {
                    float d = Mathf.Sqrt((px + 0.5f - cx) * (px + 0.5f - cx) + (py + 0.5f - cy) * (py + 0.5f - cy)) / r;
                    if (d < 1) sum[py * width + px] += (1 - d) * (1 - d) * strength * 1.35f;
                }
        }
        if (_dark > 0.25f)
        {
            // In the Night of Lamps everybody at the stairs holds a light.
            if (w.Feast is { Lamps: true, Begun: true }) foreach (var c in w.Town!.Folk.Concat(w.Creatures)) if (c.Y < Rows && w.CarriesLamp(c)) Shine(c.X, c.Y - 0.3f, 2.6f, 0.8f);
            foreach (var o in w.Town!.Things) if (o.Kind == "lantern") Shine(o.X, o.Y - 0.6f, 6, 1);
            foreach (var b in w.Town.Buildings)
            {
                if (b.State != BuildingState.Standing) continue;
                int hash = Fixed(b.DoorY * w.W + b.DoorX);
                // High windows give light too, floor by floor.
                if (PictureOf(b, hash) is { } tall && Lit(b, w, hash))
                {
                    float high = Main.Sprites.SizeOf(tall.Id).Y;
                    for (float up = 2.2f; up < high - 1.5f; up += 1.8f) Shine(b.X + (b.W - 1) / 2f, b.Y + b.H - 0.5f - up, 1.5f + b.W * 0.45f, b.Kind == "house" ? 0.4f : 0.6f);
                }
                for (int i = 1; i < b.W - 1; i++) if (Math.Abs(b.X + i - b.DoorX) is > 0 and var from && (b.W < 6 || from % 2 == 0) && Lit(b, w, hash + i)) Shine(b.X + i, b.Y + b.H - 0.7f, 2.8f, 0.75f);
            }
        }
        float flicker = 1 + 0.12f * Mathf.Sin(Time.GetTicksMsec() / 130f);
        foreach (var b in w.Town!.Buildings) if (w.Burning(b)) Shine(b.X + b.W / 2f, b.Y + b.H / 2f, 11 * flicker, 1.3f);
        if (_lightPixels.Length != width * height * 3) { _lightPixels = new byte[width * height * 3]; _lightImage = Image.CreateEmpty(width, height, false, Image.Format.Rgb8); _lightMap = null; }
        for (int i = 0; i < sum.Length; i++)
        {
            float s = Math.Min(1, sum[i]);
            _lightPixels[i * 3] = (byte)(Mathf.Lerp(sky.R, Math.Max(sky.R, 1f), s) * 255);
            _lightPixels[i * 3 + 1] = (byte)(Mathf.Lerp(sky.G, Math.Max(sky.G, 0.86f), s) * 255);
            _lightPixels[i * 3 + 2] = (byte)(Mathf.Lerp(sky.B, Math.Max(sky.B * 0.8f, 0.62f), s) * 255);
        }
        _lightImage!.SetData(width, height, false, Image.Format.Rgb8, _lightPixels);
        if (_lightMap == null) _lightMap = ImageTexture.CreateFromImage(_lightImage); else _lightMap.Update(_lightImage);
    }
    private float[] _lightSum = [];

    private void PaintLight(Layer on)
    {
        if (_lightMap != null) on.DrawTextureRect(_lightMap, new Rect2(_offset, new Vector2(Main.World.W, Rows) * _zoom), false);
    }

    // ---- Above the light: names, snow and falling leaves ----

    private readonly List<(Vector2 At, string Text, Color Color)> _labels = [];

    private void PaintOver(Layer on)
    {
        var w = Main.World;
        float seconds = Time.GetTicksMsec() / 1000f;
        double year = w.YearPart * 4;
        // Some days it snows, and in autumn leaves are in the air.
        bool snows = year >= 3.05 && Fixed((int)w.Day * 13) % 3 != 0, leaves = year is > 2.2 and < 3;
        if (_zoom >= 8 && Main.Speed <= 5 && !Main.Skipping && (snows || leaves))
        {
            var area = new Rect2(_offset, new Vector2(w.W, Rows) * _zoom).Intersection(new Rect2(Vector2.Zero, Size));
            for (int k = 0; k < (snows ? 220 : 26); k++)
            {
                float speed = 26 + Fixed(k) % 30, x = Fixed(k * 5 + 1) % 10000 / 10000f * area.Size.X + Mathf.Sin(seconds * 0.7f + k) * 14, y = (Fixed(k * 7 + 3) % 10000 / 10000f * area.Size.Y + seconds * speed) % Math.Max(1, area.Size.Y);
                if (snows) on.DrawCircle(area.Position + new Vector2(x, y), 1 + Fixed(k) % 3 * 0.5f, new Color(1, 1, 1, 0.55f));
                else on.DrawRect(new Rect2(area.Position + new Vector2(x, y), new Vector2(3, 2)), k % 2 == 0 ? new Color(0.85f, 0.45f, 0.15f, 0.8f) : new Color(0.8f, 0.62f, 0.2f, 0.8f));
            }
        }
        foreach (var (at, text, color) in _labels)
        {
            var box = _font.GetStringSize(text, HorizontalAlignment.Left, -1, 13);
            on.DrawString(_font, at + new Vector2(-box.X / 2 + 1, 5), text, HorizontalAlignment.Left, -1, 13, new Color(0, 0, 0, 0.6f));
            on.DrawString(_font, at + new Vector2(-box.X / 2, 4), text, HorizontalAlignment.Left, -1, 13, color);
        }
    }

    // ---- What the mouse points at ----

    private string InDungeon(World w, Vector2I tile, Vector2 at)
    {
        if (tile.X < 0 || tile.X >= w.W || tile.Y < Floor * Rows || tile.Y >= (Floor + 1) * Rows) return "";
        int t = tile.Y * w.W + tile.X;
        if (CreatureAt(at) is { } c && Tile(c.X, c.Y).DistanceTo(at) < _zoom * 0.8f) return $"{c.FullName}\n{(c.Person != null ? World.Describe(c) : c.Kind).Capitalize2()}, level {c.Level}";
        if (w.Chests.Find(k => k.Y * w.W + k.X == t) is { } chest) return chest.Opened ? "An empty chest" : "A chest that nobody has opened yet";
        if (w.LooseItems.Find(k => k.Y * w.W + k.X == t) is { } thing) return thing.Item.FullName.Capitalize2();
        if (w.Traps.TryGetValue(t, out var trap)) return $"{trap.Def.Name}{(w.TickCount >= trap.ArmedTick ? "" : ", not ready again yet")}";
        if (w.StairsTo(t) >= 0) return $"Stairs to {w.Floors[w.FloorOf(w.StairsTo(t) / w.W)].Name}";
        if (w.PlaceAt(t) is { } p) return $"{p.Name.Capitalize2()}\n{p.Def.Description}";
        return "";
    }

    public override string _GetTooltip(Vector2 at)
    {
        if (Main.God.Active) return "";
        var (w, tile) = (Main.World, TileAt(at));
        if (!ShowsTown) return InDungeon(w, tile, at);
        var t = w.Town!;
        if (tile.X < 0 || tile.Y < 0 || tile.X >= w.W || tile.Y >= Rows) return "";
        if (CreatureAt(at) is { Person: not null } c && Tile(c.X, c.Y).DistanceTo(at) < _zoom * 0.9f) return c.Person.Resident || c.Person.Job != "" ? $"{c.FullName}, {(c.Person.Resident ? c.Person.Job.Replace('_', ' ') : c.Person.Job)}\n{w.DoingInTown(c)}" : c.FullName;
        if (t.Graves.Find(g => g.X == tile.X && (g.Y == tile.Y || g.Y == tile.Y + 1)) is { } g) return $"{g.Name}\n{g.Text.Capitalize2()}\n{w.DateText(g.Tick)}";
        if (t.Things.Find(o => o.Text != "" && Math.Abs(o.X - tile.X) <= 1 && tile.Y <= o.Y && tile.Y >= o.Y - 1) is { } o) return o.Kind.StartsWith(World.ShrineKind) ? o.Text : $"In memory of {o.Text}";
        if (t.Buildings.Find(b => b.Covers(tile.X, tile.Y)) is { } b)
        {
            string state = w.Burning(b) ? "On fire!" : b.State switch { BuildingState.Site => $"Being built, {b.Progress:P0} done", BuildingState.Empty => "Nobody lives here any more", BuildingState.Ruin => b.Work != BuildingWork.None ? "Being built again" : b.Burnt ? "Burnt down" : "A ruin", _ => b.Work switch { BuildingWork.Renew => "Being renewed", BuildingWork.Enlarge => "Being rebuilt, larger than before", _ => "" } };
            string people = string.Join(", ", w.Residents(t, b).Select(c => c.Name.Split(' ')[0]));
            string story = string.Join("\n", b.Story.TakeLast(4).Select(s => $"{w.DateText(s.Tick)}: {s.Text}"));
            string age = b.Heritage ? "One of the first houses of the town" : "";
            return string.Join("\n", new[] { w.NameOf(b), w.DefOf(b) is { } what ? World.StageOf(what, b)?.Description ?? what.Description : "", b.Patron != "" ? $"Because of {b.Patron}" : "", state, people != "" ? $"Lives here: {people}" : "", age, story }.Where(s => s != ""));
        }
        return "";
    }
}
