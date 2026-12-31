namespace IsekaiSim;

public enum WaveRate { Usual, Off, Rare, Often }

/// <summary>
/// Strong monsters live on dense mana, and the deeper a floor lies, the denser it is. So the strongest gather far below, and
/// where the air is too thin for them they are weaker and look for the way down. Keepers and guardians are fed by the dungeon
/// itself. Now and then a wave of mana rises through all floors, and then the strong can go where they never could before.
/// </summary>
public sealed partial class World
{
    /// <summary>Highest strength of the wave that is running, 0 if there is none.</summary>
    public double WaveStrength { get; private set; }
    public long WaveStart { get; private set; }
    public long WaveEnd { get; private set; }
    public int Waves { get; private set; }
    /// <summary>How many monsters have come up to the town with a wave.</summary>
    public int Surfaced { get; private set; }
    private readonly List<Creature> _climbers = [];
    /// <summary>Somebody has already reached the town with this wave.</summary>
    private bool _landed;

    /// <summary>The highest floor this wave will reach: 0 is the surface. Most waves turn back long before.</summary>
    public int WaveReach { get; private set; }

    [NotSaved] private double[] _tide = [];
    [NotSaved] private long _tideAt = -1;

    /// <summary>
    /// What the wave adds to the mana of a floor right now. It comes like a tide: it wells up at the bottom, climbs one floor
    /// after the other, stands for a while, and runs off again from the top.
    /// </summary>
    public double WaveAt(int floor)
    {
        if (WaveStrength <= 0) return 0;
        if (_tideAt != TickCount / 10 || _tide.Length != Floors.Count)
        {
            _tideAt = TickCount / 10;
            _tide = new double[Floors.Count];
            double now = _tideAt * 10, days = (WaveEnd - WaveStart) / (double)Def.TicksPerDay, gone = (now - WaveStart) / Def.TicksPerDay;
            double height = (Floors.Count - WaveReach) * Math.Clamp(Math.Min(gone / (days * 0.35), (days - gone) / (days * 0.35)), 0, 1);
            for (int z = 0; z < _tide.Length; z++) _tide[z] = WaveStrength * Math.Clamp(height - (Floors.Count - 1 - z), 0, 1);
        }
        return floor >= 0 && floor < _tide.Length ? _tide[floor] : 0;
    }
    private double WaveHere(Creature c) => WaveStrength <= 0 ? 0 : WaveAt(FloorOf(c.Y));
    /// <summary>The highest floor that is under the wave at this moment, or -1 if none is.</summary>
    public int WaveTop { get { for (int z = 0; z < Floors.Count; z++) if (WaveAt(z) > 0.02) return z; return -1; } }
    public static string WaveName(double strength) => strength switch { < 0.35 => "gentle", < 0.6 => "strong", < 0.85 => "great", _ => "terrible" };

    /// <summary>Average mana on the open ground of every floor, without waves.</summary>
    private double[] _density = [];
    public double DensityOf(int floor) => floor >= 0 && floor < _density.Length ? _density[floor] : 0;

    private void MeasureMana()
    {
        int size = W * FloorHeight;
        var now = new double[Floors.Count];
        for (int z = 0; z < now.Length; z++)
        {
            double sum = 0; int n = 0;
            for (int i = z * size; i < (z + 1) * size; i++) if (!Rock[i]) { sum += Mana[i]; n++; }
            now[z] = sum / Math.Max(1, n);
        }
        _density = now;
    }

    /// <summary>Lifts or lowers the mana of a whole floor until its average is the wanted one.</summary>
    private void SetDensity(int floor, double wanted)
    {
        int size = W * FloorHeight;
        float change = (float)(wanted - DensityOf(floor));
        for (int i = floor * size; i < (floor + 1) * size; i++)
        {
            Mana[i] = Math.Clamp(Mana[i] + change, 0.05f, 1.7f);
            if (i < _manaBefore.Length) _manaBefore[i] = Math.Clamp(_manaBefore[i] + change, 0.05f, 1.7f);
        }
    }

    /// <summary>Whom the dungeon, a master or a nest provides with mana, wherever it is.</summary>
    private bool Fed(Creature c) => c.Person != null || c.IsKeeper || c.IsGuardian || c.Colony != null || c.Master != null || c == Rival?.Body || c.Species.Untouchable || c.Species.Lineage == "people" || c == DemonLord;

    /// <summary>The density a creature needs to feel well: nothing for the weak, more than most floors have for the strongest.</summary>
    public double ManaNeed(Creature c)
    {
        if (Fed(c)) return 0;
        double most = 0;
        foreach (double d in _density) most = Math.Max(most, d);
        return Math.Min(0.2 * c.Species.Tier + 0.006 * c.TotalLevel, most * 0.95); // the deepest floor is always enough
    }

    /// <summary>0 where there is enough mana for it, 1 where it can hardly breathe. In steps, so that it does not change all the time.</summary>
    private double Thinness(Creature c)
    {
        double need = ManaNeed(c);
        if (need < 0.25) return 0;
        double here = Math.Max(DensityOf(FloorOf(c.Y)), Mana[c.Y * W + c.X]) + WaveHere(c);
        return Math.Clamp(Math.Floor((need - here) / 0.4 * 4) / 4, 0, 1);
    }

    /// <summary>True if a floor has enough mana for a creature at this moment.</summary>
    private bool Bears(int floor, double need) => DensityOf(floor) + WaveAt(floor) >= need - 0.06;

    private void WaveDay()
    {
        MeasureMana();
        CrestDay();
        if (WaveStrength > 0)
        {
            if (TickCount < WaveEnd) return;
            Record(WaveReach == 0 ? Importance.Major : Importance.Normal, "The wave of mana has run off. The air is thin again, and whoever is too strong for it looks for the way down");
            WaveStrength = 0;
            _climbers.Clear();
            return;
        }
        double years = Rules.Waves switch { WaveRate.Off => 0, WaveRate.Rare => 5, WaveRate.Often => 1, _ => 2 };
        if (years <= 0 || Floors.Count < 2 || TickCount < 1.5 * Def.DaysPerYear * Def.TicksPerDay || TickCount - WaveEnd < 12L * Def.TicksPerDay || Calamities.Count > 0 || CoreLostTick >= 0 || !Rng.Chance(1 / (years * Def.DaysPerYear))) return;
        double strength = 0.15 + 0.85 * Math.Pow(Rng.NextDouble(), 1.7);
        // The stronger, the higher, but never quite as one would expect. Only the strongest come over the edge.
        int high = (int)Math.Round(Math.Clamp(strength + Rng.Range(-0.2, 0.32), 0.12, 1) * Floors.Count);
        StartWave(strength, Rng.Range(6, 10), Floors.Count - Math.Max(2, high));
    }

    /// <summary>Starts a wave. "reach" is the highest floor it comes to, 0 for the surface.</summary>
    public void StartWave(double strength, double days, int reach = 0)
    {
        WaveStrength = Math.Clamp(strength, 0.1, 1.2);
        WaveReach = Math.Clamp(reach, 0, Floors.Count - 1);
        _tideAt = -1;
        _landed = false;
        (WaveStart, WaveEnd) = (TickCount, TickCount + (long)(Math.Max(4, days) * Def.TicksPerDay));
        Waves++;
        if (_density.Length != Floors.Count) MeasureMana();
        string start = $"Mana wells up at the bottom of the dungeon and begins to rise, a {WaveName(WaveStrength)} wave";
        Record(Importance.Normal, start);
    }

    private bool _crested;
    /// <summary>Once the wave stands at its highest, everyone knows how far it has come.</summary>
    private void CrestDay()
    {
        bool high = WaveStrength > 0 && WaveAt(WaveReach) >= WaveStrength * 0.99;
        if (!high) { if (WaveStrength <= 0) _crested = false; return; }
        if (_crested) return;
        _crested = true;
        bool town = WaveReach == 0 && HasTown;
        string name = WaveName(WaveStrength);
        Record(town ? Importance.Historic : WaveStrength >= 0.6 || FloorNumber(WaveReach) <= 3 ? Importance.Major : Importance.Normal,
            town ? $"The {name} wave of mana has come over the edge. Even the air above {Town!.Name} tastes of it. Nothing down there has to stay down there now"
            : $"The {name} wave of mana has risen as far as {FloorText(WaveReach)} and turns. {(FloorNumber(WaveReach) <= 3 ? "Things have been seen up there that do not belong there" : "Above, nobody has noticed anything")}");
    }

    /// <summary>The strong who could stand on the surface at the height of the wave, and are bold enough to want to see it.</summary>
    private void CallClimbers()
    {
        _climbers.Clear();
        if (!HasTown || Town == null || WaveReach > 0) return;
        double above = DensityOf(0) + WaveStrength;
        int wanted = (int)Math.Round((WaveStrength - 0.35) * 11 * Math.Sqrt(Room));
        if (wanted <= 0) return;
        _climbers.AddRange(Creatures.Where(c => Invader(c) && !Fed(c) && c.Adult && !c.Pregnant && c.Species.Tier > 0 && !c.Species.Rooted && c.Species.BoundToMana <= 0 && c.SealedUntil == 0 && c.Oath == null && c.Captor == null && c.Shop == null && c.Raid == null
                && FloorNumber(FloorOf(c.Y)) <= 2 + (int)(WaveStrength * 7) && ManaNeed(c) >= 0.3 && ManaNeed(c) <= above * 0.85)
            .OrderByDescending(c => c.Personality.Bravery + (c.Id * 31 + Waves * 17) % 101 / 200.0).ThenBy(c => c.Id).Take(wanted));
        foreach (var c in _climbers) c.Log(TickCount, "Felt the mana rise, and turned towards the light");
    }

    /// <summary>Leads the climbers up. At the last stairs they storm the town together, like a stampede of the few.</summary>
    private void WaveStep()
    {
        // They set out when the wave has passed the middle of the dungeon.
        if (!_landed && _climbers.Count == 0 && WaveReach == 0 && TickCount % 300 == 0 && TickCount - WaveStart < (WaveEnd - WaveStart) / 2 && WaveAt(Floors.Count / 2) > 0) CallClimbers();
        if (_climbers.Count == 0 || TickCount % 20 != 0) return;
        _climbers.RemoveAll(c => !c.Alive || Fed(c));
        double now = DensityOf(0) + WaveAt(0);
        bool open = WaveAt(0) >= WaveStrength * 0.7;
        int foot = StairsTo(StairTiles.Find(t => t / W < FloorHeight));
        for (int i = _climbers.Count - 1; i >= 0; i--)
        {
            var c = _climbers[i];
            if (InTown(c)) { _climbers.RemoveAt(i); continue; }
            if (c.EvolvingTo != null || c.Hp < c.MaxHp * 0.4 || c.Goal is Goal.Fight or Goal.Flee) continue;
            if (FloorOf(c.Y) == FirstDungeonFloor && Dist(c.X, c.Y, foot % W, foot / W) <= 12)
            {
                if (!open || now < ManaNeed(c)) continue;
                var storm = Calamities.Find(k => k.Kind == GodPower.Stampede && !k.Retreating);
                if (storm == null)
                {
                    storm = new Calamity { Kind = GodPower.Stampede, Floor = 0, Started = TickCount, Until = Math.Min(WaveEnd - Def.TicksPerDay, TickCount + (long)(0.7 * Def.TicksPerDay)) };
                    Calamities.Add(storm);
                    Record(_landed ? Importance.Normal : Importance.Historic, $"The mana is so dense that they can breathe in the open. {c.FullName}, {A(c.Kind.ToLowerInvariant())}, comes up the stairs into {Town!.Name}", c);
                }
                storm.Members.Add(c);
                _landed = true;
                Surfaced++;
                LeaveBurrow(c);
                c.Log(TickCount, $"Came up to {Town!.Name} with the wave of mana");
                _climbers.RemoveAt(i);
                continue;
            }
            if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && c.Path[0] == foot) continue;
            if (c.Hidden) LeaveBurrow(c);
            if (!TravelTo(c, foot % W, foot / W, 60000)) _climbers.RemoveAt(i);
        }
    }

    // ---- Waystones ----

    /// <summary>Stones the guild has set up on every fifth floor. Whoever knows the word steps from one to the next.</summary>
    public List<int> Waystones { get; } = [];

    private void WaystoneDay()
    {
        if (Town == null || !HasTown || Core == null) return;
        for (int depth = 5; depth <= Town.DeepestKnown; depth += 5)
        {
            int floor = Floors.FindIndex(f => FloorNumber(Floors.IndexOf(f)) == depth);
            if (floor < 0 || Waystones.Exists(t => FloorNumber(FloorOf(t / W)) is int d && Math.Abs(d - depth) < 3) || !Rng.Chance(0.1)) continue;
            // Near the stairs that lead up, where the parties arrive.
            int stairs = StairTiles.FindAll(t => FloorOf(t / W) == floor && StairsTo(t) < t) is { Count: > 0 } up ? Rng.Pick(up) : RandomOpen(floor);
            for (int i = 0; i < 80; i++)
            {
                int x = stairs % W + Rng.Between(-5, 5), y = stairs / W + Rng.Between(-5, 5), tile = y * W + x;
                if (!Open(x, y) || FloorOf(y) != floor || _link[tile] != 0 || Burrow[tile] || Nest[tile] || Traps.ContainsKey(tile) || Dist(x, y, stairs % W, stairs / W) < 2) continue;
                Waystones.Add(tile);
                Record(Waystones.Count == 1 ? Importance.Historic : Importance.Major, Waystones.Count == 1
                    ? $"The guild of {Town.Name} has carried a waystone down to {FloorText(floor)}. Whoever knows the word can step there from the first stairs, and back. The way down has become short, and so have the excuses"
                    : $"A new waystone stands on {FloorText(floor)}");
                return;
            }
        }
    }

    /// <summary>The waystone that shortens a way between the first floor and another one, or -1.</summary>
    private int WaystoneFor(int floor)
    {
        int best = -1, saved = 1;
        foreach (int t in Waystones)
        {
            int gain = floor - FirstDungeonFloor - Math.Abs(FloorOf(t / W) - floor);
            if (gain > saved) (best, saved) = (t, gain);
        }
        return best;
    }

    private void StepThrough(Creature c, int tile)
    {
        foreach (var o in Creatures.Where(o => o == c || o.Alive && o.Master == c && Dist(o, c) <= 12 && FloorOf(o.Y) == FloorOf(c.Y)).ToList())
        {
            if (o.Hidden) LeaveBurrow(o);
            (o.X, o.Y, o.PrevX, o.PrevY, o.Path) = (tile % W, tile / W, tile % W, tile / W, null);
            o.Goal = Goal.Idle;
            Note(o);
        }
        Show("summon", tile % W, tile / W);
    }
}
