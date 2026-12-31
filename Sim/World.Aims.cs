namespace IsekaiSim;

/// <summary>What a dungeon core can want, beyond getting through the day.</summary>
public enum AimKind { Champion, Tide, Kindred, Labyrinth, Waystone, Court, Beauty, Company }

public sealed class CoreAim
{
    public required AimKind Kind { get; init; }
    public long Since { get; init; }
    public long Until { get; init; }
    /// <summary>0 to 1.</summary>
    public double Progress { get; internal set; }
    /// <summary>What has already been spent on it.</summary>
    public double Paid { get; internal set; }
    public int Who { get; internal set; } = -1;
    public string What { get; internal set; } = "";
    /// <summary>For the card of the core.</summary>
    public string Text { get; internal set; } = "";
}

/// <summary>
/// A rich core gets ideas. Every now and then it chooses something to want, spends its mana on it for two years at most, and succeeds or not.
/// People in town notice, and guess.
/// </summary>
public sealed partial class World
{
    public CoreAim? Aim { get; private set; }
    public int AimsReached { get; private set; }
    public int AimsFailed { get; private set; }
    private long _nextAim;

    /// <summary>Lets the core want something now, whatever it was thinking about. For gods and for tests.</summary>
    public bool Inspire()
    {
        if (Core == null) return false;
        Aim = null;
        for (int i = 0; i < 20 && Aim == null; i++) ChooseAim(Core);
        return Aim != null;
    }

    private AimKind _lastAim = AimKind.Company;

    private void AimDay()
    {
        if (Core is not { } core) { Aim = null; return; }
        if (Aim == null)
        {
            if (TickCount < Def.DaysPerYear * (long)Def.TicksPerDay || TickCount < _nextAim || core.Mana < 700 || Floors.Count - FirstDungeonFloor < 3 || Rival != null || !Rng.Chance(0.06)) return;
            ChooseAim(core);
            return;
        }
        bool? done = StepAim(core, Aim);
        if (done == null && TickCount > Aim.Until) done = false;
        if (done == null) return;
        if (done == true) { AimsReached++; GainAim(core, Aim); } else { AimsFailed++; Record(News("aim failed", 3), LostAim(Aim)); }
        _lastAim = Aim.Kind;
        Aim = null;
        _nextAim = TickCount + Rng.Between(15, 35) * (long)Def.TicksPerDay;
    }

    /// <summary>How much each character likes each aim: builder, warlike, nurturing, cunning, greedy.</summary>
    private static double Likes(AimKind k, Temper t) => (k switch
    {
        AimKind.Champion => new[] { 1, 4, 2, 1, 1.0 }, AimKind.Tide => [1, 2, 0.5, 4, 1], AimKind.Kindred => [1, 0.5, 5, 1, 1], AimKind.Labyrinth => [3, 1, 0.5, 4, 1],
        AimKind.Waystone => [0.5, 3, 0.5, 3, 1], AimKind.Court => [1, 4, 1, 1, 1], AimKind.Beauty => [5, 0.5, 2, 1, 2], _ => [1, 0.5, 2, 1, 5],
    })[(int)t];

    private void ChooseAim(DungeonCore core)
    {
        AimKind? chosen = null;
        double total = 0;
        foreach (var k in Enum.GetValues<AimKind>())
        {
            if (k == _lastAim || k == AimKind.Waystone && Waystones.Count == 0 || k == AimKind.Tide && (Rules.Waves == WaveRate.Off || !HasTown) || k == AimKind.Company && Town == null || k == AimKind.Beauty && Content.Places.Count == 0
                || k == AimKind.Labyrinth && !Content.Places.Exists(p => p.Id == "stone_maze") || k == AimKind.Kindred && MissingKind() == null) continue;
            double taste = Likes(k, core.Temper);
            total += taste;
            if (Rng.Chance(taste / total)) chosen = k;
        }
        if (chosen is not { } kind) return;
        var aim = new CoreAim { Kind = kind, Since = TickCount, Until = TickCount + (long)Def.DaysPerYear * 2 * Def.TicksPerDay };
        switch (kind)
        {
            case AimKind.Champion:
                var c = Creatures.Where(c => c.Alive && c.Adult && c.Person == null && c.Notable && c.Bond == Bond.None && c.Colony == null && c.Species.Tier is 1 or 2 && c.Species.Evolutions.Count > 0 && !c.Species.Undead && !c.IsGuardian).MaxBy(c => c.TotalLevel * Rng.Range(0.7, 1.3));
                if (c == null) return;
                aim.Who = c.Id;
                aim.Text = $"It wants to see what {c.Name} can become";
                c.Log(TickCount, "Something very large has begun to pay attention");
                break;
            case AimKind.Kindred:
                aim.What = MissingKind()!;
                aim.Text = $"It has remembered the {TextTools.Plural(aim.What.Replace('_', ' '))}, and wants to have some";
                break;
            case AimKind.Tide: aim.Text = "It holds its breath. It wants to be heard in the town"; break;
            case AimKind.Labyrinth: aim.Text = "It would like to be harder to find"; break;
            case AimKind.Waystone: aim.Text = "There is a stone in its body that is not its own. It wants it out"; break;
            case AimKind.Court: aim.Text = "It wants somebody on every floor who can say no"; break;
            case AimKind.Beauty: aim.Text = "It wants to make something beautiful, three times"; break;
            default: aim.Text = "It wants a full house, just once"; break;
        }
        Aim = aim;
        Did("wishes");
        Record(News("aim", 2), kind switch
        {
            AimKind.Champion => $"The mana flows strangely these days: always towards {Creatures.Find(o => o.Id == aim.Who)?.FullName}. The dungeon has begun to want something",
            AimKind.Tide => "The wells in town have gone quiet. Far below, something is holding its breath",
            AimKind.Kindred => $"In the deepest floor somebody has scratched the outline of {A(aim.What.Replace('_', ' '))} into the wall. There was nobody there who could have done it",
            AimKind.Labyrinth => "The walls around the core have begun to wander at night, a hand's breadth at a time",
            AimKind.Waystone => $"The waystone on {FloorText(FloorOf(Waystones[0] / W))} is warm in the mornings, and there are cracks in the ground around it",
            AimKind.Court => "On every floor the strong have begun to look at each other. Somebody has let them know that there are posts to fill",
            AimKind.Beauty => "Adventurers tell of fresh dust, straight lines, and a smell of cut stone. The dungeon is building something",
            _ => "The stairs have been swept. Nobody in town has done it",
        });
    }

    /// <summary>A kind that belongs here, but of which nobody is left.</summary>
    private string? MissingKind()
    {
        var missing = PossibleLineages().Where(l => Content.Lineages.First(x => x.Id == l).Members is { } m && m[0].Forms == null && !m[0].Worm && !m[0].TakesToll && !m[0].EatsGear && IsNative(m[0]) && m.Sum(s => Population[s.Index]) == 0).ToList();
        return missing.Count == 0 ? null : missing[(int)((ulong)(TickCount / Def.TicksPerDay + (long)(Seed % 97)) % (ulong)missing.Count)];
    }

    private bool Pay(DungeonCore core, CoreAim aim, double mana)
    {
        // While there are still floors to dig, a wish only gets a third of what comes in. Unless the next floor is paid for and only has to wait.
        if (core.FloorsGrown < Def.DeeperFloors.Count && core.Mana + core.Digging < NextFloorCost(Def.Core!) * 1.2) mana = Math.Min(mana, Math.Max(10, core.EarnedYesterday * 0.33));
        if (core.Mana < mana * 2) return false;
        Spend(mana);
        aim.Paid += mana;
        return true;
    }

    /// <summary>One day of work on it. True if it is done, false if it has become impossible, null if it goes on.</summary>
    private bool? StepAim(DungeonCore core, CoreAim aim)
    {
        switch (aim.Kind)
        {
            case AimKind.Champion:
                if (Creatures.Find(c => c.Id == aim.Who) is not { Alive: true } c) return false;
                aim.Progress = Math.Clamp((c.Species.Tier + c.Level / (double)Math.Max(1, c.LevelCap)) / 3.2, 0, 1);
                if (c.Species.Tier >= 3) return true;
                if (Pay(core, aim, 30)) { GainXp(c, 15 + c.XpToNext * 0.06); c.Biomass += 0.6; c.Energy = Math.Max(c.Energy, c.MaxEnergy * 0.5); }
                return null;
            case AimKind.Tide:
                if (WaveStrength > 0) return null;
                if (Pay(core, aim, Math.Min(150, core.Mana * 0.08))) aim.Progress = aim.Paid / (900 + 250 * (Floors.Count - FirstDungeonFloor));
                return aim.Progress >= 1 ? true : null;
            case AimKind.Kindred:
                if (Content.Lineages.First(l => l.Id == aim.What).Members.Sum(s => Population[s.Index]) > 0) return true;
                if (Pay(core, aim, 60)) aim.Progress = Math.Min(1, aim.Paid / 900);
                if (aim.Progress < 1) return null;
                return true;
            case AimKind.Labyrinth:
                if (!Pay(core, aim, 90)) return null;
                if (Content.Places.Find(p => p.Id == "stone_maze") is { } maze && aim.Paid >= 350 * (Math.Round(aim.Progress / 0.34) + 1))
                    for (int i = 0; i < 25; i++)
                    {
                        int x = core.X + Rng.Between(-30, 30), y = core.Y + Rng.Between(-22, 22);
                        if (FloorOf(Math.Max(0, y)) != FloorOf(core.Y) || y < 0 || Math.Abs(x - core.X) < 11 && Math.Abs(y - core.Y) < 9 || BuildPlace(maze, x, y, "the dungeon") == null) continue;
                        aim.Progress += 0.34;
                        break;
                    }
                return aim.Progress >= 1 ? true : null;
            case AimKind.Waystone:
                if (Waystones.Count == 0) return false;
                if (Pay(core, aim, 70)) aim.Progress = aim.Paid / 1500;
                return aim.Progress >= 1 ? true : null;
            case AimKind.Court:
                int floors = Floors.Count - 1 - FirstDungeonFloor, held = Enumerable.Range(FirstDungeonFloor, Math.Max(0, floors)).Count(z => core.Keepers.TryGetValue(z, out var k) && k.Alive);
                aim.Progress = held / (double)Math.Max(1, floors);
                if (held >= floors) return true;
                if (Rng.Chance(0.3) && core.Mana > 300 && AppointKeeper()) { Spend(150); aim.Paid += 150; }
                return null;
            case AimKind.Beauty:
                if (TickCount / Def.TicksPerDay % 4 == 0 && core.Mana > 600 && BuildSomething(wished: true)) aim.Progress += 0.34;
                return aim.Progress >= 1 ? true : null;
            default:
                int guests = Creatures.Count(o => o.Alive && o.Person != null && !InTown(o)), wanted = Math.Max(6, (int)(6 * Math.Sqrt(Room)));
                aim.Progress = Math.Max(aim.Progress, Math.Min(1, guests / (double)wanted));
                if (guests >= wanted) return true;
                if (Rng.Chance(0.3) && Pay(core, aim, 60)) PlaceChest(FirstDungeonFloor);
                return null;
        }
    }

    private void GainAim(DungeonCore core, CoreAim aim)
    {
        string text;
        Creature? who = null;
        switch (aim.Kind)
        {
            case AimKind.Champion:
                who = Creatures.Find(c => c.Id == aim.Who)!;
                text = $"{who.FullName} has become {A(who.Kind.ToLowerInvariant())}. For a moment every light in the dungeon was a little brighter. Somebody is proud";
                break;
            case AimKind.Tide:
                StartWave(Rng.Range(0.85, 1.15), 9);
                text = "The dungeon has let go of its breath. The mana comes up through all floors at once, and it is on its way to the town";
                break;
            case AimKind.Kindred:
                var s = Content.Lineages.First(l => l.Id == aim.What).Members[0];
                if (Population[s.Index] == 0)
                {
                    if (Settled.Count > 0) Settled.Add(aim.What);
                    _knownLineages.Add(aim.What);
                    Restore(aim.What, s);
                }
                text = $"There are {TextTools.Plural(aim.What.Replace('_', ' '))} in the dungeon again. It has made the first ones very carefully, and got one of the ears wrong";
                break;
            case AimKind.Labyrinth: text = $"Three mazes lie around the core now. It is said that the dungeon itself got lost in one of them, and laughed"; break;
            case AimKind.Waystone:
                int stone = Waystones[0];
                Waystones.RemoveAt(0);
                Show("quake", stone % W, stone / W);
                text = $"The waystone on {FloorText(FloorOf(stone / W))} is dust this morning. The dungeon has got the splinter out, and the short way down is long again";
                break;
            case AimKind.Court: text = "Every floor of the dungeon has a master now. They do not like each other. That was the idea"; break;
            case AimKind.Beauty: text = "The dungeon has finished what it was building. Nobody has been invited yet, but the doors are open"; break;
            default: text = "Never before have so many been in the dungeon at once. It has counted them twice, and it has not hurt anybody for a whole hour"; break;
        }
        Did("wishes come true");
        Record(News("aim done", 3, Importance.Historic, Importance.Major), text, who);
    }

    private string LostAim(CoreAim aim) => aim.Kind switch
    {
        AimKind.Champion => "The one the dungeon had such hopes for is dead. For three days no moss has grown on the deepest floor",
        AimKind.Tide => "Far below, something has breathed out quietly and given up. The wells in town are talking again",
        AimKind.Kindred => $"The dungeon has tried to make {TextTools.Plural(aim.What.Replace('_', ' '))} and could not remember how the legs went",
        AimKind.Labyrinth => "The walls around the core stand still again. It can be found by anybody who wants to, and it does not seem to mind as much as it thought",
        AimKind.Waystone => "The cracks around the waystone have closed. It is still there, and the dungeon has decided to call it a decoration",
        AimKind.Court => "Some floors still have no master. The dungeon has let the matter rest. Not everybody wants to be important",
        AimKind.Beauty => "The straight lines in the dust end in the middle of a room. The dungeon has lost interest, as one does",
        _ => "The dungeon has swept its stairs for two years, and it was never full. It has stopped sweeping",
    };
}
