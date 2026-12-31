namespace IsekaiSim;

/// <summary>The shape of a thing, without a word about what it is made of. Mirrors data/patterns.</summary>
public sealed class PatternDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Which materials fit, see ComponentDef.For.</summary>
    public string Family { get; init; } = "";
    public ItemSlot Slot { get; init; }
    public string Kind { get; init; } = "";
    public int Range { get; init; }
    public int Level { get; init; }
    public double Value { get; init; } = 10;
    public int Amount { get; init; } = 1;
    public Dictionary<string, int> Extra { get; init; } = [];
    public double Durability { get; init; } = 250;
    public Dictionary<Stat, double> Effects { get; init; } = [];
}

/// <summary>A part of a thing: what it is made of ("body"), what it is held or lined with ("grip"), and the heart of it ("core"). Mirrors data/components.</summary>
public sealed class ComponentDef
{
    public required string Id { get; init; }
    public string Slot { get; init; } = "body";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Color { get; init; } = "#ffffff";
    public string Material { get; init; } = "";
    /// <summary>For bodies: the families of shapes it can be used for.</summary>
    public List<string> For { get; init; } = [];
    /// <summary>For grips: "weapon", "armor", "trinket". Empty for everything.</summary>
    public List<string> On { get; init; } = [];
    public double Power { get; init; } = 1;
    public double Durability { get; init; } = 1;
    /// <summary>How much longer a thing with this grip lasts, as a share.</summary>
    public double Lasts { get; init; }
    public int Level { get; init; } = 1;
    /// <summary>Needs a smith and not only clever hands.</summary>
    public bool Smithing { get; init; }
    /// <summary>The mana it carries. Whoever is attuned to the same gets half as much again out of it.</summary>
    public string Element { get; init; } = "";
    public Dictionary<Stat, double> Effects { get; init; } = [];

    public bool Fits(ItemDef d) => On.Count == 0 || On.Contains(d.Slot.ToString().ToLowerInvariant());
    public double Worth => 4 + Level * 3.5;
}

public sealed partial class Content
{
    public List<PatternDef> Patterns { get; } = [];
    public List<ComponentDef> Components { get; } = [];

    /// <summary>Every shape in every material that fits becomes an item like any other, so that everybody who can make, sell, find or carry things can do so with these.</summary>
    private void CombineParts()
    {
        foreach (var p in Patterns)
            foreach (var b in Components)
            {
                if (b.Slot != "body" || !b.For.Contains(p.Family) || Items.Exists(i => i.Id == $"{b.Id}_{p.Id}")) continue;
                var effects = p.Effects.ToDictionary(e => e.Key, e => Math.Round(e.Value * (e.Value > 0 ? b.Power : 1), 3));
                foreach (var (stat, value) in b.Effects) effects[stat] = Math.Round(effects.GetValueOrDefault(stat) + value, 3);
                var recipe = new Dictionary<string, int>(p.Extra);
                recipe[b.Material] = recipe.GetValueOrDefault(b.Material) + p.Amount;
                int level = Math.Clamp(p.Level + b.Level, 1, 16);
                Items.Add(new ItemDef
                {
                    Id = $"{b.Id}_{p.Id}", Name = $"{b.Name} {p.Name}", Description = $"{p.Description} {b.Description}", Slot = p.Slot, Kind = p.Kind, Range = p.Range, Pattern = p.Id, Body = b.Id,
                    Rarity = level >= 12 ? Rarity.Legendary : level >= 9 ? Rarity.Epic : level >= 6 ? Rarity.Rare : level >= 3 ? Rarity.Uncommon : Rarity.Common,
                    Value = Math.Round(p.Value * Math.Pow(b.Power, 1.8) * 1.05, 1), Durability = Math.Round(p.Durability * b.Durability), Effects = effects, Recipe = recipe,
                    CraftedWith = b.Smithing ? "smithing" : "toolmaking", CraftLevel = level, InChests = level >= 4 && (Items.Count + level) % 3 == 0,
                });
            }
    }
}

/// <summary>Exchangeable parts: grips, linings and cores. A thing can change its hands and its heart and still be the same thing.</summary>
public sealed partial class World
{
    public int PartsFitted { get; private set; }

    /// <summary>What it could be given from a stock, by somebody of this skill. The best one, or null if what it has is as good.</summary>
    private ComponentDef? BetterPart(Item item, string slot, Dictionary<string, int> stock, int skill, Creature? owner)
    {
        var now = slot == "core" ? item.Core : item.Grip;
        ComponentDef? best = null;
        double most = now == null ? 0 : Use(now) * 1.3;
        foreach (var d in Content.Components)
        {
            if (d.Slot != slot || d.Level > skill || !d.Fits(item.Def) || stock.GetValueOrDefault(d.Material) < 1 || d == now) continue;
            double use = Use(d);
            if (use > most) (best, most) = (d, use);
        }
        return best;
        double Use(ComponentDef d) => d.Worth * (d.Element != "" && owner?.Attunement?.Id == d.Element ? 1.6 : 1) * (d.Element == "" && d.Slot == "core" && owner?.Attunement != null ? 0.8 : 1);
    }

    private void Fit(Item item, ComponentDef part, Dictionary<string, int> stock, string who)
    {
        if (--stock[part.Material] <= 0) stock.Remove(part.Material);
        PartsFitted++;
        bool again = part.Slot == "core" ? item.Core != null : item.Grip != null;
        if (part.Slot == "core") item.Core = part; else item.Grip = part;
        item.Log(TickCount, part.Slot == "core" ? $"{(again ? "Given a new heart" : "Given a heart")} by {who}: {part.Name.ToLowerInvariant()}" : $"{(item.Def.Slot == ItemSlot.Weapon ? "New grip" : "New lining")} of {part.Name}, by {who}");
    }

    /// <summary>New pieces get what the workshop has. Beginners leave the heart out, and it is better so.</summary>
    private void Finish(Item item, Dictionary<string, int> stock, int skill, string who)
    {
        if (Content.Components.Count == 0) return;
        if (Rng.Chance(0.5) && BetterPart(item, "grip", stock, skill, null) is { } grip) Fit(item, grip, stock, who);
        if (skill >= 3 && Rng.Chance(0.2 + 0.03 * skill))
        {
            // Not always the most precious one. Whatever lies on top.
            var hearts = Content.Components.Where(d => d.Slot == "core" && d.Level <= skill && d.Fits(item.Def) && stock.GetValueOrDefault(d.Material) > 0).ToList();
            if (hearts.Count > 0) Fit(item, Rng.Pick(hearts), stock, who);
        }
    }

    /// <summary>An adventurer lets the smith change something. Costs what it is worth.</summary>
    private void Refit(Town t, Creature c)
    {
        if (Creatures.Find(o => o.Person?.Job == "smith") is not { } smith || Content.Components.Count == 0) return;
        int skill = Math.Max(t.SmithLevel, smith.Trade?.Level ?? 0);
        foreach (var item in c.Items)
            foreach (string slot in new[] { "core", "grip" })
            {
                if (BetterPart(item, slot, t.Stock, skill, c) is not { } part || c.Person!.Gold < part.Worth * 3.5) continue;
                double price = part.Worth * 2.2;
                c.Person.Gold -= price;
                t.Gold += price;
                bool heart = slot == "core", known = item.Name != "";
                string before = item.FullName;
                Fit(item, part, t.Stock, smith.FullName);
                if (smith.Trade != null) Practise(smith, 2);
                Renew(c);
                if (heart && (known || part.Level >= 8)) Record(News("new heart", 3, Importance.Major, Importance.Normal), $"{smith.FullName} has given {(known ? $"{item.Name}, the {item.Def.Name.ToLowerInvariant()} of {c.FullName}," : $"the {item.Def.Name.ToLowerInvariant()} of {c.FullName}")} a new heart. It is {part.Name.ToLowerInvariant()} now. {part.Description.TrimEnd('.')}", c);
                else c.Log(TickCount, heart ? $"Had the {item.Def.Name.ToLowerInvariant()} changed by {smith.Name}. It is {part.Name.ToLowerInvariant()} now" : $"Has a new {(item.Def.Slot == ItemSlot.Weapon ? "grip" : "lining")} of {part.Name} on the {item.Def.Name.ToLowerInvariant()}");
                return; // one thing at a time
            }
    }

    /// <summary>A god changes a part of what somebody carries.</summary>
    public GodAnswer ChangePart(Creature c, ItemSlot slot, string partId)
    {
        if (Gone(c) is { } why) return No(why);
        if (c.Equipped(slot) is not { } item) return No($"{c.FullName} carries nothing of the kind");
        if (Content.Components.Find(d => d.Id == partId && d.Slot != "body") is not { } part) return No("There is no such part");
        if (!part.Fits(item.Def) && !Almighty) return No($"That does not fit {A(item.Def.Name.ToLowerInvariant())}");
        if (Unpaid(GodPower.Enchant, 1, out var poor)) return poor;
        if (part.Slot == "core") item.Core = part; else item.Grip = part;
        item.Log(TickCount, $"Changed overnight, by nobody: {part.Name.ToLowerInvariant()}");
        Renew(c);
        Show("bless", c.X, c.Y);
        return Done($"{c.FullName} looks at {A(item.FullName)}, and is quite sure that it was not like that yesterday");
    }

    /// <summary>What is left of the element of somebody who had one.</summary>
    private void TakeShard(Creature c, Corpse k)
    {
        if (k.Body.Attunement is { } mana && k.Body.AttunementStrength >= 0.5 && k.Body.Person == null && Content.Materials.Exists(m => m.Id == $"shard_{mana.Id}") && Rng.Chance(0.06 + 0.05 * Math.Min(5, k.Body.Species.Tier + k.Body.Level / 8))) Collect(c, $"shard_{mana.Id}", 1);
    }
}
