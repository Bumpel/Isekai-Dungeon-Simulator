namespace IsekaiSim;

/// <summary>What an adventurer has learned to be. Mirrors data/classes.</summary>
public sealed class ClassDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Which outfit is drawn. Default: "class_" and the id.</summary>
    public string Outfit { get; init; } = "";
    /// <summary>How many newcomers have this class. 0 for classes that are only reached by promotion.</summary>
    public double Weight { get; init; } = 1;
    /// <summary>Kinds of weapons and armour it uses.</summary>
    public List<string> Weapons { get; init; } = [];
    public List<string> Armors { get; init; } = [];
    public Dictionary<Stat, double> Effects { get; init; } = [];
    public List<string> Skills { get; init; } = [];
    public List<string> StartItems { get; init; } = [];
    /// <summary>"front", "back" or "healer". A party wants a mix.</summary>
    public string Role { get; init; } = "front";
    /// <summary>1 for beginners. Every advancement leads to a higher tier.</summary>
    public int Tier { get; init; } = 1;
    /// <summary>At this level the class is mastered, and the next one can be chosen.</summary>
    public int LevelCap { get; init; } = 15;
    public Rarity Rarity { get; init; }
    /// <summary>Classes that can advance to this one.</summary>
    public List<string> From { get; init; } = [];
    /// <summary>What someone must have done to be offered this class.</summary>
    public Dictionary<Deed, double> Deeds { get; init; } = [];
    public Dictionary<string, int> NeedsSkills { get; init; } = [];
    /// <summary>Kind of mana, or "any".</summary>
    public string Attuned { get; init; } = "";
    /// <summary>Kind of weapon in hand.</summary>
    public string Wields { get; init; } = "";
    /// <summary>Rank in the guild, 0 (F) to 6 (S).</summary>
    public int MinRank { get; init; }
    /// <summary>Classes this one can advance to. Filled by the loader.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<ClassDef> Options { get; } = [];
}

public enum Errand { None, Rest, Sell, Repair, Shop, Enchant, Guild }
public enum PartyState { Travelling, Hunting, Returning }

/// <summary>Everything that makes a creature a member of society.</summary>
public sealed class PersonInfo
{
    /// <summary>Craftsmen and officials of the town. Empty for adventurers.</summary>
    public string Job { get; internal set; } = "";
    public ClassDef? Class { get; internal set; }
    /// <summary>Mastered classes, oldest first. A part of what they taught stays.</summary>
    public List<ClassDef> Mastered { get; } = [];
    public double Gold { get; internal set; }
    /// <summary>0 is F, 6 is S.</summary>
    public int Rank { get; internal set; }
    public double Fame { get; internal set; }
    public string Motive { get; internal set; } = "";
    public Party? Party { get; internal set; }
    public Errand Errand { get; internal set; }
    /// <summary>Has been at the guild and waits for a party.</summary>
    public bool SignedUp { get; internal set; }
    public int Trips { get; internal set; }
    public int BadTrips { get; internal set; }
    public double Earned { get; internal set; }
    public int QuestsDone { get; internal set; }
    /// <summary>Loot to sell.</summary>
    public List<Item> Spares { get; } = [];
    public List<double> Cores { get; } = [];
    /// <summary>Came because of the dungeon's name, and leaves when there is nothing left to prove.</summary>
    public bool Famous { get; internal set; }
    /// <summary>Told the guild about a great deed that never happened.</summary>
    public bool Lie { get; internal set; }
    /// <summary>The quest it died on, and who was with it.</summary>
    internal Quest? Unfinished;
    internal List<int> Comrades { get; } = [];
    /// <summary>How many of the coins in the purse are only asleep.</summary>
    internal int CoinBeetles;
    /// <summary>How often this person has eaten which monster.</summary>
    public Dictionary<string, int> Meals { get; } = [];
    /// <summary>How many of the dead they have carried home.</summary>
    public int Carried { get; internal set; }
    internal long BusyUntil;
    internal int PostX = -1, PostY = -1;

    // ---- Life in town, see World.Townsfolk.cs ----
    /// <summary>Lives in Town.Folk instead of World.Creatures: a citizen, and no part of the dungeon's food chain.</summary>
    public bool Resident { get; internal set; }
    public Building? Home { get; internal set; }
    public Creature? Spouse { get; internal set; }
    public string Family { get; internal set; } = "";
    /// <summary>Where the day has led it, for example "inn". See JobDef.Day.</summary>
    public string Place { get; internal set; } = "";
    /// <summary>A child that runs after a hero.</summary>
    public Creature? Follows { get; internal set; }
    /// <summary>On the way out of the town, for good.</summary>
    public bool Leaves { get; internal set; }
    internal long FollowsUntil, StayUntil;
    /// <summary>The way leads to the anchor first, from where the spot can be seen.</summary>
    internal int Anchor = -1, Spot = -1;
    public string RankName => World.RankName(Rank);
}

public sealed class Party
{
    public required string Name { get; init; }
    public List<Creature> Members { get; } = [];
    public Creature Leader { get; internal set; } = null!;
    public PartyState State { get; internal set; }
    public int TargetFloor { get; internal set; }
    public Quest? Quest { get; internal set; }
    public long Started { get; init; }
    public long HuntUntil { get; internal set; }
    public int Lost { get; internal set; }
    public int Kills { get; internal set; }
    public int Deepest { get; internal set; }
    internal Dictionary<string, int> Seen { get; } = [];
}

public enum QuestKind { Hunt, Gather, Bounty, Explore, Conquest, Rescue, Recover }

public sealed class Quest
{
    public QuestKind Kind { get; init; }
    /// <summary>Lineage, material, or name of the wanted creature.</summary>
    public string Target { get; init; } = "";
    public string Text { get; init; } = "";
    public Creature? Wanted { get; internal set; }
    public int Needed { get; init; }
    public int Done { get; internal set; }
    public int Floor { get; init; }
    public int Rank { get; init; }
    public double Reward { get; init; }
    public Party? TakenBy { get; internal set; }
    public long Expires { get; init; }
    public bool Complete => Done >= Needed;
}

/// <summary>What the guild has learned about one kind of monster. Only survivors can report.</summary>
public sealed class Knowledge
{
    public int Killed { get; internal set; }
    public int Victims { get; internal set; }
    public int DeepestFloor { get; internal set; }
    public long FirstReport { get; init; }
}

public sealed class Town
{
    public string Name { get; init; } = "";
    public List<Building> Buildings { get; } = [];

    // ---- The place and its people, see World.TownPlan.cs, World.TownGrowth.cs and World.Townsfolk.cs ----
    /// <summary>Null in towns from saves that are older than the plan. Those stay as they are.</summary>
    public TownPlan? Plan { get; internal set; }
    /// <summary>Citizens who are neither adventurers nor one of the officials. They are not part of World.Creatures.</summary>
    public List<Creature> Folk { get; } = [];
    public List<TownAnimal> Animals { get; } = [];
    public List<TownThing> Things { get; } = [];
    public List<TownField> Fields { get; } = [];
    /// <summary>The stones in the graveyard, oldest first.</summary>
    public List<Grave> Graves { get; } = [];
    /// <summary>The dead whose stone is not set yet.</summary>
    internal List<Grave> Mourned { get; } = [];
    /// <summary>Young citizens who dream of the guild.</summary>
    internal List<Creature> Hopeful { get; } = [];
    /// <summary>Heroes who deserve to be remembered in public.</summary>
    internal List<Grave> Legends { get; } = [];
    public Gathering? Gathering { get; internal set; }
    /// <summary>0 hamlet, 1 village, 2 market town, 3 town, 4 city.</summary>
    public int Level { get; internal set; }
    public string LevelName => Level switch { 0 => "hamlet", 1 => "village", 2 => "market town", 3 => "town", _ => "city" };
    /// <summary>Prosperity over many weeks. People build houses and leave them because of this, not because of one bad day.</summary>
    public double Wealth { get; internal set; } = 0.6;
    /// <summary>How many homes the town could feed at the moment.</summary>
    public int HomesWanted { get; internal set; }
    public int Homes => Buildings.Count(b => b.Kind == "house" && b.State == BuildingState.Standing);
    /// <summary>0 nothing, 1 palisade, 2 city wall. While it is being built it is already that number.</summary>
    public int Wall { get; internal set; }
    /// <summary>Rises whenever something about the place has changed. For the display.</summary>
    public int Version { get; internal set; }
    internal long NextHouse, NextStatue, NextInnName;
    /// <summary>Who had a job last. The children come first when it is free.</summary>
    internal Dictionary<string, int> LastHolder { get; } = [];
    public double Gold { get; internal set; } = 300;
    /// <summary>How well the dungeon has fed the town lately. Around 1 is normal.</summary>
    public double Prosperity { get; internal set; } = 1;
    public Dictionary<string, int> Stock { get; } = [];
    public List<Item> Shop { get; } = [];
    /// <summary>Above 0: too much of it on the market. Below 0: it is missed.</summary>
    public Dictionary<string, double> Glut { get; } = [];
    public List<Quest> Quests { get; } = [];
    public List<Party> Parties { get; } = [];
    public Dictionary<string, Knowledge> Known { get; } = [];
    /// <summary>Lineages that may not be hunted for now, and until when.</summary>
    public Dictionary<string, long> Protected { get; } = [];
    /// <summary>Recent losses per floor. The guild sends only the strong where many have died.</summary>
    public Dictionary<int, double> Danger { get; } = [];
    public double SmithXp { get; internal set; }
    public int SmithLevel => Math.Min(20, 2 + (int)Math.Sqrt(SmithXp / 12));
    /// <summary>1 to 5. A runesmith writes enchantments into much of what it makes.</summary>
    public int SmithTier => SmithLevel >= 18 ? 5 : SmithLevel >= 13 ? 4 : SmithLevel >= 9 ? 3 : SmithLevel >= 5 ? 2 : 1;
    public string SmithTitle => SmithTier switch { 1 => "Apprentice Smith", 2 => "Journeyman Smith", 3 => "Master Smith", 4 => "Grandmaster Smith", _ => "Runesmith" };
    internal int SmithTierSeen = 1;
    public int Arrived { get; internal set; }
    public int Left { get; internal set; }
    public int Fallen { get; internal set; }
    public int Retired { get; internal set; }
    public int QuestsDone { get; internal set; }
    public int TripsHome { get; internal set; }
    public double Traded { get; internal set; }
    /// <summary>One entry per day: adventurers, and gold earned that day.</summary>
    public List<int[]> Days { get; } = [];
    /// <summary>How far the dungeon's bad name has spread. Rises with every death and every terrible monster, and brings stronger people.</summary>
    public double Renown { get; internal set; }
    /// <summary>0 local, 1 the region, 2 the kingdom, 3 the continent, 4 the whole world.</summary>
    public int RenownLevel => Renown >= 160 ? 4 : Renown >= 90 ? 3 : Renown >= 45 ? 2 : Renown >= 18 ? 1 : 0;
    internal int CoinBeetles;
    internal long CoinsHatch;
    /// <summary>The famous dish of the inn, or null.</summary>
    public Dish? Dish { get; internal set; }
    /// <summary>Skills in the pawnshop.</summary>
    public List<Pawned> Pawns { get; } = [];
    /// <summary>What people say about single monsters.</summary>
    public List<Rumour> Rumours { get; } = [];
    /// <summary>The newspaper, newest page first.</summary>
    public List<NewsPage> Papers { get; } = [];
    internal List<(long Tick, string Name, string What, int Floor, string By)> Obituaries { get; } = [];
    internal int RenownSeen;
    internal long NextHeroes;
    internal double TradedToday;
    internal double LastTripProfit = 20;
    public int DeepestKnown { get; internal set; } = 1;
    public double PriceFactor(string material) => Math.Clamp(1.25 - Glut.GetValueOrDefault(material), 0.25, 2.2);
}
