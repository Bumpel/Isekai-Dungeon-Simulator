namespace IsekaiSim;

public sealed partial class World
{
    /// <summary>Whom the player keeps an eye on, by number. Changes nothing in the world.</summary>
    public List<int> Watched { get; private set; } = [];

    /// <summary>Those whom a visitor should not miss, each with the reason. Nobody is named twice.</summary>
    public List<(Creature Who, string Why)> WorthWatching()
    {
        var list = new List<(Creature, string)>();
        var seen = new HashSet<Creature>();
        void Add(Creature? c, string why) { if (c is { Alive: true } && seen.Add(c)) list.Add((c, why)); }
        double year = Def.DaysPerYear * (double)Def.TicksPerDay;
        Add(DemonLord, "the Demon Lord");
        foreach (var h in Heroes) Add(h, "a hero who was called");
        Add(Core?.Guardian, "guards the dungeon core");
        Add(Rival?.Body, "carries a second heart of the dungeon");
        Add(CrownHolder, "wears the Heavy Crown");
        var living = Creatures.Where(c => c.Alive).ToList();
        foreach (var c in living.Where(c => c.Species.Collects)) Add(c, "has come with a list");
        foreach (var c in living.Where(c => c.Species.OnlyOne)) Add(c, c.Concept != null ? $"all of {c.Concept.Name.ToLowerInvariant()} in one being" : "there is only one of its kind");
        foreach (var c in living.Where(c => c.Species.Reborn || c.Species.Lives > 1)) Add(c, c.Species.Reborn ? BirdLives <= 1 ? "will not stay dead" : $"has risen from its ash {(BirdLives == 2 ? "once" : $"{BirdLives - 1} times")}" : $"has {c.Lives} lives left");
        foreach (var c in living.Where(IsReborn).OrderByDescending(c => c.TotalLevel).Take(3)) Add(c, "remembers another world");
        foreach (var c in living.Where(c => c.Shop != null)) Add(c, "keeps a shop down there");
        foreach (var c in living.Where(c => c.Contract is { Alive: true }).OrderByDescending(c => c.TotalLevel).Take(3)) Add(c, $"has a contract with {c.Contract!.Kind.ToLowerInvariant()}");
        Add(living.Where(c => c.Person == null).MaxBy(c => c.TotalLevel), "the strongest of the monsters");
        Add(living.Where(c => c.Person is { Job: "" }).MaxBy(c => c.TotalLevel), "the strongest of the adventurers");
        Add(living.Where(c => !c.Species.Untouchable && c.Person == null).MinBy(c => c.BirthTick) is { } old && (TickCount - old.BirthTick) / year >= 3 ? old : null, "the oldest of the monsters");
        if (living.MaxBy(c => c.Kills) is { Kills: >= 30 } killer) Add(killer, $"has killed {killer.Kills} times");
        if (living.MaxBy(c => c.VictimsOfGuild) is { VictimsOfGuild: >= 2 } terror) Add(terror, $"has killed {terror.VictimsOfGuild} of the guild");
        if (living.MaxBy(c => c.Children) is { Children: >= 25 } parent) Add(parent, $"has {parent.Children} children");
        if (living.Where(c => c.Generation > 0).MaxBy(c => c.Generation) is { Generation: >= 15 } late) Add(late, $"the {late.Generation}th generation of its line");
        if (living.MaxBy(c => c.Deeds[(int)Deed.Escaped]) is { } runner && runner.Deeds[(int)Deed.Escaped] >= 40) Add(runner, $"has escaped {runner.Deeds[(int)Deed.Escaped]:0} times");
        foreach (var c in living.Where(c => c.SealedUntil > 0).Take(3)) Add(c, "sits behind a seal");
        foreach (var c in living.Where(c => c.Oath != null).Take(2)) Add(c, "is dead, and still has something to do");
        foreach (var c in living.Where(c => c.FosterId > 0).Take(3)) Add(c, $"was raised by {c.FosterName}, of another kind");
        foreach (var c in living.Where(c => c.Captor != null).Take(2)) Add(c, "is held for ransom");
        // The last ones of a kind, but not of kinds that never were many.
        foreach (var (_, members) in Content.Lineages)
        {
            if (members[0].Undead || members[0].Untouchable || members[0].OnlyOne || !IsNative(members[0]) || members.Sum(m => Population[m.Index]) != 1) continue;
            if (living.Find(c => members.Contains(c.Species)) is { } last && !last.Species.Collects) Add(last, $"the last {members[0].Name.ToLowerInvariant()} in this world");
        }
        foreach (var c in living.Where(c => c.IsKeeper).OrderBy(c => c.Y)) Add(c, $"keeper of {FloorText(FloorOf(c.Y))}");
        return list;
    }
}

public sealed partial class World
{
    /// <summary>
    /// Somebody it would be good to follow: not the strongest, but one with something ahead. With the reason, in a sentence or two.
    /// "turn" chooses another one each time. Changes nothing in the world.
    /// </summary>
    public (Creature Who, string Why)? SomebodyToFollow(int turn)
    {
        var dice = new Rng((ulong)(TickCount / 100 * 977 + turn * 7919 + 13));
        var found = new List<(double Score, Creature Who, string Why)>();
        (double Score, Creature Who, string Why)? rest = null; // if nobody is remarkable yet
        foreach (var c in Creatures)
        {
            if (!c.Alive || c.Species.Undead || c.Species.Untouchable || c.Colony != null || c.Species.Rooted || c.Mind < 5 || Watched.Contains(c.Id) || c.IsGuardian || c.Species.Tier > 2 || c.Species.Worm || c.Captor != null) continue;
            double share = c.LifespanTicks > 0 ? (TickCount - c.BirthTick) / (double)c.LifespanTicks : 1, score = 0;
            if (share > 0.6) continue;
            var why = new List<string>();
            void Because(double worth, string text) { score += worth; if (why.Count < 3) why.Add(text); }
            string own = c.Person != null ? "their" : "its";
            if (c.Skills.Find(s => s.Source == SkillSource.Gift && s.Def.Rarity >= Rarity.Rare) is { } gift) Because(4 + (int)gift.Def.Rarity, $"born with {gift.Def.Name}");
            if (IsReborn(c)) Because(6, "remembers another world");
            if (c.FosterId > 0) Because(5, $"raised by {c.FosterName}, of another kind");
            if (c.Memories.Where(m => m.Feeling <= Hatred).MinBy(m => m.Feeling) is { } foe && Creatures.Exists(o => o.Id == foe.Id && o.Alive)) Because(4, $"has not forgotten {foe.Name}");
            if (RivalryOf(c) is { } rivals) Because(6, $"has a rival, {rivals.OtherName(c.Id)}, and it is {Score(rivals, c.Id)}");
            if (c.Items.Find(i => i.Name != "" || i.Def.Rarity >= Rarity.Epic) is { } thing) Because(3, $"carries {(thing.Name != "" ? thing.Name : A(thing.Def.Name))}");
            if (c.Person == null && c.Species.Evolutions.Count > 0 && c.LevelCap - c.Level is >= 0 and <= 3 and var left) Because(4, left == 0 ? "about to become something else" : $"{(left == 1 ? "one level" : $"{Number(left)} levels")} away from becoming something else");
            if (c.Person == null && c.MotherId >= 0)
            {
                int kin = Creatures.Count(o => o != c && o.Alive && o.MotherId == c.MotherId);
                if (kin is > 0 and < 7) Because(2, $"has {Number(kin)} {(kin == 1 ? "brother or sister" : "brothers and sisters")}");
                if (Creatures.Exists(o => o.Id == c.MotherId && o.Alive)) score += 1;
            }
            if (c.Person is { Job: "" } p) Because(2.5 + p.Rank * 0.4, $"has come here for {p.Motive}");
            if (c.Blood is { } blood && c.BloodStage < blood.Stages.Count) Because(3, $"carries the blood of {blood.Name}");
            if (why.Count == 0) why.Add(c.Adult ? "nothing is known about it yet, and that can change today" : "very young, and everything is still possible");
            string kind = c.Person?.Class is { } k ? $"{(c.Mask ?? c.Species).Name.ToLowerInvariant()} {k.Name.ToLowerInvariant()}" : c.Kind.ToLowerInvariant();
            var one = (score + dice.NextDouble() * 5, c, $"{c.Name}, {(c.Adult ? "" : "a young ").Trim()} {(c.Adult ? A(kind) : kind)}: {string.Join(", ", why)}".Replace("  ", " ").Replace(",  ", ", "));
            if (score >= 4) found.Add(one); else if (rest == null || one.Item1 > rest.Value.Score) rest = one;
        }
        if (found.Count == 0) return rest is { } any ? (any.Who, any.Why) : null;
        var best = found.MaxBy(f => f.Score);
        return (best.Who, best.Why);
    }

    /// <summary>Whoever is shown to somebody needs a name. Returns the one it had before.</summary>
    public string Introduce(Creature c)
    {
        string before = c.Name;
        if (!c.Notable) MakeNotable(c, "", quiet: true);
        return before;
    }

    /// <summary>What a returning reader should know first: at most six lines about the time since a moment.</summary>
    public List<(string Text, int Id)> Meanwhile(long since)
    {
        var lines = new List<(double Weight, long Tick, string Text, int Id)>();
        foreach (var s in Sagas.Where(s => !s.Open && s.Last >= since)) lines.Add((4 + s.Weight / 25, s.Last, $"{s.Title}: {s.Ending}", s.HeroId));
        for (int i = Chronicle.Count - 1; i >= 0 && Chronicle[i].Tick >= since; i--)
        {
            var e = Chronicle[i];
            if (e.Importance < Importance.Major || e.Text.StartsWith("The story of ")) continue;
            double w = (e.Importance == Importance.Historic ? 6 : 1.5) + (Watched.Contains(e.CreatureId) ? 5 : 0) - 1.5 * lines.Count(l => PatternOf(l.Text) == PatternOf(e.Text));
            lines.Add((w, e.Tick, e.Text, e.CreatureId));
        }
        return lines.OrderByDescending(l => l.Weight).Take(6).OrderBy(l => l.Tick).Select(l => (l.Text, l.Id)).ToList();
    }
}
