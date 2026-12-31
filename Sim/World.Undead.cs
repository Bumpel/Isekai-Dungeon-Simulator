namespace IsekaiSim;

public sealed partial class World
{
    private const int CorpseInterval = 60;
    /// <summary>How often corpses rose, by reason: "mana", "dungeon" or "raised".</summary>
    public Dictionary<string, int> RisenStats { get; } = [];
    private bool _undeadSeen;

    /// <summary>Corpses rise rarely where mana is dense, or because the dungeon wants it.</summary>
    private void UpdateCorpses()
    {
        if (TickCount % CorpseInterval == 0)
        {
            int undead = Creatures.Count(c => c.Species.Undead);
            double days = CorpseInterval / (double)Def.TicksPerDay;
            for (int i = 0; i < Corpses.Count; i++)
            {
                var k = Corpses[i];
                if (!CanRise(k)) continue;
                double rising = KindAt(k.Y * W + k.X)?.Rising ?? 1;
                if (rising <= 0) continue; // light lets the dead rest
                if (Def.Undead.DungeonWill > 0 && undead < Def.Undead.DungeonLimit && Rng.Chance(Def.Undead.DungeonWill * days * Math.Clamp(k.Body.Threat0 / 12, 0.4, 3))) Raise(k, null, "dungeon"); // it prefers strong bodies
                else if (Mana[k.Y * W + k.X] >= Def.Undead.NaturalMinMana / Math.Sqrt(Law.Undead) && Rng.Chance(Def.Undead.NaturalChance * Law.Undead * rising * days)) Raise(k, null, "mana");
                // A promise is stronger than a lack of mana.
                else if (k.Body.Person?.Unfinished != null && Rng.Chance(0.12 * days)) Raise(k, null, "mana");
            }
        }
        foreach (var k in Corpses)
            if (k.RotTick <= TickCount && k.Energy > 0) CorpseStats["rotted"] = CorpseStats.GetValueOrDefault("rotted") + k.Energy;
        foreach (var k in Corpses) if (k.Core > 0 && (k.Energy <= 0.01 || k.RotTick <= TickCount)) { DropCore(k); }
        foreach (var k in Corpses) if (k.Items.Count > 0 && (k.Energy <= 0.01 || k.RotTick <= TickCount)) DropItems(k);
        Corpses.RemoveAll(c => c.Energy <= 0.01 || c.RotTick <= TickCount);
    }

    /// <summary>The dungeon spends a fixed amount of mana: few undead become strong, many stay weak.</summary>
    private double DungeonFocus()
    {
        double share = Creatures.Count(c => c.Species.Undead) / (double)Math.Max(1, Def.Undead.DungeonLimit);
        return 1.6 - 0.7 * Math.Min(1, share);
    }

    /// <summary>A body that was completely eaten, never had bones, or already rose once stays dead.</summary>
    public static bool CanRise(Corpse k) => !k.Rests && k.Energy > 0.5 && k.Body.Species.CanRise && !k.Body.Species.Undead;

    /// <summary>Brings a corpse back. Also the entry point for a dungeon core or a player.</summary>
    public Creature? Raise(Corpse k, Creature? master, string reason)
    {
        if (!CanRise(k) || Law.Undead <= 0 && master == null && reason is "mana" or "dungeon") return null;
        if (Def.Undead.MostUndead > 0 && Creatures.Count(c => c.Species.Undead) + _newborn.Count(c => c.Species.Undead) >= Def.Undead.MostUndead) return null;
        var was = k.Body;
        string form = k.Energy > k.FullEnergy * 0.5 ? Def.Undead.Fresh : Def.Undead.Bones;
        // A dead rat is still a rat.
        if ((Content.Species.Find(s => s.Id == $"{was.Species.Id}_{form}") ?? Content.Species.Find(s => s.Id == form)) is not { } species) return null;
        var c = Create(species, k.X, k.Y);
        c.Name = $"Risen {was.Name}";
        c.Title = was.Title;
        c.Notable = was.Notable;
        c.Female = was.Female;
        c.Genes = was.Genes;
        c.InLife = was.Species;
        (c.PastLevels, c.Legacy, c.Evolved, c.LevelCap, c.VictimsOfGuild) = (was.PastLevels / 2, was.Legacy * 0.7, was.Evolved, Math.Max(species.LevelCap, was.LevelCap), was.VictimsOfGuild);
        c.Roots = was.Roots.Length == 0 ? [] : was.Roots.Select(r => r * 0.8).ToArray();
        if (was.Attunement != null) (c.Attunement, c.AttunementStrength) = (was.Attunement, was.AttunementStrength * 0.5);
        foreach (var part in was.Parts)
            if (part.Level > 1 && species.Parts.Contains(part.Def)) c.Parts.Add(new BodyPart { Def = part.Def, Level = part.Level / 2, Mutations = part.Chosen.Where(m => m.At <= part.Level / 2).Select(m => m.Id).ToList() });
        if (reason == "dungeon") c.Genes.Size = Math.Max(c.Genes.Size, Def.Undead.DungeonStrength * DungeonFocus());
        c.Personality = was.Personality;
        c.Personality.Bravery = 1;
        c.Generation = was.Generation;
        c.Master = master;
        if (master == null) SwearOath(c, was);
        c.Blood = was.Blood;
        c.BloodStrength = was.BloodStrength;
        c.Level = Math.Clamp(was.Level / 2, 1, c.LevelCap);
        c.FormerForms.AddRange(was.FormerForms);
        c.FormerForms.Add(was.Species.Name);
        UpdateAge(c);
        foreach (var def in species.SkillDefs) Give(c, def, SkillSource.Species);
        foreach (var s in was.Skills)
            if (c.SlotsUsed < c.Slots && s.Source != SkillSource.Species && s.Def.Rarity != Rarity.Unique && Rng.Chance(0.5))
                Give(c, s.Def, SkillSource.Remembered, Math.Max(1, s.Level / 2));
        c.Hp = c.MaxHp;
        c.Mp = c.MaxMp;
        c.Energy = c.MaxEnergy * 0.7;
        // It still holds what it held in life.
        if (species.UsesItems && k.Items.Count > 0) { TakeGear(c, k); c.SkillsChanged(); c.Hp = c.MaxHp; }
        k.Energy = 0;
        if (master != null) { c.Bond = Bond.Raised; master.Minions++; master.Deeds[(int)Deed.Raised]++; }
        string how = reason switch { "raised" => $"was raised by {master?.FullName}", "dungeon" => "was called back by the dungeon", "god" => "was called back by a god", _ => "rose from the dead where the mana is thick" };
        c.Log(TickCount, $"{was.FullName} {how}");
        var importance = !_undeadSeen || was.Notable && was.TotalLevel >= Math.Max(7, _fame) ? Importance.Major : was.Notable ? Importance.Normal : Importance.Minor;
        Record(importance, _undeadSeen ? $"{was.FullName} {how}" : $"The dead do not rest: {was.FullName} {how}", c);
        _undeadSeen = true;
        Show("rise", c.X, c.Y);
        RisenStats[reason] = RisenStats.GetValueOrDefault(reason) + 1;
        _newborn.Add(c);
        return c;
    }

    /// <summary>A slime dissolving a body can take over what it knew.</summary>
    private void Absorb(Creature c, Corpse k)
    {
        double chance = c.Mod(Stat.Absorb);
        if (chance <= 0 || c.SlotsUsed >= c.Slots || !Rng.Chance(chance)) return;
        var options = k.Body.Skills.Where(s => s.Source != SkillSource.Species && s.Def.Rarity != Rarity.Unique
            && s.Def.Allowed[c.Species.Index] && !KnowsOrOutgrew(c, s.Def)).ToList();
        if (options.Count == 0) return;
        var taken = Rng.Pick(options);
        if (!Give(c, taken.Def, SkillSource.Absorbed, Math.Max(1, taken.Level / 2))) return;
        c.Deeds[(int)Deed.SkillsAbsorbed]++;
        Announce(c, taken.Def, $"absorbed the body of {k.Body.FullName} and gained");
    }
}
