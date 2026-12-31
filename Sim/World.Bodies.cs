namespace IsekaiSim;

public sealed class BodyPart
{
    public required PartDef Def { get; init; }
    public int Level;
    public List<string> Mutations { get; init; } = [];
    public IEnumerable<MutationDef> Chosen => Def.Mutations.Where(m => Mutations.Contains(m.Id));
}

/// <summary>Biomass from food is turned into better body parts, and at certain levels a part mutates.</summary>
public sealed partial class World
{
    public Dictionary<string, int> MutationStats { get; } = [];

    /// <summary>Strong or unfamiliar bodies give more. Eating the same thing every day teaches the body little.</summary>
    private static void GainBiomass(Creature c, Creature eaten, double share)
    {
        double worth = 0.25 + 0.5 * eaten.Species.Tier + 0.03 * eaten.Level;
        c.Biomass += share * worth * (c.Tasted.Contains(eaten.Species.Id) ? 1 : 4);
        if (share > 0 && c.Tasted.Count < 40 && Tasting(c, eaten.Species.Id, share)) c.Tasted.Add(eaten.Species.Id);
    }

    /// <summary>The bonus for a new species lasts for about one body.</summary>
    private static bool Tasting(Creature c, string species, double share)
    {
        c.TasteProgress = c.TasteOf == species ? c.TasteProgress + share : share;
        c.TasteOf = species;
        return c.TasteProgress >= 0.8;
    }

    /// <summary>The last levels of a part are expensive, so that masters of one organ stay rare.</summary>
    public static double PartCost(int level) => level + 1 + Math.Pow(Math.Max(0, level - 4), 2);

    private void GrowBody(Creature c)
    {
        var parts = c.Species.Parts;
        // Even those who live on moss or mana slowly gather some.
        c.Biomass += 0.03 + 0.01 * c.Level;
        if (parts.Count == 0 || c.Biomass < 1) return;
        // The body answers to how it is used. The favourite is chosen first and then saved for.
        if (c.NextPart == null || !parts.Exists(p => p.Id == c.NextPart))
        {
            double total = 0;
            foreach (var p in parts)
            {
                int level = c.Part(p.Id)?.Level ?? 0;
                if (level >= p.MaxLevel) continue;
                double weight = 1 + Math.Sqrt(c.Deeds[(int)p.GrowsWith]) + level * 0.5;
                total += weight;
                if (Rng.Chance(weight / total)) c.NextPart = p.Id;
            }
            if (total == 0) return;
        }
        var def = parts.Find(p => p.Id == c.NextPart)!;
        var part = c.Part(def.Id);
        if (c.Biomass < PartCost(part?.Level ?? 0)) return;
        if (part == null) c.Parts.Add(part = new BodyPart { Def = def });
        c.Biomass -= PartCost(part.Level);
        part.Level++;
        c.NextPart = null;
        double hurt = c.MaxHp - c.Hp;
        var options = def.Mutations.Where(m => m.At == part.Level).ToList();
        if (options.Count > 0)
        {
            double total = 0;
            MutationDef chosen = options[0];
            foreach (var m in options)
            {
                double weight = Math.Max(0.05, m.Weight * (1 + 2 * m.Bravery * (c.Personality.Bravery - 0.5)));
                total += weight;
                if (Rng.Chance(weight / total)) chosen = m;
            }
            part.Mutations.Add(chosen.Id);
            MutationStats[chosen.Id] = MutationStats.GetValueOrDefault(chosen.Id) + 1;
            string text = $"{def.Name} mutated: {chosen.Name}";
            if (part.Level >= 10) { MakeNotable(c, $"grew {chosen.Name}"); Record(Importance.Normal, $"{c.FullName}: {text}", c); }
            else c.Log(TickCount, text);
        }
        c.SkillsChanged();
        c.Hp = Math.Max(0.1, c.MaxHp - hurt);
    }

    /// <summary>Children start with a small part of what their parents built up. An ant queen passes on more.</summary>
    private static void InheritParts(Creature c, Creature mother, Creature father)
    {
        foreach (var def in c.Species.Parts)
        {
            double level = ((mother.Part(def.Id)?.Level ?? 0) + (father.Part(def.Id)?.Level ?? 0)) / 2.0;
            int start = (int)(level / (c.Species.Caste != "" ? 3 : 5));
            if (start > 0) c.Parts.Add(new BodyPart { Def = def, Level = Math.Min(start, 4) });
        }
        if (c.Parts.Count > 0) c.SkillsChanged();
    }
}
