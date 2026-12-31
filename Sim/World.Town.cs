namespace IsekaiSim;

/// <summary>The town above the dungeon: how it is built, how it trades, and who comes and goes.</summary>
public sealed partial class World
{
    public Town? Town { get; private set; }
    /// <summary>Mana that living adventurers have brought the dungeon so far.</summary>
    public double ManaFromVisitors { get; private set; }
    public bool HasTown => Floors.Count > 0 && Floors[0].Def.Town;
    /// <summary>What stands on a tile, only used by the town. See Ground.</summary>
    public int[] Surface { get; private set; } = [];
    public static class Ground { public const int Cave = 0, Grass = 1, Path = 2, Wood = 3, Field = 4, Water = 5, Cobble = 6, Bridge = 7, Sand = 8, Garden = 9, Tree = 10, House = 11, Palisade = 12, CityWall = 13, Fence = 14, Thing = 15; }

    /// <summary>"floor 2", or "the town" for the surface.</summary>
    public string FloorText(int z) => HasTown && z == 0 ? "the town" : $"floor {FloorNumber(z)}";
    /// <summary>Counted from the first floor of the dungeon. 0 is the town.</summary>
    public int FloorNumber(int z) => HasTown ? z : z + 1;
    private int FirstDungeonFloor => HasTown ? 1 : 0;
    private int RandomDungeonFloor() => FirstDungeonFloor + Rng.Next(Floors.Count - FirstDungeonFloor);
    private bool InTown(Creature c) => HasTown && c.Y < FloorHeight;

    public static string RankName(int rank) => rank switch { 0 => "F", 1 => "E", 2 => "D", 3 => "C", 4 => "B", 5 => "A", _ => "S" };

    // ---- Building ----

    /// <summary>An empty piece of land with a name. LayOutTown fills it as soon as the floor below is known.</summary>
    private bool[] BuildTown(int size)
    {
        var rock = new bool[size];
        for (int i = 0; i < size; i++)
        {
            rock[i] = IsEdge(i % W, i / W);
            Surface[i] = rock[i] ? Ground.Tree : Ground.Grass;
        }
        Town = new Town { Name = Content.Names.TryGetValue("town", out var names) ? Rng.Pick(names.Start) + Rng.Pick(names.End) : "Lasthope" };
        return rock;
    }

    private void SettleTown()
    {
        if (Town == null) return;
        foreach (var (kind, job) in new[] { ("guild", "guildmaster"), ("inn", "innkeeper"), ("smithy", "smith"), ("market", "merchant"), ("temple", "priest"), ("enchanter", "enchanter") })
        {
            if (Town.Buildings.Find(b => b.Kind == kind) is not { } b) continue;
            Appoint(job, b);
        }
        SettleFolk(Town);
        for (int i = 0; i < Def.StartAdventurers; i++) Arrive(first: true);
        foreach (var id in new[] { "iron_dagger", "leather_vest", "oak_staff", "short_bow", "cloth_robe" }) Import(id);
    }

    private void Appoint(string job, Building b)
    {
        if ((TickCount > 0 ? LocalCraftsman(Town!, job) : null) is not { } c && (c = NewPerson(b.X + b.W / 2, b.Y + 2)) == null) return;
        c.Person!.Job = job;
        (c.Person.PostX, c.Person.PostY, c.Person.Home) = (b.X + b.W / 2, b.Y + 2, b);
        if (TickCount > 0 && c.Person.Family == "") c.Name += " " + (c.Person.Family = FamilyName());
        c.Level = 8;
        c.Refresh();
        c.Hp = c.MaxHp;
        c.Log(TickCount, $"Works as {A(job)} in {Town!.Name}");
    }

    private Creature? NewPerson(int x, int y)
    {
        var races = Content.Species.Where(s => s.Lineage == "people" && s.Tier == 0).ToList();
        if (races.Count == 0) return null;
        SpeciesDef race = races[0];
        double total = 0;
        foreach (var r in races) { total += Math.Max(0.01, r.ArrivalWeight); if (Rng.Chance(Math.Max(0.01, r.ArrivalWeight) / total)) race = r; }
        var c = Spawn(race, y * W + x, special: false);
        c.LifeLog.Clear();
        c.BirthTick = TickCount - (long)(race.MaturityDays * Rng.Range(1.05, 2) * Def.TicksPerDay);
        c.Person = new PersonInfo();
        c.HomeFloor = 0;
        UpdateAge(c);
        // Some carry the blood of a house everyone has heard of.
        if (c.Blood == null && Rng.Chance(0.05))
        {
            var houses = Content.Bloodlines.Where(b => Content.Matches(race, b.OnlyFor) && b.OnlyFor.Count > 0).ToList();
            if (houses.Count > 0)
            {
                var def = Rng.Pick(houses);
                var line = Bloodlines.Find(l => l.Name == def.Name);
                if (line == null) Bloodlines.Add(line = new Bloodline { Name = def.Name, Description = def.Description, Stages = def.Stages });
                line.Ended = false;
                (c.Blood, c.BloodStrength) = (line, Rng.Range(0.4, 1));
            }
        }
        return c;
    }

    private static readonly string[] Motives = ["gold", "fame", "curiosity", "revenge", "family debts", "a promise", "want of a better idea"];

    /// <summary>Turns a newcomer into somebody who has already made a name elsewhere.</summary>
    private void MakeVeteran(Creature c, int tier)
    {
        var p = c.Person!;
        while (p.Class is { } k && k.Tier < tier && k.Options.Where(o => o.Attuned == "" && o.Rarity <= Rarity.Epic).ToList() is { Count: > 0 } options)
        {
            var next = Rng.Pick(options);
            if (next.Tier > tier) break;
            c.Level = k.LevelCap;
            Advance(c, next);
        }
        p.Spares.Clear();
        c.Level = Rng.Between(c.LevelCap / 3, c.LevelCap * 2 / 3);
        p.Rank = Math.Clamp(tier + Rng.Between(0, 1), 1, 5);
        p.Fame = 12 * Math.Pow(2.1, p.Rank - 1);
        p.Gold = 60 * tier * tier + Rng.Between(0, 80);
        p.Famous = true;
        // Good gear, as far as their class can use it.
        c.Items.Clear();
        foreach (var slot in Enum.GetValues<ItemSlot>())
        {
            var choices = Content.Items.Where(i => i.Slot == slot && Suits(c, i) && (int)i.Rarity <= tier && (int)i.Rarity >= tier - 2 && i.Rarity < Rarity.Unique && (slot != ItemSlot.Weapon || i.Kind != "")).ToList();
            if (choices.Count == 0) continue;
            var item = MakeItem(Rng.Pick(choices), $"Carried by {c.FullName} from far away");
            if (Rng.Chance(0.2 * tier)) Enchant(item, 0.3 + 0.12 * tier, "a distant enchanter");
            c.Items.Add(item);
        }
        Renew(c);
        (c.Hp, c.Mp) = (c.MaxHp, c.MaxMp);
        MakeNotable(c, "arrived one day later than the stories about them");
    }

    /// <summary>A dungeon that kills many becomes famous, and fame brings those who want to be the one to end it.</summary>
    private void RenownDay(Town t)
    {
        t.Renown *= 0.985;
        // Terrible monsters are talked about, once somebody has lived to tell.
        foreach (var c in Creatures)
            if (c.Person == null && c.Rung >= 4 && t.Known.ContainsKey(c.Species.Lineage) && FloorNumber(FloorOf(c.Y)) <= t.DeepestKnown) t.Renown += 0.06 * c.Rung;
        if (t.RenownLevel > t.RenownSeen)
        {
            string how = t.RenownLevel switch { 1 => "People in the whole region speak of", 2 => "The royal court has heard of", 3 => "Across the continent, parents frighten children with", _ => "The whole world knows" };
            Record(t.RenownLevel >= 2 ? Importance.Historic : Importance.Major, $"{how} the dungeon of {t.Name}. {t.Fallen} adventurers have died there");
        }
        t.RenownSeen = t.RenownLevel;
        if (t.RenownLevel < 1 || TickCount < t.NextHeroes || !Rng.Chance(0.05 * t.RenownLevel)) return;
        // A whole party of the famous arrives together.
        t.NextHeroes = TickCount + (long)(Math.Max(20, 52 - 8 * t.RenownLevel) * Def.TicksPerDay);
        int size = Rng.Between(3, 5), tier = Math.Clamp(1 + t.RenownLevel - (Rng.Chance(0.3) ? 1 : 0), 2, 4);
        var names = new List<string>();
        for (int i = 0; i < size; i++)
            if (Arrive(first: true, tier: tier, role: i == 0 ? "front" : i == 1 ? "healer" : i == 2 ? "back" : "") is { } hero) names.Add(hero.Name);
        string from = Rng.Pick(new[] { "the capital", "the northern wastes", "an order of knights", "the academy of the eastern isles", "a dungeon that no longer exists", "across the sea", "the court of the elven queen", "the deep halls of the dwarves" });
        if (names.Count > 0) Record(Importance.Major, $"Drawn by the name of the dungeon, {And(names)} {(names.Count == 1 ? "has" : "have")} come to {t.Name} from {from}. {(names.Count == 1 ? "They have" : "All of them have")} been to other dungeons, and have come back from them");
    }

    private Creature? Arrive(bool first = false, int tier = 1, string role = "")
    {
        // Newcomers come out of the forest on the road. The very first ones already live here.
        int tile = 0;
        if (!first && Town!.Plan is { } plan) tile = plan.EntryY * W + plan.EntryX; else
        for (int i = 0; i < 300; i++) { tile = RandomOpen(0); if (Surface[tile] == Ground.Wood) continue; if (first || tile % W < 12 || tile % W > W - 13 || tile / W > FloorHeight - 12) break; }
        if (Surface[tile] == Ground.Wood || (first || tier > 1 ? null : LocalHero()) is not { } c && (c = NewPerson(tile % W, tile / W)) == null) return null;
        var p = c.Person!;
        double total = 0;
        foreach (var k in Content.Classes) { if (k.Weight <= 0 || role != "" && k.Role != role) continue; total += k.Weight; if (Rng.Chance(k.Weight / total)) p.Class = k; }
        if (p.Class != null) c.LevelCap = p.Class.LevelCap;
        c.Level = Rng.Between(2, 5) + (Rng.Chance(0.12 * Town!.Prosperity) ? Rng.Between(3, 8) : 0);
        if (p.Family != "" && Practised(c)) c.Level = Math.Max(c.Level, 7 + c.Id % 3);
        p.Rank = c.Level >= 9 ? 2 : c.Level >= 5 ? 1 : 0;
        p.Gold = Rng.Between(10, 40) + c.Level * 5;
        p.Motive = Rng.Pick(Motives);
        foreach (var id in p.Class?.Skills ?? []) if (Content.Skills.Find(s => s.Id == id) is { } def) Give(c, def, SkillSource.Taught, 1 + c.Level / 4);
        foreach (var id in p.Class?.StartItems ?? [])
            if (Content.Items.Find(i => i.Id == id) is { } def) { var item = MakeItem(def, $"Brought to {Town!.Name} by {c.FullName}"); item.Condition = Rng.Range(0.6, 1); c.Items.Add(item); }
        c.SkillsChanged();
        c.Hp = c.MaxHp;
        c.Mp = c.MaxMp;
        if (tier > 1) MakeVeteran(c, tier);
        c.Log(TickCount, $"Came to {Town!.Name} for {p.Motive}");
        Town.Arrived++;
        if (!first && c.Person!.Family == "") Record(c.Level >= 7 ? Importance.Normal : Importance.Minor, $"{c.FullName}, {A(Describe(c))}, has come to {Town.Name}", c);
        return c;
    }

    /// <summary>"dwarf warrior of rank E".</summary>
    public static string Describe(Creature c) => c.Person == null ? c.Kind.ToLowerInvariant()
        : c.Person is { Job: "", Class.Tier: >= 4 } great ? $"{(c.Mask ?? c.Species).Name.ToLowerInvariant()} of rank {great.RankName}, called {great.Class.Name}"
        : $"{(c.Mask ?? c.Species).Name.ToLowerInvariant()} {(c.Person.Job != "" ? c.Person.Job : $"{c.Person.Class?.Name.ToLowerInvariant() ?? "adventurer"} of rank {c.Person.RankName}")}";

    private void Import(string id)
    {
        if (Content.Items.Find(i => i.Id == id) is { } def) Town!.Shop.Add(MakeItem(def, $"Bought by the merchant of {Town.Name}"));
    }

    // ---- Every day ----

    private bool IsAdventurer(Creature c) => c.Person is { Job: "" };

    private void TownDay()
    {
        if (Town is not { } t) return;
        var adventurers = Creatures.Where(IsAdventurer).ToList();
        t.Days.Add([adventurers.Count, (int)t.TradedToday]);
        t.Prosperity = Math.Clamp(t.Prosperity * 0.93 + 0.07 * (t.TradedToday / Math.Max(40.0, adventurers.Count * 5)), 0.1, 3);
        t.TradedToday = 0;

        // Prices recover. What nobody brings any more becomes precious.
        foreach (var m in Content.Materials) t.Glut[m.Id] = Math.Max(-0.8, t.Glut.GetValueOrDefault(m.Id) * 0.88 - 0.02);
        // What the town does not need is sold to other towns.
        foreach (var id in t.Stock.Keys.ToList()) if (t.Stock[id] > 40) { t.Gold += 0.2; t.Stock[id] -= Math.Max(1, (t.Stock[id] - 40) / 3); }

        foreach (int z in t.Danger.Keys.ToList()) t.Danger[z] *= 0.87;
        SmithDay(t);
        TradesDay(t);
        HallsDay(t);
        RivalsDay(t);
        VigilDay(t);
        CityDay(t);
        QuestDay(t);
        ProtectionDay(t);
        ClosureDay(t);

        RenownDay(t);
        // Profit brings many, danger brings the strong.
        int room = 12 + (int)(14 * t.Prosperity) + 5 * t.RenownLevel + 3 * Math.Max(0, t.Level - 3);
        // Where there is little to hunt, few people make a living.
        if (Settled.Count > 0) room = Math.Min(room, 8 + Creatures.Count(c => c.Person == null) / 14);
        // An empty table at the inn is talked about, and somebody comes to sit there.
        double empty = adventurers.Count < Math.Min(room, 12) ? 0.25 : 0;
        for (int i = 0; i <= t.RenownLevel / 2 && adventurers.Count + i < room; i++)
            if (Rng.Chance(Math.Min(0.4, (0.11 + empty + 0.17 * t.Prosperity + 0.06 * t.RenownLevel) * LawFactor("arrivals")))) Arrive(tier: Rng.Chance(0.15 * t.RenownLevel) ? 1 + Rng.Between(1, Math.Min(3, t.RenownLevel)) : 1);
        foreach (var c in adventurers)
        {
            var p = c.Person!;
            if (p.Party != null || !InTown(c)) continue;
            if (p.Gold > 2500 && Rng.Chance(0.05)) Leave(c, $"has made a fortune and retires with {p.Gold:0} gold", retired: true);
            else if (p.Spouse != null || StaysFor(c)) continue; // has a reason to stay
            else if (p.Famous && t.RenownLevel == 0 && Rng.Chance(0.04)) Leave(c, "has seen enough here and moves on to greater dangers");
            else if (p.BadTrips >= 3 && Rng.Chance(0.25)) Leave(c, "finds no profit here any more and leaves for another dungeon");
        }
        if (t.Plan != null) RetireOfficials(t);
        foreach (var (job, kind) in new[] { ("guildmaster", "guild"), ("innkeeper", "inn"), ("smith", "smithy"), ("merchant", "market"), ("priest", "temple"), ("enchanter", "enchanter") })
            if (!Creatures.Exists(c => c.Person?.Job == job) && t.Buildings.Find(b => b.Kind == kind) is { } b) Appoint(job, b);
        TownGrowth(t);
    }

    private void Leave(Creature c, string text, bool retired = false)
    {
        if (retired) Town!.Retired++; else Town!.Left++;
        Record(retired ? Importance.Major : Importance.Minor, $"{c.FullName}, {Describe(c)}, {text}", c);
        if (retired && Rng.Chance(0.6) && SettleDown(c)) { Record(Importance.Normal, $"{c.FullName} stays in {Town!.Name} and looks for a house", c); return; }
        ForgetUnique(c);
        foreach (var i in c.Items) if (i.Name != "") Town.Shop.Add(i); // famous things stay in town
        c.Items.Clear();
        LetGo(c);
        (c.DeathTick, c.Departed) = (TickCount, true); // gone from this world, but not dead: no corpse and no mourning
    }

    private void SmithDay(Town t)
    {
        var smith = Creatures.Find(c => c.Person?.Job == "smith");
        if (smith != null && t.Shop.Count < 24)
        {
            // Makes what is worth most, but not the same thing again and again.
            ItemDef? best = null;
            double bestScore = 0;
            foreach (var def in Content.Items)
            {
                if (def.Recipe.Count == 0 || !def.SmithMakes || def.CraftLevel > t.SmithLevel || !CanMake(t.Stock, def)) continue;
                double score = def.Value / (1 + 2.0 * t.Shop.Count(i => i.Def == def)) * Rng.Range(0.6, 1.4);
                if (score > bestScore) (best, bestScore) = (def, score);
            }
            if (best != null)
            {
                var item = Craft(t.Stock, best, t.SmithLevel, smith.FullName);
                if (Rng.Chance(new[] { 0.02, 0.05, 0.12, 0.25, 0.6 }[t.SmithTier - 1])) Enchant(item, 0.3 + 0.08 * t.SmithTier, smith.FullName);
                Sign(smith, item);
                t.Shop.Add(item);
                t.SmithXp += 2;
                if (smith.Trade != null) Practise(smith, 2);
                if (t.SmithTier > t.SmithTierSeen)
                {
                    t.SmithTierSeen = t.SmithTier;
                    if (smith.Trade == null) Record(t.SmithTier >= 3 ? Importance.Major : Importance.Normal, $"{smith.FullName}, smith of {t.Name}, is now {A(t.SmithTitle)}", smith);
                }
                smith.Deeds[(int)Deed.ItemsCrafted]++;
            }
        }
        foreach (var id in new[] { "iron_dagger", "iron_sword", "leather_vest", "chain_shirt", "oak_staff", "short_bow", "cloth_robe" })
            if (!t.Shop.Exists(i => i.Def.Id == id) && Rng.Chance(0.4)) Import(id);
        while (t.Shop.Count > 30) t.Shop.Remove(t.Shop.Where(i => i.Name == "").MinBy(i => i.Worth) ?? t.Shop[0]);
    }

    // ---- The guild ----

    private void QuestDay(Town t)
    {
        t.Quests.RemoveAll(q => q.Kind == QuestKind.Conquest ? q.TakenBy == null && (Core == null || q.Expires < TickCount) : q.TakenBy == null && (q.Expires < TickCount || q.Kind != QuestKind.Recover && q.Wanted is { Alive: false }));
        foreach (var k in t.Known.Keys.ToList())
        {
            // A monster that has killed guild members is worth a bounty. Only known ones, of course.
            var wanted = Creatures.Where(c => c.Alive && c.Person == null && c.Species.Lineage == k && c.VictimsOfGuild > 0 && !Has(c, SkillRule.SideCharacter) && !t.Quests.Exists(q => q.Wanted == c)).MaxBy(c => c.VictimsOfGuild);
            if (wanted == null || t.Quests.Count(q => q.Kind == QuestKind.Bounty) >= 4) continue;
            MakeNotable(wanted, "is feared by the guild");
            int floor = FloorNumber(FloorOf(wanted.Y));
            double reward = 40 + wanted.Level * 12 + wanted.VictimsOfGuild * 25;
            t.Quests.Add(new Quest { Kind = QuestKind.Bounty, Target = wanted.Species.Lineage, Wanted = wanted, Needed = 1, Floor = Math.Min(floor, t.DeepestKnown), Rank = Math.Min(5, wanted.Level / 4), Reward = reward, Expires = TickCount + 40L * Def.TicksPerDay,
                Text = $"Kill {wanted.FullName}, {A(wanted.Kind.ToLowerInvariant())} on floor {floor}" });
            Record(News("bounty", 12), $"The guild offers {reward:0} gold for the head of {wanted.FullName}, who has killed {(wanted.VictimsOfGuild == 1 ? "one" : $"{wanted.VictimsOfGuild}")} of its members", wanted);
        }
        if (t.Quests.Count >= 9) return;
        if (Rng.Chance(0.6) && t.Known.Count > 0)
        {
            var (id, know) = t.Known.ElementAt(Rng.Next(t.Known.Count));
            if (id != "people" && !t.Protected.ContainsKey(id) && Content.Lineages.Find(l => l.Id == id).Members is { } kin && kin.Sum(m => Population[m.Index]) >= 20)
            {
                int n = id is "rat" or "slime" ? Rng.Between(5, 10) : Rng.Between(2, 5);
                double worth = kin.Max(m => m.Tier == 0 ? m.Attributes.Strength : 0);
                t.Quests.Add(new Quest { Kind = QuestKind.Hunt, Target = id, Needed = n, Floor = WhereMost(o => o.Species.Lineage == id, Rng.Between(1, Math.Clamp(know.DeepestFloor, 1, t.DeepestKnown))), Rank = Math.Clamp((int)(worth / 5), kin.Exists(m => m.Colony != null) ? 2 : 0, 4), Reward = n * (2 + worth * 0.8), Expires = TickCount + 15L * Def.TicksPerDay, Text = $"Hunt {n} {id.Plural()}" });
            }
        }
        if (Rng.Chance(0.4) && Content.Materials.Count > 0)
        {
            var m = Rng.Pick(Content.Materials);
            int n = Math.Max(m.Value > 30 ? 1 : 2, (int)(28 / (m.Value + 4)));
            t.Quests.Add(new Quest { Kind = QuestKind.Gather, Target = m.Id, Needed = n, Floor = WhereMost(o => o.Species.Drops.ContainsKey(m.Id), Rng.Between(1, t.DeepestKnown)), Rank = m.Value > 20 ? 3 : m.Value > 7 ? 1 : 0, Reward = n * m.Value * 1.5, Expires = TickCount + 15L * Def.TicksPerDay, Text = $"Bring {n} {m.Name.ToLowerInvariant().Plural()}" });
        }
        // A town that suffers more from its dungeon than it earns sends its best to end it.
        if (Core != null && t.DeepestKnown >= FloorNumber(FloorOf(Core.Y)) && !t.Quests.Exists(q => q.Kind == QuestKind.Conquest) && (t.Prosperity < 0.6 || t.Danger.Values.Sum() > 12) && Rng.Chance(0.04))
        {
            int deep = FloorNumber(FloorOf(Core.Y));
            t.Quests.Add(new Quest { Kind = QuestKind.Conquest, Target = "core", Needed = 1, Floor = deep, Rank = 4, Reward = 3000, Wanted = Core.Guardian, Expires = TickCount + 80L * Def.TicksPerDay, Text = $"Destroy the dungeon core on floor {deep}" });
            Record(Importance.Major, $"The guild of {t.Name} calls for heroes: the dungeon core must fall");
        }
        int next = t.DeepestKnown + 1;
        if (next < Floors.Count && !t.Quests.Exists(q => q.Kind == QuestKind.Explore) && Rng.Chance(0.25))
            t.Quests.Add(new Quest { Kind = QuestKind.Explore, Target = $"{next}", Needed = 1, Floor = next, Rank = Math.Min(5, next), Reward = 80 * next, Expires = TickCount + 40L * Def.TicksPerDay, Text = $"Explore floor {next}" });
    }

    /// <summary>When a kind of prey becomes rare, a wise guild forbids hunting it for a while.</summary>
    private void ProtectionDay(Town t)
    {
        foreach (var id in t.Protected.Keys.ToList()) if (t.Protected[id] <= TickCount) t.Protected.Remove(id);
        if (History.Count < 30) return;
        foreach (var (id, members) in Content.Lineages)
        {
            if (!t.Known.ContainsKey(id) || t.Protected.ContainsKey(id) || members[0].Undead || id == "people") continue;
            double usual = History.Skip(History.Count - 30).Average(h => members.Sum(m => h[m.Index]));
            int now = members.Sum(m => Population[m.Index]);
            if (usual < 20 || now > usual * 0.35) continue;
            t.Protected[id] = TickCount + 12L * Def.TicksPerDay;
            t.Quests.RemoveAll(q => q.TakenBy == null && q.Kind == QuestKind.Hunt && q.Target == id);
            Record(News("hunting ban", 2), $"The guild has forbidden hunting {id.Plural()} for twelve days. Too few are left");
        }
    }

    private void Report(Town t, string lineage, int killed, int floor)
    {
        if (!t.Known.TryGetValue(lineage, out var k))
        {
            t.Known[lineage] = k = new Knowledge { FirstReport = TickCount };
            Record(Importance.Normal, $"Survivors have brought {Town!.Name} the first report about {lineage.Plural()}");
        }
        k.Killed += killed;
        k.DeepestFloor = Math.Max(k.DeepestFloor, floor);
    }

    // ---- Trade and services ----

    private void Earned(Creature c, double gold)
    {
        c.Person!.Gold += gold;
        c.Person.Earned += gold;
        Town!.Traded += gold;
        Town.TradedToday += gold;
    }

    private void SellAll(Creature c)
    {
        var (t, p) = (Town!, c.Person!);
        foreach (var (id, count) in c.Bag.OrderBy(b => b.Key, StringComparer.Ordinal).ToList())
        {
            var m = Content.Materials.Find(m => m.Id == id);
            if (m == null) continue;
            for (int i = 0; i < count; i++)
            {
                Earned(c, m.Value * t.PriceFactor(id));
                t.Glut[id] = t.Glut.GetValueOrDefault(id) + 0.012 * Math.Sqrt(Math.Max(1, m.Value));
            }
            t.Stock[id] = t.Stock.GetValueOrDefault(id) + count;
        }
        c.Bag.Clear();
        foreach (double core in p.Cores) { Earned(c, 6 + core * 5 * t.PriceFactor("mana_crystal")); t.Stock["mana_crystal"] = t.Stock.GetValueOrDefault("mana_crystal") + 1 + (int)(core / 6); }
        p.Cores.Clear();
        foreach (var item in p.Spares) { Earned(c, item.Worth * 0.5); item.Log(TickCount, $"Sold to the merchant by {c.FullName}"); t.Shop.Add(item); }
        p.Spares.Clear();
    }

    public static double RepairPrice(Item item) => (1 - item.Condition) * (3 + item.Def.Value * 0.35);
    /// <summary>"a Rusty Sword", but "The Tax Collector's Letter Opener" as it is.</summary>
    private static string ItemWords(Item i) => i.Name != "" ? i.Name : i.Def.Name.StartsWith("The ") || i.Def.Name.Contains("'s ") ? i.Def.Name : A(i.Def.Name.ToLowerInvariant());

    /// <summary>The guild asks those who have been there. It sends nobody to a floor where there is nothing of the kind.</summary>
    private int WhereMost(Func<Creature, bool> kind, int otherwise)
    {
        var count = new double[Math.Min(Floors.Count, Town!.DeepestKnown + 1)];
        foreach (var c in Creatures) if (c.Alive && c.Person == null && FloorNumber(FloorOf(c.Y)) is >= 1 and var z && z < count.Length && kind(c)) count[z]++;
        double most = count.Max();
        // Not always the fullest one: any floor with a good number will do.
        var good = Enumerable.Range(0, count.Length).Where(z => count[z] >= 3 && count[z] >= most * 0.4).ToList();
        return good.Count == 0 ? otherwise : Rng.Pick(good);
    }

    public static double ShopPrice(Item item) => item.Worth * 1.5;
    private double EnchantPrice(Item item) => 60 + item.Def.Value;

    private bool NeedsRepair(Creature c) => c.Items.Exists(i => i.Condition < 0.7 && RepairPrice(i) <= c.Person!.Gold);

    private void VisitSmith(Creature c)
    {
        var smith = Creatures.Find(o => o.Person?.Job == "smith");
        if (smith == null) return;
        foreach (var i in c.Items.OrderBy(i => i.Condition).ToList())
        {
            double price = RepairPrice(i);
            if (i.Condition >= 0.9 || price > c.Person!.Gold) continue;
            c.Person.Gold -= price;
            Town!.Gold += price;
            Repair(i, 1, smith.FullName);
            Town.SmithXp += 0.5;
        }
        c.SkillsChanged();
    }

    private Item? BestOffer(Creature c)
    {
        Item? best = null;
        foreach (var i in Town!.Shop)
        {
            if (!Wants(c, i) || ShopPrice(i) > c.Person!.Gold * 0.85 || i.Worth < (c.Equipped(i.Def.Slot)?.Worth ?? 0) * 1.25) continue;
            if (best == null || i.Worth > best.Worth) best = i;
        }
        return best;
    }

    private void Buy(Creature c, Item item)
    {
        double price = ShopPrice(item);
        c.Person!.Gold -= price;
        Town!.Gold += price;
        Town.Shop.Remove(item);
        var old = c.Equipped(item.Def.Slot);
        if (old != null) { c.Items.Remove(old); c.Person.Gold += old.Worth * 0.5; Town.Shop.Add(old); }
        Equip(c, item, "Bought");
    }

    private Item? EnchantChoice(Creature c) => c.Items.Where(i => i.Enchantments.Count == 0 && i.Def.Rarity >= Rarity.Uncommon && EnchantPrice(i) < c.Person!.Gold * 0.6).MaxBy(i => i.Worth);
}
