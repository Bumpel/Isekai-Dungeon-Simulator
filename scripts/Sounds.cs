using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>
/// What there is to hear: a quiet bed for the place one is looking at, single notes that the game puts together itself while it runs, so that no
/// piece ever comes twice, and a bell when something great has happened. All of it can be turned down or off in the menu.
/// </summary>
public partial class Sounds : Node
{
    public Main Main = null!;
    private readonly Dictionary<string, AudioStreamWav> _all = [];
    private readonly Random _dice = new();
    private AudioStreamPlayer _bedA = null!, _bedB = null!;
    private readonly List<AudioStreamPlayer> _voices = [];
    private string _bed = "";
    private double _fade = 1, _look, _bell, _rest = 6;
    private readonly List<(double In, string Note, int Steps, float Db)> _score = [];
    private long _heard = -1;
    private World? _of;

    private const string BedBus = "Places", NoteBus = "Notes";

    public override void _Ready()
    {
        string folder = Path.Combine(Main.Root, "data", "sounds");
        if (Directory.Exists(folder))
            foreach (string file in Directory.GetFiles(folder, "*.wav"))
            {
                if (AudioStreamWav.LoadFromFile(file) is not { } wav) continue;
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.StartsWith("bed_"))
                {
                    wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                    wav.LoopBegin = 0;
                    wav.LoopEnd = (int)(wav.GetLength() * wav.MixRate) - 1;
                }
                _all[name] = wav;
            }
        foreach (string bus in new[] { BedBus, NoteBus })
        {
            if (AudioServer.GetBusIndex(bus) >= 0) continue;
            AudioServer.AddBus();
            AudioServer.SetBusName(AudioServer.BusCount - 1, bus);
            AudioServer.SetBusSend(AudioServer.BusCount - 1, "Master");
        }
        AddChild(_bedA = new AudioStreamPlayer { Bus = BedBus });
        AddChild(_bedB = new AudioStreamPlayer { Bus = BedBus });
        for (int i = 0; i < 10; i++) { var v = new AudioStreamPlayer { Bus = NoteBus }; AddChild(v); _voices.Add(v); }
        SetVolumes();
    }

    public static void SetVolumes()
    {
        void Set(string bus, float volume)
        {
            int i = AudioServer.GetBusIndex(bus);
            if (i < 0) return;
            AudioServer.SetBusMute(i, volume <= 0.01f);
            // The ear hears in steps, not in amounts.
            AudioServer.SetBusVolumeDb(i, Mathf.LinearToDb(Math.Max(0.001f, volume * volume)) + 10);
        }
        Set(BedBus, Settings.Places);
        Set(NoteBus, Settings.Notes);
    }

    /// <summary>Which bed belongs to the place on the screen.</summary>
    private string BedFor(World w, int floor)
    {
        // When the days fly by it stays light, or the crickets would begin every other second.
        bool night = Main.Speed <= 5 && (w.Hour < 6 || w.Hour >= 20);
        if (w.HasTown && floor == 0) return w.Season == 3 ? "bed_wind" : night ? "bed_night" : "bed_day";
        string land = w.BiomesOf(floor).FirstOrDefault()?.Id ?? "";
        return land switch
        {
            "water" => "bed_water", "ember" => "bed_ember", "frost" or "storm" or "cloudsea" or "sand" => "bed_wind", "moss" or "jungle" or "gardens" => "bed_green",
            "void" or "silk" or "bone" or "shelves" or "works" or "crystal" => "bed_deep", _ => w.FloorNumber(floor) >= 6 ? "bed_deep" : "bed_cave",
        };
    }

    public override void _Process(double delta)
    {
        if (_all.Count == 0) return;
        var w = Main.World;
        if (!ReferenceEquals(_of, w)) { _of = w; _heard = w.Chronicle.Count; _score.Clear(); }
        _look -= delta;
        if (_look <= 0) { _look = 0.5; Change(BedFor(w, Main.Floor)); Listen(w); }
        if (_fade < 1)
        {
            _fade = Math.Min(1, _fade + delta / 3);
            _bedA.VolumeDb = Mathf.LinearToDb((float)Math.Max(0.0005, Math.Sqrt(_fade)));
            _bedB.VolumeDb = Mathf.LinearToDb((float)Math.Max(0.0005, Math.Sqrt(1 - _fade)));
            if (_fade >= 1) _bedB.Stop();
        }
        _bell -= delta;
        Compose(w, delta);
        for (int i = _score.Count - 1; i >= 0; i--)
        {
            var (at, note, steps, db) = _score[i];
            if (at > delta) { _score[i] = (at - delta, note, steps, db); continue; }
            _score.RemoveAt(i);
            Play(note, steps, db);
        }
    }

    private void Change(string bed)
    {
        if (bed == _bed || !_all.TryGetValue(bed, out var stream)) return;
        _bed = bed;
        (_bedA, _bedB) = (_bedB, _bedA);
        _bedA.Stream = stream;
        _bedA.VolumeDb = -66;
        _bedA.Play((float)(_dice.NextDouble() * stream.GetLength() * 0.9));
        _fade = 0;
    }

    /// <summary>A note, moved by half steps.</summary>
    private void Play(string note, int steps, float db)
    {
        if (!_all.TryGetValue(note, out var stream)) return;
        var v = _voices.Find(v => !v.Playing) ?? _voices[0];
        _voices.Remove(v);
        _voices.Add(v); // the one that has rung longest is taken next
        v.Stream = stream;
        v.PitchScale = Mathf.Pow(2, steps / 12f);
        v.VolumeDb = db;
        v.Play();
    }

    // ---- News ----

    private void Listen(World w)
    {
        int great = 0;
        for (int i = (int)Math.Max(_heard, w.Chronicle.Count - 200); i < w.Chronicle.Count; i++)
        {
            var e = w.Chronicle[i];
            if (w.Watched.Contains(e.CreatureId) && (e.Text.Contains("was killed by") || e.Text.Contains("died of"))) great = Math.Max(great, 3);
            else if (e.Importance == Importance.Historic) great = Math.Max(great, 2);
            else if (e.Importance == Importance.Major) great = Math.Max(great, 1);
        }
        _heard = w.Chronicle.Count;
        if (great == 0 || _bell > 0 && great < 3) return;
        // At high speed a year goes by in minutes, and nobody wants to stand in a church tower.
        _bell = Main.Speed > 20 ? 40 : Main.Speed > 5 ? 16 : 6;
        switch (great)
        {
            case 1: Play("note_bell", _dice.Next(3) switch { 0 => 0, 1 => -5, _ => 2 }, -9); break;
            case 2: Play("note_gong", 0, -5); _score.Add((0.9, "note_bell", 0, -10)); _score.Add((1.7, "note_bell", 7, -13)); break;
            default: Play("note_low", 0, -4); _score.Add((0.8, "note_low", -3, -5)); _score.Add((1.9, "note_low", -7, -5)); break;
        }
    }

    // ---- Music ----

    private static readonly int[] Bright = [0, 2, 4, 7, 9], Dusk = [0, 3, 5, 7, 10], Strange = [0, 1, 5, 7, 8];
    private int[] _motif = [];

    /// <summary>A few notes, a rest, the same notes a little differently, and then for a while nothing at all.</summary>
    private void Compose(World w, double delta)
    {
        _rest -= delta;
        if (_rest > 0) return;
        bool town = w.HasTown && Main.Floor == 0;
        int depth = town ? 0 : w.FloorNumber(Main.Floor);
        var scale = town ? w.Season == 3 || Main.Speed <= 5 && (w.Hour < 6 || w.Hour >= 20) ? Dusk : Bright : depth >= 7 ? Strange : depth <= 1 ? Bright : Dusk;
        int root = town ? 0 : depth >= 7 ? -7 : depth >= 4 ? -5 : -2;
        double beat = town ? 0.42 : 0.55 + 0.03 * Math.Min(depth, 10);
        if (_motif.Length == 0 || _dice.NextDouble() < 0.4)
        {
            _motif = new int[_dice.Next(3, 6)];
            int at = _dice.Next(0, 5);
            for (int i = 0; i < _motif.Length; i++) { _motif[i] = at; at = Math.Clamp(at + _dice.Next(-2, 3), 0, 9); }
        }
        int Pitch(int step) => root + scale[step % scale.Length] + 12 * (step / scale.Length);
        double when = 0;
        int times = _dice.Next(1, 4);
        if (_dice.NextDouble() < 0.6) _score.Add((0, "note_pad", root + (_dice.NextDouble() < 0.3 ? 7 : 0), -6));
        for (int r = 0; r < times; r++)
        {
            foreach (int step in _motif)
            {
                int s = _dice.NextDouble() < 0.18 ? Math.Clamp(step + _dice.Next(-1, 2), 0, 9) : step;
                if (_dice.NextDouble() < 0.88) _score.Add((when + _dice.NextDouble() * 0.02, "note_pluck", Pitch(s), -8 - (float)_dice.NextDouble() * 7));
                when += beat * (_dice.NextDouble() < 0.25 ? 2 : 1);
            }
            when += beat * _dice.Next(2, 5);
        }
        if (_dice.NextDouble() < 0.35) _score.Add((when, "note_pluck", Pitch(0) - (depth >= 4 ? 12 : 0), -7));
        _rest = when + 7 + _dice.NextDouble() * 22;
    }
}
