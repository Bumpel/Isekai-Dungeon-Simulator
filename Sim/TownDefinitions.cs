namespace IsekaiSim;

/// <summary>What somebody in town does all day. Mirrors data/jobs.</summary>
public sealed class JobDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>Which outfit is drawn. Default: "job_" and the id.</summary>
    public string Outfit { get; init; } = "";
    /// <summary>Where "work" is: "fields", "stall", "site", "gate", "building" for the building that names this job, or any other place.</summary>
    public string Works { get; init; } = "stroll";
    /// <summary>How many the town wants: this many, one more for every so many homes, and not before the town has this size.</summary>
    public double Wanted { get; init; }
    public double PerHomes { get; init; }
    public int FromLevel { get; init; }
    /// <summary>
    /// The day by hour: "8": "work". Everyone stays with the last entry until the next one. Places: home, work, inn, guild,
    /// square, well, temple, graveyard, yard, gate, board, water, stroll, patrol, play.
    /// </summary>
    public Dictionary<string, string> Day { get; init; } = [];

    /// <summary>The place for every hour of the day, made from Day.</summary>
    internal string[] Hours = [];
}

/// <summary>A kind of building. Mirrors data/buildings.</summary>
public sealed class BuildingDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>The job of those who work inside.</summary>
    public string Job { get; init; } = "";
    /// <summary>Size of the town from which on it is built: 0 hamlet, 1 village, 2 market town, 3 town, 4 city.</summary>
    public int FromLevel { get; init; }
    public string Sign { get; init; } = "";
    /// <summary>Width and depth for each size of the town. The last one counts for all further sizes.</summary>
    public List<List<int>> Sizes { get; init; } = [[5, 4]];
    /// <summary>What it may be called, for example the names of an inn.</summary>
    public List<string> Names { get; init; } = [];
    /// <summary>The feasts it holds, by id. See World.Feasts.cs.</summary>
    public Dictionary<string, FeastDef> Feasts { get; init; } = [];

    // ---- For buildings that rise with their people, see World.Halls.cs ----
    public List<string> Classes { get; init; } = [];
    public string Trade { get; init; } = "";
    public List<HallStage> Stages { get; init; } = [];
    /// <summary>Only there while somebody of its classes is.</summary>
    public bool Vanishes { get; init; }
    /// <summary>"spells", "brews", "drill", "hunt", "market", "songs", "stillness", "beasts" or "blessing".</summary>
    public string Gives { get; init; } = "";
    public List<string> Teaches { get; init; } = [];
    public string Color { get; init; } = "#d8cfc0";
    /// <summary>A house of a larger town: built from FromLevel on, on any free plot.</summary>
    public bool City { get; init; }
    /// <summary>The house it was built against. See World.RivalHouses.cs.</summary>
    public string RivalOf { get; init; } = "";

    public (int W, int H) SizeAt(int level) { var s = Sizes[Math.Clamp(level, 0, Sizes.Count - 1)]; return (s[0], s[1]); }
}

public enum BuildingState { Standing, Site, Empty, Ruin }
/// <summary>What the carpenters are doing to a building.</summary>
public enum BuildingWork { None, Build, Enlarge, Renew, Repair, Rise, Storey }

public sealed class Building
{
    /// <summary>"house", or an id from data/buildings such as "guild", "smithy" or "inn".</summary>
    public required string Kind { get; init; }
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public int W { get; internal set; }
    public int H { get; internal set; }
    public int DoorX { get; internal set; }
    public int DoorY { get; internal set; }

    public string Name { get; internal set; } = "";
    /// <summary>For homes: the name of the family that lives there, or lived there last.</summary>
    public string Family { get; internal set; } = "";
    public BuildingState State { get; internal set; }
    public BuildingWork Work { get; internal set; }
    /// <summary>How far the work has come, 0 to 1.</summary>
    public double Progress { get; internal set; }
    /// <summary>0 timber and thatch, 1 plaster and shingles, 2 stone and tiles, 3 fine stone and slate.</summary>
    public int Style { get; internal set; }
    /// <summary>One of the first houses. It is kept as it was.</summary>
    public bool Heritage { get; internal set; }
    public long Built { get; internal set; }
    /// <summary>When it stopped being lived in, or fell to ruin.</summary>
    public long Changed { get; internal set; }
    /// <summary>It is on fire until this tick.</summary>
    public long BurnsUntil { get; internal set; }
    /// <summary>For ruins: fire, not time, has done this.</summary>
    public bool Burnt { get; internal set; }
    public List<(long Tick, string Text)> Story { get; } = [];
    internal int Lot = -1;
    /// <summary>How far it has risen, 0 for how it began. See BuildingDef.Stages.</summary>
    public int Stage { get; internal set; }
    /// <summary>Extra floors of a home. Every one of them has room for another family.</summary>
    internal int MoreFloors;
    public int Storeys => Math.Max(1, 1 + MoreFloors);
    /// <summary>For whom it was built or has been rebuilt.</summary>
    public string Patron { get; internal set; } = "";
    public int PatronId { get; internal set; }
    public bool Usable => State != BuildingState.Site && !(State == BuildingState.Ruin && Kind == "house");
    public bool Inside(int x, int y) => x > X && x < X + W - 1 && y > Y && y < Y + H - 1;
    public bool Covers(int x, int y) => x >= X && x < X + W && y >= Y && y < Y + H;
}

public readonly record struct Area(int X, int Y, int W, int H)
{
    public bool Has(int x, int y) => x >= X && x < X + W && y >= Y && y < Y + H;
    public bool Touches(Area o, int gap = 0) => X < o.X + o.W + gap && o.X < X + W + gap && Y < o.Y + o.H + gap && o.Y < Y + H + gap;
    public int MiddleX => X + W / 2;
    public int MiddleY => Y + H / 2;
}

/// <summary>A place where a building may stand one day. The door is in its lowest row, towards the street.</summary>
public sealed class Lot
{
    public string Kind { get; init; } = "house";
    public Area Area { get; init; }
    public int DoorX { get; init; }
    public int DoorY => Area.Y + Area.H - 1;
    /// <summary>The town fills the lots with the lowest numbers first.</summary>
    public int Order { get; internal set; }
    internal bool Taken;
}

/// <summary>Everything the town could become. Made once from the seed, and filled over the years.</summary>
public sealed class TownPlan
{
    public int GateX { get; internal set; }
    public int GateY { get; internal set; }
    /// <summary>Where the road leads out into the world.</summary>
    public int EntryX { get; internal set; }
    public int EntryY { get; internal set; }
    public Area Square { get; internal set; }
    public Area Yard { get; internal set; }
    public Area Graveyard { get; internal set; }
    /// <summary>The fenced place around the stairs.</summary>
    public Area Mouth { get; internal set; }
    public List<Lot> Lots { get; } = [];
    /// <summary>All tiles that are or may become a street, the nearest to the square first.</summary>
    internal List<int> Streets { get; } = [];
    /// <summary>The road from the forest to the stairs. It is there from the first day and never disappears.</summary>
    internal List<int> Road { get; } = [];
    internal List<int> Water { get; } = [];
    internal List<Area> Fields { get; } = [];
    internal List<int> InnerWall { get; } = [];
    internal List<int> OuterWall { get; } = [];
    public List<int> Towers { get; } = [];
}

public sealed class TownField
{
    public Area Area { get; init; }
    /// <summary>What grows there. Only looks.</summary>
    public int Crop { get; init; }
}

/// <summary>A thing that stands somewhere in town: a well, a lantern, a market stall.</summary>
public sealed class TownThing
{
    public required string Kind { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    /// <summary>How many tiles it blocks, starting at X. 0 if one can walk over it.</summary>
    public int Wide { get; init; }
    public string Text { get; internal set; } = "";
    public long Since { get; init; }
    internal int[] Under = [];
    /// <summary>What the ground below it is.</summary>
    public int Ground => Under.Length > 0 ? Under[0] : World.Ground.Grass;
}

public sealed class Grave
{
    public string Name { get; init; } = "";
    /// <summary>For example "human knight of rank C, fell on floor 4".</summary>
    public string Text { get; init; } = "";
    public long Tick { get; init; }
    /// <summary>Somebody from the guild who has fallen, not a citizen who died in bed.</summary>
    public bool Fallen { get; init; }
    public bool Great { get; init; }
    /// <summary>Id of the one who lies here. 0 in towns from older saves.</summary>
    internal int Who { get; init; }
    public int X { get; internal set; } = -1;
    public int Y { get; internal set; } = -1;
}

/// <summary>Chickens, dogs and cats. They belong to the street and not to the food chain.</summary>
public sealed class TownAnimal
{
    /// <summary>"chicken", "dog" or "cat".</summary>
    public required string Kind { get; init; }
    public string Name { get; init; } = "";
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public int PrevX { get; internal set; }
    public int PrevY { get; internal set; }
    public long LastMoveTick { get; internal set; }
    public Building? Home { get; internal set; }
    internal int GoalX, GoalY;
    internal long RestsUntil;
}

/// <summary>Something that makes people come together.</summary>
public sealed class Gathering
{
    public string Place { get; init; } = "";
    public string Reason { get; init; } = "";
    public long From { get; init; }
    public long Until { get; init; }
}
