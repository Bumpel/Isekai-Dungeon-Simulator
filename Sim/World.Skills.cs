namespace IsekaiSim;

/// <summary>Learning, training, gifts, inheritance and bloodlines.</summary>
public sealed partial class World
{
    private const int GrowthInterval = 100;
    private readonly HashSet<string> _uniqueTaken = [];
    public List<Bloodline> Bloodlines { get; } = [];
    /// <summary>How often each skill was gained, by source. For balancing.</summary>
    public Dictionary<(string Skill, SkillSource Source), int> SkillStats { get; } = [];

    public bool Give(Creature c, SkillDef def, SkillSource source, int level = 1)
    {
        if (!def.Allowed[c.Species.Index] && !_free) return false;
        // A skill that breaks the rules belongs to one life. It cannot be taught or inherited, except by a class that is built on it, and except for a word.
        if (def.Rule != SkillRule.None && source is SkillSource.Taught or SkillSource.Inherited or SkillSource.Remembered && def.Rule != SkillRule.SecretWord && !_free && c.Person?.Class?.Skills.Contains(def.Id) != true) return false;
        if (Decrees.Count > 0 && Unlearnable(def, source)) return false;
        if (c.Find(def.Id) is { } known)
        {
            if (known.Level >= level) return false;
            known.Level = level;
            c.SkillsChanged();
            return true;
        }
        if (def.Rarity == Rarity.Unique && !_uniqueTaken.Add(def.Id) && !_free) return false;
        double hurt = Math.Max(0, c.MaxHp - c.Hp);
        c.Skills.Add(new Skill { Def = def, Source = source, Level = level, Mark = c.Deeds[(int)def.Training], Worth = SkillWorth.GetValueOrDefault(def.Id) });
        c.SkillsChanged();
        c.Hp = Math.Max(0.1, c.MaxHp - hurt);
        SkillStats[(def.Id, source)] = SkillStats.GetValueOrDefault((def.Id, source)) + 1;
        return true;
    }

    private void Announce(Creature c, SkillDef def, string how)
    {
        how = how.Contains("{0}") ? how.Replace("{0}", def.Name) : $"{how} {def.Name}";
        // One event, one line: whoever is about to be reported on does not need an introduction as well.
        if (def.Rarity >= Rarity.Epic) MakeNotable(c, how, quiet: true);
        string text = $"{c.FullName} {how}"; // only now, because it may just have got a name
        if (def.Rarity >= Rarity.Legendary) Record(def.Rarity >= Rarity.Unique ? Importance.Major : News($"skill {def.Id}", 2), $"{text} ({def.Rarity.ToString().ToLowerInvariant()} skill)", c);
        else if (def.Rarity >= Rarity.Rare) Record(Importance.Normal, $"{text} ({def.Rarity.ToString().ToLowerInvariant()} skill)", c);
        else c.Log(TickCount, $"{char.ToUpperInvariant(how[0])}{how[1..]}");
    }

    private void ForgetUnique(Creature c)
    {
        // A unique skill returns to the world when its holder dies.
        foreach (var s in c.Skills)
            if (s.Def.Rarity == Rarity.Unique) _uniqueTaken.Remove(s.Def.Id);
    }

    /// <summary>Called now and then for every creature: turns deeds into skills and levels.</summary>
    private void Grow(Creature c)
    {
        bool changed = false;
        for (int i = 0; i < c.Skills.Count; i++)
        {
            var s = c.Skills[i];
            double done = c.Deeds[(int)s.Def.Training];
            while (s.Level < 10 && done - s.Mark >= s.Def.TrainingStep * s.Level)
            {
                s.Mark += s.Def.TrainingStep * s.Level;
                s.Level++;
                changed = true;
                if (s.Level % 5 == 0) c.Log(TickCount, $"{s.Def.Name} reached level {s.Level}");
            }
            if (s.Level < 10 || s.Def.Next == null || c.Knows(s.Def.Next.Id)) continue;
            c.Skills.RemoveAt(i--);
            c.SkillsChanged();
            if (Give(c, s.Def.Next, s.Source)) Announce(c, s.Def.Next, $"advanced {s.Def.Name} to");
        }
        if (changed) { c.SkillsChanged(); c.Hp = Math.Min(c.Hp, c.MaxHp); }

        // Whoever has made room learns the next one faster, but not the one it has given away. See SkillRules.cs.
        double eager = c.RuleState is { Eager: true } ? 2 : 1;
        var given = c.RuleState is { Forgotten.Count: > 0 } empty ? empty.Forgotten : null;
        // Most of this list is out of reach for most creatures, so the questions that cost nothing come first.
        bool full = c.SlotsUsed >= c.Slots;
        int rules = RulesLearned(c);
        double most = 3 * eager, mind = c.Mind; // nobody has more talent than that
        double[] deeds = c.Deeds;
        bool gifted = c.Affinity.Count > 0;
        foreach (var def in Content.LearnableFor(c.Species))
        {
            var learn = def.Learn!;
            double had = deeds[(int)learn.Deed];
            if (had * most < learn.Amount || mind < learn.MinMind || had <= 0) continue;
            if (def.Rule == SkillRule.None ? full : rules >= MostRules || def.Rule == SkillRule.MakeRoom && !full) continue; // a rule needs no slot, see SkillRules.cs
            double talent = gifted ? eager * (1 + 2 * c.Affinity.GetValueOrDefault(def.Id)) : eager;
            if (had * talent < learn.Amount || HardToLearn.Count > 0 && had * talent < learn.Amount * DeedNeeded(def.Id) || !FromLife(c, def)) continue;
            if (learn.Also.Count > 0 && !HasDone(c, learn.Also, talent) || given != null && given.Contains(def.Id)) continue;
            if (learn.Wields != "" && c.Equipped(ItemSlot.Weapon)?.Def.Kind != learn.Wields) continue;
            if (KnowsOrOutgrew(c, def) || !KnowsAll(c, learn.Requires)) continue;
            if (Give(c, def, SkillSource.Learned)) { Announce(c, def, "learned"); (full, rules, mind) = (c.SlotsUsed >= c.Slots, RulesLearned(c), c.Mind); if (eager > 1) (eager, c.RuleState!.Eager) = (1, false); }
        }

        foreach (var def in Content.MergesFor(c.Species))
        {
            if (c.Knows(def.Id) || !FromLife(c, def) || !KnowsAll(c, def.MergedFrom)) continue;
            // What cost no slot before does not cost one afterwards.
            bool free = c.Skills.Where(s => def.MergedFrom.ContainsKey(s.Def.Id)).All(s => s.Source is not (SkillSource.Learned or SkillSource.Absorbed or SkillSource.Remembered or SkillSource.Merged));
            c.Skills.RemoveAll(s => def.MergedFrom.ContainsKey(s.Def.Id));
            c.SkillsChanged();
            c.Hp = Math.Min(c.Hp, c.MaxHp);
            if (Give(c, def, free ? SkillSource.Inherited : SkillSource.Merged)) Announce(c, def, "merged skills into");
        }

        AwakenBlood(c);
        GrowCore(c);
        if (!c.Alive) return; // a cracked core can kill
        GrowBody(c);
        DiscoverElement(c);
        ConsiderTools(c);
        ConsiderCrafting(c);
        ConsiderPromotion(c);
        ConsiderEvolution(c);
    }

    /// <summary>Some skills of the undead come from what they were in life.</summary>
    private static bool FromLife(Creature c, SkillDef def) => def.Origin.Count == 0 || c.InLife != null && (def.Origin.Contains(c.InLife.Id) || def.Origin.Contains(c.InLife.Lineage));

    private static bool KnowsAll(Creature c, Dictionary<string, int> needed)
    {
        foreach (var (id, level) in needed) if (!c.Knows(id, level)) return false;
        return true;
    }

    /// <summary>True if the creature has the skill, or something it already turned into.</summary>
    private bool KnowsOrOutgrew(Creature c, SkillDef def)
    {
        foreach (var s in c.Skills) if (s.Def == def || s.Def.Outgrown.Contains(def.Id)) return true;
        return false;
    }

    // ---- Birth ----

    private void BornSkills(Creature c, Creature? mother, Creature? father)
    {
        foreach (var def in c.Species.SkillDefs) Give(c, def, SkillSource.Species);
        if (mother != null) { Inherit(c, mother, father ?? mother); InheritParts(c, mother, father ?? mother); InheritMana(c, mother, father ?? mother); }

        LuckyBirth(c, mother, father);
        if (!Rng.Chance(Def.GiftChance) || Content.Gifts.Count == 0) return;
        double roll = Rng.NextDouble();
        var rarity = roll < 0.002 ? Rarity.Unique : roll < 0.02 ? Rarity.Legendary : roll < 0.08 ? Rarity.Epic : roll < 0.30 ? Rarity.Rare : Rarity.Uncommon;
        var choices = Content.Gifts.Where(g => g.Rarity == rarity && g.Allowed[c.Species.Index] && !c.Knows(g.Id)
            && !(rarity == Rarity.Unique && _uniqueTaken.Contains(g.Id))).ToList();
        if (choices.Count == 0) return;
        var gift = Rng.Pick(choices);
        if (Give(c, gift, SkillSource.Gift)) Announce(c, gift, "was born with");
    }

    private void Inherit(Creature c, Creature mother, Creature father)
    {
        // Children learn faster what their parents mastered. After enough generations they are born with it.
        foreach (var parent in mother == father ? [mother] : new[] { mother, father })
        {
            double share = mother == father ? 1 : 0.5;
            foreach (var s in parent.Skills)
            {
                if (s.Def.Rarity == Rarity.Unique || s.Source is SkillSource.Species or SkillSource.Blood or SkillSource.Evolution or SkillSource.Attuned) continue;
                string id = s.Def.Id;
                c.Affinity[id] = Math.Min(1, c.Affinity.GetValueOrDefault(id) + share * (0.3 + s.Level / 10.0));
                if (s.Level >= 2)
                    c.Streak[id] = Math.Max(c.Streak.GetValueOrDefault(id), parent.Streak.GetValueOrDefault(id) + 1);
            }
            foreach (var (id, a) in parent.Affinity)
                if (!parent.Knows(id) && a > 0.1) c.Affinity[id] = Math.Min(1, c.Affinity.GetValueOrDefault(id) + share * a * 0.4);
        }
        foreach (var (id, generations) in c.Streak.OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            if (generations < Def.GenerationsToInherit * DeedNeeded(id) || !Rng.Chance(0.5)) continue;
            var def = Content.Skills.Find(s => s.Id == id)!;
            if (!Give(c, def, SkillSource.Inherited)) continue;
            c.Log(TickCount, $"Born with {def.Name}, mastered by {generations} generations before");
            if (_inheritedBefore.Add((c.Species.Lineage, id)))
                Record(News("in the blood", 3), $"{def.Name} has entered the blood of the {Many(c.Species)}: {c.FullName} was born with it", c);
        }
        InheritBlood(c, mother, father);
        Heirlooms(c, mother, father);
    }
    private readonly HashSet<(string, string)> _inheritedBefore = [];

    // ---- Bloodlines ----

    private void FoundStartingBloodlines()
    {
        foreach (var def in Content.Bloodlines)
        {
            if (def.StartCarriers == 0) continue;
            var carriers = _newborn.Where(c => Content.Matches(c.Species, def.OnlyFor)).ToList();
            if (carriers.Count == 0) continue;
            var line = new Bloodline { Name = def.Name, Description = def.Description, Stages = def.Stages };
            Bloodlines.Add(line);
            for (int i = 0; i < def.StartCarriers && carriers.Count > 0; i++)
            {
                var c = Rng.Pick(carriers);
                carriers.Remove(c);
                c.Blood = line;
                c.BloodStrength = Rng.Range(0.7, 1);
                c.Log(TickCount, $"Carries the blood of {line.Name}");
            }
        }
    }

    private void InheritBlood(Creature c, Creature mother, Creature father)
    {
        foreach (var p in mother == father ? [mother] : new[] { mother, father })
            if (p.Blood == null && p.Skills.Find(s => s.Source == SkillSource.Gift && s.Def.Rarity is Rarity.Epic or Rarity.Legendary) is { } gift)
            {
                // A great gift passed on to a child begins a new family.
                p.Blood = new Bloodline
                {
                    Name = $"the Line of {p.Name}", Description = $"Descendants of {p.FullName}, who was born with {gift.Def.Name}.",
                    Stages = [new BloodStageDef { Skill = gift.Def.Id, Deed = Deed.Hurt, Amount = 1.5, Def = gift.Def }],
                };
                p.BloodStrength = 1;
                p.BloodStage = 1;
                Bloodlines.Add(p.Blood);
                Record(gift.Def.Rarity == Rarity.Legendary ? Importance.Major : Importance.Normal, $"A new bloodline begins: {p.Blood.Name}, carriers of {gift.Def.Name}", p);
            }

        var (a, b) = (mother.Blood, father.Blood);
        if (a == null && b == null) return;
        if (a == b) (c.Blood, c.BloodStrength) = (a, Math.Min(1, (mother.BloodStrength + father.BloodStrength) / 2 + (mother == father ? 0 : 0.1)));
        else
        {
            // Two different lines: the stronger blood wins, thinned by the stranger.
            bool fromMother = a != null && (b == null || mother.BloodStrength >= father.BloodStrength);
            c.Blood = fromMother ? a : b;
            c.BloodStrength = (fromMother ? mother : father).BloodStrength * 0.6;
        }
        if (c.BloodStrength < 0.2 && Rng.Chance(0.04))
        {
            c.BloodStrength = 0.7;
            c.Log(TickCount, $"The old blood of {c.Blood!.Name} runs strong again");
        }
        if (c.BloodStrength < 0.02) { c.Blood = null; c.BloodStrength = 0; }
    }

    private void AwakenBlood(Creature c)
    {
        if (c.Blood == null || c.BloodStage >= c.Blood.Stages.Count) return;
        var stage = c.Blood.Stages[c.BloodStage];
        if (stage.Def == null || c.BloodStrength < stage.MinBlood) return;
        if (c.Deeds[(int)stage.Deed] - c.BloodMark < stage.Amount / c.BloodStrength) return;
        if (c.BloodStage > 0) c.Skills.RemoveAll(s => s.Source == SkillSource.Blood);
        c.SkillsChanged();
        c.BloodStage++;
        c.BloodMark = c.BloodStage < c.Blood.Stages.Count ? c.Deeds[(int)c.Blood.Stages[c.BloodStage].Deed] : 0;
        if (!Give(c, stage.Def, SkillSource.Blood)) return;
        MakeNotable(c, $"awakened {stage.Def.Name}");
        Record(c.BloodStage > 1 ? Importance.Major : Importance.Normal, $"The blood of {c.Blood.Name} awakens in {c.FullName}: {stage.Def.Name}", c);
    }

    private void CountBloodlines()
    {
        foreach (var b in Bloodlines) { b.Peak = Math.Max(b.Peak, b.Living); b.Living = 0; }
        foreach (var c in Creatures) if (c.Blood != null && !c.Species.Undead) c.Blood.Living++;
        foreach (var b in Bloodlines)
        {
            if (b.Living > 0 || b.Ended) continue;
            b.Ended = true;
            Record(b.Peak >= 10 ? Importance.Major : Importance.Normal, $"The last carrier of {b.Name} is gone. The bloodline has ended");
        }
    }
}
