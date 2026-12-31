namespace IsekaiSim;

/// <summary>A quarrel between two families that has outlived those who began it.</summary>
public sealed class FeudStory
{
    public required int Id { get; init; }
    public string First { get; init; } = "";
    public string Second { get; init; } = "";
    public long Since { get; init; }
    public int Lives { get; internal set; }
    /// <summary>The weapon that has decided it so often that it is part of the story.</summary>
    public string Blade { get; internal set; } = "";
    public string Ended { get; internal set; } = "";
}

/// <summary>Turns of fate: feuds, seals, heroes who are called away, and a dungeon that turns over in its sleep.</summary>
public sealed partial class World
{
    // ---- The feud ----

    public List<FeudStory> Feuds { get; } = [];

    /// <summary>Which story a killing belongs to. The second death in a row begins one.</summary>
    private int FeudOf(Creature killer, Creature dead, int lives, int known)
    {
        var f = Feuds.Find(f => f.Id == known);
        if (f == null)
        {
            if (lives < 2) return 0;
            f = new FeudStory { Id = Feuds.Count + 1, First = dead.Name, Second = killer.Name, Since = TickCount, Lives = lives - 1 };
            Feuds.Add(f);
        }
        f.Lives++;
        if (killer.Equipped(ItemSlot.Weapon) is { } w)
        {
            if (w.Name == "" && f.Lives >= 3) { w.Name = WeaponName("Answer"); Renew(killer); }
            if (w.Name != "") f.Blade = w.Name;
            w.Log(TickCount, $"Took the life of {dead.Name} in the feud between {f.First} and {f.Second}");
        }
        if (f.Lives >= 3)
            Record(f.Lives >= 5 ? Importance.Historic : Importance.Major, f.Lives switch
            {
                3 => $"The feud that began between {f.First} and {f.Second} has taken its third life, {dead.FullName}. Somebody has made a song about it, and each side sings it differently",
                4 => $"{dead.FullName} is the fourth to die in the feud of {f.First} and {f.Second}. Hardly anybody remembers how it began",
                _ => $"{dead.FullName} is number {f.Lives} in the feud of {f.First} and {f.Second}. Nobody alive knows the reason",
            }, killer);
        return f.Id;
    }

    /// <summary>Sometimes two tired grandchildren meet, and nobody draws.</summary>
    private void FeudDay()
    {
        foreach (var c in Creatures)
        {
            if (!c.Alive || c.Personality.Bravery + 0.4 > c.Personality.Sociability + 0.55) continue;
            foreach (var m in c.Memories)
            {
                if (m.FeudId == 0 || m.Feeling > Hatred || Feuds.Find(f => f.Id == m.FeudId) is not { Ended: "" } f || f.Lives < 2) continue;
                if (Creatures.Find(o => o.Id == m.Id) is not { Alive: true } other || Dist(c, other) > 8 || other.Personality.Sociability < 0.45 || !Rng.Chance(0.25)) continue;
                f.Ended = $"{c.Name} and {other.Name} made peace";
                foreach (var o in Creatures) o.Memories.RemoveAll(x => x.FeudId == f.Id && x.Feeling < 0);
                Remember(c, other, 0.5, Cause.Peace);
                Remember(other, c, 0.5, Cause.Peace);
                MakeNotable(c, "ended a feud");
                MakeNotable(other, "ended a feud");
                Record(News("feud over", 2, Importance.Historic, Importance.Major), $"{c.FullName} and {other.FullName} have met, both with every reason to fight. They were tired. The feud of {f.First} and {f.Second} is over after {f.Lives} lives{(f.Blade != "" ? $", and {f.Blade} lies on the ground between them" : "")}", c);
                return;
            }
        }
        foreach (var f in Feuds)
            if (f.Ended == "" && TickCount - f.Since > 20L * Def.TicksPerDay && !Creatures.Exists(c => c.Memories.Exists(m => m.FeudId == f.Id && m.Feeling <= Hatred))) f.Ended = "Nobody is left to hate";
    }

    // ---- The sealed one ----

    public int Seals { get; private set; }
    public int SealsBroken { get; private set; }

    /// <summary>What cannot be killed is locked away. The seal is strong. The memory of it is not.</summary>
    private void SealDay()
    {
        foreach (var s in Creatures.Where(c => c.SealedUntil > 0).ToList())
        {
            if (!s.SealForgotten && TickCount > s.SealedUntil - 3L * Def.DaysPerYear * Def.TicksPerDay)
            {
                s.SealForgotten = true;
                Record(Importance.Normal, $"The last one in {Town?.Name ?? "the region"} who knew why nobody goes to that door on {FloorText(FloorOf(s.Y))} has moved away", s);
            }
            if (TickCount >= s.SealedUntil) { BreakSeal(s, null); continue; }
            if (!s.SealForgotten) continue;
            // A beautiful door. Nobody is told what it is for.
            var finder = Creatures.Find(c => c != s && c.Alive && c.Mind >= 10 && c.SealedUntil == 0 && Dist(c, s) <= 3 && c.Personality.Curiosity > 0.5);
            if (finder != null && Rng.Chance(0.3)) BreakSeal(s, finder);
        }
        if (Town == null || Creatures.Count(c => c.SealedUntil > 0) >= 2 || !Rng.Chance(0.08)) return;
        var heroes = Creatures.Where(c => c.Person is { Job: "", Rank: >= 3 } && c.SealedUntil == 0 && c.Captor == null).ToList();
        if (heroes.Count < 3) return;
        double best = heroes.Max(c => c.Threat0);
        var terror = Creatures.Where(c => c.Alive && c.Person == null && c.VictimsOfGuild >= 5 && c.Threat0 > best * 1.6 && !c.IsGuardian && Rival?.Body != c && c.SealedUntil == 0 && c.Colony == null && !c.Species.Untouchable && c.Duel == null && c.EvolvingTo == null).MaxBy(c => c.VictimsOfGuild);
        if (terror == null) return;
        LeaveBurrow(terror);
        if (terror.IsKeeper) LosePost(terror);
        terror.SealedUntil = TickCount + Rng.Between(7, 12) * (long)Def.DaysPerYear * Def.TicksPerDay;
        terror.SealForgotten = false;
        terror.Goal = Goal.Rest;
        terror.Target = null;
        Seals++;
        Town.Quests.RemoveAll(q => q.Wanted == terror);
        foreach (var p in Town.Parties) if (p.Quest?.Wanted == terror) p.Quest = null;
        var names = heroes.OrderByDescending(c => c.Threat0).Take(3).Select(c => c.Name).ToList();
        foreach (var h in heroes) GainXp(h, 40);
        Record(Importance.Historic, $"{terror.FullName} has killed {terror.VictimsOfGuild} of the guild, and no blade could end it. {names[0]}, {names[1]} and {names[2]} have locked it behind a seal on {FloorText(FloorOf(terror.Y))} and left a warning on the door", terror);
    }

    private void BreakSeal(Creature s, Creature? by)
    {
        s.SealedUntil = 0;
        s.SealForgotten = false;
        SealsBroken++;
        // It had time to think.
        s.Level = Math.Min(s.LevelCap, s.Level + 4);
        s.LifespanTicks = Math.Max(s.LifespanTicks, TickCount - s.BirthTick + 40L * Def.TicksPerDay);
        Renew(s);
        (s.Hp, s.Mp, s.Energy) = (s.MaxHp, s.MaxMp, s.MaxEnergy * 0.3);
        s.Feeding = true;
        if (by != null) by.Log(TickCount, "Found a very beautiful door, and opened it");
        Record(Importance.Historic, by != null ? $"{by.FullName} has found a beautiful door on {FloorText(FloorOf(s.Y))}. There was a warning on it, in letters that nobody can read any more. {s.FullName} is free, and hungry" : $"The seal on {FloorText(FloorOf(s.Y))} has grown thin with the years. {s.FullName} is free, and nobody remembers the name", s);
    }

    // ---- Called away ----

    private readonly List<(Creature Who, long Tick, List<int> Friends)> _elsewhere = [];
    public int CalledAway { get; private set; }

    /// <summary>In the middle of a fight, another world asks for a hero. True if somebody was called.</summary>
    private bool AnotherWorldCalls(Creature c)
    {
        if (c.Person is not { Job: "", Rank: >= 3 } || c.Captor != null || c.Mask != null || _elsewhere.Count >= 2 || c.Guest != null || !Rng.Chance(0.004)) return false;
        return CallAway(c);
    }

    /// <summary>Takes an adventurer out of this world for a while. True if it was possible.</summary>
    public bool CallAway(Creature c)
    {
        if (!c.Alive || c.Person is not { Job: "" } p) return false;
        CalledAway++;
        var friends = p.Party?.Members.Where(m => m != c).Select(m => m.Id).ToList() ?? [];
        if (p.Party is { } party)
        {
            party.Members.Remove(c);
            foreach (var m in party.Members) m.Log(TickCount, $"Saw {c.Name} disappear in light, in the middle of a sentence");
            if (party.Members.Count == 0) EndParty(party); else { if (party.Leader == c) party.Leader = party.Members[0]; TurnBack(party, $"{c.Name} was simply gone"); }
        }
        p.Party = null;
        Show("levelup", c.X, c.Y);
        Record(Importance.Historic, $"{c.FullName} has disappeared in a circle of light, in the middle of a fight. Another world has summoned a hero, and it was not asked whether this one has time", c);
        (c.Target, c.LastAttacker, c.Path) = (null, null, null);
        c.Goal = Goal.Idle;
        _elsewhere.Add((c, TickCount + (long)(Rng.Range(0.8, 3.5) * Def.DaysPerYear * Def.TicksPerDay), friends));
        (c.DeathTick, c.Departed) = (TickCount, true); // not dead, only not here
        Note(c);
        return true;
    }

    private void ReturnDay()
    {
        foreach (var gone in _elsewhere.Where(e => TickCount >= e.Tick).ToList())
        {
            _elsewhere.Remove(gone);
            var c = gone.Who;
            long away = Math.Max(1, (TickCount - c.DeathTick) / Def.TicksPerDay);
            int home = HasTown ? StairTiles.Find(t => t / W < FloorHeight) : RandomOpen(0);
            (c.DeathTick, c.Departed) = (-1, false);
            (c.X, c.Y, c.PrevX, c.PrevY, c.LastMoveTick) = (home % W, home / W, home % W, home / W, TickCount);
            c.LifespanTicks = Math.Max(c.LifespanTicks, TickCount - c.BirthTick + 200L * Def.TicksPerDay);
            c.Level = Math.Min(c.LevelCap, c.Level + Rng.Between(5, 12));
            if (c.Person != null) { c.Person.Rank = Math.Min(6, c.Person.Rank + 1); c.Person.Gold += 200; c.Person.Motive = "nobody here would believe it"; }
            var strange = Content.Gifts.Where(g => g.Rarity is Rarity.Epic or Rarity.Legendary && g.Allowed[c.Species.Index] && !KnowsOrOutgrew(c, g)).ToList();
            SkillDef? gift = strange.Count > 0 ? Rng.Pick(strange) : null;
            if (gift != null) Give(c, gift, SkillSource.Gift, 3);
            c.Title = "Twice-Summoned";
            Renew(c);
            (c.Hp, c.Mp, c.Energy) = (c.MaxHp, c.MaxMp, c.MaxEnergy);
            int left = gone.Friends.Count(id => Creatures.Exists(o => o.Id == id && o.Alive));
            c.Log(TickCount, $"Is back. {(gone.Friends.Count == 0 ? "Nobody had missed them" : left == 0 ? "All the friends from back then are dead" : left == gone.Friends.Count ? "The friends are older, and still here" : $"{left} of {gone.Friends.Count} friends are still alive")}");
            Record(Importance.Historic, $"{c.FullName} is back, {TextTools.Counted((int)away, "day")} later here and many years later there, in strange clothes{(gift != null ? $" and with a skill that no teacher here knows, {gift.Name}" : "")}. {(gone.Friends.Count > 0 && left == 0 ? "The party from back then lies in the graveyard" : "They have saved a world, they say. It was a different one")}", c);
            _newborn.Add(c);
        }
    }

    // ---- The dungeon turns over ----

    public int Overturns { get; private set; }

    private void OverturnDay()
    {
        if (Core is not { Temper: Temper.Cunning, Level: >= 2 } core || Floors.Count - FirstDungeonFloor < 4 || core.Mana < 900 || Rival != null || Peace || Duels.Count > 0 || Calamities.Count > 0 || Raids.Count > 0 || !Rng.Chance(0.6 / Def.DaysPerYear)) return;
        var free = Enumerable.Range(FirstDungeonFloor, Floors.Count - FirstDungeonFloor).Where(z => z != FloorOf(core.Y)).ToList();
        if (free.Count < 2) return;
        int a = Rng.Pick(free);
        free.Remove(a);
        int b = Rng.Pick(free);
        Overturn(a, b);
        Spend(600);
        Did("floors turned over");
        Record(Importance.Historic, $"In one night the dungeon has turned over in its sleep. {Floors[Math.Min(a, b)].Name} now lies on {FloorText(Math.Min(a, b))}, and {Floors[Math.Max(a, b)].Name} on {FloorText(Math.Max(a, b))}. Every map in town is wrong");
        if (Town != null) { foreach (int z in new[] { a, b }) Town.Danger[FloorNumber(z)] = 0; }
    }

    /// <summary>Changes the places of two floors with everything on them. Only the stairs stay where they are.</summary>
    public void Overturn(int a, int b)
    {
        int size = W * FloorHeight, shift = (b - a) * FloorHeight;
        int Row(int y) => FloorOf(y) == a ? y + shift : FloorOf(y) == b ? y - shift : y;
        int Tile(int t) => t < 0 ? t : Row(t / W) * W + t % W;
        void Swap<T>(T[] all) { if (all.Length < Floors.Count * size) return; var keep = all[(a * size)..((a + 1) * size)]; Array.Copy(all, b * size, all, a * size, size); keep.CopyTo(all, b * size); }

        // The floors change places, but the depths keep their density.
        MeasureMana();
        double denseA = DensityOf(a), denseB = DensityOf(b);
        (Floors[a], Floors[b]) = (Floors[b], Floors[a]);
        Swap(Rock); Swap(Mana); Swap(Moss); Swap(ManaKind); Swap(Biome); Swap(Surface); Swap(Burrow); Swap(_burrowUse); Swap(Nest); Swap(_digProgress); Swap(_growth); Swap(_manaBefore);
        (_openTiles[a], _openTiles[b]) = (_openTiles[b], _openTiles[a]);
        MeasureMana();
        SetDensity(a, denseA);
        SetDensity(b, denseB);
        MeasureMana();
        for (int i = 0; i < Waystones.Count; i++) Waystones[i] = Tile(Waystones[i]);
        for (int i = 0; i < BurrowTiles.Count; i++) BurrowTiles[i] = Tile(BurrowTiles[i]);

        foreach (var c in Creatures.Concat(_newborn).Concat(CitizensBelow()))
        {
            (c.Y, c.PrevY, c.GoalY) = (Row(c.Y), Row(c.PrevY), Row(c.GoalY));
            c.Path = null;
            if (c.Goal is not (Goal.Rest or Goal.Hide)) { c.Goal = Goal.Idle; c.Target = null; }
            c.HomeFloor = c.HomeFloor == a ? b : c.HomeFloor == b ? a : c.HomeFloor;
            c.PostTile = Tile(c.PostTile);
        }
        foreach (var k in Corpses) k.Y = Row(k.Y);
        foreach (var l in LooseItems) l.Y = Row(l.Y);
        foreach (var l in LooseCores) l.Y = Row(l.Y);
        foreach (var k in Chests) k.Y = Row(k.Y);
        foreach (var s in Shops) s.Y = Row(s.Y);
        foreach (var r in Raids) r.HomeTile = Tile(r.HomeTile);
        var traps = Traps.ToList();
        Traps.Clear();
        foreach (var (tile, trap) in traps) { trap.Y = Row(trap.Y); Traps[Tile(tile)] = trap; }
        foreach (var c in Creatures) if (c.IsKeeper && c.Title.StartsWith("Keeper of Floor ")) c.Title = $"Keeper of Floor {FloorNumber(FloorOf(c.Y) == a ? a : FloorOf(c.Y) == b ? b : FloorOf(c.Y))}";
        foreach (var p in Places) { p.Y = Row(p.Y); for (int i = 0; i < p.Tiles.Count; i++) p.Tiles[i] = Tile(p.Tiles[i]); }
        foreach (var m in Moods) m.Floor = m.Floor == a ? b : m.Floor == b ? a : m.Floor;
        _placeAt = [];
        foreach (var k in Colonies)
        {
            (k.NestY, k.AlarmY, k.FoodY) = (Row(k.NestY), Row(k.AlarmY), Row(k.FoodY));
            for (int i = 0; i < k.NestTiles.Count; i++) k.NestTiles[i] = Tile(k.NestTiles[i]);
            k.HomeDist = null;
            k.HomeStale = true;
        }
        // The stairs have stayed, so there has to be a way to them.
        foreach (int t in StairTiles)
        {
            int z = FloorOf(t / W);
            if (z != a && z != b) continue;
            ClearStairs(t, z);
        }
        foreach (int z in new[] { a, b }) _openTiles[z] = Enumerable.Range(z * size, size).Count(t => !Rock[t]);
        Traps.Keys.Where(t => _link[t] != 0).ToList().ForEach(t => Traps.Remove(t));
        _burrowStart = [];
        InitGrid();
        StairUse.Clear();
        Overturns++;
    }

    private void ClearStairs(int tile, int z)
    {
        void Clear(int t) { if (IsEdge(t % W, t / W - z * FloorHeight)) return; Rock[t] = false; if (Burrow[t]) { Burrow[t] = false; BurrowTiles.Remove(t); _burrowUse[t] = 0; foreach (var c in Creatures) if (c.Hidden && c.Y * W + c.X == t) c.Hidden = false; } }
        // Straight to the nearest place that belongs to the great cave of this floor.
        var cave = GreatCave(z);
        int best = cave.MinBy(t => Math.Max(Math.Abs(t % W - tile % W), Math.Abs(t / W - tile / W)));
        int x = tile % W, y = tile / W;
        Clear(tile);
        for (int guard = 0; (x != best % W || y != best / W) && guard < 500; guard++)
        {
            if (x != best % W) x += Math.Sign(best % W - x); else y += Math.Sign(best / W - y);
            Clear(y * W + x);
        }
    }

    /// <summary>The largest connected open space of a floor.</summary>
    private List<int> GreatCave(int z)
    {
        int size = W * FloorHeight, start = z * size;
        var seen = new bool[size];
        List<int> largest = [];
        for (int i = 0; i < size; i++)
        {
            if (seen[i] || Rock[start + i]) continue;
            var part = new List<int> { start + i };
            seen[i] = true;
            for (int n = 0; n < part.Count; n++)
                foreach (int d in new[] { 1, -1, W, -W })
                {
                    int t = part[n] + d - start;
                    if (t < 0 || t >= size || seen[t] || Rock[start + t] || Math.Abs(t % W - (part[n] - start) % W) > 1) continue;
                    seen[t] = true;
                    part.Add(start + t);
                }
            if (part.Count > largest.Count) largest = part;
        }
        return largest;
    }

    private void TurnsDay()
    {
        FeudDay();
        SealDay();
        ReturnDay();
        OverturnDay();
    }
}
