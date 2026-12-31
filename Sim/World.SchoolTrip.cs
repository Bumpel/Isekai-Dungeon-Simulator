namespace IsekaiSim;

/// <summary>A teacher and some children on the first floor, looking at moss.</summary>
public sealed class SchoolTrip
{
    public int Teacher { get; internal set; }
    public string TeacherName { get; internal set; } = "";
    /// <summary>In the order in which they walk.</summary>
    public List<int> Kids { get; } = [];
    public int Count { get; internal set; }
    /// <summary>0 they meet at the gate, 1 on the way down, 2 among the moss, 3 on the way home.</summary>
    public int Phase { get; internal set; }
    public long Since { get; init; }
    internal long Until;
    internal int Goal;
    /// <summary>Whom they have met, and what it was: empty, "gentle", "small", "dangerous".</summary>
    public string Met { get; internal set; } = "";
    public string MetName { get; internal set; } = "";
    public int MetId { get; internal set; }
    internal string MetKind = "";
    /// <summary>The child that has gone nearest to it.</summary>
    internal int Bold;
    /// <summary>The one who will not be there when they count, or 0.</summary>
    internal int Strays;
    public int Lost { get; internal set; }
}

/// <summary>Somebody small who has not come up again.</summary>
public sealed class LostChild
{
    public required Creature Who { get; init; }
    public string Teacher { get; init; } = "";
    public long Since { get; init; }
    /// <summary>Who shows the way at the moment, or 0.</summary>
    public int Guide { get; internal set; }
    internal long GuideSince;
    internal int Spot = -1;
    /// <summary>Set when the search has ended: who has taken it in, and when it finds the way back. 0 if nobody knows.</summary>
    public bool Given { get; internal set; }
    public string With { get; internal set; } = "";
    public long BackAt { get; internal set; }
}

/// <summary>
/// The school trip. When the first floor has been quiet for a long time, the children are taken down to look at the moss. They stay
/// citizens all the time: nobody down there counts them as prey, and what can happen to them is decided here.
/// </summary>
public sealed partial class World
{
    public SchoolTrip? Trip { get; private set; }
    public List<LostChild> LostChildren { get; } = [];
    public int TripsMade { get; private set; }
    public int ChildrenLost { get; private set; }
    public int ChildrenFound { get; private set; }
    private long _nextTrip;
    /// <summary>Days the guild looks for somebody before it stops saying "tomorrow".</summary>
    private const int SearchDays = 9;

    /// <summary>The one everybody is looking for at the moment.</summary>
    public LostChild? Missed => LostChildren.Find(l => !l.Given);

    private bool OnTrip(Creature c) => Trip is { } trip && (trip.Teacher == c.Id || trip.Kids.Contains(c.Id));
    /// <summary>True for citizens whose steps are decided here and not by the hour of the day.</summary>
    private bool AwayWithClass(Creature c) => Trip is { Phase: > 0 } && OnTrip(c) || LostChildren.Count > 0 && LostChildren.Exists(l => l.Who == c);
    /// <summary>Citizens who are in the dungeon at the moment.</summary>
    private IEnumerable<Creature> CitizensBelow() => Town is not { } t || Trip == null && LostChildren.Count == 0 ? [] : t.Folk.Where(c => !InTown(c)).ToList();

    /// <summary>For the map: the citizens on one floor of the dungeon. Hardly ever anybody.</summary>
    public IEnumerable<Creature> CitizensBelow(int floor) => floor <= 0 || Town == null || Trip == null && LostChildren.Count == 0 ? [] : CitizensBelow().Where(c => FloorOf(c.Y) == floor);
    public string CaptionBelow(Creature c) => Trip?.Teacher == c.Id ? $"The class of {c.Name}" : LostChildren.Exists(l => l.Who == c) ? c.Name : "";

    /// <summary>For the card: what a citizen does who is not in town.</summary>
    public string DoingBelow(Creature c)
    {
        if (LostChildren.Find(l => l.Who == c) is { } lost) return lost.Guide > 0 && ById(lost.Guide) is { } guide ? $"Walking home behind {guide.Name}" : "Lost, and sitting very still";
        if (Trip is not { } trip || !OnTrip(c)) return "";
        bool teacher = trip.Teacher == c.Id;
        return trip.Phase switch { 0 => teacher ? "Counting the children at the gate" : "Waiting for the school trip", 1 => "On a school trip", 2 => teacher ? "Counting children" : "Looking at the moss", _ => "On the way home from the school trip" };
    }

    // ---- When, and who ----

    private void TripDay()
    {
        MissingDay();
        if (Town is not { Plan: not null } || Trip != null || TickCount < _nextTrip || Missed != null) return;
        if (_nextTrip == 0) { _nextTrip = TickCount + Rng.Between(25, 60) * (long)Def.TicksPerDay; return; } // nobody begins with this
        if (QuietBelow() && Rng.Chance(0.3)) BeginSchoolTrip();
    }

    /// <summary>For a week or two nobody has come to harm on the first floor, and nobody who is known for it lives there.</summary>
    private bool QuietBelow()
    {
        int z = FirstDungeonFloor, stairs = StairsTo(StairTiles.Find(s => s / W < FloorHeight));
        // After half a year of waiting "quiet" means that the last scream is a week old.
        bool eager = TickCount - _nextTrip > (long)Def.DaysPerYear * Def.TicksPerDay / 2;
        return Town is { } t && Season != 3 && !StampedeNow && WaveStrength <= 0 && Feast == null && t.Danger.GetValueOrDefault(1) < (eager ? 1.1 : 0.5) && !ClosedFor(1)
            && !Moods.Exists(m => m.Floor == z && m.Def.Id is "red_hours" or "long_dark" or "restless_night" or "small_flood" or "spore_fog")
            && !Creatures.Exists(c => c.Alive && c.Person == null && c.VictimsOfGuild >= Feared && FloorOf(c.Y) == z && (!eager || Dist(c.X, c.Y, stairs % W, stairs / W) < 36));
    }

    /// <summary>Tells the children to be at the gate. False if there is no class or nobody to lead it.</summary>
    public bool BeginSchoolTrip()
    {
        if (Town is not { Plan: not null } t || Trip != null || Floors.Count <= FirstDungeonFloor) return false;
        var kids = t.Folk.Where(c => c.Alive && !c.Adult && !c.Person!.Leaves && InTown(c) && YearsOld(c) >= 4 && !LostChildren.Exists(l => l.Who == c)).ToList();
        var grown = t.Folk.Where(c => c.Alive && c.Adult && !c.Person!.Leaves && InTown(c)).ToList();
        // Without a school it is one of the old, who know everything and have the time.
        var teacher = grown.Find(c => c.Person!.Job == "teacher") ?? grown.Where(c => c.Person!.Job == "elder").MinBy(c => c.Id) ?? grown.Where(c => c.Person!.Job == "villager").MinBy(c => c.Id);
        if (kids.Count < 3 || teacher == null || MossySpot() is not (>= 0 and var goal)) return false;
        while (kids.Count > 9) kids.RemoveAt(Rng.Next(kids.Count));
        Trip = new SchoolTrip { Teacher = teacher.Id, TeacherName = teacher.Name, Since = TickCount, Goal = goal };
        Trip.Kids.AddRange(kids.Select(c => c.Id));
        foreach (var c in kids.Append(teacher)) (c.Person!.Follows, c.Person.StayUntil) = (null, 0);
        return true;
    }

    /// <summary>A green place not too far from the stairs, with nobody large in sight.</summary>
    private int MossySpot()
    {
        int gate = StairTiles.Find(t => t / W < FloorHeight), from = StairsTo(gate), best = -1;
        double most = 0;
        for (int i = 0; i < 80; i++)
        {
            int tile = RandomOpen(FirstDungeonFloor), d = Dist(tile % W, tile / W, from % W, from / W);
            if (d is < 6 or > 24 || _link[tile] != 0 || NearNest(tile)) continue;
            double green = 0;
            foreach (var (dx, dy) in Dirs) green += Moss[tile + dy * W + dx];
            if (green <= most || Creatures.Exists(c => c.Alive && c.Person == null && (c.Species.Tier > 0 || c.TotalLevel > 6) && Dist(c.X, c.Y, tile % W, tile / W) < 9)) continue;
            if (FindPath(from % W, from / W, tile % W, tile / W, Roomy(4000)) is not { Count: <= 32 }) continue;
            (best, most) = (tile, green);
        }
        return best;
    }

    // ---- The way ----

    /// <summary>One step of the class, every second tick.</summary>
    private void TripTick(Town t)
    {
        if (LostChildren.Count > 0 && TickCount % 2 == 0) MissingTick(t);
        if (Trip is not { } trip || TickCount % 2 != 0) return;
        var teacher = t.Folk.Find(c => c.Id == trip.Teacher && c.Alive);
        trip.Kids.RemoveAll(id => t.Folk.Find(c => c.Id == id) is not { Alive: true });
        var kids = trip.Kids.Select(id => t.Folk.Find(c => c.Id == id)!).ToList();
        if (teacher == null || kids.Count == 0 || TickCount - trip.Since > 2L * Def.TicksPerDay) { foreach (var c in kids) Dismiss(t, c); if (teacher != null) Dismiss(t, teacher); Trip = null; return; }
        int down = StairTiles.Find(s => s / W < FloorHeight), up = StairsTo(down), front = GateFront(t);
        // Whoever has been buried by a god or by a landslide climbs out beside the others.
        foreach (var c in kids.Append(teacher)) if (Rock[c.Y * W + c.X]) SetDown(c, InTown(c) ? front : up);
        if (trip.Phase is 1 or 2 && (StampedeNow || WaveStrength > 0)) { if (trip.Phase == 2) Leaves(trip, kids); trip.Phase = 3; }

        switch (trip.Phase)
        {
            case 0:
                if (Hour < 8) return;
                bool Here(Creature c) => Dist(c.X, c.Y, front % W, front / W) <= 9;
                bool late = Hour > 12.5;
                if (!Here(teacher) || kids.Count(Here) < kids.Count && !late) { if (Hour > 15) { foreach (var c in kids.Append(teacher)) Dismiss(t, c); Trip = null; _nextTrip = TickCount + 4L * Def.TicksPerDay; } return; }
                foreach (var c in kids.Where(c => !Here(c)).ToList()) { trip.Kids.Remove(c.Id); kids.Remove(c); }
                if (kids.Count < 3) { foreach (var c in kids.Append(teacher)) Dismiss(t, c); Trip = null; _nextTrip = TickCount + 4L * Def.TicksPerDay; return; }
                (trip.Phase, trip.Count) = (1, kids.Count);
                foreach (var c in kids.Append(teacher)) c.Person!.Place = "class";
                Tell(Importance.Normal, Vary([$"{teacher.Name} is taking {Number(kids.Count)} children down to floor one, to look at the moss. The guards have counted them, too", $"{Number(kids.Count).Capital()} children are standing at the gate, in a row and with a lunch each. {teacher.Name} wants to show them the moss"]), teacher);
                break;
            case 1:
                // First all of them down the stairs, then in a row.
                bool all = kids.TrueForAll(c => !InTown(c));
                Walk(teacher, InTown(teacher) ? down : all ? trip.Goal : up, up, all || InTown(teacher), kids);
                for (int i = 0; i < kids.Count; i++) Behind(kids[i], i == 0 ? teacher : kids[i - 1], InTown(kids[i]) ? down : -1, up);
                if (teacher.Y * W + teacher.X == trip.Goal && kids.TrueForAll(c => Dist(c, teacher) <= 10)) { trip.Phase = 2; trip.Until = TickCount + Rng.Between(80, 120); SomebodyHears(teacher); }
                else if (Hour is > 19 or < 5) { Leaves(trip, kids); trip.Phase = 3; } // they have looked at the moss on the way
                break;
            case 2:
                foreach (var c in kids)
                {
                    var p = c.Person!;
                    int here = c.Y * W + c.X;
                    if (p.Spot < 0 || p.Spot == here && Rng.Chance(0.07))
                        for (int i = 0; i < 8; i++)
                        {
                            int x = trip.Goal % W + Rng.Between(-4, 4), y = trip.Goal / W + Rng.Between(-4, 4);
                            if (Open(x, y) && FloorOf(y) == FirstDungeonFloor && _link[y * W + x] == 0 && CanSee(trip.Goal % W, trip.Goal / W, x, y)) { p.Spot = y * W + x; break; }
                        }
                    if (p.Spot >= 0 && p.Spot != here) Shuffle(c, p.Spot); else c.Goal = Goal.Idle;
                }
                teacher.Goal = Goal.Idle;
                if (trip.Met == "" && TickCount % 6 == 0) Encounter(trip, teacher, kids);
                if (TickCount >= trip.Until) { Leaves(trip, kids); trip.Phase = 3; }
                break;
            default:
                if (trip.Strays > 0 && kids.Find(c => c.Id == trip.Strays) is { } stray) { StaysBehind(trip, stray); kids.Remove(stray); }
                bool below = kids.Exists(c => !InTown(c));
                if (below || !InTown(teacher)) Walk(teacher, up, up, true, kids, stop: below);
                for (int i = 0; i < kids.Count; i++) if (!InTown(kids[i])) Behind(kids[i], i == 0 || InTown(kids[i - 1]) ? teacher : kids[i - 1], Dist(kids[i].X, kids[i].Y, up % W, up / W) <= 3 ? up : -1, up);
                foreach (var c in kids) if (InTown(c)) { c.Person!.Place = "gate"; c.Goal = Goal.Idle; }
                if (!below && InTown(teacher) || TickCount - trip.Until > 420) EndTrip(t, trip, teacher, kids);
                break;
        }
    }

    /// <summary>The teacher goes ahead, but not so far that somebody could be out of sight.</summary>
    private void Walk(Creature c, int goal, int up, bool go, List<Creature> kids, bool stop = false)
    {
        int here = c.Y * W + c.X;
        if (stop && Dist(c.X, c.Y, up % W, up / W) <= 1 && !InTown(c)) { c.Goal = Goal.Idle; return; }
        if (!go || !InTown(c) && kids.Where((k, i) => !InTown(k) && Dist(k, c) > 3 + i).Any()) { c.Goal = Goal.Idle; return; }
        if (here == goal) { if (_link[here] != 0) SetDown(c, StairsTo(here)); return; }
        Shuffle(c, goal);
    }

    private void Behind(Creature c, Creature before, int stairs, int up)
    {
        int here = c.Y * W + c.X;
        if (stairs >= 0) { if (here == stairs) SetDown(c, StairsTo(stairs)); else Shuffle(c, stairs); return; }
        if (Dist(c, before) <= 1) { c.Goal = Goal.Idle; return; }
        Shuffle(c, InTown(before) ? up : before.Y * W + before.X);
        if (Dist(c, before) > 4) Shuffle(c, before.Y * W + before.X); // short legs, but quick ones
    }

    /// <summary>One step towards a tile on the same floor.</summary>
    private void Shuffle(Creature c, int goal)
    {
        int here = c.Y * W + c.X;
        if (here == goal || FloorOf(goal / W) != FloorOf(c.Y)) return;
        int next = CanSee(c.X, c.Y, goal % W, goal / W) ? StepNear(here, goal, 0) : -1;
        if (next < 0 && FindPath(c.X, c.Y, goal % W, goal / W, Roomy(20000)) is { Count: > 0 } way) next = way[^1];
        if (next >= 0) SetDown(c, next);
    }

    private void SetDown(Creature c, int tile)
    {
        bool stairs = FloorOf(tile / W) != FloorOf(c.Y);
        (c.PrevX, c.PrevY) = stairs ? (tile % W, tile / W) : (c.X, c.Y);
        (c.X, c.Y, c.LastMoveTick, c.Goal) = (tile % W, tile / W, TickCount, Goal.Travel);
    }

    /// <summary>The rest of the day belongs to them again.</summary>
    private void Dismiss(Town t, Creature c)
    {
        if (!InTown(c)) SetDown(c, GateFront(t));
        var p = c.Person!;
        (p.Place, p.Spot, p.Anchor, p.StayUntil) = ("", -1, -1, 0);
        c.Goal = Goal.Idle;
        if (Trip is { } trip) { trip.Kids.Remove(c.Id); if (trip.Teacher == c.Id) trip.Teacher = 0; }
    }

    // ---- What happens among the moss ----

    /// <summary>Children are not quiet for long, and somebody comes to see what it is.</summary>
    private void SomebodyHears(Creature teacher)
    {
        Creature? who = null;
        double total = 0;
        foreach (var o in Creatures)
        {
            if (!MayMeet(o) || o.Pregnant || !o.Adult || o.Species.Rooted || o.Species.BoundToMana > 0 || o.Duel != null || Dist(o, teacher) is < 3 or > 20) continue;
            double weight = MeetRank(o, teacher) switch { 3 => 0.6, 2 => 1, _ => 0.5 };
            total += weight;
            if (Rng.Chance(weight / total)) who = o;
        }
        if (who == null || !Rng.Chance(0.65)) return;
        if (who.Hidden) LeaveBurrow(who);
        TravelTo(who, teacher.X, teacher.Y, 6000);
    }

    private bool MayMeet(Creature o) => o.Alive && o.Floor == FirstDungeonFloor && o.Person == null && o.Colony == null && o.EvolvingTo == null && o.SealedUntil == 0 && o.Captor == null && !o.Species.Worm && !o.Species.Mimic && o.Bond == Bond.None;
    /// <summary>3 is dangerous, 2 is gentle, 1 is only small and hungry.</summary>
    private static int MeetRank(Creature o, Creature teacher) => !o.Species.Hunts[teacher.Species.Index] || !o.Adult || o.Welcome ? 2 : o.Species.Tier > 0 || o.TotalLevel >= 6 || o.Species.BodyEnergy >= 60 ? 3 : 1;

    private void Encounter(SchoolTrip trip, Creature teacher, List<Creature> kids)
    {
        Creature? who = null;
        int near = 7, rank = 0;
        foreach (var o in Creatures)
        {
            if (o.Hidden || !MayMeet(o)) continue;
            int d = Dist(o, teacher), r = MeetRank(o, teacher);
            if (d > 6 || r < rank || r == rank && d >= near || !CanSee(teacher.X, teacher.Y, o.X, o.Y)) continue;
            (who, near, rank) = (o, d, r);
        }
        // Not everything that passes by is an event.
        if (who == null || !Rng.Chance(rank == 3 ? 0.5 : 0.25)) return;
        (trip.Met, trip.MetId, trip.MetName, trip.MetKind) = (rank switch { 3 => "dangerous", 2 => "gentle", _ => "small" }, who.Id, who.Notable ? who.FullName : "", who.Kind.ToLowerInvariant());
        var bold = kids.MaxBy(k => k.Personality.Curiosity + k.Personality.Bravery)!;
        trip.Bold = bold.Id;
        if (who.Goal is Goal.Hunt or Goal.Fight or Goal.Flee or Goal.Wander) SetGoal(who, Goal.Idle); // it stands and looks, too
        if (rank == 3)
        {
            foreach (var k in kids) k.Person!.Spot = -1;
            trip.Until = Math.Min(trip.Until, TickCount + 30);
            if (Rng.Chance(0.12)) teacher.Hp = teacher.MaxHp * 0.4; // somebody has to stand in front
        }
        else if (rank == 2)
        {
            Eat(who, 6);
            Remember(who, bold, 0.6, Cause.Bread);
            Remember(bold, who, 0.6, Cause.Bread);
            who.Log(TickCount, Vary([$"Was looked at by {Number(kids.Count)} children, and got half a sandwich from {bold.Name}", $"{Number(kids.Count).Capital()} small people sat down around it and were quiet. {bold.Name} had bread", $"Was given a name by {Number(kids.Count)} children. It has not understood which"]));
        }
    }

    /// <summary>Time to go. Now it is decided whether all of them hear it.</summary>
    private void Leaves(SchoolTrip trip, List<Creature> kids)
    {
        trip.Until = TickCount;
        if (kids.Count < 4 || Missed != null || !Rng.Chance(trip.Met == "dangerous" ? 0.16 : 0.025)) return;
        trip.Strays = kids.Where(k => k.Id != trip.Bold).MaxBy(k => k.Personality.Curiosity)!.Id;
    }

    private void StaysBehind(SchoolTrip trip, Creature child)
    {
        trip.Kids.Remove(child.Id);
        (trip.Strays, trip.Lost) = (0, child.Id);
        LostChildren.Add(new LostChild { Who = child, Since = TickCount, Teacher = trip.TeacherName });
        ChildrenLost++;
        child.Person!.Place = "class";
        child.Log(TickCount, Vary(["Followed a small light round a corner, because it seemed to know where it was going. When it went out, the others were gone", "Only wanted to see where the beetle lived. It took longer than expected, and then the voices were gone", "Hid behind a stone, very well. Nobody found the place, and then nobody was there who could have looked"]));
    }

    /// <summary>For tests: the next time they leave, this one does not hear it.</summary>
    public void LoseOnTrip(int child) { if (Trip != null) Trip.Strays = child; }

    private void EndTrip(Town t, SchoolTrip trip, Creature teacher, List<Creature> kids)
    {
        foreach (var c in kids.Append(teacher).ToList()) Dismiss(t, c);
        Trip = null;
        TripsMade++;
        _nextTrip = TickCount + Rng.Between(45, 95) * (long)Def.TicksPerDay;
        string children = $"{Number(trip.Count)} children", beast = trip.MetName != "" ? trip.MetName : trip.MetKind == "" ? "" : A(trip.MetKind), It = trip.MetName != "" ? trip.MetName : $"the {trip.MetKind}";
        var bold = kids.Find(c => c.Id == trip.Bold) ?? kids.FirstOrDefault();
        if (trip.Lost > 0)
        {
            var child = LostChildren.Find(l => l.Who.Id == trip.Lost)!.Who;
            _nextTrip = TickCount + 150L * Def.TicksPerDay;
            Record(News("child lost", 3, Importance.Historic, Importance.Major), $"{teacher.Name} went down to the moss with {children} and has come up with {Number(trip.Count - 1)}. {child.Name} is still down there", child);
            teacher.Log(TickCount, $"Counted the children at the top of the stairs, and then again, and then went down once more alone. {First(child)} was not there");
            foreach (var k in kids) Live(k, ["Came home from the moss without {0}. Has been asked about it by eleven people, one after the other", "Walked behind {0} on the way down, and in front of nobody on the way up", "Has gone to bed early. {0} had borrowed the good cap for the trip", "Was allowed to stay up, with everybody else, at the stairs. Fell asleep on a guard", "Told them about the place with the crack in the wall, where {0} had stopped. Nobody had asked the children before"], First(child));
            Alarm(t, child);
            Happened("child lost", child.Name, teacher.Name);
            return;
        }
        string[] moss = ["Has seen the moss on floor one. It was green, and there was a lot of it. It was the best day of the year", "Was down there with the class. It smelled of rain, and nobody was allowed to run", "Brought home a piece of moss from floor one, in a cup. It gets water every day and has a name", "Counted the steps down to the moss and up again. There was one more on the way up. Nobody believes it", "Held {0}'s hand on the stairs the whole way down. It was the hand that needed it", "Sat on a stone on floor one and ate an egg. The dungeon was quieter than the class", "Put an ear on the floor down there. Something was breathing, slowly, and did not mind", "Has drawn the moss from memory. The drawing hangs at home, and people say that it is a very good cloud", "Has asked {0} on floor one who waters the moss. {0} did not know. That has never happened before", "Lost a glove on floor one. Has decided that somebody down there needed it", "Whispered something into a crack in the wall on floor one. Waited for the answer until everybody was called", "Lay down in the moss on floor one, just to try. It was softer than at home. This has not been mentioned at home", "Was the last one on the stairs, coming up, and turned round once. Has not said what for", "Walked in the middle of the row, where nothing can happen. Nothing did. Is a little disappointed", "Has seen the stairs that go further down. They were not allowed to go near. They looked like any other stairs, only longer"];
        string[] gentle = ["Met {1} on the school trip. They looked at each other for a while, and then both had to go", "Has touched {1}, with one finger. The finger has been shown to everybody", "Gave {1} half a sandwich among the moss. The other half was given to it, too, a little later", "Wants {1} as well. The answer was no, and so was the second answer"];
        string[] danger = ["Stood very still behind {0}, while {1} looked at the class for a long time. It went away. Nobody has said anything until the stairs", "Has learned on the school trip how to be a stone, because of {1}. It works", "Was not afraid of {1}. Has told so to everybody, at night too, from the bed of the parents"];
        string[] small = ["{1} stole a sausage from the class. It was voted the best part of the trip", "Chased {1} round a stone on floor one, or it was the other way round"];
        foreach (var k in kids) Live(k, trip.Met switch { "gentle" => k == bold ? gentle : [.. gentle, .. moss], "dangerous" => danger, "small" => [.. small, .. moss], _ => moss }, First(teacher), beast);
        // Some of them have left something down there and will have to go back for it one day.
        foreach (var k in kids) if (!NotesOf(k).Dreams && Rng.Chance(k == bold ? 0.2 : 0.015)) { NotesOf(k).Dreams = true; k.Log(TickCount, "Has decided on the stairs to join the guild one day. The stairs have been told, and nobody else yet"); }
        string text = trip.Met switch
        {
            "dangerous" => Vary([$"The school trip to the moss has met {beast}. {teacher.Name} said \"nobody runs\", and nobody ran. {It.Capital()} looked at {children}, one after the other, and went home. So did they", $"{teacher.Name} and {children} stood in front of {beast} for as long as it takes to say a poem. They know this, because {teacher.Name} said one. All of them are back"]),
            "gentle" => Vary([$"{teacher.Name} has shown {children} the moss on floor one. They have also met {beast}, and {(bold != null ? First(bold) : "one of them")} would like it to be known that it likes bread", $"The class of {teacher.Name} has been down to the moss and sat in a circle around {beast} until it fell asleep. Nobody remembers anything about the moss"]),
            "small" => Vary([$"{teacher.Name} has taken {children} down to look at the moss. {beast.Capital()} came by and stole the lunch. The class has asked whether it can come again next year", $"On the school trip to floor one {beast} was chased by {children}. {teacher.Name} has called it natural history"]),
            _ => Vary([$"{(t.Danger.GetValueOrDefault(1) < 0.5 ? "It has been quiet on floor one for so long that" : "Nobody has screamed on floor one for a whole week, and so")} {teacher.Name} took {children} down to look at the moss. They came back with wet feet and {Number(trip.Count)} different stories", $"{teacher.Name} has shown {children} the moss on floor one. It was there. Everybody is home again", $"{children.Capital()} have walked down to floor one, in a row, and up again, in a row. {teacher.Name} says that the moss was very good this year"]),
        };
        Tell(News("school trip", 2, Importance.Major, Importance.Normal), text, teacher);
        if (teacher.Hp < teacher.MaxHp * 0.5)
        {
            teacher.Log(TickCount, $"Took {children} to the moss and stood between them and {beast}, with a stick. The stick is broken, the arm will be fine, and all of them are at home");
            Happened("teacher hurt", teacher.Name, It);
        }
        else Live(teacher, trip.Met == "dangerous" ? ["Looked {1} in the eye, with {0} children in the back. Has gone to bed at six", "Has told {0} parents that it was a quiet trip. {1} was mentioned later, in passing"]
            : ["Took {0} children down to the moss and counted them every hundred steps. The number was always right. Counted again at night", "Went to floor one with {0} children. Somebody asked whether the dungeon knows that they are here. Has been thinking about it since", "Has shown {0} children the moss. As many came up as went down. That is all one can ask"], Number(trip.Count), beast);
        teacher.Hp = teacher.MaxHp;
        Happened("school trip", teacher.Name, bold?.Name ?? "", beast);
        if (kids.Count == 0) return;
        var other = kids[(int)((uint)trip.Since / 600 % kids.Count)];
        foreach (int parent in new[] { other.MotherId, other.FatherId }) if (t.Folk.Find(c => c.Id == parent) is { } p && InTown(p)) { Live(p, ["Has found moss in all the pockets of {0}, and in one of them something that had to be let out", "Has heard about the moss from {0}, from the beginning, four times", "Stood at the gate when {0} came up, by accident, since noon"], First(other)); break; }
    }

    // ---- One too few ----

    /// <summary>The parents go to the stairs, and the guild goes down them.</summary>
    private void Alarm(Town t, Creature child)
    {
        foreach (var p in Parents(child))
        {
            var n = NotesOf(p);
            (n.WaitsFor, n.WaitsUntil) = (child.Name, TickCount + (SearchDays + 30L) * Def.TicksPerDay);
            p.Log(TickCount, Vary([$"{First(child)} has not come up. Is standing at the stairs with a coat, because it is cold down there", $"Went down eleven steps after {First(child)} before the guards could say anything. They have said it gently"]));
        }
        SendSearchers(t, child);
    }

    private List<Creature> Parents(Creature child) => Creatures.Concat(Town!.Folk).Where(c => c.Alive && (c.Id == child.MotherId || c.Id == child.FatherId)).ToList();

    private void SendSearchers(Town t, Creature child)
    {
        var ready = Creatures.Where(c => c.Alive && InTown(c) && c.Person is { Job: "", Party: null, Wounded: false } p && TickCount >= p.RestUntil && c.Hp > c.MaxHp * 0.6 && c.Energy > c.MaxEnergy * 0.5).OrderByDescending(c => c.TotalLevel).Take(5).ToList();
        if (ready.Count == 0) return;
        var party = new Party { Name = $"The search for {First(child)}", Started = TickCount, Leader = ready[0], TargetFloor = 1, State = PartyState.Travelling, Seeks = child.Id };
        foreach (var c in ready)
        {
            party.Members.Add(c);
            (c.Person!.Party, c.Person.Errand, c.Person.SignedUp) = (party, Errand.None, false);
            c.Log(TickCount, $"Has gone down to look for {child.Name}. Nobody had asked for a reward, so there was no quest");
        }
        t.Parties.Add(party);
        Record(Importance.Normal, ready.Count == 1 ? $"{ready[0].FullName} has gone down to look for {child.Name}, alone and with two lamps" : $"{ready[0].FullName} and {Number(ready.Count - 1)} others have put down their cups and gone to look for {child.Name}", ready[0]);
    }

    /// <summary>Leads those who are looking for somebody small. They go from corner to corner, and call.</summary>
    private bool SearchForChild(Creature c, Party party)
    {
        if (party.Seeks == 0) return false;
        if (Missed is not { } lost || lost.Who.Id != party.Seeks || lost.Guide > 0) { TurnBack(party, "there was nobody left to look for"); return true; }
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } || !Rng.Chance(0.3)) return true;
        int reach = Math.Max(8, 48 - 9 * (int)DaysSince(lost.Since));
        for (int i = 0; i < 20; i++)
        {
            int x = lost.Who.X + Rng.Between(-reach, reach), y = lost.Who.Y + Rng.Between(-reach, reach);
            if (Open(x, y) && FloorOf(y) == FloorOf(lost.Who.Y) && !NearNest(y * W + x) && TravelTo(c, x, y, 20000)) return true;
        }
        return true;
    }

    private void MissingTick(Town t)
    {
        foreach (var lost in LostChildren.ToList())
        {
            if (lost.Given) continue;
            var c = lost.Who;
            if (!c.Alive || !t.Folk.Contains(c)) { LostChildren.Remove(lost); continue; }
            int up = StairsTo(StairTiles.Find(s => s / W < FloorHeight));
            if (InTown(c)) { ComesHome(t, lost, null); continue; }
            if (Rock[c.Y * W + c.X]) SetDown(c, up);
            (c.Energy, c.Hp) = (c.MaxEnergy, c.MaxHp);
            if (lost.Guide > 0)
            {
                var guide = ById(lost.Guide);
                if (guide == null || Dist(guide, c) > 26 && !InTown(guide) || TickCount - lost.GuideSince > 3L * Def.TicksPerDay)
                {
                    c.Log(TickCount, guide == null ? "The one who knew the way is not there any more. Has sat down again" : "Could not keep up, and sat down");
                    lost.Guide = 0;
                    continue;
                }
                if (Dist(c.X, c.Y, up % W, up / W) <= 4 || InTown(guide)) { ComesHome(t, lost, guide); continue; }
                if (Dist(c, guide) > 1) Shuffle(c, guide.Y * W + guide.X);
                if (Dist(c, guide) > 4) Shuffle(c, guide.Y * W + guide.X);
                if (guide.Person != null) continue; // knows the way
                (guide.Energy, guide.ShelterUntil) = (Math.Max(guide.Energy, guide.MaxEnergy * 0.95), Math.Max(guide.ShelterUntil, TickCount + 60));
                if (guide.Hidden) LeaveBurrow(guide);
                if (Dist(c, guide) > 6) { if (guide.Goal == Goal.Travel) SetGoal(guide, Goal.Rest); }
                else if (guide.Goal is not (Goal.Flee or Goal.Fight)) TravelTo(guide, up % W, up / W, 60000);
                continue;
            }
            // Sits, listens, and goes on a little.
            int here = c.Y * W + c.X;
            if (lost.Spot >= 0 && lost.Spot != here) Shuffle(c, lost.Spot);
            else
            {
                c.Goal = Goal.Rest;
                if (Rng.Chance(0.006))
                    for (int i = 0; i < 10; i++)
                    {
                        int x = c.X + Rng.Between(-9, 9), y = c.Y + Rng.Between(-9, 9);
                        if (Open(x, y) && FloorOf(y) == FloorOf(c.Y) && _link[y * W + x] == 0 && CanSee(c.X, c.Y, x, y)) { lost.Spot = y * W + x; break; }
                    }
            }
            if (TickCount % 30 == 0) SomebodyComes(lost);
        }
    }

    /// <summary>Somebody finds the child: a member of the guild at once, everybody else if it wants to be found by them.</summary>
    private void SomebodyComes(LostChild lost)
    {
        var c = lost.Who;
        Creature? best = null;
        double most = 0;
        foreach (var o in Creatures)
        {
            if (!o.Alive || o.Hidden || Dist(o, c) > 7 || o.Colony != null || o.EvolvingTo != null || o.Captor != null || o.SealedUntil > 0 || o.IsKeeper || o.IsGuardian || o.Shop != null || o.Species.Rooted || o.Species.Worm || o.Species.Mimic || o.Species.Collects || o.Species.TakesToll || o.Species.Book || o.Species.BoundToMana > 0 || o.Species.Untouchable || o.Pregnant || o.Duel != null || o.Raid != null || o.Oath != null || !o.Adult) continue;
            if (o.Person != null ? o.Person.Wounded || o.Person.Party == null : o.Mind < 4 || DaysSince(lost.Since) < 0.25) continue;
            if (!CanSee(c.X, c.Y, o.X, o.Y)) continue;
            double score = o.Person != null ? 100 : o.Mind + (o.Notable ? 5 : 0);
            if (score > most) (best, most) = (o, score);
        }
        if (best == null || !Rng.Chance(best.Person != null ? 0.12 : 0.05 + 0.004 * Math.Min(20, best.Mind))) return;
        (lost.Guide, lost.GuideSince) = (best.Id, TickCount);
        if (best.Person != null)
        {
            c.Log(TickCount, $"Heard somebody call, and did not answer, because it could have been anybody. It was {best.Name}");
            if (best.Person.Party is { } party) TurnBack(party, $"{First(c)} was found");
            return;
        }
        SetGoal(best, Goal.Rest);
        best.Target = null;
        c.Log(TickCount, Vary([$"{A(best.Kind.ToLowerInvariant()).Capital()} sat down opposite and looked, for a long time. Then it stood up, went a few steps, and turned round", $"Was found by {A(best.Kind.ToLowerInvariant())}. It smelled of the deep, and it was warm. Has decided to go with it"]));
        best.Log(TickCount, Vary([$"Found somebody small between the stones. It cried in a way that is the same in every language", "Has found one of the small ones, all alone. It could have been dinner. Nobody will ever know why it was not"]));
    }

    private void ComesHome(Town t, LostChild lost, Creature? guide)
    {
        var c = lost.Who;
        LostChildren.Remove(lost);
        Dismiss(t, c);
        ChildrenFound++;
        int days = Math.Max(1, (int)Math.Round(DaysSince(lost.Since)));
        string nights = DaysSince(lost.Since) < 0.6 ? "a few hours" : days == 1 ? "one night" : $"{Number(days)} nights";
        foreach (var p in Parents(c))
        {
            NotesOf(p).WaitsFor = "";
            p.Log(TickCount, Vary([$"{First(c)} came up the stairs after {nights}, dirty and hungry, and asked what was for supper", $"{First(c)} is back. Has not let go of the sleeve since then, and nobody has mentioned it"]));
            if (guide != null) Remember(p, guide, 1, Cause.Saved, "the dark");
        }
        if (guide == null) { Tell(Importance.Major, $"{c.Name} has come up the stairs again, after {nights}, alone, and has not said how", c); return; }
        Remember(c, guide, 1, Cause.Saved, "the dark");
        if (guide.Person != null)
        {
            GainFame(guide, 8);
            Record(News("child found", 4, Importance.Major), $"{guide.FullName} has carried {c.Name} up the stairs after {nights}. {t.Name} has rung the bell, the small one, so that nobody wakes up", guide);
            c.Log(TickCount, $"Was carried up the stairs by {guide.Name}, asleep. Does not believe that it was longer than an afternoon");
        }
        else
        {
            guide.PeopleSaved++;
            Remember(guide, c, 1, Cause.Bread);
            MakeNotable(guide, "has brought a child back to the stairs", quiet: true);
            string kind = A(guide.Kind.ToLowerInvariant());
            Record(News("child brought", 4, Importance.Historic, Importance.Major), Vary([
                $"After {nights} {c.Name} stood at the foot of the stairs, holding on to {guide.FullName}, {kind}. The guards had their hands on their swords. Then it turned round and went back into the dark, and nobody followed it",
                $"{guide.FullName}, {kind}, has brought {c.Name} back to the stairs after {nights}. It sat down at a distance until the mother of somebody, not even the right one, had said thank you"]), guide);
            c.Log(TickCount, $"Was brought home by {guide.FullName}, {kind}. It has let nobody else come near, not even the bats. Leaves a plate at the stairs in the evening now");
        }
        Happened("child found", c.Name, guide.Name, guide.Person != null ? "" : A(guide.Kind.ToLowerInvariant()));
        if (FindByName(lost.Teacher) is { } teacher) teacher.Log(TickCount, $"{First(c)} is back. Has counted the class again, and it is right now");
    }

    private Creature? FindByName(string name) => Town?.Folk.Find(c => c.Name == name);

    private void MissingDay()
    {
        if (Town is not { Plan: not null } t) return;
        foreach (var lost in LostChildren.ToList())
        {
            var c = lost.Who;
            if (lost.Given) { GrownBack(t, lost); continue; }
            if (DaysSince(lost.Since) < SearchDays) { if (!t.Parties.Exists(p => p.Seeks == c.Id) && lost.Guide == 0) SendSearchers(t, c); continue; }
            if (lost.Guide > 0) continue;
            // It is not known what has become of the child, and nobody pretends to know.
            t.Folk.Remove(c);
            (c.DeathTick, c.Departed) = (TickCount, true); // not here, and nobody says more than that
            lost.Given = true;
            c.Person!.Home = null;
            // Somebody down there has a mind, a fire and a place beside it.
            var host = Creatures.Where(o => o.Alive && o.Person == null && o.Colony == null && o.Mind >= 7 && !o.Species.Undead && FloorNumber(FloorOf(o.Y)) is 1 or 2).MaxBy(o => o.Personality.Sociability + (o.Children > 0 ? 0.5 : 0));
            if (host != null && Rng.Chance(0.75)) (lost.With, lost.BackAt) = (Many(host.Species), TickCount + Rng.Between(2 * Def.DaysPerYear, 6 * Def.DaysPerYear) * (long)Def.TicksPerDay);
            Record(News("child gone", 3, Importance.Historic, Importance.Major), $"The search for {c.Name} is over. Nothing was found, no shoe and no trace, and the guild has written \"not found\" and not another word. A lamp stands at the top of the stairs now. Nobody has said who fills it, and it is always full", c);
            foreach (var p in Parents(c)) { NotesOf(p).WaitsFor = ""; p.Log(TickCount, $"They have stopped looking for {First(c)}. Has put a lamp at the stairs, and the bed stays made"); }
            Happened("child gone", c.Name);
        }
    }

    /// <summary>Years later somebody comes up the stairs whom nobody has seen go down.</summary>
    private void GrownBack(Town t, LostChild lost)
    {
        if (lost.BackAt == 0) { if (DaysSince(lost.Since) > 12 * Def.DaysPerYear) LostChildren.Remove(lost); return; }
        if (TickCount < lost.BackAt || StampedeNow) return;
        LostChildren.Remove(lost);
        var c = lost.Who;
        (c.DeathTick, c.Departed) = (-1, false);
        SetDown(c, GateFront(t));
        Settle(c);
        c.Person!.Job = c.Adult ? "villager" : "child";
        t.Folk.Add(c);
        var parents = Parents(c);
        c.Person.Home = parents.Select(p => p.Person!.Home).FirstOrDefault(h => h != null) ?? t.Buildings.Find(b => b is { Kind: "house", State: BuildingState.Standing } && b.Family == c.Person.Family);
        Dismiss(t, c);
        ChildrenFound++;
        int years = Math.Max(1, YearsSince(lost.Since));
        Record(Importance.Historic, $"{c.Name} has come up the stairs, {Years(years)} after the school trip, taller than anybody had thought and with a bag made of something. The {lost.With} had been kind, and had talked about the stairs only when they were asked. The lamp was still burning{(parents.Count == 0 ? ". There was nobody left who had lit it" : "")}", c);
        c.Log(TickCount, $"Has come home from the {lost.With}. Eats with the hands, sleeps on the floor, and laughs at jokes that nobody else in {t.Name} understands");
        foreach (var p in parents) p.Log(TickCount, $"{First(c)} has come home. The bed was made. It is much too short now");
        NotesOf(c).Known = "who grew up down there";
        Happened("child returned", c.Name, lost.With);
    }
}
