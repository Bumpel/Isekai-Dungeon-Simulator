namespace IsekaiSim;

/// <summary>Rare things: a book that wants to be read, a bird that cannot stay dead, coins with legs, and somebody who keeps count.</summary>
public sealed partial class World
{
    private Creature Appear(SpeciesDef kind, int tile, string log)
    {
        var c = Spawn(kind, tile, special: false);
        c.LifeLog.Clear();
        c.Log(TickCount, log);
        c.Notable = true;
        return c;
    }

    private SpeciesDef? Kind(string id) => Content.Species.Find(s => s.Id == id);

    // ---- The Walking Grimoire ----

    public int PagesRead { get; private set; }

    /// <summary>The notes of a mage who died in dense mana do not lie still.</summary>
    private void GrimoireDay()
    {
        if (Kind("walking_grimoire") is not { } kind) return;
        if (!Creatures.Exists(c => c.Species.Book))
            foreach (var k in Corpses)
                if (k.Body.Skills.Count(s => s.Def.Active != null) >= 1 && k.Body.Mind > 14 && Mana[k.Y * W + k.X] >= 0.6 && Rng.Chance(0.2))
                {
                    var b = Appear(kind, k.Y * W + k.X, $"Its pages were once the notes of {k.Body.FullName}");
                    foreach (var s in k.Body.Skills) if (s.Def.Rarity < Rarity.Unique && b.Pages.Count < 8) b.Pages.Add(s.Def.Id);
                    Record(Importance.Major, $"The notes of {k.Body.FullName} have grown legs. The book has {b.Pages.Count} pages, and it wants to be read, but not by just anyone", b);
                    break;
                }
        foreach (var b in Creatures)
        {
            if (!b.Species.Book) continue;
            b.Energy = b.MaxEnergy;
            // It copies one thing from somebody who comes close.
            var near = Creatures.Where(c => c != b && c.Alive && !c.Species.Book && Dist(c, b) <= 7).SelectMany(c => c.Skills.Select(s => (c, s))).Where(x => x.s.Def.Rarity < Rarity.Unique && x.s.Source != SkillSource.Granted && !b.Pages.Contains(x.s.Def.Id)).ToList();
            if (near.Count > 0 && b.Pages.Count < 40 && Rng.Chance(0.4))
            {
                var (c, s) = Rng.Pick(near);
                b.Pages.Add(s.Def.Id);
                b.Tolls["pages"] = b.Pages.Count;
                b.Log(TickCount, $"Wrote down {s.Def.Name}, as {c.Name} does it");
                GainXp(b, 6);
            }
            if (b.Species.Tier < 3) continue;
            // A library no longer runs. Whoever rests in it leaves wiser.
            foreach (var c in Creatures) if (c != b && c.Alive && Dist(c, b) <= 5) { c.Hp = c.MaxHp; if (Rng.Chance(0.15)) Teach(b, c); }
        }
    }

    private bool Teach(Creature book, Creature reader)
    {
        var page = book.Pages.Select(id => Content.Skills.Find(s => s.Id == id)).Where(d => d != null && d.Allowed[reader.Species.Index] && !KnowsOrOutgrew(reader, d)).ToList();
        if (page.Count == 0) return false;
        var lesson = page.MaxBy(d => (int)d!.Rarity * 10 + (reader.Id * 7 + d.Id.Length) % 10)!;
        if (!Give(reader, lesson, SkillSource.Taught)) return false;
        PagesRead++;
        reader.Log(TickCount, $"Read {lesson.Name} in {book.Name}");
        if (lesson.Rarity >= Rarity.Epic) Record(lesson.Rarity >= Rarity.Unique ? Importance.Major : News($"read {lesson.Id}", 1), $"{reader.FullName} has read {lesson.Name} in {book.FullName}", reader);
        return true;
    }

    /// <summary>It wants to be read, but it wants to be caught first.</summary>
    private void ThinkBook(Creature b)
    {
        if (b.Hidden) LeaveBurrow(b);
        if (b.Species.Tier >= 3) { if (b.Goal != Goal.Rest) SetGoal(b, Goal.Rest); return; }
        var reader = NearestReader(b, 6);
        if (reader != null && Dist(b, reader) <= 1 && TickCount >= b.NextCast)
        {
            b.NextCast = TickCount + 3L * Def.TicksPerDay; // then it needs time to forgive
            if (b.Species.Tier == 2 && reader.Skills.Where(s => s.Def.Rarity < Rarity.Unique && s.Source is SkillSource.Learned or SkillSource.Merged && s.Level < 6).ToList() is { Count: > 0 } known)
            {
                // The forbidden volume reads back.
                var lost = Rng.Pick(known);
                reader.Skills.Remove(lost);
                if (!b.Pages.Contains(lost.Def.Id)) b.Pages.Add(lost.Def.Id);
                Renew(reader);
                Record(Importance.Normal, $"{b.FullName} has read {reader.FullName}. {lost.Def.Name} is now a page, and {reader.Name} cannot remember it", reader);
            }
            if (Teach(b, reader)) GainXp(b, 10);
            return;
        }
        if (reader != null && TickCount >= b.NextCast - 2L * Def.TicksPerDay) { SetGoal(b, Goal.Flee); b.Target = reader; return; }
        if (b.Goal is Goal.Wander && (b.X != b.GoalX || b.Y != b.GoalY)) return;
        if (Rng.Chance(0.6)) { if (b.Goal != Goal.Rest) SetGoal(b, Goal.Rest); } else Wander(b);
    }

    private Creature? NearestReader(Creature b, int reach)
    {
        Creature? best = null;
        int near = reach + 1;
        foreach (var c in Creatures)
        {
            if (c == b || !c.Alive || c.Floor != b.Floor || c.Mind < 9 || c.Hidden || !c.Adult || c.Species.Book) continue;
            int d = Dist(c, b);
            if (d < near && CanSee(b.X, b.Y, c.X, c.Y)) (best, near) = (c, d);
        }
        return best;
    }

    /// <summary>Whoever can think wants that book. True if it runs after it.</summary>
    private bool ChaseBook(Creature c)
    {
        if (_books.Count == 0 || c.Mind < 9 || !c.Adult) return false;
        foreach (var b in _books)
        {
            if (!b.Alive || b.Floor != c.Floor || b.Species.Tier >= 3 || TickCount < b.NextCast || Dist(b, c) > c.Sight || !CanSee(c.X, c.Y, b.X, b.Y)) continue;
            if (Dist(b, c) <= 1) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return true; }
            SetGoal(c, Goal.Travel);
            c.Path = FindPath(c.X, c.Y, b.X, b.Y, 1500);
            return c.Path is { Count: > 0 };
        }
        return false;
    }

    // ---- The Ashbird ----

    public int BirdLives { get; private set; }
    private Item? _ash;
    private long _hatch;
    private int _birdLevel;

    private void AshDay()
    {
        if (Content.Items.Find(i => i.Id == "ash") is not { } def || Kind("ashbird") == null) return;
        if (_ash == null)
        {
            if (Creatures.Exists(c => c.Species.Reborn) || BirdLives > 0 && !Rng.Chance(0.02)) return;
            // The first one comes out of a great fire.
            if (BirdLives > 0 || TickCount < 30L * Def.TicksPerDay || !Rng.Chance(0.03)) return;
            int tile = Enumerable.Range(0, 60).Select(_ => RandomOpen(RandomDungeonFloor())).FirstOrDefault(t => KindAt(t)?.Id == "fire", -1);
            if (tile >= 0) Hatch(tile);
            return;
        }
        if (TickCount < _hatch) return;
        // Wherever somebody has carried the ash.
        int place = LooseItems.Find(l => l.Item == _ash) is { } lying ? lying.Y * W + lying.X
            : Corpses.Find(k => k.Items.Contains(_ash)) is { } body ? body.Y * W + body.X
            : Creatures.Find(c => c.Items.Contains(_ash) || c.Person?.Spares.Contains(_ash) == true) is { } bearer ? bearer.Y * W + bearer.X
            : Shops.Find(s => s.Stock.Contains(_ash)) is { } shop ? shop.Y * W + shop.X
            : Town?.Shop.Contains(_ash) == true && Town.Buildings.Find(b => b.Kind == "market") is { } market ? market.DoorY * W + market.DoorX : RandomOpen(RandomDungeonFloor());
        var ash = _ash;
        LooseItems.RemoveAll(l => l.Item == ash);
        foreach (var k in Corpses) k.Items.Remove(ash);
        foreach (var c in Creatures) if (c.Items.Remove(ash)) { Renew(c); c.Log(TickCount, "The ash in its bag has got up and flown away"); } else if (c.Person?.Spares.Remove(ash) == true) c.Log(TickCount, "The ash in their bag has got up and flown away");
        foreach (var s in Shops) s.Stock.Remove(ash);
        Town?.Shop.Remove(ash);
        _ash = null;
        Hatch(place);
    }

    private void Hatch(int tile)
    {
        bool town = HasTown && tile / W < FloorHeight;
        string form = town ? "hearthbird" : KindAt(tile)?.Id switch { "fire" or "light" => "sunbird", "dark" => "nightbird", _ => "ashbird" };
        if ((Kind(form) ?? Kind("ashbird")) is not { } kind) return;
        BirdLives++;
        var c = Appear(kind, tile, BirdLives == 1 ? "Rose out of the first great fire" : $"Rose from its own ash, for the {Nth(BirdLives - 1)} time");
        c.Name = "Ash";
        c.Level = Math.Clamp(_birdLevel + 1, 1, c.LevelCap);
        Renew(c);
        (c.Hp, c.Mp, c.Energy) = (c.MaxHp, c.MaxMp, c.MaxEnergy);
        Record(Importance.Historic, BirdLives == 1 ? $"A bird of fire has risen on {FloorText(FloorOf(tile / W))}. There is only one of its kind, and there will never be another"
            : town ? $"The ash on the market of {Town!.Name} has opened its wings. The bird looks around, and decides to stay" : $"The {kind.Name.ToLowerInvariant()} has risen from its ash on {FloorText(FloorOf(tile / W))}. This is its {Nth(BirdLives)} life", c);
    }

    private static string Nth(int n) => n switch { 1 => "first", 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth", _ => $"{n}{(n % 100 is > 10 and < 14 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" })}" };

    private void BurnDown(Creature bird)
    {
        if (Content.Items.Find(i => i.Id == "ash") is not { } def) return;
        _birdLevel = bird.Level;
        _ash = MakeItem(def, "All that was left of a bird");
        _hatch = TickCount + Rng.Between(2, 7) * Def.TicksPerDay;
        Drop(_ash, bird.X, bird.Y);
        LooseItems[^1].FadeTick = long.MaxValue / 4;
        Record(Importance.Major, $"The bird of fire has burned down to a small pile of ash {Where(bird.Y)}. It is still warm", bird);
    }

    /// <summary>The bird of the town sits on the roof and keeps people well.</summary>
    private void ThinkHearthbird(Creature c)
    {
        c.Energy = c.MaxEnergy;
        if (c.LastAttacker is { Alive: true } foe && TickCount - c.LastHurt < 60 && Dist(c, foe) <= 8 || (foe = Creatures.Find(o => o.Alive && InTown(o) && Invader(o))!) != null) { SetGoal(c, Goal.Fight); c.Target = foe; return; }
        if (TickCount % 200 < ThinkInterval) foreach (var o in Creatures) if (o.Person != null && InTown(o) && o.Hp < o.MaxHp) o.Hp = Math.Min(o.MaxHp, o.Hp + o.MaxHp * 0.1);
        if (c.Goal is Goal.Wander && (c.X != c.GoalX || c.Y != c.GoalY)) return;
        if (Rng.Chance(0.95)) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); } else Wander(c);
    }

    // ---- Coin Beetles ----

    public int CoinsEaten { get; private set; }

    /// <summary>In some chests a few of the coins are asleep.</summary>
    private void FindCoins(Creature c)
    {
        if (c.Person is not { } p || Kind("coin_beetle") == null) return;
        double found = Rng.Range(2, 12);
        p.Gold += found;
        if (!Rng.Chance(0.12)) return;
        p.CoinBeetles += Rng.Between(1, 3);
        // Nobody knows, not even the one who counts them.
    }

    private void CoinDay()
    {
        if (Town == null || Kind("coin_beetle") is not { } kind) return;
        foreach (var c in Creatures)
            if (c.Person is { CoinBeetles: > 0 } p && InTown(c)) { Town.CoinBeetles += p.CoinBeetles; p.CoinBeetles = 0; if (Town.CoinsHatch == 0) Town.CoinsHatch = TickCount + Rng.Between(4, 15) * Def.TicksPerDay; }
        if (Town.CoinBeetles > 0 && TickCount >= Town.CoinsHatch)
        {
            int n = Math.Min(8, Town.CoinBeetles * 2);
            var at = Town.Buildings.Find(b => b.Kind == "market");
            int tile = at != null ? at.DoorY * W + at.DoorX : W * FloorHeight / 2 + W / 2;
            Creature? first = null;
            for (int i = 0; i < n; i++) { var c = Spawn(kind, tile, special: false); c.LifeLog.Clear(); c.Log(TickCount, "Woke up in a money box"); first ??= c; }
            Town.CoinBeetles = 0;
            Town.CoinsHatch = 0;
            Record(Importance.Major, $"{Number(n).Capital()} coins in the cash box of {Town.Name} have opened their wings. Some of the money was never money", first);
        }
        int alive = 0;
        foreach (var c in Creatures)
        {
            if (!c.Species.Vermin || !InTown(c)) continue;
            if (Rng.Chance(0.3)) { Die(c, "being hit with a broom"); continue; }
            alive++;
        }
        if (alive == 0) return;
        double eaten = Math.Min(Town.Gold * 0.05 * alive, Town.Gold * 0.4);
        Town.Gold -= eaten;
        CoinsEaten += (int)eaten;
        // Nobody trusts a coin any more, so everything else becomes precious.
        foreach (var m in Content.Materials) if (Rng.Chance(0.3)) Town.Glut[m.Id] = Math.Clamp(Town.Glut.GetValueOrDefault(m.Id) + Rng.Range(-0.4, 0.3), -0.8, 1);
        if (alive >= 4 && Rng.Chance(0.3)) Record(Importance.Normal, $"In {Town.Name} people bite every coin before they take it. Sometimes the coin bites back");
    }

    // ---- The Collector ----

    /// <summary>Who has cheated death, and how often it was laughed at.</summary>
    public int Appointments { get; private set; }
    private readonly List<int> _ledger = [];
    private long _nextVisit;

    private bool HasCheated(Creature c) => c.Alive && !c.Species.Untouchable && !c.Species.Collects && !c.Species.Reborn && (c.Returned
        || c.IsGuardian && TickCount - c.BirthTick > c.Species.LifespanDays * 2 * Def.TicksPerDay
        || c.Species.Undead && (c.Species.Tier >= 3 || TickCount - c.BirthTick > 4L * Def.DaysPerYear * Def.TicksPerDay));

    private void CollectorDay()
    {
        if (Kind("grey_visitor") is not { } kind || Creatures.Exists(c => c.Species.Collects)) return;
        var names = Creatures.Where(HasCheated).ToList();
        double debt = names.Sum(c => c.Returned ? 2 : 1);
        // It keeps its hours: at least three years lie between two visits, however long the list has become.
        if (debt < 3 || _nextVisit > TickCount || !Rng.Chance(0.01 * Math.Min(debt, 10))) return;
        _nextVisit = TickCount + 3L * Def.DaysPerYear * Def.TicksPerDay;
        _ledger.Clear();
        _ledger.AddRange(names.OrderBy(c => c.BirthTick).Take(6).Select(c => c.Id));
        int stairs = HasTown ? StairTiles.Find(t => t / W < FloorHeight) : RandomOpen(0);
        var v = Appear(kind, stairs, $"Has come with {_ledger.Count} names on the list");
        v.Name = "The Collector";
        Record(News("collector", 2, Importance.Historic, Importance.Major), $"A calm grey figure has walked {(HasTown ? $"through {Town!.Name} and down the stairs" : "into the cave")}. It has a list, and there are {_ledger.Count} names on it. It does not look at anybody else", v);
    }

    private void ThinkCollector(Creature v)
    {
        (v.Energy, v.Hp, v.LastAttacker) = (v.MaxEnergy, v.MaxHp, null);
        while (_ledger.Count > 0 && Creatures.Find(c => c.Id == _ledger[0]) is not { Alive: true }) _ledger.RemoveAt(0);
        // The cat is the only one who gets a look.
        if (!v.Settled && Creatures.Find(c => c.Species.Lives > 1 && Dist(c, v) <= 6) is { } cat)
        {
            v.Settled = true;
            Record(Importance.Major, $"{cat.Name}, the dungeon cat, and the Collector have looked at each other for a long time. Then it turned a page and went on", cat);
        }
        if (_ledger.Count == 0)
        {
            Record(News("list empty", 1, Importance.Historic), $"The list is empty. The Collector has closed the book and gone, {(Appointments == 1 ? "after one appointment" : $"after {Appointments} appointments in this world")}", v);
            Show("burst", v.X, v.Y);
            v.DeathTick = TickCount;
            Note(v);
            return;
        }
        var next = Creatures.Find(c => c.Id == _ledger[0])!;
        if (Dist(v, next) <= 1)
        {
            _ledger.RemoveAt(0);
            Appointments++;
            Record(News("appointment", 6), $"The Collector has stopped in front of {next.FullName} and read out a date. {(next.IsGuardian ? "The post is free again" : next.Species.Undead ? "It was long ago" : "It had already passed")}", next);
            Die(next, "an appointment that could not be moved");
            return;
        }
        if (v.Goal == Goal.Travel && v.Path is { Count: > 0 } && v.Path[0] == next.Y * W + next.X) return;
        if (!TravelTo(v, next.X, next.Y, 80000)) { _ledger.RemoveAt(0); _ledger.Add(next.Id); if (_ledger.Count == 1) _ledger.Clear(); }
    }

    private void RarityDay()
    {
        GrimoireDay();
        AshDay();
        CoinDay();
        CollectorDay();
    }
}
