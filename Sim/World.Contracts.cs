namespace IsekaiSim;

/// <summary>What a spirit wants in return for its help.</summary>
public sealed class PriceDef
{
    public string Text { get; init; } = "";
    public Dictionary<Stat, double> Effects { get; init; } = [];
}

/// <summary>
/// Contracts with spirits. A spirit looks for somebody whose life has something to do with its concept, lends a part of its power,
/// and takes a price that fits it. It walks beside its partner until one of them is gone.
/// </summary>
public sealed partial class World
{
    public int ContractsMade { get; private set; }
    public int ContractsNow => Creatures.Count(c => c.Alive && c.Contract is { Alive: true });

    /// <summary>What a contract with this spirit changes for its partner: half of what the spirit itself has, and the whole price.</summary>
    public static IEnumerable<(Stat Stat, double Value)> Terms(Creature spirit)
    {
        if (spirit.Concept is not { } k) yield break;
        foreach (var (stat, value) in k.Effects) yield return (stat, value * (spirit.Species.Tier + 1) * 0.6);
        if (k.Price != null) foreach (var (stat, value) in k.Price.Effects) yield return (stat, value);
    }

    /// <summary>Whether a life suits a concept. Elements want somebody who is attuned to them, the others look at deeds.</summary>
    private static bool Suits(ConceptDef k, Creature c)
    {
        if (k.Mana.Count > 0 && c.Attunement != null && k.Mana.Contains(c.Attunement.Id)) return true;
        if (k.Seeks.Count == 0) return false;
        foreach (var (deed, amount) in k.Seeks) if (c.Deeds[(int)deed] < amount) return false;
        return true;
    }

    /// <summary>Whom a spirit would take as a partner at all.</summary>
    private bool Worthy(Creature spirit, Creature c) => c.Alive && c.Adult && c.Contract == null && c.Master == null && !c.Hidden && c.EvolvingTo == null && c.Concept == null && !c.Species.Planar && !c.Species.Undead && !c.Species.Rooted
        && c.Colony == null && !c.Species.Untouchable && c.SealedUntil == 0 && c.Captor == null && c.Oath == null && (c.Person == null || c.Person.Job == "") && c.Mind >= 9
        && c.TotalLevel >= spirit.Species.Tier switch { <= 1 => 7, 2 => 18, 3 => 40, _ => 80 };

    /// <summary>A free spirit looks around for a partner. True if it has found one.</summary>
    private bool OfferContract(Creature spirit)
    {
        if (spirit.Species.Tier < 1 || spirit.Master != null || !spirit.Adult || spirit.EvolvingTo != null || spirit.Concept is not { } k) return false;
        Creature? best = null;
        double most = 0;
        foreach (var c in Creatures)
        {
            if (c.Floor != spirit.Floor || Dist(c, spirit) > 7 || !Worthy(spirit, c) || !Suits(k, c) || FeelingFor(spirit, c) < 0 || FeelingFor(c, spirit) < 0 || !CanSee(spirit.X, spirit.Y, c.X, c.Y)) continue;
            double like = c.TotalLevel * (0.5 + c.Personality.Curiosity) * (c.Person != null ? 1.3 : 1);
            if (like > most) (best, most) = (c, like);
        }
        if (best == null || !Rng.Chance(0.15 + 0.4 * best.Personality.Curiosity)) return false;
        MakeContract(spirit, best);
        return true;
    }

    private void MakeContract(Creature spirit, Creature partner)
    {
        var k = spirit.Concept!;
        Tie(spirit, partner, Bond.Contracted);
        partner.Contract = spirit;
        ContractsMade++;
        // The first skill of its concept that the partner does not know yet, otherwise something else the spirit can do, or has seen somewhere.
        foreach (var def in k.Skills.Select(id => Content.Skills.Find(s => s.Id == id)).OfType<SkillDef>().Concat(spirit.Skills.Select(s => s.Def)).Concat(Content.Gifts.Where(g => g.Rarity <= Rarity.Rare).OrderBy(g => (uint)((g.Id.Length * 31 + g.Id[0] * 7 + g.Id[^1] + spirit.Id) * 2654435761u)).ThenBy(g => g.Id, StringComparer.Ordinal)))
            if (!partner.Knows(def.Id) && def.Rarity != Rarity.Unique && Give(partner, def, SkillSource.Lent, 1 + spirit.Species.Tier)) break;
        spirit.Feeding = false;
        spirit.LastAttacker = partner.LastAttacker == spirit ? null : spirit.LastAttacker;
        if (partner.LastAttacker == spirit) partner.LastAttacker = null;
        SetGoal(spirit, Goal.Idle);
        Renew(partner);
        Remember(spirit, partner, 0.4, Cause.Tamed);
        MakeNotable(spirit, $"has made a contract with {partner.Name}");
        MakeNotable(partner, $"has made a contract with a spirit of {k.Name.ToLowerInvariant()}");
        Show("tame", partner.X, partner.Y, partner.Attunement);
        spirit.Log(TickCount, $"Made a contract with {partner.FullName}");
        Record(spirit.Species.Tier >= 3 ? Importance.Historic : News("contract", 4), $"{partner.FullName} and {spirit.FullName}, {A(spirit.Kind.ToLowerInvariant())}, have made a contract.{(k.Price is { Text: not "" } p ? $" The price: {p.Text}" : "")}", partner);
    }

    /// <summary>Takes back what was lent. Called when either of them is gone.</summary>
    private void EndContract(Creature spirit, Creature partner)
    {
        if (partner.Contract != spirit) return;
        partner.Contract = null;
        partner.Skills.RemoveAll(s => s.Source == SkillSource.Lent);
        partner.SkillsChanged();
        if (partner.Alive)
        {
            Renew(partner);
            partner.Log(TickCount, $"{spirit.FullName} is gone, and it is very quiet inside");
            if (spirit.Species.Tier >= 2) Record(Importance.Normal, $"{partner.FullName} has lost {spirit.FullName}. The contract is over", partner);
        }
        else if (spirit.Alive)
        {
            // What was agreed is paid now.
            GainXp(spirit, 10 + partner.TotalLevel * 4);
            spirit.Log(TickCount, $"The contract with {partner.FullName} is fulfilled. It keeps the name");
            if (spirit.Species.Tier >= 2 || partner.TotalLevel >= Math.Max(7, _fame)) Record(Importance.Normal, $"{partner.FullName} is dead. {spirit.FullName} waits beside the body for a while, and then goes on alone", spirit);
        }
    }
}
