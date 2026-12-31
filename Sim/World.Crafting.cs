namespace IsekaiSim;

/// <summary>Materials, recipes, wear, repair and enchantments.</summary>
public sealed partial class World
{
    public int ItemsCrafted { get; private set; }
    public int ItemsRepaired { get; private set; }
    public int ItemsBroken { get; private set; }

    // ---- Materials ----

    private int BagSpace(Creature c) => (c.Person != null ? 24 : 12) - c.Bag.Values.Sum();

    private void Collect(Creature c, string material, int count)
    {
        count = Math.Min(count, BagSpace(c));
        if (count > 0) c.Bag[material] = c.Bag.GetValueOrDefault(material) + count;
    }

    /// <summary>Takes hides, bones and other useful parts from a body. Works once per body.</summary>
    private void Harvest(Creature c, Corpse k)
    {
        if (!c.Species.UsesItems) return;
        TakeShard(c, k);
        if (c.Trade?.Def.Id == "cook" && Edible(k)) Collect(c, "raw_meat", k.Body.Species.BodyEnergy > 60 ? 3 : 1);
        foreach (var (id, count) in k.Bag.OrderBy(b => b.Key, StringComparer.Ordinal).ToList()) // always the same order, also after loading
        {
            int before = c.Bag.GetValueOrDefault(id);
            Collect(c, id, count);
            int left = count - (c.Bag.GetValueOrDefault(id) - before);
            if (left > 0) k.Bag[id] = left; else k.Bag.Remove(id);
        }
        if (k.Harvested) return;
        k.Harvested = true;
        double size = k.Body.Genes.Size * k.Body.Maturity;
        foreach (var (id, amount) in k.Body.Species.Drops)
        {
            double expected = amount * size;
            int count = (int)expected + (Rng.Chance(expected - (int)expected) ? 1 : 0);
            if (count > 0) Collect(c, id, count);
        }
    }

    /// <summary>Digging sometimes uncovers something.</summary>
    private void FindInRock(Creature c, int tile)
    {
        if (!c.Species.UsesItems) return;
        if (Rng.Chance(0.2)) Collect(c, "iron_ore", 1);
        if (Rng.Chance(0.08 * Mana[tile])) Collect(c, "mana_crystal", 1);
    }

    // ---- Making things ----

    public static bool CanMake(Dictionary<string, int> stock, ItemDef def)
    {
        foreach (var (id, count) in def.Recipe) if (stock.GetValueOrDefault(id) < count) return false;
        return true;
    }

    private Item Craft(Dictionary<string, int> stock, ItemDef def, int skill, string maker)
    {
        foreach (var (id, count) in def.Recipe) { stock[id] -= count; if (stock[id] <= 0) stock.Remove(id); }
        var item = new Item { Def = def, Quality = Math.Round(Math.Clamp(0.8 + 0.05 * skill + Rng.Bell() * 0.2, 0.6, 1.6), 2) };
        item.Log(TickCount, $"Made by {maker}");
        Finish(item, stock, skill, maker);
        ItemsCrafted++;
        return item;
    }

    private void ConsiderCrafting(Creature c)
    {
        if (!c.Species.UsesItems || c.Person != null || !c.Adult || !Rng.Chance(0.15)) return;
        ConsiderTrade(c);
        if (c.Trade != null && TickCount - c.LastHurt > 100 && WorkInTheField(c)) return;
        ItemDef? best = null;
        foreach (var def in Content.Items)
        {
            if (def.CraftedWith == "" || (c.Find(def.CraftedWith)?.Level ?? 0) < Math.Max(1, def.CraftLevel) || !CanMake(c.Bag, def)) continue;
            if (def.Value * 0.9 <= (c.Equipped(def.Slot)?.Worth ?? 0) || best != null && def.Value <= best.Value) continue;
            best = def;
        }
        if (best != null)
        {
            var made = Craft(c.Bag, best, c.Find(best.CraftedWith)!.Level, c.FullName);
            made.Quality = Math.Round(Math.Min(1.9, made.Quality + c.Mod(Stat.Craft)), 2);
            if (Rng.Chance(c.Mod(Stat.Craft))) Enchant(made, 0, c.FullName);
            Sign(c, made);
            if (c.Trade?.Def.Id == "smith") Practise(c, 2 + best.CraftLevel * 0.4);
            Equip(c, made, "Made");
            c.Deeds[(int)Deed.ItemsCrafted]++;
            GainXp(c, 3);
            return;
        }
        MendForKin(c);
    }

    // ---- Wear and repair ----

    private void WearDown(Creature owner, ItemSlot slot, double uses = 1)
    {
        if (owner.Equipped(slot) is not { } item || item.Condition <= 0) return;
        double before = item.Strength;
        bool good = item.Condition >= 0.5;
        item.Condition = Math.Max(0, item.Condition - uses / Math.Max(1, item.Def.Durability * (1 + (item.Grip?.Lasts ?? 0))));
        if (good && item.Condition < 0.5 && slot == ItemSlot.Weapon) owner.Deeds[(int)Deed.WeaponsBroken]++;
        if (item.Strength == before) return;
        if (item.Condition <= 0)
        {
            ItemsBroken++;
            item.Log(TickCount, $"Broke in the hands of {owner.FullName}");
            owner.Log(TickCount, $"The {item.FullName} broke");
        }
        double hurt = owner.MaxHp - owner.Hp;
        owner.SkillsChanged();
        owner.Hp = Math.Max(0.1, owner.MaxHp - hurt);
    }

    private void Repair(Item item, double upTo, string who)
    {
        if (item.Condition >= upTo) return;
        if (item.Condition < 0.3) item.Log(TickCount, $"Repaired by {who}");
        item.Condition = upTo;
        ItemsRepaired++;
    }

    /// <summary>A tribe's smith looks after the gear of those around it. It needs bone or iron, and never makes things like new.</summary>
    private void MendForKin(Creature c)
    {
        if (c.Find("smithing") is not { } smithing) return;
        string? material = c.Bag.ContainsKey("iron_ore") ? "iron_ore" : c.Bag.ContainsKey("bone") ? "bone" : null;
        if (material == null) return;
        double upTo = 0.6 + 0.035 * smithing.Level;
        foreach (var o in Creatures)
        {
            if (!o.Alive || o.Species.LineageIndex != c.Species.LineageIndex || o.Items.Count == 0 || Dist(c, o) > c.Sight) continue;
            if (o.Items.Find(i => i.Condition < Math.Min(0.5, upTo)) is not { } item || !CanSee(c.X, c.Y, o.X, o.Y)) continue;
            Repair(item, upTo, c.FullName);
            o.SkillsChanged();
            if (--c.Bag[material] <= 0) c.Bag.Remove(material);
            c.Deeds[(int)Deed.ItemsCrafted]++;
            GainXp(c, 2);
            return;
        }
    }

    /// <summary>Once a day: trinkets wear off slowly, and enchanted things mend themselves.</summary>
    private void ItemDay()
    {
        foreach (var c in Creatures)
        {
            if (c.Items.Count == 0) continue;
            if (!c.Species.Undead) WearDown(c, ItemSlot.Trinket);
            bool mended = false;
            foreach (var i in c.Items) mended |= SelfMend(i);
            if (mended) c.SkillsChanged();
        }
        foreach (var l in LooseItems) SelfMend(l.Item);
    }

    private static bool SelfMend(Item item)
    {
        double share = 0;
        foreach (var e in item.Enchantments) share += e.RepairPerDay;
        if (share <= 0 || item.Condition >= 1) return false;
        item.Condition = Math.Min(1, item.Condition + share);
        return true;
    }

    // ---- Enchantments ----

    private EnchantmentDef? PickEnchantment(Item item, double luck)
    {
        EnchantmentDef? chosen = null;
        double total = 0;
        foreach (var e in Content.Enchantments)
        {
            if (e.Slots.Count > 0 && !e.Slots.Contains(item.Def.Slot) || item.Enchantments.Contains(e)) continue;
            double weight = e.Weight * Math.Pow(luck, (int)e.Rarity);
            total += weight;
            if (Rng.Chance(weight / total)) chosen = e;
        }
        return chosen;
    }

    private bool Enchant(Item item, double luck, string who)
    {
        if (item.Enchantments.Count >= 2 || item.Def.Id == "ash" || PickEnchantment(item, luck) is not { } e) return false;
        item.Enchantments.Add(e);
        item.Log(TickCount, $"Enchanted by {who}: {e.Name}");
        return true;
    }
}
