namespace IsekaiSim;

/// <summary>One page of the town newspaper.</summary>
public sealed class NewsPage
{
    public long Tick { get; init; }
    public List<(string Head, string Text)> Parts { get; } = [];
}

/// <summary>Things that exist only once, and stories that grow around them.</summary>
public sealed partial class World
{
    // ---- The Heavy Crown: a curse that belongs to whoever killed its last holder ----

    public Creature? CrownHolder { get; private set; }
    public List<(long Tick, string Name)> CrownLine { get; } = [];
    public bool CrownBroken { get; private set; }
    private long _crownKill;
    private double _crownPower = 1;

    private void CrownDay()
    {
        if (CrownBroken || Content.Skills.Find(s => s.Id == "heavy_crown") is not { } def) return;
        if (CrownHolder == null)
        {
            // It appears once, on the head of somebody who already stands above the others.
            if (TickCount < Def.TicksPerDay * (long)Def.DaysPerYear || !Rng.Chance(0.05)) return;
            if (Creatures.Where(c => c.Alive && c.Notable && c.Adult && !c.IsGuardian && c.Person is not { Job: not "" } && !c.Species.Untouchable && c.Colony == null).OrderByDescending(c => c.Threat0).Take(8).ToList() is not { Count: > 0 } strong) return;
            Crown(Rng.Pick(strong), def, "");
            return;
        }
        _crownPower = Math.Min(10, _crownPower + 4.0 / Def.DaysPerYear);
        if (CrownHolder.Find(def.Id) is { } s && s.Level < (int)_crownPower) { s.Level = (int)_crownPower; Renew(CrownHolder); }
    }

    private void Crown(Creature c, SkillDef def, string from)
    {
        CrownHolder = c;
        CrownLine.Add((TickCount, c.FullName));
        _crownKill = TickCount;
        MakeNotable(c, "wears the Heavy Crown");
        Give(c, def, SkillSource.Granted, Math.Max(1, (int)_crownPower));
        Record(Importance.Historic, from == "" ? $"A crown of black iron has appeared, and {c.FullName} has put it on. It grows heavier every year, and everyone will want it"
            : $"{c.FullName} has taken the Heavy Crown from {from}, as holder number {CrownLine.Count}", c);
    }

    /// <summary>Called when somebody has died and it is known who did it.</summary>
    private void PassCrown(Creature dead, Creature? killer)
    {
        if (CrownHolder == null) return;
        if (killer == CrownHolder) _crownKill = TickCount;
        if (dead != CrownHolder) return;
        CrownHolder = null;
        var def = Content.Skills.Find(s => s.Id == "heavy_crown");
        if (killer is { Alive: true } && def != null) { Crown(killer, def, dead.FullName); return; }
        if (TickCount - _crownKill > Def.TicksPerDay * (long)Def.DaysPerYear)
        {
            CrownBroken = true;
            Record(Importance.Historic, $"{dead.FullName} wore the Heavy Crown for a year without killing for it. The iron has crumbled, and the curse is broken after {CrownLine.Count} holders", dead);
        }
        else Record(Importance.Major, $"{dead.FullName} has died, and the Heavy Crown lies in the dark, waiting for another head", dead);
    }

    // ---- The First Ever ----

    /// <summary>What has been done for the first time in the history of this world, by whom, and when.</summary>
    public Dictionary<string, (string Name, long Tick)> Firsts { get; } = [];

    private static string FirstText(string deed) => deed switch
    {
        "avenge" => "avenge a murdered loved one", "slay_dragon" => "slay a grown dragon", "fifth_tier" => "reach the fifth tier", "win_post" => "win a post of the dungeon in a duel",
        "tame_mighty" => "tame a mighty being", "peaceful_depths" => "stand on the deepest floor without having killed anyone", "always_escaped" => "escape a hundred times without ever killing", "shatter_core" => "shatter a dungeon core", _ => deed,
    };

    private void FirstEver(Creature c, string deed)
    {
        if (!c.Alive || !Firsts.TryAdd(deed, (c.FullName, TickCount))) return;
        var gift = Content.Skills.Find(s => s.FirstTo == deed);
        MakeNotable(c, $"was the first ever to {FirstText(deed)}");
        bool given = gift != null && Give(c, gift, SkillSource.Granted);
        Show("levelup", c.X, c.Y);
        Record(Importance.Historic, $"The System speaks: {c.FullName} is the first ever to {FirstText(deed)}{(given ? $". The skill {gift!.Name} exists only once" : "")}", c);
    }

    // ---- The dungeon becomes what it eats ----

    private static Temper TasteOf(ClassDef? k) => (k?.Weapons.Contains("bow") == true ? "bow" : k?.Role) switch
    {
        "healer" => Temper.Nurturing, "back" => Temper.Builder, "bow" => Temper.Cunning,
        _ => k?.Weapons.Contains("dagger") == true ? Temper.Greedy : Temper.Warlike,
    };

    /// <summary>The core keeps a little of everyone who dies inside.</summary>
    private void Digest(Creature dead)
    {
        if (Core == null || dead.Person?.Class is not { } k || InTown(dead)) return;
        var taste = TasteOf(k);
        double all = 0;
        Core.Eaten[taste] = Core.Eaten.GetValueOrDefault(taste) + 1 + 0.5 * k.Tier;
        foreach (double x in Core.Eaten.Values) all += x;
        if (all < 25 || taste == Core.Temper || Core.Eaten[taste] < all * 0.4) return;
        var before = Core.Temper;
        Core.Temper = taste;
        foreach (var t in Core.Eaten.Keys.ToList()) Core.Eaten[t] *= 0.3; // and it is hungry for the next change
        string who = taste switch { Temper.Nurturing => "healers", Temper.Builder => "mages", Temper.Cunning => "archers", Temper.Greedy => "thieves", _ => "warriors" };
        Record(Importance.Historic, $"The dungeon core has swallowed too many {who}, and it has changed. It used to be {TemperText(before).Split(':')[0]}, now it is {TemperText(taste)}");
    }

    // ---- The false hero ----

    /// <summary>Whoever comes home alone can tell the story as they like.</summary>
    private void TellTheStory(Creature c, Party party)
    {
        var p = c.Person!;
        if (party.Members.Count > 0 || party.Lost < 2) return;
        if (c.Personality.Bravery > 0.45 || !Rng.Chance(0.6)) { c.Log(TickCount, "Came home alone, and told the truth about it"); return; }
        p.Lie = true;
        p.Rank = Math.Min(5, p.Rank + 1);
        GainFame(c, 15);
        Record(Importance.Major, $"{c.FullName} has come home alone and tells how they avenged the whole party. The guild cheers and raises them to rank {RankName(p.Rank)}. Not a word of it is true", c);
    }

    private void GrowIntoTheLie(Creature c, Creature victim)
    {
        var p = c.Person!;
        if (!p.Lie || victim.TotalLevel < 10 + p.Rank * 4 && victim.Species.Tier < 2) return;
        p.Lie = false;
        c.Log(TickCount, "For the first time the stories about them are true");
        Record(Importance.Normal, $"{c.FullName} once lied about a great deed. Today they did one, and nobody was there to see it", c);
    }

    // ---- The cat ----

    /// <summary>It belongs to nobody. Somebody may belong to it for a while.</summary>
    private void ThinkCat(Creature c)
    {
        c.Energy = c.MaxEnergy; // nobody has ever seen it hunt, and it is never hungry
        if (c.Hidden) LeaveBurrow(c);
        if (c.Chosen is { Alive: false }) { c.Log(TickCount, $"Sat beside {c.Chosen.Name} until it was cold"); c.Chosen = null; }
        if (c.Chosen != null && TickCount > c.BoredTick)
        {
            c.Log(TickCount, $"Was bored by {c.Chosen.Name}");
            c.Chosen.Log(TickCount, "The cat has left without a word");
            c.Chosen = null;
        }
        if (c.Chosen == null && Rng.Chance(0.01))
        {
            var liked = Creatures.Where(o => o.Alive && o != c && o.Adult && !o.Hidden && !o.Species.Undead && (o.Person != null || o.Notable && o.Mind > 8)).ToList();
            if (liked.Count > 0)
            {
                var o = c.Chosen = Rng.Pick(liked);
                c.BoredTick = TickCount + Rng.Between(3, 14) * Def.TicksPerDay;
                Record(Importance.Normal, $"The dungeon cat has chosen {o.FullName}, {A(o.Kind.ToLowerInvariant())}. Nobody knows why", o);
            }
        }
        if (c.Chosen is { } mine)
        {
            // Only the last life is worth risking.
            if (c.Lives == 1 && mine.LastAttacker is { Alive: true } foe && TickCount - mine.LastHurt < 60 && Dist(c, foe) <= 10) { SetGoal(c, Goal.Fight); c.Target = foe; return; }
            int d = Dist(c, mine);
            if (d > 3 && d < 12 && CanSee(c.X, c.Y, mine.X, mine.Y)) { SetGoal(c, Goal.Wander); (c.GoalX, c.GoalY) = (mine.X, mine.Y); return; }
            if (d > 3 && (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && !Rng.Chance(0.05) || TravelTo(c, mine.X, mine.Y, 60000))) return;
        }
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
        if (c.Goal is Goal.Wander && (c.X != c.GoalX || c.Y != c.GoalY)) return;
        if (Rng.Chance(0.9)) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); } else Wander(c);
    }

    /// <summary>Waiting for the next life: species, lives left, name, day of return.</summary>
    private readonly List<(string Species, int Lives, string Name, long Tick)> _betweenLives = [];

    private void LoseLife(Creature c)
    {
        if (c.Species.Lives <= 1) return;
        if (c.Lives > 1) _betweenLives.Add((c.Species.Id, c.Lives - 1, c.Name, TickCount + Def.TicksPerDay));
        else Record(Importance.Historic, $"{c.Name}, the dungeon cat, has used its last life. It is very quiet down here now", c);
    }

    private void NextLives()
    {
        foreach (var next in _betweenLives.Where(n => TickCount >= n.Tick).ToList())
        {
            _betweenLives.Remove(next);
            if (Content.Species.Find(s => s.Id == next.Species) is not { } s) continue;
            var c = Spawn(s, RandomOpen(RandomDungeonFloor()), special: false);
            c.Name = next.Name;
            c.Lives = next.Lives;
            c.LifeLog.Clear();
            c.Log(TickCount, $"Is back, as if nothing had happened. {next.Lives} {(next.Lives == 1 ? "life" : "lives")} left");
            if (next.Lives == 1)
            {
                c.Level = c.LevelCap;
                MakeNotable(c, "has one life left");
                Record(Importance.Major, $"{c.Name}, the dungeon cat, has one life left. It looks at the world differently now", c);
            }
            Renew(c);
            (c.Hp, c.Mp) = (c.MaxHp, c.MaxMp);
        }
    }

    // ---- The newspaper ----

    private static readonly string[] SmallAds =
    [
        "Wanted: somebody to carry a ladder. No questions, please.", "For sale: one left boot, hardly used. The right one is still on floor two.", "Lost: a wedding ring, near a slime. Reward for the ring, not for the slime.",
        "Room to let. Quiet house. The noise from below is included.", "Sword lessons for beginners. First hour free. Bring your own bandages.", "Found: a key. If you know which door it opens, please do not come.",
        "The innkeeper asks guests to stop feeding the mimic. It is a wardrobe.", "Will trade a cursed necklace for a slightly less cursed one.", "Looking for a healer. Urgent. Third time this week.", "Moss soup every day. On holidays: more moss.",
        "Whoever took the soup pot: we know that you are a goblin. Bring it back.", "Old maps bought and sold. No promises about the stairs.",
    ];

    private void PaperDay()
    {
        if (Town == null || TickCount / Def.TicksPerDay % 10 != 0) return;
        // Its own dice: what the paper prints must never change what happens.
        var dice = new Rng((ulong)TickCount * 31 + 7);
        long since = TickCount - 10L * Def.TicksPerDay;
        var page = new NewsPage { Tick = TickCount };
        var events = new List<ChronicleEntry>();
        for (int i = Chronicle.Count - 1; i >= 0 && Chronicle[i].Tick > since; i--) events.Add(Chronicle[i]);
        // The town only hears about what has to do with it.
        var heard = events.Where(e => e.Importance >= Importance.Major && !e.Text.Contains("Not a word of it is true") && (e.Text.Contains(Town.Name) || e.Text.Contains("returned") || e.Text.Contains("The System speaks") || e.Text.Contains("quest") || Town.Obituaries.Exists(o => e.Text.Contains(o.Name)))).OrderByDescending(e => e.Importance).ToList();
        if (heard.Count > 0) page.Parts.Add((dice.Pick(["Word of the week", "All of " + Town.Name + " talks about it", "We were told", "It is official"]), heard[0].Text + "."));
        else page.Parts.Add(("A quiet week", dice.Pick(["Nothing happened. The mayor calls it a success.", "The well has been cleaned. It was time.", "Two people disagreed about a fence."])));

        var dead = Town.Obituaries.Where(o => o.Tick > since).ToList();
        if (dead.Count > 0) page.Parts.Add(("They did not come home", string.Join(" ", dead.Take(6).Select(o => $"{o.Name}, {o.What}, {(o.By == "" ? $"was last seen on floor {o.Floor}" : $"fell on floor {o.Floor} to {A(o.By.ToLowerInvariant())}")}.")) + (dead.Count > 6 ? $" And {dead.Count - 6} more." : "")));
        Town.Obituaries.RemoveAll(o => o.Tick <= since);

        // Every story grows on its way through the inn.
        var known = Creatures.Where(c => c.Alive && c.Person == null && c.VictimsOfGuild > 0).OrderByDescending(c => c.VictimsOfGuild).FirstOrDefault();
        if (known != null)
        {
            Gossip(known, 0.8); // printed words weigh more than spoken ones
            int said = known.VictimsOfGuild * dice.Between(2, 5), feet = dice.Between(3, 9);
            page.Parts.Add(("Heard at the inn", dice.Pick([$"The {known.Species.Name.ToLowerInvariant()} on floor {FloorNumber(FloorOf(known.Y))} is said to have eaten {said} people. A guest swears it was {feet} metres tall.", $"\"I looked it in the eyes,\" says a survivor about {known.Name}. \"All {feet} of them.\"", $"{known.Name} can walk through walls, says somebody who left through one."])));
        }
        var scarce = Content.Materials.Where(m => Town.PriceFactor(m.Id) > 1.7 && Town.Known.Count > 0).Take(3).Select(m => m.Name.ToLowerInvariant()).ToList();
        string trade = Town.Prosperity > 1.3 ? "Trade is good, and the inn is loud." : Town.Prosperity > 0.7 ? "Trade goes its way." : "The market was half empty again.";
        page.Parts.Add(("Market", trade + (scarce.Count > 0 ? $" The smith pays well for {string.Join(" and ", scarce.Take(2))}." : "")));
        page.Parts.Add(("Small notices", dice.Pick(SmallAds)));
        Town.Papers.Insert(0, page);
        if (Town.Papers.Count > 24) Town.Papers.RemoveAt(24);
    }
}
