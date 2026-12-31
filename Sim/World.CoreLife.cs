namespace IsekaiSim;

/// <summary>Every dungeon has a character. It decides what the core likes to spend its mana on.</summary>
public enum Temper { Builder, Warlike, Nurturing, Cunning, Greedy }

public sealed partial class World
{
    /// <summary>When the core was destroyed, or -1.</summary>
    public long CoreLostTick { get; private set; } = -1;
    public string CoreLostBy { get; private set; } = "";
    /// <summary>Where the ruins of the last core lie, or -1.</summary>
    public int CoreRuin { get; private set; } = -1;
    /// <summary>How often a new core has formed.</summary>
    public int CoresReborn { get; private set; }
    private float[] _manaBefore = [];
    /// <summary>Share of its old mana that the dungeon still has. 1 while the core lives.</summary>
    public double ManaLeft { get; private set; } = 1;

    public static string TemperText(Temper t) => t switch
    {
        Temper.Builder => "a builder: it loves wide halls and new floors",
        Temper.Warlike => "warlike: it raises champions and keepers",
        Temper.Nurturing => "nurturing: it cares for its creatures",
        Temper.Cunning => "cunning: it bends mana and sets traps",
        _ => "greedy: it lures visitors with treasure",
    };

    // ---- More things a core can do ----

    private sealed record CoreAct(string Name, double Cost, double[] Taste, Func<bool> Do);

    /// <summary>After the urgent matters the core follows its own inclination, once a day at most.</summary>
    private void FollowTemper()
    {
        var core = Core!;
        // Order of tastes: builder, warlike, nurturing, cunning, greedy.
        CoreAct[] acts =
        [
            new("chambers dug", 110, [4, 1, 1, 1, 1], DigChamber),
            new("moss grown", 90, [1, 0.5, 4, 0.5, 1], GrowGarden),
            new("champions raised", 160, [1, 4, 2, 1, 0.5], RaiseChampion),
            new("keepers appointed", 260, [1, 3, 1, 1.5, 1], AppointKeeper),
            new("ley lines bent", 180, [1.5, 1, 1.5, 4, 1], BendLeyLine),
            new("treasures made", 220, [0.5, 0.5, 0.5, 1, 4], MakeTreasure),
            new("places built", 0, [2, 0.7, 1, 1, 1], BuildSomething),
        ];
        if (!Rng.Chance(0.3)) return;
        CoreAct? chosen = null;
        double total = 0;
        foreach (var act in acts)
        {
            if (core.Mana < act.Cost * 1.5) continue;
            double taste = act.Taste[(int)core.Temper];
            total += taste;
            if (Rng.Chance(taste / total)) chosen = act;
        }
        if (chosen == null || !chosen.Do()) return;
        Spend(chosen.Cost);
        Did(chosen.Name);
    }

    private void Spend(double mana)
    {
        Core!.Mana -= mana;
        Core.Spent += mana;
        if (Core.Level <= Core.LevelSeen) return;
        Core.LevelSeen = Core.Level;
        Core.Hp = Core.MaxHp;
        Record(Importance.Major, $"The dungeon core has reached level {Core.Level}");
    }

    private bool DigChamber()
    {
        for (int tries = 0; tries < 40; tries++)
        {
            int start = RandomOpen(RandomDungeonFloor());
            var (dx, dy) = Dirs[Rng.Next(4)];
            int middle = start + (dy * W + dx) * 4, open = 0, size = 0;
            if (middle < 0 || middle >= Rock.Length || FloorOf(middle / W) != FloorOf(start / W) || Math.Abs(middle % W - start % W) > 4) continue;
            for (int y = -4; y <= 4; y++)
                for (int x = -4; x <= 4; x++)
                    if (x * x + y * y <= 17 && middle + y * W + x is var t && t >= 0 && t < Rock.Length) { size++; if (!Rock[t]) open++; }
            if (open > size / 2) continue; // already a hall
            for (int y = -4; y <= 4; y++)
                for (int x = -4; x <= 4; x++)
                    if (x * x + y * y <= 17 && middle + y * W + x is var t && t >= 0 && t < Rock.Length && FloorOf(t / W) == FloorOf(middle / W) && Math.Abs(t % W - middle % W) <= 4 && Diggable(t)) DigOut(t, null);
            return true;
        }
        return false;
    }

    private bool GrowGarden()
    {
        // The barest floor gets help first.
        int size = W * FloorHeight, best = -1;
        double least = 0.45;
        for (int z = FirstDungeonFloor; z < Floors.Count; z++)
        {
            double sum = 0;
            int n = 0;
            for (int i = z * size; i < (z + 1) * size; i += 7) if (!Rock[i]) { sum += Moss[i]; n++; }
            if (n > 0 && sum / n < least) (least, best) = (sum / n, z);
        }
        if (best < 0) return false;
        for (int i = best * size; i < (best + 1) * size; i++) if (!Rock[i] && !Nest[i]) Moss[i] = Math.Min(1, Moss[i] + 0.35f);
        return true;
    }

    private bool RaiseChampion()
    {
        // Somebody who is close to becoming more.
        var c = Creatures.Where(c => c.Alive && c.Person == null && c.Adult && !c.Species.Undead && c.Species.Evolutions.Count > 0 && c.EvolvingTo == null && c.Species.Tier < 1 + Core!.Level)
            .MaxBy(c => c.TotalLevel + Rng.NextDouble() * 12);
        if (c == null) return false;
        c.Biomass += 6 + 2 * Core!.Level;
        c.Log(TickCount, "Felt the attention of the dungeon core, and grew");
        GainXp(c, 60 + 50 * Core.Level);
        return true;
    }

    private bool AppointKeeper()
    {
        for (int z = FirstDungeonFloor; z < Floors.Count - 1; z++)
        {
            if (Core!.Keepers.TryGetValue(z, out var old) && old.Alive) continue;
            var c = Creatures.Where(c => c.Alive && c.SealedUntil == 0 && c.Captor == null && c.Person == null && c.Colony == null && c.Adult && IsNative(c.Species) && !c.Species.Rooted && !c.Welcome && c.Species.Forms?.How != "grace" && c.Species.Lineage != "angel" && FloorOf(c.Y) == z && c.EvolvingTo == null && !c.IsGuardian).MaxBy(c => c.Threat0);
            if (c == null) continue;
            TakePost(c, z);
            Record(Importance.Major, $"The dungeon has made {c.Name}, {A(c.Kind.ToLowerInvariant())}, keeper of {FloorText(z)}", c);
            return true;
        }
        return false;
    }

    private bool BendLeyLine()
    {
        if (Content.ManaKinds.Count == 0) return false;
        var kind = Rng.Pick(Content.ManaKinds);
        int middle = RandomOpen(RandomDungeonFloor()), floor = FloorOf(middle / W);
        for (int y = -9; y <= 9; y++)
            for (int x = -9; x <= 9; x++)
            {
                int t = middle + y * W + x;
                if (x * x + y * y > 81 || t < 0 || t >= Rock.Length || FloorOf(t / W) != floor || t / W != middle / W + y || Math.Abs(t % W - middle % W) > 9) continue;
                double fall = 1 - Math.Sqrt(x * x + y * y) / 9;
                Mana[t] = (float)Math.Min(1.3, Mana[t] + 0.35 * fall);
                if (fall > 0.25) { ManaKind[t] = kind.Index + 1; _growth[t] = GrowthAt(t, Floors[floor].Def); }
            }
        Record(Importance.Normal, $"The dungeon has bent a ley line on {FloorText(floor)}. {kind.Name} mana flows there now");
        return true;
    }

    private bool MakeTreasure()
    {
        int floor = FirstDungeonFloor + (int)(Math.Sqrt(Rng.NextDouble()) * (Floors.Count - FirstDungeonFloor)); // rather deep
        int before = Chests.Count;
        PlaceChest(floor);
        if (Chests.Count == before) return false;
        foreach (var item in Chests[^1].Items)
        {
            item.Quality = Math.Min(1.8, item.Quality + 0.2);
            Enchant(item, 0.9, "the dungeon");
        }
        return true;
    }

    /// <summary>When intruders come close to the heart, it defends itself.</summary>
    private void DefendCore()
    {
        if (Core == null || TickCount < Core.NextDefence) return;
        int floor = FloorOf(Core.Y);
        var intruders = Creatures.Where(c => c.Alive && c.Person != null && FloorOf(c.Y) == floor && Dist(c.X, c.Y, Core.X, Core.Y) < 25).ToList();
        if (intruders.Count == 0 || Core.Mana < 150) return;
        double strongest = intruders.Max(c => c.Threat0);
        var form = Content.Species.Where(s => s.Lineage != "angel" && IsNative(s) && !s.Rooted && !s.Mimic && s.Caste == "" && s.Pattern == null && s.Origin == "" && _knownLineages.Contains(s.Lineage) && !s.OnlyOne && s.Tier <= Math.Min(3, 1 + Core.Level / 2)
            && s.Attributes.Strength + s.Attributes.Endurance * 0.6 < strongest * 1.1).MaxBy(s => s.Attributes.Strength + s.Attributes.Endurance * 0.6);
        if (form == null) return;
        // Those it has called before are still here. An army of the greatest would soon leave nobody else alive.
        int count = Math.Min(Math.Clamp(intruders.Count - 1, 1, 4), 5 - Population[form.Index]);
        if (count <= 0) return;
        for (int i = 0; i < count; i++)
        {
            var c = Spawn(form, Core.Y * W + Core.X, special: false);
            c.Level = Math.Min(c.LevelCap, 2 + 2 * Core.Level);
            c.Refresh();
            c.Hp = c.MaxHp;
            c.Personality.Bravery = 1;
        }
        Spend(110);
        Did("defenders called");
        Core.NextDefence = TickCount + Def.TicksPerDay;
        Record(Importance.Normal, $"The core feels intruders and calls {count} defenders: {Many(form)}");
    }

    // ---- The end of a core, and a new beginning ----

    public bool CoreIsGuarded => Core?.Guardian is { Alive: true };

    /// <summary>A blow against the heart of the dungeon. The guardian has to fall first.</summary>
    private void StrikeCore(Creature c)
    {
        if (Core == null || CoreIsGuarded) { c.Goal = Goal.Idle; return; }
        if (Dist(c.X, c.Y, Core.X, Core.Y) > 1) { if (c.Path is { Count: > 0 }) FollowPath(c, Goal.StrikeCore); else StepTowards(c, Core.X, Core.Y); return; }
        if (TickCount < c.NextAttack) return;
        c.NextAttack = TickCount + 10;
        WearDown(c, ItemSlot.Weapon);
        Core.Hp -= Math.Max(1, c.Strength * (1 + c.Mod(Stat.Damage)) * 0.5 + c.Magic * 0.3);
        if (Core.Hp <= 0) ShatterCore(c);
    }

    public void ShatterCore(Creature? by)
    {
        if (Core is not { } core) return;
        int floor = FloorOf(core.Y);
        bool eaten = by is { Person: null };
        CoreRuin = core.Y * W + core.X;
        CoreLostTick = TickCount;
        CoreLostBy = by?.FullName ?? "nobody";
        if (by != null) FirstEver(by, "shatter_core");
        _manaBefore = (float[])Mana.Clone();
        ManaLeft = 1;
        if (core.Guardian != null) core.Guardian.IsGuardian = false;
        foreach (var k in core.Keepers.Values) k.IsKeeper = false;
        foreach (var d in Duels.ToList()) EndDuel(d, null, "");
        foreach (var c in Creatures) if (c.IsGuardian) c.IsGuardian = false;
        Core = null;
        if (by == null) Record(Importance.Historic, "The dungeon core has shattered. The dungeon begins to die");
        else if (eaten) Record(Importance.Historic, $"{by.FullName}, {A(by.Kind.ToLowerInvariant())}, has devoured the dungeon core. The dungeon has lost its heart, and gained a tyrant", by);
        else Record(Importance.Historic, $"{by.FullName} has destroyed the dungeon core on {FloorText(floor)}. The dungeon begins to die", by);
        LastWords(by, floor);
        // Its stored mana breaks free.
        double burst = Math.Min(1, core.Mana / 4000);
        for (int i = floor * W * FloorHeight; i < (floor + 1) * W * FloorHeight; i++) Mana[i] = (float)Math.Min(1.3, Mana[i] + 0.4 * burst);
        if (by == null) return;
        if (eaten)
        {
            by.CoreSize += 400 + core.Mana * 0.1;
            by.LevelCap += 20;
            by.Legacy += 1;
            by.Title = "Dungeon Eater";
            Renew(by);
            by.Hp = by.MaxHp;
            return;
        }
        if (by.Person!.Party?.Quest is { Kind: QuestKind.Conquest } done) done.Done = 1;
        var members = by.Person.Party?.Members.ToList() ?? [by];
        foreach (var m in members)
        {
            GainXp(m, 1500);
            GainFame(m, 150);
            m.Person!.Gold += 300;
            m.Log(TickCount, "Stood there when the dungeon core broke");
        }
        by.Title = "Corebreaker";
        if (Content.Items.Find(i => i.Id == "core_shard") is { } def)
        {
            var shard = MakeItem(def, $"Broken out of the dungeon core by {by.FullName}");
            shard.Quality = 1.3;
            if (Wants(by, shard)) Equip(by, shard, "Taken from the core"); else TakeOrDrop(by, shard, by.X, by.Y);
        }
        if (Town != null) Record(Importance.Major, $"{Town.Name} celebrates. Some already ask what the town will live on now");
    }

    /// <summary>Without a core the dungeon fades. After a while a new heart can form.</summary>
    private void FadingDay()
    {
        if (Def.Core == null || CoreLostTick < 0) return;
        if (Core == null)
        {
            ManaLeft = Math.Max(0.4, ManaLeft - 0.012);
            double days = (TickCount - CoreLostTick) / (double)Def.TicksPerDay;
            if (days > 25)
            {
                // A monster with a mighty core of its own can become the new heart.
                var heir = Creatures.Where(c => c.Alive && c.Person == null && c.CoreRank >= 4 && !InTown(c)).MaxBy(c => c.CoreSize);
                if (days > 70 || Rng.Chance(heir != null ? 0.04 : 0.025)) Rebirth(heir); // a year and a half without a heart is long enough
            }
        }
        else if (ManaLeft < 1) ManaLeft = Math.Min(1, ManaLeft + 0.02);
        else { CoreLostTick = -1; _manaBefore = []; return; }
        for (int i = 0; i < Mana.Length && i < _manaBefore.Length; i++) Mana[i] = (float)(_manaBefore[i] * ManaLeft);
    }

    private void Rebirth(Creature? heir)
    {
        Core = new DungeonCore { Mana = Def.Core!.StartMana + (heir?.CoreSize ?? 0) * 3, Temper = (Temper)Rng.Next(5), FloorsGrown = Floors.Count - Math.Max(1, Def.Floors.Count) };
        CoresReborn++;
        PlaceCore();
        if (heir == null) { Record(Importance.Historic, "Deep below, the ley lines have found each other again. A new dungeon core has formed"); return; }
        Record(Importance.Historic, $"The core of {heir.FullName}, {A(heir.Kind.ToLowerInvariant())}, has outgrown its body. A new dungeon core has awoken, and it remembers being alive", heir);
        Core.Name = heir.Name;
        ForgetUnique(heir);
        LeaveBurrow(heir);
        if (heir.Colony?.Queen == heir) QueenDied(heir);
        foreach (var item in heir.Items) Drop(item, heir.X, heir.Y);
        heir.Items.Clear();
        heir.DeathTick = TickCount; // not dead, but no longer a creature
    }

    /// <summary>Only the strongest monsters dare to reach for the heart themselves.</summary>
    private bool CovetsCore(Creature c) => Core != null && !CoreIsGuarded && c.Species.Tier >= 3 && c.CoreRank >= 5 && !c.IsKeeper && c.Colony == null && c.Floor == FloorOf(Core.Y);
}

public static class TextTools
{
    public static string Plural(this string one)
    {
        // "emperor of leftovers", "lion in the snow": only what comes first is many.
        foreach (string joint in new[] { " of ", " in ", " under ", " who ", " with ", " at ", " for " })
            if (one.IndexOf(joint, StringComparison.Ordinal) is > 0 and int cut) return one[..cut].Plural() + one[cut..];
        if (one.EndsWith("itself") || one.EndsWith("Itself")) return one;
        foreach (var (end, many) in new[] { ("wolf", "wolves"), ("larva", "larvae"), ("mouse", "mice"), ("human", "humans"), ("shaman", "shamans"), ("man", "men"), ("fish", "fish"), ("jelly", "jellies"), ("sheep", "sheep"), ("moss", "moss"), ("knife", "knives"), ("dwarf", "dwarves"), ("elf", "elves"), ("deer", "deer"), ("larva", "larvae"), ("boots", "boots"), ("coinbeetle", "coin beetles"), ("rustmoth", "rust moths"), ("firebird", "birds of fire"), ("hollow", "things without a face"), ("folk", "folk"), ("kin", "kin"), ("people", "people"), ("undead", "undead"), ("armor", "suits of armor"), ("silk", "silk"), ("angel", "angels"), ("fae", "fae"), ("gel", "gel"), ("dust", "dust"), ("ore", "ore"), ("fur", "fur"), ("venom", "venom"), ("s", "ses"), ("x", "xes"), ("ch", "ches"), ("sh", "shes") })
            if (one.EndsWith(end)) return one[..^end.Length] + many;
        return one.Length > 1 && one[^1] == 'y' && !"aeiou".Contains(one[^2]) ? one[..^1] + "ies" : one + "s";
    }

    /// <summary>"1 day", "3 wolves".</summary>
    public static string Counted(int n, string one) => $"{n} {(n == 1 ? one : one.Plural())}";

    public static string Capital(this string s) => s == "" ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
