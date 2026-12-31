namespace IsekaiSim;

/// <summary>
/// Trades: whoever makes things with their hands becomes better at it, and after years somebody whose name stands on what they make.
/// What cooks, alchemists and rune makers produce is carried along, given to friends, and used up when it matters.
/// </summary>
public sealed partial class World
{
    private const int MostProvisions = 32, PackSize = 4;
    public int ProvisionsMade { get; private set; }
    public int ProvisionsUsed { get; private set; }
    public int LivesByProvisions { get; private set; }

    public static string RankOf(Creature c) => c.Trade is not { } t || t.Def.Ranks.Count == 0 ? "" : c.Person == null && t.Def.Ranks[t.Rank].WildName != "" ? t.Def.Ranks[t.Rank].WildName : t.Def.Ranks[t.Rank].Name;
    public static double PriceOf(Provision p) => Math.Max(2, p.Def.Value * 1.4 * p.Quality);

    /// <summary>Begins a trade. Also for gods and tests. False if there is none of this name, or the hands already have one.</summary>
    public bool TakeUpTrade(Creature c, string id, int level = 1, Creature? teacher = null)
    {
        if (c.Trade != null || Content.Trades.Find(t => t.Id == id) is not { } def) return false;
        c.Trade = new Trade { Def = def, Xp = 10.0 * (level - 1) * (level - 1), Teacher = teacher?.FullName ?? "", TeacherId = teacher?.Id ?? 0, Since = TickCount };
        c.Trade.RankSeen = c.Trade.Rank;
        Renew(c);
        return true;
    }

    /// <summary>A god puts years of practice into somebody's hands.</summary>
    public GodAnswer TeachTrade(Creature c, string id, int level)
    {
        if (Gone(c) is { } why) return No(why);
        if (Content.Trades.Find(t => t.Id == id) is not { } def) return No("Nobody has ever heard of such a trade");
        if (!Almighty && c.Person == null && !c.Species.UsesItems) return No($"{c.FullName} has no hands for it");
        if (Unpaid(GodPower.Skill, 0.5 + level * 0.15, out var poor)) return poor;
        c.Trade = null;
        TakeUpTrade(c, id, Math.Clamp(level, 1, 20));
        c.Log(TickCount, $"Woke up and knew {def.Name.ToLowerInvariant()}, as if there had been years of it");
        Show("bless", c.X, c.Y);
        return Done($"{c.FullName} is {A(RankOf(c))} now, and looks at {Its(c)} hands");
    }

    /// <summary>Practice. A new rank is news in town, and the last ones everywhere.</summary>
    private void Practise(Creature c, double xp)
    {
        if (c.Trade is not { } t) return;
        t.Made++;
        // Whoever does it every day of the week learns slower than somebody who does it for their life.
        t.Xp += xp * (0.8 + Math.Min(1.2, c.Mind / 50)) * (c.Person is { Job: not "" } ? 0.8 : c.Person != null ? 4 : 5);
        if (t.Rank <= t.RankSeen) return;
        t.RankSeen = t.Rank;
        Renew(c);
        string rank = RankOf(c), who = c.Person != null ? $"{c.FullName}" : $"{c.FullName}, {A(c.Kind.ToLowerInvariant())},";
        if (t.Rank == 1) { c.Log(TickCount, $"Is {A(rank)} now, and may sign what {It(c)} {(c.Person != null ? "make" : "makes")}"); return; }
        MakeNotable(c, $"has become {A(rank)}", quiet: true);
        string more = t.Teacher != "" && t.Rank == 2 && Rng.Chance(0.6) ? $". {t.Teacher} has always said so, but only behind {Its(c)} back"
            : t.Rank == 4 ? ". There is nobody left to learn from" : Pun([". People have begun to turn things over and look for the name", $". {t.Made} pieces, and the first ones are still in use, mostly", ". The apprentices whisper now"]);
        Record(t.Rank == 4 ? Importance.Historic : News($"rank {t.Rank}", t.Rank == 3 ? 6 : 4), $"{who} is {A(rank)} now{more}", c);
    }

    // ---- Every day in town ----

    private void TradesDay(Town t)
    {
        if (Content.Trades.Count == 0) return;
        t.Stock["raw_meat"] = Math.Max(t.Stock.GetValueOrDefault("raw_meat"), Math.Min(14, t.Stock.GetValueOrDefault("raw_meat") + 2 + t.Folk.Count / 14)); // the farmers have goats

        // Those who live from it.
        foreach (var def in Content.Trades)
        {
            if (def.Job == "") continue;
            var c = Creatures.Find(c => c.Alive && c.Person?.Job == def.Job) ?? t.Folk.Find(c => c.Alive && c.Person?.Job == def.Job);
            if (c == null) continue;
            if (c.Trade == null) TakeUpTrade(c, def.Id, def.Id == "smith" ? t.SmithLevel : Rng.Between(3, 7));
            if (c.Trade!.Def != def) continue;
            if (def.Id == "smith" && c.Trade.Level < t.SmithLevel) { c.Trade.Xp = 10.0 * (t.SmithLevel - 1) * (t.SmithLevel - 1); c.Trade.RankSeen = c.Trade.Rank; }
            int waiting = t.Provisions.Count(p => p.Def.Trade == def.Id);
            for (int i = 0; i < (def.Id == "smith" ? waiting < 3 && Rng.Chance(0.4) ? 1 : 0 : waiting < 5 ? 3 : waiting < 9 ? 1 : 0); i++) MakeForTown(t, c);
        }
        // What nobody has bought for long is given to the poor, or drunk.
        while (t.Provisions.Count > MostProvisions) t.Provisions.RemoveAt(0);

        foreach (var c in Creatures.Where(c => c.Alive && IsAdventurer(c) && InTown(c) && c.Person!.Party == null).ToList())
        {
            if (c.Trade == null) { ConsiderLesson(t, c); continue; }
            if (c.Person!.Wounded || !Rng.Chance(0.5)) continue;
            if (c.Trade.Def.Id == "smith" && Rng.Chance(0.75) ? ForgeInTown(t, c) : MakeForTown(t, c, own: true)) continue;
            if (c.Trade.Def.Id == "runemaker" && c.Trade.Rank >= 1 && c.Items.Find(i => i.Enchantments.Count == 0 && i.Def.Rarity >= Rarity.Uncommon) is { } bare && t.Stock.GetValueOrDefault("mana_crystal") > 0 && Rng.Chance(0.3))
            {
                t.Stock["mana_crystal"]--;
                if (Enchant(bare, 0.25 + 0.025 * c.Trade.Level, c.FullName)) { Practise(c, 4); Renew(c); }
            }
        }
    }

    /// <summary>A lesson costs money and an evening. Who asks for which one depends on what they are.</summary>
    private void ConsiderLesson(Town t, Creature c)
    {
        var p = c.Person!;
        if (p.Class is not { } k || p.Gold < 28 || c.TotalLevel < 3) return;
        bool born = Content.Trades.Exists(d => d.LikesClasses.Contains(k.Id));
        if (!Rng.Chance(born ? 0.25 : 0.07)) return;
        TradeDef? chosen = null;
        double total = 0;
        foreach (var d in Content.Trades)
        {
            double weight = (d.LikesClasses.Contains(k.Id) ? 6 : 0) + (d.LikesRoles.Contains(k.Role) ? 1.5 : 0.25);
            if (d.Id == "smith" && k.Weapons.Exists(x => x is "axe" or "club" or "sword")) weight += 0.6;
            total += weight;
            if (Rng.Chance(weight / total)) chosen = d;
        }
        if (chosen == null) return;
        var teacher = Creatures.Concat(t.Folk).Where(o => o != c && o.Alive && o.Person != null && o.Trade?.Def == chosen && o.Trade.Level >= 4 && InTown(o)).MaxBy(o => o.Trade!.Level + 0.001 * (o.Id % 100));
        if (teacher == null && !chosen.LikesClasses.Contains(k.Id)) return; // some find it out by themselves
        p.Gold -= 25;
        t.Gold += 25;
        TakeUpTrade(c, chosen.Id, 1, teacher);
        c.Log(TickCount, teacher == null ? $"Has begun with {chosen.Name.ToLowerInvariant()}. Nobody has shown {It(c).Replace("they", "them")} how, and one can smell that"
            : Pun([$"Has asked {teacher.Name} for lessons in {chosen.Name.ToLowerInvariant()}, and was given a broom", $"First lesson in {chosen.Name.ToLowerInvariant()} with {teacher.Name}. It was about washing hands", $"{teacher.Name} has looked at these hands for a while, and has said yes. {chosen.Name}, from tomorrow on"]));
        teacher?.Log(TickCount, $"Has taken {c.Name} on, to learn {chosen.Name.ToLowerInvariant()}");
        Remember(c, teacher ?? c, 0.3, Cause.Raised);
    }

    private ProvisionDef? BestToMake(Creature c, Dictionary<string, int> stock, Func<ProvisionDef, int> have)
    {
        ProvisionDef? best = null;
        double bestScore = 0;
        foreach (var d in Content.Provisions)
        {
            if (d.Trade != c.Trade!.Def.Id || d.Level > c.Trade.Level) continue;
            bool enough = true;
            foreach (var (id, n) in d.Recipe) if (stock.GetValueOrDefault(id) < n) { enough = false; break; }
            if (!enough) continue;
            double score = Math.Sqrt(d.Value) / (1 + 1.5 * have(d)) * Rng.Range(0.6, 1.4);
            if (score > bestScore) (best, bestScore) = (d, score);
        }
        return best;
    }

    private Provision MakeProvision(Creature c, ProvisionDef d, Dictionary<string, int> stock)
    {
        foreach (var (id, n) in d.Recipe) { stock[id] -= n; if (stock[id] <= 0) stock.Remove(id); }
        ProvisionsMade++;
        Practise(c, 1.2 + d.Level * 0.35);
        c.Deeds[(int)Deed.ItemsCrafted]++;
        return new Provision { Def = d, Quality = Math.Round(Math.Clamp(0.85 + 0.022 * c.Trade!.Level + Rng.Bell() * 0.08 + c.Mod(Stat.Craft), 0.7, 1.6), 2), Maker = c.Name, MakerId = c.Id };
    }

    private bool MakeForTown(Town t, Creature c, bool own = false)
    {
        if (BestToMake(c, t.Stock, d => t.Provisions.Count(p => p.Def == d)) is not { } d) return false;
        var made = MakeProvision(c, d, t.Stock);
        // Adventurers keep what they will need, and sell the rest.
        if (own && c.Pack.Count < PackSize && c.Pack.Count(p => p.Def == d) < 2) { c.Pack.Add(made); return true; }
        t.Provisions.Add(made);
        if (own) Earned(c, d.Value * 0.7 * made.Quality);
        return true;
    }

    private bool ForgeInTown(Town t, Creature c)
    {
        ItemDef? best = null;
        double bestScore = 0;
        foreach (var def in Content.Items)
        {
            if (def.Recipe.Count == 0 || !def.SmithMakes || def.CraftLevel > c.Trade!.Level || !CanMake(t.Stock, def)) continue;
            double score = Math.Sqrt(def.Value) * (Wants(c, new Item { Def = def }) ? 1.6 : 1) / (1 + t.Shop.Count(i => i.Def == def)) * Rng.Range(0.6, 1.4);
            if (score > bestScore) (best, bestScore) = (def, score);
        }
        if (best == null) return false;
        var item = Craft(t.Stock, best, c.Trade!.Level, c.FullName);
        Sign(c, item);
        Practise(c, 2 + best.CraftLevel * 0.4);
        c.Deeds[(int)Deed.ItemsCrafted]++;
        if (Wants(c, item) && item.Worth > (c.Equipped(best.Slot)?.Worth ?? 0) * 1.1)
        {
            if (c.Equipped(best.Slot) is { } old) { c.Items.Remove(old); t.Shop.Add(old); }
            Equip(c, item, "Made");
        }
        else { t.Shop.Add(item); Earned(c, item.Worth * 0.6); }
        return true;
    }

    /// <summary>From the third rank on the name stands on the piece. Once in a while it is the piece of a lifetime.</summary>
    private void Sign(Creature c, Item item)
    {
        item.MakerId = c.Id;
        if (c.Trade is not { Rank: >= 2 } t) return;
        item.Maker = c.Name;
        if (t.Rank < 3 || item.Def.Slot != ItemSlot.Weapon || item.Name != "" || !Rng.Chance(0.05)) return;
        t.Masterpieces++;
        item.Quality = 1.9;
        item.Name = WeaponName("Nameless");
        NamedItems++;
        item.Log(TickCount, $"The masterpiece of {c.FullName}");
        Record(News("masterpiece", 5), $"{c.FullName}, {(c.Person != null ? $"{RankOf(c)}" : A(RankOf(c)))}, has put down the hammer and has not picked it up again for three days. The piece is called {item.Name}. {(c.Person != null ? "They say" : "It says")} that this one was already in the metal", c);
    }

    // ---- Down there ----

    private Creature[] CompanyOf(Creature c) => c.Person != null
        ? c.Person.Party is { } party ? party.Members.Where(m => m.Alive && m.Floor == c.Floor && Dist(m, c) <= 9).ToArray() : [c]
        : Creatures.Where(o => o.Alive && o.Species.LineageIndex == c.Species.LineageIndex && o.Colony == null && Dist(o, c) <= 7).Take(12).ToArray();

    private static bool Edible(Corpse k) => k.Energy > 12 && !k.Body.Species.Undead && k.Body.Species.Lineage is not ("people" or "construct" or "gargoyle" or "thing" or "slime" or "spirit" or "elemental" or "shadow");

    /// <summary>A pot, a file, a mortar: with three stones and a little time much can be done far away from any town. True if it has done something.</summary>
    private bool WorkInTheField(Creature c)
    {
        if (c.Trade is not { } t || TickCount < c.NextCraft) return false;
        c.NextCraft = TickCount + Def.TicksPerDay / 4;
        var company = CompanyOf(c);
        if (t.Def.Id == "cook" && company.Count(m => m.Energy < m.MaxEnergy * 0.72) is > 0 and var hungry
            && _corpsesByFloor[FloorOf(c.Y)].Where(k => Edible(k) && Dist(k.X, k.Y, c.X, c.Y) <= 5).MaxBy(k => k.Energy) is { } game)
        {
            double share = Math.Min(game.Energy, 14 * hungry + 10) * (0.9 + 0.05 * t.Level) / hungry;
            game.Energy = Math.Max(0, game.Energy - 14 * hungry - 10);
            foreach (var m in company) if (m.Energy < m.MaxEnergy * 0.72) { Eat(m, share); m.Hp = Math.Min(m.MaxHp, m.Hp + m.MaxHp * 0.01 * t.Level); }
            Practise(c, 1.5 + 0.4 * hungry);
            CampMeals++;
            if (hungry >= 3) Record(News("camp meal", 2, Importance.Normal, Importance.Minor), $"{c.FullName} has cooked for {Number(hungry)} on {FloorText(FloorOf(c.Y))}: {game.Body.Species.Name.ToLowerInvariant()}, with everything. For an hour nobody {(c.Person != null ? "spoke about going home" : "growled at anybody")}", c);
            Show("heal", c.X, c.Y);
            return true;
        }
        if (t.Def.Id == "smith" && (c.Bag.ContainsKey("iron_ore") ? "iron_ore" : c.Bag.ContainsKey("bone") ? "bone" : null) is { } metal)
        {
            double upTo = 0.55 + 0.02 * t.Level;
            foreach (var m in company)
                if (m.Items.Find(i => i.Condition < 0.45) is { } worn)
                {
                    Repair(worn, upTo, c.FullName);
                    m.SkillsChanged();
                    if (--c.Bag[metal] <= 0) c.Bag.Remove(metal);
                    Practise(c, 1.5);
                    if (m != c) m.Log(TickCount, $"{c.Name} has mended the {worn.Def.Name.ToLowerInvariant()} beside the fire");
                    return true;
                }
            foreach (var m in company)
                foreach (var item in m.Items)
                    foreach (string slot in new[] { "core", "grip" })
                        if (BetterPart(item, slot, c.Bag, t.Level, m) is { } part)
                        {
                            Fit(item, part, c.Bag, c.FullName);
                            Practise(c, 2);
                            Renew(m);
                            m.Log(TickCount, slot == "core" ? $"{(m == c ? "Has given" : $"{c.Name} has given")} the {item.Def.Name.ToLowerInvariant()} a heart. It is {part.Name.ToLowerInvariant()} now" : $"{(m == c ? "Has wound" : $"{c.Name} has wound")} {part.Name} around the {item.Def.Name.ToLowerInvariant()}");
                            return true;
                        }
            if (c.Person == null && ArmKin(c, company)) return true;
        }
        if (BestToMake(c, c.Bag, d => company.Sum(m => m.Pack.Count(p => p.Def == d))) is not { } best) return false;
        // Whoever has the least gets it.
        var to = company.Where(m => m.Pack.Count < PackSize && !m.Pack.Exists(p => p.Def.Use == best.Use) && (m.Person != null || m.Species.UsesItems) && m.Adult).MinBy(m => m.Pack.Count + (m == c ? 0.5 : 0));
        if (to == null) return false;
        to.Pack.Add(MakeProvision(c, best, c.Bag));
        if (to != c) to.Log(TickCount, $"Got {A(best.Name)} from {c.Name}");
        return true;
    }
    public int CampMeals { get; private set; }

    /// <summary>The smith of a tribe has enough for itself, and looks around.</summary>
    private bool ArmKin(Creature c, Creature[] company)
    {
        foreach (var o in company)
        {
            if (o == c || !o.Adult || !o.Species.UsesItems) continue;
            var def = Content.Items.Where(d => d.CraftedWith != "" && d.CraftLevel <= c.Trade!.Level && CanMake(c.Bag, d) && Wants(o, new Item { Def = d }) && d.Value * 0.9 > (o.Equipped(d.Slot)?.Worth ?? 0) * 1.2).MaxBy(d => d.Value);
            if (def == null) continue;
            var item = Craft(c.Bag, def, c.Trade!.Level, c.FullName);
            Sign(c, item);
            Practise(c, 2 + def.CraftLevel * 0.4);
            c.Deeds[(int)Deed.ItemsCrafted]++;
            if (o.Equipped(def.Slot) is { } old) { o.Items.Remove(old); Drop(old, o.X, o.Y); }
            Equip(o, item, "Given");
            KinArmed++;
            Record(News("armed", 3, Importance.Normal, Importance.Minor), $"{c.FullName}, {A(RankOf(c))}, has looked at {o.FullName} for a while, and has made {A(def.Name)}. Now one of them has to learn to be careful with it", o);
            return true;
        }
        return false;
    }
    public int KinArmed { get; private set; }

    /// <summary>Monsters come to a trade by doing. Five pieces, and somebody in the tribe begins to bring the broken things.</summary>
    private void ConsiderTrade(Creature c)
    {
        if (c.Trade != null || Content.Trades.Count == 0 || c.Person != null || c.Species.Undead || c.Mind < 13 || c.Deeds[(int)Deed.ItemsCrafted] < 5 || !Rng.Chance(0.12)) return;
        TradeDef? chosen = null;
        double total = 0;
        foreach (var d in Content.Trades)
        {
            double weight = d.Skill != "" ? c.Find(d.Skill) != null ? 2.5 : 0.5 : d.Id == "runemaker" ? c.Magic > c.Strength ? 2 : 0.4 : d.Id == "alchemist" ? 0.8 + 3 * c.Mod(Stat.PoisonResistance) : 1.2;
            total += weight;
            if (Rng.Chance(weight / total)) chosen = d;
        }
        if (chosen == null || !TakeUpTrade(c, chosen.Id)) return;
        MakeNotable(c, $"has become {A(RankOf(c))}", quiet: true);
        Record(News($"wild {chosen.Id}", 2), $"{c.FullName}, {A(c.Kind.ToLowerInvariant())}, is {A(RankOf(c))} now. {chosen.Id switch
        {
            "smith" => Pun(["The others have begun to bring it the broken things, and to pretend that they were already like that", "It has found a flat stone, and will not let anybody sit on it", "The noise begins before anybody is awake. Nobody has dared to say something"]),
            "alchemist" => Pun(["It has three pots. Nobody else touches the third one", "It has tasted everything on this floor once, and remembers most of it", "Something is boiling in its corner. It was asked what it is, and has thought about the question for a long time"]),
            "runemaker" => Pun(["It scratches the same sign into everything, and since then fewer things get lost", "It has written something on the wall, and the wall has stopped dripping", "It draws with one claw in the dust, very slowly, and everybody walks around it"]),
            _ => Pun(["It has found out that things taste better if one waits. The others are still finding out about waiting", "It has a pot now, and the pot has friends", "It stirs, and hums, and hits everybody who comes too close with the spoon"]),
        }}", c);
    }

    // ---- Using things up ----

    private void TonicsFade(Creature c)
    {
        if (c.Tonics.RemoveAll(t => t.Until <= TickCount) > 0) Renew(c);
    }

    /// <summary>Looks into the bag, if there is a reason to.</summary>
    private void ReachIntoPack(Creature c, Creature? foe)
    {
        if (InTown(c) || c.EvolvingTo != null || TickCount < c.NextSip) return;
        Provision? chosen = null;
        double best = 0;
        bool fights = foe != null && c.Goal is Goal.Fight or Goal.Hunt && Dist(c, foe!) <= 6;
        foreach (var p in c.Pack)
        {
            double need = p.Def.Use switch
            {
                ProvisionUse.Hurt => c.Hp < c.MaxHp * 0.4 ? 5 + Math.Min(p.Def.Heal, 1 - c.Hp / c.MaxHp) : 0,
                ProvisionUse.Lost => c.Person != null && c.Hp < c.MaxHp * 0.22 && TickCount - c.LastHurt < 60 ? 6.5 : 0,
                ProvisionUse.Poisoned => c.Poison > Math.Max(2, c.Hp * 0.25) ? 5.5 : 0,
                ProvisionUse.Drained => c.Mp < c.MaxMp * 0.2 && fights && (c.KnowsMagic || c.KnowsHealing || c.Mp > 0 && c.Magic > 10) ? 3 : 0,
                ProvisionUse.Hungry => c.Energy < c.MaxEnergy * 0.45 ? 4 : 0,
                ProvisionUse.Fight => fights && foe!.Threat > c.Threat * 0.7 && !c.Tonics.Exists(t => t.Def == p.Def) && !(p.Def.Ward > 0 && c.Ward > 0) ? 2 : 0,
                ProvisionUse.Deep => c.Person != null && FloorNumber(FloorOf(c.Y)) >= 3 && !c.Tonics.Exists(t => t.Def == p.Def) ? 1 : 0,
                _ => c.Equipped(ItemSlot.Weapon) is { Condition: < 0.25 } ? 1.5 : 0,
            };
            if (need > best) (chosen, best) = (p, need);
        }
        if (chosen != null) TakeProvision(c, chosen);
    }

    private void TakeProvision(Creature c, Provision p)
    {
        c.Pack.Remove(p);
        c.NextSip = TickCount + 25;
        ProvisionsUsed++;
        var d = p.Def;
        bool close = c.Hp < c.MaxHp * 0.25;
        c.Hp = Math.Min(c.MaxHp, c.Hp + c.MaxHp * d.Heal * p.Quality);
        c.Mp = Math.Min(c.MaxMp, c.Mp + c.MaxMp * d.Mana * p.Quality);
        c.Energy = Math.Min(c.MaxEnergy, c.Energy + c.MaxEnergy * d.Food * p.Quality);
        if (d.Cures) c.Poison = 0;
        if (d.Ward > 0) (c.Ward, c.WardUntil) = (Math.Max(c.Ward, c.MaxHp * d.Ward * p.Quality), TickCount + Def.TicksPerDay / 4);
        if (d.Mends > 0 && c.Equipped(ItemSlot.Weapon) is { } blade) { Repair(blade, Math.Min(1, blade.Condition + d.Mends * p.Quality), p.Maker != "" ? p.Maker : c.Name); c.SkillsChanged(); }
        if (d.Effects.Count > 0 && d.Days > 0)
        {
            c.Tonics.RemoveAll(t => t.Def == d);
            c.Tonics.Add(new Tonic { Def = d, Quality = p.Quality, Until = TickCount + (long)(d.Days * Def.TicksPerDay) });
            Renew(c);
        }
        if (d.Kind == "potion") Show("heal", c.X, c.Y);
        if (d.BringsHome && HasTown && StairTiles.Find(t => t / W < FloorHeight) is var gate && gate > 0)
        {
            int from = FloorNumber(FloorOf(c.Y));
            LivesByProvisions++;
            StepThrough(c, gate);
            (c.Target, c.LastAttacker) = (null, null);
            SetGoal(c, Goal.Idle);
            Record(News("word home", 3), $"{c.FullName} has read a word from a slip of paper on floor {from}, and stood on the square of {Town?.Name} in the middle of the sentence{(p.Maker != "" ? $". It was {p.Maker} who had written it" : "")}", c);
            if (c.Person?.Party is { } party) ArriveHome(c, party);
            return;
        }
        if (!close || d.Heal <= 0 && d.Ward <= 0) return;
        LivesByProvisions++;
        c.Log(TickCount, $"{(d.Kind == "potion" ? "Drank" : "Used")} {A(d.Name)} at the very last moment{(p.Maker != "" && p.MakerId != c.Id ? c.Person != null ? $". Owes {p.Maker} a beer" : $". It was from {p.Maker}" : "")}");
        if (p.MakerId == c.Id || Creatures.Find(o => o.Id == p.MakerId) is not { Alive: true, Trade: { } trade } maker) return;
        trade.Saved++;
        Remember(c, maker, 0.25, Cause.Healed);
        if (trade.Saved is 5 or 20) Record(News("saved by hands", 4), $"{Number(trade.Saved).Capital()} are alive because of something that {maker.FullName} has made. {(maker.Person != null ? "They have" : "It has")} been told, and {(maker.Person != null ? "have" : "has")} asked whether the bottles could come back", maker);
    }

    // ---- Trade with trades ----

    /// <summary>What somebody would like to take along and can pay for. Healing first, then food, then the rest.</summary>
    private Provision? WantedProvision(Creature c)
    {
        var p = c.Person!;
        if (Town!.Provisions.Count == 0 || p.Gold < 12 || c.Pack.Count >= 3) return null;
        Provision? best = null;
        double most = 0;
        foreach (var o in Town.Provisions)
        {
            double price = PriceOf(o);
            if (price > p.Gold * 0.45) continue;
            bool has = false;
            foreach (var mine in c.Pack) has |= mine.Def.Use == o.Def.Use;
            if (has) continue;
            double wish = (o.Def.Use switch { ProvisionUse.Hurt => 5, ProvisionUse.Hungry => 3.5, ProvisionUse.Lost => 4, ProvisionUse.Fight => 2 + 0.3 * p.Rank, ProvisionUse.Drained => c.KnowsMagic || c.KnowsHealing ? 2.5 : 0, ProvisionUse.Poisoned => 1.5, ProvisionUse.Deep => p.Rank >= 2 ? 1.5 : 0, _ => 0.8 })
                * (1 + 0.02 * o.Def.Value) * o.Quality;
            if (wish > most) (best, most) = (o, wish);
        }
        return best;
    }

    private void BuyProvision(Creature c, Provision p)
    {
        double price = PriceOf(p);
        c.Person!.Gold -= price;
        Town!.Gold += price;
        Town.Provisions.Remove(p);
        c.Pack.Add(p);
        if (Creatures.Find(o => o.Id == p.MakerId) is { Person: { Job: "" } maker }) maker.Gold += price * 0.2; // the merchant is honest about it
    }

    /// <summary>Before they leave, the bags are laid open and everybody gets something.</summary>
    private void ShareOut(Party party)
    {
        foreach (var from in party.Members)
            while (from.Pack.Count > 1 && party.Members.Where(m => m != from && !m.Pack.Exists(p => p.Def.Use == ProvisionUse.Hurt) && m.Pack.Count < from.Pack.Count).MinBy(m => m.Pack.Count) is { } to
                && from.Pack.FindAll(p => p.Def.Use == ProvisionUse.Hurt) is { Count: > 1 } bottles)
            {
                from.Pack.Remove(bottles[0]);
                to.Pack.Add(bottles[0]);
                to.Log(TickCount, $"{from.Name} has given {(to.Person != null ? "them" : "it")} {A(bottles[0].Def.Name)} for the way");
            }
    }
}
