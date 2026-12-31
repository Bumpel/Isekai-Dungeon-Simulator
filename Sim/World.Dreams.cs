namespace IsekaiSim;

/// <summary>A core that has more mana than wishes begins to dream, and the land follows. So no floor stays for ever what it was.</summary>
public sealed partial class World
{
    public int LandsDreamt { get; private set; }

    /// <summary>What each character dreams of: builder, warlike, nurturing, cunning, greedy.</summary>
    private static readonly string[][] Dreams =
    [
        ["ruins", "works", "crystal", "shelves", "hive"], ["ember", "bone", "storm", "sand", "frost"], ["moss", "jungle", "gardens", "water", "fungal"],
        ["void", "silk", "cloudsea", "shelves", "frost"], ["crystal", "hive", "sand", "gardens", "works"],
    ];

    private void DreamDay()
    {
        if (Core is not { } core || core.Mana < 2600 || Content.Biomes.Count == 0 || !Rng.Chance(0.05)) return;
        DreamLand(core);
    }

    /// <summary>Lets the core dream now, for gods and for tests. False if there was no room for a dream.</summary>
    public bool DreamLand() => Core != null && DreamLand(Core);

    private bool DreamLand(DungeonCore core)
    {
        int floor = RandomDungeonFloor(), size = W * FloorHeight;
        var here = BiomesOf(floor);
        var dreams = Dreams[(int)core.Temper].Select(id => Content.Biomes.Find(b => b.Id == id)).OfType<BiomeDef>().Where(b => b != here.FirstOrDefault()).ToList();
        if (dreams.Count == 0) return false;
        // Sometimes even a warlike core dreams of flowers.
        var land = Rng.Chance(0.15) ? Rng.Pick(Content.Biomes.Where(b => b.Id != "cave" && b != here.FirstOrDefault()).ToList()) : Rng.Pick(dreams);
        int middle = -1;
        for (int i = 0; i < 40 && middle < 0; i++) if (RandomOpen(floor) is var t && BiomeAt(t) != land) middle = t;
        if (middle < 0) return false;
        int mx = middle % W, my = middle / W;
        double radius = Rng.Range(10, 17), a = Rng.Range(0, 6.28), b = Rng.Range(0, 6.28);
        var was = BiomeAt(middle);
        var f = Floors[floor].Def;
        int changed = 0;
        for (int i = floor * size; i < (floor + 1) * size; i++)
        {
            double dx = i % W - mx, dy = (i / W - my) * 1.25, angle = Math.Atan2(dy, dx);
            // The edge of a dream is never round.
            if (Math.Sqrt(dx * dx + dy * dy) > radius * (1 + 0.22 * Math.Sin(angle * 3 + a) + 0.12 * Math.Sin(angle * 7 + b)) || PlaceAt(i) != null || Biome[i] == land.Number) continue;
            Biome[i] = land.Number;
            _growth[i] = GrowthAt(i, f);
            if (!Rock[i]) changed++;
        }
        if (changed < 40) return false;
        Spend(Math.Max(1400, core.Mana * 0.2));
        LandsDreamt++;
        Did("dreams");
        string before = was == null || was.Id == "cave" ? "bare rock" : was.Name.StartsWith("The ") ? was.Name : $"the {was.Name}";
        Record(News("dream", 4), Pun([
            $"The dungeon has dreamt. Where {FloorText(floor)} was {before} yesterday, it is {land.Name} this morning, and those who sleep there have not noticed yet",
            $"On {FloorText(floor)} a part of {before} has turned into {land.Name} in one night. The dungeon seems to have had a good dream, or a very bad one",
            $"{land.Name} on {FloorText(floor)}. Nobody has planted, poured or built it. It is simply what the dungeon was thinking of"]));
        foreach (var c in Creatures) if (c.Alive && c.Notable && c.Mind >= 8 && FloorOf(c.Y) == floor && Dist(c.X, c.Y, mx, my) < radius * 0.7) c.Log(TickCount, $"Fell asleep in {before} and woke up in {land.Name}");
        return true;
    }
}
