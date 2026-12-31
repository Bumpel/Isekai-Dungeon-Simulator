namespace IsekaiSim;

public enum WagerKind { Expedition, Duel, Bout, Return, Show }

public sealed class Stake
{
    public required int Who { get; init; }
    public string Name { get; init; } = "";
    public double Gold { get; init; }
    public bool Yes { get; init; }
}

/// <summary>One question on the table at the inn, with two sides, and the money of people who believe that they know.</summary>
public sealed class Wager
{
    public required int Id { get; init; }
    public WagerKind Kind { get; init; }
    /// <summary>The expedition, the challenger, the rivalry or the party's own number.</summary>
    public int About { get; init; }
    /// <summary>What it is about, as a name, and the question.</summary>
    public string Title { get; init; } = "";
    public string Question { get; init; } = "";
    /// <summary>The two answers, for example "they will do it" and "they will not".</summary>
    public string Yes { get; init; } = "";
    public string No { get; init; } = "";
    /// <summary>How likely the table thinks the first answer is.</summary>
    internal double Odds;
    internal List<int> Crew { get; } = [];
    public List<Stake> Stakes { get; } = [];
    public long Since { get; init; }
    public long Ended { get; internal set; }
    public string Result { get; internal set; } = "";
    /// <summary>Who has helped luck, on which side, and how. Nobody knows it, at first.</summary>
    public int Helper { get; internal set; }
    public string HelperName { get; internal set; } = "";
    public string Help { get; internal set; } = "";
    public bool Known { get; internal set; }
    public bool Open => Ended == 0;
    public double Pot(bool yes) => Stakes.Where(s => s.Yes == yes).Sum(s => s.Gold);
}

/// <summary>
/// The betting table. The inn takes bets on those who go down and on those who fight, and every coin on it comes out of a real purse and goes
/// into another one. Where there is money, somebody helps luck now and then.
/// </summary>
public sealed partial class World
{
    /// <summary>Newest last.</summary>
    public List<Wager> Wagers { get; } = [];
    private int _nextWager = 1;
    /// <summary>Those who may not bet here any more.</summary>
    private readonly HashSet<int> _barred = [];
    public int BetsPlaced { get; private set; }
    public double GoldBet { get; private set; }
    public int LuckHelped { get; private set; }
    public int CheatsFound { get; private set; }

    public Wager? WagerOn(WagerKind kind, int about) => Wagers.FindLast(w => w.Kind == kind && w.About == about);
    private Wager? OpenOn(WagerKind kind, int about) => Wagers.Find(w => w.Open && w.Kind == kind && w.About == about);

    private Wager? OpenWager(WagerKind kind, int about, string title, string question, string yes, string no, double odds, IEnumerable<Creature> crew)
    {
        if (Town is not { Plan: not null } || StampedeNow || !Creatures.Exists(c => c.Alive && c.Person?.Job == "innkeeper")) return null;
        var w = new Wager { Id = _nextWager++, Kind = kind, About = about, Title = title, Question = question, Yes = yes, No = no, Odds = Math.Clamp(odds, 0.1, 0.9), Since = TickCount };
        w.Crew.AddRange(crew.Select(c => c.Id));
        Wagers.Add(w);
        if (Wagers.Count > 40) Wagers.Remove(Wagers.Find(x => !x.Open) ?? Wagers[0]);
        TakeBets(w, Rng.Between(3, 6));
        if (w.Stakes.Count == 0) { Wagers.Remove(w); return null; }
        return w;
    }

    /// <summary>Those who are in town and have something in their purse look at the slate.</summary>
    private void TakeBets(Wager w, int most)
    {
        var guests = Creatures.Concat(Town!.Folk).Where(c => c.Alive && c.Adult && InTown(c) && c.Person is { Leaves: false, Job: not "innkeeper", Gold: >= 4 } && !w.Crew.Contains(c.Id) && !_barred.Contains(c.Id) && !w.Stakes.Exists(s => s.Who == c.Id)).ToList();
        for (int i = 0; i < most && guests.Count > 0 && w.Stakes.Count < 12; i++)
        {
            var c = Rng.Pick(guests);
            guests.Remove(c);
            // Friends bet on their friends, whatever the slate says, and enemies do not have to be asked either.
            double heart = w.Crew.Sum(id => c.Person!.Spouse?.Id == id ? 1 : FeelingFor(c, id));
            bool yes = heart > 0.3 || heart > -0.3 && Rng.Chance(w.Odds);
            double gold = Math.Clamp(Math.Round(c.Person!.Gold * Rng.Range(0.04, 0.16)), 2, 60);
            c.Person.Gold -= gold;
            w.Stakes.Add(new Stake { Who = c.Id, Name = c.Name, Gold = gold, Yes = yes });
            BetsPlaced++;
            GoldBet += gold;
        }
    }

    private void BetDay()
    {
        if (Town is not { Plan: not null } t) return;
        // Whoever works has a few coins in the pocket by the end of the week.
        foreach (var c in t.Folk) if (c.Adult && c.Person is { Job: not "elder" } p && p.Gold < 25) p.Gold += 0.2;
        foreach (var w in Wagers.ToList())
        {
            if (!w.Open) continue;
            if (w.Kind == WagerKind.Bout && Rivalries.Find(r => r.Id == w.About) is not { Ended: "" }) { Void(w, "It did not come to that"); continue; }
            if (DaysSince(w.Since) > (w.Kind == WagerKind.Bout ? 50 : 30)) { Void(w, "Nobody was able to wait any longer"); continue; }
            if (DaysSince(w.Since) <= 2) TakeBets(w, Rng.Between(0, 3));
        }
    }

    // ---- What they bet on ----

    private void BetOnExpedition(Expedition e, Party party, double odds)
    {
        if (odds > 0.7) return; // nobody takes a bet against them
        var w = OpenWager(WagerKind.Expedition, e.Id, e.Name, "Will they do it?", "they will do it", "they will not", odds, party.Members);
        if (w != null) HelpLuck(w, party, Creatures.Find(c => c.Id == e.Wanted));
    }

    /// <summary>An ordinary party, on an evening on which nothing else was going on.</summary>
    private void BetOnReturn(Party party)
    {
        if (CurrentExpedition != null || party.Members.Count < 3 || party.Seeks != 0 || Wagers.Exists(w => w.Open) || !Rng.Chance(0.05)) return;
        int id = _nextWager;
        double level = party.Members.Average(m => m.TotalLevel);
        if (OpenWager(WagerKind.Return, id, party.Name, $"They want to go to floor {party.TargetFloor}. Will all of them come home?", "all of them", "not all of them", Math.Clamp(0.5 + level * 0.03 - party.TargetFloor * 0.08, 0.3, 0.85), party.Members) is not { } w) return;
        party.Bet = id;
        HelpLuck(w, party, null);
    }

    private void BetOnDuel(Duel duel)
    {
        if (Town is not { } t || FloorNumber(FloorOf(duel.Holder.Y)) > t.DeepestKnown) return; // up here nobody has heard of it
        var (a, b) = (duel.Challenger, duel.Holder);
        OpenWager(WagerKind.Duel, a.Id, $"{a.Name} against {b.Name}", $"{a.Name}, {A(a.Kind.ToLowerInvariant())}, wants the post of {b.Name}. Will it get it?", $"{a.Name}", $"{b.Name}", a.Threat0 / Math.Max(0.1, a.Threat0 + b.Threat0), []);
    }

    /// <summary>After every fight of two rivals of whom the town knows, somebody asks about the next one.</summary>
    private void BetOnBout(Rivalry r)
    {
        if (Town == null || ById(r.A) is not { } a || ById(r.B) is not { } b || a.Person == null && b.Person == null && !Rng.Chance(0.15) || Wagers.Count(w => w.Open) >= 3 || !Rng.Chance(0.6)) return;
        var w = OpenWager(WagerKind.Bout, r.Id, $"{a.Name} against {b.Name}", $"It is {r.WinsA} to {r.WinsB}. Who wins the next one?", a.Name, b.Name, a.Threat0 / Math.Max(0.1, a.Threat0 + b.Threat0), []);
        if (w != null) HelpLuck(w, null, null, a.Person != null ? a : b.Person != null ? b : null, a.Person != null);
    }

    // ---- Those who do not want to wait ----

    /// <summary>Somebody with much money on the table goes for a walk in the evening.</summary>
    private void HelpLuck(Wager w, Party? party, Creature? wanted, Creature? fighter = null, bool fighterIsYes = false)
    {
        if (!Rng.Chance(0.4) || w.Stakes.Count < 3 || w.Pot(true) == 0 || w.Pot(false) == 0) return;
        var able = w.Stakes.Where(s => s.Gold >= 5 && FindCreature(s.Who) is { Person.Rank: < 4 } c && c.Personality.Sociability < 0.6 && !w.Crew.Exists(id => FeelingFor(c, id) > 0.3)).ToList();
        if (able.Count == 0) return;
        var s = able.MaxBy(s => s.Gold)!;
        var c = FindCreature(s.Who)!;
        string help = "", own = "";
        if (party != null && !s.Yes)
        {
            help = "a hole in the bag with the food";
            own = "Has made a small hole into a large bag, at night, at the guild. It was the bag with the food. Nobody gets hurt by going home early";
            foreach (var m in party.Members) m.Energy = Math.Min(m.Energy, m.MaxEnergy * 0.55);
        }
        else if (party != null && party.Map is not { Kind: MapKind.Drawn } && party.TargetFloor <= Town!.DeepestKnown)
        {
            help = "a map under the door";
            own = $"Has pushed a map of floor {party.TargetFloor} under a door, a true one, and has gone away quickly. It is not only friendship";
            var m = new MapSheet { Id = _nextMap++, Floor = party.TargetFloor, Drawn = TickCount, Kind = MapKind.Drawn, MakerName = "somebody", Turn = Overturns, Uses = 1 };
            foreach (int tile in Traps.Keys.Order()) if (FloorNumber(FloorOf(tile / W)) == party.TargetFloor) m.Traps.Add(tile);
            (party.Map, party.MapStep) = (m, 0);
        }
        else if (fighter?.Equipped(ItemSlot.Weapon) is { } blade)
        {
            bool against = s.Yes != fighterIsYes;
            help = against ? "sand on the whetstone" : "a night's work on somebody else's blade";
            own = against ? $"Has lent {fighter.Name} a whetstone. It was the one with the sand in it" : $"Has sharpened the blade of {fighter.Name} for half the night, while {fighter.Name} was asleep. Has told nobody, and wants no thanks, only to win";
            blade.Condition = against ? Math.Min(blade.Condition, 0.45) : 1;
            fighter.SkillsChanged();
        }
        if (help == "") return;
        (w.Helper, w.HelperName, w.Help) = (c.Id, c.Name, help);
        LuckHelped++;
        c.Log(TickCount, own);
    }

    // ---- What becomes of the money ----

    private void Pay(int who, double gold) { if (FindCreature(who)?.Person is { } p) p.Gold += gold; else Town!.Gold += gold; }

    private void Void(Wager w, string why)
    {
        if (!w.Open) return;
        foreach (var s in w.Stakes) Pay(s.Who, s.Gold);
        (w.Ended, w.Result) = (TickCount, $"{why}. Everybody has their money back");
    }

    private void SettleWager(WagerKind kind, int about, bool yes, string how, bool nobodyHome = false)
    {
        if (OpenOn(kind, about) is not { } w || Town is not { } t) return;
        double lost = w.Pot(!yes), won = w.Pot(yes);
        var helper = w.Helper > 0 ? FindCreature(w.Helper) : null;
        // Not everybody who wins has only been lucky, and not everybody who has seen it says nothing.
        if (w.Helper > 0 && Rng.Chance(0.55))
        {
            w.Known = true;
            CheatsFound++;
            Void(w, $"{w.HelperName} has helped luck with {w.Help}");
            _barred.Add(w.Helper);
            if (helper is not { Alive: true }) return;
            double fine = Math.Min(helper.Person!.Gold, 5 + helper.Person.Gold * 0.3);
            helper.Person.Gold -= fine;
            t.Gold += fine;
            foreach (int id in w.Crew) if (Creatures.Find(c => c.Id == id) is { } m) Remember(m, helper, -0.55, Cause.Betted);
            if (helper.Person.Resident && NotesOf(helper).Known == "") NotesOf(helper).Known = "who helps luck";
            if (helper.Person.Job == "") helper.Person.Fame = Math.Max(0, helper.Person.Fame * 0.8);
            Record(News("cheat found", 4, Importance.Major), $"All bets on {Of(w)} are off. {helper.FullName} had {TextTools.Counted((int)w.Stakes.Find(s => s.Who == w.Helper)!.Gold, "coin")} on the table and has helped luck with {w.Help}. {helper.Name} may still drink at the inn, but has to sit with the back to the slate", helper);
            Happened("cheat", helper.Name, w.Title, w.Help);
            return;
        }
        w.Ended = TickCount;
        w.Result = how;
        if (nobodyHome)
        {
            // Whoever has won does not get up.
            t.Gold += lost + won;
            w.Result = $"{how}. Nobody has collected the money. It has gone into the box for the stone";
            foreach (var s in w.Stakes.Where(s => s.Yes == yes)) if (FindCreature(s.Who) is { } c) c.Log(TickCount, $"Has won a bet on {Of(w)}, and has not gone to fetch the money");
            return;
        }
        if (won == 0 || lost == 0) { foreach (var s in w.Stakes) Pay(s.Who, s.Gold); w.Result = $"{how}. Everybody had said so, and has their money back"; return; }
        double house = Math.Round(lost * 0.1, 1);
        if (Creatures.Find(c => c.Alive && c.Person?.Job == "innkeeper") is { } keeper) keeper.Person!.Gold += house; else t.Gold += house;
        foreach (var s in w.Stakes.Where(s => s.Yes == yes)) Pay(s.Who, s.Gold + (lost - house) * s.Gold / won);
        var best = w.Stakes.Where(s => s.Yes == yes).MaxBy(s => s.Gold)!;
        var worst = w.Stakes.Where(s => s.Yes != yes).MaxBy(s => s.Gold)!;
        double gain = (lost - house) * best.Gold / won;
        w.Result = $"{how}. {best.Name} has won {TextTools.Counted(Math.Max(1, (int)Math.Round(gain)), "coin")}, {worst.Name} has lost {TextTools.Counted((int)worst.Gold, "coin")}";
        if (helper is { Alive: true }) helper.Log(TickCount, w.Stakes.Find(s => s.Who == w.Helper)!.Yes == yes ? $"Has won the bet on {Of(w)}. Nobody has asked about {w.Help}. Sleeps badly, on a better pillow" : $"Has lost the bet on {Of(w)} in spite of {w.Help}. One cannot complain about it to anybody");
        // Only what is worth telling goes into a life, and not every week.
        if (gain >= 8 && FindCreature(best.Who) is { Alive: true } happy && happy.Id != w.Helper && !Lately(happy, "bet")) Live(happy, ["Has won {0} at the betting table, on {1}. Has bought a round, and has twice as many friends since then", "Has won {0} with a bet on {1}. Knew it from the beginning, and says so now", "Got {0} out of the bet on {1}, and a look from {2} that was not included"], TextTools.Counted((int)Math.Round(gain), "coin"), Of(w), First(worst.Name));
        if (worst.Gold >= 8 && FindCreature(worst.Who) is { Alive: true } sad && sad.Id != w.Helper && !Lately(sad, "bet")) Live(sad, ["Has lost {0} on {1}. The slate had said something else, and so had {2}", "Has lost {0} with a bet on {1}, and has told nobody at home. The innkeeper has told them", "Had {0} on {1}, on the wrong side. Will never do it again, until the next time"], TextTools.Counted((int)worst.Gold, "coin"), Of(w), First(best.Name));
        if (lost + won >= 60 && w.Kind != WagerKind.Return) Record(News("table", 3, Importance.Normal, Importance.Minor), $"The betting table at the inn has paid out on {Of(w)}. {best.Name} went home with {TextTools.Counted((int)Math.Round(best.Gold + gain), "coin")}, and {worst.Name} went home", FindCreature(best.Who));
    }

    private static string Of(Wager w) => w.Kind switch { WagerKind.Return => $"the {char.ToLowerInvariant(w.Title[0])}{w.Title[1..]}", WagerKind.Duel or WagerKind.Bout or WagerKind.Show => w.Title, _ => w.Title.StartsWith("The ") ? $"the {w.Title[4..]}" : $"\"{w.Title}\"" };

    private bool Lately(Creature c, string word) => c.LifeLog.TakeLast(14).Any(l => l.Text.Contains(word) && DaysSince(l.Tick) < Def.DaysPerYear);

    private void SettleReturn(Party party)
    {
        if (party.Bet == 0) return;
        bool nobody = party.Members.Count == 0 && party.Lost > 1;
        SettleWager(WagerKind.Return, party.Bet, party.Lost == 0, party.Lost == 0 ? "All of them are back" : nobody ? "None of them has come back" : $"{Number(party.Lost).Capital()} of them {(party.Lost == 1 ? "has" : "have")} not come back", nobody);
        party.Bet = 0;
    }
}
