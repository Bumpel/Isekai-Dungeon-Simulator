using System;
using System.Collections.Generic;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>What floats in the air of a floor: embers, spores, flakes, fireflies. Very little of it, so that it is felt more than seen.</summary>
public partial class MapView
{
    private enum Drift { Rise, Fall, Float, Wander, Glint }
    private readonly record struct Mote(Drift How, Color A, Color B, float Often, float Size);

    private static readonly Dictionary<string, Mote> Motes = new()
    {
        ["ember"] = new(Drift.Rise, new Color("ff9a3c"), new Color("ffd27a"), 0.75f, 0.11f), ["storm"] = new(Drift.Glint, new Color("9fe3ff"), new Color("e8fbff"), 0.4f, 0.16f),
        ["frost"] = new(Drift.Fall, new Color("ffffff"), new Color("cfe6ff"), 0.7f, 0.1f), ["cloudsea"] = new(Drift.Float, new Color("ffffff"), new Color("dfe9f5"), 0.5f, 0.13f),
        ["fungal"] = new(Drift.Float, new Color("d9b8f0"), new Color("f3e3b0"), 0.6f, 0.1f), ["rot"] = new(Drift.Float, new Color("b7c46a"), new Color("8fa05a"), 0.5f, 0.1f),
        ["moss"] = new(Drift.Wander, new Color("d8f08a"), new Color("f4ffb0"), 0.22f, 0.1f), ["jungle"] = new(Drift.Wander, new Color("c4f07a"), new Color("9fe08a"), 0.4f, 0.11f),
        ["gardens"] = new(Drift.Fall, new Color("f2a7c3"), new Color("fbe3ea"), 0.4f, 0.12f), ["water"] = new(Drift.Glint, new Color("bfe6f5"), new Color("ffffff"), 0.35f, 0.12f),
        ["crystal"] = new(Drift.Glint, new Color("e6d8ff"), new Color("ffffff"), 0.45f, 0.17f), ["void"] = new(Drift.Glint, new Color("a48ad6"), new Color("d9ccf5"), 0.35f, 0.09f),
        ["silk"] = new(Drift.Float, new Color("eeeaf5"), new Color("d5cfe3"), 0.35f, 0.09f), ["hive"] = new(Drift.Wander, new Color("f0b43c"), new Color("ffd97a"), 0.45f, 0.1f),
        ["bone"] = new(Drift.Float, new Color("d8cdb4"), new Color("bfb49c"), 0.3f, 0.08f), ["sand"] = new(Drift.Float, new Color("e6cf98"), new Color("d3b87c"), 0.5f, 0.08f),
        ["ruins"] = new(Drift.Float, new Color("cfc4b4"), new Color("b5aa9b"), 0.28f, 0.08f), ["works"] = new(Drift.Rise, new Color("c9c3bb"), new Color("a8a29a"), 0.3f, 0.1f),
        ["shelves"] = new(Drift.Fall, new Color("efe3c4"), new Color("d8c9a4"), 0.3f, 0.12f), ["cave"] = new(Drift.Float, new Color("c2bab0"), new Color("a79f96"), 0.16f, 0.08f),
    };

    private static float Dice(int a, int b)
    {
        uint h = (uint)a * 374761393u + (uint)b * 668265263u;
        h = (h ^ h >> 13) * 1274126177u;
        return ((h ^ h >> 16) & 0xFFFFFF) / 16777216f;
    }

    /// <summary>One small thing for every few tiles. Where it begins and when belongs to the place, so that it stays there when the view moves.</summary>
    private void PaintAir(Layer on)
    {
        var w = Main.World;
        if (ShowsTown || Main.Letters || _zoom < 7 || Main.Skipping || Main.Speed > 20) return;
        const int step = 4;
        double now = Time.GetTicksMsec() / 1000.0;
        int left = Math.Max(0, (int)(-_offset.X / _zoom / step) - 1), right = Math.Min(w.W / step, (int)((Size.X - _offset.X) / _zoom / step) + 1);
        int top = Math.Max(0, (int)(-_offset.Y / _zoom / step) - 1), bottom = Math.Min(Rows / step, (int)((Size.Y - _offset.Y) / _zoom / step) + 1);
        float strength = Math.Clamp((_zoom - 6) / 10, 0.35f, 1);
        for (int cy = top; cy <= bottom; cy++)
            for (int cx = left; cx <= right; cx++)
            {
                int cell = cy * 512 + cx + Floor * 90001;
                double span = 4 + 5 * Dice(cell, 1), at = now / span + Dice(cell, 2) * 100;
                int round = (int)at;
                float u = (float)(at - round), fx = (cx + Dice(cell, round * 3 + 7)) * step, fy = (cy + Dice(cell, round * 3 + 8)) * step;
                int tx = (int)fx, ty = (int)fy;
                if (tx < 1 || ty < 1 || tx >= w.W - 1 || ty >= Rows - 1) continue;
                int tile = (Floor * Rows + ty) * w.W + tx;
                if (w.Rock[tile] || w.BiomeAt(tile) is not { } land || !Motes.TryGetValue(land.Id, out var m) || Dice(cell, round * 3 + 9) > m.Often) continue;
                float t = u * (float)span, seed = Dice(cell, round) * 6.28f, fade = Mathf.Sin(u * Mathf.Pi);
                (float dx, float dy) = m.How switch
                {
                    Drift.Rise => (Mathf.Sin(t * 1.7f + seed) * 0.25f, -t * 0.55f),
                    Drift.Fall => (Mathf.Sin(t * 1.1f + seed) * 0.4f, t * 0.42f),
                    Drift.Float => (t * 0.22f * (seed > 3.14f ? 1 : -1), Mathf.Sin(t * 0.8f + seed) * 0.3f),
                    Drift.Wander => (Mathf.Sin(t * 0.9f + seed) * 0.9f + Mathf.Sin(t * 2.1f) * 0.2f, Mathf.Cos(t * 0.7f + seed * 2) * 0.6f),
                    _ => (0, 0),
                };
                float alpha = m.How switch { Drift.Wander => fade * (0.35f + 0.65f * Math.Max(0, Mathf.Sin(t * 2.6f + seed))), Drift.Glint => u < 0.2f ? Mathf.Sin(u / 0.2f * Mathf.Pi) : 0, _ => fade * 0.7f } * strength;
                if (alpha < 0.03f) continue;
                var p = _offset + new Vector2(fx + dx, fy + dy) * _zoom;
                var color = m.A.Lerp(m.B, Dice(cell, round * 3 + 10)) with { A = alpha };
                float r = Math.Max(2, _zoom * m.Size * 1.5f);
                if (m.How == Drift.Glint)
                {
                    float arm = r * 1.6f * alpha;
                    on.DrawLine(p - new Vector2(arm, 0), p + new Vector2(arm, 0), color, Math.Max(1, _zoom * 0.05f));
                    on.DrawLine(p - new Vector2(0, arm), p + new Vector2(0, arm), color, Math.Max(1, _zoom * 0.05f));
                    continue;
                }
                if (m.How == Drift.Wander) on.DrawCircle(p, r * 2.2f, color with { A = alpha * 0.16f });
                on.DrawRect(new Rect2(p - Vector2.One * r * 0.5f, Vector2.One * r), color);
            }
    }
}
