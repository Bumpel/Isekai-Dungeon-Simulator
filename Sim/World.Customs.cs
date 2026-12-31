namespace IsekaiSim;

/// <summary>What the innkeeper is famous for at the moment.</summary>
public sealed class Dish
{
    public required string Name { get; init; }
    /// <summary>What it is made of, and whose it was.</summary>
    public required string Material { get; init; }
    public required string Lineage { get; init; }
    public long Since { get; init; }
    public int Eaten { get; internal set; }
    internal long Until;
}

/// <summary>A skill that somebody has left in exchange for gold.</summary>
public sealed class Pawned
{
    public required string Skill { get; init; }
    public int Level { get; init; }
    public int Owner { get; init; }
    public string OwnerName { get; init; } = "";
    public double Price { get; init; }
    /// <summary>After this day anybody can buy it.</summary>
    public long Due { get; init; }
}

/// <summary>Customs that grow where people and monsters live close together.</summary>
public sealed partial class World
{
    // ---- Monster cuisine ----

    public int Meals { get; private set; }

    private static readonly string[] Recipes = ["{0} in Moss Sauce", "Smoked {0} with Cave Onions", "{0} Dumplings", "Grandmother's {0} Stew", "{0} on a Stick", "Crisp {0} with Bitter Leaves", "{0} Pie", "Slowly Boiled {0}, Twice"];

    private void KitchenDay()
    {
        if (Town is not { } t) return;
        if (t.Dish is { } dish)
        {
            // Everybody wants it, so everybody hunts it.
            t.Glut[dish.Material] = Math.Max(-0.8, t.Glut.GetValueOrDefault(dish.Material) - 0.08);
            t.Stock[dish.Material] = Math.Max(0, t.Stock.GetValueOrDefault(dish.Material) - 1);
            int left = Content.Lineages.Find(l => l.Id == dish.Lineage).Members?.Sum(m => Population[m.Index]) ?? 0;
            if (left < 12)
            {
                Record(Importance.Major, $"\"{dish.Name}\" is no longer on the menu in {t.Name}. There are hardly any {dish.Lineage.Plural()} left, and the innkeeper does not understand why", null);
                t.Dish = null;
            }
            else if (TickCount > dish.Until) { Record(Importance.Normal, $"Nobody in {t.Name} orders \"{dish.Name}\" any more. It was eaten {dish.Eaten} times"); t.Dish = null; }
            else if (Rng.Chance(0.25) && !t.Protected.ContainsKey(dish.Lineage) && t.Quests.Count < 12 && t.Known.ContainsKey(dish.Lineage))
            {
                int n = Rng.Between(5, 12);
                t.Quests.Add(new Quest { Kind = QuestKind.Hunt, Target = dish.Lineage, Needed = n, Floor = Math.Clamp(t.Known[dish.Lineage].DeepestFloor, 1, t.DeepestKnown), Rank = 1, Reward = 25 + n * 5, Expires = TickCount + 8L * Def.TicksPerDay, Text = $"The kitchen needs {n} {dish.Lineage.Plural()}, fresh" });
            }
            return;
        }
        if (!Rng.Chance(0.06)) return;
        var known = Content.Species.Where(s => s.Tier == 0 && s.Lineage != "people" && !s.Undead && t.Known.ContainsKey(s.Lineage) && s.BodyEnergy > 0 && s.Drops.Count > 0).GroupBy(s => s.Lineage).Select(g => g.First()).Where(s => Content.Lineages.Find(l => l.Id == s.Lineage).Members!.Sum(m => Population[m.Index]) > 40).ToList();
        if (known.Count == 0) return;
        var meat = Rng.Pick(known);
        t.Dish = new Dish { Name = string.Format(Rng.Pick(Recipes), meat.Name), Material = meat.Drops.Keys.First(), Lineage = meat.Lineage, Since = TickCount, Until = TickCount + Rng.Between(20, 60) * Def.TicksPerDay };
        Record(Importance.Major, $"The innkeeper of {t.Name} has invented \"{t.Dish.Name}\". The whole town stands in line, and somewhere below nobody suspects anything");
        InventedDish(t, t.Dish);
    }

    /// <summary>Whoever eats monsters every day becomes a little like them.</summary>
    private void Dine(Creature c)
    {
        if (Town?.Dish is not { } dish || c.Person is not { } p) return;
        dish.Eaten++;
        Meals++;
        c.Biomass += 0.4;
        int n = p.Meals[dish.Lineage] = p.Meals.GetValueOrDefault(dish.Lineage) + 1;
        if (n != 14) return;
        string change = (Id: dish.Lineage, c.Id % 3) switch { (_, 0) => "diners_eyes", (_, 1) => "diners_tail", _ => "diners_skin" };
        if (Content.Skills.Find(s => s.Id == change) is not { } def || !Give(c, def, SkillSource.Taught)) return;
        c.Log(TickCount, $"Has eaten \"{dish.Name}\" fourteen times, and something has changed");
        Record(Importance.Major, $"{c.FullName} has eaten so much {dish.Lineage} that it shows. {change switch { "diners_eyes" => "The eyes glow a little in the dark", "diners_tail" => "There is a small tail. It wags when the kitchen opens", _ => "The skin has become rather thick" }}", c);
    }

    // ---- The pawnshop ----

    public int SkillsPawned { get; private set; }
    public int SkillsSold { get; private set; }

    private void PawnDay()
    {
        if (Town is not { } t) return;
        foreach (var c in Creatures)
        {
            if (c.Person is not { Job: "" } p || !InTown(c)) continue;
            // First whoever wants their own back.
            if (t.Pawns.Find(x => x.Owner == c.Id) is { } own && p.Gold > own.Price * 1.25 + 5)
            {
                t.Pawns.Remove(own);
                p.Gold -= own.Price * 1.25;
                t.Gold += own.Price * 0.25;
                if (Content.Skills.Find(s => s.Id == own.Skill) is { } back && Give(c, back, SkillSource.Learned, own.Level)) c.Log(TickCount, $"Paid, and can do {back.Name} again");
                continue;
            }
            if (p.Gold < 6 && t.Pawns.Count < 12 && t.Gold > 60 && Rng.Chance(0.12) && !t.Pawns.Exists(x => x.Owner == c.Id))
            {
                var dear = c.Skills.Where(s => s.Source is SkillSource.Learned or SkillSource.Merged && s.Def.Rarity is > Rarity.Common and < Rarity.Unique).MaxBy(s => (int)s.Def.Rarity * 10 + s.Level);
                if (dear == null) continue;
                double price = 15 * Math.Pow(1.9, (int)dear.Def.Rarity) * (1 + dear.Level * 0.12);
                c.Skills.Remove(dear);
                Renew(c);
                p.Gold += price;
                t.Gold -= price;
                t.Pawns.Add(new Pawned { Skill = dear.Def.Id, Level = dear.Level, Owner = c.Id, OwnerName = c.FullName, Price = price, Due = TickCount + 15L * Def.TicksPerDay });
                SkillsPawned++;
                c.Log(TickCount, $"Left {dear.Def.Name} in the pawnshop, for {price:0} gold. The hands feel empty");
                Record(Importance.Normal, $"{c.FullName} was out of money and has left {dear.Def.Name} in the pawnshop of {t.Name}", c);
            }
            else if (p.Gold > 90 && Rng.Chance(0.08) && t.Pawns.Where(x => TickCount > x.Due && x.Price * 1.6 < p.Gold && Content.Skills.Find(s => s.Id == x.Skill) is { } d && d.Allowed[c.Species.Index] && !KnowsOrOutgrew(c, d)).MaxBy(x => x.Price) is { } sale)
            {
                t.Pawns.Remove(sale);
                p.Gold -= sale.Price * 1.6;
                t.Gold += sale.Price * 1.6;
                var def = Content.Skills.Find(s => s.Id == sale.Skill)!;
                Give(c, def, SkillSource.Taught, Math.Max(1, sale.Level - 1));
                SkillsSold++;
                bool alive = Creatures.Exists(o => o.Id == sale.Owner && o.Alive);
                Record(Importance.Normal, $"{c.FullName} has bought {def.Name} in the pawnshop. It used to belong to {sale.OwnerName}{(alive ? ", who watched through the window" : ", who does not need it any more")}", c);
            }
        }
        // And one day somebody comes with a hood, and pays in very old coins.
        if (t.Pawns.Count == 0 || !Rng.Chance(0.05)) return;
        var guest = Creatures.Where(c => c.Alive && c.Person == null && (c.Shop is { Gold: > 60 } || c.Items.Exists(i => i.Def.Id == "cash_box"))).FirstOrDefault();
        if (guest == null || t.Pawns.Where(x => TickCount > x.Due && Content.Skills.Find(s => s.Id == x.Skill) is { } d && d.Allowed[guest.Species.Index] && !KnowsOrOutgrew(guest, d)).MaxBy(x => x.Price) is not { } bought) return;
        t.Pawns.Remove(bought);
        if (guest.Shop != null) guest.Shop.Gold = Math.Max(0, guest.Shop.Gold - bought.Price);
        t.Gold += bought.Price;
        var skill = Content.Skills.Find(s => s.Id == bought.Skill)!;
        Give(guest, skill, SkillSource.Taught, bought.Level);
        SkillsSold++;
        Record(Importance.Major, $"A small customer with a very large hood has bought {skill.Name} in the pawnshop of {t.Name}. It was {guest.FullName}, and nobody has noticed the ears", guest);
    }

    // ---- Bring them home ----

    public int BroughtHome { get; private set; }

    /// <summary>Somebody pays to get a body back, before slimes find it or it gets up again.</summary>
    private void AskForTheBody(Creature dead)
    {
        if (Town is not { } t || dead.Person is not { Job: "" } p || InTown(dead) || t.Quests.Count(q => q.Kind == QuestKind.Recover) >= 3 || dead.Mask != null) return;
        bool family = dead.MotherId >= 0 && t.Folk.Exists(f => f.Id == dead.MotherId || f.Id == dead.FatherId) || p.Spouse != null;
        if (!family && !Rng.Chance(0.5 + 0.1 * p.Rank)) return;
        double gold = 45 + 20 * p.Rank + (family ? 25 : 0);
        t.Quests.Add(new Quest { Kind = QuestKind.Recover, Target = dead.Name, Wanted = dead, Needed = 1, Floor = FloorNumber(FloorOf(dead.Y)), Rank = Math.Min(3, FloorNumber(FloorOf(dead.Y)) - 1), Reward = gold, Expires = TickCount + 10L * Def.TicksPerDay, Text = $"Bring {dead.Name} home from floor {FloorNumber(FloorOf(dead.Y))}{(family ? ". The family is waiting" : "")}" });
    }

    private void KeepBodies()
    {
        if (Town is not { } t) return;
        foreach (var q in t.Quests.Where(q => q.Kind == QuestKind.Recover && !q.Complete).ToList())
        {
            var body = Corpses.Find(k => k.Body == q.Wanted);
            if (body != null && body.Energy > 0.5) { body.RotTick = Math.Max(body.RotTick, TickCount + 2L * Def.TicksPerDay); continue; }
            // Too late.
            t.Quests.Remove(q);
            if (q.TakenBy != null) q.TakenBy.Quest = null;
            bool walks = Creatures.Exists(c => c.InLife != null && c.Name == $"Risen {q.Wanted!.Name}");
            Record(Importance.Normal, walks ? $"Nobody can bring {q.Wanted!.Name} home any more. The body has got up and left" : $"There is nothing left of {q.Wanted!.Name} that could be brought home");
        }
    }

    /// <summary>The way to the body, and the way back. True if it is busy with that.</summary>
    private bool FetchBody(Creature c, Party party)
    {
        if (party.Quest is not { Kind: QuestKind.Recover, Complete: false } q || party.State != PartyState.Hunting || Corpses.Find(k => k.Body == q.Wanted) is not { } body || FloorOf(body.Y) != FloorOf(c.Y)) return false;
        if (Dist(c.X, c.Y, body.X, body.Y) > 1) return c.Goal == Goal.Travel && c.Path is { Count: > 0 } && c.Path[0] == body.Y * W + body.X || TravelTo(c, body.X, body.Y, 20000);
        var bearing = new Bearing { Who = q.Wanted!, By = c };
        bearing.Items.AddRange(body.Items);
        body.Items.Clear();
        party.Carries.Add(bearing);
        Corpses.Remove(body);
        _corpsesByFloor[FloorOf(body.Y)].Remove(body);
        body.Energy = 0;
        q.Done = 1;
        BroughtHome++;
        foreach (var m in party.Members) { m.Person!.Carried++; GainXp(m, 6); }
        c.Log(TickCount, $"Wrapped {q.Wanted!.Name} in a cloak, and carries them home");
        TurnBack(party, $"they carry {q.Wanted.Name}");
        var quiet = party.Members.MaxBy(m => m.Person!.Carried)!;
        if (quiet.Person!.Carried == 3 && quiet.Title == "") { quiet.Title = "Bringer Home"; Record(Importance.Major, $"{quiet.FullName} has brought home three of the dead. They do not talk much, and people take off their hats", quiet); }
        else Record(Importance.Normal, $"{party.Name} has found {q.Wanted.FullName}. They will lie in {Town!.Name}, not down here", c);
        return true;
    }

    // ---- Rank F, slime ----

    public int GuildCards { get; private set; }

    private void GuildCardDay()
    {
        if (Town == null) return;
        foreach (var c in Creatures)
        {
            if (!c.Alive || c.Person != null || c.PeopleSaved < 1 || c.CardRefused > TickCount || c.Mind < 6 || !c.Adult || c.Species.Undead || c.IsGuardian || c.IsKeeper || c.Colony != null || c.Master != null || c.Raid != null || c.Prisoner != null || c.Shop != null && c.PeopleSaved < 3 || c.Species.Lineage is "people" or "hollow" || !Rng.Chance(0.15)) continue;
            AskForCard(c);
            return;
        }
    }

    /// <summary>The guild votes about a monster that has saved some of its members. True if it may stay.</summary>
    public bool AskForCard(Creature c)
    {
        if (Town is not { } t || !c.Alive || c.Person != null) return false;
        var voters = Creatures.Where(o => o.Alive && o != c && o.Person is { Job: "" }).ToList();
        int yes = 0;
        foreach (var v in voters)
        {
            double heart = 0.25 + 0.5 * v.Personality.Sociability + (v.Memories.Find(m => m.Id == c.Id)?.Feeling ?? 0) + 0.06 * c.PeopleSaved - (v.Memories.Exists(m => m.Cause == Cause.KilledKin) ? 0.3 : 0);
            if (Rng.Chance(Math.Clamp(heart, 0.03, 0.97))) yes++;
        }
        string kind = c.Kind.ToLowerInvariant();
        if (voters.Count == 0 || yes * 2 <= voters.Count)
        {
            c.CardRefused = TickCount + 40L * Def.TicksPerDay;
            Record(Importance.Major, $"{c.FullName}, {A(kind)}, has asked the guild of {t.Name} for a card, after saving {(c.PeopleSaved == 1 ? "one of its members" : $"{c.PeopleSaved} of its members")}. {yes} voted yes and {voters.Count - yes} no. It said thank you and went back down", c);
            return false;
        }
        LeaveBurrow(c);
        if (c.Shop is { } stall)
        {
            foreach (var i in stall.Stock) Drop(i, stall.X, stall.Y);
            Shops.Remove(stall);
            c.Shop = null;
        }
        var fit = Content.Classes.Where(k => k.Tier == 1 && k.Weight > 0).ToList();
        var k = c.Skills.Exists(s => s.Def.Active?.Kind == ActiveKind.Heal) ? fit.Find(x => x.Role == "healer") : c.Magic > c.Strength ? fit.Find(x => x.Role == "back" && x.Weapons.Contains("staff")) : null;
        c.Person = new PersonInfo { Class = k ?? fit.Find(x => x.Role == "front") ?? fit[0], Rank = 0, Gold = 5, Motive = "to belong somewhere" };
        MakeNotable(c, "carries a guild card");
        c.Goal = Goal.Idle;
        GuildCards++;
        Renew(c);
        Record(Importance.Historic, $"The guild of {t.Name} has voted, {yes} to {voters.Count - yes}. {c.FullName}, {A(kind)}, has a card now: rank F. {(voters.Count - yes) switch { 0 => "Nobody was against it", 1 => "One member has moved to another table", var n => $"{Number(n).Capital()} members have moved to another table" }}", c);
        return true;
    }

    private void CustomsDay()
    {
        KitchenDay();
        PawnDay();
        KeepBodies();
        GuildCardDay();
    }
}
