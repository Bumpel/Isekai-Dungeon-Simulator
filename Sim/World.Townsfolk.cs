namespace IsekaiSim;

/// <summary>
/// The people of the town and their days. They marry, have children, learn a trade, grow old and are buried. They live in Town.Folk and
/// not in Creatures, so the dungeon never counts them as prey, visitors or population, and nobody has to look for them all the time.
/// A child can leave this list and become an adventurer, and an adventurer who has had enough can settle down.
/// </summary>
public sealed partial class World
{
    private const int MorningHour = 6;
    private static int MostFolk(Town t) => Math.Min(240, 10 + t.Homes * 12 / 5);
    private const double OldAge = 0.78; // share of a life after which one stops working

    /// <summary>0 to 24. A new day of the calendar begins at six in the morning.</summary>
    public double Hour => (TickCount % Def.TicksPerDay * 24.0 / Def.TicksPerDay + MorningHour) % 24;
    /// <summary>0 to 1: spring, summer, autumn, winter.</summary>
    public double YearPart => Day % Def.DaysPerYear / Def.DaysPerYear;
    /// <summary>0 spring, 1 summer, 2 autumn, 3 winter.</summary>
    public int Season => (int)(YearPart * 4);

    /// <summary>Everyone who can be clicked, whether they belong to the dungeon or to the town.</summary>
    public Creature? FindCreature(int id) => Creatures.Find(c => c.Id == id) ?? Town?.Folk.Find(c => c.Id == id);
    public IEnumerable<Creature> Residents(Town t, Building b) => t.Folk.Where(c => c.Person!.Home == b);
    private JobDef? JobOf(PersonInfo p) => Content.Jobs.Find(j => j.Id == p.Job);

    /// <summary>Ticks for one step of a citizen.</summary>
    public static int PaceOf(Creature c) => c.Person!.Follows != null || c.Person.Place == "class" ? 2 : c.Person.Job == "elder" ? 5 : 3;

    private void TownTick()
    {
        if (Town is not { Plan: not null } t) return;
        TripTick(t);
        foreach (var c in t.Folk)
        {
            if (AwayWithClass(c)) continue;
            long at = TickCount + c.Id;
            if (at % 20 == 0) FolkThink(t, c);
            if (at % PaceOf(c) == 0) FolkMove(t, c);
        }
        RestingGuild(t);
        for (int i = 0; i < t.Animals.Count; i++) if ((TickCount + i * 3) % 4 == 0) AnimalMove(t, t.Animals[i]);
        if (TickCount % Math.Max(1, Def.TicksPerDay / 24) != 0) return;
        foreach (var c in t.Folk.Where(c => !c.Alive).ToList()) { LetGo(c); t.Folk.Remove(c); } // those who have left on the road
        TownHour(t);
    }

    // ---- Where to go ----

    private string PlaceNow(Town t, Creature c)
    {
        var p = c.Person!;
        if (p.Leaves) return "road";
        if (StampedeNow) return "home";
        if (p.Follows is { Alive: true } hero && TickCount < p.FollowsUntil && InTown(hero)) return "hero";
        p.Follows = null;
        if (Trip != null && OnTrip(c)) return "class";
        bool watch = p.Job is "guard" or "night_guard";
        if (t.Gathering is { } g && TickCount >= g.From && TickCount < g.Until && !watch && (c.Id * 7 + g.From) % 10 < 7) return g.Place;
        // The evening belongs to whoever has not come up.
        if (Hour is >= 17 and < 20 && !watch && _lives.TryGetValue(c.Id, out var life) && life.WaitsFor != "") return "gate";
        if (JobOf(p) is not { } job) return "square";
        // Not everyone gets up at the same minute.
        string place = job.Hours[(int)((Hour + (c.Id % 11 - 5) * 0.18 + 24) % 24)];
        if (place != "work") return place;
        return job.Works switch
        {
            "fields" when Season == 3 => ((c.Id + (int)Hour / 2) % 3) switch { 0 => "home", 1 => "square", _ => "grove" }, // nothing to do out there in winter
            "site" when !t.Buildings.Exists(b => b.Work != BuildingWork.None) => t.Buildings.Exists(b => b.Kind == "carpenter" && b.Usable) && (int)Hour % 4 < 2 ? "building" : "grove",
            var works => works,
        };
    }

    private void FolkThink(Town t, Creature c)
    {
        var p = c.Person!;
        if (!c.Alive) return;
        if (!InTown(c))
        {
            // Carried away by some god. The way home takes a while.
            if (!Rng.Chance(0.02)) return;
            int gate = GateFront(t);
            (c.X, c.Y, c.PrevX, c.PrevY) = (gate % W, gate / W, gate % W, gate / W);
            c.Log(TickCount, "Found the way out of the dungeon, pale and silent");
        }
        string place = PlaceNow(t, c);
        if (p.Place == "home" && !Night && p.StayUntil > TickCount + 80) p.StayUntil = TickCount + 20; // good morning
        if (place == p.Place && p.Spot >= 0 && !Rock[p.Spot] && (p.StayUntil < 0 || TickCount < p.StayUntil)) return;
        p.Place = place;
        (p.Anchor, p.Spot) = SpotFor(t, c, place);
        p.StayUntil = Travelling;
    }

    /// <summary>Values of StayUntil for those who have not arrived yet.</summary>
    private const long Travelling = -1, Straight = -2, ToAnchor = -3;

    private bool Night => Hour is >= 21.5 or < 5;

    private void FolkMove(Town t, Creature c)
    {
        var p = c.Person!;
        int here = c.Y * W + c.X;
        if (p.Spot < 0 || !InTown(c)) return;
        if (here == p.Spot)
        {
            if (p.StayUntil >= 0) return;
            if (p.Leaves) { (c.DeathTick, c.Departed) = (TickCount, true); return; } // gone, but not dead
            p.StayUntil = TickCount + p.Place switch { "home" => Night ? Rng.Between(80, 200) : Rng.Between(30, 80), "hero" => 8, "play" => Rng.Between(4, 30), "patrol" or "stroll" => Rng.Between(10, 40), "temple" or "graveyard" => Rng.Between(50, 120), var spot when Feast is { Begun: true } && t.Gathering is { } g && g.Place == spot && TickCount < g.Until => Rng.Between(60, 160), _ => Rng.Between(25, 90) };
            c.Goal = p.Place == "home" && Night ? Goal.Rest : JobOf(p) is { } j && (j.Works == p.Place || p.Place == "building") ? Goal.Work : Goal.Idle;
            return;
        }
        // First along the streets, and straight to the spot from where it can be seen. If something is in the way after all, the anchor
        // itself has to be reached first.
        int next = -1;
        if (p.StayUntil == Travelling && WaysTo(p.Anchor)[here] <= 10 && CanSee(c.X, c.Y, p.Spot % W, p.Spot / W) || p.StayUntil == ToAnchor && here == p.Anchor) p.StayUntil = Straight;
        if (p.StayUntil == Straight && (next = StepNear(here, p.Spot, c.Id)) < 0) p.StayUntil = ToAnchor;
        if (next < 0 && here != p.Anchor) next = StepAlong(here, p.Anchor, c.Id);
        if (next < 0) { (p.Spot, p.StayUntil) = (here, TickCount + 30); return; } // cannot be reached: something else then
        if (p.Resident)
        {
            (c.PrevX, c.PrevY, c.X, c.Y, c.LastMoveTick) = (c.X, c.Y, next % W, next / W, TickCount);
            c.Goal = Goal.Travel;
        }
        else MoveTo(c, next % W, next / W);
    }

    /// <summary>One step straight towards a place in sight.</summary>
    private int StepNear(int from, int to, int taste)
    {
        int tx = to % W, ty = to / W, best = -1, least = Far(from);
        int Far(int i) => (i % W - tx) * (i % W - tx) + (i / W - ty) * (i / W - ty);
        for (int k = 0; k < 8; k++)
        {
            var (dx, dy) = Dirs[(k + taste) % 8];
            int i = from + dy * W + dx;
            if (!Rock[i] && Far(i) < least) (best, least) = (i, Far(i));
        }
        return best;
    }

    // ---- Ways along the streets ----

    /// <summary>For the places people walk to: how far every tile of the town is from there. Made when it is needed, thrown away when the town changes.</summary>
    [NotSaved] private Dictionary<int, ushort[]>? _ways;
    [NotSaved] private List<int>[]? _rings;
    /// <summary>Called before saving. A loaded world has to look for its ways again, so this one does it too. Otherwise somebody who still knows an old way would take another step.</summary>
    internal void ForgetWays() => _ways?.Clear();

    /// <summary>Costs of a step. People prefer streets, even if they are a little longer.</summary>
    private static int StepCost(int ground) => ground switch { Ground.Path or Ground.Cobble or Ground.Bridge or Ground.Wood => 2, Ground.Sand => 4, Ground.Field or Ground.Garden => 8, _ => 5 };

    private ushort[] WaysTo(int goal)
    {
        _ways ??= [];
        if (_ways.TryGetValue(goal, out var ways)) return ways;
        if (_ways.Count > 160) _ways.Clear();
        _ways[goal] = ways = new ushort[W * FloorHeight];
        Array.Fill(ways, ushort.MaxValue);
        // Dijkstra with small whole numbers: one list for each distance, used in turn.
        const int most = 16;
        _rings ??= Enumerable.Range(0, most).Select(_ => new List<int>()).ToArray();
        foreach (var r in _rings) r.Clear();
        ways[goal] = 0;
        _rings[0].Add(goal);
        for (int far = 0, waiting = 1; waiting > 0; far++)
        {
            var ring = _rings[far % most];
            for (int k = 0; k < ring.Count; k++)
            {
                int i = ring[k];
                waiting--;
                if (ways[i] != far) continue; // a shorter way was found meanwhile
                int cost = StepCost(Surface[i]);
                for (int d = 0; d < 8; d++)
                {
                    int n = i + Dirs[d].Y * W + Dirs[d].X;
                    if (n < 0 || n >= ways.Length || Rock[n]) continue;
                    int there = far + (d < 4 ? cost : cost + cost / 2);
                    if (there >= ways[n]) continue;
                    ways[n] = (ushort)there;
                    _rings[there % most].Add(n);
                    waiting++;
                }
            }
            ring.Clear();
        }
        return ways;
    }

    private int StepAlong(int from, int goal, int taste)
    {
        var ways = WaysTo(goal);
        int best = -1, least = ways[from];
        for (int k = 0; k < 8; k++)
        {
            var (dx, dy) = Dirs[(k + taste) % 8];
            int i = from + dy * W + dx;
            if (i < 0 || i >= ways.Length || Rock[i] || ways[i] >= least) continue;
            (best, least) = (i, ways[i]);
        }
        return best;
    }

    /// <summary>For those who follow a path, such as adventurers: the way along the streets to a place.</summary>
    private bool WalkTo(Creature c, int anchor, int spot)
    {
        int here = c.Y * W + c.X;
        var way = new List<int>();
        for (int at = here; at != anchor && way.Count < 600;)
        {
            at = StepAlong(at, anchor, c.Id);
            if (at < 0) return false;
            way.Add(at);
        }
        if (spot != anchor && FindPath(anchor % W, anchor / W, spot % W, spot / W, 400) is { } end) { end.Reverse(); way.AddRange(end); }
        if (way.Count == 0) return false;
        way.Reverse();
        SetGoal(c, Goal.Travel);
        c.Path = way;
        return true;
    }

    // ---- Places ----

    private static int DoorStep(Town t, Building b, int w) => (b.DoorY + 1) * w + b.DoorX;

    /// <summary>In front of the fence around the stairs, on the side of the street.</summary>
    private int GateFront(Town t)
    {
        var (plan, side) = (t.Plan!, Math.Sign(t.Plan!.Square.MiddleX - t.Plan.GateX));
        return plan.GateY * W + plan.GateX + (plan.Mouth.W > 0 ? 4 : 2) * (side == 0 ? 1 : side);
    }

    private (int Anchor, int Spot) SpotFor(Town t, Creature c, string place)
    {
        var (p, plan) = (c.Person!, t.Plan!);
        int square = (plan.Square.Y + 2) * W + plan.Square.MiddleX;
        (int, int) In(Building? b)
        {
            if (b is not { Usable: true }) return In2(t.Buildings.Find(o => o.Kind == "inn"));
            return In2(b);
        }
        (int, int) In2(Building? b) => b == null ? (square, square) : ((b.DoorY - 1) * W + b.DoorX, Rng.Between(b.Y + 1, b.Y + b.H - 2) * W + Rng.Between(b.X + 1, b.X + b.W - 2));
        (int, int) Around(int anchor, int reach)
        {
            for (int i = 0; i < 12; i++)
            {
                int x = anchor % W + Rng.Between(-reach, reach), y = anchor / W + Rng.Between(-reach, reach);
                if (InPlan(x, y) && !Rock[y * W + x] && Surface[y * W + x] != Ground.Wood && CanSee(anchor % W, anchor / W, x, y)) return (anchor, y * W + x);
            }
            return (anchor, anchor);
        }
        (int, int) Within(Area a)
        {
            if (a.W == 0) return (square, square);
            int middle = Nearest(a.MiddleY * W + a.MiddleX);
            for (int i = 0; i < 12; i++)
            {
                int x = Rng.Between(a.X, a.X + a.W - 1), y = Rng.Between(a.Y, a.Y + a.H - 1);
                if (InPlan(x, y) && !Rock[y * W + x] && CanSee(middle % W, middle / W, x, y)) return (middle, y * W + x);
            }
            return (middle, middle);
        }
        // Only some of the streets are walked to, so that not too many ways have to be remembered.
        int SomeStreet() { for (int i = 0; i < 20; i++) { int k = plan.Streets[Rng.Next(plan.Streets.Count / 29) * 29]; if (IsStreet(Surface[k]) && !Rock[k]) return k; } return square; }
        switch (place)
        {
            case "home": return In(p.Home);
            case "square": return Within(plan.Square);
            case "graveyard":
                if (t.Gathering?.Place == "graveyard" && t.Graves.Count > 0) { var g = t.Graves[^1]; int by = Nearest(plan.Graveyard.MiddleY * W + plan.Graveyard.MiddleX), at = Nearest((g.Y + 1) * W + g.X); return (by, Around(at, 2).Item2); }
                return Within(plan.Graveyard);
            case "yard": return plan.Yard.W > 0 ? Within(plan.Yard) : (square, square);
            case "well": return t.Things.Find(o => o.Kind is "well" or "fountain") is { } well ? (square, Around(Nearest((well.Y + 1) * W + well.X), 1).Item2) : Within(plan.Square);
            case "board": return t.Things.Find(o => o.Kind == "notice_board") is { } board ? Around(Nearest((board.Y + 1) * W + board.X), 1) : Within(plan.Square);
            case "fields" when t.Fields.Count > 0:
                // Everyone works on one of the fields that are nearest to their home.
                int hx = p.Home?.DoorX ?? plan.Square.MiddleX, hy = p.Home?.DoorY ?? plan.Square.MiddleY;
                return Within(t.Fields.OrderBy(f => Dist(f.Area.MiddleX, f.Area.MiddleY, hx, hy)).ElementAt(c.Id % (1 + t.Fields.Count / 2)).Area);
            case "stall":
                var stalls = t.Things.Where(IsStall).ToList();
                if (stalls.Count == 0) return Within(plan.Square);
                var mine = stalls[t.Folk.Where(o => o.Person!.Job == p.Job).TakeWhile(o => o != c).Count() % stalls.Count];
                int beside = mine.Y * W + mine.X + (Rng.Chance(0.6) ? -1 : 2);
                return (square, Nearest(Rng.Chance(0.75) ? beside : (mine.Y + 1) * W + mine.X + Rng.Next(2)));
            case "site":
                if (t.Buildings.Where(b => b.Work != BuildingWork.None).ToList() is not { Count: > 0 } sites) return In(p.Home);
                var site = sites[c.Id % sites.Count];
                var rim = Rim(new Area(site.X - 1, site.Y - 1, site.W + 2, site.H + 2)).Where(r => InPlan(r.X, r.Y) && !Rock[r.Y * W + r.X]).ToList();
                var (rx, ry) = rim.Count > 0 ? Rng.Pick(rim) : (site.DoorX, site.DoorY + 1);
                // Along the front most of the time, where one can see them.
                return (Nearest(DoorStep(t, site, W)), Rng.Chance(0.6) ? Nearest(DoorStep(t, site, W) + Rng.Between(-2, 2)) : ry * W + rx);
            case "gate": case "class":
                int front = GateFront(t);
                if (p.Job is not ("guard" or "night_guard")) return Around(Nearest(front), t.Gathering?.Place == "gate" ? 6 : 3); // those who wait, and those who come with a lamp
                return (Nearest(front), Nearest(front + (c.Id % 2 == 0 ? -W : 2 * W) + Rng.Between(-1, 1)));
            case "patrol": case "stroll": { int k = SomeStreet(); return (k, k); }
            case "water":
                for (int i = 0; i < 20 && plan.Water.Count > 12; i++)
                {
                    int k = plan.Water[Rng.Next(plan.Water.Count / 13) * 13];
                    foreach (var (dx, dy) in Dirs) if (!Rock[k + dy * W + dx] && WaysTo(square)[k + dy * W + dx] < 260) return (k + dy * W + dx, k + dy * W + dx);
                }
                return Around(SomeStreet(), 2);
            case "grove":
                for (int i = 0; i < 60; i++)
                {
                    int k = Rng.Next(W * FloorHeight);
                    if (Rock[k] || Surface[k] != Ground.Grass || WaysTo(square)[k] > 330) continue;
                    foreach (var (dx, dy) in Dirs) if (Surface[k + dy * W + dx] == Ground.Tree) return (k, k);
                }
                return Around(SomeStreet(), 3);
            case "play":
                int day = (int)(TickCount / 150) % 5; // the crowd moves on together
                int where = day switch { 0 or 1 => square, 2 => Nearest(plan.Yard.W > 0 ? (plan.Yard.Y + plan.Yard.H) * W + plan.Yard.MiddleX : square), 3 => Nearest(GateFront(t)), _ => p.Home is { } h ? Nearest(DoorStep(t, h, W)) : square };
                return Around(where, 5);
            case "hero": return p.Follows is { } hero ? Around(Nearest(hero.Y * W + hero.X), 1) is var (_, near) ? (near, near) : (square, square) : (square, square);
            case "road": { int k = Nearest(plan.EntryY * W + plan.EntryX); return (k, k); }
            case "building":
                var work = t.Buildings.Find(b => b.Usable && DefOf(b)?.Job == p.Job);
                if (work == null) return Within(plan.Square);
                // Now and then they stand in front of the door and look who is coming.
                return Rng.Chance(0.25) && !Night ? Around(Nearest(DoorStep(t, work, W)), 1) : In2(work);
            default: return t.Buildings.Find(b => b.Kind == place) is { } house ? In(house) : Within(plan.Square);
        }
    }

    private int Nearest(int tile)
    {
        if (!Rock[tile]) return tile;
        for (int r = 1; r < 14; r++) foreach (var (x, y) in Rim(new Area(tile % W - r, tile / W - r, 2 * r + 1, 2 * r + 1))) if (InPlan(x, y) && !Rock[y * W + x]) return y * W + x;
        return Town!.Plan!.GateY * W + Town.Plan.GateX;
    }

    /// <summary>What a citizen is doing, for the player.</summary>
    public string DoingInTown(Creature c)
    {
        if (c.Person is not { } p || Town == null) return "";
        string place = p.Place switch
        {
            "home" => "home", "road" => "somewhere else, for good", "hero" => p.Follows?.Name ?? "a hero", "site" => "the building site", "building" => "work", "fields" => "the fields", "stall" => "the market stall",
            "gate" => "the gate of the dungeon", "water" => "the water", "grove" => "the edge of the forest", "yard" => "the training yard", "board" => "the notice board", "play" => "the other children", "stroll" or "patrol" => "the streets", "" => "town",
            var other when Town.Buildings.Find(b => b.Kind == other) is { } house => NameOf(house) is var called && called.StartsWith("The ") ? $"the {called[4..]}" : $"the {called}",
            var other => $"the {other}",
        };
        bool watch = p.Job is "guard" or "night_guard";
        if (p.StayUntil >= 0 && !watch && p.Place != "home" && Town.Gathering is { } crowd && crowd.Place == p.Place && TickCount >= crowd.From && TickCount < crowd.Until) return crowd.Reason.Capital();
        if (p.Place == "gate" && !watch) return p.StayUntil < 0 ? "On the way to the stairs" : _lives.TryGetValue(c.Id, out var life) && life.WaitsFor != "" ? $"Waiting for {life.WaitsFor.Split(' ')[0]} at the stairs" : "Standing at the stairs";
        if (p.StayUntil < 0) return p.Place switch { "hero" => $"Running after {place}", "patrol" => "On patrol", "stroll" => "Taking a walk", "road" => $"Moving {place}", "home" => "On the way home", _ => $"On the way to {place}" };
        return p.Place switch
        {
            "home" => Night ? "Asleep at home" : "At home", "patrol" => "On patrol", "stroll" => "Taking a walk", "play" => "Playing", "hero" => $"Admiring {place}", "site" => "Building", "fields" => "Working in the fields", "grove" => "Cutting wood", "stall" => "Selling at the market stall",
            "gate" => "Guarding the gate of the dungeon", "building" => "At work", "graveyard" => "Visiting the graves", "inn" => "Eating at the inn", "temple" => "Praying at the temple", _ => $"At {place}",
        };
    }

    // ---- Adventurers in town ----

    /// <summary>What members of the guild do until a party leaves: train, read the board, drink, or look what the smith has made.</summary>
    private void SpendTime(Creature c, PersonInfo p)
    {
        if (Town is not { Plan: not null } t) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return; }
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
        if (TickCount < p.StayUntil) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return; }
        double roll = Rng.NextDouble(), evening = Hour is > 17 or < 6 ? 0.3 : 0;
        // Whoever has a family here sleeps at home.
        // Everybody has a place where the others are of the same kind.
        var hall = Night || !Rng.Chance(0.35) ? null : t.Buildings.Find(b => b is { State: BuildingState.Standing, Stage: > 0 } && DefOf(b) is { } d && BelongsTo(d, c));
        p.Place = hall != null ? hall.Kind : Night ? p.Home is { State: BuildingState.Standing } h && t.Buildings.Contains(h) ? "home" : "inn" : roll < 0.25 ? "guild" : roll < 0.4 ? "board" : roll < 0.65 - evening ? "yard" : roll < 0.75 ? "square" : roll < 0.95 ? "inn" : "smithy";
        var (anchor, spot) = SpotFor(t, c, p.Place);
        WalkTo(c, anchor, spot);
        p.StayUntil = TickCount + (c.Path?.Count ?? 0) * 3 + Rng.Between(60, 160);
    }

    /// <summary>Somebody comes home from the depths. The children have been waiting for this.</summary>
    private void GreetHero(Creature hero, bool triumph)
    {
        if (Town is not { Plan: not null } t) return;
        ComesUpAtFeast(hero);
        foreach (var c in t.Folk)
            if (c.Person!.Job == "child" && c.Person.Follows == null && !Night && Dist(c, hero) < 45 && Rng.Chance(0.6)) { (c.Person.Follows, c.Person.FollowsUntil, c.Person.StayUntil) = (hero, TickCount + 260, 0); RanAfter(c, hero); }
        if (triumph && (t.Gathering == null || t.Gathering.Until < TickCount)) t.Gathering = new Gathering { Place = "square", Reason = $"celebrates {hero.Name}", From = TickCount, Until = TickCount + Def.TicksPerDay / 6 };
    }

    // ---- Families ----

    private string FirstName(SpeciesDef s) => Content.Names.TryGetValue(s.NameList, out var n) ? Rng.Pick(n.Start) + Rng.Pick(n.End) : s.Name;
    private string FamilyName() => Content.Names.TryGetValue("family", out var n) ? Rng.Pick(n.Start) + Rng.Pick(n.End) : "Nobody";

    private SpeciesDef? SomePeople()
    {
        SpeciesDef? race = null;
        double total = 0;
        foreach (var s in Content.Species.Where(s => s.Lineage == "people" && s.Tier == 0 && s.ArrivalWeight > 0)) { total += s.ArrivalWeight; if (Rng.Chance(s.ArrivalWeight / total)) race = s; }
        return race;
    }

    /// <param name="age">1 is just grown up. Below that it is a child.</param>
    private Creature NewCitizen(Town t, SpeciesDef race, int tile, double age, bool female, string family, Building? home, string job)
    {
        var c = Create(race, tile % W, tile / W);
        c.Female = female;
        c.Name = $"{FirstName(race)} {family}";
        (c.Genes, c.Personality) = (Genes.Random(Rng), Personality.Random(Rng));
        c.BirthTick = TickCount - (long)(race.MaturityDays * age * Def.TicksPerDay);
        c.Person = new PersonInfo { Job = job, Resident = true, Family = family, Home = home };
        Settle(c);
        t.Folk.Add(c);
        return c;
    }

    private void Settle(Creature c)
    {
        UpdateAge(c);
        (c.Hp, c.Mp, c.Energy) = (c.MaxHp, c.MaxMp, c.MaxEnergy);
    }

    private void Child(Creature c, Creature mother, Creature? father)
    {
        (c.MotherId, c.MotherName) = (mother.Id, mother.FullName);
        mother.Children++;
        if (father != null) { (c.FatherId, c.FatherName) = (father.Id, father.FullName); father.Children++; }
        c.Genes = Genes.Mix(mother.Genes, (father ?? mother).Genes, Rng);
        c.Personality = Personality.Mix(mother.Personality, (father ?? mother).Personality, Rng);
        c.Generation = Math.Max(mother.Generation, father?.Generation ?? 1) + 1;
        Settle(c);
    }

    private static void Wed(Creature a, Creature b) => (a.Person!.Spouse, b.Person!.Spouse) = (b, a);

    /// <summary>Somebody takes over an empty house: a couple that still lives with its parents, somebody without a home, or a family from far away.</summary>
    private void MoveIn(Town t, Building b, bool atOnce = false)
    {
        (b.State, b.Changed) = (BuildingState.Standing, TickCount);
        bool OwnRoof(Creature c) => c.Person!.Home is { Kind: "house" } h && !Residents(t, h).Any(o => o != c && o != c.Person.Spouse && o.Adult && o.BirthTick < c.BirthTick && o.Person!.Family == c.Person.Family);
        var first = atOnce ? null : t.Folk.Find(c => c.Adult && !c.Person!.Leaves && c.Person.Job != "elder" && (c.Person.Home == null || c.Person.Spouse is { Person.Resident: true } && !OwnRoof(c)));
        if (first != null)
        {
            var with = t.Folk.Where(c => c == first || c == first.Person!.Spouse || !c.Adult && (c.MotherId == first.Id || c.FatherId == first.Id)).ToList();
            foreach (var c in with) c.Person!.Home = b;
            b.Family = first.Person!.Family;
            b.Story.Add((TickCount, $"{first.Name} moves in"));
            MovedHouse(t, with, b);
            TownChanged();
            return;
        }
        if (SomePeople() is not { } race) return;
        int room = MostFolk(t) - t.Folk.Count, entry = Nearest(t.Plan!.EntryY * W + t.Plan.EntryX), at = atOnce ? (b.DoorY - 1) * W + b.DoorX : entry;
        string family = FamilyName();
        while (t.Buildings.Exists(o => o.Family == family) && Rng.Chance(0.95)) family = FamilyName();
        b.Family = family;
        double age = Rng.Range(1.15, 2.2);
        var she = NewCitizen(t, race, at, age, true, family, b, "villager");
        if (room > 1 && Rng.Chance(0.85))
        {
            var he = NewCitizen(t, race, at, age * Rng.Range(0.95, 1.2), false, family, b, "villager");
            Wed(she, he);
            for (int kids = Rng.Between(0, t.Folk.Count > 45 ? 1 : 2); kids > 0 && room > 2; kids--, room--) Child(NewCitizen(t, race, at, Rng.Range(0.15, 0.9), Rng.Chance(0.5), family, b, "child"), she, he);
        }
        else she.Female = Rng.Chance(0.5); // whoever comes alone can be a man too, otherwise half of the lonely never find anybody
        if (room > 3 && Rng.Chance(0.3)) NewCitizen(t, race, at, race.LifespanDays * Rng.Range(0.8, 0.88) / race.MaturityDays, Rng.Chance(0.5), family, b, "elder");
        if (!atOnce) foreach (var c in t.Folk.Where(c => c.Person!.Home == b).ToList()) Arrived(t, c, c.Person!.Spouse, t.Folk.Count(o => o.MotherId == she.Id));
        b.Story.Add((TickCount, $"The {family} family moves in"));
        if (!atOnce) Record(Importance.Minor, $"The {family} family has come to {t.Name} and moves into {(b.Built == TickCount ? "a new house" : "an empty house")}", she);
        TownChanged();
    }

    private void MoveOut(Town t, Building b)
    {
        foreach (var c in Residents(t, b).ToList()) { c.Person!.Leaves = true; c.Person.Home = null; c.Log(TickCount, $"Left {t.Name} to look for a better life"); }
        foreach (var c in Creatures) if (c.Person is { Job: "" } p && p.Home == b) p.Home = null; // their child in the guild sleeps at the inn from now on
        (b.State, b.Changed) = (BuildingState.Empty, TickCount);
        b.Story.Add((TickCount, $"The {b.Family} family has left. The windows are boarded up"));
        Record(Importance.Normal, $"The {b.Family} family has left {t.Name}. Their windows are boarded up");
        TownChanged();
    }

    private void FolkDies(Town t, Creature c, string cause)
    {
        if (!c.Alive) return;
        c.DeathTick = TickCount;
        t.Folk.Remove(c);
        if (c.Art != null) PupilFell(c);
        int years = (int)((TickCount - c.BirthTick) / Def.TicksPerDay / Def.DaysPerYear);
        Engrave(c, $"{c.Person!.Job.Replace('_', ' ')}, {years} years old", fallen: false, great: false);
        Record(cause == "old age" ? Importance.Minor : Importance.Normal, $"{c.FullName}, {c.Person.Job.Replace('_', ' ')} in {t.Name}, died of {cause}{(cause == "old age" ? $" at the age of {years}" : "")}", c);
        LetGo(c);
    }

    /// <summary>The living keep the memory of the dead, but not the dead themselves.</summary>
    private void LetGo(Creature c)
    {
        if (c.Person is not { } p) return;
        if (p.Spouse?.Person is { } widow) widow.Spouse = null;
        (p.Spouse, p.Home, p.Follows) = (null, null, null);
        if (p.Job != "" && Town != null) Town.LastHolder[p.Job] = c.Id;
    }

    /// <summary>Once a day: birthdays, weddings, births, and who does which work.</summary>
    private void FolkDay(Town t)
    {
        foreach (var c in t.Folk.ToList())
        {
            var p = c.Person!;
            if (!InTown(c)) continue;
            UpdateAge(c);
            double life = (TickCount - c.BirthTick) / (double)c.LifespanTicks;
            if (life >= 1) { FolkDies(t, c, "old age"); continue; }
            if (p.Job == "child" && c.Adult) GrowUp(t, c);
            else if (life > OldAge && p.Job != "elder" && c.Adult) GrowsOld(t, c);
        }
        var officials = Creatures.Where(c => c.Person is { Job: not "" } && c.Alive).ToList();
        var all = t.Folk.Concat(officials).Where(c => !c.Person!.Leaves).ToList();
        // Children without parents are taken in by somebody else.
        foreach (var c in t.Folk.Where(c => !c.Adult && !c.Person!.Leaves && !all.Exists(o => o.Adult && o.Person!.Home == c.Person.Home && o.Person.Home != null)).ToList())
            if (t.Folk.Where(o => o.Adult && o.Person!.Home is { Kind: "house" }).ToList() is { Count: > 0 } homes) { c.Person!.Home = Rng.Pick(homes).Person!.Home; Live(c, ["Has been taken in by the {0} family. They have moved closer together at the table", "Lives with the {0} family now. Has been given the good blanket"], c.Person.Home!.Family); }
        foreach (var b in t.Buildings)
            if (b is { Kind: "house", State: BuildingState.Standing, Work: BuildingWork.None } && !Residents(t, b).Any())
            {
                (b.State, b.Changed) = (BuildingState.Empty, TickCount);
                b.Story.Add((TickCount, $"The last of the {b.Family} family is gone. The house stands empty"));
                TownChanged();
            }

        // Courtship, and weddings some weeks later.
        WeddingDay(t);
        var single = all.Where(Free).ToList();
        if (single.Count > 1 && Rng.Chance(0.055))
        {
            var a = Rng.Pick(single);
            if (single.Where(o => o.Female != a.Female && o.Person!.Family != a.Person!.Family && Relation(o, a) == "").ToList() is { Count: > 0 } others)
            {
                FallInLove(a, Rng.Pick(others), false);
            }
        }
        // Births.
        foreach (var m in all)
        {
            if (!m.Female || m.Person!.Spouse is not { Alive: true, Female: false } f || t.Folk.Count >= MostFolk(t) || (TickCount - m.BirthTick) / (double)m.LifespanTicks > 0.5) continue;
            int young = t.Folk.Count(c => !c.Adult && c.MotherId == m.Id);
            if (young >= 3 || !Rng.Chance(0.009 * LawFactor("births") * Math.Min(1.2, t.Wealth) / (1 + young))) continue;
            var home = m.Person.Home ?? f.Person!.Home;
            if (!f.Person!.Resident && f.Person.Job == "" && !InTown(f)) continue; // he is down there
            var child = NewCitizen(t, m.Species, home is { Usable: true } ? (home.DoorY - 1) * W + home.DoorX : m.Y * W + m.X, 0, Rng.Chance(0.5), m.Person.Family, home, "child");
            Child(child, m, f);
            WelcomeChild(t, child, m, f);
        }
        JobDay(t);
        AnimalDay(t);
        t.Hopeful.RemoveAll(c => !c.Alive || !t.Folk.Contains(c));
    }

    private void GrowUp(Town t, Creature c)
    {
        c.Person!.Job = "villager";
        // Whoever has wanted it since they were small hardly ever changes their mind.
        bool guild = Content.Classes.Count > 0 && Rng.Chance(NotesOf(c).Dreams ? 0.9 : 0.1 + 0.3 * c.Personality.Bravery);
        if (guild) t.Hopeful.Add(c);
        ComesOfAge(c, guild);
    }

    private void JobDay(Town t)
    {
        int homes = t.Homes;
        foreach (var job in Content.Jobs)
        {
            if (job.Wanted <= 0 && job.PerHomes <= 0) continue;
            bool place = t.Level >= job.FromLevel && (job.Works != "building" || t.Buildings.Exists(b => b.Usable && DefOf(b)?.Job == job.Id));
            int wanted = !place ? 0 : (int)(job.Wanted + (job.PerHomes > 0 ? homes / job.PerHomes : 0)), have = t.Folk.Count(c => c.Person!.Job == job.Id);
            if (have > wanted + 1 && Rng.Chance(0.1)) t.Folk.First(c => c.Person!.Job == job.Id).Person!.Job = "villager";
            if (have >= wanted) continue;
            // The child of whoever had this work before knows it best.
            int last = t.LastHolder.GetValueOrDefault(job.Id, -2);
            var free = t.Folk.Where(c => c.Person is { Job: "villager", Leaves: false } && !t.Hopeful.Contains(c)).ToList();
            if (free.Count == 0) continue;
            var heir = free.Find(c => c.MotherId == last || c.FatherId == last) ?? Rng.Pick(free);
            heir.Person!.Job = job.Id;
            BeginsWork(t, heir, job, last);
        }
    }

    /// <summary>Turns a citizen into somebody the rest of the world takes part in: an adventurer or one of the officials.</summary>
    private void LeaveFolk(Town t, Creature c, string job)
    {
        var p = c.Person!;
        t.Folk.Remove(c);
        t.Hopeful.Remove(c);
        (p.Resident, p.Job, p.Spot, p.StayUntil, p.Place, p.Follows) = (false, job, -1, 0, "", null);
        SetGoal(c, Goal.Idle);
        BornSkills(c, null, null);
        c.SkillsChanged();
        (c.Hp, c.Mp, c.Energy) = (c.MaxHp, c.MaxMp, c.MaxEnergy);
        _newborn.Add(c);
    }

    /// <summary>A young person of the town who joins the guild in place of a stranger.</summary>
    private Creature? LocalHero()
    {
        if (Town is not { Hopeful.Count: > 0 } t || !Rng.Chance(0.5)) return null;
        var c = t.Hopeful.Find(o => NotesOf(o).Dreams) ?? t.Hopeful[0];
        LeaveFolk(t, c, "");
        if (c.Person!.Home?.Family != c.Person.Family) c.Person.Home = null; // otherwise the bed at home stays theirs
        SignsUp(t, c);
        return c;
    }

    /// <summary>A craft stays in the family if there is somebody who can take it over.</summary>
    private Creature? LocalCraftsman(Town t, string job)
    {
        int last = t.LastHolder.GetValueOrDefault(job, -2);
        var grown = t.Folk.Where(c => c.Adult && c.Person is { Leaves: false, Job: not "elder" }).ToList();
        var c = grown.Find(c => c.MotherId == last || c.FatherId == last);
        bool heir = c != null;
        if (c == null && Rng.Chance(0.6)) c = grown.Find(c => c.Person!.Job == "villager");
        if (c == null) return null;
        LeaveFolk(t, c, job);
        Record(Importance.Normal, heir ? $"{c.Name} takes over the work of {(c.MotherId == last ? c.MotherName : c.FatherName)} as {job} of {t.Name}" : $"{c.Name} is the new {job} of {t.Name}", c);
        return c;
    }

    /// <summary>A rich adventurer who has had enough stays in town as a citizen. False if there is no place.</summary>
    private bool SettleDown(Creature c, bool findHouse = true)
    {
        if (Town is not { Plan: not null } t || t.Folk.Count >= Math.Max(78, MostFolk(t)) || !InTown(c)) return false;
        Creatures.Remove(c);
        var p = c.Person!;
        if (p.Family == "") p.Family = FamilyName();
        (p.Resident, p.Job, p.Spot, p.StayUntil) = (true, (TickCount - c.BirthTick) / (double)c.LifespanTicks > OldAge ? "elder" : "villager", -1, 0);
        c.Path = null;
        c.Target = c.LastAttacker = null;
        SetGoal(c, Goal.Idle);
        t.Folk.Add(c);
        if (!findHouse) return true;
        if (p.Spouse?.Person?.Home is { } with) p.Home = with;
        else if (t.Buildings.Find(b => b is { Kind: "house", State: BuildingState.Empty }) is { } house) MoveIn(t, house);
        return true;
    }

    /// <summary>The first families, and those of the officials.</summary>
    private void SettleFolk(Town t)
    {
        foreach (var c in _newborn.Concat(Creatures).Where(c => c.Person is { Job: not "" }).ToList())
        {
            var p = c.Person!;
            p.Home = t.Buildings.Find(b => DefOf(b)?.Job == p.Job);
            p.Family = FamilyName();
            c.Name += " " + p.Family;
            if (p.Home == null || !Rng.Chance(0.5)) continue;
            int tile = (p.Home.DoorY - 1) * W + p.Home.DoorX;
            var other = NewCitizen(t, c.Species, tile, Rng.Range(1.1, 1.9), !c.Female, p.Family, p.Home, "villager");
            Wed(c, other);
            if (Rng.Chance(0.6)) Child(NewCitizen(t, c.Species, tile, Rng.Range(0.2, 0.9), Rng.Chance(0.5), p.Family, p.Home, "child"), c.Female ? c : other, c.Female ? other : c);
        }
        foreach (var b in t.Buildings.Where(b => b.Kind == "house")) MoveIn(t, b, atOnce: true);
        for (int i = 0; i < 12; i++) JobDay(t);
        SettledFirst(t);
        for (int i = 0; i < 10; i++) AnimalDay(t, atOnce: true);
    }

    // ---- Animals ----

    private static readonly string[] CatNames = ["Moss", "Smoke", "Button", "Pepper", "Shadow", "Crumb", "Thistle", "Mouse", "Aunt Grey", "Soup", "Velvet", "Monday"];
    private static readonly string[] DogNames = ["Biscuit", "Bandit", "Turnip", "Sir Barks", "Mustard", "Barrel", "Clover", "Potato", "Sergeant", "Puddle", "Bramble", "Maybe"];

    private void AnimalDay(Town t, bool atOnce = false)
    {
        int homes = t.Homes;
        foreach (var (kind, wanted) in new[] { ("chicken", Math.Min(12, 3 + homes / 4)), ("cat", 1 + homes / 9), ("dog", 1 + homes / 11) })
        {
            t.Animals.RemoveAll(a => a.Kind == kind && a.Home is { State: not BuildingState.Standing } && Rng.Chance(0.05));
            if (t.Animals.Count(a => a.Kind == kind) >= wanted || !atOnce && !Rng.Chance(0.1)) continue;
            if (t.Buildings.Where(b => b is { Kind: "house", State: BuildingState.Standing }).ToList() is not { Count: > 0 } houses) return;
            // Chickens live together at one or two farms.
            var home = kind == "chicken" ? houses[(t.Animals.Count(a => a.Kind == kind) / 5) % houses.Count] : Rng.Pick(houses);
            int at = Nearest(DoorStep(t, home, W));
            string name = kind == "chicken" ? "" : Rng.Pick(kind == "cat" ? CatNames : DogNames);
            t.Animals.Add(new TownAnimal { Kind = kind, Name = name, X = at % W, Y = at / W, PrevX = at % W, PrevY = at / W, Home = home, GoalX = at % W, GoalY = at / W });
        }
    }

    private void AnimalMove(Town t, TownAnimal a)
    {
        if (TickCount < a.RestsUntil) return;
        int here = a.Y * W + a.X, goal = a.GoalY * W + a.GoalX;
        int next = here == goal ? -1 : StepNear(here, goal, a.X + a.Y);
        if (next >= 0) { (a.PrevX, a.PrevY, a.X, a.Y, a.LastMoveTick) = (a.X, a.Y, next % W, next / W, TickCount); return; }
        // Arrived, or stuck at a wall. A short rest, and then somewhere else.
        a.RestsUntil = TickCount + (Night ? Rng.Between(100, 300) : a.Kind switch { "chicken" => Rng.Between(5, 40), "dog" => Rng.Between(10, 80), _ => Rng.Between(40, 250) });
        int reach = a.Kind switch { "chicken" => 3, "dog" => 9, _ => 6 };
        int from = a.Home is { } h ? DoorStep(t, h, W) : here;
        // A dog knows who throws the sticks.
        if (a.Kind == "dog" && !Night && t.Folk.Find(c => c.Person!.Job == "child" && c.Person.Home == a.Home || c.Person.Place == "play" && Dist(c.X, c.Y, a.X, a.Y) < 14) is { } child) (from, reach) = (child.Y * W + child.X, 2);
        for (int i = 0; i < 8; i++)
        {
            int x = from % W + Rng.Between(-reach, reach), y = from / W + Rng.Between(-reach, reach);
            if (!InPlan(x, y) || Rock[y * W + x] || Surface[y * W + x] == Ground.Wood) continue;
            (a.GoalX, a.GoalY) = (x, y);
            return;
        }
    }
}
