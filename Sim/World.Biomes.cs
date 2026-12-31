using System.Text.Json.Serialization;

namespace IsekaiSim;

/// <summary>One kind of landscape inside the dungeon. See data/biomes.</summary>
public sealed class BiomeDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>For the map without pictures.</summary>
    public string Color { get; init; } = "#3d363c";
    /// <summary>"caves", or "halls" for rooms with doors between them.</summary>
    public string Shape { get; init; } = "caves";
    /// <summary>Added to the share of rock: above 0 it becomes narrow, below 0 wide.</summary>
    public double Rock { get; init; }
    /// <summary>Added to the mana of the floor.</summary>
    public double Mana { get; init; }
    public double MossGrowth { get; init; } = 1;
    /// <summary>First floor on which it may turn up by itself.</summary>
    public int FromFloor { get; init; } = 1;
    /// <summary>What everyone feels who does not belong here.</summary>
    public Dictionary<Stat, double> Effects { get; init; } = [];
    /// <summary>Lineages or families that belong here.</summary>
    public List<string> Home { get; init; } = [];
    public List<string> Decor { get; init; } = [];
    /// <summary>Share of the ground that lies under water, ice or fire. Only for display.</summary>
    public double Pools { get; init; }
    [JsonIgnore] public int Number { get; internal set; }
    /// <summary>One entry per species.</summary>
    internal bool[] HomeOf = [];
    public bool IsHome(SpeciesDef s) => HomeOf[s.Index];
}

public sealed partial class World
{
    /// <summary>For every tile the number of its landscape in Content.Biomes, 0 for bare caves.</summary>
    public int[] Biome { get; private set; } = [];
    private List<string> _biomeIds = [];
    public BiomeDef? BiomeAt(int tile) => tile >= 0 && tile < Biome.Length && Biome[tile] < Content.Biomes.Count ? Content.Biomes[Biome[tile]] : null;

    /// <summary>The landscapes of a floor, the largest first.</summary>
    public List<BiomeDef> BiomesOf(int floor)
    {
        int size = W * FloorHeight;
        if (Biome.Length < (floor + 1) * size || Content.Biomes.Count == 0) return [];
        var count = new int[Content.Biomes.Count];
        for (int i = floor * size; i < (floor + 1) * size; i++) if (!Rock[i] && Biome[i] < count.Length) count[Biome[i]]++;
        int open = count.Sum();
        return Content.Biomes.Where(b => count[b.Number] > open * 0.03).OrderByDescending(b => count[b.Number]).ToList();
    }

    /// <summary>Decides where each landscape of a new floor lies. The numbers are for the tiles of this floor alone.</summary>
    private int[] LayBiomes(FloorDef f, int z, Rng rng)
    {
        int size = W * FloorHeight;
        var map = new int[size];
        if (f.Town || Content.Biomes.Count == 0) return map;
        var own = f.Biomes.Concat(Def.Biomes).Select(id => Content.Biomes.Find(b => b.Id == id)).OfType<BiomeDef>().Distinct().ToList();
        if (own.Count == 0) return map;
        Array.Fill(map, own[0].Number);
        int depth = FloorNumber(z), patches = Math.Max(1, (int)Math.Round((2 + rng.NextDouble()) * Math.Sqrt(Room)));
        var strange = Content.Biomes.Where(b => b.FromFloor <= depth && b != own[0]).ToList();
        for (int n = 0; n < patches; n++)
        {
            // Mostly what suits the floor, now and then something nobody would expect here.
            var b = own.Count > 1 && rng.Chance(0.75) ? own[rng.Between(1, own.Count - 1)] : strange.Count > 0 ? rng.Pick(strange) : own[0];
            double x0 = rng.Range(8, W - 8), y0 = rng.Range(6, FloorHeight - 6), rx = rng.Range(12, 24), ry = rx * rng.Range(0.6, 0.95), p1 = rng.Range(0, 6), p2 = rng.Range(0, 6);
            for (int i = 0; i < size; i++)
            {
                double dx = (i % W - x0) / rx, dy = (i / W - y0) / ry, angle = Math.Atan2(dy, dx);
                if (dx * dx + dy * dy < Math.Pow(1 + 0.16 * Math.Sin(3 * angle + p1) + 0.09 * Math.Sin(7 * angle + p2), 2)) map[i] = b.Number;
            }
        }
        return map;
    }

    /// <summary>Halls are not made by water. Walls stand in straight lines, with a door in each, and some have fallen.</summary>
    private void BuildHalls(bool[] rock, int[] map)
    {
        const int wide = 12, high = 9;
        int columns = W / wide + 2, rows = FloorHeight / high + 2, sx = Rng.Between(0, wide - 1), sy = Rng.Between(0, high - 1);
        var solid = new bool[columns * rows];
        var (doorX, doorY) = (new int[columns * rows], new int[columns * rows]);
        for (int k = 0; k < solid.Length; k++) (solid[k], doorX[k], doorY[k]) = (Rng.Chance(0.25), Rng.Chance(0.33) ? -1 : Rng.Between(2, wide - 4), Rng.Chance(0.33) ? -1 : Rng.Between(2, high - 4));
        for (int i = 0; i < rock.Length; i++)
        {
            if (IsEdge(i % W, i / W) || Content.Biomes[map[i]].Shape != "halls") continue;
            int x = i % W + sx, y = i / W + sy, k = y / high * columns + x / wide, inX = x % wide, inY = y % high;
            // -1 is a wall that has fallen completely.
            bool wallY = inY == 0 && doorX[k] >= 0 && (inX < doorX[k] || inX > doorX[k] + 2), wallX = inX == 0 && doorY[k] >= 0 && (inY < doorY[k] || inY > doorY[k] + 2);
            rock[i] = wallX || wallY || solid[k]; // a few rooms have been filled up, and ants like that
        }
    }

    private float GrowthAt(int tile, FloorDef f) => (float)((f.MossGrowth ?? Def.MossGrowth) * (KindAt(tile)?.MossGrowth ?? 1) * (BiomeAt(tile)?.MossGrowth ?? 1));

    /// <summary>An open tile where this species would feel at home, if the floor has one.</summary>
    private int RandomHome(int floor, SpeciesDef s)
    {
        int tile = RandomOpen(floor);
        // Hunters are not all put into one corner: they would only eat each other's dinner.
        if (Content.Biomes.Count > 0 && (s.Grazes || Rng.Chance(0.5))) for (int i = 0; i < 14 && !Content.Biomes[Biome[tile]].HomeOf[s.Index]; i++) tile = RandomOpen(floor);
        return tile;
    }

    /// <summary>Share of a floor that is home to a species.</summary>
    private double HomeShare(int floor, SpeciesDef s)
    {
        int size = W * FloorHeight, home = 0, all = 0;
        for (int i = floor * size; i < (floor + 1) * size; i += 5) if (!Rock[i]) { all++; if (Content.Biomes.Count > 0 && Content.Biomes[Biome[i]].HomeOf[s.Index]) home++; }
        return home / (double)Math.Max(1, all);
    }

    /// <summary>Worlds from before there were landscapes get them now, but keep their walls.</summary>
    private void FitBiomes(Content content)
    {
        if (Biome.Length != Rock.Length)
        {
            Biome = new int[Rock.Length];
            int size = W * FloorHeight;
            var all = Def.Floors.Concat(Def.DeeperFloors).ToList();
            for (int z = FirstDungeonFloor; z < Floors.Count; z++)
                if (all.Find(f => f.Name == Floors[z].Def.Name) is { } f) LayBiomes(f, z, new Rng(Seed + (ulong)z * 7919)).CopyTo(Biome, z * size);
            _biomeIds = content.Biomes.Select(b => b.Id).ToList();
            // In those worlds a floor could lie deep and still be thin. Now the depth decides.
            MeasureMana();
            var ordered = Enumerable.Range(FirstDungeonFloor, Floors.Count - FirstDungeonFloor).Select(DensityOf).Order().ToList();
            for (int z = FirstDungeonFloor; z < Floors.Count; z++) SetDensity(z, ordered[z - FirstDungeonFloor]);
            MeasureMana();
        }
        if (_biomeIds.Count == 0) _biomeIds = content.Biomes.Select(b => b.Id).ToList();
        // Spirits and elementals from before they were told apart.
        foreach (var c in Creatures.Concat(_newborn))
        {
            if (c.Species.Conceptual && c.Concept == null && content.Concepts.Count > 0) c.Concept = content.Concepts.Find(k => c.Attunement != null && k.Mana.Contains(c.Attunement.Id)) ?? content.Concepts[c.Id % content.Concepts.Count];
            if (c.Species.Planar && (c.Attunement == null || !Planes.Contains(c.Attunement.Id))) (c.Attunement, c.AttunementStrength) = (content.ManaKinds.Find(m => m.Id == Planes[c.Id % 4]), 1);
        }
        var ids = content.Biomes.Select(b => b.Id).ToList();
        if (_biomeIds.SequenceEqual(ids)) return;
        var to = _biomeIds.Select(id => Math.Max(0, ids.IndexOf(id))).ToArray();
        for (int i = 0; i < Biome.Length; i++) Biome[i] = Biome[i] < to.Length ? to[Biome[i]] : 0;
        foreach (var c in Creatures.Concat(_newborn)) { var old = c.LandDays; c.LandDays = new double[ids.Count]; for (int i = 0; i < old.Length && i < to.Length; i++) c.LandDays[to[i]] += old[i]; }
        _biomeIds = ids;
    }
}
