namespace IsekaiSim;

/// <summary>One single object with its own story.</summary>
public sealed class Item
{
    public required ItemDef Def { get; init; }
    /// <summary>1 is normal. Multiplies its effects.</summary>
    public double Quality = 1;
    /// <summary>Earned by deeds. Empty for ordinary things.</summary>
    public string Name = "";
    public int Kills;
    /// <summary>How many have carried it.</summary>
    public int Owners;
    /// <summary>Who had it when they died.</summary>
    public string LastOwner = "";
    /// <summary>Has woken up. The hungry ones drive their owner on, the others choose whom they serve.</summary>
    public bool Awake, Hungry;
    /// <summary>1 is like new, 0 is broken.</summary>
    public double Condition = 1;
    public List<EnchantmentDef> Enchantments { get; } = [];
    /// <summary>How much of its effect is left. A worn item is weaker, a broken one useless.</summary>
    public double Strength => (Condition <= 0 ? 0 : Condition < 0.25 ? 0.6 : 1) * (Awake ? 1.3 : 1);
    public List<(long Tick, string Text)> History { get; } = [];
    public double Worth => Def.Value * Quality * (Name != "" ? 1.3 : 1) * (1 + 0.35 * Enchantments.Count) * (0.15 + 0.85 * Math.Sqrt(Condition));
    private string PlainName => Enchantments.Count > 0 ? $"{Def.Name} {string.Join(" and ", Enchantments.Select(e => e.Name))}" : Def.Name;
    public string FullName => Name != "" ? $"{Name}, {PlainName}" : Quality > 1.25 ? $"fine {PlainName}" : Quality < 0.8 ? $"poor {PlainName}" : PlainName;
    internal void Log(long tick, string text)
    {
        if (History.Count >= 30) History.RemoveAt(1);
        History.Add((tick, text));
    }
}

public sealed class LooseItem
{
    public int X, Y;
    public required Item Item { get; init; }
    public long FadeTick;
}

public sealed class Chest
{
    public int X, Y;
    public List<Item> Items { get; } = [];
    public bool Opened;
    public long OpenedTick;
}

public sealed class Trap
{
    public int X, Y;
    public required TrapDef Def { get; init; }
    public long ArmedTick;
    public int Caught, Killed;
}

public sealed partial class World
{
    public List<Chest> Chests { get; } = [];
    public List<LooseItem> LooseItems { get; } = [];
    public Dictionary<int, Trap> Traps { get; } = [];
    public int ChestsOpened { get; private set; }
    public int NamedItems { get; private set; }
    /// <summary>Famous things the dungeon took back. They return in later chests.</summary>
    private readonly List<Item> _treasury = [];

    // ---- Items ----

    private Item MakeItem(ItemDef def, string origin)
    {
        var item = new Item { Def = def, Quality = Math.Round(1 + Rng.Bell() * 0.4, 2) };
        item.Log(TickCount, origin);
        return item;
    }

    private static bool Wants(Creature c, Item item) => c.Species.UsesItems && c.Adult && Suits(c, item.Def) && item.Worth > (c.Equipped(item.Def.Slot)?.Worth ?? 0) * 1.05;

    /// <summary>People use what their class has learned to use.</summary>
    private static bool Suits(Creature c, ItemDef def) => c.Person?.Class is not { } k || def.Kind == ""
        || (def.Slot == ItemSlot.Weapon ? k.Weapons.Count == 0 || k.Weapons.Contains(def.Kind) : def.Slot != ItemSlot.Armor || k.Armors.Count == 0 || k.Armors.Contains(def.Kind));

    /// <summary>For things it does not use itself: adventurers take them along to sell.</summary>
    private void TakeOrDrop(Creature c, Item item, int x, int y)
    {
        if (c.Person != null && c.Person.Spares.Count < 6) c.Person.Spares.Add(item); else Drop(item, x, y);
    }

    private void Equip(Creature c, Item item, string how)
    {
        var old = c.Equipped(item.Def.Slot);
        c.Items.Remove(old!);
        c.Items.Add(item);
        item.Owners++;
        double hurt = c.MaxHp - c.Hp;
        c.SkillsChanged();
        c.Hp = Math.Max(0.1, c.MaxHp - hurt);
        item.Log(TickCount, $"{how} by {c.FullName}");
        string text = $"{c.FullName} {how.ToLowerInvariant()} {(item.Name != "" ? item.FullName : A(item.FullName))}";
        if (item.Name != "" || item.Def.Rarity >= Rarity.Epic) Record(Importance.Normal, text, c); else c.Log(TickCount, text);
        if (old != null) TakeOrDrop(c, old, c.X, c.Y);
    }

    private void Drop(Item item, int x, int y) =>
        LooseItems.Add(new LooseItem { X = x, Y = y, Item = item, FadeTick = TickCount + (long)(Def.ItemDays * Def.TicksPerDay) });

    /// <summary>A weapon that has killed often enough gets a name that outlives its owner.</summary>
    private void CountWeaponKill(Creature killer, Creature victim)
    {
        if (killer.Equipped(ItemSlot.Weapon) is not { } weapon) return;
        weapon.Kills++;
        if (victim.Notable) weapon.Log(TickCount, $"Killed {victim.FullName}");
        if (weapon.Kills != Def.KillsForName || weapon.Name != "") return;
        weapon.Name = Content.Names.TryGetValue("weapon", out var names) ? Rng.Pick(names.Start) + Rng.Pick(names.End) : "Nameless";
        NamedItems++;
        weapon.Log(TickCount, $"Named {weapon.Name} after {weapon.Kills} kills in the hands of {killer.FullName}");
        killer.SkillsChanged();
        Record(Importance.Normal, $"The {weapon.Def.Name} of {killer.FullName} has killed {weapon.Kills} times. It is now called {weapon.Name}", killer);
    }

    /// <summary>Puts on the best of what lies there, one thing for each place. The rest stays.</summary>
    private static void TakeGear(Creature c, Corpse k)
    {
        foreach (var item in k.Items.OrderByDescending(i => i.Worth).ToList())
            if (c.Equipped(item.Def.Slot) == null) { c.Items.Add(item); k.Items.Remove(item); }
    }

    private void DropItems(Corpse k)
    {
        foreach (var item in k.Items) Drop(item, k.X, k.Y);
        k.Items.Clear();
    }

    private void LootCorpse(Creature c, Corpse k)
    {
        for (int i = k.Items.Count - 1; i >= 0; i--)
        {
            if (!Wants(c, k.Items[i])) continue;
            var item = k.Items[i];
            k.Items.RemoveAt(i);
            Equip(c, item, "Taken from a corpse");
        }
    }

    /// <summary>Chests and things on the ground attract everyone who has hands for them.</summary>
    private bool SeekLoot(Creature c)
    {
        int best = c.Sight + 1, x = 0, y = 0;
        foreach (var chest in Chests)
        {
            if (chest.Opened) continue;
            int d = Dist(c.X, c.Y, chest.X, chest.Y);
            if (d < best && CanSee(c.X, c.Y, chest.X, chest.Y)) (best, x, y) = (d, chest.X, chest.Y);
        }
        // From outside nobody can tell a mimic from a chest. The careful look twice.
        foreach (var m in _mimics)
        {
            if (!m.Alive || m.Floor != c.Floor || m.Goal is not (Goal.Rest or Goal.Idle) || m.Species.LineageIndex == c.Species.LineageIndex) continue;
            int d = Dist(c.X, c.Y, m.X, m.Y);
            if (d < best && (m.Id * 7 + c.Id) % 100 >= 100 * Math.Min(0.9, c.Mod(Stat.TrapSense) * 0.6) && CanSee(c.X, c.Y, m.X, m.Y)) (best, x, y) = (d, m.X, m.Y);
        }
        foreach (var l in LooseItems)
        {
            int d = Dist(c.X, c.Y, l.X, l.Y);
            if (d < best && (Wants(c, l.Item) || c.Person is { Spares.Count: < 6 }) && CanSee(c.X, c.Y, l.X, l.Y)) (best, x, y) = (d, l.X, l.Y);
        }
        if (best > c.Sight) return false;
        SetGoal(c, Goal.Loot);
        (c.GoalX, c.GoalY, c.GoalUntil) = (x, y, TickCount + 200);
        return true;
    }

    private void Loot(Creature c)
    {
        if (TickCount > c.GoalUntil) { c.Goal = Goal.Idle; return; }
        if (Dist(c.X, c.Y, c.GoalX, c.GoalY) > 1) { StepTowards(c, c.GoalX, c.GoalY); return; }
        c.Goal = Goal.Idle;
        if (OpenMimic(c)) return;
        if (Chests.Find(k => !k.Opened && k.X == c.GoalX && k.Y == c.GoalY) is { } chest)
        {
            chest.Opened = true;
            chest.OpenedTick = TickCount;
            ChestsOpened++;
            c.Deeds[(int)Deed.ChestsOpened]++;
            GainXp(c, 5);
            c.Log(TickCount, "Opened a chest");
            FindCoins(c);
            foreach (var item in chest.Items)
                if (Wants(c, item)) Equip(c, item, "Found in a chest"); else TakeOrDrop(c, item, chest.X, chest.Y);
            chest.Items.Clear();
        }
        for (int i = LooseItems.Count - 1; i >= 0; i--)
        {
            var l = LooseItems[i];
            if (l.X != c.GoalX || l.Y != c.GoalY || !Wants(c, l.Item) && c.Person is not { Spares.Count: < 6 }) continue;
            LooseItems.RemoveAt(i);
            if (Wants(c, l.Item)) Equip(c, l.Item, "Picked up"); else c.Person!.Spares.Add(l.Item);
            break; // what is dropped in exchange stays for others
        }
    }

    private void FadeItems()
    {
        foreach (var l in LooseItems)
            if (l.FadeTick <= TickCount && Core != null)
            {
                Earn(l.Item.Def.Value * 0.5);
                if (l.Item.Name != "") { l.Item.Log(TickCount, "Sank into the dungeon"); _treasury.Add(l.Item); }
            }
        LooseItems.RemoveAll(l => l.FadeTick <= TickCount);
        Chests.RemoveAll(k => k.Opened && TickCount - k.OpenedTick > 4L * Def.TicksPerDay);
    }

    // ---- Chests and traps of the dungeon ----

    /// <summary>A small share of the daily mana goes into bait and thorns.</summary>
    private void FurnishDungeon(DungeonCoreDef d)
    {
        Core!.Furnishing = Math.Min(Core.Furnishing + Core.EarnedYesterday * d.FurnishShare * (Core.Temper is Temper.Greedy or Temper.Cunning ? 1.5 : 1), 400);
        int floor = RandomDungeonFloor(), depth = FloorNumber(floor);
        if (Content.Items.Count > 0 && Core.Furnishing >= d.ChestCost && Core.Mana >= d.ChestCost && Chests.Count(k => !k.Opened && FloorOf(k.Y) == floor) < Roomy(d.ChestsPerFloor))
        {
            Core.Furnishing -= d.ChestCost;
            Spend(d.ChestCost);
            Did("chests placed");
            PlaceChest(floor);
        }
        // Bait first: traps without anything to guard catch nobody.
        if (Content.Items.Count > 0 && Core.Furnishing < d.ChestCost && Chests.Count(k => !k.Opened) < Floors.Count
            && Core.Acts.GetValueOrDefault("chests placed") <= 2 * Core.Acts.GetValueOrDefault("traps set")) return;
        var kinds = Content.Traps.Where(t => t.FromFloor <= depth && t.Cost <= Core.Furnishing && t.Cost <= Core.Mana).ToList();
        if (kinds.Count == 0 || Traps.Values.Count(t => FloorOf(t.Y) == floor) >= Roomy(d.TrapsPerFloor)) return;
        var def = kinds[0];
        double total = 0;
        foreach (var k in kinds) { total += k.Weight; if (Rng.Chance(k.Weight / total)) def = k; }
        if (TrapPlace(floor) is not { } place) return;
        Core.Furnishing -= def.Cost;
        Spend(def.Cost);
        Did("traps set");
        Traps[place] = new Trap { X = place % W, Y = place / W, Def = def };
    }

    private void PlaceChest(int floor)
    {
        // A quiet corner: away from stairs, nests and burrows.
        int best = -1, bestScore = int.MinValue;
        for (int i = 0; i < 40; i++)
        {
            int tile = RandomOpen(floor);
            if (Burrow[tile] || Nest[tile] || _link[tile] != 0 || Traps.ContainsKey(tile)) continue;
            int walls = 0;
            foreach (var (dx, dy) in Dirs) if (Rock[tile + dy * W + dx]) walls++;
            int score = walls * 3 + StairTiles.Where(t => FloorOf(t / W) == floor).Select(t => Math.Min(20, Dist(t % W, t / W, tile % W, tile / W))).DefaultIfEmpty(20).Min();
            if (score > bestScore) (best, bestScore) = (tile, score);
        }
        if (best < 0) return;
        var chest = new Chest { X = best % W, Y = best / W };
        Chests.Add(chest);
        if (_treasury.Count > 0 && Rng.Chance(0.4))
        {
            var famous = Rng.Pick(_treasury);
            _treasury.Remove(famous);
            famous.Log(TickCount, $"Appeared in a chest on {FloorText(floor)}");
            chest.Items.Add(famous);
            return;
        }
        // Deeper floors hold better things.
        double luck = Rng.NextDouble() * Math.Pow(0.75, FloorNumber(floor) - 1);
        var rarity = luck < 0.01 ? Rarity.Legendary : luck < 0.05 ? Rarity.Epic : luck < 0.17 ? Rarity.Rare : luck < 0.45 ? Rarity.Uncommon : Rarity.Common;
        var options = Content.Items.Where(i => i.InChests && i.Rarity == rarity).ToList();
        if (options.Count == 0) options = Content.Items.Where(i => i.InChests).ToList();
        if (options.Count == 0) return;
        var item = MakeItem(Rng.Pick(options), $"Created by the dungeon on {FloorText(floor)}");
        if (Rng.Chance(0.05 + 0.07 * FloorNumber(floor))) Enchant(item, 0.4 + 0.1 * FloorNumber(floor), "the dungeon");
        chest.Items.Add(item);
    }

    private int? TrapPlace(int floor)
    {
        // Close to what is worth guarding: a chest, the core, or the way down.
        var guarded = Chests.Where(k => !k.Opened && FloorOf(k.Y) == floor).Select(k => k.Y * W + k.X)
            .Concat(StairTiles.Where(t => FloorOf(t / W) == floor && StairsTo(t) > t)).ToList();
        if (Core != null && FloorOf(Core.Y) == floor) guarded.Add(Core.Y * W + Core.X);
        for (int i = 0; i < 40; i++)
        {
            int tile = guarded.Count > 0 && Rng.Chance(0.8) ? Rng.Pick(guarded) + Rng.Between(-4, 4) * W + Rng.Between(-4, 4) : RandomOpen(floor);
            if (tile < 0 || tile >= Rock.Length || FloorOf(tile / W) != floor || Rock[tile] || Burrow[tile] || Nest[tile] || _link[tile] != 0 || Traps.ContainsKey(tile)) continue;
            if (Chests.Exists(k => k.Y * W + k.X == tile)) continue;
            return tile;
        }
        return null;
    }

    /// <summary>Those who grew up here know where not to step. Newcomers from other floors know less.</summary>
    private void StepOnTrap(Creature c, Trap trap)
    {
        if (TickCount < trap.ArmedTick || c.IsGuardian) return;
        double careless = c.Person != null ? 0.3 : c.HomeFloor == FloorOf(c.Y) ? 0.012 : 0.05;
        if (!Rng.Chance(careless * (1 - Math.Min(0.9, c.Mod(Stat.TrapSense))))) return;
        trap.ArmedTick = TickCount + (long)(trap.Def.RearmDays * Def.TicksPerDay);
        trap.Caught++;
        c.Deeds[(int)Deed.TrapsSprung]++;
        double power = trap.Def.Power * (1 + 0.35 * FloorOf(c.Y));
        c.Log(TickCount, $"Stepped into {A(trap.Def.Name.ToLowerInvariant())}");
        switch (trap.Def.Effect)
        {
            case TrapEffect.Snare: c.StunnedUntil = TickCount + (long)(power * 10); break;
            case TrapEffect.Poison: AddPoison(c, power, null); break;
            default:
                double damage = Math.Max(1, power - c.Mod(Stat.Armor));
                if (trap.Def.Effect == TrapEffect.Fire)
                {
                    damage *= 1 - Math.Min(0.9, c.Mod(Stat.FireResistance));
                    c.Deeds[(int)Deed.Burned] += damage / c.MaxHp;
                }
                c.Hp -= damage;
                c.Deeds[(int)Deed.Hurt] += damage / c.MaxHp;
                c.LastHurt = TickCount;
                if (c.Hp > 0) break;
                trap.Killed++;
                Die(c, A(trap.Def.Name.ToLowerInvariant()));
                break;
        }
    }
}
