using IsekaiSim;

/// <summary>Skills that change what happens: one small staged scene for each rule in Sim/SkillRules.cs.</summary>
static class RuleTests
{
    public static IEnumerable<Action> All(string dataDir, Action<bool, string> check)
    {
        yield return () => Words(dataDir, check);
        yield return () => Learning(dataDir, check);
        yield return () => GettingAway(dataDir, check);
        yield return () => Blows(dataDir, check);
        yield return () => Calling(dataDir, check);
        yield return () => TheDead(dataDir, check);
        yield return () => Eyes(dataDir, check);
        yield return () => Magic(dataDir, check);
        yield return () => Bonds(dataDir, check);
        yield return () => Things(dataDir, check);
        yield return () => Time(dataDir, check);
        yield return () => Saving(dataDir, check);
        yield return () => LongRun(dataDir, check);
    }

    /// <summary>An empty clearing in a living dungeon, and everything the rules say.</summary>
    private sealed class Stage
    {
        public readonly World W;
        public readonly List<(SkillRule Rule, string Text)> Told = [];
        public int X, Y;
        private readonly List<string> _cast = [];
        private int _n;

        /// <summary>For trying every scene with other dice: set ISEKAI_RULE_SEED to any number.</summary>
        private static readonly ulong Shift = ulong.TryParse(Environment.GetEnvironmentVariable("ISEKAI_RULE_SEED"), out ulong n) ? n * 1009 : 0;
        private static readonly System.Reflection.PropertyInfo Stunned = typeof(Creature).GetProperty(nameof(Creature.StunnedUntil))!;

        public Stage(Content content, ulong seed, string world = "dungeon")
        {
            W = new World(content, seed + Shift, world, new WorldRules { Law = "none", Waves = WaveRate.Off }) { Almighty = true };
            Listen(W);
            Run(5);
            Clear();
        }

        /// <summary>Only what is said about those on the stage. The rest of the world has skills, too.</summary>
        public void Listen(World w) => w.RuleTold = (rule, text) => { if (_cast.Exists(text.Contains)) Told.Add((rule, text)); };

        /// <summary>Looks for the widest place on a floor and sends everybody away.</summary>
        public void Clear(int floor = -1)
        {
            if (floor < 0) floor = W.Floors.Count > 2 ? 2 : 0;
            int best = -1;
            for (int y = floor * W.FloorHeight + 8; y < (floor + 1) * W.FloorHeight - 8; y += 2)
                for (int x = 8; x < W.W - 8; x += 2)
                {
                    if (!W.Open(x, y) || W.Places.Any(p => W.FloorOf(p.Y) == floor && p.Tiles.Any(t => Math.Abs(t % W.W - x) <= 9 && Math.Abs(t / W.W - y) <= 9))) continue;
                    int open = 0;
                    for (int dy = -5; dy <= 5; dy++) for (int dx = -5; dx <= 5; dx++) if (W.PlaceAt((y + dy) * W.W + x + dx) != null) open -= 20; else if (W.Open(x + dx, y + dy) && W.CanSee(x, y, x + dx, y + dy)) open++; // special places have rules of their own
                    if (open > best) (best, X, Y) = (open, x, y);
                }
            Sweep();
        }

        /// <summary>For the one who only has to take a blow: it neither hits back nor runs away.</summary>
        public void Hold(Creature c) => Stunned.SetValue(c, W.TickCount + 2);

        /// <summary>Dice decide whether a blow lands. A scene may be set up again, but what it proves stays the same.</summary>
        public bool Try(int times, Func<bool> scene)
        {
            for (int i = 0; i < times; i++) { Sweep(); if (scene()) return true; }
            return false;
        }

        public void Sweep() { _cast.Clear(); Told.Clear(); W.Moods.Clear(); W.Unmake(X, Y, 22, ""); W.Tick(); foreach (var k in W.Corpses.Where(k => Math.Abs(k.X - X) < 25 && Math.Abs(k.Y - Y) < 25)) k.Energy = 0; Run(61); }

        public Creature Make(string species, string name, int level = 5, int dx = 0, int dy = 0, params string[] skills)
        {
            name = $"{name} {(char)('A' + _n / 26)}{(char)('a' + _n++ % 26)}";
            _cast.Add(name);
            var answer = W.CreateBeing(new Blueprint { Species = species, Name = name, Level = level, Unbound = level > 10, Female = false, Bravery = 0.5, Skills = [.. skills.Select(s => new BlueprintSkill { Id = s, Level = 1 })] }, X + dx, Y + dy);
            if (!answer.Done) throw new InvalidOperationException(answer.Text);
            W.Tick();
            var c = W.Creatures.First(c => c.Name == name);
            (c.X, c.Y) = (X + dx, Y + dy);
            return c;
        }

        public void Cast(string name) => _cast.Add(name);
        public void Run(int ticks) { for (int i = 0; i < ticks; i++) W.Tick(); }
        public bool Heard(SkillRule rule) => Told.Exists(t => t.Rule == rule);
        public string Last(SkillRule rule) => Told.FindLast(t => t.Rule == rule).Text ?? "nothing";

        /// <summary>a strikes at v, who has this much health left before every blow, until the rule speaks.</summary>
        public bool Strike(Creature a, Creature v, double health, SkillRule rule, int ticks = 400)
        {
            int before = Told.Count(t => t.Rule == rule);
            for (int i = 0; i < ticks && a.Alive && v.Alive; i++)
            {
                Hold(v);
                if (Math.Abs(a.X - v.X) > 1 || Math.Abs(a.Y - v.Y) > 1) (a.X, a.Y) = Next(v);
                (a.Goal, a.Target, a.Hp, a.Energy) = (Goal.Fight, v, a.MaxHp, a.MaxEnergy);
                (v.Hp, v.Energy) = (v.MaxHp * health, v.MaxEnergy);
                W.Tick();
                if (Told.Count(t => t.Rule == rule) > before) return true;
            }
            return false;
        }

        public (int, int) Next(Creature c)
        {
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }) if (W.Open(c.X + dx, c.Y + dy)) return (c.X + dx, c.Y + dy);
            return (c.X, c.Y);
        }
    }

    private static SkillDef SkillWith(Content c, SkillRule rule) => c.Skills.First(s => s.Rule == rule);
    private static IEnumerable<SkillRule> Rules => Enum.GetValues<SkillRule>().Where(r => r != SkillRule.None);

    private static void Words(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var without = Rules.Where(r => !content.Skills.Exists(s => s.Rule == r)).ToList();
        check(without.Count == 0 && content.Problems.Count == 0, $"rules: {Rules.Count()} rules, and a skill for each {string.Join(", ", without)} {string.Join("; ", content.Problems)}");
        check(Rules.All(r => World.RuleText(r).EndsWith('.')), "rules: every rule is explained in plain words");
        var lost = content.Skills.Where(s => s.Rule != SkillRule.None && s.Learn == null && !s.Gift && World.RuleSource(s.Rule) == "").ToList();
        check(lost.Count == 0, $"rules: there is a way to every one of them {string.Join(", ", lost.Select(s => s.Id))}");
        check(Enum.GetValues<Deed>().Where(d => d >= Deed.WeaponsBroken).All(d => World.RuleDeed(d, 2) != "" && World.RuleDoing(d) != ""), "rules: the new deeds have words");
    }

    /// <summary>Whoever has done what is asked for learns it by itself.</summary>
    private static void Learning(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var s = new Stage(content, 601);
        var missing = new List<string>();
        foreach (var def in content.Skills.Where(k => k.Rule != SkillRule.None && k.Learn != null))
        {
            var kind = content.Species.First(o => o.Tier == 1 && !o.Undead && o.Colony == null && o.Caste == "" && !o.Rooted && o.UsesItems == (def.Learn!.Requires.Count > 0) && Content.Matches(o, def.OnlyFor) && o.Lineage is not ("people" or "thread" or "book" or "firebird" or "coinbeetle"));
            var c = s.Make(kind.Id, "Pupil", 8);
            foreach (var (id, level) in def.Learn!.Requires) s.W.GiveSkill(c, id, level);
            if (c.Mind < def.Learn.MinMind) { s.W.UnmakeKind(kind.Id); c = s.W.Creatures.First(o => o.Alive && o.Adult && o.Mind >= def.Learn.MinMind && Content.Matches(o.Species, def.OnlyFor) && o.Person == null && o.Colony == null && o.Species.Tier < 4); foreach (var (id, level) in def.Learn.Requires) s.W.GiveSkill(c, id, level); }
            // One of them needs a head that is full, all others do not care.
            if (def.Rule == SkillRule.MakeRoom)
                foreach (var full in content.Skills.Where(k => k.Rarity == Rarity.Common && k.Learn != null)) { if (c.SlotsUsed >= c.Slots) break; s.W.Give(c, full, SkillSource.Learned); }
            c.Skills.RemoveAll(k => k.Def.Rule != SkillRule.None);
            c.Deeds[(int)def.Learn.Deed] = def.Learn.Amount;
            foreach (var (deed, amount) in def.Learn.Also) c.Deeds[(int)deed] = amount;
            for (int i = 0; i < 220 && c.Alive && !c.Knows(def.Id); i++) { (c.Hp, c.Energy) = (c.MaxHp, c.MaxEnergy); if (def.Learn.Deed == Deed.DaysAtHome) c.Deeds[(int)Deed.DaysAtHome] = def.Learn.Amount; s.W.Tick(); }
            if (!c.Knows(def.Id)) missing.Add($"{def.Id} by {c.FullName}, {c.Species.Id}");
        }
        Creature wise = null!;
        s.Try(4, () =>
        {
        wise = s.Make("goblin", "Greedy", 8);
        foreach (var def in content.Skills.Where(k => k.Rule != SkillRule.None && k.Learn != null)) { wise.Deeds[(int)def.Learn!.Deed] = 1000; foreach (var deed in def.Learn.Also.Keys) wise.Deeds[(int)deed] = 1000; }
        for (int i = 0; i < 1500 && wise.Alive; i++) { (wise.Hp, wise.Energy) = (wise.MaxHp, wise.MaxEnergy); s.W.Tick(); }
        return wise.Alive;
        });
        check(wise.Skills.Count(k => k.Def.Rule != SkillRule.None && k.Source == SkillSource.Learned) == World.MostRules, $"rules: nobody learns more than two of them ({string.Join(", ", wise.Skills.Where(k => k.Def.Rule != SkillRule.None).Select(k => k.Def.Name))})");
        check(missing.Count == 0, $"rules: deeds teach them {string.Join("; ", missing)}");
    }

    private static void GettingAway(string dataDir, Action<bool, string> check)
    {
        var s = new Stage(Content.Load(dataDir), 607);
        Creature wolf = null!, v = null!;
        bool done = s.Try(5, () =>
        {
            wolf = s.Make("dire_wolf", "Hunter", 6, 1);
            v = s.Make("goblin", "Peeler", 5, 0, 0, "shed_skin");
            return s.Strike(wolf, v, 0.2, SkillRule.ShedSkin);
        });
        var skin = s.W.Corpses.Find(k => k.Body.Name.StartsWith("Skin of Peeler"));
        check(done && v.Alive && v.Hp > v.MaxHp * 0.95 && skin is { Rests: true } && !World.CanRise(skin) && wolf.Target != v, $"rules: shed skin. {s.Last(SkillRule.ShedSkin)}");

        Creature other = null!;
        done = s.Try(6, () =>
        {
            wolf = s.Make("dire_wolf", "Hunter", 1, 1);
            v = s.Make("ogre", "Pointer", 30, 0, 0, "not_me");
            other = s.Make("goblin", "Bystander", 5, 0, 1);
            for (int i = 0; i < 300 && !s.Heard(SkillRule.NotMe); i++) { s.Hold(other); (v.X, v.Y, other.X, other.Y, other.Hp) = (s.X, s.Y, s.X, s.Y + 1, other.MaxHp); s.Strike(wolf, v, 0.49, SkillRule.NotMe, 1); }
            return s.Heard(SkillRule.NotMe);
        });
        check(done && v.Alive && wolf.Target == other, $"rules: not me. {s.Last(SkillRule.NotMe)}");

        done = s.Try(10, () =>
        {
            wolf = s.Make("dire_wolf", "Hunter", 1, 1);
            v = s.Make("ogre", "Buyer", 30, 0, 0, "buy_my_life");
            v.Bag["bone"] = 8;
            return s.Strike(wolf, v, 0.34, SkillRule.BuyMyLife, 200);
        });
        check(done && v.Alive && v.Bag.Count == 0 && wolf.Target != v, $"rules: buy my life. {s.Last(SkillRule.BuyMyLife)}");

        // Four run, one does not.
        s.Sweep();
        done = false;
        Creature hero = null!;
        List<Creature> others = [];
        Creature drake = null!;
        for (int i = 0; i < 12 && !done; i++)
        {
            s.Sweep();
            hero = s.Make("goblin", "Last One", 6, 0, 0, "rear_guard");
            others = Enumerable.Range(0, 3).Select(n => s.Make("goblin", "Runner", 4, -1, n - 1)).ToList();
            drake = s.Make("drake", "Danger", 1, 4);
            for (int t = 0; t < 200 && !done; t++) { drake.Energy = drake.MaxEnergy * 0.3; drake.Hp = drake.MaxHp; s.W.Tick(); done = s.Heard(SkillRule.RearGuard); }
        }
        bool stood = true;
        for (int t = 0; t < 120 && done; t++) { s.W.Tick(); stood &= hero.Alive; }
        check(done && stood, $"rules: rear guard, alive after twelve seconds in front of a drake. {s.Last(SkillRule.RearGuard)}");

        // Narrow places, and somebody who is chased through them.
        done = false;
        int rock = 0;
        for (int i = 0; i < 900 && !done; i += 5)
        {
            if (Tight(s.W, 1 + i % 4, i / 4) is not { } t) continue;
            (s.X, s.Y) = (t.X, t.Y);
            v = s.Make("goblin", "Digger", 4, t.Dx, t.Dy, "close_the_door");
            drake = s.Make("drake", "Danger", 5, -2 * t.Dx, -2 * t.Dy);
            rock = RockAround(s);
            for (int n = 0; n < 40 && !done && v.Alive; n++) { drake.Energy = drake.MaxEnergy * 0.3; s.W.Tick(); done = s.Heard(SkillRule.CloseTheDoor); if (done) break; rock = RockAround(s); }
            s.W.Unmake(v.X, v.Y, 6, "");
            s.W.Tick();
        }
        check(done && RockAround(s) > rock && GodTests.Broken(s.W) == "", $"rules: close the door. {s.Last(SkillRule.CloseTheDoor)} {GodTests.Broken(s.W)}");
    }

    private static int RockAround(Stage s) => Enumerable.Range(-9, 19).Sum(dy => Enumerable.Range(-9, 19).Count(dx => !s.W.Open(s.X + dx, s.Y + dy)));

    /// <summary>A tile in a passage: open on two opposite sides, rock beside it.</summary>
    private static (int X, int Y, int Dx, int Dy)? Tight(World w, int floor, int skip)
    {
        for (int y = floor * w.FloorHeight + 4; y < (floor + 1) * w.FloorHeight - 4; y++)
            for (int x = 4; x < w.W - 4; x++)
                foreach (var (dx, dy) in new[] { (1, 0), (0, 1) })
                {
                    if (!Enumerable.Range(-3, 6).All(i => w.Open(x + i * dx, y + i * dy)) || w.Open(x + dy, y + dx) || w.Open(x - dy, y - dx)) continue;
                    if (skip-- <= 0) return (x, y, dx, dy);
                }
        return null;
    }

    private static void Blows(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var s = new Stage(content, 613);
        double most = 0;
        Creature bear = null!, v = null!;
        Item blade = null!;
        bool done = s.Try(5, () =>
        {
            bear = s.Make("cave_bear", "Mountain", 10, 1);
            v = s.Make("goblin", "Breaker", 5, 0, 0, "breakblade");
            blade = new Item { Def = content.Items.First(i => i.Id == "iron_sword"), Name = "Old Promise", Kills = 90 };
            v.Items.RemoveAll(i => i.Def.Slot == ItemSlot.Weapon);
            v.Items.Add(blade);
            for (int i = 0; i < 400 && !s.Heard(SkillRule.Breakblade) && v.Alive && bear.Alive; i++)
            {
                s.Hold(bear);
                (v.X, v.Y) = s.Next(bear);
                (v.Goal, v.Target, v.Hp, bear.Hp) = (Goal.Fight, bear, v.MaxHp * 0.45, bear.MaxHp);
                s.W.Tick();
                most = bear.MaxHp - bear.Hp;
            }
            return s.Heard(SkillRule.Breakblade);
        });
        check(done && blade.Condition == 0 && (!bear.Alive || most > v.Strength * 2), $"rules: breakblade, {most:0} damage with a strength of {v.Strength:0}. {s.Last(SkillRule.Breakblade)}");

        Creature wolf = null!;
        int knew = 0;
        done = s.Try(5, () =>
        {
            wolf = s.Make("dire_wolf", "Teacher", 1, 1, 0, "giant_blood", "venom_fangs");
            v = s.Make("ogre", "Pupil", 30, 0, 0, "scar_lesson");
            knew = v.Skills.Count;
            return s.Strike(wolf, v, 0.249, SkillRule.ScarLesson);
        });
        check(done && v.Skills.Count == knew + 1 && v.Skills.Exists(k => wolf.Knows(k.Def.Id) && k.Source == SkillSource.Taught), $"rules: scar lesson. {s.Last(SkillRule.ScarLesson)}");

        // The same two again and again.
        s.Sweep();
        wolf = s.Make("dire_wolf", "Counter", 4, 1, 0, "unfinished_duel", "keen_mind");
        var stag = s.Make("great_stag", "Escaper", 1, 0, 1);
        stag.Personality.Bravery = 0;
        for (int round = 0; round < 8 && !s.Heard(SkillRule.UnfinishedDuel) && stag.Alive; round++)
        {
            for (int i = 0; i < 60 && !(stag.LastHarm.StartsWith("Counter") && stag.Hp < stag.MaxHp * 0.89 && stag.Goal == Goal.Flee) && stag.Alive; i++)
            {
                (stag.X, stag.Y) = (s.X, s.Y);
                (wolf.X, wolf.Y) = s.Next(stag);
                (wolf.Goal, wolf.Target, stag.Hp) = (Goal.Fight, stag, Math.Clamp(stag.Hp, stag.MaxHp * 0.8, stag.MaxHp * 0.9));
                s.W.Tick();
            }
            // The hunter loses sight of it.
            int far = Far(s.W, s.X, s.Y);
            for (int i = 0; i < 330; i++) { (wolf.X, wolf.Y, wolf.Energy, stag.Energy) = (far % s.W.W, far / s.W.W, wolf.MaxEnergy, stag.MaxEnergy); if (i > 100) { (stag.X, stag.Y, stag.Hp) = (s.X, s.Y, stag.MaxHp); } s.W.Tick(); }
        }
        check(s.Heard(SkillRule.UnfinishedDuel) && wolf.RuleState?.FoeId == stag.Id && wolf.RuleState.Rounds >= 2, $"rules: unfinished duel. {s.Last(SkillRule.UnfinishedDuel)}");
        s.W.Slay(stag, wolf);
        check(s.W.Chronicle.Exists(e => e.Text.Contains("This was the end")) && wolf.RuleState!.FoeId == 0, $"rules: and it ends. {s.W.Chronicle.FindLast(e => e.Text.Contains("This was the end"))?.Text}");

        // A smith, and a customer without manners.
        s.Sweep();
        var smith = s.Make("hobgoblin", "Smith", 8, 0, 0, "smithing", "toolmaking", "spares_its_maker");
        for (int i = 0; i < 6000 && smith.Alive && !smith.Items.Exists(i => i.Def.Slot == ItemSlot.Weapon && i.History[0].Text.StartsWith("Made by")); i++)
        {
            foreach (var m in content.Materials) smith.Bag[m.Id] = 3;
            (smith.Hp, smith.Energy, smith.X, smith.Y) = (smith.MaxHp, smith.MaxEnergy, s.X, s.Y);
            smith.Items.RemoveAll(k => k.Def.Slot == ItemSlot.Weapon && !k.History[0].Text.StartsWith("Made by"));
            s.W.Tick();
        }
        var made = smith.Items.Find(i => i.Def.Slot == ItemSlot.Weapon);
        s.Run(600);
        var orc = s.Make("orc_raider", "Customer", 6, 1);
        orc.Items.RemoveAll(i => i.Def.Slot == ItemSlot.Weapon);
        smith.Items.Clear();
        if (made != null) orc.Items.Add(made);
        bool hurt = false;
        done = false;
        for (int i = 0; i < 300 && made != null && smith.Alive && orc.Alive; i++)
        {
            (orc.X, orc.Y) = s.Next(smith);
            (orc.Goal, orc.Target, made.Condition, smith.Hp, orc.Hp) = (Goal.Fight, smith, 1, smith.MaxHp, orc.MaxHp);
            s.W.Tick();
            hurt |= smith.Hp < smith.MaxHp - 0.5 && smith.LastHarm.StartsWith("Customer") && orc.Equipped(ItemSlot.Weapon) == made;
            done |= s.Heard(SkillRule.MakersMark);
        }
        check(done && !hurt, $"rules: spares its maker. {s.Last(SkillRule.MakersMark)}");
    }

    private static int Far(World w, int x, int y)
    {
        for (int ny = w.FloorOf(y) * w.FloorHeight + 3; ny < (w.FloorOf(y) + 1) * w.FloorHeight - 3; ny++)
            for (int nx = 3; nx < w.W - 3; nx++)
                if (w.Open(nx, ny) && Math.Max(Math.Abs(nx - x), Math.Abs(ny - y)) > 30) return ny * w.W + nx;
        return y * w.W + x;
    }

    private static void Calling(string dataDir, Action<bool, string> check)
    {
        var s = new Stage(Content.Load(dataDir), 617);
        var mother = s.Make("dire_rat", "Mother", 30, 0, 0, "mothers_call");
        var home = Enumerable.Range(0, 5).Select(n => s.Make("void_rat", "Child", 3, n - 2, 2)).ToList();
        int far = Far(s.W, s.X, s.Y);
        foreach (var c in home) (c.MotherId, c.X, c.Y) = (mother.Id, far % s.W.W, far / s.W.W);
        var bear = s.Make("wolf", "Mistake", 1, 1);
        bool done = s.Strike(bear, mother, 0.4, SkillRule.MothersCall);
        int near = home.Count(c => c.Alive && Math.Abs(c.X - mother.X) <= 5 && Math.Abs(c.Y - mother.Y) <= 5);
        check(done && near == 5 && home.Count(c => c.Target == bear) >= 3, $"rules: mother's call, {near} of 5 came. {s.Last(SkillRule.MothersCall)}");

        // A guest can be killed or find something better to do, so it may take more than one call until one of them goes home.
        Creature v = null!;
        Creature? guest = null;
        bool came = false, back = false;
        s.Try(6, () =>
        {
            bear = s.Make("wolf", "Mountain", 1, 1);
            v = s.Make("goblin_shaman", "Caller", 30, 0, 0, "wrong_number");
            if (!s.Strike(bear, v, 0.48, SkillRule.WrongNumber)) return false;
            guest = s.W.Creatures.Find(c => c.LifeLog.Exists(l => l.Text.EndsWith("and " + v.Name + " said \"Finally\"")));
            came = guest != null && Math.Abs(guest.X - v.X) <= 5 && Math.Abs(guest.Y - v.Y) <= 5;
            for (int i = 0; i < 450 && guest is { Alive: true } && !back; i++)
            {
                (guest.Hp, guest.Energy) = (guest.MaxHp, guest.MaxEnergy);
                s.Hold(v);
                s.W.Tick();
                back = guest.LifeLog.Exists(l => l.Text.StartsWith("Is back at home")) && (Math.Abs(guest.X - v.X) > 5 || Math.Abs(guest.Y - v.Y) > 5);
            }
            return came && back;
        });
        check(came, $"rules: wrong number. {s.Last(SkillRule.WrongNumber)}");
        check(came && back, "rules: and half a day later it is back at its cold dinner");

        s.Sweep();
        bear = s.Make("wolf", "Mountain", 1, 1);
        v = s.Make("shade_rat", "Older", 30, 0, 0, "younger_self");
        v.FormerForms.Add("Rat");
        done = s.Strike(bear, v, 0.4, SkillRule.YoungerSelf);
        s.W.Tick();
        var young = s.W.Creatures.Find(c => c.Name == $"Young {v.Name}");
        check(done && young is { Species.Id: "rat" } && young.Master == v, $"rules: younger self. {s.Last(SkillRule.YoungerSelf)}");
        s.Run(320);
        check(!s.W.Creatures.Exists(c => c.Name.StartsWith("Young Older")), "rules: and it does not stay");

        // A friend with a large mouth.
        s.Sweep();
        done = false;
        Creature friend = null!, host = null!;
        for (int i = 0; i < 6 && !done; i++)
        {
            while (s.W.TickCount % 600 is < 5 or > 200) s.W.Tick();
            host = s.Make("bear", "Large", 6, 0, 1, "living_pocket");
            friend = s.Make("bear", "Small", 20);
            var hound = s.Make("wolf", "Teeth", 1, 1);
            done = Swallow(s, hound, friend, host);
            if (!done) s.Sweep();
        }
        bool away = !friend.Alive;
        s.W.Tick();
        away &= !s.W.Creatures.Contains(friend);
        s.W.UnmakeKind("wolf");
        for (int i = 0; i < 620 && !s.W.Creatures.Contains(friend); i++) { if (host.Alive) host.Hp = host.MaxHp; s.W.Tick(); }
        check(done && away && friend.Alive && friend.Hp >= friend.MaxHp * 0.55 && s.W.Creatures.Count(c => c.Id == friend.Id) == 1 && GodTests.Broken(s.W) == "", $"rules: living pocket. {s.Last(SkillRule.LivingPocket)} {GodTests.Broken(s.W)}");

        // Bodies are only houses.
        s.Sweep();
        var hero = s.Make("human", "Hero", 5, 1);
        v = s.Make("slime", "Drop", 4, 0, 0, "soul_swap");
        var (slime, human) = (v.Name, hero.Name);
        double trust = hero.Personality.Curiosity;
        done = s.Strike(hero, v, 0.01, SkillRule.SoulSwap);
        check(done && v.Name == human && hero.Name == slime && v.Alive && hero.Species.Lineage == "people" && v.Personality.Curiosity == trust && !v.Knows("soul_swap") && v.LifeLog.Exists(l => l.Text.StartsWith("Looked down at itself")), $"rules: soul swap. {s.Last(SkillRule.SoulSwap)}");
        s.Run(700);
        check(GodTests.Broken(s.W) == "", $"rules: and life goes on {GodTests.Broken(s.W)}");
    }

    /// <summary>The one with the large mouth stays beside its friend, as friends do.</summary>
    private static bool Swallow(Stage s, Creature hound, Creature friend, Creature host)
    {
        for (int i = 0; i < 90 && friend.Alive && host.Alive; i++)
        {
            (friend.X, friend.Y, host.Hp) = (s.X, s.Y, host.MaxHp);
            (host.X, host.Y) = s.Next(friend);
            s.Hold(host);
            if (s.Strike(hound, friend, 0.33, SkillRule.LivingPocket, 1)) return true;
        }
        return false;
    }

    private static void TheDead(string dataDir, Action<bool, string> check)
    {
        var s = new Stage(Content.Load(dataDir), 619);
        var dead = s.Make("goblin", "Fallen", 6, 1, 0, "tough_hide");
        var friend = s.Make("goblin", "Listener", 4, -1);
        var speaker = s.Make("goblin", "Speaker", 6, 0, 1, "eulogy");
        var wolf = s.Make("dire_wolf", "Killer", 6, 3);
        s.W.Slay(dead, wolf);
        var body = s.W.Corpses.First(k => k.Body == dead);
        s.W.Unmake(wolf.X, wolf.Y, 0, "dire_wolf");
        for (int i = 0; i < 1200 && !body.Rests; i++) { body.Energy = body.FullEnergy; foreach (var c in new[] { friend, speaker }) { (c.Hp, c.Energy) = (c.MaxHp, c.MaxEnergy); if (Math.Abs(c.X - s.X) > 5 || Math.Abs(c.Y - s.Y) > 5) (c.X, c.Y) = (s.X, s.Y); } s.W.Tick(); }
        check(body.Rests && !World.CanRise(body) && friend.Affinity.GetValueOrDefault("tough_hide") >= 0.3, $"rules: eulogy. {s.Last(SkillRule.Eulogy)}");

        s.Sweep();
        var mother = s.Make("hobgoblin", "Mother", 6, 1);
        var child = s.Make("hobgoblin", "Child", 6, 0, 0, "last_memory");
        child.MotherId = mother.Id;
        wolf = s.Make("dire_wolf", "Killer", 6, 3);
        int at = Far(s.W, s.X, s.Y);
        (child.X, child.Y) = (at % s.W.W, at / s.W.W);
        s.W.Tick();
        s.W.Slay(mother, wolf);
        bool knew = child.Memories.Exists(m => m.Id == wolf.Id);
        (wolf.X, wolf.Y) = (at % s.W.W, at / s.W.W);
        body = s.W.Corpses.First(k => k.Body == mother);
        for (int i = 0; i < 900 && !s.Heard(SkillRule.LastMemory); i++) { body.Energy = body.FullEnergy; (child.Hp, child.Energy, wolf.Energy, wolf.Hp) = (child.MaxHp, child.MaxEnergy, wolf.MaxEnergy, wolf.MaxHp); (wolf.X, wolf.Y) = (at % s.W.W, at / s.W.W); if (Math.Abs(child.X - s.X) > 4 || Math.Abs(child.Y - s.Y) > 4) (child.X, child.Y) = (s.X, s.Y); s.W.Tick(); }
        check(!knew && child.Memories.Exists(m => m.Id == wolf.Id && m.Feeling <= World.Hatred), $"rules: last memory. {s.Last(SkillRule.LastMemory)}");

        s.Sweep();
        var leader = s.Make("goblin", "Leader", 9, 0, 0, "martyr");
        var crew = Enumerable.Range(0, 4).Select(n => s.Make("goblin", "Follower", 3, 1, n - 1)).ToList();
        wolf = s.Make("dire_wolf", "Killer", 6, 4);
        double strong = crew.Where(c => c.Alive).Sum(c => c.Strength / c.Maturity);
        s.W.Slay(leader, wolf);
        s.W.Tick();
        check(s.Heard(SkillRule.Martyr) && crew.Count(c => c.RuleState?.Marks.Exists(m => m.Rule == SkillRule.Martyr) == true) >= 3 && crew.Sum(c => c.Strength) > strong * 1.05, $"rules: martyr. {s.Last(SkillRule.Martyr)}");

        s.Sweep();
        var victim = s.Make("goblin", "Forgotten", 6, 1);
        string name = victim.Name;
        wolf = s.Make("dire_wolf", "Mouth", 6, 0, 0, "name_eater");
        s.W.Record(Importance.Major, $"{name} was here once", victim);
        s.W.Slay(victim, wolf);
        body = s.W.Corpses.First(k => k.Body == victim);
        for (int i = 0; i < 2000 && body.Energy > 0; i++) { body.Energy = Math.Min(body.Energy, 1); (wolf.X, wolf.Y, wolf.Goal, wolf.TargetCorpse, wolf.Hp) = (body.X, body.Y, Goal.Scavenge, body, wolf.MaxHp); wolf.Energy = Math.Min(wolf.Energy, wolf.MaxEnergy * 0.5); s.W.Tick(); }
        check(s.Heard(SkillRule.NameEater) && !s.W.Chronicle.Exists(e => e.Text.Contains(name)) && s.W.Chronicle.Exists(e => e.Text.Contains("█ was here once")) && wolf.RuleState!.Marks.Count > 0 && !(s.W.Dead.GetValueOrDefault(victim.Id)?.FullName.Contains(name) ?? false), $"rules: name eater. {s.Last(SkillRule.NameEater)}");
    }

    private static void Eyes(string dataDir, Action<bool, string> check)
    {
        var s = new Stage(Content.Load(dataDir), 631);
        // The same meeting twice: a hungry wolf and an old goblin, whom it either knows or not.
        bool Hunted(string skill)
        {
            s.Sweep();
            var old = s.Make("goblin", "Granny", 3, 0, 0);
            old.BirthTick -= 60 * 600;
            old.LifespanTicks += 400 * 600;
            var wolf = s.Make("dire_wolf", "Grandson", 8, 2);
            if (skill != "") s.W.GiveSkill(old, skill);
            bool hunted = false;
            for (int i = 0; i < 300 && old.Alive; i++)
            {
                (old.X, old.Y, old.Hp, old.Energy) = (s.X, s.Y, old.MaxHp, old.MaxEnergy);
                (wolf.X, wolf.Y, wolf.Energy, wolf.Hp) = (s.X + 2, s.Y, wolf.MaxEnergy * 0.2, wolf.MaxHp);
                s.W.Tick();
                hunted |= wolf.Target == old && wolf.Goal is Goal.Hunt or Goal.Fight;
            }
            return hunted;
        }
        bool usual = Hunted(""), granny = Hunted("grandmothers_look");
        check(usual && !granny && s.Heard(SkillRule.GrandmothersLook), $"rules: grandmother's look. {s.Last(SkillRule.GrandmothersLook)}");
        bool nobody = Hunted("side_character");
        check(!nobody, "rules: nobody hunts a side character");
        var side = s.Make("goblin", "Extra", 3, 0, 1, "side_character");
        s.W.Record(Importance.Major, $"{side.FullName} has saved the world", side);
        check(s.W.Chronicle[^1].Text == "Somebody has saved the world" && side.LifeLog[^1].Text.Contains("Extra"), $"rules: and the chronicle says: {s.W.Chronicle[^1].Text}");

        s.Sweep();
        var sure = s.Make("dire_wolf", "Sure", 1, 0, 0, "wrong_appraisal");
        var stag = s.Make("stag_of_seasons", "Large", 9, 3);
        for (int i = 0; i < 400 && !s.Heard(SkillRule.WrongAppraisal); i++)
        {
            (sure.X, sure.Y, sure.Hp, sure.Energy) = (s.X, s.Y, sure.MaxHp, sure.MaxEnergy * 0.2);
            (stag.X, stag.Y, stag.Energy) = (s.X + 3, s.Y, stag.MaxEnergy);
            s.W.Tick();
        }
        check(s.Heard(SkillRule.WrongAppraisal), $"rules: wrong appraisal. {s.Last(SkillRule.WrongAppraisal)}");
    }

    private static void Magic(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        string bolt = content.Skills.First(k => k.Active is { Kind: ActiveKind.Bolt, Element: Element.Fire, Mana: < 9 } && k.OnlyFor.Count == 0 && k.Rule == SkillRule.None).Id;
        var s = new Stage(content, 641);
        // One casts, goes away, and somebody else stands there.
        var mage = s.Make("goblin_shaman", "Mage", 8, 0, 0, bolt);
        var bear = s.Make("cave_bear", "Target", 8, 3);
        void Shoot(Creature a, Creature v, int ticks, Func<bool> until)
        {
            for (int i = 0; i < ticks && a.Alive && v.Alive && !until(); i++)
            {
                (a.X, a.Y, v.X, v.Y) = (s.X, s.Y, s.X + 3, s.Y);
                (a.Goal, a.Target, a.Hp, a.Mp, v.Hp) = (Goal.Fight, v, a.MaxHp, a.MaxMp, v.MaxHp);
                s.W.Tick();
            }
        }
        double cast = mage.Deeds[(int)Deed.SkillsUsed];
        Shoot(mage, bear, 200, () => mage.Deeds[(int)Deed.SkillsUsed] > cast + 1);
        check(mage.Deeds[(int)Deed.SkillsUsed] > cast + 1 && bear.Deeds[(int)Deed.SpellsSurvived] >= 1, "rules: spells are counted by those who survive them");
        s.W.Unmake(mage.X, mage.Y, 0, "goblin_shaman");
        var plain = s.Make("goblin", "Listener", 5, 0, 0, "place_echo");
        Shoot(plain, bear, 200, () => s.Heard(SkillRule.EchoOfThePlace));
        check(s.Heard(SkillRule.EchoOfThePlace) && !plain.Knows(bolt), $"rules: echo of the place. {s.Last(SkillRule.EchoOfThePlace)}");

        s.Sweep();
        mage = s.Make("goblin_shaman", "Mage", 8, 0, 0, bolt);
        bear = s.Make("cave_bear", "Silence", 8, 3, 0, "dead_air");
        for (int i = 0; i < 26; i++) { s.Hold(mage); s.Hold(bear); s.W.Tick(); } // the world looks for such people every 25 ticks
        cast = mage.Deeds[(int)Deed.SkillsUsed];
        Shoot(mage, bear, 200, () => false);
        check(mage.Deeds[(int)Deed.SkillsUsed] == cast && s.Heard(SkillRule.DeadAir), $"rules: dead air. {s.Last(SkillRule.DeadAir)}");

        // The same word, once as a secret and once as gossip.
        double Hit(int others)
        {
            s.Sweep();
            foreach (var c in s.W.Creatures) if (c.Knows("secret_word")) s.W.TakeSkill(c, "secret_word");
            mage = s.Make("goblin", "Keeper", 8, 0, 0, "secret_word"); // knows no other spell
            foreach (var c in s.W.Creatures.Where(c => c.Alive && c.Person == null && c != mage).Take(others).ToList()) s.W.GiveSkill(c, "secret_word");
            // Somebody may have been born with it, or have found it in a chest.
            void Hush() { if (others == 0) foreach (var c in s.W.Creatures) if (c != mage && c.Knows("secret_word")) s.W.TakeSkill(c, "secret_word"); }
            while (s.W.TickCount % 600 != 0) { s.Hold(mage); (mage.Hp, mage.Energy) = (mage.MaxHp, mage.MaxEnergy); Hush(); s.W.Tick(); }
            bear = s.Make("cave_bear", "Target", 9, 3);
            double sum = 0;
            int hits = 0;
            for (int i = 0; i < 900 && hits < 8; i++)
            {
                (mage.X, mage.Y, bear.X, bear.Y) = (s.X, s.Y, s.X + 3, s.Y);
                (mage.Goal, mage.Target, mage.Hp, mage.Mp, mage.Energy, bear.Hp) = (Goal.Fight, bear, mage.MaxHp, mage.MaxMp, mage.MaxEnergy, bear.MaxHp);
                double used = mage.Deeds[(int)Deed.SkillsUsed];
                Hush();
                s.Hold(bear);
                s.W.Tick();
                if (mage.Deeds[(int)Deed.SkillsUsed] == used) continue;
                sum += bear.MaxHp - bear.Hp;
                hits++;
            }
            return sum / Math.Max(1, hits);
        }
        double secret = Hit(0), gossip = Hit(12);
        check(secret > gossip * 3, $"rules: a secret word hits with {secret:0.0}, and with {gossip:0.0} when twelve others know it");
    }

    private static void Bonds(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var s = new Stage(content, 643);
        var tame = content.Skills.First(k => k.Active is { Kind: ActiveKind.Tame } a && k.OnlyFor.Count == 0 && a.Tames.Contains("fox") || k.Active is { Kind: ActiveKind.Tame } b && k.OnlyFor.Count == 0 && b.Tames.Contains("beast"));
        (Creature Master, Creature Pet) Pair(int level, params string[] skills)
        {
            s.Sweep();
            var master = s.Make("goblin", "Tamer", 9);
            s.W.GiveSkill(master, tame.Id, 10);
            var pet = s.Make("mist_fox", "Clever", level, 1, 0, skills);
            for (int i = 0; i < 4000 && pet.Master != master && pet.Alive && master.Alive; i++)
            {
                s.Hold(pet);
                foreach (var o in s.W.Creatures) if (o.Master == master) o.LifespanTicks = 0; // it has taken the wrong one
                (pet.X, pet.Y, master.X, master.Y) = (s.X + 1, s.Y, s.X, s.Y);
                (pet.Hp, pet.Goal, master.Hp, master.Mp, master.Energy) = (pet.MaxHp * 0.1, Goal.Rest, master.MaxHp, master.MaxMp, master.MaxEnergy);
                s.W.Tick();
            }
            (pet.Hp, pet.Energy) = (pet.MaxHp, pet.MaxEnergy);
            return (master, pet);
        }
        var (tamer, fox) = Pair(3, "shared_life", "echo_ear");
        for (int n = 0; n < 5 && fox.Master != tamer; n++) (tamer, fox) = Pair(3, "shared_life", "echo_ear");
        for (int i = 0; i < 700 && !s.Heard(SkillRule.SharedLife); i++) { (tamer.Hp, tamer.Energy, fox.Hp, fox.Energy) = (tamer.MaxHp, tamer.MaxEnergy, fox.MaxHp, fox.MaxEnergy); s.W.Tick(); }
        check(s.Heard(SkillRule.SharedLife) && tamer.RuleState?.SharedWith == fox.Id && tamer.Knows("echo_ear"), $"rules: shared life. {s.Last(SkillRule.SharedLife)}");
        double before = tamer.Strength;
        s.W.Slay(fox, s.Make("dire_wolf", "Stranger", 5, 6));
        check(tamer.Strength < before * 0.75, $"rules: one half dies, and the other goes from {before:0.0} to {tamer.Strength:0.0} strength. {s.Last(SkillRule.SharedLife)}");

        (tamer, fox) = Pair(9, "reverse_leash");
        for (int n = 0; n < 5 && fox.Master != tamer; n++) (tamer, fox) = Pair(9, "reverse_leash");
        for (int i = 0; i < 1300 && !s.Heard(SkillRule.ReverseLeash); i++) { (tamer.Hp, tamer.Energy, fox.Hp, fox.Energy) = (tamer.MaxHp, tamer.MaxEnergy, fox.MaxHp, fox.MaxEnergy); s.W.Tick(); }
        // It goes somewhere, and look who comes along.
        int far = Far(s.W, s.X, s.Y), near = 999;
        (tamer.X, tamer.Y) = (s.X, s.Y);
        for (int i = 0; i < 2500 && near > 6; i++)
        {
            (fox.X, fox.Y) = (far % s.W.W, far / s.W.W);
            (tamer.Hp, tamer.Energy, fox.Hp, fox.Energy) = (tamer.MaxHp, tamer.MaxEnergy, fox.MaxHp, fox.MaxEnergy);
            s.W.Tick();
            near = Math.Max(Math.Abs(tamer.X - fox.X), Math.Abs(tamer.Y - fox.Y));
        }
        check(s.Heard(SkillRule.ReverseLeash) && fox.Master == tamer && near <= 6, $"rules: reverse leash, the master arrived. {s.Last(SkillRule.ReverseLeash)}");
    }

    private static void Things(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var s = new Stage(content, 647);
        var smith = s.Make("hobgoblin", "Smith", 8, 0, 0, "join_two_legends");
        var one = new Item { Def = content.Items.First(i => i.Id == "iron_sword"), Name = "Wolfgrief", Kills = 60 };
        var two = new Item { Def = content.Items.First(i => i.Id == "iron_dagger"), Name = "Late Answer", Kills = 80 };
        smith.Items.RemoveAll(i => i.Def.Slot == ItemSlot.Weapon);
        smith.Items.Add(one);
        s.W.LooseItems.Add(new LooseItem { X = s.X + 2, Y = s.Y, Item = two, FadeTick = long.MaxValue });
        for (int i = 0; i < 400 && !s.Heard(SkillRule.JoinTwoLegends); i++) { (smith.Hp, smith.Energy, smith.X, smith.Y, smith.Goal) = (smith.MaxHp, smith.MaxEnergy, s.X, s.Y, Goal.Rest); s.W.Tick(); }
        var both = smith.Equipped(ItemSlot.Weapon);
        check(both is { Name: "Wolfgrief and Late Answer", Kills: 140 } && !s.W.LooseItems.Exists(l => l.Item == two) && smith.Items.Count(i => i.Def.Slot == ItemSlot.Weapon) == 1, $"rules: join two legends. {s.Last(SkillRule.JoinTwoLegends)}");

        s.Sweep();
        var thinker = s.Make("goblin", "Thinker", 3, 0, 0, "make_room");
        foreach (var k in content.Skills.Where(k => k.Rarity == Rarity.Common && k.OnlyFor.Count == 0 && k.Active == null)) { if (thinker.SlotsUsed >= thinker.Slots) break; s.W.Give(thinker, k, SkillSource.Learned); }
        bool full = thinker.SlotsUsed >= thinker.Slots;
        var had = thinker.Skills.Select(k => k.Def.Id).ToHashSet();
        for (int i = 0; i < 400 && !s.Heard(SkillRule.MakeRoom); i++) { (thinker.Hp, thinker.Energy) = (thinker.MaxHp, thinker.MaxEnergy); s.W.Tick(); }
        check(full && had.Any(id => !thinker.Knows(id)), $"rules: make room. {s.Last(SkillRule.MakeRoom)}");
    }

    private static void Time(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var s = new Stage(content, 653);
        var native = s.Make("goblin", "Native", 5, 0, 0, "every_stone");
        s.Run(110);
        double here = native.Agility;
        var stair = s.W.StairTiles.First(t => s.W.FloorOf(t / s.W.W) == 3);
        (native.X, native.Y) = (stair % s.W.W, stair / s.W.W);
        for (int i = 0; i < 110; i++) { (native.X, native.Y, native.Hp, native.Energy) = (stair % s.W.W, stair / s.W.W, native.MaxHp, native.MaxEnergy); s.W.Tick(); }
        check(native.Agility < here * 0.8, $"rules: knows every stone, agility {here:0.0} at home and {native.Agility:0.0} elsewhere. {s.Last(SkillRule.EveryStone)}");

        // A family, and then less of it.
        s.Clear();
        var line = content.Bloodlines.First(b => b.OnlyFor.Count == 0 || b.OnlyFor.Contains("goblin"));
        var family = new List<Creature>();
        for (int i = 0; i < 8; i++)
        {
            string name = $"Cousin {(char)('A' + i)}";
            s.W.CreateBeing(new Blueprint { Species = "goblin", Name = name, Level = 5, Bloodline = line.Id, BloodStage = 1, BloodStrength = 1 }, s.X + i % 3, s.Y + i / 3);
            s.W.Tick();
            family.Add(s.W.Creatures.First(c => c.Name == name));
            s.Cast(name);
        }
        foreach (var other in s.W.Creatures.Where(c => c.Blood == family[0].Blood && !family.Contains(c)).ToList()) other.LifespanTicks = 0;
        void Days(int n) { for (int i = 0; i < n * 600; i++) { foreach (var c in family) if (c.Alive) (c.Hp, c.Energy) = (c.MaxHp, c.MaxEnergy); s.W.Tick(); } }
        Days(2);
        var wolf = s.Make("dire_wolf", "Winter", 5, 6);
        foreach (var c in family.Skip(1).Where(c => c.Alive).ToList()) s.W.Slay(c, wolf);
        foreach (var other in s.W.Creatures.Where(c => c.Blood == family[0].Blood && c != family[0]).ToList()) other.LifespanTicks = 0;
        double alone = family[0].Strength;
        Days(2);
        check(family[0].Alive && family[0].Skills.Exists(k => k.Def.Rule == SkillRule.LastOfTheLine) && family[0].Strength > alone * 1.2 && s.Heard(SkillRule.LastOfTheLine), $"rules: last of the line, {alone:0.0} to {family[0].Strength:0.0} strength. {s.Last(SkillRule.LastOfTheLine)}");

        // Slow things happen in a quiet cave.
        var q = new Stage(content, 659, "cave");
        // Somebody who has become all it can become, so that its level only changes for one reason.
        string finished = content.Species.Where(o => o.Evolutions.Count == 0 && o.Lineage == "goblin" && !o.UsesItems && !o.Undead && !o.OnlyOne || o.Id == "goblin_king").MinBy(o => o.Tier)!.Id;
        Creature debtor = null!;
        bool lent = q.Try(5, () =>
        {
            debtor = q.Make(finished, "Debtor", 30, 0, 0, "borrowed_levels");
            wolf = q.Make("bear", "Winter", 1, 1);
            return q.Strike(wolf, debtor, 0.249, SkillRule.BorrowedLevels);
        });
        int rich = debtor.Level;
        q.W.UnmakeKind("bear");
        for (int i = 0; i < 41 * 600 && debtor.Alive && debtor.RuleState!.Loan > 0; i++)
        {
            (debtor.Hp, debtor.Energy, debtor.LifespanTicks, debtor.X, debtor.Y, debtor.Xp) = (debtor.MaxHp, debtor.MaxEnergy, long.MaxValue / 4, q.X, q.Y, 0); // and it learns nothing in this year
            if (i % 1200 == 0) Thin(q.W, debtor);
            q.W.Tick();
        }
        check(lent && rich == 40 && debtor.Alive && debtor.RuleState is { Loan: 0 } && debtor.Level == 25, $"rules: borrowed levels, {rich} and then {debtor.Level}. {q.Last(SkillRule.BorrowedLevels)}");

        Creature sleeper = null!;
        q.Try(5, () =>
        {
            sleeper = q.Make("fox", "Sleeper", 5, 0, 0, "long_sleep");
            for (int i = 0; i < 300 && sleeper.Alive && !q.Heard(SkillRule.LongSleep); i++) { (sleeper.Hp, sleeper.Energy, sleeper.X, sleeper.Y) = (sleeper.MaxHp * 0.4, 0, q.X, q.Y); q.W.Tick(); }
            return q.Heard(SkillRule.LongSleep);
        });
        int id = sleeper.Id;
        q.W.Tick();
        bool gone = !q.W.Creatures.Contains(sleeper);
        long from = q.W.TickCount;
        string file = Path.Combine(Path.GetTempPath(), "isekai_sleep_" + Guid.NewGuid().ToString("N"));
        try
        {
            SaveGame.Save(q.W, file);
            var again = SaveGame.Load(content, file);
            for (int i = 0; i < 125 * 600 && !again.Creatures.Exists(c => c.Id == id); i++) { if (i % 1200 == 0) Thin(again, null); again.Tick(); }
            var woke = again.Creatures.Find(c => c.Id == id);
            check(gone && woke is { Alive: true } && again.TickCount - from >= 39 * 600, $"rules: long sleep, {(again.TickCount - from) / 600} days and one save. {again.Chronicle.FindLast(e => e.Text.Contains("has woken up"))?.Text}");
            check(GodTests.Broken(again) == "", "rules: and the world has kept its order " + GodTests.Broken(again));
        }
        finally { File.Delete(file); }
    }

    /// <summary>Keeps a cave small, so that years pass quickly.</summary>
    private static void Thin(World w, Creature? spare)
    {
        foreach (var kind in w.Creatures.Where(c => c != spare).GroupBy(c => c.Species.Lineage).ToList())
            foreach (var c in kind.Skip(6)) c.LifespanTicks = 0;
    }

    /// <summary>Everything at once, saved in the middle.</summary>
    private static void Saving(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var s = new Stage(content, 661);
        Creature host = null!, friend = null!, hound = s.Make("wolf", "Teeth", 1, 1);
        var goblins = Enumerable.Range(0, 6).Select(n => s.Make("goblin", "Mixed", 5, -3, n - 3, [.. content.Skills.Where(k => k.Rule != SkillRule.None && Content.Matches(content.Species.First(o => o.Id == "goblin"), k.OnlyFor)).Skip(n * 5).Take(6).Select(k => k.Id)])).ToList();
        s.Strike(hound, goblins[0], 0.2, SkillRule.BorrowedLevels, 60);
        bool inside = false;
        for (int i = 0; i < 8 && !inside; i++)
        {
            while (s.W.TickCount % 600 is < 5 or > 200) s.W.Tick();
            host = s.Make("bear", "Large", 6, 0, 1, "living_pocket");
            friend = s.Make("bear", "Small", 20);
            hound = s.Make("wolf", "Teeth", 1, 1);
            inside = Swallow(s, hound, friend, host);
        }
        s.W.Tick();
        string file = Path.Combine(Path.GetTempPath(), "isekai_rules_" + Guid.NewGuid().ToString("N"));
        try
        {
            SaveGame.Save(s.W, file);
            var again = SaveGame.Load(content, file);
            var twin = again.Creatures.Find(c => c.Id == host.Id);
            check(inside && twin?.RuleState is { Inside.Count: 1 } && twin.RuleState.Inside[0].Name == friend.Name, "rules: a save keeps who is inside of whom");
            s.W.RuleTold = null;
            s.Run(1900);
            for (int i = 0; i < 1900; i++) again.Tick();
            check(again.Fingerprint() == s.W.Fingerprint() && again.RuleUses.Values.Sum() == s.W.RuleUses.Values.Sum(), "rules: and the world goes on in the same way");
            check(GodTests.Broken(again) == "", "rules: nothing is broken " + GodTests.Broken(again));
        }
        finally { File.Delete(file); }
    }

    /// <summary>By themselves, in a world in which everybody is born with one of them.</summary>
    private static void LongRun(string dataDir, Action<bool, string> check)
    {
        var content = Content.Load(dataDir);
        var w = new World(content, 673, "dungeon") { Almighty = false };
        var dice = new Rng(9);
        var ruled = content.Skills.Where(k => k.Rule != SkillRule.None).ToList();
        var texts = new List<string>();
        w.RuleTold = (_, text) => texts.Add(text);
        string broken = "";
        var given = new HashSet<int>();
        for (int day = 0; day < 40 && broken == ""; day++)
        {
            foreach (var c in w.Creatures) if (given.Add(c.Id) && c.Person?.Job is null or "" && c.Person?.Resident != true) w.Give(c, dice.Pick(ruled), SkillSource.Gift, dice.Between(1, 4));
            for (int i = 0; i < 600; i++) { w.Tick(); if (i % 150 == 0 && broken == "") broken = GodTests.Broken(w); }
        }
        check(broken == "" && w.RuleUses.Count >= 20, $"rules: a year in which everybody has one: {string.Join(", ", w.RuleUses.OrderByDescending(e => e.Value).Select(e => $"{e.Key} {e.Value}"))} {broken}");
        var wrong = new System.Text.RegularExpressions.Regex(@"\b1 (days|kills|levels)\b|\b(?!1[123]th)\d*(1th|2th|3th)\b| an [bcdfgjklmnpqrstvwz]\w+ | a [aeio]\w+ | the the |  |\{\d|\.\.| ,|the The |it have|they has");
        var bad = texts.Concat(w.Creatures.SelectMany(c => c.LifeLog.Select(l => l.Text))).Where(x => wrong.IsMatch(x) && !x.Contains(" a one") && !x.Contains(" a uni")).Distinct().Take(5).ToList();
        check(bad.Count == 0, $"rules: {texts.Count} sentences without broken English {string.Join(" | ", bad)}");
    }
}
