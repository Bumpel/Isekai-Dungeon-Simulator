namespace IsekaiSim;

/// <summary>Three kinds of strangers: one that wears a dead face, one that eats steel, and things that wake up.</summary>
public sealed partial class World
{
    // ---- The Hollowface ----

    public int FacesTaken { get; private set; }
    public int FacesFound { get; private set; }

    /// <summary>Where a body lies forgotten in dark mana, something may put on what is left of the face.</summary>
    private void HollowDay()
    {
        if (Town == null || Content.Species.Find(s => s.Id == "hollowface") is not { } kind) return;
        foreach (var k in Corpses)
        {
            if (k.Body.Person is not { Job: "", Class: not null } was || k.FaceTaken || k.Energy < 0.5 || !Rng.Chance(KindAt(k.Y * W + k.X)?.Id == "dark" ? 0.4 : Mana[k.Y * W + k.X] >= 0.8 ? 0.08 : 0.01)) continue;
            if (Creatures.Exists(c => Dist(c.X, c.Y, k.X, k.Y) <= 4 && c.Person != null)) continue; // not while friends stand beside it
            TakeFace(k, kind, was);
            return;
        }
        foreach (var c in Creatures) if (c.Mask != null && c.Person != null && InTown(c)) Suspect(c);
    }

    /// <summary>Also the entry point for a god.</summary>
    public Creature? TakeFace(Corpse k, SpeciesDef kind, PersonInfo was)
    {
        k.FaceTaken = true;
        var dead = k.Body;
        var c = Create(kind, k.X, k.Y);
        (c.Name, c.Title, c.Female, c.Genes, c.Mask, c.MaskId) = (dead.Name, dead.Title, dead.Female, dead.Genes, dead.Species, dead.Id);
        c.Notable = true;
        c.Level = Math.Clamp(dead.Level * 2 / 3, 1, c.LevelCap);
        c.Person = new PersonInfo { Class = was.Class, Rank = was.Rank, Fame = was.Fame, Gold = was.Gold * 0.5, Motive = "a life that belonged to somebody else" };
        if (Rng.Chance(0.8)) TakeGear(c, k);
        foreach (var s in dead.Skills) if (s.Def.Rarity != Rarity.Unique && Rng.Chance(0.6)) Give(c, s.Def, SkillSource.Remembered, Math.Max(1, s.Level / 2));
        c.BirthTick = TickCount - (long)(c.Species.MaturityDays * Def.TicksPerDay) - 1; // grown up, and it stays that way
        UpdateAge(c);
        c.LifeLog.Clear();
        c.Log(TickCount, $"Found {dead.Name}, and put on the face");
        Renew(c);
        (c.Hp, c.Mp, c.Energy) = (c.MaxHp, c.MaxMp, c.MaxEnergy);
        _newborn.Add(c);
        FacesTaken++;
        Record(News("face taken", 6), $"{dead.FullName} is dead. Something with the same face has stood up beside the body and is going home to {Town!.Name}", c);
        return c;
    }

    /// <summary>In town small things are noticed. Those who have made friends may be allowed to stay.</summary>
    private void Suspect(Creature c)
    {
        double strange = c.Species.Tier >= 2 ? 0.006 : 0.03;
        if (!Rng.Chance(strange)) return;
        FacesFound++;
        string old = c.Name;
        var friends = Creatures.Count(o => o.Alive && o.Person != null && o != c && o.Memories.Exists(m => m.Id == c.Id && m.Feeling > 0.25));
        if (friends >= 2 || Rng.Chance(0.12 * friends + 0.08 * c.Person!.QuestsDone))
        {
            c.Name = InventName(c.Species);
            (c.Mask, c.Title) = (null, "");
            Record(Importance.Historic, $"The body of {old} has been found in the dungeon, and {old} was standing beside it. The guild has argued all night. It may stay, but under a name of its own: {c.Name}", c);
            return;
        }
        if (c.Person.Party is { } party) { party.Members.Remove(c); if (party.Members.Count == 0) EndParty(party); else if (party.Leader == c) party.Leader = party.Members[0]; }
        c.Person = null;
        c.Mask = null;
        c.Stray = true;
        c.Goal = Goal.Idle;
        Renew(c);
        Record(Importance.Historic, $"The body of {old} has been found in the dungeon. Whatever has lived in {Town!.Name} under that name dropped the face and ran", c);
    }

    // ---- The Rust Moth ----

    public int ItemsEaten { get; private set; }

    /// <summary>It does not want blood, it wants the sword.</summary>
    private bool EatGear(Creature moth, Creature v)
    {
        var item = v.Items.Where(i => i.Condition > 0 && i.Def.Slot != ItemSlot.Trinket).OrderByDescending(i => i.Enchantments.Count).ThenByDescending(i => i.Condition).FirstOrDefault();
        if (item == null) return false;
        double bite = Math.Min(item.Condition, 0.22 + 0.08 * moth.Species.Tier);
        item.Condition -= bite;
        Eat(moth, moth.MaxEnergy * bite * 1.5);
        moth.Tolls["steel"] = moth.Tolls.GetValueOrDefault("steel") + bite * 10;
        GainXp(moth, bite * 20);
        if (item.Enchantments.Count > 0 && Rng.Chance(0.25))
        {
            var rune = item.Enchantments[^1];
            item.Enchantments.Remove(rune);
            moth.Tolls["runes"] = moth.Tolls.GetValueOrDefault("runes") + 1;
            v.Log(TickCount, $"{moth.Name} has eaten the {rune.Name} from {item.FullName}");
        }
        if (item.Condition <= 0.001)
        {
            item.Condition = 0;
            ItemsEaten++;
            item.Log(TickCount, $"Eaten through by {moth.FullName}");
            if (item.Name != "" && moth.Name != item.Name)
            {
                moth.Tolls["names"] = moth.Tolls.GetValueOrDefault("names") + 1;
                string blade = item.Name;
                Record(Importance.Major, $"{moth.FullName} has eaten {item.FullName}, the pride of {v.FullName}, and has taken its name", moth);
                moth.Notable = true;
                moth.Name = blade;
            }
        }
        Renew(v);
        Show("hit", v.X, v.Y);
        v.LastHurt = TickCount;
        v.LastAttacker = moth;
        return true;
    }

    // ---- Things that wake ----

    public int ThingsAwake { get; private set; }

    private static readonly string[] Demands = ["is bored", "wants to go deeper", "says that its last owner was braver", "hums when somebody bleeds", "asks what happened to the one before", "does not like the new scabbard", "counts"];

    /// <summary>A weapon with enough history opens an eye. Then it has wishes of its own.</summary>
    private void WakeThings(Creature owner)
    {
        if (owner.Equipped(ItemSlot.Weapon) is not { } w || w.Name == "" || w.Condition <= 0) return;
        if (!w.Awake)
        {
            if (w.Kills < 70 || w.Owners < 2 || !Rng.Chance(0.02)) return;
            w.Awake = true;
            // It becomes what it was used for.
            w.Hungry = w.Kills > 160 || owner.Personality.Bravery > 0.6;
            ThingsAwake++;
            w.Log(TickCount, $"Woke up in the hand of {owner.FullName}");
            Record(Importance.Major, $"{w.Name}, the {w.Def.Name.ToLowerInvariant()} of {owner.FullName}, has opened an eye. It has killed {w.Kills} times and remembers all of them", owner);
            Renew(owner);
            return;
        }
        if (!Rng.Chance(0.08)) return;
        owner.Log(TickCount, $"{w.Name} {Rng.Pick(Demands)}");
        if (w.Hungry) owner.Personality.Bravery = Math.Min(1, owner.Personality.Bravery + 0.05);
        else if (owner.Personality.Bravery < 0.25 && Rng.Chance(0.15))
        {
            owner.Items.Remove(w);
            Drop(w, owner.X, owner.Y);
            Renew(owner);
            owner.Log(TickCount, $"{w.Name} let itself fall, and will not be picked up by {owner.Name} again");
            Record(Importance.Normal, $"{w.Name} has left {owner.FullName}. It prefers somebody with more courage", owner);
        }
    }

    /// <summary>When its owner dies, a waking thing may decide to walk by itself.</summary>
    private void ThingWalks(Creature dead)
    {
        var w = dead.Items.Find(i => i.Awake && i.Condition > 0);
        if (w == null || Content.Species.Find(s => s.Id == (w.Kills > 200 ? "walking_weapon" : "whispering_thing")) is not { } kind || w.Kills < 60 || !Rng.Chance(0.12)) return;
        dead.Items.Remove(w);
        var c = Create(kind, dead.X, dead.Y);
        (c.Name, c.Notable) = (w.Name, true);
        c.Level = Math.Clamp(w.Kills / 30, 1, c.LevelCap);
        c.Items.Add(w);
        c.BirthTick = TickCount - (long)(c.Species.MaturityDays * Def.TicksPerDay) - 1; // grown up, and it stays that way
        UpdateAge(c);
        c.LifeLog.Clear();
        c.Log(TickCount, $"Got up beside {dead.Name}, who had carried it");
        Renew(c);
        (c.Hp, c.Mp, c.Energy) = (c.MaxHp, c.MaxMp, c.MaxEnergy);
        _newborn.Add(c);
        Record(News("thing walks", 3), $"{dead.FullName} has fallen, but {w.Name} has not. It has got up and walks by itself", c);
    }

    private void StrangerDay()
    {
        HollowDay();
        foreach (var c in Creatures) if (c.Items.Count > 0 && c.Alive) WakeThings(c);
    }
}
