namespace IsekaiSim;

/// <summary>For beings that are not born: how and where they come into the world.</summary>
public sealed class FormingDef
{
    /// <summary>
    /// "mana": condenses out of dense mana. "rift": breaks through where many have died. "grace": answers when evil grows.
    /// "built": made by the dungeon core. "drift": wanders in from outside.
    /// </summary>
    public string How { get; init; } = "mana";
    /// <summary>Kind of mana that is needed at the place: an id, "any" for any kind, or empty for no demand.</summary>
    public string Mana { get; init; } = "";
    public double MinMana { get; init; } = 0.8;
    /// <summary>Chance per day in the whole world. Rifts and grace grow with their cause.</summary>
    public double PerDay { get; init; } = 0.2;
    /// <summary>None form while this many of the lineage live.</summary>
    public int Most { get; init; } = 12;
    public int CountMin { get; init; } = 1;
    public int CountMax { get; init; } = 1;
    /// <summary>First floor where it can happen, 1 is the top one.</summary>
    public int FromFloor { get; init; } = 1;
    /// <summary>Mana the core pays, only for "built".</summary>
    public double Cost { get; init; } = 150;
}

public sealed partial class World
{
    /// <summary>Deaths of the last days, fading. Rifts open where the dead pile up.</summary>
    public double RecentDeaths { get; private set; }
    public Dictionary<string, int> FormedStats { get; } = [];

    private void OriginDay()
    {
        RecentDeaths *= 0.9;
        foreach (var s in Content.Forming)
        {
            if (!Belongs(s)) continue;
            var f = s.Forms!;
            int alive = Creatures.Count(c => c.Species.LineageIndex == s.LineageIndex);
            if (alive >= f.Most) continue;
            double chance = f.PerDay * f.How switch
            {
                "rift" => Math.Clamp(RecentDeaths / 25, 0.1, 4),
                "grace" => Math.Clamp(Creatures.Where(c => c.Species.Undead || c.Species.Lineage == "demon").Sum(c => 1.0 + c.Species.Tier) / 15, 0.02, 5),
                _ => 1,
            };
            if (f.How == "built" && (Core == null || Core.Mana < f.Cost * 1.5) || !Rng.Chance(chance * (f.How == "built" ? 1 : Law.Guests)) || FormingPlace(f) is not { } place) continue;
            if (f.How == "built") { Spend(f.Cost); Did("constructs built"); }
            int count = Rng.Between(f.CountMin, f.CountMax);
            Creature? first = null;
            for (int i = 0; i < count; i++)
            {
                var c = Spawn(s, place, special: f.How == "rift" && Rng.Chance(0.1), female: i % 2 == 0);
                c.LifeLog.Clear();
                c.Log(TickCount, f.How switch
                {
                    "mana" => "Condensed out of pure mana", "rift" => "Came through a rift from another place", "plane" => $"Came through a gate from the plane of {c.Attunement?.Name.ToLowerInvariant()}", "grace" => "Descended, because something here called for it",
                    "built" => "Was built and given a spark by the dungeon core", "stairs" => "Grew out of the stone beside the stairs", "rust" => "Hatched between forgotten things", _ => "Wandered in from outside",
                });
                if (KindAt(place) is { } kind && f.How == "mana" && !s.Conceptual) { c.Attunement = kind; c.AttunementStrength = 0.7; Renew(c); }
                first ??= c;
            }
            FormedStats[s.Id] = FormedStats.GetValueOrDefault(s.Id) + count;
            string floor = FloorText(FloorOf(place / W));
            if (f.How == "plane")
            {
                GatesOpened++;
                foreach (var c in _newborn.Skip(_newborn.Count - count)) (c.Attunement, c.AttunementStrength) = (first!.Attunement, 1);
                Record(News($"gate {first!.Attunement?.Id}", 1), $"For a moment there was a gate on {floor}, and behind it nothing but {first.Attunement?.Name.ToLowerInvariant()}. {Number(count).Capital()} {(count == 1 ? "piece" : "pieces")} of that plane came through before it closed", first);
            }
            else if (f.How == "rift") Record(alive == 0 ? Importance.Major : Importance.Normal, $"A rift has opened on {floor}. {(count > 1 ? $"{count} {Many(s)}" : A(s.Name.ToLowerInvariant()).Capital())} stepped through", first);
            else if (f.How == "grace") Record(alive == 0 ? Importance.Major : Importance.Normal, $"Light falls where no light should be: {A(s.Name.ToLowerInvariant())} has descended to {floor}", first);
            else if (f.How == "stairs") Record(Importance.Major, $"The stone beside the stairs on {floor} has stood up and sat down again. {first!.FullName} holds out a hand", first);
            else first!.Log(TickCount, $"Appeared on {floor}");
        }
    }

    private int? FormingPlace(FormingDef f)
    {
        if (f.How == "stairs") return BusyStairs();
        if (f.How == "rust")
        {
            // Where things lie about that nobody has picked up.
            var spots = LooseItems.Where(l => FloorOf(l.Y) >= FirstDungeonFloor).Select(l => l.Y * W + l.X).Concat(Corpses.Where(k => k.Items.Count > 0 && FloorOf(k.Y) >= FirstDungeonFloor).Select(k => k.Y * W + k.X)).ToList();
            return spots.Count > 0 ? Rng.Pick(spots) : null;
        }
        for (int i = 0; i < 120; i++)
        {
            int tile = RandomOpen(RandomDungeonFloor());
            if (FloorNumber(FloorOf(tile / W)) < f.FromFloor || Mana[tile] < f.MinMana || Nest[tile] || _link[tile] != 0) continue;
            var kind = KindAt(tile);
            if (f.How == "plane" && (kind == null || !Planes.Contains(kind.Id))) continue;
            if (f.Mana == "any" && kind == null || f.Mana is not ("" or "any") && kind?.Id != f.Mana) continue;
            return tile;
        }
        return null;
    }

    /// <summary>Plants do not look for a partner. They send their young a little way off.</summary>
    private void Spread(Creature m)
    {
        SetCooldown(m);
        var r = m.Species.Reproduction;
        int litter = Rng.Between(r.LitterMin, r.LitterMax);
        for (int n = 0; n < litter && m.Energy > m.MaxEnergy * 0.35; n++)
            for (int i = 0; i < 12; i++)
            {
                int x = m.X + Rng.Between(-r.CrowdRadius, r.CrowdRadius), y = m.Y + Rng.Between(-r.CrowdRadius, r.CrowdRadius), tile = y * W + x;
                if (!Open(x, y) || FloorOf(y) != FloorOf(m.Y) || Nest[tile] || _link[tile] != 0 || Burrow[tile] || !CanSee(m.X, m.Y, x, y)) continue;
                m.Energy -= m.MaxEnergy * 0.2;
                var c = Create(m.Species.Child, x, y);
                c.Genes = Genes.Mix(m.Genes, m.Genes, Rng);
                c.Personality = Personality.Mix(m.Personality, m.Personality, Rng);
                c.MotherId = m.Id; c.MotherName = m.FullName;
                c.Generation = m.Generation + 1;
                c.Maturity = 0.4;
                c.Refresh();
                c.Energy = c.MaxEnergy * 0.6;
                c.Log(TickCount, $"Sprouted from a spore of {m.FullName}");
                BornSkills(c, m, null);
                (c.Hp, c.Mp) = (c.MaxHp, c.MaxMp);
                _newborn.Add(c);
                m.Children++;
                m.Deeds[(int)Deed.Children]++;
                break;
            }
    }

    /// <summary>What has roots waits, strikes at what comes too close, and grows.</summary>
    private void ThinkRooted(Creature c, Creature? danger, Creature? prey, Creature? wounded, int crowd)
    {
        var enemy = c.LastAttacker is { Alive: true } a && Dist(c, a) <= c.Species.Reach ? a : danger != null && Dist(c, danger) <= c.Species.Reach ? danger : prey;
        if (enemy != null && !enemy.Hidden && (Dist(c, enemy) <= c.Species.Reach || c.HasBolt)) { SetGoal(c, Goal.Fight); c.Target = enemy; return; }
        if (UseMagic(c, wounded)) return;
        if (c.Species.Diet.Corpses > 0 && c.Energy < c.MaxEnergy * 0.9)
            foreach (var k in Corpses)
                if (k.Energy > 0 && Dist(c.X, c.Y, k.X, k.Y) <= 1) { SetGoal(c, Goal.Scavenge); c.TargetCorpse = k; return; }
        if (CanBreed(c, crowd)) { Spread(c); return; }
        if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest);
    }

    /// <summary>A treasure chest that is not one. True if the hand that reached for it is about to be bitten.</summary>
    private bool OpenMimic(Creature c)
    {
        var mimic = _mimics.Find(m => m.Alive && m.X == c.GoalX && m.Y == c.GoalY && m.Goal is Goal.Rest or Goal.Idle);
        if (mimic == null) return false;
        c.StunnedUntil = TickCount + 25;
        c.Log(TickCount, $"Reached into a chest. It was {mimic.FullName}");
        SetGoal(mimic, Goal.Fight);
        mimic.Target = c;
        mimic.LastAttacker = c;
        mimic.NextAttack = 0;
        MimicsOpened++;
        return true;
    }
    public int MimicsOpened { get; private set; }
}
