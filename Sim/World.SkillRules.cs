namespace IsekaiSim;

/// <summary>
/// Skills that change what happens instead of a number. The world calls in here at a few places, all marked with "skill rules":
/// a blow (RuleBlow), a wound (LastChance), running away (RuleFlee), a death (RuleDeath), every hundred ticks (RuleBeat) and every evening (RuleDay).
/// Whether somebody has a rule at all is one comparison with Creature.Rules. What the rules do to somebody is in World.SkillRules.Acts.cs.
/// </summary>
public sealed partial class World
{
    /// <summary>How often each rule has been used in this world.</summary>
    public Dictionary<string, int> RuleUses { get; } = [];
    /// <summary>Those who sleep somewhere below until the world has forgotten them.</summary>
    private readonly List<Creature> _sleepers = [];
    /// <summary>The last spell that was cast in every corner of the dungeon, and by whom.</summary>
    private readonly Dictionary<int, (SkillDef Spell, int Id, string Name)> _lastSpells = [];
    /// <summary>Smiths whose weapons spare them. It holds after their death, for the children.</summary>
    private readonly HashSet<int> _makers = [];
    private int _wordKnown;
    /// <summary>Those who matter to others only because they stand beside them. Looked up every 25 ticks, because hardly anybody does.</summary>
    private readonly List<Creature> _deadAir = [], _pockets = [];
    private void FindNearRules()
    {
        _deadAir.Clear();
        _pockets.Clear();
        foreach (var c in Creatures) if ((c.Rules & NearRules) != 0) (Has(c, SkillRule.DeadAir) ? _deadAir : _pockets).Add(c);
    }

    internal const ulong NearRules = 1UL << (int)SkillRule.DeadAir | 1UL << (int)SkillRule.LivingPocket, SeeingRules = 1UL << (int)SkillRule.WrongAppraisal | 1UL << (int)SkillRule.GrandmothersLook,
        UnseenRules = 1UL << (int)SkillRule.SideCharacter | 1UL << (int)SkillRule.GrandmothersLook;
    private static bool Has(Creature c, SkillRule r) => (c.Rules & 1UL << (int)r) != 0;

    private bool Ready(Creature c, SkillRule r) => c.RuleState == null || !c.RuleState.Ready.TryGetValue((int)r, out long at) || TickCount >= at;
    private bool CanUse(Creature c, SkillRule r) => Has(c, r) && Ready(c, r);
    private static RuleState StateOf(Creature c) => c.RuleState ??= new RuleState();

    /// <summary>It has been used and needs a rest, a shorter one for a higher level.</summary>
    private void Used(Creature c, SkillRule r, double days)
    {
        int level = 1;
        foreach (var s in c.Skills) if (s.Def.Rule == r) level = Math.Max(level, s.Level);
        StateOf(c).Ready[(int)r] = TickCount + (long)(days * (1.05 - 0.05 * level) * Def.TicksPerDay);
        RuleUses[r.ToString()] = RuleUses.GetValueOrDefault(r.ToString()) + 1;
    }

    /// <summary>The first two times in a world everybody hears about it. Later it is only noted.</summary>
    private void Tell(Creature c, SkillRule r, string text)
    {
        _aboutRule = true;
        Record(News($"rule {r}", 2, Importance.Major, c.Notable ? Importance.Normal : Importance.Minor), text, c);
        _aboutRule = false;
        RuleTold?.Invoke(r, text);
    }
    /// <summary>The sentence that is being written is about a rule of a skill. It is lovely once.</summary>
    [NotSaved] private bool _aboutRule;
    /// <summary>For tests and simulations: hears every sentence about a rule.</summary>
    [field: NotSaved] public Action<SkillRule, string>? RuleTold { get; set; }

    private void Mark(Creature c, SkillRule r, Stat stat, double value, double days = 0, string from = "") =>
        StateOf(c).Marks.Add(new RuleMark { Rule = r, Stat = stat, Value = value, Until = days > 0 ? TickCount + (long)(days * Def.TicksPerDay) : 0, From = from });

    private static string It(Creature c) => c.Person != null ? "they" : "it";
    private static string Its(Creature c) => c.Person != null ? "their" : "its";
    private Creature? ById(int id) => id <= 0 ? null : Creatures.Find(c => c.Id == id && c.Alive);

    /// <summary>Belongs to nobody and nothing, so it can be moved or taken out of the world for a while.</summary>
    private bool AtLiberty(Creature c) => c.Alive && c.Person == null && c.Colony == null && !c.IsGuardian && !c.IsKeeper && c.Duel == null && c.Captor == null && c.Prisoner == null && c.Raid == null && c.Shop == null
        && c.SealedUntil == 0 && c.EvolvingTo == null && c.Oath == null && c.Guest == null && c.Contract == null && c.Bond == Bond.None && c.Master == null && Rival?.Body != c && CrownHolder != c && DemonLord != c && !InTown(c)
        && !(c.Species.Untouchable || c.Species.Rooted || c.Species.Worm || c.Species.Book || c.Species.TakesToll || c.Species.Collects || c.Species.Reborn || c.Species.Vermin || c.Species.OnlyOne || c.Species.BoundToMana > 0);

    /// <summary>All others within some steps. Only while creatures act, because it uses the working memory of the tick.</summary>
    private List<Creature> Around(Creature c, int radius)
    {
        var found = new List<Creature>();
        for (int by = Math.Max(0, (c.Y - radius) / BucketSize); by <= Math.Min(_bh - 1, (c.Y + radius) / BucketSize); by++)
            for (int i = _bucketStart[by * _bw + Math.Max(0, (c.X - radius) / BucketSize)], end = _bucketStart[by * _bw + Math.Min(_bw - 1, (c.X + radius) / BucketSize) + 1]; i < end; i++)
                if (_spots[i] is { Alive: true } o && o != c && Dist(o, c) <= radius) found.Add(o);
        return found;
    }

    /// <summary>One of its own: the same party for people, the same kind for everybody else, and companions.</summary>
    private static bool Close(Creature c, Creature o) => c.Person != null && o.Person != null ? c.Person.Party != null && c.Person.Party == o.Person.Party
        : c.Species.LineageIndex == o.Species.LineageIndex && c.Person == null && o.Person == null || o.Master == c || c.Master == o;

    /// <summary>An open tile beside another one, never one behind a wall.</summary>
    private int Beside(int x, int y)
    {
        int first = y * W + x;
        for (int i = 0; i < 24; i++)
        {
            int nx = x + Rng.Between(-3, 3), ny = y + Rng.Between(-3, 3);
            if (Open(nx, ny) && FloorOf(ny) == FloorOf(y) && (nx, ny) != (x, y) && _link[ny * W + nx] == 0 && CanSee(x, y, nx, ny)) return ny * W + nx;
        }
        return first;
    }

    private void Put(Creature c, int tile)
    {
        LeaveBurrow(c);
        (c.X, c.Y, c.PrevX, c.PrevY, c.LastMoveTick) = (tile % W, tile / W, tile % W, tile / W, TickCount);
        c.Floor = FloorOf(c.Y);
        SetGoal(c, Goal.Idle);
        c.Path = null;
        Note(c);
        Show("summon", c.X, c.Y);
    }

    /// <summary>The fight between two is over, as far as they are concerned.</summary>
    private void PartWays(Creature a, Creature v, int ticks)
    {
        foreach (var (c, o) in new[] { (a, v), (v, a) })
        {
            if (c.Target == o) { c.Target = null; if (c.Goal is Goal.Fight or Goal.Hunt or Goal.Flee) c.Goal = Goal.Idle; }
            if (c.LastAttacker == o) c.LastAttacker = null;
        }
        v.ShelterUntil = Math.Max(v.ShelterUntil, TickCount + ticks); // looked over by all who have not started yet
    }

    /// <summary>Skill rules that need no reason except time: called every hundred ticks for whoever has a rule or carries the mark of one.</summary>
    private void RuleBeat(Creature c)
    {
        if (c.RuleState is { } state)
        {
            if (state.Marks.Count > 0 && state.Marks.RemoveAll(m => m.Until > 0 && TickCount >= m.Until) > 0) Renew(c);
            if (state.LoanDue > 0 && TickCount >= state.LoanDue) PayBack(c, state);
            if (state.BackTick > 0 && TickCount >= state.BackTick) GoBackHome(c, state);
            if (state.Inside.Count > 0) OpenPocket(c, state, false);
        }
        if (c.Rules == 0) return;
        if (Has(c, SkillRule.EveryStone)) FeelTheFloor(c);
        if (CanUse(c, SkillRule.ShedSkin) && c.Hp < c.MaxHp * 0.25) { ShedSkin(c, null); return; } // poison and hunger count as well
        if (CanUse(c, SkillRule.LongSleep) && c.Energy <= 0 && c.Hp < c.MaxHp * 0.6 && !c.Pregnant && AtLiberty(c)) { FallAsleep(c); return; }
        if (CanUse(c, SkillRule.MakeRoom) && c.SlotsUsed >= c.Slots) ForgetOne(c);
        if (TickCount - c.LastHurt < 60 || c.Hidden || c.Goal is Goal.Fight or Goal.Hunt or Goal.Flee or Goal.Hide) { NoticeMistake(c); return; }
        if (CanUse(c, SkillRule.Eulogy) && SpeakForTheDead(c)) return;
        if (CanUse(c, SkillRule.LastMemory) && TouchTheDead(c)) return;
        if (CanUse(c, SkillRule.JoinTwoLegends)) JoinWeapons(c);
        if (CanUse(c, SkillRule.SharedLife)) ShareLife(c);
    }

    /// <summary>Every evening.</summary>
    private void RuleDay()
    {
        for (int i = _sleepers.Count - 1; i >= 0; i--)
            if (TickCount >= _sleepers[i].RuleState!.SleepsUntil) { WakeUp(_sleepers[i]); _sleepers.RemoveAt(i); }
        int word = 0;
        foreach (var c in Creatures)
        {
            if (!c.Alive) continue;
            if (c.Person == null) { if (FloorOf(c.Y) == c.HomeFloor) c.Deeds[(int)Deed.DaysAtHome]++; else c.Deeds[(int)Deed.DaysAtHome] = 0; }
            if (c.Bond is Bond.Tamed or Bond.Contracted && c.Master is { Alive: true } m && Dist(c, m) <= 14) { c.Deeds[(int)Deed.DaysTogether]++; m.Deeds[(int)Deed.DaysTogether]++; if (c.Mind > m.Mind) c.Deeds[(int)Deed.DaysCleverer]++; }
            if (c.Rules == 0) continue;
            if (Has(c, SkillRule.SecretWord)) word++;
            if (Has(c, SkillRule.MakersMark)) _makers.Add(c.Id);
            if (Has(c, SkillRule.ReverseLeash)) TurnTheLeash(c);
            if (Has(c, SkillRule.LastOfTheLine)) CountTheLine(c);
        }
        if (_wordKnown == 1 && word > 1 && Creatures.Where(c => Has(c, SkillRule.SecretWord)).MaxBy(c => c.Find(SecretId(c))?.Level ?? 0) is { } master)
            Tell(master, SkillRule.SecretWord, $"{master.FullName} knew a word that nobody else knew. Now {Number(word)} know it, and it has become an ordinary word");
        _wordKnown = word;
        foreach (var b in Bloodlines) if (b.Peak >= 4 && b.Living > 0 && b.Living <= Math.Min(6, b.Peak / 2)) LineGrowsThin(b);
    }

    private static string SecretId(Creature c) => c.Skills.Find(s => s.Def.Rule == SkillRule.SecretWord)?.Def.Id ?? "";
    /// <summary>What a secret is worth.</summary>
    private double Secrecy => Math.Clamp(2.5 / Math.Max(1, _wordKnown), 0.5, 2.5);

    /// <summary>All who live but are not in the world just now: asleep, carried inside somebody, or called to another world.</summary>
    private IEnumerable<Creature> Away() => _sleepers.Concat(Creatures.Where(c => c.RuleState != null).SelectMany(c => c.RuleState!.Inside)).Concat(_elsewhere.Select(e => e.Who));

    // ---- Blows ----

    /// <summary>What the rules make of a blow before it lands.</summary>
    private double RuleBlow(Creature a, Creature v, double damage)
    {
        if (v.RuleState is { StandUntil: > 0 } stand && stand.StandUntil > TickCount) damage = Math.Min(damage * 0.05, v.MaxHp * 0.015);
        if (a.RuleState?.FoeId == v.Id) damage *= 1 + 0.06 * Math.Min(12, a.RuleState.Rounds);
        else if (v.RuleState?.FoeId == a.Id) damage *= 1 + 0.06 * Math.Min(12, v.RuleState.Rounds);
        if (_makers.Count > 0 && a.Equipped(ItemSlot.Weapon) is { MakerId: > 0 } made && (v.Id == made.MakerId || v.MotherId == made.MakerId || v.FatherId == made.MakerId) && _makers.Contains(made.MakerId))
        {
            damage = 0;
            if (Ready(v, SkillRule.MakersMark))
            {
                Used(v, SkillRule.MakersMark, 10);
                made.Log(TickCount, $"Refused to cut {v.FullName}");
                a.Log(TickCount, $"Hit {v.Name} with {A(made.Def.Name.ToLowerInvariant())}, and nothing happened");
                Tell(v, SkillRule.MakersMark, $"{a.FullName} has hit {v.FullName} with {A(made.Def.Name.ToLowerInvariant())} {(v.Id == made.MakerId ? $"that {It(v)} had made {(v.Person != null ? "themselves" : "itself")}" : $"that one of {Its(v)} parents had made")}. It did not cut. It knew where it came from");
            }
            return damage;
        }
        if (damage > 0 && CanUse(a, SkillRule.Breakblade) && a.Hp < a.MaxHp * 0.5 && v.Threat0 > a.Threat0 * 0.8 && Dist(a, v) <= 1 && a.Equipped(ItemSlot.Weapon) is { Condition: > 0 } blade)
        {
            damage += a.Strength * (1 + a.Mod(Stat.Damage)) * (1.5 + Math.Min(3, blade.Kills / 30.0) + (blade.Name != "" ? 1 : 0)); // no armour helps against that
            Used(a, SkillRule.Breakblade, 10);
            blade.Condition = 0;
            ItemsBroken++;
            string what = blade.Name != "" ? blade.Name : $"{Its(a)} {blade.Def.Name.ToLowerInvariant()}";
            blade.Log(TickCount, $"Broken on purpose by {a.FullName}, on {v.FullName}");
            a.Deeds[(int)Deed.WeaponsBroken]++;
            v.Log(TickCount, $"{a.Name} broke {what} on it");
            Renew(a);
            Show("burst", v.X, v.Y, a.Attunement);
            Tell(a, SkillRule.Breakblade, blade.Name != "" ? $"{a.FullName} was losing against {v.FullName}, and broke {what} for one single blow. {(blade.Kills == 1 ? "One kill" : $"{blade.Kills} kills")} were in it" : $"{a.FullName} was losing against {v.FullName}, and broke {what} for one single blow. It was not an expensive one");
        }
        return damage;
    }

    /// <summary>Called for a wounded creature with rules. True if the blow has no further consequences: it has got away with it.</summary>
    private bool LastChance(Creature a, Creature v)
    {
        double left = v.Hp / v.MaxHp;
        if (left < 0.25 && CanUse(v, SkillRule.ShedSkin)) { ShedSkin(v, a); return true; }
        if (left <= 0 && CanUse(v, SkillRule.SoulSwap) && SwapSouls(v, a)) return true;
        if (left <= 0) return false;
        if (left < 0.25 && CanUse(v, SkillRule.ScarLesson)) TakeLesson(v, a);
        if (CanUse(v, SkillRule.NotMe) && PointAtOther(v, a)) return true;
        if (left < 0.35 && CanUse(v, SkillRule.BuyMyLife) && BuyLife(v, a)) return true;
        if (left < 0.25 && CanUse(v, SkillRule.BorrowedLevels) && (v.RuleState?.LoanDue ?? 0) == 0) { Borrow(v); return false; }
        if (left < 0.45 && CanUse(v, SkillRule.MothersCall)) { CallChildren(v, a); return false; }
        if (left < 0.45 && CanUse(v, SkillRule.YoungerSelf) && CallYoungerSelf(v, a)) return false;
        if (CanUse(v, SkillRule.WrongNumber)) CallAnybody(v, a);
        return false;
    }

    // ---- Running away ----

    /// <summary>At the moment in which somebody decides to run. True if it stays instead.</summary>
    private bool RuleFlee(Creature c, Creature enemy)
    {
        bool fought = c.Goal is Goal.Fight or Goal.Hunt && c.Hp < c.MaxHp * 0.7, guard = CanUse(c, SkillRule.RearGuard) && c.Adult;
        if (fought || guard)
        {
            int running = 0, fighting = 0;
            foreach (var o in Around(c, 9))
            {
                if (!Close(c, o)) continue;
                if (o.Goal is Goal.Flee or Goal.Hide || o.Person?.Party is { State: PartyState.Returning }) running++;
                else if (o.Goal is Goal.Fight or Goal.Hunt) fighting++;
            }
            if (guard && running > 0) { StandGround(c, enemy); return true; }
            if (fought && running >= 1 && fighting == 0) c.Deeds[(int)Deed.LastToLeave]++;
        }
        if (CanUse(c, SkillRule.CloseTheDoor) && Dist(c, enemy) >= 2 && Dist(c, enemy) <= 7) CloseBehind(c, enemy);
        return false;
    }

    /// <summary>For those who are in the middle of something that a rule has begun. True if there is nothing else to decide.</summary>
    private bool RuleThink(Creature c, Creature? danger)
    {
        var state = c.RuleState!;
        if (state.StandUntil > 0)
        {
            if (TickCount >= state.StandUntil)
            {
                state.StandUntil = 0;
                c.Log(TickCount, "Has held the line, and is still here");
                return false;
            }
            var enemy = c.LastAttacker is { Alive: true, Hidden: false } a && Dist(a, c) <= 6 ? a : danger ?? (c.Target is { Alive: true, Hidden: false } t && Dist(t, c) <= 10 ? t : null);
            if (enemy == null) return false;
            SetGoal(c, Goal.Fight);
            c.Target = enemy;
            return true;
        }
        return state.LedBy > 0 && danger == null && FollowTheLeash(c, state);
    }

    /// <summary>A hunter remembers who got away. The third time it is personal.</summary>
    private void GotAway(Creature c, Creature hunter)
    {
        // It only counts if there was a fight, and once in half a day.
        if (c.LastAttacker != hunter || TickCount - c.LastHurt > 400 || !Remembers(hunter) || hunter.Species.LineageIndex == c.Species.LineageIndex || hunter.Species.Untouchable || hunter.Colony != null) return;
        if (hunter.Memories.Find(m => m.Id == c.Id) is { } before && TickCount - before.EscapeTick < Def.TicksPerDay / 2) return;
        if (Remember(hunter, c, -0.12, Cause.GotAway) is not { } m) return;
        (m.Escapes, m.EscapeTick) = (m.Escapes + 1, TickCount);
        if (m.Escapes > hunter.Deeds[(int)Deed.RivalEscaped]) hunter.Deeds[(int)Deed.RivalEscaped] = m.Escapes;
        if (!Has(hunter, SkillRule.UnfinishedDuel)) return;
        var state = StateOf(hunter);
        if (state.FoeId != c.Id)
        {
            if (m.Escapes < 2 || ById(state.FoeId) != null) return;
            (state.FoeId, state.FoeName, state.Rounds) = (c.Id, c.Name, m.Escapes);
            Used(hunter, SkillRule.UnfinishedDuel, 0);
            if (!c.Notable) MakeNotable(c, $"has got away from {hunter.Name} again");
            state.FoeName = c.Name;
            c.Log(TickCount, $"{hunter.Name} knows its name now");
            Tell(hunter, SkillRule.UnfinishedDuel, $"{c.FullName} has got away from {hunter.FullName} for the {Ordinal(m.Escapes)} time. From now on both of them are saving something for the next one");
            return;
        }
        state.Rounds++;
        hunter.Log(TickCount, $"{c.Name} got away again. That was number {state.Rounds}");
        c.Log(TickCount, $"Got away from {hunter.Name} again. That was number {state.Rounds}");
    }

    private static string Ordinal(int n) => n switch { 1 => "first", 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth", 6 => "sixth", 7 => "seventh", 8 => "eighth", 9 => "ninth", 10 => "tenth", 11 => "eleventh", 12 => "twelfth", _ => $"{n}{(n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" })}" };

    // ---- Death ----

    private void RuleKill(Creature killer, Creature victim)
    {
        var (winner, loser) = (killer, victim);
        int rounds = killer.RuleState?.FoeId == victim.Id ? killer.RuleState.Rounds : victim.RuleState?.FoeId == killer.Id ? victim.RuleState.Rounds : 0;
        if (rounds == 0) return;
        if (killer.RuleState != null) killer.RuleState.FoeId = 0;
        GainXp(winner, 20 + 4 * rounds);
        Show("levelup", winner.X, winner.Y);
        Record(News("rule duel over", 2, Importance.Major, Importance.Normal), $"{winner.FullName} and {loser.FullName} had met {(rounds == 1 ? "once" : $"{Number(rounds)} times")} without an end. This was the end. {winner.Name} stood there for a long time", winner);
    }

    /// <summary>Called while a creature with a rule, or with the mark of one, is dying.</summary>
    private void RuleDeath(Creature c)
    {
        if (c.Bond == Bond.Summoned && c.Master is { Alive: true } caller) caller.Deeds[(int)Deed.HelpersLost]++;
        if (Has(c, SkillRule.Martyr)) InspireFollowers(c);
        if (c.RuleState is not { } state) return;
        if (state.Inside.Count > 0) OpenPocket(c, state, true);
        if (ById(state.SharedWith) is { } half && half != c)
        {
            if (half.RuleState != null) half.RuleState.SharedWith = 0;
            Mark(half, SkillRule.SharedLife, Stat.Strength, -0.5, Def.DaysPerYear, c.Name);
            Renew(half);
            Show("curse", half.X, half.Y);
            Tell(half, SkillRule.SharedLife, $"{half.FullName} was somewhere else when {c.FullName} died, and fell down all the same. {(half.Person != null ? "They have" : "It has")} half the strength now");
        }
        if (state.LoanDue > 0) Record(News("rule loan lost", 2, Importance.Major, Importance.Minor), $"{c.FullName} owed the System fifteen levels and has died before the day. The System has asked twice whether that is final", c);
        if (state.BackTick > 0) c.Log(TickCount, "Never got back to its dinner");
    }

    // ---- What others see ----

    /// <summary>How strong somebody seems to a creature with odd eyes.</summary>
    private double Seems(Creature c, Creature o)
    {
        double real = o.Threat;
        if (Has(c, SkillRule.GrandmothersLook) && KnewAsChild(c, o)) return real * 0.2;
        return Has(c, SkillRule.WrongAppraisal) ? c.Threat * c.Threat / Math.Max(0.1, real) : real;
    }

    private bool KnewAsChild(Creature old, Creature young) => young.Person == null && young.HomeFloor == old.HomeFloor && young.BirthTick > old.BirthTick + (long)(old.Species.MaturityDays * Def.TicksPerDay);

    /// <summary>True if c does not notice o, or does not dare to.</summary>
    private bool Overlooks(Creature c, Creature o)
    {
        if (c.LastAttacker == o) return false;
        if (Has(o, SkillRule.SideCharacter))
        {
            if (Ready(o, SkillRule.SideCharacter) && c.Species.Hunts[o.Species.Index] && Dist(c, o) <= 4 && c.Goal is Goal.Hunt or Goal.Fight)
            {
                Used(o, SkillRule.SideCharacter, 15);
                Tell(o, SkillRule.SideCharacter, $"{c.FullName} has attacked on {FloorText(FloorOf(c.Y))}. {o.FullName} was also there");
            }
            return true;
        }
        if (!KnewAsChild(o, c)) return false;
        if (Ready(o, SkillRule.GrandmothersLook) && c.Species.Hunts[o.Species.Index] && c.Threat > o.Threat && Dist(c, o) <= 4 && CanSee(c.X, c.Y, o.X, o.Y))
        {
            Used(o, SkillRule.GrandmothersLook, 12);
            c.Log(TickCount, $"Met {o.Name}, and suddenly felt very small");
            Tell(o, SkillRule.GrandmothersLook, Pun([$"{c.FullName}, {A(c.Kind.ToLowerInvariant())}, had already opened its mouth. Then it recognised {o.FullName}, who had known it when it was small. It closed it again",
                $"{o.FullName} has looked at {c.FullName}, {A(c.Kind.ToLowerInvariant())}, for a moment. {c.Name} remembered that it had something to do elsewhere", $"{c.FullName} is {A(c.Kind.ToLowerInvariant())}, and is feared on {FloorText(FloorOf(c.Y))}. {o.FullName} asked whether it had eaten properly"]));
        }
        return true;
    }

    /// <summary>The chronicle does not know everybody.</summary>
    private static string Somebody(Creature c, string text) => Swap(text, c, "somebody").Replace(". somebody", ". Somebody").Capital();

    /// <summary>Puts something else in the place of a name, but not inside of a longer one: Tik is not Tiklet.</summary>
    private static string Swap(string text, Creature c, string other)
    {
        foreach (string name in new[] { c.FullName, c.Name })
            for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
            {
                int end = at + name.Length;
                if (at > 0 && char.IsLetterOrDigit(text[at - 1]) || end < text.Length && char.IsLetterOrDigit(text[end])) continue;
                text = text[..at] + (at >= 2 && text[at - 2] == '.' ? other.Capital() : other) + text[end..];
            }
        return text;
    }

    /// <summary>One who sees everything the wrong way round is very sure about it.</summary>
    private void NoticeMistake(Creature c)
    {
        if (!CanUse(c, SkillRule.WrongAppraisal) || c.Target is not { Alive: true } o || o.Species.LineageIndex == c.Species.LineageIndex) return;
        if (c.Goal is Goal.Hunt or Goal.Fight && o.Threat0 > c.Threat0 * 2)
        {
            Used(c, SkillRule.WrongAppraisal, 6);
            Tell(c, SkillRule.WrongAppraisal, $"{c.FullName}, level {c.TotalLevel}, has attacked {o.FullName}, level {o.TotalLevel}. {It(c).Capital()} had looked very carefully before, and was sure");
        }
        else if (c.Goal == Goal.Flee && o.Threat0 < c.Threat0 * 0.5)
        {
            Used(c, SkillRule.WrongAppraisal, 6);
            Tell(c, SkillRule.WrongAppraisal, $"{c.FullName}, level {c.TotalLevel}, has been seen running from {o.FullName}, level {o.TotalLevel}. {o.Name} did not know what to do, and followed a little");
        }
    }

    // ---- Magic ----

    private int SpellSpot(Creature c) => c.Y / BucketSize * _bw + c.X / BucketSize;

    private bool InDeadAir(Creature c)
    {
        foreach (var o in _deadAir)
        {
            if (!o.Alive || o == c || Dist(o, c) > 4) continue;
            if (Ready(o, SkillRule.DeadAir) && c.Mp > 4)
            {
                Used(o, SkillRule.DeadAir, 12);
                c.Log(TickCount, $"Stood beside {o.Name} and said the words. Nothing came");
                Tell(o, SkillRule.DeadAir, Close(o, c) ? $"{c.FullName} wanted to help {o.FullName} with a spell and said the words. The air around {o.Name} did not carry them" : $"{c.FullName} has said the words of a spell in front of {o.FullName}. Nothing came. {c.Name} said them again, louder");
            }
            return true;
        }
        return false;
    }

    /// <summary>The place remembers the last spell, no matter whose it was.</summary>
    private bool CastEcho(Creature c, Creature v)
    {
        if (!Ready(c, SkillRule.EchoOfThePlace) || !_lastSpells.TryGetValue(SpellSpot(c), out var last) || last.Id == c.Id || last.Spell.Active is not { } a || Dist(c, v) > a.Range || !CanSee(c.X, c.Y, v.X, v.Y)) return false;
        Used(c, SkillRule.EchoOfThePlace, 12);
        c.NextCast = TickCount + a.CooldownTicks;
        Bolts.Add(new Bolt(c.X, c.Y, v.X, v.Y, a.Element, TickCount));
        double damage = (a.Power * 1.2 + c.Magic * 0.7) * Rng.Range(0.8, 1.2);
        if (a.Element == Element.Poison) { AddPoison(v, damage, c); damage *= 0.2; }
        if (a.Element == Element.Fire) damage *= 1 - Math.Min(0.9, v.Mod(Stat.FireResistance));
        Tell(c, SkillRule.EchoOfThePlace, $"{c.FullName} does not know {last.Spell.Name}. The place where {It(c)} stood did. {last.Name} had cast it there before");
        Harm(c, v, damage);
        if (v.Alive) v.Deeds[(int)Deed.SpellsSurvived]++;
        Show("burst", v.X, v.Y, c.Attunement);
        return true;
    }

    // ---- Learning ----

    public const int MostRules = 2;
    /// <summary>Rules need no slot, but one life has only room for two that were learned.</summary>
    private static int RulesLearned(Creature c)
    {
        if (c.Rules == 0) return 0;
        int known = 0;
        foreach (var s in c.Skills) if (s.Def.Rule != SkillRule.None && s.Source == SkillSource.Learned) known++;
        return known;
    }

    private static bool HasDone(Creature c, Dictionary<Deed, double> also, double talent)
    {
        foreach (var (deed, amount) in also) if (c.Deeds[(int)deed] * talent < amount) return false;
        return true;
    }

    private static int[] EldersOf(Creature mother, Creature? father) => new[] { mother.MotherId, mother.FatherId, father?.MotherId ?? -1, father?.FatherId ?? -1 }.Where(id => id > 0).Distinct().ToArray();

    /// <summary>The grandparents hear about it, if they are still there.</summary>
    private void TellElders(Creature c)
    {
        foreach (var o in Creatures)
            if (o.Alive && Array.IndexOf(c.Elders, o.Id) >= 0) { o.Deeds[(int)Deed.GrandchildrenEvolved]++; o.Log(TickCount, $"A grandchild, {c.Name}, has become {A(c.Kind.ToLowerInvariant())}"); }
    }

    /// <summary>Somebody has written something on the inside.</summary>
    private void ReadChest(Creature c)
    {
        if (c.Mind < 12 || !Rng.Chance(0.008) || RuleSkill(SkillRule.SecretWord) is not { } def || KnowsOrOutgrew(c, def) || !Give(c, def, SkillSource.Granted)) return;
        Announce(c, def, "read a word on the inside of a chest, and knows");
    }

    private SkillDef? RuleSkill(SkillRule r) => Content.Skills.Find(s => s.Rule == r);
}
