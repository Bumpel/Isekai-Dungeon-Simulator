namespace IsekaiSim;

public sealed partial class World
{
    private readonly HashSet<string> _formsSeen = [];
    public Dictionary<string, int> EvolutionStats { get; } = [];

    public static bool CanEvolve(Creature c, EvolutionDef e)
    {
        if (!e.Sources.Contains(c.Species) || e.Target == null || !c.Adult) return false;
        if (c.Level < NeededLevel(c, e)) return false;
        // What an undead was in life decides what it can become. Those without a past count as people.
        if (!OriginFits(c, e)) return false;
        foreach (var (kind, amount) in e.Tolls) if (c.Tolls.GetValueOrDefault(kind) < amount) return false;
        if (c.Strength < e.MinStrength || c.Magic < e.MinMagic || c.Mind < e.MinMind || c.CoreRank < e.MinCore) return false;
        foreach (var (deed, amount) in e.Deeds) if (c.Deeds[(int)deed] < amount) return false;
        foreach (var (part, level) in e.Parts) if ((c.Part(part)?.Level ?? 0) < level) return false;
        if (e.Mutation != "" && !c.Parts.Exists(p => p.Mutations.Contains(e.Mutation))) return false;
        if (e.Attuned != "" && (c.Attunement == null || c.AttunementStrength < 0.5 || e.Attuned != "any" && e.Attuned != c.Attunement.Id)) return false;
        if (e.Biome != "" && (e.BiomeNumber < 0 || e.BiomeNumber >= c.LandDays.Length || c.LandDays[e.BiomeNumber] < e.BiomeDays)) return false;
        if (e.Sideways && c.FormerForms.Contains(e.Target.Name)) return false; // nobody turns back
        return KnowsAll(c, e.Skills);
    }

    public static bool OriginFits(Creature c, EvolutionDef e) => e.Origin.Count == 0 || (c.InLife != null ? Content.Matches(c.InLife, e.Origin) : e.Origin.Contains("people"));

    public static int NeededLevel(Creature c, EvolutionDef e) => e.Level > 0 ? Math.Min(e.Level, c.LevelCap) : c.LevelCap;

    private void ConsiderEvolution(Creature c)
    {
        if (c.EvolvingTo != null || c.Species.Evolutions.Count == 0) return;
        if (c.Goal is Goal.Flee or Goal.Fight or Goal.Hunt || c.Pregnant || c.Energy < c.MaxEnergy * 0.5) return;
        double total = 0;
        EvolutionDef? chosen = null;
        foreach (var e in c.Species.Evolutions)
        {
            if (!CanEvolve(c, e) || Taken(c, e.Target!)) continue;
            // Those who can rise do that first.
            if (e.Sideways && !Rng.Chance(0.1)) continue;
            double weight = Math.Max(0.05, e.Weight * (1 + 2 * e.Bravery * (c.Personality.Bravery - 0.5)));
            total += weight;
            if (Rng.Chance(weight / total)) chosen = e; // picks each one with a chance that fits its weight
        }
        if (chosen == null) return;
        SetGoal(c, Goal.Evolve);
        c.EvolvingTo = chosen;
        c.EvolveDue = TickCount + (long)(chosen.Days * Def.TicksPerDay);
        c.Log(TickCount, "Began to evolve and fell into a deep sleep");
    }

    private void FinishEvolution(Creature c)
    {
        var e = c.EvolvingTo!;
        var old = c.Species;
        c.EvolvingTo = null;
        c.Goal = Goal.Idle;
        c.FormerForms.Add(old.Name);
        double fullness = c.Energy / c.MaxEnergy;
        string before = c.FullName, named = "";
        if (!c.Notable)
        {
            c.Notable = true;
            if (c.Name == $"{old.Name} {c.Id}") { c.Name = InventName(old); named = $" and is now called {c.Name}"; }
        }
        // The level starts again at 1, but everything gained so far stays, and there is more room to grow.
        // Who only changes sideways keeps the level as well: it has not become more, only different.
        if (!e.Sideways) c.KeepAttributes(Def.EvolutionKeeps);
        c.Species = e.Target!;
        c.Evolved++;
        c.Deeds[(int)Deed.Evolutions]++;
        if (c.Elders.Length > 0) TellElders(c);
        c.LevelCap = e.Sideways ? Math.Max(c.LevelCap, c.Species.LevelCap) : Math.Max(c.LevelCap + Def.LevelCapStep, c.Species.LevelCap);
        if (!e.Sideways) (c.Level, c.Xp) = (1, 0);
        if (c.Concept is { } idea) TakeConcept(c, idea);
        // Species skills of the old form are kept only if the new body can still use them.
        c.Skills.RemoveAll(s => !s.Def.Allowed[c.Species.Index]);
        c.Parts.RemoveAll(p => !c.Species.Parts.Contains(p.Def));
        if (!c.Species.UsesItems)
        {
            foreach (var item in c.Items) Drop(item, c.X, c.Y);
            c.Items.Clear();
        }
        c.SkillsChanged();
        foreach (var def in c.Species.SkillDefs) Give(c, def, SkillSource.Species);
        var gained = new List<SkillDef>();
        foreach (var id in e.Grants) if (Content.Skills.Find(s => s.Id == id) is { } def && Give(c, def, SkillSource.Evolution)) gained.Add(def);
        // The new body may have less room. What was learned last and least goes first.
        while (c.SlotsUsed > c.Slots && c.Skills.Where(s => s.Source is SkillSource.Learned or SkillSource.Absorbed or SkillSource.Remembered && s.Def.Rule == SkillRule.None).OrderBy(s => s.Level).ThenBy(s => s.Def.Rarity).FirstOrDefault() is { } least)
        {
            c.Skills.Remove(least);
            c.Log(TickCount, $"Has forgotten {least.Def.Name}. The new body has no place for it");
            c.SkillsChanged();
        }
        c.Hp = c.MaxHp;
        c.Mp = c.MaxMp;
        c.Energy = c.MaxEnergy * fullness;
        c.LifespanTicks = Math.Max(c.LifespanTicks, TickCount - c.BirthTick) + (long)(c.Species.LifespanDays * 0.3 * Def.TicksPerDay);
        Note(c);
        Show("evolve", c.X, c.Y, c.Attunement);
        EvolutionStats[c.Species.Id] = EvolutionStats.GetValueOrDefault(c.Species.Id) + 1;
        bool first = _formsSeen.Add(c.Species.Id);
        Record(first || c.Species.Tier >= 4 || c.Species.Tier == 3 && EvolutionStats[c.Species.Id] <= 3 ? Importance.Major : Importance.Normal,
            $"{before} {(e.Sideways ? "changed into" : "evolved into")} {A(c.Kind)}{named}{(first ? ", the first of its form in this world" : "")}", c);
        foreach (var def in gained) Announce(c, def, "gained");
        if (c.Species.OnlyOne) BecameWhole(c);
        if (c.Rung >= 5) FirstEver(c, "fifth_tier");
    }
}
