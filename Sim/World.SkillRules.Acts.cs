namespace IsekaiSim;

/// <summary>What each skill rule does, one after the other. When they are called is in World.SkillRules.cs.</summary>
public sealed partial class World
{
    // ---- Getting away ----

    private void ShedSkin(Creature v, Creature? a)
    {
        Used(v, SkillRule.ShedSkin, 9);
        // What stays behind looks like a body, and for whoever is hungry it is one.
        var skin = new Creature { Id = _nextId++, Species = v.Species, X = v.X, Y = v.Y, PrevX = v.X, PrevY = v.Y, BirthTick = TickCount, DeathTick = TickCount, LifespanTicks = 1, Genes = v.Genes, Female = v.Female, Maturity = v.Maturity };
        skin.Name = $"Skin of {v.Name}";
        skin.Law = Law;
        skin.Refresh();
        skin.Log(TickCount, $"{v.FullName} has left it behind");
        double food = Math.Max(1, v.Species.BodyEnergy * 0.15);
        var left = new Corpse { X = v.X, Y = v.Y, Body = skin, Energy = food, FullEnergy = Math.Max(food, v.Species.BodyEnergy), Rests = true, SmellTick = TickCount, RotTick = TickCount + (long)(Def.CorpseDays * Def.TicksPerDay) };
        Corpses.Add(left);
        _corpsesByFloor[FloorOf(v.Y)].Add(left);
        foreach (var o in Around(v, 8))
        {
            if (o.Target != v && o != a) continue;
            PartWays(o, v, 80);
            // They need a while to notice that nobody is in it.
            if (o.Species.Diet.Corpses > 0 && o.Person == null) { SetGoal(o, Goal.Scavenge); o.TargetCorpse = left; }
            o.StunnedUntil = Math.Max(o.StunnedUntil, TickCount + 25);
            o.Log(TickCount, $"Attacked the skin of {v.Name}. There was nobody in it");
        }
        (v.Hp, v.Poison, v.Poisoner, v.LastAttacker) = (v.MaxHp, 0, null, null);
        // The new one is still soft.
        Mark(v, SkillRule.ShedSkin, Stat.Endurance, -0.2, 3);
        Renew(v);
        if (v.Hp < v.MaxHp) v.Hp = v.MaxHp;
        var tile = Beside(v.X, v.Y);
        Put(v, tile);
        Show("hit", left.X, left.Y);
        Tell(v, SkillRule.ShedSkin, a != null ? $"{a.FullName} has got {v.FullName} at last. It was only the skin. {v.Name} was already some steps away, pink and in very good health"
            : $"{v.FullName} was ill and full of holes. It took all of that off, left it on {FloorText(FloorOf(v.Y))} and went on without it");
    }

    /// <summary>True if there was somebody to point at.</summary>
    private bool PointAtOther(Creature v, Creature a)
    {
        Creature? other = null;
        foreach (var o in Around(v, 4))
            if (o != a && !o.Hidden && o.EvolvingTo == null && o.Person is not { Job: not "" } && o.Species.LineageIndex != a.Species.LineageIndex && !o.Species.Untouchable && o.SealedUntil == 0 && o.Captor == null && Hostile(a, o) && CanSee(a.X, a.Y, o.X, o.Y)
                && (other == null || Dist(o, v) < Dist(other, v))) other = o;
        if (other == null) return false;
        Used(v, SkillRule.NotMe, 5);
        PartWays(a, v, 150);
        SetGoal(a, Goal.Hunt);
        a.Target = other;
        Remember(other, v, -0.35, Cause.PointedAt);
        other.Log(TickCount, $"Stood beside {v.Name}. {v.Name} pointed");
        Tell(v, SkillRule.NotMe, Pun([$"{a.FullName} was about to finish {v.FullName}, and suddenly found {other.FullName} much more interesting. {other.Name} had only been standing there",
            $"{v.FullName} has looked at {a.FullName}, then at {other.FullName}, then at {a.FullName} again. It was understood"]));
        return true;
    }

    /// <summary>Food or treasure for a life. True if the offer was accepted.</summary>
    private bool BuyLife(Creature v, Creature a)
    {
        if (a.Species.HatesLiving || a.Species.Undead || a.IsGuardian || a.Mind < 4 || a.Duel != null || v.Duel != null || FeelingFor(a, v) <= Hatred && a.Memories.Exists(m => m.Id == v.Id && m.Cause == Cause.KilledKin)) return false;
        string price = "";
        if (v.Person is { Gold: >= 10 } p) price = $"{Math.Floor(p.Gold):0} gold";
        else if (v.Items.Where(i => i.Condition > 0 && i.Name == "").MinBy(i => i.Worth) is { } thing) price = A(thing.FullName);
        else if (v.Bag.Values.Sum() >= 3) price = "a full bag";
        else if (v.Energy > v.MaxEnergy * 0.4 && a.Energy < a.MaxEnergy * 0.8) price = $"{Its(v)} dinner";
        if (price == "") return false;
        Used(v, SkillRule.BuyMyLife, 7);
        if (!Rng.Chance(0.8)) { v.Log(TickCount, $"Offered {a.Name} {price} for its life. {a.Name} wanted both"); return false; }
        if (v.Person is { Gold: >= 10 } rich)
        {
            if (a.Person != null) a.Person.Gold += Math.Floor(rich.Gold); else if (Town != null) Town.Gold += Math.Floor(rich.Gold); // sooner or later it is found and spent
            rich.Gold -= Math.Floor(rich.Gold);
        }
        else if (v.Items.Where(i => i.Condition > 0 && i.Name == "").MinBy(i => i.Worth) is { } thing)
        {
            v.Items.Remove(thing);
            Renew(v);
            thing.Log(TickCount, $"Bought the life of {v.FullName}");
            if (Wants(a, thing)) Equip(a, thing, "Received as ransom"); else Drop(thing, a.X, a.Y);
        }
        else if (v.Bag.Values.Sum() >= 3)
        {
            if (a.Species.UsesItems) foreach (var (id, count) in v.Bag) Collect(a, id, count); else Eat(a, a.MaxEnergy * 0.5);
            v.Bag.Clear();
        }
        else
        {
            v.Energy *= 0.4;
            Eat(a, a.MaxEnergy * 0.5);
        }
        PartWays(a, v, 300);
        a.Feeding = false;
        Remember(a, v, 0.4, Cause.Traded);
        a.Log(TickCount, $"Let {v.Name} go for {price}");
        Tell(v, SkillRule.BuyMyLife, $"{a.FullName} had {v.FullName} on the ground. {v.Name} offered {price}. {a.Name} thought about it, took it and left");
        return true;
    }

    private void StandGround(Creature c, Creature enemy)
    {
        Used(c, SkillRule.RearGuard, 6);
        StateOf(c).StandUntil = TickCount + 150;
        c.Hp = Math.Max(c.Hp, c.MaxHp * 0.5); // the wounds have to wait
        c.Poison = 0;
        SetGoal(c, Goal.Fight);
        c.Target = enemy;
        int behind = 0;
        foreach (var o in Around(c, 12))
        {
            if (Close(c, o)) { if (o.Goal is Goal.Flee or Goal.Hide || o.Person != null) { behind++; o.Log(TickCount, $"Ran, and {c.Name} stayed behind"); Remember(o, c, 0.4, Cause.Saved, enemy.Name); } }
            else if (o.Target != null && Close(c, o.Target) && o.Goal is Goal.Hunt or Goal.Fight) o.Target = c;
        }
        Show("bless", c.X, c.Y);
        string gone = behind == 1 ? "other was" : "others were";
        Tell(c, SkillRule.RearGuard, Pun([$"{enemy.FullName} came, and all of them ran except {c.FullName}. {It(c).Capital()} stood in the way of {enemy.Name} until the {gone} gone",
            $"Somebody had to be last when {enemy.FullName} came. {c.FullName} had already turned round when the {gone} still asking who",
            $"{c.FullName} has told the {(behind == 1 ? "other" : "others")} to go ahead, and has waited for {enemy.FullName}. {It(c).Capital()} said that it would not take long"]));
    }

    /// <summary>Fills what lies between the two, from the narrowest spot on. The last way between two parts of a floor always stays open.</summary>
    private void CloseBehind(Creature c, Creature enemy)
    {
        var spots = new List<(int Tile, int Walls)>();
        for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int x = c.X + dx, y = c.Y + dy;
                if (!Open(x, y) || FloorOf(y) != FloorOf(c.Y) || Dist(x, y, enemy.X, enemy.Y) >= Dist(c, enemy) || PlaceAt(y * W + x) != null || IsEdge(x, y % FloorHeight)) continue;
                int walls = 0;
                foreach (var (ax, ay) in Dirs) if (Rock[(y + ay) * W + x + ax]) walls++;
                if (walls >= 3) spots.Add((y * W + x, walls));
            }
        if (spots.Count == 0 || InTown(c)) return;
        Used(c, SkillRule.CloseTheDoor, 8); // also if it does not work: looking for a place is slow work
        RuleUses[nameof(SkillRule.CloseTheDoor)]--;
        var used = Occupied();
        var filled = new HashSet<int>();
        int first = -1;
        foreach (var (tile, _) in spots.OrderByDescending(s => s.Walls).ThenBy(s => s.Tile).Take(9))
        {
            if (filled.Count >= 4 || first >= 0 && Dist(tile % W, tile / W, first % W, first / W) > 2 || !CanFill(tile, used)) continue;
            FillUp(tile);
            filled.Add(tile);
            if (first < 0) first = tile;
        }
        if (filled.Count == 0) return;
        RuleUses[nameof(SkillRule.CloseTheDoor)]++;
        AfterFilling(filled);
        Show("quake", first % W, first / W);
        enemy.Log(TickCount, $"Followed {c.Name} around a corner. There was no corner any more");
        Tell(c, SkillRule.CloseTheDoor, $"{enemy.FullName} was right behind {c.FullName} on {FloorText(FloorOf(c.Y))}. {Pun(["Then there was rock between them that had not been there before", "Then there was a wall, still a little warm", "The passage has decided to be a wall", "Now there is a very good reason to go another way"])}. {enemy.Name} {Pun(["knocked, once", "looked at it for a while", "put an ear to it and heard laughing", "went the long way round", "will tell everyone that it was a different corridor"])}");
    }

    // ---- Calling ----

    private void CallChildren(Creature v, Creature a)
    {
        Used(v, SkillRule.MothersCall, 20);
        int called = 0, far = 0;
        Creature? best = null;
        foreach (var o in Creatures.Where(o => o.Alive && (o.MotherId == v.Id || o.FatherId == v.Id) && o != a && o.Adult && (AtLiberty(o) || o.Alive && Dist(o, v) <= 12 && o.EvolvingTo == null && o.SealedUntil == 0 && o.Captor == null && o.Duel == null && !o.Species.Rooted)).OrderByDescending(o => o.Threat0).ThenBy(o => o.Id).Take(8).ToList())
        {
            if (Dist(o, v) > 6) { Put(o, Beside(v.X, v.Y)); far++; }
            LeaveBurrow(o);
            called++;
            best ??= o;
            o.LastAttacker = a;
            o.LastHurt = TickCount;
            SetGoal(o, Goal.Fight);
            o.Target = a;
            o.Log(TickCount, $"Heard {v.Name} call, and was there");
        }
        if (best == null) { v.Log(TickCount, "Called its children. Nobody was left to come"); return; }
        Show("levelup", v.X, v.Y);
        string who = best.Name.Contains(best.Species.Name) ? best.FullName : best.Species != v.Species ? $"{best.FullName}, {A(best.Kind.ToLowerInvariant())}" : $"{best.FullName}, level {best.TotalLevel}";
        Tell(v, SkillRule.MothersCall, $"{v.FullName}, {A(v.Kind.ToLowerInvariant())}, has called for {Its(v)} children, with {a.FullName} already above {(v.Person != null ? "them" : "it")}. {(called == 1 ? $"One came: {who}" : $"{Number(called).Capital()} came, and the first of them was {who}")}");
    }

    /// <summary>Fetches somebody out of the middle of a meal, anywhere in the dungeon.</summary>
    private void CallAnybody(Creature v, Creature a)
    {
        if (InTown(v) || !Ready(v, SkillRule.WrongNumber)) return;
        for (int i = 0; i < 40; i++)
        {
            var o = Rng.Pick(Creatures);
            if (o == v || o == a || !o.Adult || !AtLiberty(o) || o.RuleState is { BackTick: > 0 } || Dist(o, v) < 25 || o.Species.Tier == 0 && i < 20 || o.Threat0 > v.Threat0 * 8 + 40) continue;
            Used(v, SkillRule.WrongNumber, 7);
            var state = StateOf(o);
            string from = FloorText(FloorOf(o.Y));
            string doing = o.Goal switch { Goal.Rest => "asleep", Goal.Graze or Goal.Scavenge => "in the middle of its dinner", Goal.Hunt or Goal.Fight => "winning a fight", Goal.SeekMate => "on its way to somebody", _ => "thinking about something else" };
            (state.BackTile, state.BackTick, state.CallerId) = (o.Y * W + o.X, TickCount + Def.TicksPerDay / 2, v.Id);
            Put(o, Beside(v.X, v.Y));
            // It is angry, and there are two whom it could mean.
            var guilty = Rng.Chance(0.65) || o.Species.LineageIndex == v.Species.LineageIndex ? a : v;
            if (guilty.Species.LineageIndex == o.Species.LineageIndex) guilty = guilty == a ? v : a;
            (o.LastAttacker, o.LastHurt) = (guilty, TickCount);
            SetGoal(o, Goal.Fight);
            o.Target = guilty;
            Remember(o, v, -0.4, Cause.Called);
            o.Log(TickCount, $"Was {doing} on {from}. Then there was light, and {v.Name} said \"Finally\"");
            Tell(v, SkillRule.WrongNumber, $"{v.FullName} has called for help. {o.FullName}{(o.Name.Contains(o.Species.Name) ? "" : $", {A(o.Kind.ToLowerInvariant())}")} from {from}{(o.Name.Contains(o.Species.Name) ? "" : ",")} appeared. {o.Name} had been {doing}, and {(guilty == a ? $"took it out on {a.Name}" : $"was in no doubt whose fault it was")}");
            return;
        }
    }

    private void GoBackHome(Creature c, RuleState state)
    {
        state.BackTick = 0;
        if (!AtLiberty(c)) return; // it has found something better to do here
        int tile = state.BackTile;
        if (tile < 0 || tile >= Rock.Length || Rock[tile]) tile = RandomOpen(FloorOf(Math.Clamp(tile / W, 0, H - 1)));
        Put(c, tile);
        c.Log(TickCount, "Is back at home. The dinner is cold");
    }

    private bool CallYoungerSelf(Creature v, Creature a)
    {
        if (v.Person != null || v.FormerForms.Count == 0 || InTown(v) || v.Bond != Bond.None && v.Master != null) return false;
        string form = v.FormerForms.FindLast(f => f != v.Species.Name) ?? "";
        var kind = Content.Species.Find(s => s.Name == form && s.Lineage == v.Species.Lineage && s.Colony == null && s.Caste == "" && !s.OnlyOne && !s.Conceptual && !s.Planar && !s.Rooted && !s.Untouchable && !s.Reborn && !s.Worm && !s.Book);
        if (kind == null) return false;
        Used(v, SkillRule.YoungerSelf, 12);
        var y = Spawn(kind, Beside(v.X, v.Y), special: false, female: v.Female);
        (y.Genes, y.Personality) = (v.Genes, v.Personality);
        y.Personality.Bravery = 0.1;
        y.Name = $"Young {v.Name}";
        y.LifeLog.Clear();
        y.Level = Math.Clamp(3 + v.TotalLevel / 3, 1, y.LevelCap);
        Renew(y);
        (y.Hp, y.Mp, y.Energy) = (y.MaxHp, y.MaxMp, y.MaxEnergy);
        y.LeavesTick = TickCount + Def.TicksPerDay / 2;
        Tie(y, v, Bond.Summoned);
        SetGoal(y, Goal.Fight);
        y.Target = a;
        y.Log(TickCount, $"Was called by {v.FullName}. It has the same eyes");
        v.Log(TickCount, $"Called itself, as {A(form.ToLowerInvariant())}, and had forgotten how small that was");
        Tell(v, SkillRule.YoungerSelf, $"{v.FullName} was losing, and has called {(v.Species.Tier >= 3 ? "somebody from long ago" : "somebody from before")}: itself, when it was still {A(form.ToLowerInvariant())}. {Pun([$"The young one looked at {a.Name}, then at what it was going to become, and was more afraid of the second", "The two of them did not talk. The young one had expected something else", $"The young one asked whether it had been worth it. {a.Name} did not give them the time"])}");
        return true;
    }

    // ---- What a wound teaches ----

    /// <summary>Nobody is almost killed by good digestion.</summary>
    private static bool Hurts(SkillDef def) => def.Active is { Kind: ActiveKind.Bolt or ActiveKind.Blast } || def.Active == null && def.Effects.Keys.Any(s => s is Stat.Damage or Stat.Strength or Stat.Venom or Stat.Acid or Stat.Agility or Stat.Fear);

    private void TakeLesson(Creature v, Creature a)
    {
        var state = v.RuleState;
        if (state is { Scars: >= 3 }) return;
        // Spells leave the clearest marks.
        var lesson = a.Skills.Where(s => s.Def.Rarity < Rarity.Unique && s.Def.Rule == SkillRule.None && Hurts(s.Def) && s.Def.Allowed[v.Species.Index] && !KnowsOrOutgrew(v, s.Def)).OrderByDescending(s => s.Def.Active is { Kind: ActiveKind.Bolt or ActiveKind.Blast } && Dist(a, v) > 1).ThenByDescending(s => s.Def.Rarity).ThenByDescending(s => s.Level).FirstOrDefault();
        if (lesson == null || !Give(v, lesson.Def, SkillSource.Taught)) return;
        Used(v, SkillRule.ScarLesson, 15);
        StateOf(v).Scars++;
        Tell(v, SkillRule.ScarLesson, $"{a.FullName} has almost killed {v.FullName} with {lesson.Def.Name}. {v.Name} has a scar from it, and {(v.Person != null ? "know" : "knows")} now how it is done");
    }

    // ---- Beside the dead ----

    /// <summary>A few steps towards something. The next beat goes on from there.</summary>
    private void GoBeside(Creature c, int x, int y) { SetGoal(c, Goal.Wander); (c.GoalX, c.GoalY) = (x, y); }

    private bool SpeakForTheDead(Creature c)
    {
        foreach (var k in _corpsesByFloor[FloorOf(c.Y)])
        {
            int far = Dist(c.X, c.Y, k.X, k.Y);
            if (k.Rests || far > 9 || k.Energy <= 0 || k.Body == c || !k.Body.Notable && k.Body.Person == null || k.Body.Person != null != (c.Person != null) || k.Body.Species.LineageIndex != c.Species.LineageIndex || !CanSee(c.X, c.Y, k.X, k.Y)) continue;
            if (far > 2) { GoBeside(c, k.X, k.Y); return true; }
            Used(c, SkillRule.Eulogy, 6);
            k.Rests = true;
            var dead = k.Body;
            var knew = dead.Skills.Where(s => s.Source != SkillSource.Species && s.Def.Rarity < Rarity.Unique && s.Def.Learn != null).OrderByDescending(s => s.Level).Take(4).ToList();
            int listeners = 0;
            foreach (var o in Around(c, 8).Append(c))
            {
                if (o != c && !Close(c, o) || o.Hidden) continue;
                if (o != c) listeners++;
                foreach (var s in knew) o.Affinity[s.Def.Id] = Math.Min(1, o.Affinity.GetValueOrDefault(s.Def.Id) + 0.35);
                GainXp(o, 4 + dead.TotalLevel);
                if (o != c) o.Log(TickCount, $"Listened when {c.Name} spoke about {dead.Name}");
            }
            Show("bless", k.X, k.Y);
            Tell(c, SkillRule.Eulogy, listeners == 0 ? $"{c.FullName} has spoken for {dead.FullName}. Nobody was there to hear it. {(c.Person != null ? "They" : "It")} did not make it any shorter"
                : $"{c.FullName} has spoken for {dead.FullName}, and {(listeners == 1 ? "one listened" : $"{Number(listeners)} listened")}. {WhatWasSaid(dead)}. {dead.Name} will not get up again");
            return true;
        }
        return false;
    }

    private string WhatWasSaid(Creature dead) => dead.Kills >= 15 ? $"The {dead.Kills} kills were left out" : dead.Children >= 5 ? $"Nobody could remember the names of all {dead.Children} children" : (dead.DeathTick - dead.BirthTick) / (double)Def.TicksPerDay < 25 ? "It was a short speech, because the life had been one"
        : dead.Title != "" ? "The title was mentioned twice" : Pun([$"{dead.Name} had been quiet, it was said, and always there", "It was mostly about food", "Some of it was even true"]);

    private bool TouchTheDead(Creature c)
    {
        if (!Remembers(c)) return false;
        foreach (var k in _corpsesByFloor[FloorOf(c.Y)])
        {
            int far = Dist(c.X, c.Y, k.X, k.Y);
            if (k.KillerId <= 0 || k.KillerId == c.Id || far > 14 || k.Energy <= 0) continue;
            string who = Relation(c, k.Body);
            if (who == "" && (k.Body.Notable || k.Body.TotalLevel >= 3) && k.Body.Species.LineageIndex == c.Species.LineageIndex && c.Person == null) who = "kin";
            if (k.Body.Colony != null || who is "child" or "sibling" && !k.Body.Notable) continue; // see Mourn
            if (who == "" || FeelingFor(c, k.KillerId) <= Hatred || ById(k.KillerId) is not { } killer || !CanSee(c.X, c.Y, k.X, k.Y)) continue;
            if (far > 3) { GoBeside(c, k.X, k.Y); return true; } // it does not have to be exact: nobody stands still for a hundred ticks
            Used(c, SkillRule.LastMemory, 4);
            if (Remember(c, killer, who == "kin" ? -0.75 : -0.95, Cause.KilledKin, $"{who} {k.Body.Name}", 1) is not { } m) return false;
            Show("curse", k.X, k.Y);
            Tell(c, SkillRule.LastMemory, $"{c.FullName} has found the body of {k.Body.FullName}{(who == "kin" ? "" : $", {Its(c)} {who}")}, and put a hand on it. {(c.Person != null ? "They" : "It")} saw {killer.FullName}, from below");
            return true;
        }
        return false;
    }

    private void EatName(Creature c, Corpse k)
    {
        c.Deeds[(int)Deed.NamesEaten]++;
        var dead = k.Body;
        if (!CanUse(c, SkillRule.NameEater) || StateOf(c).NamesEaten >= 6 || dead.Name.Length < 3 || dead.Name.Any(char.IsDigit)) return;
        Used(c, SkillRule.NameEater, 8);
        string bar = new('█', Math.Clamp(dead.Name.Length, 3, 5));
        string Black(string text) => Swap(text, dead, bar);
        for (int i = 0; i < Chronicle.Count; i++) if (Chronicle[i].Text.Contains(dead.Name)) Chronicle[i] = Chronicle[i] with { Text = Black(Chronicle[i].Text) };
        if (Dead.TryGetValue(dead.Id, out var e))
            Dead[dead.Id] = new Epitaph
            {
                Id = e.Id, Name = bar, FullName = bar, Kind = e.Kind, SpeciesId = e.SpeciesId, ClassId = e.ClassId, Level = e.Level, Born = e.Born, Died = e.Died, Where = e.Where, End = e.End, KillerId = e.KillerId, Killer = e.Killer,
                Kills = e.Kills, Children = e.Children, Parents = e.Parents, MotherId = e.MotherId, FatherId = e.FatherId, Life = e.Life.Select(l => (l.Tick, Black(l.Text))).ToList(), Things = e.Things, Weight = e.Weight,
            };
        var state = StateOf(c);
        state.NamesEaten++;
        if (state.NamesEaten <= 6) { Mark(c, SkillRule.NameEater, Stat.Strength, 0.05, 0, bar); Mark(c, SkillRule.NameEater, Stat.Spirit, 0.05, 0, bar); Renew(c); }
        Show("curse", c.X, c.Y);
        c.Log(TickCount, "Ate a name. It cannot say which");
        Tell(c, SkillRule.NameEater, $"{c.FullName} has eaten {bar}, {A(dead.Kind.ToLowerInvariant())}, and the name as well. The chronicle knows that somebody is missing here");
    }

    // ---- Those who stay behind ----

    private void InspireFollowers(Creature c)
    {
        var moved = Around(c, 12).Where(o => (o.Master == c || Close(c, o) && o.TotalLevel < c.TotalLevel) && !(o.RuleState?.Marks.Exists(m => m.Rule == SkillRule.Martyr) ?? false) && !o.Hidden).Take(20).ToList();
        if (moved.Count < 3) return;
        RuleUses[nameof(SkillRule.Martyr)] = RuleUses.GetValueOrDefault(nameof(SkillRule.Martyr)) + 1;
        foreach (var o in moved)
        {
            Mark(o, SkillRule.Martyr, Stat.Strength, 0.12, 0, c.Name);
            Mark(o, SkillRule.Martyr, Stat.Endurance, 0.08, 0, c.Name);
            o.Personality.Bravery = Math.Min(1, o.Personality.Bravery + 0.3);
            Renew(o);
            o.Log(TickCount, $"Saw {c.Name} die, and has not been the same since");
        }
        Show("bless", c.X, c.Y);
        Tell(c, SkillRule.Martyr, $"{c.FullName} has died in front of {(moved.Count >= 13 ? $"{moved.Count}" : Number(moved.Count))} who had always walked behind {(c.Person != null ? "them" : "it")}. There was nobody in front of them any more, and they went on");
    }

    private void ShareLife(Creature c)
    {
        if (c.RuleState is { SharedWith: > 0 }) return;
        var o = c.Master is { Alive: true } m && c.Bond is Bond.Tamed or Bond.Contracted ? m : Creatures.Find(x => x.Alive && x.Master == c && x.Bond is Bond.Tamed or Bond.Contracted);
        if (o == null || o.Master != c && c.Master != o || Dist(c, o) > 10 || o.RuleState is { SharedWith: > 0 }) return;
        Used(c, SkillRule.SharedLife, 40);
        string given = Pass(c, o), taken = Pass(o, c);
        (StateOf(c).SharedWith, StateOf(o).SharedWith) = (o.Id, c.Id);
        Show("tame", c.X, c.Y);
        Tell(c, SkillRule.SharedLife, $"{c.FullName} and {o.FullName} have been together for so long that nobody can say any more who learned what from whom{(given != "" || taken != "" ? $". {(given != "" ? $"{o.Name} knows {given} now" : "")}{(given != "" && taken != "" ? ", and " : "")}{(taken != "" ? $"{c.Name} knows {taken}" : "")}" : "")}. Neither of them should die first");

        string Pass(Creature from, Creature to)
        {
            var s = from.Skills.Where(s => s.Def.Rarity < Rarity.Unique && s.Def.Rule == SkillRule.None && s.Def.Allowed[to.Species.Index] && !KnowsOrOutgrew(to, s.Def)).OrderByDescending(s => s.Def.Rarity).ThenByDescending(s => s.Level).FirstOrDefault();
            return s != null && Give(to, s.Def, SkillSource.Taught, Math.Max(1, s.Level / 2)) ? s.Def.Name : "";
        }
    }

    // ---- Carrying others ----

    /// <summary>Somebody beside the wounded opens its mouth very wide. True if the wounded one is safe.</summary>
    private bool Pocket(Creature a, Creature v)
    {
        // It has to be out again before the day is over.
        if (TickCount % Def.TicksPerDay is 0 or > 360 || v.Pregnant || !AtLiberty(v)) return false;
        foreach (var h in _pockets)
        {
            if (!h.Alive || h == v || h == a || Dist(h, v) > 3 || !Close(h, v) || !Has(h, SkillRule.LivingPocket) || !Ready(h, SkillRule.LivingPocket) || h.EvolvingTo != null || h.Hidden || !h.Adult) continue;
            Used(h, SkillRule.LivingPocket, 5);
            PartWays(a, v, 0);
            LeaveBurrow(v);
            v.Poison = 0;
            SetGoal(v, Goal.Idle);
            v.DeathTick = TickCount; // not dead, only not here
            Note(v);
            StateOf(h).Inside.Add(v);
            Show("summon", h.X, h.Y);
            a.Log(TickCount, $"Had almost got {v.Name}. Then {h.Name} was in the way, and only {h.Name}");
            v.Log(TickCount, $"It is dark in {h.Name}, and quite warm");
            Tell(h, SkillRule.LivingPocket, $"{h.FullName} has swallowed {v.FullName} to save {(v.Person != null ? "them" : "it")} from {a.FullName}, and carries {(v.Person != null ? "them" : "it")} away. {v.Name} had not been asked");
            return true;
        }
        return false;
    }

    private void OpenPocket(Creature h, RuleState state, bool dying)
    {
        long time = TickCount % Def.TicksPerDay;
        bool late = time == 0 || time >= Def.TicksPerDay - 110;
        if (!dying && !late && (TickCount - state.Inside[0].DeathTick < 120 || TickCount - h.LastHurt < 100 || h.Goal is Goal.Flee or Goal.Fight)) return;
        foreach (var v in state.Inside)
        {
            v.DeathTick = -1;
            int tile = Beside(h.X, h.Y);
            (v.X, v.Y, v.PrevX, v.PrevY, v.LastMoveTick, v.LastHurt) = (tile % W, tile / W, tile % W, tile / W, TickCount, -10000);
            v.Hp = Math.Max(v.Hp, v.MaxHp * 0.6);
            v.ShelterUntil = Math.Max(v.ShelterUntil, TickCount + 100);
            v.Log(TickCount, dying ? $"{h.Name} is dead. It climbed out" : $"Is outside again, a little sticky");
            _newborn.Add(v);
            TotalBorn--; // it has been counted before
        }
        state.Inside.Clear();
    }

    // ---- Time ----

    private void FallAsleep(Creature c)
    {
        double years = Rng.Range(1, 3);
        Used(c, SkillRule.LongSleep, (years + 3) * Def.DaysPerYear);
        var state = StateOf(c);
        (state.SleepsSince, state.SleepsUntil) = (TickCount, TickCount + (long)(years * Def.DaysPerYear * Def.TicksPerDay));
        LeaveBurrow(c);
        foreach (var o in Creatures) if (o.Master == c) { o.Log(TickCount, $"{c.Name} has gone to sleep and did not say for how long"); }
        MakeNotable(c, "has gone to sleep, and nobody knows for how long");
        Tell(c, SkillRule.LongSleep, $"There was nothing to eat for {c.FullName} on {FloorText(FloorOf(c.Y))}. It has dug itself in, closed its eyes and decided to wait until things are better");
        SetGoal(c, Goal.Idle);
        c.DeathTick = TickCount; // not dead, only not here
        Note(c);
        _sleepers.Add(c);
    }

    private void WakeUp(Creature c)
    {
        var state = c.RuleState!;
        long away = TickCount - state.SleepsSince;
        c.DeathTick = -1;
        int floor = Math.Clamp(FloorOf(c.Y), FirstDungeonFloor, Floors.Count - 1), tile = c.Y * W + c.X;
        if (tile >= Rock.Length || Rock[tile] || FloorOf(tile / W) != floor) tile = RandomOpen(floor);
        (c.X, c.Y, c.PrevX, c.PrevY, c.LastMoveTick, c.LastHurt) = (tile % W, tile / W, tile % W, tile / W, TickCount, -10000);
        c.LifespanTicks += away; // it has not grown older
        c.BirthDue = -1;
        c.Poison = 0;
        c.Goal = Goal.Idle;
        if (c.Blood != null) c.Blood.Ended = false;
        var friend = c.Memories.Where(m => m.Feeling >= Trust).OrderByDescending(m => m.Feeling).FirstOrDefault();
        int known = Creatures.Count(o => o.Alive && (o.Memories.Exists(m => m.Id == c.Id) || o.BirthTick < state.SleepsSince && o.Species.LineageIndex == c.Species.LineageIndex));
        c.Memories.Clear();
        Renew(c);
        (c.Hp, c.Energy) = (Math.Max(1, c.MaxHp * 0.7), c.MaxEnergy * 0.35);
        c.Feeding = true;
        _newborn.Add(c);
        TotalBorn--;
        Show("rise", c.X, c.Y);
        Record(News("rule woke", 3), $"{c.FullName} has woken up on {FloorText(floor)}, after {TextTools.Counted((int)Math.Max(1, away / Def.TicksPerDay), "day")}. {(friend != null ? $"It asked for {friend.Name}. " : "")}{(known == 0 ? "Nobody here has ever heard the name" : known == 1 ? "One old face looked at it twice" : "A few of the old ones looked at it twice, and said nothing")}", c);
    }

    private void FeelTheFloor(Creature c)
    {
        var marks = StateOf(c).Marks;
        double wanted = FloorOf(c.Y) == c.HomeFloor ? 1 : -1;
        if (marks.Find(m => m.Rule == SkillRule.EveryStone && m.Stat == Stat.Agility) is { } old && old.Value * wanted > 0) return;
        bool first = !marks.Exists(m => m.Rule == SkillRule.EveryStone);
        marks.RemoveAll(m => m.Rule == SkillRule.EveryStone);
        Mark(c, SkillRule.EveryStone, Stat.Agility, wanted > 0 ? 0.25 : -0.2);
        Mark(c, SkillRule.EveryStone, Stat.Strength, wanted > 0 ? 0.12 : -0.15);
        Mark(c, SkillRule.EveryStone, Stat.Dodge, wanted > 0 ? 0.06 : -0.06);
        Mark(c, SkillRule.EveryStone, Stat.TrapSense, wanted > 0 ? 0.5 : -0.2);
        Renew(c);
        if (first && wanted > 0 || !Ready(c, SkillRule.EveryStone)) return;
        Used(c, SkillRule.EveryStone, 10);
        if (wanted < 0) Tell(c, SkillRule.EveryStone, $"{c.FullName} knew every stone on {FloorText(c.HomeFloor)}, and has left it. On {FloorText(FloorOf(c.Y))} it has walked into a wall twice");
        else c.Log(TickCount, "Is home again, and stands up straighter");
    }

    // ---- The System ----

    /// <summary>Only for somebody who is beaten, understands what is being said, and says please.</summary>
    private void OfferLoan(Creature a, Creature v)
    {
        if (v.Species.Undead || v.Colony != null || v.IsGuardian || a.Threat0 < v.Threat0 || Has(v, SkillRule.BorrowedLevels) || v.Species.Untouchable || !Rng.Chance(0.006) || RuleSkill(SkillRule.BorrowedLevels) is not { } def || !Give(v, def, SkillSource.Granted)) return;
        Announce(v, def, "begged, and was offered");
        Borrow(v);
    }

    private const int Lent = 10, TakenBack = 15;

    private void Borrow(Creature v)
    {
        Used(v, SkillRule.BorrowedLevels, 3.0 * Def.DaysPerYear);
        var state = StateOf(v);
        (state.Loan, state.LoanDue) = (Lent, TickCount + (long)Def.DaysPerYear * Def.TicksPerDay);
        v.LevelCap += Lent;
        v.Level += Lent;
        Renew(v);
        v.Hp = Math.Max(v.Hp, v.MaxHp * 0.6);
        Show("levelup", v.X, v.Y);
        Tell(v, SkillRule.BorrowedLevels, $"{v.FullName} lay on the ground and begged. The System has lent {(v.Person != null ? "them" : "it")} ten levels. It wants fifteen back, in one year, and it has written down the hour");
    }

    private void PayBack(Creature c, RuleState state)
    {
        (state.Loan, state.LoanDue) = (0, 0);
        int taken = Math.Min(TakenBack, c.Level - 1);
        c.Level -= taken;
        c.LevelCap = Math.Max(Math.Max(c.Level, 5), c.LevelCap - Lent);
        // What is not there in levels is taken from what earlier levels have left behind.
        c.Legacy = Math.Max(Math.Min(c.Legacy, 0), c.Legacy - 0.05 * (TakenBack - taken));
        c.Xp = 0;
        Renew(c);
        Show("curse", c.X, c.Y);
        Tell(c, SkillRule.BorrowedLevels, $"The year is over. The System has come to {c.FullName} and taken fifteen levels, on the hour. {(taken < TakenBack ? "There were not that many, so it took something else as well" : "It said thank you")}");
    }

    private void LineGrowsThin(Bloodline b)
    {
        if (RuleSkill(SkillRule.LastOfTheLine) is not { } def) return;
        foreach (var c in Creatures)
        {
            if (!c.Alive || c.Blood != b || c.BloodStage <= 0 || c.Species.Undead || Has(c, SkillRule.LastOfTheLine) || !Give(c, def, SkillSource.Granted)) continue;
            Announce(c, def, "feels the family getting smaller, and has");
            CountTheLine(c);
        }
    }

    private void CountTheLine(Creature c)
    {
        int living = c.Blood?.Living ?? 0;
        var state = StateOf(c);
        if (living == state.LineLeft) return;
        bool fewer = state.LineLeft > 0 && living < state.LineLeft && living > 0;
        bool told = state.LineTold > 0 && living >= state.LineTold;
        state.LineLeft = living;
        state.Marks.RemoveAll(m => m.Rule == SkillRule.LastOfTheLine);
        if (living > 0)
        {
            double share = Math.Min(0.6, 1.0 / living);
            Mark(c, SkillRule.LastOfTheLine, Stat.Strength, share);
            Mark(c, SkillRule.LastOfTheLine, Stat.Endurance, share * 0.6);
            Mark(c, SkillRule.LastOfTheLine, Stat.Magic, share);
        }
        Renew(c);
        if (told || living > 3 || !fewer && living > 1 || !Ready(c, SkillRule.LastOfTheLine)) return;
        Used(c, SkillRule.LastOfTheLine, 4);
        state.LineTold = living; // each number only once
        Tell(c, SkillRule.LastOfTheLine, living == 1 ? $"{c.FullName} is the last of {c.Blood!.Name}. All the strength of the family has come to it. It would have liked to give some back" : $"{Number(living).Capital()} are left of {c.Blood!.Name}. {c.FullName} has woken up stronger than yesterday, and knows what that means");
    }

    private bool SwapSouls(Creature v, Creature a)
    {
        bool Fits(Creature c) => c.Alive && c.Adult && (c.Person is { Job: "", Resident: false } || c.Person == null) && c.Colony == null && !c.IsGuardian && !c.IsKeeper && c.Duel == null && c.Captor == null && c.Prisoner == null && c.Raid == null && c.Shop == null && c.SealedUntil == 0
            && c.Oath == null && c.Guest == null && c.Contract == null && c.Master == null && c.Mask == null && c.Concept == null && !c.Species.Undead && !c.Species.OnlyOne && !c.Species.Untouchable && !c.Species.Reborn && !c.Species.Book && !c.Species.Rooted && CrownHolder != c && DemonLord != c && Rival?.Body != c;
        if (!Fits(v) || !Fits(a) || a.Species.LineageIndex == v.Species.LineageIndex) return false;
        Used(v, SkillRule.SoulSwap, 1);
        v.Skills.RemoveAll(s => s.Def.Rule == SkillRule.SoulSwap);
        v.Hp = 0.1;
        Renew(v);
        MakeNotable(v, "has done something that nobody has done before");
        MakeNotable(a, "has lost something important");
        var (low, high) = (v.Kind.ToLowerInvariant(), a.Kind.ToLowerInvariant());
        var party = a.Person?.Party;
        // The bodies stay where they are, with their skills, their children and their debts. Everything that says "I" moves.
        (v.Name, a.Name) = (a.Name, v.Name);
        (v.Title, a.Title) = (a.Title, v.Title);
        (v.Personality, a.Personality) = (a.Personality, v.Personality);
        Swap(v.Memories, a.Memories);
        Swap(v.LifeLog, a.LifeLog);
        foreach (var m in v.Memories) if (m.Id == v.Id) Turn(m, a.Id, a.FullName);
        foreach (var m in a.Memories) if (m.Id == a.Id) Turn(m, v.Id, v.FullName);
        v.Hp = Math.Max(1, v.MaxHp * 0.4);
        PartWays(a, v, 300);
        a.ShelterUntil = Math.Max(a.ShelterUntil, TickCount + 100);
        v.Log(TickCount, $"Looked down at itself. It was {A(low)}");
        if (party != null) foreach (var m in party.Members) if (m != a) m.Log(TickCount, $"{v.Name} is called {a.Name} now, and holds the spoon in a strange way");
        Show("curse", v.X, v.Y);
        Show("bless", a.X, a.Y);
        Tell(a, SkillRule.SoulSwap, $"{a.FullName}, {A(low)}, was dying under the hands of {v.FullName}, and has changed places. {a.Name} has the body of {A(high)} now. {v.Name} has {A(low)}, and a great deal to explain");
        return true;

        static void Swap<T>(List<T> x, List<T> y) { var keep = x.ToList(); x.Clear(); x.AddRange(y); y.Clear(); y.AddRange(keep); }
        static void Turn(Memory m, int id, string name) { m.Id = id; m.Name = name; }
    }

    private void ForgetOne(Creature c)
    {
        var worst = c.Skills.Where(s => s.Source is SkillSource.Learned or SkillSource.Absorbed or SkillSource.Remembered or SkillSource.Merged && s.Def.Rule == SkillRule.None && s.Def.Rarity < Rarity.Epic).OrderBy(s => s.Def.Rarity).ThenBy(s => s.Level).ThenBy(s => s.Def.Id, StringComparer.Ordinal).FirstOrDefault();
        if (worst == null) return;
        Used(c, SkillRule.MakeRoom, 60);
        c.Skills.Remove(worst);
        var state = StateOf(c);
        state.Forgotten.Add(worst.Def.Id);
        state.Eager = true;
        Renew(c);
        if (_told.GetValueOrDefault("rule MakeRoom") >= 2) { c.Log(TickCount, $"Has forgotten {worst.Def.Name}, on purpose. There is room now"); return; }
        Tell(c, SkillRule.MakeRoom, $"{c.FullName} has forgotten {worst.Def.Name}, on purpose, after thinking about it for a day. There is room now");
    }

    private void JoinWeapons(Creature c)
    {
        if (!c.Species.UsesItems || c.Equipped(ItemSlot.Weapon) is not { Name: not "" } one || one.Name.Contains(" and ")) return;
        Item? two = c.Person?.Spares.Find(Fits);
        if (two != null) c.Person!.Spares.Remove(two);
        else if (LooseItems.Find(l => Fits(l.Item) && Dist(l.X, l.Y, c.X, c.Y) <= 8) is { } lying) { two = lying.Item; LooseItems.Remove(lying); }
        else if (_corpsesByFloor[FloorOf(c.Y)].Find(k => k.Items.Exists(Fits) && Dist(k.X, k.Y, c.X, c.Y) <= 8) is { } k) { two = k.Items.Find(Fits); k.Items.Remove(two!); }
        if (two == null) return;
        Used(c, SkillRule.JoinTwoLegends, 10);
        var better = Suits(c, two.Def) && two.Def.Value > one.Def.Value ? two.Def : one.Def;
        var both = new Item
        {
            Def = better, Name = $"{one.Name} and {two.Name}", Quality = Math.Round(Math.Min(2.2, Math.Max(one.Quality, two.Quality) + 0.25), 2), Kills = one.Kills + two.Kills, Owners = one.Owners + two.Owners,
            LastOwner = two.LastOwner != "" ? two.LastOwner : one.LastOwner, Awake = one.Awake || two.Awake, Hungry = one.Hungry || two.Hungry, MakerId = c.Id,
        };
        both.Enchantments.AddRange(one.Enchantments.Concat(two.Enchantments).DistinctBy(e => e.Id).Take(3));
        both.History.AddRange(one.History.Concat(two.History).OrderBy(h => h.Tick).TakeLast(28));
        both.Log(TickCount, $"Forged into one by {c.FullName}");
        c.Items.Remove(one);
        c.Items.Add(both);
        c.Deeds[(int)Deed.ItemsCrafted]++;
        Renew(c);
        Show("burst", c.X, c.Y);
        Tell(c, SkillRule.JoinTwoLegends, $"{c.FullName} has laid {one.Name} and {two.Name} into the same fire. What came out is one {better.Name.ToLowerInvariant()} with {both.Kills} kills. It answers to both names, and does not agree with itself");

        bool Fits(Item i) => i != one && i.Name != "" && i.Def.Slot == ItemSlot.Weapon && !i.Name.Contains(" and ");
    }

    // ---- The leash ----

    private void TurnTheLeash(Creature c)
    {
        var state = StateOf(c);
        bool leads = c.Bond is Bond.Tamed or Bond.Contracted && c.Master is { Alive: true } m && c.Mind > m.Mind;
        if (leads == state.Leads) return;
        state.Leads = leads;
        if (!leads) return;
        StateOf(c.Master!).LedBy = c.Id;
        if (!Ready(c, SkillRule.ReverseLeash)) return; // it changes sides now and then, but only the first time is worth a word
        Used(c, SkillRule.ReverseLeash, Def.DaysPerYear);
        Tell(c, SkillRule.ReverseLeash, $"{c.Master!.FullName} still says that {c.FullName} follows {(c.Master.Person != null ? "them" : "it")}. {Pun(["The tracks on the ground tell it the other way round", $"{c.Name} has chosen the way, the pace and the time for lunch", $"{c.Name} looks back now and then, to see whether everybody is still there"])}");
    }

    /// <summary>A companion that leads does what it wants.</summary>
    private bool OffTheLeash(Creature c) => c.RuleState is { Leads: true } && Has(c, SkillRule.ReverseLeash) && !InTown(c) && c.Master is { } m && !InTown(m);

    private bool FollowTheLeash(Creature c, RuleState state)
    {
        if (ById(state.LedBy) is not { RuleState.Leads: true } o || o.Master != c) { state.LedBy = 0; return false; }
        if (InTown(c) || InTown(o) || c.Person != null && c.Person.Party is not { State: PartyState.Hunting } || c.Hp < c.MaxHp * 0.5 || c.Goal is Goal.Fight or Goal.Hunt || FloorOf(o.Y) != FloorOf(c.Y)) return false;
        if (o.Goal is Goal.Fight or Goal.Hunt && o.Target is { Alive: true, Hidden: false } t && t != c && Dist(c, t) <= c.Sight && t.Species.LineageIndex != c.Species.LineageIndex) { SetGoal(c, Goal.Fight); c.Target = t; return true; }
        return Dist(c, o) > 5 && TravelTo(c, o.X, o.Y, 40000);
    }
}
