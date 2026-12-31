using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace IsekaiSim;

public sealed partial class World
{
    private const int ThinkInterval = 5;
    private const int BucketSize = 8;
    // Working memory. A save does not contain it.
    [NotSaved] private int _bw, _bh;
    [NotSaved] private int[] _bucketStart = [];
    // What a look around needs to know about everyone, one array for each question, all sorted by bucket.
    // That allows to check 16 creatures at once. MoveTo and Note keep it up to date. Yes is -1 and no is 0.
    [NotSaved] private Creature[] _spots = [];
    [NotSaved] private short[] _spotX = [], _spotY = [], _spotFloor = [], _spotSpecies = [], _spotLineage = [], _spotLevel = [], _spotYoung = [], _spotLeads = [];
    [NotSaved] private Action<Creature>? _note;
    [NotSaved] private int[] _near = [];
    [NotSaved] private int[] _pathFrom = [];
    [NotSaved] private int[] _pathMark = [];
    [NotSaved] private int _pathStamp;
    [NotSaved] private Queue<int> _pathQueue = new();
    /// <summary>The corpses of each floor, in the same order as in Corpses.</summary>
    [NotSaved] private List<Corpse>[] _corpsesByFloor = [];

    private static readonly (int X, int Y)[] Dirs =
        [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];

    private void InitGrid()
    {
        _bw = (W + BucketSize - 1) / BucketSize;
        _bh = (H + BucketSize - 1) / BucketSize;
        _bucketStart = new int[_bw * _bh + 1];
        _spots ??= [];
        _pathFrom = new int[W * H];
        _pathMark = new int[W * H];
        _burrowStart = [];
        _mimics = [];
        _tollTakers = [];
        _books = [];
        _houses = [];
        _corpsesByFloor = Enumerable.Range(0, Floors.Count).Select(_ => new List<Corpse>()).ToArray();
    }



    /// <summary>Working memory: all mimics of this tick.</summary>
    [NotSaved] private List<Creature> _mimics = [];
    [NotSaved] private List<Creature> _tollTakers = [];
    [NotSaved] private List<Creature> _books = [];
    [NotSaved] private List<Creature> _houses = [];

    private void RebuildBuckets()
    {
        _mimics.Clear();
        _tollTakers.Clear();
        _books.Clear();
        _houses.Clear();
        if (TickCount % 25 == 0) FindNearRules();
        foreach (var list in _corpsesByFloor) list.Clear();
        foreach (var k in Corpses) _corpsesByFloor[FloorOf(k.Y)].Add(k);

        int n = Creatures.Count, h = FloorHeight, bw = _bw;
        if (_spots.Length < n)
        {
            int room = n * 3 / 2;
            (_spots, _near) = (new Creature[room], new int[room]);
            short[] New() => new short[room + 16]; // the last 16 may begin at the last one
            (_spotX, _spotY, _spotFloor, _spotSpecies, _spotLineage, _spotLevel, _spotYoung, _spotLeads) = (New(), New(), New(), New(), New(), New(), New(), New());
        }
        else Array.Clear(_spots, n, _spots.Length - n);
        var (start, note) = (_bucketStart, _note ??= Note);
        Array.Clear(start);
        var creatures = CollectionsMarshal.AsSpan(Creatures);
        for (int i = 0; i < creatures.Length; i++) start[_near[i] = creatures[i].Y / BucketSize * bw + creatures[i].X / BucketSize]++;
        int sum = 0;
        for (int b = 0; b < start.Length; b++) start[b] = sum += start[b];
        // Filled from the end of each bucket, so the youngest come first.
        for (int i = 0; i < creatures.Length; i++)
        {
            var c = creatures[i];
            int at = --start[_near[i]];
            c.NextInBucket = at;
            if ((uint)(c.Y - c.Floor * h) >= h) c.Floor = c.Y / h;
            if (c.Changed != note) c.Changed = note;
            if (c.Species.Mimic) _mimics.Add(c);
            if (c.Species.TakesToll) _tollTakers.Add(c);
            if (c.Species.Book) _books.Add(c);
            if (c.Species.Hoards && c.Species.Tier >= 2) _houses.Add(c);

            _spots[at] = c;
            WriteSpot(c, at);
        }
    }

    private void WriteSpot(Creature c, int at)
    {
        _spotX[at] = c.Alive ? (short)c.X : (short)-20000; // the dead are too far away for everyone
        _spotY[at] = (short)c.Y;
        _spotFloor[at] = (short)c.Floor;
        _spotSpecies[at] = (short)c.Species.Index;
        _spotLineage[at] = (short)c.Species.LineageIndex;
        _spotLevel[at] = (short)c.Level;

        _spotYoung[at] = (short)(TickCount - c.BirthTick < c.LifespanTicks * 0.6 ? -1 : 0);
        _spotLeads[at] = (short)(c.Leadership != 0 ? -1 : 0);
    }

    /// <summary>Called when something about a creature changes that others can see. Not for newborns, which have no place yet.</summary>
    private void Note(Creature c)
    {
        if (c.NextInBucket < _spots.Length && _spots[c.NextInBucket] == c) WriteSpot(c, c.NextInBucket);
    }

    private ref struct View { public int Crowd, NearKin, Followers, Others; public bool Company; public double Inspired; public Creature? Wounded; }
    private static readonly Vector256<short> Lanes = Vector256.Create((short)0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15);

    /// <summary>Counts the kin of a creature around it and lists all others in sight in _near. Most of the time of a dense world is spent here.</summary>
    private View LookAround(Creature c, int sight, int crowdRadius)
    {
        var view = new View();
        int reach = Math.Max(sight, crowdRadius), self = c.NextInBucket;
        int bx0 = Math.Max(0, (c.X - reach) / BucketSize), bx1 = Math.Min(_bw - 1, (c.X + reach) / BucketSize);
        int by0 = Math.Max(0, (c.Y - reach) / BucketSize), by1 = Math.Min(_bh - 1, (c.Y + reach) / BucketSize);
        ReadOnlySpan<short> xs = _spotX, ys = _spotY, floors = _spotFloor, lineages = _spotLineage, levels = _spotLevel, young = _spotYoung, leads = _spotLeads;
        var (x, y, floor, lineage) = (Vector256.Create((short)c.X), Vector256.Create((short)c.Y), Vector256.Create((short)c.Floor), Vector256.Create((short)c.Species.LineageIndex));
        var (level, inReach, inSight, inCrowd) = (Vector256.Create((short)c.Level), Vector256.Create((short)reach), Vector256.Create((short)sight), Vector256.Create((short)crowdRadius));
        Vector256<short> crowd = default, nearKin = default, followers = default, company = default;
        for (int by = by0; by <= by1; by++)
        {
            // The buckets of one row lie side by side.
            int first = _bucketStart[by * _bw + bx0], end = _bucketStart[by * _bw + bx1 + 1];
            for (int i = first; i < end; i += 16)
            {
                var d = Vector256.Max(Vector256.Abs(Vector256.Create(xs[i..]) - x), Vector256.Abs(Vector256.Create(ys[i..]) - y));
                var here = Vector256.LessThanOrEqual(d, inReach) & Vector256.Equals(Vector256.Create(floors[i..]), floor)
                    & Vector256.LessThan(Lanes, Vector256.Create((short)Math.Min(end - i, 16)));
                if (here == Vector256<short>.Zero) continue;
                var kin = here & Vector256.Equals(Vector256.Create(lineages[i..]), lineage);
                var seen = here & Vector256.LessThanOrEqual(d, inSight);
                // Yes is -1, so subtracting counts.
                nearKin -= kin & Vector256.LessThan(d, Vector256.Create((short)6));
                crowd -= kin & Vector256.LessThanOrEqual(d, inCrowd) & Vector256.Create(young[i..]); // the old no longer stand in the way of the young
                company -= kin & seen & Vector256.LessThan(d, Vector256.Create((short)4));
                followers -= kin & seen & Vector256.LessThan(Vector256.Create(levels[i..]), level);
                for (uint left = (seen & ~kin).ExtractMostSignificantBits(); left != 0; left &= left - 1)
                    _near[view.Others++] = i + BitOperations.TrailingZeroCount(left);
                var special = kin & seen & (c.KnowsHealing ? Vector256<short>.AllBitsSet : Vector256.Create(leads[i..]));
                for (uint left = special.ExtractMostSignificantBits(); left != 0; left &= left - 1)
                {
                    int at = i + BitOperations.TrailingZeroCount(left);
                    if (at == self) continue;
                    var o = _spots[at];
                    view.Inspired = Math.Max(view.Inspired, o.Leadership);
                    if (c.KnowsHealing && o.Hp < o.MaxHp * 0.6 && (view.Wounded == null || o.Hp < view.Wounded.Hp)) view.Wounded = o;
                }
            }
        }
        // It has counted itself, too.
        view.NearKin = Vector256.Sum(nearKin) - 1;
        view.Crowd = Vector256.Sum(crowd) + _spotYoung[self];
        view.Followers = Vector256.Sum(followers);
        view.Company = Vector256.Sum(company) > 1;
        return view;
    }

    /// <summary>The closest one of its lineage in sight. Of equals the first one counts. Searches the same buckets as LookAround.</summary>
    private (Creature? Friend, int Dist) NearestKin(Creature c, int sight, int crowdRadius)
    {
        int best = -1, near = 99, lineage = c.Species.LineageIndex, reach = Math.Max(sight, crowdRadius);
        for (int by = Math.Max(0, (c.Y - reach) / BucketSize); by <= Math.Min(_bh - 1, (c.Y + reach) / BucketSize); by++)
            for (int i = _bucketStart[by * _bw + Math.Max(0, (c.X - reach) / BucketSize)], end = _bucketStart[by * _bw + Math.Min(_bw - 1, (c.X + reach) / BucketSize) + 1]; i < end; i++)
            {
                int d = Math.Max(Math.Abs(c.X - _spotX[i]), Math.Abs(c.Y - _spotY[i]));
                if (d <= sight && d < near && _spotLineage[i] == lineage && _spotFloor[i] == c.Floor && i != c.NextInBucket) (best, near) = (i, d);
            }
        return (best < 0 ? null : _spots[best], near);
    }

    /// <summary>Distance in steps, ignoring walls. Different floors are always far apart.</summary>
    private int Dist(int ax, int ay, int bx, int by)
    {
        int d = Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by));
        return Floors.Count > 1 && FloorOf(ay) != FloorOf(by) ? 9999 : d;
    }
    private int Dist(Creature a, Creature b) => Dist(a.X, a.Y, b.X, b.Y);
    public bool Open(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && !Rock[y * W + x];

    /// <summary>True if a straight walk between two tiles is free of rock.</summary>
    public bool CanSee(int x0, int y0, int x1, int y1)
    {
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0);
        int w = W, sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? w : -w, err = dx + dy;
        var rock = Rock;
        for (int at = y0 * w + x0, end = y1 * w + x1; at != end;)
        {
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; at += sx; }
            if (e2 <= dx) { err += dx; at += sy; }
            if (rock[at]) return false;
        }
        return true;
    }

    private void UpdateAge(Creature c)
    {
        double grown = (TickCount - c.BirthTick) / (c.Species.MaturityDays * Def.TicksPerDay);
        c.Adult = grown >= 1;
        c.Maturity = c.Adult ? 1 : 0.4 + 0.6 * Math.Max(0, grown);
        c.Refresh();
    }

    /// <summary>Hunger and speed for each goal. Looking them up is faster than asking, because goals change from creature to creature.</summary>
    private static readonly double[] Effort = [.. Enum.GetValues<Goal>().Select(g => g is Goal.Rest or Goal.Hide ? 0.6 : g is Goal.Flee or Goal.Hunt or Goal.Fight ? 1.4 : 1)];
    private static readonly bool[] Hurries = [.. Enum.GetValues<Goal>().Select(g => g is Goal.Flee or Goal.Hide or Goal.Hunt or Goal.Fight or Goal.SeekMate or Goal.Scavenge or Goal.Travel or Goal.Haul)];

    private void Update(Creature c)
    {
        double perTick = Peace ? 0 : c.Burn / Def.TicksPerDay * Effort[(int)c.Goal];
        double mana = Mana[c.Y * W + c.X] + WaveHere(c);
        c.Energy -= perTick * c.Appetite;
        if (c.Species.Diet.Mana > 0)
        {
            double drunk = c.Species.Diet.Mana * mana * c.Maturity * (1 + c.Mod(Stat.ManaFood)) / (1 + 0.15 * c.Crowd) / Def.TicksPerDay;
            Eat(c, drunk);
            c.Deeds[(int)Deed.ManaDrunk] += drunk;
            GainXp(c, drunk * 0.06);
        }
        if (c.IsGuardian) c.Energy = c.MaxEnergy; // fed by the core
        else if (Barren && c.Person == null && c.Energy < c.MaxEnergy * 0.3) c.Energy = c.MaxEnergy * 0.3; // hungry, but alive
        if (mana > 0.8) c.Deeds[(int)Deed.ManaDays] += 1.0 / Def.TicksPerDay;
        if (c.Mp < c.MaxMp) c.Mp = Math.Min(c.MaxMp, c.Mp + c.MaxMp * (0.5 + mana) * 2 / Def.TicksPerDay);
        if (c.Poison > 0)
        {
            double dose = Math.Min(c.Poison, 0.03);
            c.Poison -= dose;
            c.Hp -= dose;
            if (c.Hp <= 0)
            {
                var by = c.Poisoner;
                if (c.Promised && LuckHolds(c, by)) return;
                if (c.Person != null && OnlyWounded(by is { Alive: true } ? by : null, c)) return;
                Die(c, by is { Alive: true } ? $"poison from {A(by.Species.Name.ToLowerInvariant())}" : "poison");
                if (by is { Alive: true } && by != c) CreditKill(by, c);
                return;
            }
        }

        if (c.Energy <= 0)
        {
            c.Energy = 0;
            c.Hp -= c.MaxHp / Def.TicksPerDay; // about one day from full health to death
            c.Deeds[(int)Deed.Starved] += 1.0 / Def.TicksPerDay;
            if (c.Promised && c.Hp < c.MaxHp * 0.4 && LuckFeeds(c)) return;
            if (c.Hp <= 0) { Die(c, c.Species.Undead ? "lack of mana" : "starvation"); return; }
        }
        else if (c.Hp < c.MaxHp && TickCount - c.LastHurt > 50)
            c.Hp = Math.Min(c.MaxHp, c.Hp + c.MaxHp * (c.Goal == Goal.Rest ? 1.5 : 0.7) * (1 + c.Mod(Stat.Regeneration)) / Def.TicksPerDay);

        if (c.LeavesTick > 0 && TickCount >= c.LeavesTick || c.Bond != Bond.None && c.Master is not { Alive: true }) { Untie(c); if (!c.Alive) return; }
        if (TickCount - c.BirthTick > c.LifespanTicks) { Die(c, c.Species.Undead ? "crumbling to dust" : "old age"); return; }
        if (c.BirthDue >= 0 && TickCount >= c.BirthDue) GiveBirth(c);
        if (TickCount < c.StunnedUntil) return;
        if (c.EvolvingTo != null) { if (TickCount >= c.EvolveDue) FinishEvolution(c); return; }
        long beat = TickCount + c.Id;
        if (beat % GrowthInterval == 0)
        {
            if (c.Rules != 0 || c.RuleState != null) { RuleBeat(c); if (!c.Alive) return; } // skill rules
            Grow(c);
        }
        // Whoever rests undisturbed looks around half as often.
        if (beat % ThinkInterval == 0 && c.EvolvingTo == null
            && (beat % (2 * ThinkInterval) == 0 || !((c.Goal == Goal.Rest || c.Hidden) && TickCount - c.LastHurt > 60 && c.Person == null)))
        {
            c.ThinkSpan = Math.Min(2 * ThinkInterval, TickCount - c.LastThink);
            c.LastThink = TickCount;
            Think(c);
        }
        if (!c.Alive) return;
        Act(c);
    }

    // ---- Deciding ----

    private void Think(Creature c)
    {
        UpdateAge(c);
        if (c.Target is { Alive: false }) c.Target = null;
        if (c.LastAttacker is { Alive: false }) c.LastAttacker = null;

        if (c.Tonics.Count > 0) TonicsFade(c);
        FeelMana(c);
        if (!c.Alive) return;

        double fullness = c.Energy / c.MaxEnergy;
        if (fullness > 0.92) c.Feeding = false;
        else if (fullness < 0.6) c.Feeding = c.Person == null; // people eat in town

        // One look around collects everything the decision needs.
        int sight = c.Sight;
        var rep = c.Species.Reproduction;
        Creature? danger = null, prey = null;
        bool hates = c.Species.HatesLiving, hunting = c.Feeding || hates || c.IsGuardian || c.Species.Caste == "soldier" || c.Person?.Party != null;
        var wanted = c.Person?.Party?.Quest;
        bool sawFoe = false;
        int dangerDist = 99;
        double preyScore = 0;
        var regards = c.Species.Regards;
        var memories = c.Memories.Count > 0 ? c.Memories : null;
        bool peace = Peace || _truces && InTruce(c.Y * W + c.X) || Calm(FloorOf(c.Y));
        if (c.SealedUntil > 0) { (c.Energy, c.Poison) = (c.MaxEnergy, 0); if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return; }
        if (c.Species.Collects) { ThinkCollector(c); return; }
        if (c.Species.Reborn && c.Species.Untouchable) { ThinkHearthbird(c); return; }
        if (c.Species.Book) { ThinkBook(c); return; }
        if (c.Species.Worm) { ThinkWorm(c); return; }
        if (Rival?.Body == c) { ThinkHeart(c); return; }
        if (c.Species.Untouchable) { ThinkCat(c); return; }
        if (c.Oath != null) { ThinkOath(c); return; }
        if (c.Species.TakesToll) { ThinkToll(c); return; }
        if (c.Captor != null) { ThinkPrisoner(c); return; }
        if (c.StagedUntil > 0) { if (TickCount >= c.StagedUntil) EndOfShow(c); else { ThinkOnStage(c); if (c.StagedUntil > 0) return; } }
        if (c.Raid != null) { ThinkRaid(c); return; }
        if (c.Shop != null) { ThinkShop(c); return; }
        int cx = c.X, cy = c.Y, w = W;
        double threat = c.Threat;
        bool safe = c.Zone is { UndeadHarmPerDay: > 0.3 }, odd = c.OddEyes; // skill rules: sees the strength of others differently
        var view = LookAround(c, sight, rep.CrowdRadius);
        var (wounded, crowd, followers) = (view.Wounded, view.Crowd, view.Followers);
        for (int n = 0; n < view.Others; n++)
                {
                    int i = _near[n], regard = regards[_spotSpecies[i]];
                    double feeling = memories == null ? 0 : FeelingFor(c, _spots[i]);
                    // The crown makes enemies of everyone who feels strong.
                    if (_spots[i] == CrownHolder && c.Notable && c.Level >= 5 && feeling > Hatred && feeling < Trust) feeling = Hatred;
                    if (feeling >= Trust) continue; // neither fear nor hunger
                    if (peace) continue;
                    bool rival = c.RivalId != 0 && c.RivalId == _spots[i].Id;
                    if (rival && TickCount < c.RivalRest) continue; // both are still licking their wounds
                    if (_houses.Count > 0 && UnderRoof(_spots[i])) continue;
                    if (_truces && InTruce(_spots[i].Y * W + _spots[i].X)) continue;
                    bool grudge = feeling <= Hatred && !_spots[i].Species.Untouchable && _spots[i].SealedUntil == 0 && _spots[i].Captor == null && _spots[i].Master != c && c.Master != _spots[i] && c.Contract != _spots[i] && (c.Person == null || _spots[i].Person == null); // members of the guild swallow it
                    if (rival && !_spots[i].Hidden) { grudge = true; regard = c.Hp > c.MaxHp * 0.6 ? 8 : 4; }
                    else if (grudge) regard |= 12;
                    if (regard == 0 || regard == 8 && !hunting) continue; // they mean nothing to each other
                    var o = _spots[i];
                    if (o.Hidden || o.Person is { Wounded: true } || o.Unseen && Overlooks(c, o)) continue;
                    int d = Math.Max(Math.Abs(cx - o.X), Math.Abs(cy - o.Y));
                    // Natural enemies attack on sight, but nobody leaves a safe place to look for them.
                    bool foe = (regard & 2) != 0 && (d <= 3 || !safe);
                    if ((regard & 4) != 0 && (grudge || Hostile(o, c)) && !(c.Species.EatsGear && c.LastAttacker != o))
                    {
                        // A full predator is tolerated at a distance; one that is after me is not.
                        int alarm = grudge ? sight : o.Target == c || o.Feeding || o.Species.HatesLiving ? sight * 3 / 4 : 2;
                        if (d <= alarm && d < dangerDist && (odd ? Seems(c, o) : o.Threat) > threat * (foe ? 1.1 : 0.6) && CanSee(cx, cy, o.X, o.Y))
                        { danger = o; dangerDist = d; }
                    }
                    if ((hunting || foe || grudge) && (regard & 8) != 0 && (grudge || Hostile(c, o)) && Mana[o.Y * w + o.X] >= c.Species.BoundToMana && !Shuns(c, o.Y * w + o.X))
                    {
                        double value = c.Species.PreyValue[o.Species.Index];
                        bool quest = wanted != null && (wanted.Wanted == o || wanted.Kind == QuestKind.Hunt && wanted.Target == o.Species.Lineage);
                        if (grudge) value = Math.Max(value, 0.6);
                        // The dungeon hides those it has just brought in. Whoever starts a fight is on their own.
                        if (o.ShelterUntil > TickCount && !grudge && o.Target != c || c.ShelterUntil > TickCount && o.Person != null && o.Target != c) continue;
                        if (value < 0.3 && fullness > 0.35 && !hates && !foe && !quest) continue; // poor prey is a last resort
                        if (c.Colony != null && (o.Person != null || o.Species.BodyEnergy > 40) && d > 4) continue; // ants hunt small prey, and drive off the rest
                        double cover = 1 - 0.75 * o.Species.Camouflage * Moss[o.Y * w + o.X] - o.Mod(Stat.Stealth);
                        if (d > Math.Max(1.0, sight * cover) && wanted?.Wanted != o) continue; // whoever has read the bounty knows which chest it is
                        double courage = 0.7 + 0.6 * c.Personality.Bravery + 0.5 * (1 - fullness);
                        if (c.Person != null)
                        {
                            if (!grudge && Town!.Protected.ContainsKey(o.Species.Lineage)) continue;
                            courage += 0.15;
                        }
                        if (grudge) courage += 0.35;
                        if (hates) courage += 0.5;
                        else if (foe) courage += 0.1;
                        if ((odd ? Seems(c, o) : o.Threat) * (1 + o.Mod(Stat.Fear)) > threat * courage && !(c.Species.EatsGear && o.Items.Count > 0)) continue;
                        double score = (foe || grudge ? 60 : o.Species.BodyEnergy) * o.Maturity * value / (d + 3); // enemies matter more than food
                        if (quest) score *= 4;
                        if (grudge) score *= 3;
                        if (o == c.Target) score *= 1.5; // finish what was started
                        if (score > preyScore && CanSee(cx, cy, o.X, o.Y)) { prey = o; preyScore = score; sawFoe = foe || grudge; }
                    }
                }

        c.Crowd = crowd;
        c.NearKin = view.NearKin;
        c.Inspired = view.Inspired;
        if (c.Mod(Stat.Leadership) > 0 || followers >= 5) c.Deeds[(int)Deed.Followers] += followers * (double)c.ThinkSpan / Def.TicksPerDay;
        bool wasRunning = c.Goal is Goal.Flee or Goal.Hide && !c.Hidden;

        if (c.Duel != null && ThinkDuel(c)) return;
        if (c.IsGuardian) { ThinkGuardian(c, danger, prey); return; }
        if (c.RuleState != null && RuleThink(c, danger)) return; // skill rules
        if (c.Bond != Bond.None && !OffTheLeash(c) && ThinkCompanion(c)) return;
        if (c.Stray && ThinkStray(c)) return;
        if (c.FosterId > 0 && !c.Settled && danger == null && ThinkFoundling(c)) return;
        if (c.RivalId != 0 && !peace && c.Person is not { Wounded: true } && GuardRival(c)) return;
        if (memories != null && !peace && c.Person is not { Wounded: true } && DefendFriend(c)) return;
        if (c.Person != null) { ThinkPerson(c, danger, prey, wounded); return; }
        if (c.Pack.Count > 0) ReachIntoPack(c, danger ?? c.Target ?? prey);

        if (c.Species.Rooted) { ThinkRooted(c, danger, prey, wounded, crowd); return; }

        // 1. Danger
        if (danger != null && c.Colony != null)
        {
            RaiseAlarm(c, danger);
            // Soldiers and queens stand their ground.
            if (c.Species.Caste != "worker" && c.Adult && danger.Threat < c.Threat * 3) { SetGoal(c, Goal.Fight); c.Target = danger; return; }
        }
        bool attacked = !c.Hidden && c.LastAttacker != null && TickCount - c.LastHurt < 40 && Dist(c, c.LastAttacker) <= 2;
        if (attacked && c.LastAttacker!.Threat < c.Threat * (0.6 + 0.9 * c.Personality.Bravery))
        { SetGoal(c, Goal.Fight); c.Target = c.LastAttacker; return; }
        if (attacked) danger = c.LastAttacker;
        if (danger != null)
        {
            if (!wasRunning && !c.Hidden) { c.Deeds[(int)Deed.Fled]++; if ((c.NearKin >= 2 || c.Rules != 0) && RuleFlee(c, danger)) return; }
            if (c.Hidden) { SetGoal(c, Goal.Hide); return; }
            int hole = c.Species.UsesBurrows ? NearestBurrow(c, danger) : -1;
            if (hole >= 0) { SetGoal(c, Goal.Hide); c.GoalX = hole % W; c.GoalY = hole / W; return; }
            SetGoal(c, Goal.Flee); c.Target = danger; return;
        }
        if (wasRunning && c.Goal == Goal.Flee) { c.Deeds[(int)Deed.Escaped]++; GainXp(c, 1); if (c.Mind >= 6 && c.Target is { Alive: true } hunter) GotAway(c, hunter); if (c.Kills == 0 && c.Deeds[(int)Deed.Escaped] >= 100) FirstEver(c, "always_escaped"); }
        if (c.Hidden)
        {
            // Wait a moment before coming out again.
            if (!Rng.Chance(c.Feeding ? 0.15 : 0.03)) { SetGoal(c, Goal.Hide); return; }
            LeaveBurrow(c);
        }

        if (UseMagic(c, wounded)) return;
        if (c.Colony != null) { ThinkColony(c, prey, preyScore); return; }
        if (CovetsCore(c) && FindPath(c.X, c.Y, Core!.X, Core.Y, Roomy(12000)) is { } toHeart) { SetGoal(c, Goal.StrikeCore); c.Path = toHeart; return; }
        if (c.Goal is Goal.TakeCore or Goal.Loot || Rng.Chance(0.3) && SeekCore(c)) return;
        if (c.Species.UsesItems && c.Adult && Rng.Chance(0.3) && SeekLoot(c)) return;

        // 2. Food
        if ((c.Feeding || (hates || sawFoe) && prey != null || c.Species.Scavenger) && ChooseFood(c, prey, preyScore)) return;

        // 3. Family
        if (CanBreed(c, crowd))
        {
            if (rep.Mode == "split") { Split(c); return; }
            if (rep.Mode == "spores") { Spread(c); return; }
            if (rep.Mode == "birth" && c.Female && FindMate(c) is { } mate)
            { SetGoal(c, Goal.SeekMate); c.Target = mate; return; }
        }

        // 4. Free time
        if (_books.Count > 0 && ChaseBook(c)) return;
        if (memories != null && Rng.Chance(0.008) && SeekRevenge(c)) return;
        if (c.Goal == Goal.Hide && (c.X != c.GoalX || c.Y != c.GoalY)) return;
        if (c.Goal == Goal.Dig || c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
        if (c.Concept != null && (Rng.Chance(0.2) && SeekItself(c) || Rng.Chance(0.12) && OfferContract(c))) return;
        if (Places.Count > 0 && SeekPlace(c)) return;
        if (Floors.Count > 1 && ConsiderTravel(c, crowd)) return;
        if (!c.Feeding && StartTunnel(c)) return;
        if (c.Goal is Goal.Wander && (c.X != c.GoalX || c.Y != c.GoalY) && !Rng.Chance(0.05)) return;
        if (!c.Feeding && c.Species.RestsInBurrows && Rng.Chance(0.15) && NearestBurrow(c, null) is >= 0 and var home)
        { SetGoal(c, Goal.Hide); c.GoalX = home % W; c.GoalY = home / W; return; }
        if (!c.Feeding && Rng.Chance(0.75)) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return; }
        if (c.Master is { Alive: true } m && Dist(c, m) > 4 && CanSee(c.X, c.Y, m.X, m.Y))
        { SetGoal(c, Goal.Wander); c.GoalX = m.X; c.GoalY = m.Y; return; }
        if (!view.Company && NearestKin(c, sight, rep.CrowdRadius) is ({ } friend, > 3) && Rng.Chance(c.Species.Social * (0.3 + 0.7 * c.Personality.Sociability)))
        { SetGoal(c, Goal.Wander); c.GoalX = friend.X; c.GoalY = friend.Y; return; }
        Wander(c);
    }

    /// <summary>True if a hunts b. Raised undead spare the kin of their master.</summary>
    private static bool Hostile(Creature a, Creature b)
    {
        if (!a.Species.Hunts[b.Species.Index] || a.Oath != null || b.Oath != null) return false;
        // Prisoners, shopkeepers and those whom nobody has noticed are left alone, and leave others alone.
        if (a.SealedUntil > 0 || b.SealedUntil > 0) return false;
        if (a.Person is { Wounded: true } || b.Person is { Wounded: true }) return false;
        if (a.Person != null && b.Person != null) return false; // whoever has a card belongs to the guild, scales or not
        if (a.Captor != null || b.Captor != null || a.Shop != null || b.Shop != null || a.Sneaking || b.Sneaking) return false;
        if ((a.FosterLineage | b.FosterLineage) != 0 && FosterPeace(a, b)) return false;
        // Nobody attacks the companions of their own kin, and companions of one master get along.
        if (b.Master != null && (b.Master.Species.LineageIndex == a.Species.LineageIndex || a.Master != null && a.Master.Species.LineageIndex == b.Master.Species.LineageIndex)) return false;
        return a.Master == null || a.Master.Species.Lineage != b.Species.Lineage;
    }

    /// <summary>Skills used outside of a fight: healing kin and raising the dead.</summary>
    private bool UseMagic(Creature c, Creature? wounded)
    {
        if (!c.KnowsMagic || TickCount < c.NextCast || _deadAir.Count > 0 && InDeadAir(c)) return false;
        foreach (var s in c.Skills)
        {
            if (s.Def.Active is not { } a || c.Mp < a.Mana) continue;
            if (a.Kind == ActiveKind.Heal)
            {
                var patient = c.Hp < c.MaxHp * 0.6 ? c : wounded;
                if (patient == null || Dist(c, patient) > a.Range) continue;
                patient.Hp = Math.Min(patient.MaxHp, patient.Hp + (a.Power * (0.8 + 0.2 * s.Level) + c.Magic * 0.5) * s.Power * (1 + c.Mod(Stat.SpellPower)));
                patient.Poison = 0;
                Remember(patient, c, 0.2, Cause.Healed);
                Show("heal", patient.X, patient.Y);
                c.Deeds[(int)Deed.Healed]++;
                GainXp(c, 3);
                Cast(c, a);
                return true;
            }
            if (a.Kind == ActiveKind.Ward)
            {
                // Around whoever is being attacked, itself first.
                var guarded = TickCount - c.LastHurt < 40 && c.Ward <= 0 ? c : wounded is { Ward: <= 0 } && TickCount - wounded.LastHurt < 60 && Dist(c, wounded) <= a.Range ? wounded : null;
                if (guarded == null) continue;
                guarded.Ward = a.Power * (0.8 + 0.2 * s.Level) * s.Power * (1 + c.Mod(Stat.SpellPower));
                guarded.WardUntil = TickCount + 100;
                Show("bless", guarded.X, guarded.Y);
                GainXp(c, 2);
                Cast(c, a);
                return true;
            }
            if (a.Kind == ActiveKind.Summon && TrySummon(c, s, a)) return true;
            if (a.Kind == ActiveKind.Tame && TryTame(c, s, a)) return true;
            if (a.Kind == ActiveKind.RaiseDead && c.Minions < 1 + s.Level / 2)
            {
                var body = Corpses.Find(k => CanRise(k) && k.Body.Species.Lineage != c.Species.Lineage
                    && Dist(c.X, c.Y, k.X, k.Y) <= a.Range && CanSee(c.X, c.Y, k.X, k.Y));
                if (body == null || Raise(body, c, "raised") == null) continue;
                GainXp(c, 5);
                Cast(c, a);
                return true;
            }
        }
        return false;
    }

    private void Cast(Creature c, ActiveDef a)
    {
        c.Mp -= a.Mana;
        c.NextCast = TickCount + a.CooldownTicks;
        c.Deeds[(int)Deed.SkillsUsed]++;
    }

    private bool TryBolt(Creature c, Creature v)
    {
        // Bows and the like shoot without mana.
        if (c.Equipped(ItemSlot.Weapon) is { Def.Range: > 1, Condition: > 0 } bow && TickCount >= c.NextAttack && Dist(c, v) is > 1 and var far && far <= bow.Def.Range && CanSee(c.X, c.Y, v.X, v.Y))
        {
            c.NextAttack = TickCount + 14;
            WearDown(c, ItemSlot.Weapon);
            Bolts.Add(new Bolt(c.X, c.Y, v.X, v.Y, Element.None, TickCount));
            if (!Rng.Chance(Math.Clamp(0.7 + (c.Agility - v.Agility) * 0.02 - v.Mod(Stat.Dodge), 0.2, 0.95))) { v.Deeds[(int)Deed.Dodged]++; return true; }
            c.Deeds[(int)Deed.Hits]++;
            double hit = (c.Agility * 0.5 + c.Strength * 0.3) * (1 + c.Mod(Stat.Damage)) * Rng.Range(0.7, 1.3) - v.Endurance * 0.25 - v.Mod(Stat.Armor);
            if (c.Mod(Stat.Venom) > 0) AddPoison(v, c.Mod(Stat.Venom), c);
            Harm(c, v, Math.Max(Least(c, v, (c.Agility * 0.5 + c.Strength * 0.3) * (1 + c.Mod(Stat.Damage))), hit));
            return true;
        }
        if (TickCount < c.NextCast || _deadAir.Count > 0 && c.HasBolt && InDeadAir(c)) return false;
        if (Has(c, SkillRule.EchoOfThePlace) && CastEcho(c, v)) return true; // skill rules
        foreach (var s in c.Skills)
        {
            if (s.Def.Active is not { Kind: ActiveKind.Bolt or ActiveKind.Blast } a || c.Mp < a.Mana || Dist(c, v) > a.Range) continue;
            if (!CanSee(c.X, c.Y, v.X, v.Y)) return false;
            Cast(c, a);
            Bolts.Add(new Bolt(c.X, c.Y, v.X, v.Y, a.Element, TickCount));
            double damage = (a.Power * (0.8 + 0.2 * s.Level) + c.Magic * 0.7) * s.Power * (1 + c.Mod(Stat.SpellPower)) * Rng.Range(0.8, 1.2);
            if (s.Def.Rule == SkillRule.SecretWord) damage *= Secrecy; // skill rules
            _lastSpells[SpellSpot(c)] = (s.Def, c.Id, c.FullName);
            if (a.Kind == ActiveKind.Blast)
                for (int n = Creatures.Count - 1; n >= 0; n--)
                {
                    var o = Creatures[n];
                    if (o == v || o == c || !o.Alive || o.Hidden || o.Floor != v.Floor || Dist(o, v) > a.Radius || o.Species.LineageIndex == c.Species.LineageIndex || o.Species.Untouchable || o.Master == c || o.Person != null && c.Person != null) continue;
                    Harm(c, o, damage * 0.6 * (a.Element == Element.Fire ? 1 - Math.Min(0.9, o.Mod(Stat.FireResistance)) : 1));
                }
            if (a.Element == Element.Poison) { AddPoison(v, damage, c); damage *= 0.2; }
            if (a.Element == Element.Fire)
            {
                damage *= 1 - Math.Min(0.9, v.Mod(Stat.FireResistance));
                v.Deeds[(int)Deed.Burned] += damage / v.MaxHp;
            }
            if (v.Species.Undead) damage *= a.Element == Element.Light ? 2 : a.Element == Element.Dark ? 0.4 : 1;
            Harm(c, v, c.Person == null || a.Element == Element.Poison ? damage : Math.Max(damage, Least(c, v, 0)));
            if (v.Alive) v.Deeds[(int)Deed.SpellsSurvived]++;
            Show("burst", v.X, v.Y, c.Attunement);
            return true;
        }
        return false;
    }

    public readonly record struct Bolt(int X0, int Y0, int X1, int Y1, Element Element, long Tick);
    /// <summary>Spells of the last moments, for display.</summary>
    public List<Bolt> Bolts { get; } = [];

    private void AddPoison(Creature v, double amount, Creature? by)
    {
        amount *= 1 - Math.Min(0.95, v.Mod(Stat.PoisonResistance));
        if (amount <= 0 || v.Species.Undead || v.Species.Bloodless) return;
        v.Poison = Math.Min(v.Poison + amount, v.MaxHp * 1.5);
        v.Poisoner = by;
        v.Deeds[(int)Deed.Poisoned] += amount / v.MaxHp;
    }

    /// <summary>The burrows within nine steps of every tile, closest first, all in one list. _burrowStart tells where a tile begins.</summary>
    [NotSaved] private int[] _burrowsNear = [], _burrowStart = [];
    private ReadOnlySpan<int> BurrowsNear(int tile)
    {
        if (_burrowStart.Length == 0) MapBurrows();
        return _burrowsNear.AsSpan(_burrowStart[tile], _burrowStart[tile + 1] - _burrowStart[tile]);
    }

    private void MapBurrows()
    {
        var start = new int[W * H + 2];
        // First count, then fill.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int d = 0; d < 10; d++)
                foreach (int b in BurrowTiles)
                {
                    int bx = b % W, by = b / W, top = FloorOf(by) * FloorHeight;
                    for (int y = Math.Max(top, by - d); y <= Math.Min(top + FloorHeight - 1, by + d); y++)
                        for (int x = bx - d, step = d == 0 || Math.Abs(y - by) == d ? 1 : 2 * d; x <= bx + d; x += step)
                        {
                            if (x < 0 || x >= W) continue;
                            if (pass == 0) start[y * W + x + 2]++; else _burrowsNear[start[y * W + x + 1]++] = b;
                        }
                }
            if (pass == 1) break;
            for (int i = 1; i < start.Length; i++) start[i] += start[i - 1];
            _burrowsNear = new int[start[^1]];
        }
        _burrowStart = start;
    }

    /// <summary>A burrow with space that can be reached before the danger gets there.</summary>
    private int NearestBurrow(Creature c, Creature? danger)
    {
        foreach (int b in BurrowsNear(c.Y * W + c.X))
        {
            if (_burrowUse[b] >= Def.BurrowSpace) continue;
            int x = b % W, y = b / W;
            if (danger != null && Dist(danger.X, danger.Y, x, y) < Dist(c.X, c.Y, x, y)) continue;
            if (CanSee(c.X, c.Y, x, y)) return b;
        }
        return -1;
    }

    private void LeaveBurrow(Creature c)
    {
        if (!c.Hidden) return;
        c.Hidden = false;
        _burrowUse[c.Y * W + c.X]--;
    }

    private static void SetGoal(Creature c, Goal goal)
    {
        c.Goal = goal;
        c.TargetCorpse = null;
        c.Target = null;
        if (goal is not (Goal.SeekMate or Goal.Travel)) c.Path = null;
    }

    private void Wander(Creature c)
    {
        int range = (int)(5 + 9 * c.Personality.Curiosity) + (c.Feeding ? 5 : 0);
        double bound = c.Species.BoundToMana;
        if (bound > 0)
        {
            // Drawn towards dense mana, and content to roam once there.
            int bx = -1, by = -1;
            double best = Math.Min(bound, Mana[c.Y * W + c.X]);
            for (int i = 0; i < 12; i++)
            {
                int x = c.X + Rng.Between(-range, range), y = c.Y + Rng.Between(-range, range);
                if (!Open(x, y) || Mana[y * W + x] < best || Shuns(c, y * W + x) || !CanSee(c.X, c.Y, x, y)) continue;
                (bx, by, best) = (x, y, Math.Min(bound, Mana[y * W + x]));
            }
            SetGoal(c, bx < 0 ? Goal.Idle : Goal.Wander);
            (c.GoalX, c.GoalY) = (bx, by);
            return;
        }
        // Attuned creatures feel at home in their element and rarely leave it.
        bool homely = c.AttunementStrength > 0.3 && c.Zone == c.Attunement && Rng.Chance(0.9);
        // Whoever belongs into a landscape looks for a way that stays in it.
        bool native = !homely && !c.Feeding && c.Biome is { } here && here.HomeOf[c.Species.Index];
        for (int i = 0; i < (homely || native ? 14 : 8); i++)
        {
            int x = c.X + Rng.Between(-range, range), y = c.Y + Rng.Between(-range, range);
            if (!Open(x, y) || c.Person != null && NearNest(y * W + x) || homely && KindAt(y * W + x) != c.Attunement || native && i < 9 && !Content.Biomes[Biome[y * W + x]].HomeOf[c.Species.Index] || !CanSee(c.X, c.Y, x, y)) continue;
            SetGoal(c, Goal.Wander);
            c.GoalX = x; c.GoalY = y;
            return;
        }
        SetGoal(c, Goal.Idle);
    }

    /// <summary>Distance of the tiles in a row from five steps left to five steps right, plus 2 as in the score.</summary>
    private static readonly Vector256<float> MossSteps0 = Vector256.Create(7f, 6, 5, 4, 3, 2, 3, 4), MossSteps1 = Vector256.Create(5f, 6, 7, 0, 0, 0, 0, 0);

    private bool ChooseFood(Creature c, Creature? prey, double preyScore)
    {
        var diet = c.Species.Diet;
        double best = preyScore;
        Corpse? corpse = null;
        int cx = c.X, cy = c.Y, floor = FloorOf(cy);
        if (diet.Corpses > 0 && (c.Feeding || c.Species.Scavenger))
        {
            int range = c.Species.Scavenger ? c.Sight + 6 : c.Sight;
            foreach (var k in _corpsesByFloor[floor])
            {
                int d = Math.Max(Math.Abs(cx - k.X), Math.Abs(cy - k.Y));
                if (d > range || k.Energy <= 0 || c.Species.Scavenger && TickCount < k.SmellTick) continue;
                double score = Math.Min(k.Energy, c.MaxEnergy) * diet.Corpses * 1.5 / (d + 2);
                if (score > best && CanSee(c.X, c.Y, k.X, k.Y)) { best = score; corpse = k; }
            }
        }

        int mossX = -1, mossY = -1;
        if (diet.Moss > 0 && c.Feeding)
        {
            // Row by row, beginning with its own. Eight tiles at once are compared with the least that could still win.
            // Of equal tiles the first in reading order wins.
            const int r = 5;
            int w = W, top = floor * FloorHeight + 1, bottom = top + FloorHeight - 3, left = cx - r;
            double energy = Def.MossEnergy;
            var moss = Moss;
            uint inside = 0x7FFu & uint.MaxValue << Math.Max(0, 1 - left) & uint.MaxValue >> Math.Max(0, 31 - (w - 2 - left));
            for (int n = 0; n <= 2 * r; n++)
            {
                int far = (n + 1) / 2, y = (n & 1) == 0 ? cy - far : cy + far;
                if (1 * energy * diet.Moss / (far + 2) < best) break; // not even full moss would do
                if (y < top || y > bottom) continue;
                // A little lower than exact, because the score below decides.
                var (one, least) = (Vector256.Create((float)(best / (energy * diet.Moss) * 0.9999)), Vector256.Create(0.15f));
                var (d0, d1) = (Vector256.Max(MossSteps0, Vector256.Create(far + 2f)), Vector256.Max(MossSteps1, Vector256.Create(far + 2f)));
                uint good = Vector256.GreaterThanOrEqual(Vector256.Create(moss, y * w + left), Vector256.Max(least, one * d0)).ExtractMostSignificantBits()
                    | Vector256.GreaterThanOrEqual(Vector256.Create(moss, y * w + left + 8), Vector256.Max(least, one * d1)).ExtractMostSignificantBits() << 8;
                for (good &= inside; good != 0; good &= good - 1)
                {
                    int x = left + BitOperations.TrailingZeroCount(good);
                    double score = moss[y * w + x] * energy * diet.Moss / (Math.Max(Math.Abs(cx - x), far) + 2);
                    if (score > best || score == best && mossX >= 0 && (y < mossY || y == mossY && x < mossX))
                        if (CanSee(cx, cy, x, y)) { best = score; mossX = x; mossY = y; }
                }
            }
        }

        // Scavengers smell bodies behind walls and find a way around.
        if (corpse == null && mossX < 0 && prey == null && c.Species.Scavenger && Corpses.Count > 0)
        {
            if (c.Goal == Goal.Scavenge && c.TargetCorpse is { Energy: > 0 } && c.Path is { Count: > 0 }) return true;
            if (Rng.Chance(0.1))
            {
                int near = 21;
                foreach (var k in _corpsesByFloor[floor])
                {
                    int d = Dist(c.X, c.Y, k.X, k.Y);
                    if (d < near && k.Energy > 1 && TickCount >= k.SmellTick) { near = d; corpse = k; }
                }
                if (corpse != null && FindPath(c.X, c.Y, corpse.X, corpse.Y, 1200) is { } way)
                { SetGoal(c, Goal.Scavenge); c.TargetCorpse = corpse; c.Path = way; return true; }
                corpse = null;
            }
        }

        if (mossX >= 0) { SetGoal(c, Goal.Graze); c.GoalX = mossX; c.GoalY = mossY; return true; }
        if (corpse != null) { SetGoal(c, Goal.Scavenge); c.TargetCorpse = corpse; return true; }
        if (prey != null) { SetGoal(c, Goal.Hunt); c.Target = prey; return true; }
        return false;
    }

    // ---- Acting ----

    private void Act(Creature c)
    {
        double speed = c.Pace;
        if (!Hurries[(int)c.Goal]) speed *= c.Colony == null && c.Person == null ? 0.5 : 0.8;
        c.MoveBudget = c.Species.Rooted ? 0 : Math.Min(1.5, c.MoveBudget + speed / 10);

        if (c.Goal is Goal.Rest or Goal.Idle) return;
        switch (c.Goal)
        {
            case Goal.Flee:
                if (c.Target is { Alive: true }) StepAway(c, c.Target);
                break;
            case Goal.Hide:
                if (c.Hidden) { Nibble(c); break; }
                if (c.X != c.GoalX || c.Y != c.GoalY) { StepTowards(c, c.GoalX, c.GoalY); break; }
                int hole = c.Y * W + c.X;
                if (!Burrow[hole] || _burrowUse[hole] >= Def.BurrowSpace) { c.Goal = Goal.Idle; break; }
                c.Deeds[(int)Deed.Hidden]++;
                _burrowUse[hole]++;
                c.Hidden = true;
                break;
            case Goal.Hunt:
            case Goal.Fight:
                if (c.Target is not { Alive: true, Hidden: false }) { c.Goal = Goal.Idle; break; }
                if (c.StagedUntil > TickCount) { PlayBlow(c); break; }
                if (TryBolt(c, c.Target)) break;
                if (Dist(c, c.Target) <= c.Species.Reach && (c.Species.Reach == 1 || CanSee(c.X, c.Y, c.Target.X, c.Target.Y))) Attack(c, c.Target);
                else StepTowards(c, c.Target.X, c.Target.Y);
                break;
            case Goal.Scavenge:
                var k = c.TargetCorpse;
                if (k == null || k.Energy <= 0) { c.Goal = Goal.Idle; break; }
                if (Dist(c.X, c.Y, k.X, k.Y) > 1) { if (c.Path is { Count: > 0 }) FollowPath(c); else StepTowards(c, k.X, k.Y); break; }
                double bite = Math.Min(k.Energy, c.Species.MaxEnergy / (c.Species.Scavenger ? 60.0 : 100.0));
                k.Energy -= bite;
                CorpseStats[c.Species.Lineage] = CorpseStats.GetValueOrDefault(c.Species.Lineage) + bite;
                MaybeInfect(c, k);
                Gain(c, bite * c.Species.Diet.Corpses * (1 + c.Mod(Stat.CorpseFood)));
                if (k.Core > 0 && WantsCore(c)) { double core = k.Core; k.Core = 0; AbsorbCore(c, core, k.Body.FullName); }
                if (!c.Alive) break; // its own core broke
                if (k.HasPickaxe && !c.HasPickaxe && c.Mind >= 12) { k.HasPickaxe = false; c.HasPickaxe = true; c.Log(TickCount, $"Took the pickaxe of {k.Body.FullName}"); }
                if (c.Colony != null && k.Energy > 8) NoteFood(c.Colony, k.X, k.Y, TickCount + 300);
                c.Deeds[(int)Deed.CorpsesEaten] += bite / k.FullEnergy;
                GainBiomass(c, k.Body, bite / k.FullEnergy);
                if (k.Items.Count > 0) LootCorpse(c, k);
                if (!k.Harvested || k.Bag.Count > 0) Harvest(c, k);
                if (c.Species.Scavenger) GainXp(c, bite * 0.5);
                if (k.Energy <= 0.01) { Absorb(c, k); if (k.Body.Notable) EatName(c, k); }
                break;
            case Goal.Graze:
                if (c.X != c.GoalX || c.Y != c.GoalY) { StepTowards(c, c.GoalX, c.GoalY); break; }
                int i = c.Y * W + c.X;
                // Those who live on mana only nibble. Otherwise a hungry slime would clear ten times the ground a rat needs.
                float eaten = Math.Min(Moss[i], c.Species.Diet.Moss >= 0.5 || c.Species.Diet.Mana <= 0 ? 0.04f : 0.012f);
                Moss[i] -= eaten;
                c.Deeds[(int)Deed.MossEaten] += eaten;
                c.Biomass += eaten * 0.05;
                GainXp(c, eaten * 0.6);
                Gain(c, eaten * Def.MossEnergy * c.Species.Diet.Moss);
                break;
            case Goal.SeekMate:
                if (c.Target is not { Alive: true } mate) { c.Goal = Goal.Idle; break; }
                if (Dist(c, mate) <= 1) Conceive(c, mate);
                else if (CanSee(c.X, c.Y, mate.X, mate.Y)) StepTowards(c, mate.X, mate.Y);
                else FollowPath(c);
                break;
            case Goal.Wander:
                StepTowards(c, c.GoalX, c.GoalY);
                break;
            case Goal.Travel:
                FollowPath(c);
                break;
            case Goal.Dig:
                Dig(c);
                break;
            case Goal.Haul:
                StepHome(c);
                break;
            case Goal.Loot:
                Loot(c);
                break;
            case Goal.Harvest:
                HarvestStep(c);
                break;
            case Goal.StrikeCore:
                StrikeCore(c);
                break;
            case Goal.TakeCore:
                TakeCore(c);
                break;
        }
    }

    /// <summary>Moss-eaters inside a burrow reach a little moss around the entrance.</summary>
    private void Nibble(Creature c)
    {
        if (c.Species.Diet.Moss < 0.5 || c.Energy > c.MaxEnergy * 0.8) return;
        int tile = c.Y * W + c.X, best = tile;
        foreach (var (dx, dy) in Dirs)
            if (Moss[tile + dy * W + dx] > Moss[best]) best = tile + dy * W + dx;
        float bite = Math.Min(Moss[best], 0.0015f);
        Moss[best] -= bite;
        Eat(c, bite * Def.MossEnergy * c.Species.Diet.Moss);
    }

    /// <summary>Members of a colony fill up first and carry the rest home.</summary>
    private static void Gain(Creature c, double food)
    {
        if (c.Colony == null || c.Energy < c.MaxEnergy * 0.85) { Eat(c, food); return; }
        c.Carry += food;
        if (c.Carry >= c.Species.CarryCapacity) c.Goal = Goal.Idle;
    }

    private static void Eat(Creature c, double energy) => c.Energy = Math.Min(c.MaxEnergy, c.Energy + energy);

    private void Attack(Creature a, Creature v)
    {
        if (TickCount < a.NextAttack) return;
        a.NextAttack = TickCount + 10;
        double hit = Math.Clamp(0.65 + (a.Agility - v.Agility) * 0.025 - v.Mod(Stat.Dodge), 0.15, 0.95);
        if (v.EvolvingTo != null) hit = 1;
        if (!Rng.Chance(hit)) { v.Deeds[(int)Deed.Dodged]++; if (v.LastAttacker == null) v.LastAttacker = a; v.LastHurt = TickCount; return; }
        a.Deeds[(int)Deed.Hits]++;
        if (a.Species.EatsGear && EatGear(a, v)) return;
        WearDown(a, ItemSlot.Weapon);
        double damage = Math.Max(Least(a, v, a.Strength * (1 + a.Mod(Stat.Damage) + a.Inspired)), a.Strength * (1 + a.Mod(Stat.Damage) + a.Inspired) * Rng.Range(0.7, 1.3) - v.Endurance * 0.3 - v.Mod(Stat.Armor));
        if (a.Mod(Stat.Venom) > 0) AddPoison(v, a.Mod(Stat.Venom), a);
        // Poison means nothing to the dead, but acid dissolves them.
        if (v.Species.Undead) damage += a.Mod(Stat.Acid) * 1.0;
        double acid = v.Mod(Stat.Acid);
        if (acid > 0 && !a.Species.Undead) AddPoison(a, acid, v);
        Harm(a, v, damage);
        if (acid > 0 && a.Species.Undead && v.Alive) Harm(v, a, acid * 0.5);
    }

    private void Harm(Creature a, Creature v, double damage)
    {
        if (v.Person is { Wounded: true } && !InTown(v)) return; // nobody looks twice at somebody who lies on the ground
        if ((a.Rules | v.Rules) != 0 || _makers.Count > 0) damage = RuleBlow(a, v, damage); // skill rules
        if (a.Species.Undead) damage *= 1 - Math.Min(0.9, v.Mod(Stat.UndeadWard));
        if (v.Person != null) damage = Most(a, v, damage);
        if (v.Ward > 0)
        {
            double kept = v.WardUntil > TickCount ? Math.Min(v.Ward, damage) : v.Ward;
            if (v.WardUntil > TickCount) damage -= kept;
            v.Ward -= kept;
        }
        v.Hp -= damage;
        WearDown(v, ItemSlot.Armor);
        Show("hit", v.X, v.Y);
        v.Deeds[(int)Deed.Hurt] += damage / v.MaxHp;
        if (v.Hp > 0 && v.Hp < v.MaxHp * 0.25) { v.Deeds[(int)Deed.NearDeath]++; if (v.Mind >= 8) OfferLoan(a, v); }
        if (v.Person == null || a.Person == null) v.LastAttacker = a; // among members of the guild it was an accident
        v.LastHurt = TickCount;
        v.LastHarm = $"{a.FullName} ({a.Species.Name})";
        if (v.Person is { Rank: >= 3 } && v.Hp > 0 && AnotherWorldCalls(v)) return;
        if (v.Hp > 0 && v.Hp < v.MaxHp * 0.25 && v.Species.LineageIndex != a.Species.LineageIndex) Remember(v, a, -0.35, Cause.NearlyKilled);
        if (v.Colony != null) RaiseAlarm(v, a);
        if (a != v && v.Hp < v.MaxHp * 0.3 && (v.RivalId != 0 || a.RivalId == 0) && BoutEnds(a, v)) return;
        if (v.Promised && v.Hp <= 0 && LuckHolds(v, a)) return;
        // Skill rules: whoever has a way out takes it now, or somebody beside it has one.
        if (v.Rules != 0 && v.Hp < v.MaxHp * 0.5 && LastChance(a, v)) return;
        if (_pockets.Count > 0 && v.Hp > 0 && v.Hp < v.MaxHp * 0.35 && Pocket(a, v)) return;
        if (v.Hp > 0) return;
        if (v.Person != null && (TakePrisoner(a, v) || OnlyWounded(a, v))) return;
        Die(v, $"being killed by {A(a.Species.Name.ToLowerInvariant())}", a);
        CreditKill(a, v);
    }

    private void MoveTo(Creature c, int x, int y)
    {
        if (c.Hidden) LeaveBurrow(c); // whoever moves is no longer hidden
        if (c.Species.Greens && !Rock[y * W + x]) Moss[y * W + x] = Math.Min(1, Moss[y * W + x] + 0.4f);
        bool stairs = Math.Abs(y - c.Y) > 1 && FloorOf(y) != FloorOf(c.Y);
        if (stairs) { StairsUsed++; PassStairs(c, c.Y * W + c.X, y * W + x); if (!c.Alive) return; }
        if (stairs && c.Kills == 0 && c.Person != null && FloorOf(y) == Floors.Count - 1) FirstEver(c, "peaceful_depths");
        (c.PrevX, c.PrevY) = stairs ? (x, y) : (c.X, c.Y);
        c.X = x; c.Y = y;
        (_spotX[c.NextInBucket], _spotY[c.NextInBucket]) = ((short)x, (short)y);

        c.LastMoveTick = TickCount;
        c.MoveBudget -= 1;
        if (Traps.Count > 0 && Traps.TryGetValue(y * W + x, out var trap)) StepOnTrap(c, trap);
    }

    private void StepTowards(Creature c, int tx, int ty)
    {
        if (c.MoveBudget < 1) return;
        // The straight way is always the best one if it is open.
        int sx = Math.Sign(tx - c.X), sy = Math.Sign(ty - c.Y);
        if ((sx | sy) != 0 && !Rock[(c.Y + sy) * W + c.X + sx]) { MoveTo(c, c.X + sx, c.Y + sy); return; }
        int best = int.MaxValue, bx = c.X, by = c.Y;
        foreach (var (dx, dy) in Dirs)
        {
            int x = c.X + dx, y = c.Y + dy;
            if (!Open(x, y)) continue;
            int d = (x - tx) * (x - tx) + (y - ty) * (y - ty);
            if (d < best) { best = d; bx = x; by = y; }
        }
        if (best < (c.X - tx) * (c.X - tx) + (c.Y - ty) * (c.Y - ty)) MoveTo(c, bx, by);
        else if (c.Goal == Goal.Wander) c.Goal = Goal.Idle; // blocked, think again
    }

    private void StepAway(Creature c, Creature from)
    {
        if (c.MoveBudget < 1) return;
        double best = double.MinValue;
        int bx = c.X, by = c.Y;
        foreach (var (dx, dy) in Dirs)
        {
            int x = c.X + dx, y = c.Y + dy;
            if (!Open(x, y)) continue;
            double d = Math.Sqrt((x - from.X) * (x - from.X) + (y - from.Y) * (y - from.Y)) + Rng.NextDouble() * 0.4;
            // Prefer tiles that do not lead into a dead end.
            foreach (var (ex, ey) in Dirs) if (Open(x + ex, y + ey)) d += 0.06;
            if (d > best) { best = d; bx = x; by = y; }
        }
        if (bx != c.X || by != c.Y) MoveTo(c, bx, by);
    }

    private void FollowPath(Creature c, Goal otherwise = Goal.Idle)
    {
        if (c.Path == null || c.Path.Count == 0) { c.Goal = otherwise; return; }
        if (c.MoveBudget < 1) return;
        int next = c.Path[^1];
        if (Dist(c.X, c.Y, next % W, next / W) > 1 && StairsTo(c.Y * W + c.X) != next) { c.Path = null; c.Goal = otherwise; return; }
        c.Path.RemoveAt(c.Path.Count - 1);
        MoveTo(c, next % W, next / W);
    }

    // ---- Breeding ----

    private bool CanBreed(Creature c, int crowd)
    {
        var r = c.Species.Reproduction;
        return c.Adult && r.Mode is "birth" or "split" or "spores" && !c.Pregnant && TickCount >= c.NextBreed && HasRoom(c)
            && c.Energy >= c.MaxEnergy * r.MinEnergy && (crowd < r.CrowdLimit || Emptiness > 1 && c.Species.Grazes && crowd < r.CrowdLimit * Emptiness);
    }

    /// <summary>In a crowd of its own kind everybody waits longer, also for the first young.</summary>
    private bool HasRoom(Creature c)
    {
        double crowding = Crowding(c.Species, c.Floor);
        return crowding <= 1 || TickCount - Math.Max(c.NextBreed, c.BirthTick + c.Species.MaturityDays * Def.TicksPerDay) >= (crowding - 1) * c.Species.Reproduction.CooldownDays * Def.TicksPerDay;
    }

    /// <summary>Walks outward from the female until it meets a suitable male, and remembers the way.</summary>
    private Creature? FindMate(Creature c)
    {
        if (c.Goal == Goal.SeekMate && c.Target is { Alive: true } current && Dist(c, current) <= 1) return current;
        const int range = 30;
        Creature? best = null;
        double bestScore = double.MinValue;
        int cx = c.X, cy = c.Y, lineage = c.Species.LineageIndex;
        for (int i = 0; i < Creatures.Count; i++)
        {
            if (Math.Abs(cx - _spotX[i]) > range || Math.Abs(cy - _spotY[i]) > range || _spotLineage[i] != lineage) continue;
            var o = _spots[i];
            if (o.EvolvingTo != null || o.Species.Reproduction.Mode != "birth" || o.Female || !o.Alive || !o.Adult || o.Energy < o.MaxEnergy * 0.35) continue;
            int d = Dist(c, o);
            if (d > range) continue;
            double score = (o.Level + o.Species.Tier * 8) * 2 + o.Genes.Strength * 4 - d; // strong males are worth a detour
            if (score > bestScore || score == bestScore && o.Id < best!.Id) { bestScore = score; best = o; } // of equals the oldest
        }
        if (best == null || CanSee(c.X, c.Y, best.X, best.Y)) return best;
        c.Path = FindPath(c.X, c.Y, best.X, best.Y, 2500);
        return c.Path == null ? null : best;
    }

    /// <summary>Shortest way as a list of tiles from end to start, or null. FindPath gives the same result faster.</summary>
    private List<int>? WalkOutward(int start, int end, int limit)
    {
        _pathStamp++;
        _pathQueue.Clear();
        _pathQueue.Enqueue(start);
        _pathMark[start] = _pathStamp;
        while (_pathQueue.Count > 0 && limit-- > 0)
        {
            int p = _pathQueue.Dequeue();
            if (p == end)
            {
                var path = new List<int>();
                for (; p != start; p = _pathFrom[p]) path.Add(p);
                return path;
            }
            foreach (var (dx, dy) in Dirs)
            {
                int q = p + dy * W + dx;
                if (Rock[q] || _pathMark[q] == _pathStamp) continue;
                _pathMark[q] = _pathStamp;
                _pathFrom[q] = p;
                _pathQueue.Enqueue(q);
            }
            int link = _link[p] - 1;
            if (link < 0 || _pathMark[link] == _pathStamp) continue;
            _pathMark[link] = _pathStamp;
            _pathFrom[link] = p;
            _pathQueue.Enqueue(link);
        }
        return null;
    }

    private void Conceive(Creature mother, Creature father)
    {
        mother.BirthDue = TickCount + (long)(mother.Species.Reproduction.GestationDays * Def.TicksPerDay);
        mother.PendingFather = father;
        mother.Goal = Goal.Idle;
        mother.Target = null;
    }

    private void SetCooldown(Creature c) => c.NextBreed = TickCount
        + (long)(c.Species.Reproduction.CooldownDays * Law.Breeding * Def.TicksPerDay * (1 + Rng.Bell() * 0.25) * (c.Biome is { } b && b.HomeOf[c.Species.Index] ? 0.8 : 1) / (Emptiness > 1 && c.Species.Grazes ? Math.Sqrt(Emptiness) : 1));

    private void GiveBirth(Creature m)
    {
        m.BirthDue = -1;
        var father = m.PendingFather!;
        m.PendingFather = null;
        SetCooldown(m);
        var r = m.Species.Reproduction;
        int litter = Rng.Between(r.LitterMin, r.LitterMax);
        double share = m.Species.Child.MaxEnergy * 0.4 * 0.5; // half a full stomach for each newborn
        int born = 0;
        for (int i = 0; i < litter && m.Energy > share * 1.2; i++)
        {
            m.Energy -= share;
            var c = Create(m.Species.Child, m.X, m.Y);
            c.Genes = Genes.Mix(m.Genes, father.Genes, Rng);
            c.Personality = Personality.Mix(m.Personality, father.Personality, Rng);
            c.MotherId = m.Id; c.MotherName = m.FullName;
            c.FatherId = father.Id; c.FatherName = father.FullName;
            c.Elders = EldersOf(m, father);
            c.Generation = Math.Max(m.Generation, father.Generation) + 1;
            c.ShelterUntil = m.ShelterUntil;
            c.Maturity = 0.4;
            c.Refresh();
            c.Energy = Math.Min(share, c.MaxEnergy);
            c.Log(TickCount, $"Born to {m.FullName} and {father.FullName}");
            BornSkills(c, m, father);
            c.Hp = c.MaxHp;
            c.Mp = c.MaxMp;
            _newborn.Add(c);
            if (m.Memories.Count > 0) TellGrudges(c, m);
            if (father.Memories.Count > 0) TellGrudges(c, father);
            born++;
        }
        m.Children += born;
        father.Children += born;
        m.Deeds[(int)Deed.Children] += born;
        father.Deeds[(int)Deed.Children] += born;
        if (born > 0) Record(Importance.Minor, $"{m.FullName} gave birth to {born} young", m);
    }

    private void Split(Creature m)
    {
        SetCooldown(m);
        m.Energy *= 0.5;
        var c = Create(m.Species.Child, m.X, m.Y);
        c.Genes = Genes.Mix(m.Genes, m.Genes, Rng);
        c.Personality = Personality.Mix(m.Personality, m.Personality, Rng);
        c.MotherId = m.Id; c.MotherName = m.FullName;
        c.Generation = m.Generation + 1;
        c.Maturity = 0.4;
        c.Refresh();
        c.Energy = Math.Min(m.Energy, c.MaxEnergy);
        c.Log(TickCount, $"Split from {m.FullName}");
        BornSkills(c, m, null);
        c.Hp = c.MaxHp;
        c.Mp = c.MaxMp;
        c.NextBreed = TickCount + (long)(m.Species.Reproduction.CooldownDays * Law.Breeding * Def.TicksPerDay);
        _newborn.Add(c);
        m.Children++;
        m.Deeds[(int)Deed.Children]++;
        m.Log(TickCount, $"Split. {c.Name} came into being");
    }
}
