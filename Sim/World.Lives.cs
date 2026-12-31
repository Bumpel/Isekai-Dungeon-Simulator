namespace IsekaiSim;

/// <summary>What the town knows about one of its people, beside what stands in their life log.</summary>
internal sealed class LifeNotes
{
    public int Friend;
    public string FriendName = "";
    public long FriendSince;
    /// <summary>They have not talked since then. 0 if all is well.</summary>
    public long QuarrelSince;
    /// <summary>When the last quarrel ended. For a while they are careful.</summary>
    public long PeaceSince;
    public int Love;
    public string LoveName = "";
    public long WedOn;
    /// <summary>The adventurer this one ran after as a child.</summary>
    public int Hero;
    public string HeroName = "";
    public long HeroSince;
    public int Runs;
    /// <summary>Wants to join the guild one day, and has told everybody.</summary>
    public bool Dreams;
    /// <summary>Somebody from the guild they have come to know at the inn or on the square.</summary>
    public int Guest;
    public string GuestName = "";
    public int GuestsLost;
    /// <summary>Goes to the stairs every evening, because somebody has not come up.</summary>
    public string WaitsFor = "";
    public long WaitsUntil;
    /// <summary>What everybody in town knows about them, for example "the best baker in three floors".</summary>
    public string Known = "";
    /// <summary>Has been here since the first day.</summary>
    public bool First;
    public string JobSeen = "";
    public long JobSince;
    public int TripsSeen, RankSeen, Storms, Dishes;
    public long LastEntry;
    /// <summary>Small stories that have been told about them already.</summary>
    public HashSet<int> Told = [];
    /// <summary>When the small ones happened. If a life becomes too long to write down, these are forgotten first.</summary>
    public List<long> Small = [];
}

/// <summary>Something that happened in town and that the paper may want to print.</summary>
internal sealed class TownEvent
{
    public long Tick;
    public string Kind = "", A = "", B = "", C = "";
}

/// <summary>
/// The lives of the citizens. Everything written here has happened: who sat beside whom, who ran after which hero, and who did not come
/// up again. It only listens to the simulation, with dice of its own, so that a sentence never changes the world.
/// </summary>
public sealed partial class World
{
    private readonly Dictionary<int, LifeNotes> _lives = [];
    /// <summary>Sentences that were used not long ago.</summary>
    private readonly List<int> _saidLately = [];
    private readonly List<TownEvent> _events = [];
    private bool _storm;
    private int _stormDead;
    private long _nextKnown;
    /// <summary>A building that has just been finished, and until when people talk about it.</summary>
    private string _newPlace = "";
    private long _newPlaceUntil;

    private LifeNotes NotesOf(Creature c)
    {
        if (!_lives.TryGetValue(c.Id, out var n)) _lives[c.Id] = n = new LifeNotes { LastEntry = c.LifeLog.Count > 0 ? c.LifeLog[^1].Tick : TickCount };
        return n;
    }

    /// <summary>What everybody in town knows about somebody, or nothing.</summary>
    public string KnownAs(Creature c) => _lives.TryGetValue(c.Id, out var n) ? n.Known : "";

    /// <summary>Dice for words. The same world always throws the same.</summary>
    private Rng DiceFor(int id, int salt) => new((Seed + 11) * 6364136223846793005UL ^ (ulong)TickCount * 1442695040888963407UL ^ (ulong)(uint)id * 0xD6E8FEB86659FD93UL ^ (ulong)(uint)salt * 0xA0761D6478BD642FUL);

    /// <summary>A number for a text that is the same on every computer.</summary>
    internal static int Mark(string text)
    {
        uint h = 2166136261;
        foreach (char k in text) h = (h ^ k) * 16777619;
        return (int)h;
    }

    /// <summary>One of several ways to say it, and not one that was heard lately, least of all in the same life.</summary>
    private string Say(Rng dice, string[] ways, HashSet<int> told)
    {
        var fresh = ways.Where(w => !_saidLately.Contains(Mark(w)) && !told.Contains(Mark(w))).ToList();
        if (fresh.Count == 0) fresh = ways.Where(w => !told.Contains(Mark(w))).ToList();
        string way = fresh.Count > 0 ? dice.Pick(fresh) : ways.MinBy(w => _saidLately.LastIndexOf(Mark(w)))!;
        _saidLately.Add(Mark(way));
        told.Add(Mark(way));
        if (_saidLately.Count > 260) _saidLately.RemoveAt(0);
        return way;
    }

    private void Live(Creature c, string[] ways, params object[] about)
    {
        var n = NotesOf(c);
        c.Log(TickCount, string.Format(Say(DiceFor(c.Id, Mark(ways[0])), ways, n.Told), about).Capital());
        n.LastEntry = TickCount;
    }

    /// <summary>For the chronicle only, because the life log says it in other words.</summary>
    private void Tell(Importance importance, string text, Creature about)
    {
        Record(importance, text);
        Chronicle[^1] = Chronicle[^1] with { CreatureId = about.Id };
    }

    private void Happened(string kind, string a, string b = "", string c = "")
    {
        _events.Add(new TownEvent { Tick = TickCount, Kind = kind, A = a, B = b, C = c });
        if (_events.Count > 60) _events.RemoveAt(0);
    }

    private static string First(string name) => name.Split(' ')[0];
    private static string First(Creature c) => First(c.Name);
    private int YearsOld(Creature c) => (int)((TickCount - c.BirthTick) / Def.TicksPerDay / Def.DaysPerYear);
    private double DaysSince(long tick) => (TickCount - tick) / (double)Def.TicksPerDay;
    private int YearsSince(long tick) => (int)(DaysSince(tick) / Def.DaysPerYear);
    private static string Years(int n) => n == 1 ? "one year" : n < Numbers.Length ? $"{Numbers[n]} years" : $"{n} years";
    private static readonly string[] Numbers = ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];
    private static string Number(int n) => n >= 0 && n < Numbers.Length ? Numbers[n] : $"{n}";
    private int ClockHour => (int)(TickCount % Def.TicksPerDay * 24 / Def.TicksPerDay + MorningHour) % 24;

    /// <summary>All who live here for good: citizens and officials.</summary>
    private List<Creature> Townspeople(Town t) => t.Folk.Where(c => c.Alive && !c.Person!.Leaves && InTown(c)).Concat(Creatures.Where(c => c.Alive && c.Person is { Job: not "" } && InTown(c))).ToList();

    /// <summary>Where a house stands, as people would say it.</summary>
    private string Beside(Town t, Building b)
    {
        var near = t.Buildings.Where(o => o != b && o.Kind != "house" && o.Usable && Dist(o.DoorX, o.DoorY, b.DoorX, b.DoorY) < 16).MinBy(o => Dist(o.DoorX, o.DoorY, b.DoorX, b.DoorY));
        return near == null ? b.DoorY < t.Plan!.Square.Y ? "at the upper end of the town" : "at the lower end of the town" : $"beside the {(near.Kind == "inn" ? "inn" : DefOf(near)?.Name.ToLowerInvariant() ?? near.Kind)}";
    }

    // ---- Every evening ----

    /// <summary>Called every hour.</summary>
    private void LifeHour(Town t)
    {
        StormHour(t);
        FeastHour(t);
        if (ClockHour == 19) Evening(t);
    }

    private void Evening(Town t)
    {
        var people = Townspeople(t);
        var guild = Creatures.Where(c => c.Alive && c.Person is { Job: "", Party: null } && InTown(c)).ToList();
        foreach (var c in people)
        {
            var (n, p, dice) = (NotesOf(c), c.Person!, DiceFor(c.Id, 1));
            if (n.JobSeen != p.Job) (n.JobSeen, n.JobSince) = (p.Job, TickCount);
            Missing(c, n);
            if (n.WaitsFor != "" && TickCount > n.WaitsUntil)
            {
                Live(c, ["Did not go to the stairs today. Noticed it only at night", "Has stopped waiting at the stairs. The guards still leave the place on the wall free", "Went to the stairs one last time and told {0} about the weather"], First(n.WaitsFor));
                n.WaitsFor = "";
                if (n.Known == "who waits at the stairs") n.Known = "";
            }
            if (YearsOld(c) < 4) continue; // too small for stories of their own
            if (n.Friend == 0) { if (dice.Chance(0.05)) SeekFriend(c, n, people, dice); }
            else if (n.QuarrelSince == 0) { if (c.Id < n.Friend && DaysSince(n.FriendSince) > 25 && (n.PeaceSince == 0 || DaysSince(n.PeaceSince) > 90) && dice.Chance(0.006)) Quarrel(t, c, n, dice); }
            else if (c.Id < n.Friend && DaysSince(n.QuarrelSince) > 7 && dice.Chance(0.05)) MakeUp(c, n, "");
            if (c.Adult && n.Guest == 0 && guild.Count > 0 && dice.Chance(Free(c) ? 0.05 : 0.011)) MeetGuest(c, n, guild, dice);
            if (dice.Chance(n.Guest != 0 ? 0.05 : 0.015)) FallForFriend(c, n, p);
            if (DaysSince(n.LastEntry) > 10 && dice.Chance(0.16)) SmallStory(t, c, n, dice);
            Shorten(c, n);
        }
        foreach (var c in Creatures) if (c.Alive && c.Person is { Job: "" } && c.MotherId >= 0 && _lives.TryGetValue(c.Id, out var n)) FollowHero(t, c, n);
        if (_newPlace != "") Visitors(t, people);
        BecomeKnown(t, people);
        if (TickCount / Def.TicksPerDay % 10 == 0) foreach (int id in _lives.Keys.ToList()) if (FindCreature(id) == null) _lives.Remove(id);
    }

    /// <summary>Only so much fits into a life log. The small things are forgotten first, and never the wedding.</summary>
    private static void Shorten(Creature c, LifeNotes n)
    {
        while (c.LifeLog.Count > 54 && n.Small.Count > 0)
        {
            long tick = n.Small[0];
            n.Small.RemoveAt(0);
            int at = c.LifeLog.FindIndex(e => e.Tick == tick);
            if (at > 0) c.LifeLog.RemoveAt(at);
        }
    }

    // ---- Friends ----

    /// <summary>Friends, sweethearts and guests who are not here any more. The dead have been mourned already, so these have moved away.</summary>
    private void Missing(Creature c, LifeNotes n)
    {
        if (n.Friend != 0 && FindCreature(n.Friend) == null)
        {
            if (n.FriendName != "") Live(c, ["{0} has moved away. They promised to write, both of them", "{0} has left the town. The other half of the bench is free now", "{0} is gone, with everything on one cart. A borrowed pot was on it too"], n.FriendName);
            (n.Friend, n.FriendName, n.QuarrelSince) = (0, "", 0);
        }
        if (n.Love != 0 && FindCreature(n.Love) == null)
        {
            Live(c, ["{0} has left. There was a letter, and it was short", "Was going to marry {0}, who has moved away with the family"], n.LoveName);
            (n.Love, n.LoveName) = (0, "");
        }
        if (n.Guest != 0 && FindCreature(n.Guest) == null)
        {
            if (Creatures.Count > 0 && DiceFor(c.Id, 5).Chance(0.5)) Live(c, ["{0} has moved on to another dungeon. Left on two feet, which is more than most", "{0} came by to say goodbye. That does not happen often with guests"], n.GuestName);
            (n.Guest, n.GuestName) = (0, "");
        }
    }

    private void SeekFriend(Creature c, LifeNotes n, List<Creature> people, Rng dice)
    {
        string place = c.Person!.Place;
        if (place is "" or "home" or "road") return;
        var near = people.Where(o => o != c && o.Adult == c.Adult && o.Person!.Place == place && Dist(o, c) <= 9 && o.Person.Spouse != c && Relation(c, o) == "" && o.Person.Family != c.Person.Family && YearsOld(o) >= 4 && NotesOf(o) is { Friend: 0 } m && m.Love != c.Id).ToList();
        if (near.Count == 0) return;
        var o = dice.Pick(near);
        var m = NotesOf(o);
        (n.Friend, n.FriendName, n.FriendSince, m.Friend, m.FriendName, m.FriendSince) = (o.Id, o.Name, TickCount, c.Id, c.Name, TickCount);
        string[] ways = !c.Adult
            ? ["Has a best friend now: {0}. It was decided by spitting into the well", "{0} knows a place behind the graveyard wall. Now they both know it", "Got lost in the forest with {0}. They have agreed that it was on purpose", "Lost a tooth and found a friend, {0}, who had seen where it landed", "{0} and {1} are the same person this week. They have told everybody"]
            : place == "inn"
            ? ["Sat down at the wrong table at the inn, beside {0}, and has not changed it since", "Lost at dice against {0} the whole evening. Is going again tomorrow", "Found out at the inn that {0} cannot stand the soup either"]
            : c.Person.Job == "elder" && o.Person!.Job == "elder"
            ? ["Shares the bench on the square with {0} now. They watch who comes by, and who does not", "{0} remembers the same winter. That is enough to talk about for years"]
            : ["Helped {0} carry a cupboard. It did not fit through the door, and they are friends now", "Talked with {0} on the square until the lamps were lit", "{0} brought back a ladder that was lent to somebody else. They have been friends since then", "Has made friends with {0}. It began with the weather and went on from there", "{0} laughed at the right moment. That does not happen every day", "Shared a bench and an apple with {0}", "{0} knows a shorter way to the well. It is longer, but they walk it together now", "Lent {0} an umbrella that did not open. They stood under it all the same", "Has begun to wave to {0} across the street. After a week one of them crossed it", "Was mistaken for somebody else by {0}, and did not say so until evening. It was a nice evening", "Traded a jar of plums with {0} for a jar of plums"];
        Live(c, ways, First(o), First(c));
        Live(o, ways, First(c), First(o));
    }

    private void Quarrel(Town t, Creature c, LifeNotes n, Rng dice)
    {
        if (FindCreature(n.Friend) is not { } o || _lives.GetValueOrDefault(o.Id) is not { } m) return;
        n.QuarrelSince = m.QuarrelSince = TickCount;
        // They fall out over things that are really there.
        var over = new List<string> { "a ladder", "who said it first", "a borrowed pot that came back without its lid", "whose turn it was" };
        if (c.Adult) over.AddRange(["the height of a fence", "a joke that one of them did not find funny", "eleven coins"]);
        if (t.Animals.Find(a => a.Kind == "dog" && (a.Home == c.Person!.Home || a.Home == o.Person!.Home)) is { } dog) over.AddRange([$"the dog {dog.Name}, who has eaten something", $"the dog {dog.Name}, who likes them both"]);
        if (t.Animals.Exists(a => a.Kind == "chicken" && (a.Home == c.Person!.Home || a.Home == o.Person!.Home))) over.Add("a chicken, and in whose garden it had been");
        if (t.Dish is { } dish) over.Add($"what is really in \"{dish.Name}\"");
        if (t.Things.Exists(x => x.Kind == "statue_hero")) over.Add("the nose of the statue");
        if (c.Person!.Job == o.Person!.Job && c.Adult && c.Person.Job is not ("villager" or "elder")) over.AddRange([$"how {A(c.Person.Job.Replace('_', ' '))} should do the work", "a customer"]);
        string what = over[dice.Next(over.Count)];
        Live(c, ["Has fallen out with {0} over {1}", "Does not greet {0} any more. It was about {1}", "Had words with {0} about {1}. They were short ones"], First(o), what);
        Live(o, ["Has fallen out with {0} over {1}", "Is not speaking to {0}, because of {1}", "Will not be the first to say sorry to {0}. It was about {1}"], First(c), what);
        Happened("quarrel", c.Name, o.Name, what);
    }

    private void MakeUp(Creature c, LifeNotes n, string feast)
    {
        if (FindCreature(n.Friend) is not { } o || _lives.GetValueOrDefault(o.Id) is not { } m) { n.QuarrelSince = 0; return; }
        double days = DaysSince(n.QuarrelSince);
        n.QuarrelSince = m.QuarrelSince = 0;
        n.PeaceSince = m.PeaceSince = TickCount;
        string[] ways = feast != ""
            ? ["Ended up beside {0} {1}. It would have been harder to stay angry", "Made up with {0} {1}. Neither of them could say how it had begun", "Sat down on the last free seat {1}. It was the one beside {0}, and nobody got up"]
            : days > 30 ? ["Knocked at the door of {0}, after all this time. The soup was already on the table", "{0} said good morning. That was all, and it was enough"]
            : ["Has made up with {0}. Neither of them has said sorry. Both have brought cake", "Talks to {0} again. They have agreed that the other one was right", "Has written {0} a letter, and met {0} on the way to deliver it, with a letter", "Has laughed at something, looked round for {0}, and gone over there", "{0} waved from across the street. Waved back, before thinking about it"];
        Live(c, ways, First(o), feast);
        Live(o, ways, First(c), feast);
        Happened("peace", c.Name, o.Name, feast);
    }

    private void MeetGuest(Creature c, LifeNotes n, List<Creature> guild, Rng dice)
    {
        if (c.Person!.Place is "" or "home" || n.GuestsLost >= 3) return; // some have stopped asking for names
        if (guild.Where(o => Dist(o, c) <= 7 && o.Person!.Trips >= 3 && o.Mask == null && o.MotherId != c.Id && o.FatherId != c.Id && o.Person.Spouse != c && !_lives.Values.Any(l => l.Guest == o.Id)).ToList() is not { Count: > 0 } near) return;
        var o = dice.Pick(near);
        (n.Guest, n.GuestName) = (o.Id, o.Name);
        string kind = o.Person!.Class?.Name.ToLowerInvariant() ?? "adventurer";
        if (c.Person.Job == "innkeeper") Live(c, ["Knows by now what {0} drinks, and what {0} says after the third one", "{0} has a table of their own at the inn now. It is the one with a view of the door", "Has started to put a candle in the window when {0} is down there"], First(o));
        else Live(c, c.Person.Place == "inn"
            ? ["Listened to {0}, {1}, for a whole evening. Believes about half of it", "Had supper beside {0}, {1}, who eats very fast and always sits with the back to the wall", "{0}, {1}, told a story at the inn and did not finish it"]
            : ["Has shown {0}, {1}, where the good bread is. They greet each other now", "Mended a coat for {0}, {1}. There were four holes in it, in a row", "Talks to {0}, {1}, now and then. Always says \"see you\", and means it", "Keeps a spare key for {0}, {1}, just in case", "Has got to know {0}, {1}, who carried the water home without being asked", "Has bought a dented cup from {0}, {1}, who said that there is a story to it. The story was longer than the cup", "Stood under the same roof as {0}, {1}, until the rain was over. They have said good morning since then", "Has taught {0}, {1}, the names of all the streets. There are not many, but some of them are called the same", "Has been asked by {0}, {1}, to look after a letter. It says \"in case\" on it", "{0}, {1}, always pays with coins that smell of moss. Keeps them in a separate cup", "Has shown {0}, {1}, how one mends a strap. The strap holds, and they talk about other things now", "Knows from {0}, {1}, how dark it is on floor two. Has bought another candle since then", "Lost at cards against {0}, {1}, who was sorry about it. They play every week now", "Has found out that {0}, {1}, comes from the same valley. They have not told each other why they left"], First(o), A(kind));
    }

    // ---- Love ----

    private bool Free(Creature c) => c.Adult && c.Person is { Spouse: null, Leaves: false } && c.Mask == null && (TickCount - c.BirthTick) / (double)c.LifespanTicks < 0.6 && (!_lives.TryGetValue(c.Id, out var n) || n.Love == 0);

    private void FallForFriend(Creature c, LifeNotes n, PersonInfo p)
    {
        if (!Free(c)) return;
        foreach (int id in new[] { n.Friend, n.Guest })
            if (id != 0 && n.QuarrelSince == 0 && FindCreature(id) is { Alive: true } o && o.Female != c.Female && Free(o) && InTown(o) && o.Species.Lineage == "people" && Relation(c, o) == "" && (o.Person!.Family == "" || o.Person.Family != p.Family)) { FallInLove(c, o, true); return; }
    }

    private void FallInLove(Creature a, Creature b, bool known)
    {
        var (n, m, dice) = (NotesOf(a), NotesOf(b), DiceFor(a.Id, 2));
        long day = TickCount + dice.Between(7, 26) * (long)Def.TicksPerDay;
        (n.Love, n.LoveName, n.WedOn, m.Love, m.LoveName, m.WedOn) = (b.Id, b.Name, day, a.Id, a.Name, day);
        string[] ways = known
            ? ["Has known {0} for a while. Today it was different", "Dropped a basket when {0} came round the corner. {0} has noticed", "Wanted to tell {0} something and talked about the harvest instead", "Has begun to take the longer way home, past the door of {0}"]
            : ["Danced with {0} until the musicians went home", "{0} asked for the way to the well. {0} was born here", "Has bought bread twice today, because {0} was standing in line", "Has learned a poem for {0}. It is about a goat, but it is meant well", "Thinks about {0} at work, and it shows in the work", "Lent {0} a coat in the rain and does not want it back"];
        Live(a, ways, First(b));
        Live(b, ["{0} has been seen in front of the house three times today", "Blushes when somebody says the name {0}. Everybody says it now", "Has given {0} a flower. It was from the garden of somebody else", "Has kept a seat free for {0}, and said that it was an accident", "Told the cat about {0}. The cat was not surprised", "Walks home with {0} in the evening. They live in opposite directions"], First(a));
        // Friends who marry stay friends, but the bench is free for somebody else.
        if (n.Friend == b.Id) (n.Friend, n.FriendName, m.Friend, m.FriendName) = (0, "", 0, "");
        if (n.Guest == b.Id) (n.Guest, n.GuestName) = (0, "");
        Happened("love", a.Name, b.Name);
    }

    /// <summary>The weddings of the day. Both have to be here, and still alive.</summary>
    private void WeddingDay(Town t)
    {
        foreach (var (id, n) in _lives.OrderBy(l => l.Key).ToList())
        {
            if (n.Love == 0 || TickCount < n.WedOn || id > n.Love || FindCreature(id) is not { Alive: true } a || FindCreature(n.Love) is not { Alive: true } b || !InTown(a) || !InTown(b) || a.Person?.Party != null || b.Person?.Party != null) continue;
            var m = NotesOf(b);
            (n.Love, n.LoveName, m.Love, m.LoveName) = (0, "", 0, "");
            if (a.Person?.Spouse == null && b.Person?.Spouse == null && a.Person != null && b.Person != null) { Marry(t, a, b); return; }
        }
    }

    private void Marry(Town t, Creature a, Creature b)
    {
        // They live where one of them already has a house, or wait for one of their own. Members of the guild come along.
        bool guest = a.Person!.Job == "" || b.Person!.Job == "";
        var (stays, comes) = guest ? a.Person.Job == "" ? (b, a) : (a, b)
            : a.Person.Home is { Kind: not "house" } || a.Person.Home?.Family == a.Person.Family && a.BirthTick < b.BirthTick ? (a, b) : (b, a);
        Wed(a, b);
        string before = comes.Name;
        if (comes.Person!.Resident)
        {
            var old = comes.Person.Home;
            foreach (var kid in t.Folk.Where(k => !k.Adult && k.Person!.Home == old && (k.MotherId == comes.Id || k.FatherId == comes.Id))) kid.Person!.Home = stays.Person!.Home;
            comes.Person.Home = stays.Person!.Home ?? comes.Person.Home;
            comes.Name = $"{First(comes)} {stays.Person.Family}";
            comes.Person.Family = stays.Person.Family;
        }
        else if (guest) comes.Person.Home = stays.Person!.Home;
        int stones = t.Graves.Count;
        string[] ways = Season == 3
            ? ["Married {0}. It snowed, and everybody called it a good sign", "Married {0} in the cold. The speech was short"]
            : ["Married {0}. May it be noted", "Married {0}. The priest got one of the names wrong, and nobody minded", "Married {0}. The guests ate everything, and then the decoration", "Married {0}. It was a good day, and the shoes were too small"];
        Live(a, ways, First(b));
        Live(b, ways, First(a));
        if (guest)
        {
            Live(stays, ["Has asked {0} not to go down there any more. {0} said: only the first floors", "Packs bread for two days when {0} goes down, and for three when nobody is looking"], First(comes));
            Tell(News("guild wedding", 2, Importance.Major, Importance.Minor), $"{stays.Name} of {t.Name} has married {comes.FullName} from the guild. The {(comes.Person.Class?.Name.ToLowerInvariant() ?? "adventurer")} left everything sharp at the door of the temple. It took three trips", a);
        }
        else Tell(Importance.Minor, $"{(a == comes ? before : a.Name)} and {(b == comes ? before : b.Name)} have married in {t.Name}", a);
        if (!guest && comes.Person.Resident && stays.Person!.Home is { } house && dicePlace(house)) Live(comes, ["Moved in with {0}, {1}. There is one cupboard too many", "Lives {1} now, with {0} and with everything {0} has never thrown away"], First(stays), Beside(t, house));
        foreach (var c in t.Folk) if (c != a && c != b && (c.Id == a.MotherId || c.Id == a.FatherId || c.Id == b.MotherId || c.Id == b.FatherId) && c.Alive) Live(c, ["Cried at the wedding of {0}, and said that it was the incense", "Danced at the wedding of {0}. The knee will remember it for longer"], First(c.Id == a.MotherId || c.Id == a.FatherId ? a : b));
        Happened("wedding", a.Name, b.Name);
        if (t.Gathering == null || t.Gathering.Until < TickCount) t.Gathering = new Gathering { Place = "temple", Reason = $"celebrates the wedding of {a.Name} and {b.Name}", From = TickCount + 4 * Def.TicksPerDay / 24, Until = TickCount + 7 * Def.TicksPerDay / 24 };
        bool dicePlace(Building b) => b.Kind == "house" && DiceFor(comes.Id, 3).Chance(0.7);
    }

    // ---- Children ----

    /// <summary>
    /// Now and then a child is given the name of a grandparent who is dead. Not by accident: the stone still stands, and they say so.
    /// </summary>
    private string NameChild(Town t, Creature child, Creature mother, Creature father)
    {
        var dice = DiceFor(child.Id, 4);
        bool Taken(string first) => t.Folk.Exists(o => o != child && First(o) == first && o.Person!.Family == child.Person!.Family) || Creatures.Exists(o => o.Person != null && First(o) == first && o.Person.Family == child.Person!.Family);
        foreach (var (parent, other) in dice.Chance(0.5) ? new[] { (mother, father), (father, mother) } : [(father, mother), (mother, father)])
        {
            int id = child.Female ? parent.MotherId : parent.FatherId;
            if (id <= 0 || t.Graves.Concat(t.Mourned).FirstOrDefault(g => g.Who == id) is not { } stone || Taken(First(stone.Name)) || !dice.Chance(0.55)) continue;
            child.Name = $"{First(stone.Name)} {child.Person!.Family}";
            string who = child.Female ? "grandmother" : "grandfather";
            Live(child, [$"Born to {First(mother)} and {First(father)}, and named after {{0}}, the {who} whose stone stands in the graveyard", $"Born to {First(mother)} and {First(father)}. The name was already in the family. It belonged to {{0}}, the {who}, who does not need it any more"], First(stone.Name));
            Live(parent, [$"Has a {(child.Female ? "daughter" : "son")} now, and has called the child {{0}}, like {(child.Female ? "mother" : "father")}. It is good to call that name through the house again", $"The child is called {{0}}, after {(child.Female ? "mother" : "father")}. It already has the same frown"], First(stone.Name));
            Live(other, ["{0} was born. There were other ideas for a name, but one look was enough"], First(child));
            Tell(News("old name", 2, Importance.Major, Importance.Minor), $"{child.Name} was born in {t.Name}, and carries the name of the {who} who lies in the graveyard. On the first walk they went there to introduce them", child);
            Happened("old name", child.Name, stone.Name, who);
            return child.Name;
        }
        for (int i = 0; i < 6 && Taken(First(child)); i++) child.Name = $"{(Content.Names.TryGetValue(child.Species.NameList, out var names) ? dice.Pick(names.Start) + dice.Pick(names.End) : First(child))} {child.Person!.Family}";
        return "";
    }

    private void WelcomeChild(Town t, Creature child, Creature mother, Creature father)
    {
        var elder = t.Folk.Where(o => o != child && !o.Adult && (o.MotherId == mother.Id || o.FatherId == father.Id)).MaxBy(o => o.BirthTick);
        if (NameChild(t, child, mother, father) == "")
        {
            string[] born = elder != null && mother.Children > 1
                ? ["Born to {0} and {1} as child number {2}. The cradle was already there", "Born to {0} and {1}. {3} came to have a look, and went away again", "Born to {0} and {1}, into the shirts of {3}", "Born to {0} and {1}. There are {2} now, says the family, and that is a table"]
                : Season == 3 ? ["Born to {0} and {1} in the coldest week of the year, and has complained about it ever since", "Born to {0} and {1}, with snow on the roof and the whole street in the kitchen"]
                : ["Born to {0} and {1} at first light. The rooster was late that day", "Born to {0} and {1}, small, loud and in good health", "Born to {0} and {1}. The midwife said that this one looks as if it had been here before"];
            Live(child, born, First(mother), First(father), Number(mother.Children), elder != null ? First(elder) : "");
            string[] ways = mother.Children <= 1
                ? ["{0} was born. The house is suddenly very small", "{0} was born. Has counted all fingers twice, and the number was right", "{0} was born. Has not slept since, and does not want to talk about anything else"]
                : ["{0} was born. The others have been told to be quiet, one after the other", "{0} was born. There is always room for one more at the table, if somebody sits on the woodpile", "{0} was born. One knows by now how it is done, and is just as afraid"];
            Live(mother, ways, First(child));
            Live(father, ways, First(child));
            Tell(Importance.Minor, $"{child.Name} was born in {t.Name}", child);
            Happened("birth", child.Name, mother.Name, father.Name);
        }
        if (elder != null && YearsOld(elder) >= 3) Live(elder, ["{0} was born, and nobody asked first", "Is not the youngest any more. {0} is", "Has been allowed to hold {0}. It was heavier than it looked"], First(child));
        foreach (var o in Townspeople(t))
        {
            if (o == mother || o == father || !(o.Id == mother.MotherId || o.Id == mother.FatherId || o.Id == father.MotherId || o.Id == father.FatherId) || FindCreature(o.Id) == null) continue;
            string role = o.Female ? "grandmother" : "grandfather";
            Live(o, [$"Is a {role} now. The child is called {{0}} and has the family nose", $"Has held {{0}} in the arms, the first new face in the family for years", $"{{0}} was born. A {role} may spoil them, and has begun at once"], First(child));
        }
    }

    /// <summary>A child has run after somebody who came home from the depths.</summary>
    private void RanAfter(Creature child, Creature hero)
    {
        if (YearsOld(child) < 4) return; // somebody carries them, and they will not remember
        var n = NotesOf(child);
        n.Runs++;
        if (!n.Dreams && (n.Hero == 0 || FindCreature(n.Hero) == null))
        {
            (n.Hero, n.HeroName, n.HeroSince) = (hero.Id, hero.Name, TickCount);
            if (n.Runs == 1 || DaysSince(n.LastEntry) > 20) Live(child, ["Ran after {0} through half the town, and was allowed to carry the bag as far as the well", "Asked {0} what it is like down there. {0} said: \"Low\"", "{0} came up the stairs and winked. At least it looked like it, from under the bandage", "Followed {0} home from the stairs, eleven steps behind", "Touched the shield of {0}. There were teeth in it"], First(hero));
        }
        else if (!n.Dreams && n.Runs >= 5 && DaysSince(n.HeroSince) > 12 && child.Personality.Bravery > 0.4 && YearsOld(child) >= 6)
        {
            n.Dreams = true;
            Live(child, ["Wants to join the guild one day. Has told everybody, and then the chickens", "Has a wooden sword now, and a plan. The plan is: {0} did it too", "Has asked at the guild whether one can sign up in advance. They have written the name down, in pencil"], First(n.HeroName));
        }
    }

    /// <summary>A child of the town that is a member of the guild now. Those at home count the steps on the stairs.</summary>
    private void FollowHero(Town t, Creature c, LifeNotes n)
    {
        var p = c.Person!;
        if (p.Trips > n.TripsSeen && n.TripsSeen == 0)
        {
            n.TripsSeen = p.Trips;
            Live(c, ["Came home from down there for the first time. It smells different than from above", "Is back from the first trip. Has slept for a whole day in the old bed", "Has seen the other end of the stairs now. Has told it at home, and left out some of it"]);
            foreach (var o in Townspeople(t)) if (o.Id == c.MotherId || o.Id == c.FatherId) Live(o, ["{0} is back from the first trip down. Ate for three and said that it was nothing special", "{0} has come up again. Had the soup ready for two days, just in case", "Heard {0} on the stairs before the guards did"], First(c));
        }
        if (n.RankSeen == 0) n.RankSeen = p.Rank + 1; // so that 0 can mean: never looked
        if (p.Rank > n.RankSeen)
        {
            n.RankSeen = p.Rank + 1;
            foreach (var o in Townspeople(t)) if (o.Id == c.MotherId || o.Id == c.FatherId) Live(o, ["{0} has rank {1} now. The baker knows it, the smith knows it, and the well has been told", "People say \"the mother of {0}\" now, or \"the father\", and not the other way round", "Has nailed the first guild card of {0} to the wall, beside the good plate"], First(c), p.RankName);
        }
    }

    /// <summary>A young citizen leaves the list of the town and writes a name into the book of the guild.</summary>
    private void SignsUp(Town t, Creature c)
    {
        var n = NotesOf(c);
        bool dreamer = n.Dreams;
        string hero = n.HeroName;
        bool alive = n.Hero != 0 && FindCreature(n.Hero) is { Alive: true };
        if (hero != "" && n.Dreams && (alive || n.Hero == 0)) // 0: that one has fallen
            Live(c, alive ? ["Has signed up at the guild, on the same page as {0}", "Is a member of the guild now. {0} has laughed, and then not laughed"] : ["Has signed up at the guild. The name of {0} is on an earlier page, with a line through it", "Is a member of the guild now. Went to the stone of {0} first, to say so"], First(hero));
        else Live(c, ["Has signed up at the guild, and asked where one gets a sword", "Is a member of the guild now. The card is still wet", "Has written a name into the book of the guild. It was the neatest one on the page"]);
        string parent = c.MotherName != "" ? $", child of {c.MotherName}," : "";
        if (dreamer) Tell(News("dreamer", 3), (_told["dreamer"] % 3) switch
        {
            1 => $"{c.Name}{parent} once ran after every party that came up the stairs of {t.Name}. Today the guild has rubbed out the pencil and written the name in ink",
            2 => $"For years {c.Name}{parent} has asked the guild of {t.Name} whether it is time yet. Today it was. The guild had already oiled the hinges of the gate, so that they would not sound so much like a farewell",
            _ => $"{c.Name}{parent} has hung a wooden sword on the wall and taken a real one down. {(hero != "" ? $"It began with {First(hero)}, who came up the stairs one evening and winked" : $"The whole street in {t.Name} was at the window")}",
        }, c);
        else Tell(Importance.Normal, $"{c.Name}{parent} has grown up in {t.Name} and joins the guild", c);
        foreach (var o in Townspeople(t))
            if (o.Id == c.MotherId || o.Id == c.FatherId) Live(o, ["{0} has joined the guild. Said \"be careful\", and then said it again to the closed door", "{0} goes down there now. Has mended the coat, as if a coat could help", "Has known for years that {0} would sign up. It does not help at all"], First(c));
        Happened("signs up", c.Name, dreamer ? hero : "");
    }

    /// <summary>Has practised for this since childhood, with a wooden sword and against a hedge. It helps.</summary>
    private bool Practised(Creature c) => _lives.TryGetValue(c.Id, out var n) && n.Dreams;

    private void ComesOfAge(Creature c, bool guild)
    {
        var n = NotesOf(c);
        if (guild) Live(c, n.Dreams ? ["Is grown up now, and still means it. The guild has been told", "The wooden sword hangs on the wall. The next one will not be made of wood"] : ["Grown up, and dreams of the guild", "Is grown up and too restless for the fields. Stands at the notice board a lot"]);
        else Live(c, n.Dreams && n.HeroName != "" ? ["Is grown up now. Has not talked about the guild for a year, and nobody asks", "Gave the wooden sword to a smaller child"] : ["Is grown up now. The table is still the same height, which is confusing", "Is counted as a grown-up from today on", "Is grown up. Has been given a key, and a list"]);
    }

    // ---- Work ----

    private static string[] FirstDay(string job) => job switch
    {
        "farmer" => ["Works in the fields now. The first row was crooked. It grew anyway", "First day as a farmer. Has blisters, and has been laughed at by a chicken", "Has planted something and does not remember what. It will be a surprise", "Works as a farmer now. The scarecrow was there first and shows it"],
        "carpenter" => ["Works as a carpenter now. Has measured twice and cut three times", "First day with the carpenters. Has been sent to fetch a left-handed saw", "Is a carpenter from now on. The first thing was a door, of course"],
        "guard" => ["Stands at the gate of the dungeon now. It is mostly standing", "First day as a guard. The helmet is from somebody with a larger head", "Works as a guard from now on. Was told: count those who go down, and count those who come up"],
        "night_guard" => ["Walks through the streets at night now. The town snores, one house after the other", "Is a night guard from now on. Has seen the sun go up, and was not impressed", "Has been given the lantern and the keys. One of the keys fits nowhere"],
        "trader" => ["Has a stall on the market now. Sold the first thing below its price, out of joy", "First day at the market. Has learned to look surprised when somebody names a price", "Works as a trader now. Knows what everything costs, and says something else"],
        "baker" => ["Is the baker now. Gets up when others turn over", "First day in the bakery. The bread was black, and it was eaten all the same", "Works as a baker from now on. The oven has a will of its own, and a crack"],
        "teacher" => ["Teaches at the school now. The children know that, and are ready", "First day as a teacher. Has learned eleven names and one swear word", "Works as a teacher from now on. Lesson one: the letter A. Lesson two: warm chests"],
        _ => ["Works as {0} from now on", "First day as {0}. It could have been worse", "Is {0} now. The hands do not know it yet"],
    };

    /// <summary>Somebody begins to work. If it was the work of the mother or the father, it does not begin at the beginning.</summary>
    private void BeginsWork(Town t, Creature c, JobDef job, int last)
    {
        var n = NotesOf(c);
        (n.JobSeen, n.JobSince) = (job.Id, TickCount);
        if (TickCount == 0) return; // they have done it for years
        string name = job.Name.ToLowerInvariant();
        if (last > 0 && (c.MotherId == last || c.FatherId == last))
            Live(c, ["Does the work of {0} now. The tools have grooves where the fingers go", "Is {1} now, like {0} before. People still say \"at {0}'s\"", "Took over from {0}, and found a note in the drawer. It was a shopping list"], First(c.MotherId == last ? c.MotherName : c.FatherName), A(name));
        else Live(c, FirstDay(job.Id), A(name));
    }

    /// <summary>Too old for the work of the day. If there is a grown child without a trade, the key changes hands today.</summary>
    private void GrowsOld(Town t, Creature c)
    {
        var p = c.Person!;
        string job = p.Job;
        p.Job = "elder";
        if (job is "" or "villager" or "child") { Live(c, ["Is old now, and has noticed it on the third stair", "Has stopped pretending to hear everything", "Sits down before being asked these days"]); return; }
        t.LastHolder[job] = c.Id;
        var heir = t.Folk.Find(o => o.Adult && o.Person is { Job: "villager", Leaves: false } && !t.Hopeful.Contains(o) && (o.MotherId == c.Id || o.FatherId == c.Id));
        if (heir != null && Content.Jobs.Find(j => j.Id == job) is { } def)
        {
            heir.Person!.Job = job;
            BeginsWork(t, heir, def, c.Id);
            string tool = ToolOf(job);
            Live(c, ["Has handed the work over to {0}. Comes by every morning to see whether it is done wrong", $"Has given the {tool} to {{0}}, and then explained for an hour how one holds it", "{0} does the work now, and does it differently. It is hard to watch, and it is fine"], First(heir));
            Tell(News("handed over", 1, Importance.Major, Importance.Minor), $"{c.Name} has grown too old to be {A(def.Name.ToLowerInvariant())} in {t.Name}, and has given the {tool} to {First(heir)}, a {(heir.Female ? "daughter" : "son")} who has waited for it since the age of nine", heir);
            Happened("handed over", c.Name, heir.Name, def.Name.ToLowerInvariant());
        }
        else Live(c, job switch
        {
            "farmer" => ["Too old for the fields. Still gets up at five, and then stands there", "Has hung up the hoe. The turnips will have to manage"],
            "guard" or "night_guard" => ["Has given back the helmet. Still counts everybody who goes by", "Too old for the gate. The stairs have been watched long enough, and they have watched back"],
            "baker" => ["Has baked for the last time. Slept until seven, and did not like it"],
            "carpenter" => ["Has given away the good saw. Still knocks on every door frame"],
            "teacher" => ["Has closed the school book. The whole street can read, and that cannot be undone"],
            _ => ["Too old for the work of the day. The day goes on anyway, and rather well", "Has stopped working. The hands have not been told"],
        });
    }

    private static string ToolOf(string job) => job switch { "farmer" => "hoe", "guard" => "helmet", "night_guard" => "lantern", "carpenter" => "good saw", "trader" => "scales", "teacher" => "chalk", _ => "key" };

    /// <summary>The smith, the innkeeper and the others keep their post until a child can take it over.</summary>
    private void RetireOfficials(Town t)
    {
        foreach (var c in Creatures.Where(c => c.Alive && c.Person is { Job: not "", Resident: false } && InTown(c) && (TickCount - c.BirthTick) / (double)c.LifespanTicks > OldAge).ToList())
        {
            string job = c.Person!.Job;
            var heir = t.Folk.Find(o => o.Adult && o.Person is { Leaves: false, Job: not "elder" } && !t.Hopeful.Contains(o) && (o.MotherId == c.Id || o.FatherId == c.Id));
            if (heir == null || t.Folk.Count >= 78) continue;
            var home = c.Person.Home;
            var spouse = c.Person.Spouse;
            c.Person.Job = "";
            if (!SettleDown(c, false)) { c.Person.Job = job; continue; }
            (c.Person.Job, c.Person.Home, c.Person.Spouse) = ("elder", home, spouse);
            t.LastHolder[job] = c.Id;
            Live(c, ["Has been {1} for long enough. {0} has the key now, and the good apron", "Put the key on the table in front of {0} and went for a walk. It was a long one"], First(heir), A(job));
            Happened("handed over", c.Name, heir.Name, job);
        }
    }

    // ---- The place ----

    private void MovedHouse(Town t, List<Creature> people, Building b)
    {
        bool fresh = b.Built == TickCount;
        foreach (var c in people)
            if (c.Adult) Live(c, fresh
                ? ["Has moved into a new house {0}. It smells of wood, and every step has an echo", "Lives {0} now, in a house where nobody has died yet", "Carried a table through the whole town, to the new house {0}"]
                : ["Has moved into an old house {0}. There were marks on the door frame, from other children", "Lives {0} now. The house was empty for a while and is not used to noise"], Beside(t, b));
            else Live(c, ["Has moved house, and looked behind every door. There were four", "Lives in another house now. The way to the kitchen is still wrong at night"]);
    }

    private void Arrived(Town t, Creature c, Creature? spouse, int kids)
    {
        string with = kids > 1 ? $"{Number(kids)} children" : kids == 1 ? "a child" : "a chair", mate = spouse != null ? First(spouse) : "";
        string[] ways = !c.Adult
            ? ["Came to {0} on top of a cart. It was the best part of moving", "Came to {0}, and was told not to go near the hole. Went near the hole", "Came to {0} and had to leave a tree behind. Has already found another one", "Came to {0} under a blanket, with a hen. The hen was sick, and that was that", "Came to {0} and asked at every house on the way whether it was this one"]
            : c.Person!.Job == "elder"
            ? ["Came along to {0}, to have a look at the hole everybody talks about", "Came to {0} with the family. Has been promised a bench", "Came to {0} in the cart, on the good chair, facing backwards"]
            : spouse != null
            ? ["Came to {0} with {1}, a cart and {2}", "Came to {0}. {1} had heard that there is always work beside a dungeon", "Came to {0} with {1}. They wanted to stay for one winter", "Came to {0} with {1} and {2}. The horse had decided on the last crossroads", "Came to {0}, because {1} said that here at least one knows where the danger is",
                "Came to {0} with {1}. The house was smaller than in the letter, and the hole was larger", "Came to {0} with {1} and {2}, and put the bed up first. Everything else could wait", "Came to {0} in the rain. {1} said that it could only get better, and it did, by evening"]
            : ["Came to {0} alone, with a cart and a chair", "Came to {0}, where nobody asks why one comes alone", "Came to {0} on foot. The boots stayed behind on the last hill", "Came to {0} with one bag. It was not opened for a week"];
        Live(c, ways, t.Name, mate, with);
    }

    /// <summary>For those who were here before the first day of the chronicle.</summary>
    private void SettledFirst(Town t)
    {
        var dice = DiceFor(0, 6);
        foreach (var c in Townspeople(t).Concat(_newborn.Where(c => c.Person is { Job: not "" })).Concat(t.Folk).Distinct().ToList())
        {
            var n = NotesOf(c);
            (n.First, n.JobSeen, n.JobSince) = (true, c.Person!.Job, TickCount);
            if (!c.Person.Resident) { } // the officials have their entry already
            else if (!c.Adult) Live(c, ["Was born before there was a street here. There was mud, and it was better", "Learned to walk between two carts, in the year when the first houses were built", "Is one of the first children of {0}. That was easy, there were not many", "Said the first word beside the stairs. It was \"down\"", "Took the first steps on the market square. In those days it was a puddle", "Slept in a crate for the first years. It said \"onions\", and nobody has changed that", "Was carried around the hole by the whole of {0}, one after the other, so that it would be nice to them"], t.Name);
            else if (c.Person.Job == "elder") Live(c, ["Says that there was already a hole here in the old days, but a smaller one", "Has moved four times in a long life. {0} is the last time, and that is a promise"], t.Name);
            else Live(c, ["Came to {0} when it was a hole with a tent beside it", "Was one of the first in {0}. The first night it rained into the soup", "Came for the hole, and stayed for the neighbours", "Helped to dig the well of {0}. The water came on the ninth day, and it was cold", "Came to {0} because the cart broke down here", "Put up the first fence here. It was meant to keep something in, or out", "Has been in {0} since the beginning, and tells everybody who has not", "Came to {0} with a cart full of doors. It was a good idea, as it turned out", "Was only going to rest in {0}. That was before the houses", "Put up a house in {0} in eleven days. The twelfth was for the door that did not close", "Came to {0} after a letter from a cousin. The cousin had left by then", "Planted the first tree in {0}, in the middle of a forest. People still laugh about it", "Came to {0} to see the hole, and had a look at the price of land", "Was here when the stairs of {0} had only four steps that anybody dared to use"], t.Name);
            n.LastEntry = TickCount - dice.Between(0, 14) * (long)Def.TicksPerDay;
        }
        _events.Clear();
    }

    private void OpenedPlace(string kind) => (_newPlace, _newPlaceUntil) = (kind, TickCount + 6L * Def.TicksPerDay);

    /// <summary>Somebody has to be the first.</summary>
    private void Visitors(Town t, List<Creature> people)
    {
        if (TickCount > _newPlaceUntil || t.Buildings.Find(b => b.Kind == _newPlace) is not { } b) { _newPlace = ""; return; }
        var dice = DiceFor(b.DoorX, 7);
        var who = people.Where(c => c.Person!.Job is not "" && NotesOf(c) is var n && DaysSince(n.LastEntry) > 3 && (_newPlace != "inn" || c.Person.Place == "inn") && (_newPlace != "school" || !c.Adult)).ToList();
        if (who.Count == 0) return;
        var c = dice.Pick(who);
        string name = NameOf(b);
        Live(c, _newPlace switch
        {
            "inn" => ["Had the first meal in the new room of {0}. The soup is the same. That was a relief", "Sat in the new part of {0} tonight. The chairs do not know anybody yet", "Has found a new favourite corner in {0}, now that it is larger. Somebody sat there before the evening was over"],
            "bakery" => ["Stood in line when the bakery opened, and burned a tongue. It was worth it", "There is a bakery now. Has thrown away the old bread, and part of a tooth", "Smelled the new bakery before seeing it, like everybody in the street"],
            "school" => ["Went to school on the first day it was open. There was one book, and everybody could touch it", "There is a school now. Has learned to write one word, and has written it on the school", "Sat in the first row of the new school. It is also the last row"],
            "carpenter" => ["Has ordered a door from the new workshop. Everybody orders doors", "Watched the carpenters move into their own workshop. The roof was the last thing they finished"],
            "temple" => ["Went into the larger temple. The prayer has four words in there too", "Lit a candle in the new part of the temple, and did not say for whom", "The temple is larger now. Tried out the echo, when nobody was there. Somebody was there", "Sat in the new part of the temple for an hour. It was quiet, and it was looked at"],
            "guild" => ["Has seen the new guild hall from inside. There are more hooks for coats than people", "The guild hall has a second room. It is for waiting", "Looked into the new guild hall through the window. Somebody looked out, and both were embarrassed", "The guild hall is larger now. Finds that a good sign, and a bad one"],
            _ => ["Went to look at {0}, now that it is finished, and touched the wall", "Was one of the first to walk through the door of {0}. It still stuck a little", "Has watched {0} grow for weeks, from the bench. Now it is finished, and the evenings are longer", "Went into {0} on the first day and bought nothing, like everybody else", "Has lost a bet about whether {0} would be finished before the first rain"],
        }, name.StartsWith("The ") ? name : $"the {name.ToLowerInvariant()}");
        if (dice.Chance(0.6)) _newPlace = "";
    }

    private void HouseBurns(Town t, Building b)
    {
        foreach (var c in Residents(t, b).ToList())
            Live(c, c.Adult ? ["The house has burnt down. Saved a chair, and does not know why the chair", "The house has burnt down. Everybody was counted in the street, and the number was right", "Stood in front of the fire and remembered where the good knife was"]
                : ["The house has burnt down. Was allowed to sleep on the floor of the inn, and found that part good", "The house has burnt down. The wooden horse was still inside"]);
        Happened("fire", b.Family);
    }

    private void HouseStandsAgain(Town t, Building b)
    {
        foreach (var c in Residents(t, b).Where(c => c.Adult).ToList()) Live(c, ["Sleeps under a roof of their own again. It smells of new wood and a little of smoke", "The house stands again. Has put the chair back where it was"]);
    }

    private void HouseRenewed(Town t, Building b)
    {
        if (Residents(t, b).Where(c => c.Adult).OrderBy(c => c.BirthTick).FirstOrDefault() is { } c)
            Live(c, b.Style switch { 1 => ["The house has a plaster wall now, and shingles. The mice have moved along with the times", "The house has been plastered, and has looked surprised ever since", "Helped to plaster the house, and is now a little plastered too. It does not come off"], 2 => ["The house is built of stone now. Knocks on it now and then, to hear nothing", "The house has walls of stone now. In the first night it was too quiet to sleep", "Has kept a board of the old wall. The rest is stone now, and does not remember anything"], _ => ["The roof is made of slate now. The neighbours say that they had not noticed, which means that they had", "The roof is slate now. The rain sounds as if it had somewhere to be", "Has a roof of slate, and a bill of the same colour"] });
    }

    // ---- Monsters in the streets ----

    /// <summary>After it is over, everybody has a story about where they were.</summary>
    private void StormHour(Town t)
    {
        if (StampedeNow == _storm) return;
        _storm = !_storm;
        int dead = t.Graves.Count(g => !g.Fallen) + t.Mourned.Count(g => !g.Fallen);
        if (_storm) { _stormDead = dead; return; }
        dead = Math.Max(0, dead - _stormDead);
        foreach (var c in Townspeople(t))
        {
            var (n, p, dice) = (NotesOf(c), c.Person!, DiceFor(c.Id, 8));
            n.Storms++;
            // Not everybody has to tell the same day.
            if (YearsOld(c) < 4 || DaysSince(n.LastEntry) < 1 || !dice.Chance(n.Storms == 1 ? 0.5 : 0.2)) continue;
            if (!c.Adult) Live(c, ["Lay under the bed while something walked past the house. It had many feet", "Looked through the keyhole on the day the monsters came. Something looked back, and went on", "Was not afraid when the monsters came up. Has told that to everybody, one after the other", "Slept through the day of the monsters and is still angry about it", "Counted the monsters through a gap in the shutter. Got to nine, and then one of them counted back"]);
            else if (p.Job is "guard" or "night_guard") Live(c, ["Rang the bell when they came up the stairs, and went on ringing when it was no longer necessary", "Was at the gate on the day they came up. Counted until thirty, and then ran", "Held the door of the inn from inside. It is a good door", "Was the last one to leave the gate on the day they came up. Says that the boots were stuck"]);
            else if (p.Job == "innkeeper") Live(c, ["On the day the monsters came the inn was full, and very quiet. Nobody has paid, and nobody was asked to", "Had something large sitting in front of the inn. It could read the menu, or it looked like it"]);
            else if (p.Job == "elder") Live(c, ["Was too slow for the cellar and stayed in the chair. Something looked in, and went to the neighbours", "Says that the last ones who came up were bigger"]);
            else Live(c, dead > 2 ? ["The monsters were in the streets. In the morning they went from door to door and called names, and some stayed quiet", "Has swept the street in front of the house. Did not look closely at what it was"]
                : ["Pushed the cupboard in front of the door when the monsters came. It is still there", "Stood behind the door with a bread knife until it was quiet", "Monsters were in the streets today. One of them has eaten the washing", "Sat in the dark with the family and held somebody's hand. It was the hand of the neighbour, as it turned out", "Spent the day of the monsters in the cellar with seven others and one onion. It was a long day for the onion", "Has nailed the shutters closed on the day they came up, from outside. Had to climb in through the roof", "Something scratched at the door on the day of the monsters. Said \"nobody home\", and it went away", "On the day of the monsters the bread stayed in the oven. There are people who say that it saved the house"]);
        }
        Happened("storm", $"{dead}");
    }

    // ---- Food ----

    private void InventedDish(Town t, Dish dish)
    {
        if (Creatures.Find(c => c.Person?.Job == "innkeeper" && c.Alive) is not { } cook) return;
        NotesOf(cook).Dishes++;
        Live(cook, ["Has invented \"{0}\". It was meant to be something else", "\"{0}\" is on the menu, and people stand in line. Has been asked for the recipe eleven times and has given eleven different ones", "Has put \"{0}\" on the menu. The first one to try it was silent for a while, and then ordered again"], dish.Name);
    }

    // ---- The dead ----

    /// <summary>Those who have lost somebody. Called for everyone from the town and the guild who dies.</summary>
    private void Grieve(Town t, Creature dead, bool fallen)
    {
        string name = First(dead);
        foreach (var o in Townspeople(t).Concat(Creatures.Where(c => c.Alive && c.Person is { Job: "" } && (c.MotherId == dead.Id || c.FatherId == dead.Id || c.Person.Spouse == dead))).ToList())
        {
            if (o == dead) continue;
            var (n, p) = (NotesOf(o), o.Person!);
            bool waits = false;
            if (p.Spouse == dead)
            {
                Live(o, fallen ? ["{0} did not come up again. Has kept the soup warm until morning", "They brought the news about {0} from the guild, and a form. Has not signed it"] : ["{0} is dead. Still sets two plates", "Has buried {0}. May it be noted", "{0} is dead. The other side of the bed stays as it is", "{0} is dead. Has found one of the lists, with everything on it done except the last thing"], name);
                waits = fallen;
            }
            else if (Relation(o, dead) is { Length: > 0 } who)
                switch (who)
                {
                    case "child":
                        Live(o, fallen ? ["{0} did not come back from down there. The bed stays made", "{0} has fallen. The guild sent somebody who was even younger, to say it"] : ["Has buried {0}. It should be the other way round", "{0} is dead. The house has too many rooms now"], name);
                        waits = fallen;
                        break;
                    case "mother" or "father":
                        Live(o, fallen ? [$"Lost {(who == "mother" ? "mother" : "father")} to the dungeon. The stairs look the same as before"] : !o.Adult ? [$"{who.Capital()} is dead. Everybody is very kind, and nobody says it", $"{who.Capital()} is dead. Has been told that {{0}} is asleep, and knows better"]
                            : [$"Buried {who}, and said one of {{0}}'s sentences on the way home, without noticing", $"{who.Capital()} is dead. Has kept the walking stick, and does not need it yet", $"{who.Capital()} is dead. There were still so many questions, most of them about the stove", $"{who.Capital()} is dead. Has put a cup on the stone. It was the one that nobody else was allowed to use"], name);
                        break;
                    case "sibling": Live(o, ["{0} is dead. There is nobody left who knows about the thing with the goat", "Has lost {0}. As children they shared one pair of boots", "Has buried {0}, and lost half of the childhood with it"], name); break;
                    default: Live(o, ["Has lost {0}"], name); break;
                }
            else if (n.Love == dead.Id) Live(o, ["Was going to marry {0}. The ring is in a drawer now, under the towels", "{0} is dead. Only a few people knew about the two of them, and they do not know what to say"], name);
            else if (n.Friend == dead.Id) Live(o, n.QuarrelSince > 0 ? ["{0} is dead, and they had not made up. Went to the grave and said it there", "{0} is dead. The first word after the quarrel was going to be said tomorrow"] : ["{0} is dead. Went to the bench in the evening all the same", "Has lost {0}. Laughs less, and at other things", "{0} is dead. Still turns round to tell {0} something"], name);
            else if (n.Guest == dead.Id)
            {
                n.GuestsLost++;
                Live(o, p.Job == "innkeeper" ? ["{0} has not come back. Has wiped the name off the slate, and paid the rest", "The table of {0} stays free tonight. Said that it was reserved"]
                    : n.GuestsLost >= 3 ? ["{0} has not come up either. From now on does not ask guests for their names"]
                    : fallen ? ["Heard at the notice board that {0} is dead. Has read it twice, as if it could change", "{0} said \"see you\", and went down. That was the last of it", "{0} did not come home from down there. Still has the spare key", "{0} has not come up. Asked every party for a while, and then only every second one", "Knew {0} only a little, and noticed today that it was not so little", "{0} is on the list. Has taken off the hat in front of the guild, and then did not know when to put it on again", "Has learned that {0} has fallen. Was peeling potatoes, and peeled all of them", "{0} is dead. Has kept the cup on the shelf, handle to the front", "Went to the funeral of {0} and was the only one from the street. Has told the street", "Somebody from the guild asked who had known {0}. Put up a hand, and was surprised about it", "{0} is not coming back. The chair at the window is just a chair again", "Has heard about {0}. Swept the yard twice, and then the street"]
                    : ["{0} is dead. It was not even the dungeon"], name);
            }
            else if (n.Hero == dead.Id)
            {
                if (!o.Adult && (n.Dreams || DaysSince(n.LastEntry) > 6)) Live(o, n.Dreams ? ["{0} is not coming back. Has not said a word all day, and then asked for a real sword", "{0} has fallen. Still wants to go down there, but says it more quietly", "{0} did not come back. Has sharpened the wooden sword", "They say that {0} has fallen. Has asked on which floor, and has written it down"] : ["{0} did not come up the stairs. Waited there until somebody came to fetch them home", "Asked where {0} is. The guards looked at each other", "Still keeps a bandage that {0} has thrown away", "Has put a stone on the third step for {0}, where nobody trips over it"], name);
                n.Hero = 0;
            }
            if (n.Friend == dead.Id) (n.Friend, n.FriendName, n.QuarrelSince) = (0, "", 0);
            if (n.Guest == dead.Id) (n.Guest, n.GuestName) = (0, "");
            if (n.Love == dead.Id) (n.Love, n.LoveName) = (0, "");
            if (!waits || p.Job == "" || p.Job is "guard" or "night_guard" || !DiceFor(o.Id, 9).Chance(0.75)) continue;
            // The evenings at the stairs. The guards know it, and leave a place free.
            (n.WaitsFor, n.WaitsUntil) = (dead.Name, TickCount + DiceFor(o.Id, 10).Between(50, 220) * (long)Def.TicksPerDay);
            Live(o, ["Goes to the stairs every evening. Says that it is for the fresh air", "Was at the stairs again today, from five to eight. The guards have brought a chair"]);
            n.Known = "who waits at the stairs";
            if (_events.Exists(e => e.Kind == "waits" && e.B == dead.Name && e.Tick == TickCount)) continue; // they stand there together
            Happened("waits", o.Name, dead.Name);
            Tell(News("waits", 3, Importance.Major, Importance.Minor), (_told["waits"] % 3) switch
            {
                1 => $"{o.Name} stands at the stairs of {t.Name} every evening since {(First(o) == name ? $"the younger {name}" : name)} did not come up. The guards have stopped saying that all parties are home",
                2 => $"Every evening somebody in {t.Name} puts a chair beside the stairs, and {o.Name} sits down on it. It is because of {(First(o) == name ? $"the younger {name}" : name)}. In winter there is a blanket on it",
                _ => $"{o.Name} of {t.Name} has not given away the bed of {name}. From five to eight one can find {o.Name} at the stairs",
            }, o);
        }
    }

    // ---- Becoming somebody ----

    /// <summary>Now and then the town agrees about one of its people. It takes years, and it happens to few.</summary>
    private void BecomeKnown(Town t, List<Creature> people)
    {
        if (TickCount < _nextKnown || TickCount < 2L * Def.DaysPerYear * Def.TicksPerDay) return;
        var dice = DiceFor(0, 11);
        if (!dice.Chance(0.05)) return;
        var taken = _lives.Values.Select(n => n.Known).ToHashSet();
        var found = new List<(Creature Who, string Known, string News, string Own)>();
        void Add(Creature c, string known, string news, string own) { if (!taken.Contains(known)) found.Add((c, known, news, own)); }
        foreach (var c in people)
        {
            var (n, p) = (NotesOf(c), c.Person!);
            if (n.Known != "") continue;
            int years = n.JobSeen == p.Job ? YearsSince(n.JobSince) : 0;
            string f = First(c);
            if (p.Job == "baker" && years >= 2) Add(c, "the best baker in three floors", $"People in {t.Name} call {c.Name} the best baker in three floors. Floors two and three have not been asked", "Is said to be the best baker in three floors. Has bread on the table that says the same");
            if (p.Job == "farmer" && years >= 4) Add(c, "who talks to the turnips", $"{c.Name} talks to the turnips, and everybody in {t.Name} knows it. The other farmers have tried it too, but only in the dark", "Has been seen talking to the turnips. Has said good morning to them all the more loudly since");
            if (p.Job == "guard" && (years >= 4 || n.Storms >= 2 && years >= 2)) Add(c, "who counts everyone", $"{c.Name} has guarded the gate of {t.Name} for {Years(Math.Max(1, years))}, and has counted everyone who went down and everyone who came up. The two numbers are written on the wall, one below the other", "Keeps two numbers on the wall beside the gate. The difference is known by heart");
            if (p.Job == "night_guard" && years >= 3) Add(c, "who knows what the town says in its sleep", $"{c.Name} has walked through {t.Name} every night for {Years(years)} and knows what the town says in its sleep. It is mostly numbers", "Knows who sleeps badly, and walks more softly there");
            if (p.Job == "carpenter" && years >= 4) Add(c, "whose doors hold", $"In {t.Name} they say: if it has to hold, ask {c.Name}. There has been something in front of three of those doors, and it went away again", "Has made more doors than anybody here. Knows them by their voices");
            if (p.Job == "trader" && years >= 4) Add(c, "who has never named the first price", $"{c.Name} has stood on the market of {t.Name} for {Years(years)} and has never named a price first. Two customers once waited until it was dark", "Has not named a price first for years. It has become a matter of honour, and of lunch");
            if (p.Job == "innkeeper" && n.Dishes >= 2) Add(c, "whose menu should not be translated", $"{c.FullName} of the inn in {t.Name} has invented {Number(n.Dishes)} dishes by now. A cook from the capital was here, asked what was in them, and has not written yet", "Has been asked by a cook from the capital what is in the soup. Has told the truth, and was not believed");
            if (p.Job == "smith" && t.SmithTier >= 3 && years >= 3) Add(c, "who hears it when a blade is lying", $"The sword of a customer rang wrong, and {c.FullName}, smith of {t.Name}, said from the next room which side of it had been lying. It was the left", "Can hear by now what is wrong with a blade. Cannot switch it off at meals");
            if (p.Job == "priest" && years >= 4 && t.Graves.Count > 20) Add(c, "who knows all the stones", $"{c.FullName}, priest of {t.Name}, knows the name on every stone in the graveyard. There are {t.Graves.Count}. New ones are practised at breakfast", "Can say all the names in the graveyard, in order. Says them on the way to the temple");
            if (p.Job == "teacher" && years >= 3) Add(c, "who taught the whole street to read", $"{c.Name} has taught half of {t.Name} to read. The walls show it", "Has found three spelling mistakes on the wall of the school, and is proud of the rest");
            if (n.GuestsLost >= 3) Add(c, "who asks no guest for a name", $"{c.Name} of {t.Name} is friendly to every guest, and asks nobody for a name. It has been three so far", "Pours for the guests, listens, and does not ask for names");
            if (p.Job == "elder" && n.First && people.Count(o => NotesOf(o).First && o.Adult) is <= 5) Add(c, "who remembers the tent", $"{c.Name} remembers {t.Name} when it was a tent beside a hole. There are not many left who can say that it was a different colour", "Tells the children about the tent. In the meantime it has become a large tent");
            if (c.Children >= 5) Add(c, "who counts the children twice", $"{c.Name} of {t.Name} has {Number(c.Children)} children, counts them every evening, and once came to {Number(c.Children + 1)}. It has never been cleared up", "Counts the children every evening, and then once more, to be sure");
            if (!c.Adult && n.Runs >= 7 && n.Dreams) Add(c, "whose name stands in pencil", $"{c.Name}, {YearsOld(c)} years old, has asked the guild of {t.Name} for the third time whether the pencil is still there. It is", "Went to the guild to see whether the name still stands in the book. It does, in pencil");
        }
        if (found.Count == 0) return;
        var (who, known2, news2, own2) = dice.Pick(found);
        NotesOf(who).Known = known2;
        Live(who, [own2.Replace("{", "").Replace("}", "")]);
        _nextKnown = TickCount + dice.Between(16, 40) * (long)Def.TicksPerDay;
        Tell(News("known", 4, Importance.Major, Importance.Minor), news2, who);
        Happened("known", who.Name, known2);
    }
}
