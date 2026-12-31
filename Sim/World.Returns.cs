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
        Record(News("back any", 2, Importance.Historic, Importance.Normal), $"The dungeon spends its mana and brings back the {lineage} on {FloorText(floor)}{(_told.GetValueOrDefault($"back {lineage}") > 1 ? ". It seems to like them" : "")}");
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

    /// <summary>From this share of a floor on a lineage has fewer young. A nest is always crowded, so those who build one may be more.</summary>
    private const double FairShare = 0.22, FairShareOfNests = 0.32;
    /// <summary>How many monsters feel comfortable on a floor of the usual size, and in a whole dungeon with floors of that size. Up to one and a half times as many can live there.</summary>
    private const double FloorSpace = 160, DungeonSpace = 1450;
    /// <summary>How many monsters a floor of this world has room for. The more floors, the quieter each of them.</summary>
    private double SpacePerFloor => Math.Min(FloorSpace * Room, DungeonSpace * Room / Math.Max(1, Floors.Count - FirstDungeonFloor));

    /// <summary>By floor and lineage: how many times as long they wait for their next young. 1 while there is room.</summary>
    private double[] _crowding = [];
    private double Crowding(SpeciesDef s, int floor) => floor * Content.Lineages.Count + s.LineageIndex is var i && i < _crowding.Length ? Math.Max(1, _crowding[i]) : 1;

    private void CountCrowds()
    {
        // In a single cave everybody sees everybody, and hunger does the counting.
        int kinds = Content.Lineages.Count;
        double[] now = new double[Floors.Count * kinds], all = new double[Floors.Count];
        if (Floors.Count - FirstDungeonFloor > 1)
        {
            foreach (var c in Creatures) if (c.Person == null) { now[FloorOf(c.Y) * kinds + c.Species.LineageIndex]++; all[FloorOf(c.Y)]++; }
            double space = SpacePerFloor;
            for (int i = 0; i < now.Length; i++)
            {
                if (now[i] == 0) continue;
                // On an almost empty floor nobody is too many.
                double here = all[i / kinds], share = now[i] / Math.Max(here, space * 0.35);
                bool nests = Content.Lineages[i % kinds].Members[0].Reproduction.Mode == "colony";
                double fair = share / (nests ? FairShareOfNests : FairShare), many = Math.Max(1, fair), full = Math.Max(1, here / space);
                // Where it is full, the rare ones may still have young. Otherwise the hunters would be the first to disappear.
                // Only when it is bursting everybody has to wait, except for the last few of a kind and for nests, which have a limit of their own.
                double bursting = nests || now[i] < 10 ? 1 : Math.Pow(Math.Max(1, full / 1.25), 6);
                now[i] = Math.Min(60, Math.Pow(many, 4) * Math.Pow(full, 4 * Math.Min(1, fair * fair)) * bursting);
            }
        }
        _crowding = now;
        var known = Creatures.Select(c => c.TotalLevel).OrderDescending().Take(30).ToList();
        _fame = known.Count == 30 ? known[^1] : 0;
    }
}
