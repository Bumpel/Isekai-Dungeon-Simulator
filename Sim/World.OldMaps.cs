namespace IsekaiSim;

/// <summary>Who has made a map: somebody who was there, somebody who was not, or the dungeon itself.</summary>
public enum MapKind { Drawn, Forged, Dungeon }

/// <summary>A map of one floor. It is true on the day on which it is drawn, and a little less every day after that.</summary>
public sealed class MapSheet
{
    public required int Id { get; init; }
    /// <summary>As people count them: 1 is the first floor of the dungeon.</summary>
    public int Floor { get; init; }
    public long Drawn { get; init; }
    public MapKind Kind { get; init; }
    public int Maker { get; init; }
    public string MakerName { get; init; } = "";
    /// <summary>Who gets the money. 0 if nobody is left who could.</summary>
    public int Seller { get; internal set; }
    /// <summary>The traps that were drawn in.</summary>
    internal List<int> Traps { get; } = [];
    /// <summary>For those of the dungeon: where the cross is.</summary>
    internal int Cross = -1;
    /// <summary>How often the dungeon had turned over by then. After the next time no map is right any more.</summary>
    internal int Turn;
    /// <summary>How many parties have gone by it.</summary>
    public int Uses { get; internal set; }
    /// <summary>Somebody has stood in front of a wall with it.</summary>
    public bool Exposed { get; internal set; }
    /// <summary>What has happened with it, for the one who looks at the back.</summary>
    public string Note { get; internal set; } = "";
}

/// <summary>
/// Maps with a date. Those who come home draw what they have seen, and sell it. The fresh ones are expensive and know the traps and the chests,
/// the old ones know where they were. The cheapest are drawn at a kitchen table, and the best paper lies in the chests of a cunning core.
/// </summary>
public sealed partial class World
{
    /// <summary>What hangs beside the door of the market, newest first.</summary>
    public List<MapSheet> Maps { get; } = [];
    private int _nextMap = 1;
    /// <summary>The citizen who draws floors from imagination, and how often somebody has noticed.</summary>
    private int _forger, _forgerCaught;
    private long _forgerRests;
    public int MapsDrawn { get; private set; }
    public int MapsForged { get; private set; }
    public int MapsPlanted { get; private set; }
    public int TrapsAvoided { get; private set; }
    /// <summary>How often a map was right, and how often it was not.</summary>
    public int MapsRight { get; private set; }
    public int MapsWrong { get; private set; }

    /// <summary>0 to 1: how much of it is still so.</summary>
    public double TruthOf(MapSheet m) => m.Kind == MapKind.Forged || m.Turn != Overturns ? 0 : m.Kind == MapKind.Dungeon ? 1 : Math.Clamp(1.05 - DaysSince(m.Drawn) / 90, 0, 1);

    public double PriceOf(MapSheet m) => m.Kind == MapKind.Forged ? 4 + 2 * m.Floor : Math.Max(2, Math.Round((14 + 9 * m.Floor) * Math.Clamp(1.05 - DaysSince(m.Drawn) / 90, 0.05, 1)));

    /// <summary>"a map of floor 3, drawn in the spring of year 2 by Grix".</summary>
    public string MapWords(MapSheet m) => $"a map of floor {m.Floor}, {(m.Kind == MapKind.Dungeon ? "found in a chest, without a name on it" : $"drawn by {m.MakerName} in the {SeasonName(m.Drawn)} of year {m.Drawn / Def.TicksPerDay / Def.DaysPerYear + 1}")}";

    private string SeasonName(long tick) => (tick / Def.TicksPerDay % Def.DaysPerYear * 4 / Def.DaysPerYear) switch { 0 => "spring", 1 => "summer", 2 => "autumn", _ => "winter" };

    // ---- Who draws them ----

    /// <summary>Called when the last of a party has come home, or when nobody has.</summary>
    private void MapComesHome(Party party, Creature? c)
    {
        if (party.Map is { } used)
        {
            party.Map = null;
            if (c == null)
            {
                if (used.Kind != MapKind.Forged || party.Lost < 2 || FindCreature(used.Maker) is not { Alive: true } maker) return;
                Record(News("map to nowhere", 3), $"{(party.Name.StartsWith("Party ") ? $"The p{party.Name[1..]}" : party.Name)} went down with a map of floor {used.Floor} that {maker.Name} had sold them, and nobody has come back. {maker.Name} has never been on floor {used.Floor}, and has not been seen at the market since", maker);
                maker.Log(TickCount, $"Sold a map of floor {used.Floor} to five gold pieces and {Number(party.Lost)} people. Has burnt the others");
                Maps.RemoveAll(m => m.Maker == maker.Id && m.Kind == MapKind.Forged);
                (_forger, _forgerCaught, _forgerRests) = (0, 0, TickCount + 2L * Def.DaysPerYear * Def.TicksPerDay);
                return;
            }
            // Back to the market with it, a little more creased.
            if (!used.Exposed && used.Kind != MapKind.Dungeon) { used.Seller = c.Id; HangUp(used); }
        }
        if (c == null || Town is not { } t || party.Deepest < 1) return;
        int floor = party.Deepest;
        if (Maps.Exists(m => m.Floor == floor && m.Kind == MapKind.Drawn && m.Turn == Overturns && DaysSince(m.Drawn) < 25) || !Rng.Chance(0.05 + 0.012 * Math.Min(20, c.Mind))) return;
        DrawMap(c, floor);
    }

    /// <summary>Somebody sits down at the inn and draws what they have seen.</summary>
    public MapSheet? DrawMap(Creature c, int floor)
    {
        int z = floor + FirstDungeonFloor - 1;
        if (Town == null || z < FirstDungeonFloor || z >= Floors.Count) return null;
        var m = new MapSheet { Id = _nextMap++, Floor = floor, Drawn = TickCount, Kind = MapKind.Drawn, Maker = c.Id, MakerName = c.Name, Seller = c.Id, Turn = Overturns };
        foreach (int tile in Traps.Keys.Order()) if (FloorOf(tile / W) == z && Rng.Chance(0.7)) m.Traps.Add(tile);
        MapsDrawn++;
        HangUp(m);
        if (!c.LifeLog.Exists(l => l.Text.Contains(" map of floor "))) Live(c, ["Has drawn a map of floor {0} at the inn, with {1}. The wine stain is a lake, on request", "Has drawn a map of floor {0}, from memory. The other half of the table has corrected it twice", "Has drawn a map of floor {0} for whoever comes next. It says \"mind the step\" in one place, and does not say why", "Has sold a map of floor {0} to the market. North is at the bottom, because that is how one comes in", "Has drawn a map of floor {0}, with {1}. In one corner it only says \"no\"", "Has measured floor {0} in steps, and has drawn a map of floor {0} with two different scales, one for walking and one for running"], floor, m.Traps.Count > 0 ? "all the places where one should not step" : "nothing dangerous on it, which is worth something");
        return m;
    }

    private void HangUp(MapSheet m)
    {
        Maps.Insert(0, m);
        while (Maps.Count > 10) Maps.Remove(Maps.MinBy(x => TruthOf(x) + (x.Kind == MapKind.Forged ? 0.4 : 0) + x.Id * 1e-6)!);
    }

    private void MapDay()
    {
        if (Town is not { Plan: not null } t) return;
        Maps.RemoveAll(m => DaysSince(m.Drawn) > 4 * Def.DaysPerYear);
        if (_forger != 0 && t.Folk.Find(c => c.Id == _forger) is not { Alive: true, Person.Leaves: false }) (_forger, _forgerCaught) = (0, 0);
        if (_forger == 0)
        {
            if (TickCount < _forgerRests || !Rng.Chance(0.02) || t.DeepestKnown < 2) return;
            var able = t.Folk.Where(c => c.Alive && c.Adult && InTown(c) && c.Person is { Leaves: false, Job: "villager" or "trader" or "elder" or "carpenter" } && NotesOf(c).Known == "").ToList();
            if (able.Count == 0) return;
            _forger = Rng.Pick(able).Id;
        }
        if (Maps.Count(m => m.Kind == MapKind.Forged) >= 2 || !Rng.Chance(0.12) || FindCreature(_forger) is not { } maker) return;
        // The best ones to sell are those of floors from which nobody has come back to complain.
        int floor = Rng.Chance(0.3) && t.DeepestKnown < Floors.Count - 1 ? t.DeepestKnown + 1 : Rng.Between(1, t.DeepestKnown);
        HangUp(new MapSheet { Id = _nextMap++, Floor = floor, Drawn = TickCount, Kind = MapKind.Forged, Maker = maker.Id, MakerName = maker.Name, Seller = maker.Id, Turn = Overturns });
        MapsForged++;
        if (!maker.LifeLog.Exists(l => l.Text.Contains("kitchen table"))) maker.Log(TickCount, $"Has drawn a map of floor {floor} at the kitchen table, with a lake and a very nice staircase. Has never been down there. Nobody has asked");
    }

    // ---- Who buys them ----

    /// <summary>On the way to the stairs they pass the market.</summary>
    private void BuyMap(Party party)
    {
        var (c, floor) = (party.Leader, party.TargetFloor);
        var p = c.Person!;
        MapSheet? best = null;
        double most = 0;
        foreach (var m in Maps)
        {
            double price = PriceOf(m);
            if (m.Floor != floor || price > p.Gold * 0.5 || m.Maker == c.Id && m.Kind == MapKind.Drawn && DaysSince(m.Drawn) < 40) continue;
            // From outside it can only be seen how new it is. Whoever thinks for longer asks why it is so cheap.
            double looks = Math.Clamp(1.05 - DaysSince(m.Drawn) / 90, 0.05, 1), doubt = m.Kind == MapKind.Forged ? Math.Clamp((c.Mind - 9) / 25, 0, 0.7) : 0;
            double score = looks * (1 - doubt) * 30 - price * Math.Clamp(60 / (p.Gold + 1), 0.15, 1.2);
            if (score > most) (best, most) = (m, score);
        }
        if (best == null || !Rng.Chance(0.7)) return;
        double paid = PriceOf(best);
        p.Gold -= paid;
        if (FindCreature(best.Seller)?.Person is { } seller) seller.Gold += paid; else Town!.Gold += paid;
        Maps.Remove(best);
        best.Uses++;
        party.Map = best;
    }

    /// <summary>A cunning core knows what people like to find.</summary>
    private void FindMap(Creature c)
    {
        if (Core == null || c.Person?.Party is not { State: not PartyState.Returning } party || party.Map is { Kind: MapKind.Dungeon } || !Rng.Chance(Core.Temper == Temper.Cunning ? 0.12 : 0.02)) return;
        int z = FloorOf(c.Y);
        var traps = Traps.Keys.Where(t => FloorOf(t / W) == z && Dist(t % W, t / W, c.X, c.Y) is > 8 and < 70).OrderBy(t => Dist(t % W, t / W, c.X, c.Y)).ThenBy(t => t).Take(6).ToList();
        int cross = traps.Count > 0 ? Rng.Pick(traps) : RandomOpen(z);
        party.Map = new MapSheet { Id = _nextMap++, Floor = FloorNumber(z), Drawn = TickCount, Kind = MapKind.Dungeon, MakerName = "nobody", Cross = cross, Turn = Overturns };
        (party.MapStep, party.MapTries) = (0, 0);
        MapsPlanted++;
        c.Log(TickCount, $"Found a map in a chest on floor {FloorNumber(z)}. The paper was very good, and there was a cross on it");
    }

    // ---- What it is good for ----

    /// <summary>True if this trap is on the map of the party, and so nobody steps into it.</summary>
    private bool OnTheMap(Creature c, Trap trap)
    {
        if (c.Person?.Party is not { Map: { Kind: MapKind.Drawn } m } party || m.Turn != Overturns || !m.Traps.Contains(trap.Y * W + trap.X) || TruthOf(m) <= 0) return false;
        TrapsAvoided++;
        if (party.MapThanks) return true;
        party.MapThanks = true;
        string what = A(trap.Def.Name.ToLowerInvariant());
        Live(party.Leader, ["Walked around {0} on floor {1}, because {2} had drawn it in, with a small skull", "{2} had written \"not here\" on the map of floor {1}. It was {0}", "Was about to step into {0} on floor {1}, and looked at the map of {2} first. Owes {2} a beer, or two feet"], what, m.Floor, m.MakerName);
        if (Creatures.Find(o => o.Id == m.Maker) is { Alive: true, Person.Job: "" } maker && maker != party.Leader) { GainFame(maker, 0.6); Remember(party.Leader, maker, 0.2, Cause.Comrade); }
        return true;
    }

    /// <summary>The leader goes where the map says that there is something. True while they are on the way.</summary>
    private bool FollowMap(Creature c, Party party, int floor)
    {
        if (party.Map is not { } m || m.Floor != floor || party.MapStep >= 2 || party.Seeks != 0) return false;
        int z = FloorOf(c.Y);
        if (party.MapStep == 0)
        {
            int goal = -1;
            if (m.Kind == MapKind.Dungeon) (goal, party.MapGood) = (m.Turn == Overturns ? m.Cross : -1, false);
            else if (Rng.Chance(TruthOf(m)))
            {
                party.MapGood = true;
                goal = Chests.Where(k => !k.Opened && Dist(k.X, k.Y, c.X, c.Y) < 90).OrderBy(k => Dist(k.X, k.Y, c.X, c.Y)).Select(k => k.Y * W + k.X).DefaultIfEmpty(-1).First();
                if (goal < 0) { MapsRight++; party.MapStep = 2; return false; } // the way was right, and there was nothing at the end of it
            }
            else
            {
                party.MapGood = false;
                for (int i = 0; i < 30 && goal < 0; i++) if (RandomOpen(z) is var tile && Dist(tile % W, tile / W, c.X, c.Y) is > 16 and < 50 && !NearNest(tile)) goal = tile;
            }
            if (goal < 0) { party.MapStep = 2; return false; }
            (party.MapStep, party.MapGoal) = (1, goal);
        }
        if (FloorOf(party.MapGoal / W) != z || ++party.MapTries > 40) { party.MapStep = 2; return false; }
        int x = party.MapGoal % W, y = party.MapGoal / W;
        if (Dist(c.X, c.Y, x, y) > 1) { if (TravelTo(c, x, y, 24000)) return true; party.MapStep = 2; return false; }
        party.MapStep = 2;
        ArriveByMap(c, party, m);
        return false;
    }

    private void ArriveByMap(Creature c, Party party, MapSheet m)
    {
        int others = party.Members.Count - 1;
        string they = others == 0 ? c.FullName : $"{c.FullName} and {Number(others)} {(others == 1 ? "other" : "others")}";
        if (m.Kind == MapKind.Dungeon)
        {
            m.Exposed = true;
            if (Traps.TryGetValue(party.MapGoal, out var trap))
            {
                int before = trap.Caught;
                trap.ArmedTick = 0;
                for (int i = 0; i < 12 && trap.Caught == before && c.Alive && c.Person is { Wounded: false }; i++) StepOnTrap(c, trap);
                string what = A(trap.Def.Name.ToLowerInvariant());
                Record(News("cross on the map", 3, Importance.Major, Importance.Minor), _told.GetValueOrDefault("cross on the map") <= 1
                    ? $"The dungeon has begun to draw maps. {they} found one in a chest on floor {m.Floor} and went to the cross on it. The cross was {what}"
                    : Vary([
                        $"{c.FullName} has followed a map from a chest on floor {m.Floor} to the cross that was drawn on it. The cross was {what}. The handwriting was beautiful",
                        $"{they} have believed another map out of a chest, on floor {m.Floor}. It was right in every detail. Only the cross was {what}",
                        $"On floor {m.Floor} there was a chest with a map in it, and on the map there was a cross, and at the cross there was {what}. {c.FullName} would like to talk to whoever draws them"]), c);
            }
            else Record(News("cross on the map", 3, Importance.Major), $"{c.FullName} has followed a map from a chest on floor {m.Floor} to the cross on it. There was a hole at the cross, and in the hole there was another map", c);
            return;
        }
        if (party.MapGood)
        {
            MapsRight++;
            if (!c.LifeLog.TakeLast(20).Any(l => l.Text.Contains("map of"))) Live(c, ["The map of {0} was right about floor {1}, even about the smell. There was a chest at the end of it", "The map of {0} said \"chest\", and it was one, and not something else with a lid", "Went over floor {1} by the map of {0}, and came out exactly where it said. Has looked at the map with suspicion since then"], m.MakerName, m.Floor);
            if (Creatures.Find(o => o.Id == m.Maker) is { Alive: true, Person.Job: "" } maker && maker != c) GainFame(maker, 0.6);
            return;
        }
        MapsWrong++;
        // They look at it for a while, and turn it round.
        foreach (var o in party.Members) if (Dist(o, c) < 12) o.StunnedUntil = Math.Max(o.StunnedUntil, TickCount + 15);
        if (m.Kind == MapKind.Forged)
        {
            m.Exposed = true;
            var maker = FindCreature(m.Maker);
            bool nobody = m.Floor > Town!.DeepestKnown;
            Record(News("forged map", 3, Importance.Major, Importance.Normal), nobody
                ? $"{they} have gone to floor {m.Floor} with the only map of it in {Town.Name}. It shows a lake. It has only now occurred to them that nobody has ever been here who could have drawn it"
                : Vary([
                    $"{they} have stood in front of a wall on floor {m.Floor} for an hour, where the map of {m.MakerName} shows a staircase. {m.MakerName} has never been further down than the cellar",
                    $"The map of floor {m.Floor} by {m.MakerName} has a lake in it, and {(others == 0 ? $"{c.FullName} has" : $"{they} have")} looked for the lake. It was a very nice lake",
                    $"By the map of {m.MakerName} there is an inn on floor {m.Floor}. {they} have gone there. There is no inn on floor {m.Floor}. There is somebody there, though, who had been waiting for something like this",
                    $"{they} have measured floor {m.Floor} against the map of {m.MakerName} and have come to the conclusion that one of the two is not real"]), c);
            if (maker is { Alive: true })
            {
                Remember(c, maker, -0.45, Cause.Cheated);
                _forgerCaught++;
                if (_forgerCaught == 2 && maker.Id == _forger)
                {
                    maker.Log(TickCount, "Has been asked about the maps by several people at the same time. They were carrying swords. Has given the money back, and says it was meant as art");
                    if (NotesOf(maker).Known == "") NotesOf(maker).Known = "who draws maps of places nobody has seen";
                    Happened("forger", maker.Name);
                    Maps.RemoveAll(x => x.Maker == maker.Id && x.Kind == MapKind.Forged);
                    (_forger, _forgerCaught, _forgerRests) = (0, 0, TickCount + Def.DaysPerYear * (long)Def.TicksPerDay);
                }
            }
            return;
        }
        int years = YearsSince(m.Drawn);
        string[] text = m.Turn != Overturns ? ["Went by a map of floor {0}, and it was right in every detail, for another floor. The dungeon has turned round since {1} drew it"]
            : years >= 1 ? ["Followed a map of floor {0} that is {2} old. The corridor has moved away since then, and has not left an address", "Had an old map of floor {0} for a good price. Has found out what was good about the price, and for whom", "Stood on floor {0} with the map of {1} and turned it round, and then turned round. Neither has helped"]
            : ["Followed the map of {1} to a corner of floor {0} where something had been. It is not there any more, and it has left through the wall", "The map of {1} was right about floor {0} until yesterday. That is what {1} says, too", "Has written on the back of the map of {1}: \"no\""];
        if (_told.GetValueOrDefault("old map") < 2 && years >= 1) Record(News("old map", 2, Importance.Normal), $"{they} have gone by a map of floor {m.Floor} that {m.MakerName} drew {Years(years)} ago. The dungeon had not been told that it has to stay like that", c);
        else if (!Lately(c, "map of")) Live(c, text, m.Floor, m.MakerName, Years(years));
    }
}
