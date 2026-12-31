namespace IsekaiSim;

/// <summary>What people in this world believe. See data/lore.</summary>
public sealed class LoreDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Text { get; init; } = "";
}

/// <summary>
/// Small things that follow from everything else: a core that waits for visitors, traffic of souls in both directions, the dead
/// with their habits, and what the town makes of it all. None of them is great. Together they make it one world.
/// </summary>
public sealed partial class World
{
    private long _lastVisitor, _lastMiracle = -1, _soulGone = -1;
    private int _soulsSeen, _calledSeen, _cleanest;
    private readonly HashSet<int> _echoed = [];

    /// <summary>True only the first time for this creature and this kind of story.</summary>
    private bool Once(Creature c, int story) => _echoed.Add(c.Id * 16 + story);

    private void EchoDay()
    {
        LonelyCore();
        CoreOverflows();
        if (TickCount / Def.TicksPerDay % 2 != 0) return;
        Traffic();
        Habits();
        foreach (var c in Creatures)
        {
            if (!c.Alive) continue;
            double days = (TickCount - c.BirthTick) / (double)Def.TicksPerDay;
            // Letters that do not come.
            if (c.Species.Lineage == "angel" && c.Species.Tier >= 1 && days > 4 * Def.DaysPerYear && c.Bond == Bond.None && Rng.Chance(0.05) && Creatures.Exists(o => o != c && o.Alive && o.Species.Lineage == "angel") && Once(c, 1))
            {
                c.Log(TickCount, "Asked the others whether they have had a letter");
                Record(News("letters", 1), $"{c.FullName} has asked the other angels whether they have had a letter. They have not", c);
            }
            // A slime that has done more for the peace of the dead than the temple.
            if (c.Species.Lineage == "slime" && c.Deeds[(int)Deed.CorpsesEaten] >= 100 && c.Deeds[(int)Deed.CorpsesEaten] > _cleanest * 1.5 && Once(c, 2))
            {
                _cleanest = (int)c.Deeds[(int)Deed.CorpsesEaten];
                MakeNotable(c, "has tidied up a hundred dead");
                Record(News("clean floor", 2), $"{FloorText(FloorOf(c.Y)).Capital()} is very clean. {c.Name} has seen to it, and nobody has asked it to", c);
            }
        }
        // A bargain that did not come about.
        if (Rng.Chance(0.05) && Creatures.Find(c => c.Alive && c.Species.Lineage == "demon" && c.Mind >= 6) is { } imp && Creatures.Find(o => o.Alive && o.Concept != null && Dist(o, imp) <= 6) is { } wisp && Once(imp, 3))
        {
            imp.Log(TickCount, $"Offered {wisp.Name} a contract. It was read twice and handed back");
            Record(News("bargain", 1), $"{A(imp.Kind.ToLowerInvariant()).Capital()} has offered {A(wisp.Kind.ToLowerInvariant())} a contract. It has read it twice and gone", imp);
        }
    }

    /// <summary>It makes rooms because somebody could come. When nobody does for a month, it puts something nice beside the stairs.</summary>
    private void LonelyCore()
    {
        if (Town == null || Core == null || !HasTown) return;
        if (_lastVisitor == 0 || Creatures.Exists(c => c.Person != null && !InTown(c))) { _lastVisitor = TickCount; return; }
        if (TickCount - _lastVisitor < 20L * Def.TicksPerDay || Core.Mana < Def.Core!.ChestCost) return;
        _lastVisitor = TickCount;
        int stairs = StairsTo(StairTiles.Find(t => t / W < FloorHeight));
        for (int i = 0; i < 60; i++)
        {
            int x = stairs % W + Rng.Between(-4, 4), y = stairs / W + Rng.Between(-4, 4), t = y * W + x;
            if (!Open(x, y) || FloorOf(y) != FirstDungeonFloor || _link[t] != 0 || Burrow[t] || Nest[t] || Traps.ContainsKey(t) || Chests.Exists(k => k.X == x && k.Y == y) || !Content.Items.Exists(d => d.InChests)) continue;
            var chest = new Chest { X = x, Y = y };
            chest.Items.Add(MakeItem(Rng.Pick(Content.Items.Where(d => d.InChests && d.Rarity == Rarity.Uncommon).DefaultIfEmpty(Content.Items.First(d => d.InChests)).ToList()), "Put beside the stairs by the dungeon, where somebody would see it"));
            Chests.Add(chest);
            Spend(Def.Core.ChestCost);
            Did("invitations");
            Record(News("lonely", 1), "Nobody has come down for weeks. The dungeon has put a chest right beside the stairs");
            return;
        }
    }

    /// <summary>More mana than it can hold. It lets go of it in one long breath, and that is felt on every floor.</summary>
    private void CoreOverflows()
    {
        if (Core == null || Floors.Count < 3 || WaveStrength > 0 || Core.FloorsGrown < Def.DeeperFloors.Count || Core.Mana < 9000 || Rules.Waves == WaveRate.Off || TickCount - WaveEnd < 25L * Def.TicksPerDay || !Rng.Chance(0.02)) return;
        double given = Core.Mana * 0.45, strength = Math.Clamp(0.3 + given / 40000, 0.35, 1.1);
        Spend(given);
        Did("great breaths");
        Record(News("overflow", 2, Importance.Historic, Importance.Major), $"The dungeon core has gathered more mana than it can hold, {given + Core.Mana:#,0} of it. It has let go of half in one long breath");
        StartWave(strength, 8, Math.Max(0, Floors.Count - (int)Math.Ceiling(Floors.Count * Math.Min(1, strength + 0.15))));
    }

    /// <summary>One is taken, and one is sent.</summary>
    private void Traffic()
    {
        if (CalledAway > _calledSeen) (_calledSeen, _soulGone) = (CalledAway, TickCount);
        if (SoulsArrived <= _soulsSeen) return;
        _soulsSeen = SoulsArrived;
        if (_soulGone < 0 || TickCount - _soulGone > 30L * Def.TicksPerDay) return;
        _soulGone = -1;
        Record(News("traffic", 1), "One was taken, and one was sent. The guild has checked it. The number is right");
    }

    /// <summary>What gets up is not the person. It is the habit.</summary>
    private void Habits()
    {
        if (!Rng.Chance(0.2)) return;
        var c = Creatures.Where(c => c.Alive && c.Species.Undead && c.Notable && c.Oath == null && TickCount - c.BirthTick > 3L * Def.TicksPerDay && c.HomeFloor == FloorOf(c.Y) && c.Name.StartsWith("Risen ")).OrderByDescending(c => c.TotalLevel).FirstOrDefault(c => !_echoed.Contains(c.Id * 16 + 4));
        if (c == null || !Once(c, 4)) return;
        c.Log(TickCount, "Still does every evening what it did when it was alive");
        Record(News("habit", 2), $"{c.FullName} has walked the same corridor of {FloorText(FloorOf(c.Y))} every evening. {Rng.Pick(["It used to be a way home", "Nobody has told it that it may stop", "It waits at the same corner for the same friend"])}", c);
    }

    /// <summary>What they say in town between two issues of the paper. Uses the dice of the paper, because words must not change what happens.</summary>
    private string? WordOfMouth(Rng dice)
    {
        var said = new List<string>();
        double year = Def.DaysPerYear * (double)Def.TicksPerDay;
        if (_lastMiracle < 0 || TickCount - _lastMiracle > year) said.Add("The priest says that the One Who Looks is looking elsewhere. The baker says that this is why the bread is good.");
        else if (TickCount - _lastMiracle < 10L * Def.TicksPerDay) said.Add("Something happened that has no other explanation. In the temple they had to put out more chairs.");
        if (Creatures.Find(c => c.Alive && c.Person is { Job: "" } && c.Contract is { Alive: true }) is { } bound) said.Add($"They say that {bound.Name} has forgotten something important for a spirit, and looked happy about it.");
        if (WaveStrength > 0 && WaveReach <= FirstDungeonFloor + 2) said.Add("The well was humming on Tuesday. The mayor has forbidden it, and now it hums at night.");
        if (Creatures.Exists(c => c.Species.Mimic && c.VictimsOfGuild > 0)) said.Add("If a chest is warm, close it and say sorry. It costs nothing.");
        if (_soulsSeen > 0) said.Add("A child on the market says that it used to drive a tram. Nobody knows what a tram is.");
        if (Places.Exists(p => p.Def.Rule == PlaceRule.Well && p.FoundBy != "")) said.Add("Everyone who has thrown a coin into the well down there says that it was a joke. Everyone remembers exactly what they wished for.");
        if (Places.Find(p => p.Def.Rule == PlaceRule.Library && p.FoundBy != "") is { } library) said.Add($"The school has asked the guild to bring books from {library.Name}. The guild has asked how badly.");
        if (Moods.Count > 0 && dice.Chance(0.6)) said.Add($"{Moods[0].Def.Name} on {FloorText(Moods[0].Floor)} at the moment. Pack accordingly.");
        if (DemonLord != null) said.Add("The price of doors has doubled. The carpenter is embarrassed about it, but not very.");
        if (Appointments > 0) said.Add("A grey gentleman has asked for the way to the stairs. He knew the innkeeper's birthday. He knew another date too, but was too kind to mention it.");
        said.AddRange(TalkOfTheTown());
        return said.Count == 0 ? null : dice.Pick(said);
    }
}
