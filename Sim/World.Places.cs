using System.Text.Json.Serialization;

namespace IsekaiSim;

/// <summary>What is special about a place, beyond its effects on everyone inside.</summary>
public enum PlaceRule
{
    None,
    /// <summary>Wounds close and poison leaves the body.</summary>
    Spring,
    /// <summary>Nobody hunts here.</summary>
    Truce,
    /// <summary>Those who can read come out knowing more.</summary>
    Library,
    /// <summary>Every few days the brave of the floor find out who is the best of them.</summary>
    Arena,
    /// <summary>Everyone meets themselves here, once.</summary>
    Mirror,
    /// <summary>Takes coins. Now and then it gives something back.</summary>
    Well,
    /// <summary>Remembers every death inside, and pays for them.</summary>
    Altar,
    /// <summary>The dead do not stay down.</summary>
    Graves,
    /// <summary>Bodies change faster.</summary>
    Cocoon,
    /// <summary>Mends and improves what is carried in.</summary>
    Forge,
    /// <summary>The names of the great dead appear on the wall.</summary>
    Names,
    /// <summary>Time runs differently inside.</summary>
    Ring,
    /// <summary>Chests, and somebody who sits on them.</summary>
    Hoard,
    /// <summary>The seat of the keeper of the floor, who is stronger here.</summary>
    Throne,
    /// <summary>A door that leads to another door of the same kind.</summary>
    Door,
}

/// <summary>A kind of special place inside the dungeon. See data/places.</summary>
public sealed class PlaceDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Names for single places of this kind. Without them each is called by the name of the kind.</summary>
    public List<string> Names { get; init; } = [];
    /// <summary>What somebody from the town says who finds it.</summary>
    public string Found { get; init; } = "";
    public string Color { get; init; } = "#b8a88a";
    /// <summary>"hall", "pillars", "round", "cross", "temple", "vault", "maze", or "open" for a wide spot without walls.</summary>
    public string Shape { get; init; } = "hall";
    public int Width { get; init; } = 11;
    public int Height { get; init; } = 9;
    /// <summary>First floor on which it may be found, 1 is the top one.</summary>
    public int FromFloor { get; init; } = 1;
    public double Weight { get; init; } = 1;
    /// <summary>Most of them in one world. 0: as many as there is room for.</summary>
    public int Most { get; init; } = 2;
    /// <summary>Landscapes in which it is found three times as often.</summary>
    public List<string> Biomes { get; init; } = [];
    public PlaceRule Rule { get; init; }
    /// <summary>Changes for everyone inside. For a throne only for the keeper of the floor.</summary>
    public Dictionary<Stat, double> Effects { get; init; } = [];
    /// <summary>Added to the mana of the ground, and the kind it turns into.</summary>
    public double Mana { get; init; }
    public string ManaKind { get; init; } = "";
    public double MossGrowth { get; init; } = 1;
    public int Chests { get; init; }
    public int Traps { get; init; }
    /// <summary>Species that may be found here from the start. One of those that exist in this world is chosen.</summary>
    public List<string> Guards { get; init; } = [];
    /// <summary>For an altar: what may answer if nobody has deserved a gift.</summary>
    public List<string> Calls { get; init; } = [];
    /// <summary>Whether a living dungeon core can build it, and what that costs.</summary>
    public double Cost { get; init; } = 500;
    /// <summary>The ground inside: "flagstone", "carpet", "sandring" or "softmoss". Empty: like everywhere around it. Pictures placefloor_&lt;name&gt;_0 to 2.</summary>
    public string Floor { get; init; } = "flagstone";
    /// <summary>Names of pictures that stand along the walls.</summary>
    public List<string> Decor { get; init; } = [];
}

/// <summary>One special place with its own name and story.</summary>
public sealed class Place
{
    public required int Id { get; init; }
    public required PlaceDef Def { get; init; }
    public string Name { get; init; } = "";
    /// <summary>The middle.</summary>
    public int X, Y;
    public List<int> Tiles { get; internal set; } = [];
    public long Since { get; init; }
    /// <summary>Empty if it was there from the beginning.</summary>
    public string BuiltBy { get; init; } = "";
    public string FoundBy { get; internal set; } = "";
    public long FoundTick { get; internal set; } = -1;
    public int Visits { get; internal set; }
    /// <summary>What has gathered here: coins, lives, or names.</summary>
    public double Charge { get; internal set; }
    public long Next { get; internal set; }
    /// <summary>Who has already met what is waiting here.</summary>
    internal HashSet<int> Seen { get; } = [];
    public List<(long Tick, string Text)> Story { get; } = [];
    internal void Tell(long tick, string text)
    {
        if (Story.Count >= 40) Story.RemoveAt(1);
        Story.Add((tick, text));
    }
}

/// <summary>
/// Special places: rooms that somebody has built, or that have grown, long before anyone was there to ask. They change those who enter,
/// creatures look for them, adventurers find them, and a rich core builds more.
/// </summary>
public sealed partial class World
{
    public List<Place> Places { get; } = [];
    private int _nextPlace = 1;
    /// <summary>For every tile the number of its place in Places plus 1. Made again when something has changed.</summary>
    [NotSaved] private short[] _placeAt = [];
    [NotSaved] private bool _truces;
    private const int PlaceBeat = 50;

    public Place? PlaceAt(int tile)
    {
        if (_placeAt == null || _placeAt.Length != Rock.Length) MapPlaces();
        return tile >= 0 && tile < _placeAt!.Length && _placeAt[tile] > 0 ? Places[_placeAt[tile] - 1] : null;
    }

    private void MapPlaces()
    {
        _placeAt = new short[Rock.Length];
        _truces = false;
        for (int i = 0; i < Places.Count; i++)
        {
            foreach (int t in Places[i].Tiles) if (t < _placeAt.Length) _placeAt[t] = (short)(i + 1);
            _truces |= Places[i].Def.Rule == PlaceRule.Truce;
        }
    }

    private bool InTruce(int tile) => _truces && PlaceAt(tile)?.Def.Rule == PlaceRule.Truce;

    // ---- Building ----

    /// <summary>What a place looks like: 1 stays as it is, 2 becomes open, 3 becomes wall, 4 becomes open and belongs to the inside.</summary>
    private static byte[,] Draw(PlaceDef d, Rng rng)
    {
        int w = d.Width + 4, h = d.Height + 4; // a path around, then the wall, then the inside
        var plan = new byte[w, h];
        double cx = (w - 1) / 2.0, cy = (h - 1) / 2.0, rx = d.Width / 2.0, ry = d.Height / 2.0;
        bool round = d.Shape is "round" or "open";
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                double far = round ? Math.Sqrt(Math.Pow((x - cx) / rx, 2) + Math.Pow((y - cy) / ry, 2)) : Math.Max(Math.Abs(x - cx) - rx, Math.Abs(y - cy) - ry);
                bool inside = round ? far <= 1 : far < 0, wall = !inside && (round ? Math.Sqrt(Math.Pow((x - cx) / (rx + 1.2), 2) + Math.Pow((y - cy) / (ry + 1.2), 2)) <= 1 : far < 1);
                plan[x, y] = (byte)(inside ? 4 : d.Shape == "open" ? 1 : wall ? 3 : 2);
            }
        if (d.Shape == "open") return plan;
        void Set(int x, int y, byte to) { if (x > 1 && y > 1 && x < w - 2 && y < h - 2) plan[x, y] = to; }
        switch (d.Shape)
        {
            case "pillars": for (int x = 4; x < w - 4; x += 3) for (int y = 4; y < h - 4; y += 3) Set(x, y, 3); break;
            case "temple": for (int x = 3; x < w - 3; x += 2) { Set(x, 3, 3); Set(x, h - 4, 3); } break;
            case "cross":
                int bx = Math.Max(2, d.Width / 4), by = Math.Max(2, d.Height / 4);
                for (int x = 1; x < w - 1; x++) for (int y = 1; y < h - 1; y++) if ((x < 2 + bx || x > w - 3 - bx) && (y < 2 + by || y > h - 3 - by)) plan[x, y] = 3;
                break;
            case "vault": for (int x = 2; x < w - 2; x++) if (x != w / 2) Set(x, h - 5, 3); break;
            case "maze":
                for (int x = 3; x < w - 3; x += 2) for (int y = 3; y < h - 3; y += 2) { Set(x, y, 3); var (dx, dy) = Dirs[rng.Next(4)]; Set(x + dx, y + dy, 3); }
                break;
        }
        // Doors. A vault has only one.
        var doors = new List<(int X, int Y, int Dx, int Dy)> { (w / 2, h - 2, 0, 1), (w / 2, 1, 0, -1), (1, h / 2, -1, 0), (w - 2, h / 2, 1, 0) };
        int first = rng.Next(4), count = d.Shape == "vault" ? 1 : 2 + rng.Next(3);
        for (int i = 0; i < count; i++)
        {
            var (x, y, dx, dy) = doors[d.Shape == "vault" ? 0 : (first + i) % 4];
            // Through the wall and through whatever stands behind it.
            for (int step = 0; step < 6 && x - dx * step is > 0 and var ix && y - dy * step is > 0 and var iy && ix < w - 1 && iy < h - 1; step++)
            {
                bool done = plan[ix, iy] == 4;
                if (!done) { plan[ix, iy] = (byte)(step == 0 && !round ? 2 : 4); if (dx == 0 && ix + 1 < w - 1 && step == 0) plan[ix + 1, iy] = 2; }
                if (done && step > 0) break;
            }
        }
        return plan;
    }

    private PlaceDef? ChoosePlace(int depth, Func<PlaceDef, bool>? fits = null, bool core = false)
    {
        PlaceDef? chosen = null;
        double total = 0;
        foreach (var d in Content.Places)
        {
            double weight = d.Weight * Def.PlaceTastes.GetValueOrDefault(d.Id, 1);
            if (weight <= 0 || d.FromFloor > depth || d.Most > 0 && Places.Count(p => p.Def == d) >= Math.Ceiling(d.Most * Math.Sqrt(Room)) || core && d.Cost <= 0 || fits != null && !fits(d)) continue;
            weight /= 1 + 2 * Places.Count(p => p.Def == d); // rather something new
            total += weight;
            if (Rng.Chance(weight / total)) chosen = d;
        }
        return chosen;
    }

    private bool Overlaps(PlaceDef d, int x, int y) => Places.Exists(p => FloorOf(p.Y) == FloorOf(y) && Math.Abs(p.X - x) < (p.Def.Width + d.Width) / 2 + 5 && Math.Abs(p.Y - y) < (p.Def.Height + d.Height) / 2 + 5);

    /// <summary>Puts special places into a floor that is just being made. "rock" and "biomes" are for this floor alone.</summary>
    private List<(PlaceDef Def, int X, int Y, List<int> Inside)> DrawPlaces(FloorDef f, int z, bool[] rock, int[] biomes)
    {
        var made = new List<(PlaceDef, int, int, List<int>)>();
        if (f.Town || Content.Places.Count == 0) return made;
        double wish = (f.Places ?? Def.PlacesPerFloor) * Math.Sqrt(Room);
        int wanted = (int)wish + (Rng.Chance(wish - Math.Floor(wish)) ? 1 : 0), depth = FloorNumber(z);
        for (int tries = 0; made.Count < wanted && tries < 60; tries++)
        {
            if (ChoosePlace(depth, d => !made.Exists(m => m.Item1 == d)) is not { } def) break;
            int cx = Rng.Between(def.Width / 2 + 4, W - def.Width / 2 - 5), cy = Rng.Between(def.Height / 2 + 4, FloorHeight - def.Height / 2 - 5);
            var land = biomes[cy * W + cx] < Content.Biomes.Count ? Content.Biomes[biomes[cy * W + cx]].Id : "";
            if (def.Biomes.Count > 0 && !def.Biomes.Contains(land) && Rng.Chance(0.67)) continue;
            if (made.Exists(m => Math.Abs(m.Item2 - cx) < (m.Item1.Width + def.Width) / 2 + 5 && Math.Abs(m.Item3 - cy) < (m.Item1.Height + def.Height) / 2 + 5)) continue;
            // It has to touch the caves, or nobody would ever get in.
            var plan = Draw(def, Rng);
            int w = plan.GetLength(0), h = plan.GetLength(1), x0 = cx - w / 2, y0 = cy - h / 2, open = 0;
            for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) if (!rock[(y0 + y) * W + x0 + x]) open++;
            if (open < w * h * 0.3) continue;
            var inside = new List<int>();
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    int i = (y0 + y) * W + x0 + x;
                    if (plan[x, y] == 1 || IsEdge(x0 + x, y0 + y)) continue;
                    rock[i] = plan[x, y] == 3;
                    if (plan[x, y] == 4) inside.Add(i);
                }
            made.Add((def, cx, cy, inside));
        }
        return made;
    }

    private Place Settle(PlaceDef d, int x, int y, List<int> tiles, string builtBy)
    {
        var free = d.Names.Where(n => !Places.Exists(p => p.Name == n)).ToList();
        var p = new Place { Id = _nextPlace++, Def = d, Name = free.Count > 0 ? Rng.Pick(free) : d.Name, X = x, Y = y, Since = TickCount, BuiltBy = builtBy, Tiles = tiles, Next = TickCount + Rng.Between(4, 10) * (long)Def.TicksPerDay };
        Places.Add(p);
        int kind = d.ManaKind == "" ? 0 : Content.ManaKinds.FindIndex(m => m.Id == d.ManaKind) + 1;
        foreach (int t in tiles)
        {
            if (d.Mana != 0) Mana[t] = (float)Math.Clamp(Mana[t] + d.Mana, 0.05, 1.6);
            if (kind > 0) ManaKind[t] = kind;
            _growth[t] *= (float)d.MossGrowth;
        }
        for (int i = 0; i < d.Chests; i++) PutChest(p);
        var kinds = Content.Traps.Where(t => t.FromFloor <= Math.Max(1, FloorNumber(FloorOf(y)))).ToList();
        for (int i = 0; i < d.Traps && kinds.Count > 0; i++)
            if (Spot(p) is >= 0 and var t) Traps[t] = new Trap { X = t % W, Y = t / W, Def = Rng.Pick(kinds) };
        _placeAt = [];
        return p;
    }

    /// <summary>A free tile inside, or -1.</summary>
    private int Spot(Place p)
    {
        for (int i = 0; i < 30 && p.Tiles.Count > 0; i++)
        {
            int t = Rng.Pick(p.Tiles);
            if (!Rock[t] && !Burrow[t] && !Nest[t] && _link[t] == 0 && !Traps.ContainsKey(t) && !Chests.Exists(k => k.Y * W + k.X == t) && (t % W != p.X || t / W != p.Y)) return t;
        }
        return -1;
    }

    private void PutChest(Place p)
    {
        int t = Spot(p), floor = FloorOf(p.Y);
        if (t < 0 || !Content.Items.Exists(i => i.InChests)) return;
        // Better than what lies around elsewhere on the same floor.
        double luck = Rng.NextDouble() * Math.Pow(0.75, FloorNumber(floor));
        var rarity = luck < 0.02 ? Rarity.Legendary : luck < 0.1 ? Rarity.Epic : luck < 0.35 ? Rarity.Rare : Rarity.Uncommon;
        var options = Content.Items.Where(i => i.InChests && i.Rarity == rarity).ToList();
        if (options.Count == 0) options = Content.Items.Where(i => i.InChests).ToList();
        var item = MakeItem(Rng.Pick(options), $"Lay in {p.Name}");
        if (Rng.Chance(0.2)) Enchant(item, 0.5 + 0.1 * FloorNumber(floor), p.Name);
        var chest = new Chest { X = t % W, Y = t / W };
        chest.Items.Add(item);
        Chests.Add(chest);
    }

    /// <summary>Whoever sits in a new place. Called once the first creatures exist.</summary>
    private void PutGuards(Place p)
    {
        var kinds = p.Def.Guards.Select(id => Content.Species.Find(s => s.Id == id)).OfType<SpeciesDef>().Where(s => s.Undead || IsNative(s)).ToList();
        if (kinds.Count == 0 || Spot(p) is not (>= 0 and var t)) return;
        var g = Spawn(Rng.Pick(kinds), t, special: false);
        g.Level = Math.Min(g.LevelCap, Rng.Between(2, 3 + 2 * FloorNumber(FloorOf(p.Y))));
        Renew(g);
        g.Hp = g.MaxHp;
        g.Log(TickCount, $"Was already sitting in {p.Name} when it was found");
    }

    /// <summary>Builds a place into a floor that already lives. Walls only rise where nobody stands.</summary>
    public Place? BuildPlace(PlaceDef d, int x, int y, string by)
    {
        int floor = FloorOf(y), top = floor * FloorHeight;
        x = Math.Clamp(x, d.Width / 2 + 4, W - d.Width / 2 - 5);
        y = Math.Clamp(y, top + d.Height / 2 + 4, top + FloorHeight - d.Height / 2 - 5);
        if (HasTown && floor == 0 || Overlaps(d, x, y)) return null;
        var plan = Draw(d, Rng);
        int w = plan.GetLength(0), h = plan.GetLength(1), x0 = x - w / 2, y0 = y - h / 2;
        var busy = Creatures.Concat(_newborn).Where(c => FloorOf(c.Y) == floor).Select(c => c.Y * W + c.X).Concat(Corpses.Select(k => k.Y * W + k.X)).Concat(LooseItems.Select(k => k.Y * W + k.X))
            .Concat(LooseCores.Select(k => k.Y * W + k.X)).Concat(Chests.Select(k => k.Y * W + k.X)).Concat(Shops.Select(k => k.Y * W + k.X)).Concat(Waystones).Concat(Traps.Keys).ToHashSet();
        if (Core != null) for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) busy.Add((Core.Y + dy) * W + Core.X + dx);
        var filled = new HashSet<int>();
        var inside = new List<int>();
        for (int i = 0; i < w; i++)
            for (int j = 0; j < h; j++)
            {
                int t = (y0 + j) * W + x0 + i;
                if (plan[i, j] == 1 || IsEdge(x0 + i, y0 + j - top) || Surface[t] != Ground.Cave) continue;
                if (plan[i, j] == 3)
                {
                    if (!Rock[t] && !busy.Contains(t) && !Burrow[t] && !Nest[t] && _link[t] == 0) { FillUp(t); filled.Add(t); }
                }
                else if (Rock[t]) DigOut(t, null);
                if (plan[i, j] == 4 && !Rock[t]) inside.Add(t);
            }
        AfterFilling(filled);
        Connect(floor);
        var p = Settle(d, x, y, inside, by);
        PutGuards(p);
        Show("burst", x, y);
        return p;
    }

    /// <summary>A dungeon with more mana than plans builds something beautiful.</summary>
    private bool BuildSomething() => BuildSomething(false);
    private bool BuildSomething(bool wished)
    {
        // First the next floor, then beauty. Unless beauty is what it wants most.
        if (!wished && Core!.FloorsGrown < Def.DeeperFloors.Count && !Rng.Chance(0.25)) return false;
        int floor = RandomDungeonFloor();
        if (Places.Count(p => FloorOf(p.Y) == floor) >= Math.Max(4, Roomy(4)) || ChoosePlace(FloorNumber(floor), core: true) is not { } def || Core!.Mana < def.Cost * 1.3) return false;
        for (int i = 0; i < 30; i++)
        {
            int t = RandomOpen(floor);
            if (Dist(t % W, t / W, Core.X, Core.Y) < 14 || Colonies.Exists(k => !k.Ended && Dist(k.NestX, k.NestY, t % W, t / W) < 14) || BuildPlace(def, t % W, t / W, "the dungeon") is not { } p) continue;
            Spend(def.Cost);
            p.Tell(TickCount, "Built by the dungeon in one night");
            Record(News("core builds", 3), $"The dungeon has built something on {FloorText(floor)} that was not there yesterday: {p.Name}. Nobody has asked for it. It is beautiful", null);
            return true;
        }
        return false;
    }

    // ---- What happens inside ----

    /// <summary>Called when a creature thinks: notices where it is, and what that does to it.</summary>
    private void FeelPlace(Creature c)
    {
        var p = PlaceAt(c.Y * W + c.X);
        if (p == c.Place) return;
        bool matters = p?.Def.Effects.Count > 0 || c.Place?.Def.Effects.Count > 0;
        c.Place = p;
        if (matters) Renew(c);
        if (p == null) return;
        p.Visits++;
        if (c.Person is not { Job: "" } || p.FoundBy != "") return;
        p.FoundBy = c.FullName;
        p.FoundTick = TickCount;
        p.Tell(TickCount, $"Found by {c.FullName}");
        c.Log(TickCount, $"Found {p.Name}, and will tell everyone in town");
        GainXp(c, 25 + 10 * FloorNumber(FloorOf(c.Y)));
        MakeNotable(c, $"has found {p.Name}");
        Record(News("place found", 6), $"{c.FullName} has found {p.Name} on {FloorText(FloorOf(c.Y))}. {(p.Def.Found != "" ? p.Def.Found : p.Def.Description)}", c);
    }

    /// <summary>In its free time a creature remembers a place on its floor that has what it needs.</summary>
    private bool SeekPlace(Creature c)
    {
        if (Places.Count == 0 || !c.Adult || c.Species.BoundToMana > 0 || c.Pregnant || c.IsGuardian) return false;
        if (!Rng.Chance(c.IsKeeper || c.Hp < c.MaxHp * 0.6 ? 0.03 : 0.004 + 0.006 * c.Personality.Curiosity)) return false;
        Place? best = null;
        double wish = 0.35;
        foreach (var p in Places)
        {
            if (FloorOf(p.Y) != FloorOf(c.Y) || p == c.Place || Dist(c.X, c.Y, p.X, p.Y) is var far && far > 60) continue;
            double w = p.Def.Rule switch
            {
                PlaceRule.Throne => c.IsKeeper ? 3 : 0,
                PlaceRule.Spring => c.Hp < c.MaxHp * 0.7 ? 2 : 0.2,
                PlaceRule.Library => c.Mind >= 10 ? 0.5 + c.Mind / 60 : 0,
                PlaceRule.Forge => c.Items.Exists(i => i.Condition < 0.6) ? 1.2 : 0,
                PlaceRule.Cocoon => c.Level >= c.LevelCap && c.Species.Evolutions.Count > 0 ? 1.5 : 0.1,
                PlaceRule.Truce => 0.4 * c.Personality.Sociability + 0.4 * (1 - c.Personality.Bravery),
                PlaceRule.Mirror or PlaceRule.Ring or PlaceRule.Door => p.Seen.Contains(c.Id) ? 0 : 0.8 * c.Personality.Curiosity,
                PlaceRule.Hoard => c.Species.UsesItems ? 0.6 * c.Personality.Bravery : 0,
                PlaceRule.Altar or PlaceRule.Graves => c.Species.Undead || c.Species.Lineage == "demon" ? 0.9 : 0,
                PlaceRule.Arena => 0.6 * c.Personality.Bravery,
                PlaceRule.Names => c.Notable ? 0.5 : 0.1,
                _ => p.Def.MossGrowth > 1.2 && c.Species.Grazes && c.Feeding ? 1.2 : 0.35 * c.Personality.Curiosity,
            } * Rng.Range(0.6, 1.2) / (1 + far * 0.01);
            if (w > wish) (best, wish) = (p, w);
        }
        if (best == null || Spot(best) is not (>= 0 and var t)) return false;
        return TravelTo(c, t % W, t / W, 9000);
    }

    /// <summary>Twelve times a day: everything that places do to those who are in them.</summary>
    private void PlacesTurn()
    {
        if (Places.Count == 0) return;
        const double days = PlaceBeat / 600.0;
        var inside = new List<Creature>[Places.Count];
        if (_placeAt == null || _placeAt.Length != Rock.Length) MapPlaces();
        foreach (var c in Creatures)
            if (c.Alive && _placeAt![c.Y * W + c.X] is > 0 and var n) (inside[n - 1] ??= []).Add(c);
        for (int i = 0; i < Places.Count; i++)
        {
            var (p, here) = (Places[i], inside[i] ?? []);
            switch (p.Def.Rule)
            {
                case PlaceRule.Spring:
                    foreach (var c in here) { c.Poison = 0; if (c.Hp < c.MaxHp && !c.Species.Undead) { c.Hp = Math.Min(c.MaxHp, c.Hp + c.MaxHp * 0.1); if (Rng.Chance(0.1)) Show("heal", c.X, c.Y); } }
                    break;
                case PlaceRule.Library: foreach (var c in here) if (c.Alive) Read(c, p, days); break;
                case PlaceRule.Arena: if (TickCount >= p.Next) Games(p, here); break;
                case PlaceRule.Mirror: foreach (var c in here) if (c.Adult && c.Mind >= 5 && !c.Species.Untouchable && c.Goal is not (Goal.Fight or Goal.Flee) && !p.Seen.Contains(c.Id) && Rng.Chance(0.4)) MeetYourself(c, p); break;
                case PlaceRule.Well: foreach (var c in here) if (c.Person is { Job: "", Gold: >= 20 } && !p.Seen.Contains(c.Id) && Rng.Chance(0.5)) ThrowCoin(c, p); break;
                case PlaceRule.Graves:
                    foreach (var k in _corpsesByFloor[FloorOf(p.Y)].Where(k => _placeAt![k.Y * W + k.X] == i + 1 && CanRise(k)).ToList())
                        if (Rng.Chance(0.12) && Raise(k, null, "mana") is { } risen) { p.Charge++; if (risen.Notable) p.Tell(TickCount, $"{k.Body.FullName} did not stay down"); }
                    break;
                case PlaceRule.Cocoon:
                    foreach (var c in here)
                        if (c.EvolvingTo != null) c.EvolveDue -= PlaceBeat; else if (c.Person == null && c.Adult && !c.Species.Undead) c.Biomass += 0.12 * days * (1 + c.Species.Tier);
                    break;
                case PlaceRule.Forge:
                    foreach (var c in here)
                        foreach (var item in c.Items)
                        {
                            if (item.Condition < 1) item.Condition = Math.Min(1, item.Condition + 0.15);
                            else if (c.Mind >= 8 && item.Quality < 1.4 && Rng.Chance(0.02)) { item.Quality = Math.Round(item.Quality + 0.05, 2); item.Log(TickCount, $"Worked on in {p.Name}"); Renew(c); }
                        }
                    break;
                case PlaceRule.Ring: foreach (var c in here) if (c.Adult && c.Person == null && !c.Species.Undead && !c.Species.Untouchable && !p.Seen.Contains(c.Id) && Rng.Chance(0.15)) Dance(c, p); break;
                case PlaceRule.Door:
                    if (Places.Where(o => o != p && o.Def.Rule == PlaceRule.Door).ToList() is { Count: > 0 } others)
                        foreach (var c in here)
                            if (c.Goal == Goal.Rest && c.Bond == Bond.None && !c.IsKeeper && !c.IsGuardian && c.Species.Colony == null && c.Colony == null && c.Person == null && Rng.Chance(0.12)) GoThrough(c, p, Rng.Pick(others));
                    break;
                case PlaceRule.Hoard:
                    if (TickCount >= p.Next && Core != null && p.Tiles.Count > 0 && Chests.Count(k => !k.Opened && _placeAt![k.Y * W + k.X] == i + 1) == 0)
                    {
                        p.Next = TickCount + 20L * Def.TicksPerDay;
                        if (Core.Mana > 200) { Spend(80); PutChest(p); p.Tell(TickCount, "Somebody has filled it again"); }
                    }
                    break;
            }
        }
    }

    private void Read(Creature c, Place p, double days)
    {
        if (c.Mind < 10 || !c.Adult || !Rng.Chance(days * (0.12 + c.Mind / 250))) return;
        GainXp(c, 8 + c.Level * 2);
        BetweenTwoPages(c, p);
        var open = Content.Learnable.Where(s => s.Rarity <= Rarity.Rare && s.Allowed[c.Species.Index] && s.Learn!.MinMind <= c.Mind && !c.Knows(s.Id) && !KnowsOrOutgrew(c, s) && s.Learn.Requires.All(r => c.Knows(r.Key, r.Value))).ToList();
        if (open.Count == 0 || c.SlotsUsed >= c.Slots) return;
        var skill = Rng.Pick(open);
        if (!Give(c, skill, SkillSource.Learned)) return;
        Announce(c, skill, "learned from an old book the skill");
        if (c.Notable) p.Tell(TickCount, $"{c.FullName} read about {skill.Name}, and understood it");
    }

    /// <summary>The games of an arena. The brave come, somebody wins, and everybody else says that they were not trying.</summary>
    private void Games(Place p, List<Creature> here)
    {
        bool Fit(Creature c) => c.Alive && c.Adult && c.Person == null && c.Colony == null && !c.IsGuardian && !c.Species.Untouchable && !c.Species.Rooted && c.Duel == null && c.EvolvingTo == null && c.SealedUntil == 0 && c.Captor == null && c.Shop == null && c.Bond == Bond.None && c.Species.BoundToMana == 0;
        if (p.Charge == 0)
        {
            // Word gets around. Those who like that sort of thing set out.
            int called = 0;
            foreach (var c in Creatures.Where(c => FloorOf(c.Y) == FloorOf(p.Y) && Fit(c) && c.Personality.Bravery > 0.45 && c.Level >= 3 && c.Hp > c.MaxHp * 0.6).OrderByDescending(c => c.Threat0).Take(10))
                if (Spot(p) is >= 0 and var t && TravelTo(c, t % W, t / W, 12000)) called++;
            p.Charge = called > 1 ? 1 : 0;
            p.Next = TickCount + (called > 1 ? Def.TicksPerDay / 2 : 5L * Def.TicksPerDay);
            return;
        }
        p.Charge = 0;
        p.Next = TickCount + Rng.Between(9, 15) * (long)Def.TicksPerDay;
        var ring = here.Where(c => Fit(c) && c.Level >= 3).OrderBy(_ => Rng.NextDouble()).Take(8).ToList();
        if (ring.Count < 2) return;
        var champion = ring[0];
        int fallen = 0;
        foreach (var next in ring.Skip(1))
        {
            double a = champion.Threat0 * (0.4 + 0.6 * champion.Hp / champion.MaxHp) * Rng.Range(0.6, 1.4), b = next.Threat0 * Rng.Range(0.6, 1.4);
            var (win, lose) = a >= b ? (champion, next) : (next, champion);
            win.Hp = Math.Max(win.MaxHp * 0.25, win.Hp - win.MaxHp * 0.3 * Math.Min(1, Math.Min(a, b) / Math.Max(a, b)));
            GainXp(win, 12 + lose.TotalLevel * 3);
            GainXp(lose, 8);
            Show("hit", lose.X, lose.Y);
            // It is a game, unless there is a reason.
            if (FeelingFor(win, lose) <= Hatred || Rng.Chance(0.05)) { fallen++; Die(lose, $"the games in {p.Name}", win); }
            else { lose.Hp = Math.Min(lose.Hp, lose.MaxHp * 0.3); lose.Log(TickCount, $"Lost to {win.FullName} in {p.Name}, and was let go"); if (Rng.Chance(0.3)) Remember(lose, win, 0.35, Cause.Healed); }
            champion = win;
        }
        if (!champion.Alive) return;
        MakeNotable(champion, $"has won the games in {p.Name}");
        champion.Hp = Math.Max(champion.Hp, champion.MaxHp * 0.6);
        if (champion.Title == "") champion.Title = "Champion";
        champion.Log(TickCount, $"Won the games in {p.Name} against {ring.Count - 1}");
        p.Tell(TickCount, $"{champion.FullName} beat {ring.Count - 1}{(fallen > 0 ? $". {fallen} did not get up again" : "")}");
        Record(News("games", 4), $"{Number(ring.Count).Capital()} from {FloorText(FloorOf(p.Y))} met in {p.Name} to find out who is the best of them. It is {champion.FullName}, {A(champion.Kind.ToLowerInvariant())}{(fallen > 0 ? $". {(fallen == 1 ? "One" : fallen)} did not get up again" : ", and everybody else says that they were not trying")}", champion);
    }

    private void MeetYourself(Creature c, Place p)
    {
        p.Seen.Add(c.Id);
        if (c.Person != null) { GainXp(c, 15); c.Log(TickCount, $"Saw somebody in the mirrors of {p.Name} who waved first"); return; }
        double nerve = 0.35 + 0.4 * c.Personality.Bravery + Math.Min(0.2, c.Spirit / 200);
        if (Rng.Chance(0.07))
        {
            // Nobody can say which of the two came out.
            var o = c.Personality;
            c.Personality = new Personality { Bravery = 1 - o.Bravery, Curiosity = 1 - o.Curiosity, Sociability = 1 - o.Sociability };
            c.Memories.Clear();
            c.Log(TickCount, $"Came out of {p.Name}. It looks the same, but parts its fur on the other side");
            p.Tell(TickCount, $"{c.FullName} went in. Somebody came out");
            Record(News("mirror", 3), $"{c.FullName} went into {p.Name}, and somebody came out who looks exactly the same. Everything it liked it now hates. So far nobody else has noticed", c);
        }
        else if (Rng.Chance(nerve))
        {
            GainXp(c, c.XpToNext * 0.8);
            c.Log(TickCount, $"Met itself in {p.Name}, and won");
            if (c.Notable) p.Tell(TickCount, $"{c.FullName} met itself and won");
        }
        else
        {
            c.Hp = Math.Max(1, c.Hp * 0.35);
            c.Log(TickCount, $"Met itself in {p.Name}, and lost. It knew every move");
            Show("hit", c.X, c.Y);
        }
    }

    private void ThrowCoin(Creature c, Place p)
    {
        p.Seen.Add(c.Id);
        c.Person!.Gold -= 10;
        p.Charge += 10;
        var gifts = Content.Skills.Where(s => s.Gift && s.Rarity < Rarity.Unique && s.Allowed[c.Species.Index] && !c.Knows(s.Id) && !KnowsOrOutgrew(c, s)).ToList();
        if (gifts.Count > 0 && Rng.Chance(0.02 + Math.Min(0.1, p.Charge / 4000)))
        {
            var gift = Rng.Pick(gifts);
            if (!Give(c, gift, SkillSource.Gift)) return;
            p.Tell(TickCount, $"{c.FullName} wished for something, and got {gift.Name}. The {p.Charge:0} coins on the ground are gone");
            Record(News("wish", 4), $"{c.FullName} threw a coin into {p.Name} and wished for something without believing it. The water said yes: {gift.Name}. All the other coins are gone", c);
            p.Charge = 0;
        }
        else c.Log(TickCount, Rng.Chance(0.5) ? $"Threw ten coins into {p.Name}. Something below said thank you" : $"Threw ten coins into {p.Name}, and waited for the splash. It has not come yet");
    }

    /// <summary>Called for every death: an altar counts, and a wall of names writes.</summary>
    private void PlacesSeeDeath(Creature dead, Creature? killer)
    {
        if (Places.Count == 0) return;
        if (PlaceAt(dead.Y * W + dead.X) is { Def.Rule: PlaceRule.Altar } altar)
        {
            altar.Charge += 1 + dead.TotalLevel * (dead.Person != null ? 2 : 1);
            if (altar.Charge >= 90) Answer(altar, killer);
        }
        if (dead.Notable && dead.TotalLevel >= Math.Max(10, _fame) || dead.Person is { Rank: >= 4 } || dead.IsGuardian || dead == DemonLord)
            foreach (var p in Places.Where(p => p.Def.Rule == PlaceRule.Names))
            {
                p.Charge++;
                p.Tell(TickCount, $"A name appeared on the wall: {dead.FullName}, {(dead.Person != null ? Describe(dead) : dead.Kind.ToLowerInvariant())}, level {dead.Level}{(killer != null ? $". Below it, smaller: {killer.FullName}" : "")}");
                if (killer is { Alive: true }) GainXp(killer, 10); // it feels that somebody has written it down
            }
    }

    private void Answer(Place p, Creature? killer)
    {
        p.Charge = 0;
        var gifts = killer is { Alive: true, Adult: true } ? Content.Skills.Where(s => s.Gift && s.Rarity is Rarity.Epic or Rarity.Rare && s.Allowed[killer.Species.Index] && !killer.Knows(s.Id) && !KnowsOrOutgrew(killer, s)).ToList() : [];
        if (gifts.Count > 0 && Rng.Chance(0.6))
        {
            var gift = Rng.Pick(gifts);
            if (Give(killer!, gift, SkillSource.Gift))
            {
                MakeNotable(killer!, $"has been heard in {p.Name}");
                p.Tell(TickCount, $"Was full, and gave {gift.Name} to {killer!.FullName}");
                Record(News("altar", 4), $"Enough have died in {p.Name}. The stone has thanked {killer.FullName} for the last of them, with {gift.Name}", killer);
                return;
            }
        }
        var kinds = p.Def.Calls.Select(id => Content.Species.Find(s => s.Id == id)).OfType<SpeciesDef>().ToList();
        if (kinds.Count == 0 || Spot(p) is not (>= 0 and var t)) return;
        var c = Spawn(Rng.Pick(kinds), t, special: true);
        c.Level = Math.Min(c.LevelCap, 4 + 2 * FloorNumber(FloorOf(p.Y)));
        Renew(c);
        c.Hp = c.MaxHp;
        MakeNotable(c, $"came when enough had died in {p.Name}");
        p.Tell(TickCount, $"Was full. {c.FullName} came out");
        Record(News("altar calls", 4), $"Enough have died in {p.Name}, and somebody has taken it for an invitation: {c.FullName}, {A(c.Kind.ToLowerInvariant())}, level {c.Level}", c);
    }

    private void Dance(Creature c, Place p)
    {
        p.Seen.Add(c.Id);
        double part = Rng.Range(-0.3, 0.35);
        long shift = (long)(part * c.LifespanTicks), grown = (long)(c.Species.MaturityDays * Def.TicksPerDay) + 1;
        // Forward or back, but nobody becomes a child again or dies of one evening.
        long birth = Math.Clamp(c.BirthTick - shift, TickCount - (long)(c.LifespanTicks * 0.9), TickCount - grown);
        double years = Math.Abs(birth - c.BirthTick) / (double)Def.TicksPerDay;
        bool older = birth < c.BirthTick;
        c.BirthTick = birth;
        Note(c);
        UpdateAge(c);
        string by = TextTools.Counted((int)Math.Round(years), "day");
        c.Log(TickCount, $"Danced in {p.Name} for one evening, and is {by} {(older ? "older" : "younger")} now");
        if (!c.Notable) return;
        p.Tell(TickCount, $"{c.FullName} danced for one evening, and was {by} {(older ? "older" : "younger")} afterwards");
        if (years > 25) Record(News("ring", 3), $"{c.FullName} danced in {p.Name} for one evening. It came back {by} {(older ? "older, and asks where everybody is" : "younger, and will not say what it paid")}", c);
    }

    private void GoThrough(Creature c, Place from, Place to)
    {
        if (Spot(to) is not (>= 0 and var t)) return;
        if (ManaNeed(c) is > 0.25 and var need && !Bears(FloorOf(to.Y), need)) return;
        StepThrough(c, t);
        from.Seen.Add(c.Id);
        c.Log(TickCount, $"Opened a door in {from.Name}, and stood in {to.Name}");
        if (!c.Notable || c.TotalLevel < 12) return;
        from.Tell(TickCount, $"{c.FullName} went in and did not come out");
        to.Tell(TickCount, $"{c.FullName} came out without having gone in");
        Record(News("door", 3), $"{c.FullName} has opened a door in {from.Name} on {FloorText(FloorOf(from.Y))} and come out in {to.Name} on {FloorText(FloorOf(to.Y))}. {(FloorOf(to.Y) < FloorOf(from.Y) ? "Up there they are not used to somebody like that" : "It has not found the way back yet")}", c);
    }

    /// <summary>Worlds from before there were places get theirs in one night.</summary>
    private void OldWorldsDay()
    {
        if (_nextPlace > 0) return;
        _nextPlace = 1;
        int built = 0;
        for (int z = FirstDungeonFloor; z < Floors.Count; z++)
            for (int n = Math.Max(1, (int)Math.Round(1.5 * Math.Sqrt(Room))), tries = 0; n > 0 && tries < 40; tries++)
            {
                if (ChoosePlace(FloorNumber(z)) is not { } def) break;
                int t = RandomOpen(z);
                if (Core != null && Dist(t % W, t / W, Core.X, Core.Y) < 14 || Colonies.Exists(k => !k.Ended && Dist(k.NestX, k.NestY, t % W, t / W) < 14) || BuildPlace(def, t % W, t / W, "") == null) continue;
                n--;
                built++;
            }
        if (built > 0) Record(Importance.Historic, $"In one night the walls have moved. On {(built > 3 ? "nearly every floor" : "some floors")} there are rooms now that nobody has ever seen, and dust in them that is older than the dungeon");
    }

    private void FitPlaces()
    {
        _placeAt = [];
        foreach (var p in Places) p.Tiles.RemoveAll(t => t >= Rock.Length);
    }
}
