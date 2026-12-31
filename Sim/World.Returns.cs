namespace IsekaiSim;

/// <summary>
/// How a dungeon brings back what has died out. A handful of animals in one place would only be a meal, so it chooses a
/// quiet floor, brings several groups, hides them until they have young, and learns from every attempt that failed.
/// </summary>
public sealed partial class World
{
    /// <summary>How often each lineage had to be brought back.</summary>
    public Dictionary<string, int> Returns { get; } = [];
    private readonly Dictionary<string, long> _returnedAt = [];

    /// <summary>After every failure the dungeon thinks a little longer before it tries again.</summary>
    private bool ReadyToReturn(string lineage) =>
        !_returnedAt.TryGetValue(lineage, out long last) || TickCount - last >= Math.Min(40, 8 * Returns.GetValueOrDefault(lineage)) * (long)Def.TicksPerDay;

    private void Restore(string lineage, SpeciesDef s)
    {
        int before = Returns.GetValueOrDefault(lineage);
        Returns[lineage] = before + 1;
        _returnedAt[lineage] = TickCount;
        var queen = Content.Species.Find(o => o.Lineage == lineage && o.Colony != null && o.Tier == 0);
        var places = QuietFloors(queen ?? s, lineage);
        int floor = places[0];
        if (queen != null) FoundFirstColony(Shelter(Spawn(queen, RandomHome(floor, queen), special: before > 0, female: true)));
        else
        {
            int groups = Math.Min(places.Count, 2 + Math.Min(before, 2)), each = s.Reproduction.Mode == "split" ? 5 : 6 + Math.Min(before, 4);
            for (int g = 0; g < groups; g++)
            {
                int place = RandomHome(places[g], s), level = Floors[places[g]].Def.MonsterLevel / 2 + 2 * before;
                for (int i = 0; i < each; i++)
                {
                    var c = Shelter(Spawn(s, place, special: i == 0, female: i % 2 == 0));
                    c.Level = Math.Min(c.LevelCap, Rng.Between(1, Math.Max(1, level)));
                    c.Refresh();
                    c.Hp = c.MaxHp;
                    c.Energy = c.MaxEnergy;
                }
            }
        }
        Record(News($"back {lineage}", 1, Importance.Historic), $"The dungeon spends its mana and brings back the {lineage} on {FloorText(floor)}");
    }

    /// <summary>Hides a newcomer until its first young are grown. Its children are hidden with it.</summary>
    private Creature Shelter(Creature c)
    {
        var r = c.Species.Reproduction;
        double days = Math.Clamp(c.Species.MaturityDays + r.GestationDays * 2 + r.CooldownDays, 25, 60);
        c.ShelterUntil = TickCount + (long)(days * Def.TicksPerDay);
        return c;
    }

    /// <summary>Floors in the order in which a lineage would like to live there: used to them, much food, few who would eat it.</summary>
    private List<int> QuietFloors(SpeciesDef s, string lineage)
    {
        var score = new double[Floors.Count];
        foreach (var c in Creatures)
        {
            int z = FloorOf(c.Y);
            if (c.Species.PreyValue[s.Index] > 0) score[z] -= (c.Person != null ? 3 : 1) * c.Species.PreyValue[s.Index] * (1 + c.TotalLevel * 0.1);
            score[z] += Math.Min(0.3, s.PreyValue[c.Species.Index] * 0.15);
        }
        int size = W * FloorHeight;
        for (int z = FirstDungeonFloor; z < Floors.Count; z++)
        {
            double moss = 0;
            for (int i = z * size; i < (z + 1) * size; i += 7) moss += Moss[i];
            score[z] += moss * 7 / size * 60 * s.Diet.Moss;
            score[z] += 10 * HomeShare(z, s);
            if (Floors[z].Def.StartCounts.Keys.Any(k => Content.Species.Exists(o => o.Id == k && o.Lineage == lineage))) score[z] += 8;
        }
        return Enumerable.Range(FirstDungeonFloor, Floors.Count - FirstDungeonFloor).OrderByDescending(z => score[z]).ThenBy(z => z).ToList();
    }

    // ---- Too many of one kind ----

    /// <summary>By lineage: 0 while there is room, up to 1 when a lineage is twice as many as the dungeon has room for.</summary>
    private double[] _crowding = [];
    private double Crowding(SpeciesDef s) => s.LineageIndex < _crowding.Length ? _crowding[s.LineageIndex] : 0;

    private void CountCrowds()
    {
        // In a single cave everybody sees everybody, and hunger does the counting.
        int floors = Floors.Count - FirstDungeonFloor;
        double[] now = new double[Content.Lineages.Count];
        if (floors > 1)
        {
            double limit = 95 * Room * floors;
            foreach (var (_, members) in Content.Lineages)
                now[members[0].LineageIndex] = Math.Clamp(members.Sum(m => Population[m.Index]) / limit - 1, 0, 1);
        }
        _crowding = now;
        var known = Creatures.Select(c => c.TotalLevel).OrderDescending().Take(30).ToList();
        _fame = known.Count == 30 ? known[^1] : 0;
    }
}
