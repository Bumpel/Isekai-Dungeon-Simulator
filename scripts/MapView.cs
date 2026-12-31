using System;
using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>Draws the cave and handles moving, zooming and clicking.</summary>
public partial class MapView : Control
{
    public Main Main = null!;
    public bool ShowMana;
    /// <summary>The floor on screen, 0 is the top one.</summary>
    public int Floor { get; private set; }
    private int Rows => Main.World.FloorHeight;

    public void ShowFloor(int floor)
    {
        Floor = Math.Clamp(floor, 0, Main.World.Floors.Count - 1);
        PaintTerrain();
        if (!_moved) Frame();
    }

    /// <summary>Screen position of the middle of a tile. Only meaningful for tiles of the current floor.</summary>
    private Vector2 Tile(float x, float y) => _offset + new Vector2(x + 0.5f, y - Floor * Rows + 0.5f) * _zoom;
    private bool OnFloor(int y) => y / Rows == Floor;

    public float Zoom => _zoom;
    public Vector2 ScreenPosition(Creature c) => Tile(c.X, c.Y);

    private float _zoom = 14;    // pixels per tile
    private Vector2 _offset;     // screen position of tile 0,0
    private bool _dragging;
    private Image? _image;
    private ImageTexture? _texture;
    private byte[] _pixels = [];
    private byte[] _hazePixels = [];
    private Image? _hazeImage;
    private ImageTexture? _haze;
    private double _terrainAge;
    private Color[] _colors = [];
    private Font _font = null!;
    private Color[] _manaColors = [];

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        _font = ThemeDB.FallbackFont;
        Resized += () => { if (Main.World != null) Frame(); };
        ReadyTown();
    }

    public void WorldChanged()
    {
        var w = Main.World;
        Floor = 0;
        _pixels = new byte[w.W * Rows * 3];
        _hazePixels = new byte[w.W * Rows * 4];
        _hazeImage = Image.CreateEmpty(w.W, Rows, false, Image.Format.Rgba8);
        _image = Image.CreateEmpty(w.W, Rows, false, Image.Format.Rgb8);
        _colors = new Color[Main.Content.Species.Count];
        for (int i = 0; i < _colors.Length; i++)
            _colors[i] = Color.FromString(Main.Content.Species[i].Color, Colors.White);
        _lands = Main.Content.Biomes.Select(b => new Land(b, Main.Sprites)).ToArray();
        _manaColors = Main.Content.ManaKinds.Select(m => Color.FromString(m.Color, Colors.White)).ToArray();
        PaintTerrain();
        _moved = false;
        Frame();
    }

    /// <summary>True once the player has chosen a view. Until then every floor is shown in the way that suits it.</summary>
    private bool _moved;

    private void Frame()
    {
        FitView();
        // On a large map the town would be lost in its forest, so the view begins closer to it.
        if (Floor != 0 || Main.World.Town is not { } town || Main.World.W <= 120) return;
        var free = Main.FreeArea;
        _zoom = Mathf.Clamp(Mathf.Min(free.Size.X / 112, free.Size.Y / 72), 4, 60);
        CenterOn(town.Plan?.Square.MiddleX ?? Main.World.W / 2, town.Plan?.Square.MiddleY ?? Rows / 2);
    }

    public void FitView()
    {
        if (Main.World == null) return;
        // The part of the window that is not covered by panels.
        var free = Main.FreeArea;
        _zoom = Mathf.Clamp(Mathf.Min(free.Size.X / Main.World.W, free.Size.Y / Rows), 4, 60);
        _offset = free.Position + (free.Size - new Vector2(Main.World.W, Rows) * _zoom) / 2;
    }

    public void SetZoom(float zoom) => _zoom = Mathf.Clamp(zoom, 4, 60);

    public void CenterOn(int x, int y)
    {
        var middle = Main.FreeArea.GetCenter();
        if (!OnFloor(y)) ShowFloor(y / Rows);
        _offset = middle - new Vector2(x + 0.5f, y - Floor * Rows + 0.5f) * _zoom;
        // Never show more emptiness beside the floor than necessary.
        var free = Main.FreeArea;
        var size = new Vector2(Main.World.W, Rows) * _zoom;
        _offset = new Vector2(Inside(_offset.X, size.X, free.Position.X, free.Size.X), Inside(_offset.Y, size.Y, free.Position.Y, free.Size.Y));
        static float Inside(float at, float size, float start, float room) => size <= room ? start + (room - size) / 2 : Mathf.Clamp(at, start + room - size, start);
    }

    /// <summary>Switches to the right floor, and moves the view only if the place is not visible yet.</summary>
    public void Reveal(int x, int y)
    {
        if (!OnFloor(y)) ShowFloor(y / Rows);
        var free = Main.FreeArea.Grow(-50);
        if (!free.HasPoint(Tile(x, y))) CenterOn(x, y);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton b)
        {
            if (b.ButtonIndex is MouseButton.Right or MouseButton.Middle) { _dragging = b.Pressed; Main.Following = false; _moved = true; }
            else if (b.Pressed && b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                _moved = true;
                float before = _zoom;
                SetZoom(_zoom * (b.ButtonIndex == MouseButton.WheelUp ? 1.15f : 1 / 1.15f));
                _offset = b.Position - (b.Position - _offset) * (_zoom / before); // keep the tile under the mouse
            }
            else if (b is { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                var hit = CreatureAt(b.Position);
                if (Main.God.Active) { var t = TileAt(b.Position); if (Main.God.HandleMapClick(t.X, t.Y, hit)) return; }
                // The core is large, so it also reacts to clicks beside it.
                bool core = Main.World.Core is { } k && OnFloor(k.Y) && Tile(k.X, k.Y).DistanceTo(b.Position) < _zoom * 1.3f;
                if (core && (hit == null || hit.IsGuardian && Main.Selected == hit)) Main.SelectCore(); else Main.Select(hit);
            }
        }
        else if (e is InputEventMouseMotion m && _dragging) _offset += m.Relative;
    }

    /// <summary>World coordinates of the tile at a place on the screen.</summary>
    private Vector2I TileAt(Vector2 screen) { var t = ((screen - _offset) / _zoom).Floor(); return new Vector2I((int)t.X, (int)t.Y + Floor * Rows); }

    private Creature? CreatureAt(Vector2 screen)
    {
        var tile = (screen - _offset) / _zoom - new Vector2(0.5f, 0.5f);
        Creature? best = null;
        float bestDist = Mathf.Max(1.2f, 12 / _zoom);
        bool Better(float d, Creature c) => d - Math.Min(1.2f, c.Species.Tier * 0.3f) < bestDist; // large ones are easier to hit
        foreach (var c in Main.World.Creatures)
        {
            if (!OnFloor(c.Y)) continue;
            float d = tile.DistanceTo(new Vector2(c.X, c.Y - Floor * Rows));
            if (Better(d, c)) { bestDist = d - Math.Min(1.2f, c.Species.Tier * 0.3f); best = c; }
        }
        if (ShowsTown)
            foreach (var c in Main.World.Town!.Folk)
            {
                float d = tile.DistanceTo(new Vector2(c.X, c.Y));
                if (d < bestDist) (bestDist, best) = (d, c);
            }
        return best;
    }

    public override void _Process(double delta)
    {
        _terrainAge += delta;
        if (_terrainAge > 0.15) PaintTerrain();
        ProcessTown(delta);
        QueueRedraw();
    }

    private void PaintTerrain()
    {
        _terrainAge = 0;
        var w = Main.World;
        int first = Floor * Rows * w.W;
        for (int p = 0; p < w.W * Rows; p++)
        {
            int i = first + p;
            float r, g, b;
            if (w.Rock[i])
            {
                // Rock beside open floor is lighter, so the cave outline is easy to read.
                int x = i % w.W, y = i / w.W;
                bool wall = w.Open(x - 1, y) || w.Open(x + 1, y) || w.Open(x, y - 1) || w.Open(x, y + 1);
                (r, g, b) = w.Surface[i] == World.Ground.Tree ? (0.07f, 0.15f, 0.08f) : w.Surface[i] == World.Ground.House ? (0.42f, 0.33f, 0.26f) : wall ? (0.27f, 0.27f, 0.32f) : (0.085f, 0.09f, 0.115f);
            }
            else
            {
                float m = w.Moss[i];
                var land = _lands.Length > 0 ? _lands[w.Biome[i]].Color : new Color(0.24f, 0.21f, 0.23f);
                (r, g, b) = (land.R * 0.6f - 0.02f * m, land.G * 0.6f + 0.065f * m, land.B * 0.6f + 0.005f * m);
                if (w.KindAt(i) is { } kind)
                {
                    // The ground takes on a little of the colour of its mana.
                    var c = _manaColors[kind.Number];
                    float k = Math.Min(0.22f, w.Mana[i] * 0.16f);
                    (r, g, b) = (r + (c.R * 0.6f - r) * k, g + (c.G * 0.6f - g) * k, b + (c.B * 0.6f - b) * k);
                }
                if (w.Nest[i]) (r, g, b) = (0.27f, 0.17f, 0.11f); // earth of an ant nest
                if (w.Surface[i] != 0)
                    (r, g, b) = w.Surface[i] switch { World.Ground.Path => (0.36f, 0.31f, 0.23f), World.Ground.Wood => (0.33f, 0.23f, 0.15f), World.Ground.Field => (0.34f, 0.3f, 0.12f), World.Ground.Water => (0.12f, 0.24f, 0.4f), _ => (0.14f, 0.25f, 0.12f) };
                if (ShowMana)
                {
                    float k = w.Mana[i] * 0.45f;
                    var c = w.KindAt(i) is { } kind2 ? _manaColors[kind2.Number] : new Color(0.55f, 0.35f, 1);
                    r += k * c.R; g += k * c.G; b += k * c.B;
                }
            }
            _pixels[p * 3] = (byte)(Math.Min(r, 1) * 255);
            _pixels[p * 3 + 1] = (byte)(Math.Min(g, 1) * 255);
            _pixels[p * 3 + 2] = (byte)(Math.Min(b, 1) * 255);
        }
        float wave = (float)Math.Min(1, w.WaveAt(Floor));
        for (int p = 0; p < w.W * Rows; p++)
        {
            int i = first + p;
            var kind = w.KindAt(i);
            var c = kind != null ? _manaColors[kind.Number] : new Color(0.55f, 0.35f, 1);
            float strength = w.Rock[i] || w.Surface[i] != 0 ? 0 : ShowMana ? Math.Min(0.6f, w.Mana[i] * 0.45f) : kind != null ? Math.Min(0.17f, w.Mana[i] * 0.13f) + wave * 0.12f : wave * 0.2f;
            (_hazePixels[p * 4], _hazePixels[p * 4 + 1], _hazePixels[p * 4 + 2], _hazePixels[p * 4 + 3]) = ((byte)(c.R * 255), (byte)(c.G * 255), (byte)(c.B * 255), (byte)(strength * 255));
        }
        _hazeImage!.SetData(w.W, Rows, false, Image.Format.Rgba8, _hazePixels);
        if (_haze == null || _haze.GetWidth() != w.W || _haze.GetHeight() != Rows) _haze = ImageTexture.CreateFromImage(_hazeImage); else _haze.Update(_hazeImage);
        _image!.SetData(w.W, Rows, false, Image.Format.Rgb8, _pixels);
        if (_texture == null || _texture.GetWidth() != w.W || _texture.GetHeight() != Rows) _texture = ImageTexture.CreateFromImage(_image);
        else _texture.Update(_image);
    }

    private Vector2 PositionOf(Creature c)
    {
        var to = new Vector2(c.X, c.Y);
        if (Main.Speed is > 0 and <= 5 && !Main.Skipping)
        {
            float t = (float)((Main.World.TickCount - c.LastMoveTick + Main.TickFraction) / (c.Person is { Resident: true } ? World.PaceOf(c) : 3.0));
            if (t < 1) to = new Vector2(c.PrevX, c.PrevY).Lerp(to, t);
        }
        return Tile(to.X, to.Y);
    }

    private void Glyph(Vector2 center, string text, float size, Color color)
    {
        int px = Math.Max(6, (int)size);
        var box = _font.GetStringSize(text, HorizontalAlignment.Left, -1, px);
        DrawString(_font, center + new Vector2(-box.X / 2, px * 0.34f), text, HorizontalAlignment.Left, -1, px, color);
    }

    private void Diamond(Vector2 p, float r, Color color) =>
        DrawColoredPolygon([p + new Vector2(0, -r), p + new Vector2(r * 0.7f, 0), p + new Vector2(0, r), p + new Vector2(-r * 0.7f, 0)], color);

    public override void _Draw()
    {
        var w = Main.World;
        if (_texture == null) return;
        bool art = !Main.Letters;
        var book = Main.Sprites;
        var screen = new Rect2(Vector2.Zero, Size).Grow(_zoom * 3);
        if (ShowsTown) { } // the ground of the town is a layer of its own, see TownView.cs
        else if (art) DrawGround(w, book); else DrawTextureRect(_texture, new Rect2(_offset, new Vector2(w.W, Rows) * _zoom), false);

        foreach (int t in w.StairTiles)
        {
            if (!OnFloor(t / w.W)) continue;
            bool down = w.StairsTo(t) > t;
            var p = Tile(t % w.W, t / w.W);
            if (art && book.Draw(this, down ? "stairs_down" : "stairs_up", p, _zoom, default)) continue;
            DrawRect(new Rect2(p - Vector2.One * _zoom * 0.6f, Vector2.One * _zoom * 1.2f), new Color(0.05f, 0.06f, 0.09f));
            Glyph(p, down ? ">" : "<", _zoom * 1.3f, new Color(0.9f, 0.93f, 1));
        }
        foreach (int t in w.Waystones) if (OnFloor(t / w.W)) book.Draw(this, "waystone", Tile(t % w.W, t / w.W - 0.2f), _zoom * 1.3f, default);
        foreach (int b in w.BurrowTiles)
        {
            if (!OnFloor(b / w.W)) continue;
            var p = Tile(b % w.W, b / w.W);
            if (!screen.HasPoint(p) || art && book.Draw(this, "burrow", p, _zoom, default)) continue;
            DrawCircle(p, _zoom * 0.42f, new Color(0.03f, 0.03f, 0.04f));
        }
        foreach (var t in w.Traps.Values)
        {
            if (!OnFloor(t.Y)) continue;
            // Armed traps are clear, sprung ones faint.
            float strength = w.TickCount >= t.ArmedTick ? 0.95f : 0.35f;
            var p = Tile(t.X, t.Y);
            if (art && book.Draw(this, $"trap_{t.Def.Id}", p, _zoom, default, strength)) continue;
            var color = Color.FromString(t.Def.Color, Colors.White) with { A = strength };
            float r = _zoom * 0.3f, line = Math.Max(1, _zoom * 0.09f);
            DrawLine(p + new Vector2(-r, -r), p + new Vector2(r, r), color, line);
            DrawLine(p + new Vector2(-r, r), p + new Vector2(r, -r), color, line);
        }
        foreach (var k in w.Corpses)
        {
            if (!OnFloor(k.Y)) continue;
            var p = Tile(k.X, k.Y);
            double body = k.Body.Species.BodyEnergy;
            string id = k.Body.Species.Lineage == "slime" ? "corpse_slime" : k.Energy < k.FullEnergy * 0.35 || k.Body.Species.Undead ? "corpse_bones" : body < 35 ? "corpse_small" : body < 110 ? "corpse_medium" : "corpse_large";
            if (!screen.HasPoint(p) || art && book.Draw(this, id, p, _zoom, CreatureArt.LookOf(k.Body), 0.9f, 1, (k.X + k.Y) % 2 == 0)) continue;
            Glyph(p, "%", _zoom * 0.8f, new Color(0.55f, 0.42f, 0.4f, 0.75f));
        }
        foreach (var locked in w.Creatures) if (locked.SealedUntil > 0 && OnFloor(locked.Y)) { DrawCircle(Tile(locked.X, locked.Y), _zoom * 1.2f, new Color(0.7f, 0.85f, 1, 0.16f)); DrawArc(Tile(locked.X, locked.Y), _zoom * 1.2f, 0, Mathf.Tau, 6, new Color(0.75f, 0.88f, 1, 0.8f), 1.5f); }
        if (w.Rival is { } rival && OnFloor(rival.Body.Y)) Main.Sprites.Draw(this, "dungeon_core", Tile(rival.Body.X, rival.Body.Y) - new Vector2(0, _zoom * 1.2f), _zoom, default, 0.8f, 0.8f);
        foreach (var shop in w.Shops)
            if (OnFloor(shop.Y)) Main.Sprites.Draw(this, "prop_stall_red", Tile(shop.X, shop.Y) - new Vector2(0, _zoom * 0.6f), _zoom, default);
        foreach (var k in w.Chests)
        {
            if (!OnFloor(k.Y)) continue;
            var p = Tile(k.X, k.Y);
            if (art && book.Draw(this, k.Opened ? "chest_open" : "chest_closed", p, _zoom, default)) continue;
            DrawRect(new Rect2(p - new Vector2(0.42f, 0.32f) * _zoom, new Vector2(0.84f, 0.64f) * _zoom), k.Opened ? new Color(0.25f, 0.18f, 0.12f) : new Color(0.72f, 0.48f, 0.2f));
        }
        foreach (var l in w.LooseItems)
        {
            if (!OnFloor(l.Y)) continue;
            var p = Tile(l.X, l.Y);
            string slot = l.Item.Def.Slot.ToString().ToLowerInvariant();
            if (l.Item.Def.Rarity >= Rarity.Rare) DrawCircle(p, _zoom * 0.5f, Hud.ColorOf(l.Item.Def.Rarity) with { A = 0.3f });
            if (art && (book.Draw(this, $"item_{l.Item.Def.Id}", p, _zoom, default, 1, 0.8f) || book.Draw(this, $"item_{slot}", p, _zoom, default, 1, 0.8f))) continue;
            Glyph(p, l.Item.Def.Slot switch { ItemSlot.Weapon => "/", ItemSlot.Armor => "[", _ => "=" }, _zoom * 0.9f, Hud.ColorOf(l.Item.Def.Rarity));
        }
        foreach (var k in w.LooseCores)
        {
            if (!OnFloor(k.Y)) continue;
            int rank = Math.Clamp(1 + (int)(Math.Log(Math.Max(1, k.Size)) / Math.Log(4)), 1, 6);
            if (!art || !book.Draw(this, $"core_{rank}", Tile(k.X, k.Y), _zoom, default)) Diamond(Tile(k.X, k.Y), _zoom * 0.45f, new Color(0.6f, 1, 0.95f));
        }
        if (w.CoreRuin >= 0 && OnFloor(w.CoreRuin / w.W)) book.Draw(this, "dungeon_core_broken", Tile(w.CoreRuin % w.W, w.CoreRuin / w.W), _zoom, default);
        if (w.Core is { } core && OnFloor(core.Y))
        {
            var p = Tile(core.X, core.Y);
            float pulse = 1 + 0.06f * Mathf.Sin(Time.GetTicksMsec() / 500f);
            for (int ring = 4; ring > 0; ring--) DrawCircle(p, _zoom * ring * 0.8f * pulse, new Color(0.55f, 0.75f, 1, 0.06f));
            if (!art || !book.Draw(this, "dungeon_core", p, _zoom, default, 1, pulse)) Diamond(p, _zoom * 1.1f * pulse, new Color(0.62f, 0.85f, 1));
        }

        DrawEffects(w, book, art, below: true);
        if (ShowsTown) DrawTownScene(w, book, screen);
        else foreach (var c in w.Creatures) if (OnFloor(c.Y)) DrawCreature(c, w, book, art, screen);
        if (_left.Count > 6000) _left.Clear();

        DrawEffects(w, book, art, below: false);

        foreach (var b in w.Bolts)
        {
            if (!OnFloor(b.Y0)) continue;
            string flying = b.Element == Element.None ? "fx_arrow" : _bolts[(int)b.Element];
            if (art && _zoom >= 9)
            {
                // The projectile is on its way for a few ticks.
                float way = (float)((w.TickCount - b.Tick + Main.TickFraction) / 4.0);
                if (way > 1) continue;
                Vector2 from = Tile(b.X0, b.Y0), to = Tile(b.X1, b.Y1);
                int frames = b.Element is Element.Fire or Element.Dark or Element.Poison ? 3 : 2;
                if (book.DrawTurned(this, Frame(flying, (int)(Time.GetTicksMsec() / 80) % frames), from.Lerp(to, way), _zoom, default, (to - from).Angle())) continue;
            }
            var color = b.Element switch
            {
                Element.Fire => new Color(1, 0.6f, 0.25f), Element.Poison => new Color(0.65f, 1, 0.35f), Element.Water => new Color(0.35f, 0.7f, 1), Element.Earth => new Color(0.75f, 0.58f, 0.35f),
                Element.Wind => new Color(0.7f, 1, 0.88f), Element.Light => new Color(1, 0.95f, 0.65f), Element.Dark => new Color(0.65f, 0.4f, 1), _ => new Color(0.85f, 0.82f, 0.75f),
            };
            DrawLine(Tile(b.X0, b.Y0), Tile(b.X1, b.Y1), color with { A = 0.9f }, Math.Max(1.5f, _zoom * (b.Element == Element.None ? 0.06f : 0.12f)), true);
        }

        Main.God.DrawPreview(this, TileAt(GetLocalMousePosition()), Tile);
        if (Main.Selected is { Alive: true } s && OnFloor(s.Y))
        {
            var p = PositionOf(s);
            DrawArc(p, _zoom * 0.95f, 0, Mathf.Tau, 28, Colors.White, 2);
            Vector2? goal = s.Target is { Alive: true } t ? PositionOf(t)
                : s.Goal is Goal.Wander or Goal.Graze or Goal.Hide or Goal.Dig or Goal.TakeCore or Goal.Loot ? Tile(s.GoalX, s.GoalY) : null;
            if (goal is { } g && g.DistanceTo(p) > _zoom && s.EvolvingTo == null) DrawDashedLine(p, g, new Color(1, 1, 1, 0.4f), 1.5f, 6);
        }
    }

    /// <summary>One creature with everything around it: rings, steps, symbols and its name.</summary>
    private void DrawCreature(Creature c, World w, SpriteBook book, bool art, Rect2 screen)
    {
        var p = PositionOf(c);
        if (!screen.HasPoint(p)) return;
        // Remember which way it last walked.
        if (c.X < c.PrevX) _left.Add(c.Id); else if (c.X > c.PrevX) _left.Remove(c.Id);
        if (c.Notable) DrawArc(p, _zoom * 0.72f, 0, Mathf.Tau, 20, new Color(1, 0.85f, 0.45f, art ? 0.4f : 0.75f), Math.Max(1, _zoom * 0.07f));
        if (c.IsGuardian) DrawArc(p, _zoom * 1.05f, 0, Mathf.Tau, 24, new Color(0.62f, 0.85f, 1, 0.9f), Math.Max(1.5f, _zoom * 0.1f));
        float grown = (float)(0.5 + 0.5 * c.Maturity) * (float)Math.Clamp(c.Genes.Size, 0.6, 1.5);
        if (c.EvolvingTo != null)
        {
            float pulse = 1 + 0.08f * Mathf.Sin(Time.GetTicksMsec() / 250f);
            if (art && book.Draw(this, "cocoon", p, _zoom, CreatureArt.LookOf(c), 1, pulse)) return;
            DrawCircle(p, _zoom * 0.8f * pulse, new Color(0.75f, 0.9f, 1, 0.3f));
        }
        // A little life: steps, breathing, and a lunge in a fight.
        var body = p;
        float size = grown * 1.05f, time = Time.GetTicksMsec() / 1000f + c.Id * 0.37f;
        if (art && _zoom >= 9 && !Main.Paused)
        {
            if (w.TickCount - c.LastMoveTick < 5) body.Y -= Math.Abs(Mathf.Sin(time * 9)) * _zoom * 0.1f;
            else if (c.Goal is Goal.Fight or Goal.Hunt && c.Target is { Alive: true } foe && Math.Abs(foe.X - c.X) <= 1 && Math.Abs(foe.Y - c.Y) <= 1)
                body += new Vector2(foe.X - c.X, foe.Y - c.Y) * Math.Max(0, Mathf.Sin(time * 7)) * _zoom * 0.22f;
            else if (c.Person is { Place: "yard", Job: "" } && ShowsTown) body.X += Math.Max(0, Mathf.Sin(time * 5)) * _zoom * 0.2f; // training
            else size *= 1 + 0.02f * Mathf.Sin(time * 2.2f);
        }
        if (!art || !CreatureArt.Draw(book, this, c, body, _zoom, c.Hidden ? 0.6f : 1, size, _left.Contains(c.Id)))
        {
            var color = _colors[Main.Content.Species.IndexOf(c.Species)].Lightened(0.4f);
            if (c.Hidden) color.A = 0.45f;
            Glyph(p, c.Species.Symbol, _zoom * 1.45f * grown, color);
        }
        if (art && _zoom >= 11 && (c.IsGuardian || c.IsKeeper))
            book.Draw(this, Frame(c.IsGuardian ? "fx_crown_guardian" : "fx_crown_keeper", (int)(Time.GetTicksMsec() / 250) % 4), p + new Vector2(0, -_zoom * (0.95f + 0.25f * c.Species.Tier)), _zoom, CreatureArt.LookOf(c));
        if (c.Carry > 1 && !(art && book.Draw(this, "icon_carry", p + new Vector2(_zoom * 0.4f, _zoom * 0.25f), _zoom, default, 1, 0.8f))) DrawCircle(p + new Vector2(_zoom * 0.38f, _zoom * 0.3f), _zoom * 0.16f, new Color(0.65f, 0.9f, 0.45f));
        if (w.IsReborn(c)) GodPanel.DrawStar(this, p, _zoom);
        if (_zoom < 18) return;
        var (icon, mark) = w.TickCount < c.StunnedUntil ? ("snare", "@") : c.Poison > 0.5 ? ("poison", "~") : c.Goal switch
        {
            Goal.Flee => ("flee", "!"), Goal.Hide when !c.Hidden => ("flee", "!"), Goal.Fight or Goal.Hunt => ("fight", "x"), Goal.SeekMate => ("love", "+"),
            Goal.Rest when c.Person == null || c.Person.Place is "home" or "" or "inn" => ("sleep", "z"), Goal.Dig => ("dig", "#"), Goal.Loot or Goal.Harvest or Goal.TakeCore => ("loot", "$"), _ => ("", ""),
        };
        var above = p + new Vector2(_zoom * 0.5f, -_zoom * 0.6f);
        if (mark != "" && !(art && book.Draw(this, $"icon_{icon}", above, _zoom, default, 0.9f, 0.85f))) Glyph(above, mark, _zoom * 0.55f, new Color(1, 1, 1, 0.75f));
        bool citizen = c.Person is { Resident: true };
        if (!c.Notable && c.Person == null || citizen && Main.Selected != c && _zoom < 40) return;
        var name = c.Person != null ? new Color(0.75f, 0.95f, 0.9f, 0.9f) : new Color(1, 0.9f, 0.65f, 0.9f);
        if (ShowsTown) _labels.Add((p + new Vector2(0, -_zoom * 1.15f), c.FullName, name)); else Glyph(p + new Vector2(0, -_zoom * 1.15f), c.FullName, 13, name);
    }

    private readonly System.Collections.Generic.HashSet<int> _left = [];

    // ---- Effects ----

    private static readonly string[] _bolts = ["fx_arrow", "fx_fire", "fx_poison", "fx_water", "fx_earth", "fx_wind", "fx_light", "fx_dark"];
    private readonly System.Collections.Generic.Dictionary<(string, int), string> _frames = [];
    private string Frame(string id, int n)
    {
        if (!_frames.TryGetValue((id, n), out var name)) _frames[(id, n)] = name = $"{id}_{n}";
        return name;
    }

    private long _seenEffect;
    private readonly System.Collections.Generic.List<(World.Effect Effect, ulong Start)> _playing = [];

    /// <summary>Effects play in real time, whatever the speed of the world.</summary>
    private void CollectEffects(World w)
    {
        ulong now = Time.GetTicksMsec();
        _playing.RemoveAll(e => now - e.Start > 700);
        if (w.Effects.Count == 0 || w.Effects[^1].Number < _seenEffect) { _seenEffect = w.Effects.Count == 0 ? 0 : w.Effects[^1].Number; return; }
        for (int i = w.Effects.Count - 1; i >= 0 && w.Effects[i].Number > _seenEffect; i--)
        {
            var e = w.Effects[i];
            // Ordinary blows would only be noise when time races.
            if (OnFloor(e.Y) && _zoom >= 9 && _playing.Count < 120 && !(e.Id is "hit" or "burst" && (Main.Speed > 20 || _zoom < 13))) _playing.Add((e, now));
        }
        _seenEffect = w.Effects[^1].Number;
    }

    private void DrawEffects(World w, SpriteBook book, bool art, bool below)
    {
        if (!art) return;
        if (below) CollectEffects(w);
        ulong now = Time.GetTicksMsec();
        foreach (var (e, start) in _playing)
        {
            if (e.Id is "summon" or "quake" != below || !OnFloor(e.Y)) continue;
            int frame = (int)((now - start) / 90);
            float up = e.Id switch { "levelup" => 0.5f, "lightning" => 1.1f, _ => 0 };
            var look = e.Kind != null ? new Look(0.5f, 0.5f, 0, _manaColors[e.Kind.Number], 1) : default;
            book.Draw(this, Frame($"fx_{e.Id}", frame), Tile(e.X, e.Y) - new Vector2(0, up * _zoom), _zoom, look, e.Id is "levelup" or "evolve" ? 0.8f : 0.95f);
        }
    }

    /// <summary>A number that is always the same for one tile. Decides its variant.</summary>
    private static int Fixed(int tile) { uint h = (uint)tile * 2654435761u; return (int)((h ^ (h >> 15)) & 0x7fffffff); }

    private void DrawGround(World w, SpriteBook book)
    {
        int first = Floor * Rows;
        var decor = w.Floors[Floor].Def.Decor;
        bool lands = _lands.Length > 0 && w.Biome.Length == w.Rock.Length;
        int x0 = Math.Max(0, (int)(-_offset.X / _zoom)), x1 = Math.Min(w.W - 1, (int)((Size.X - _offset.X) / _zoom));
        int y0 = Math.Max(0, (int)(-_offset.Y / _zoom)), y1 = Math.Min(Rows - 1, (int)((Size.Y - _offset.Y) / _zoom));
        for (int y = first + y0; y <= first + y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = y * w.W + x, v = Fixed(i) % 3;
                var land = lands ? _lands[w.Biome[i]] : Land.Bare;
                string id = w.Surface[i] switch
                {
                    World.Ground.Grass => Grass[v], World.Ground.Path => PathTile[v], World.Ground.Wood => Wood[v], World.Ground.Field => Field[v], World.Ground.Water => Water[v],
                    World.Ground.Tree => Tree[v], World.Ground.House => House[v],
                    _ => !w.Rock[i] ? w.Nest[i] ? NestTile[v] : land.IsPool(x, y) ? land.Pool : land.Floor[v] : w.Open(x - 1, y) || w.Open(x + 1, y) || w.Open(x, y - 1) || w.Open(x, y + 1) ? land.Wall[v] : land.Rock[v],
                };
                var p = Tile(x, y);
                book.Draw(this, id, p, _zoom, default);
                if (w.Rock[i] || w.Surface[i] != 0 || w.Nest[i]) continue;
                float moss = w.Moss[i];
                if (land.Pool != "" && land.IsPool(x, y)) continue;
                if (moss > 0.12f) book.Draw(this, land.Moss[moss > 0.75f ? 2 : moss > 0.4f ? 1 : 0], p, _zoom, default, 0.9f, 1, (Fixed(i) & 8) != 0);
                // Mushrooms, crystals, old bones: every floor has its own things lying around.
                if ((land.Decor.Count > 0 ? land.Decor : decor) is { Count: > 0 } things && Fixed(i + 3) % 31 == 0 && moss < 0.8f) { int d = Fixed(i + 11); book.Draw(this, Prop(things[d % things.Count], (d >> 4) & 1), p, _zoom, w.KindAt(i) is { } glow ? new Look(0.5f, 0.5f, d, _manaColors[glow.Number], 1) : default, 0.8f, 0.9f, (d & 8) != 0); }
                if (w.Mana[i] > 0.6f && Fixed(i + 7) % 6 == 0 && w.KindAt(i) is { } kind) book.Draw(this, Decor(kind, Fixed(i) & 1), p, _zoom, default, 0.85f);
            }
        // The colour of the mana lies over the ground like a haze.
        if (_haze != null) DrawTextureRect(_haze, new Rect2(_offset, new Vector2(w.W, Rows) * _zoom), false);
        if (Floor == 0 && w.Town is { } town)
            foreach (var b in town.Buildings)
                if (b.Kind != "house") book.Draw(this, $"sign_{b.Kind}", Tile(b.DoorX + 1, b.DoorY), _zoom, default);
    }

    private static string[] Three(string id) => [$"{id}_0", $"{id}_1", $"{id}_2"];
    private static readonly string[] Grass = Three("grass"), PathTile = Three("path"), Wood = Three("wood_floor"), Field = Three("field"), Water = Three("water"), Tree = Three("tree"),
        House = Three("house_wall"), NestTile = Three("nest_floor");
    private Land[] _lands = [];

    /// <summary>How one landscape looks: the names of its pictures, or those of the bare cave where it has none.</summary>
    private sealed class Land
    {
        public static readonly Land Bare = new(null, null);
        public readonly string[] Floor, Wall, Rock, Moss;
        public readonly string Pool = "";
        public readonly System.Collections.Generic.List<string> Decor = [];
        public readonly Color Color = new(0.24f, 0.21f, 0.23f);
        private readonly float _deep = 2;
        public Land(BiomeDef? b, SpriteBook? book)
        {
            string[] Own(string part, string usual) => b != null && book != null && book.Has($"biome_{b.Id}_{part}_0") ? Three($"biome_{b.Id}_{part}") : Three(usual);
            (Floor, Wall, Rock) = (Own("floor", "cave_floor"), Own("wall", "cave_wall"), Own("rock", "cave_rock"));
            Moss = b != null && book != null && book.Has($"biome_{b.Id}_moss_1") ? [$"biome_{b.Id}_moss_1", $"biome_{b.Id}_moss_2", $"biome_{b.Id}_moss_3"] : ["moss_1", "moss_2", "moss_3"];
            if (b == null) return;
            Color = Color.FromString(b.Color, Color);
            Decor = b.Decor;
            if (b.Pools <= 0 || book?.Has($"biome_{b.Id}_pool") != true) return;
            Pool = $"biome_{b.Id}_pool";
            _deep = 0.5f + 0.2f * (MathF.Sqrt(-2 * MathF.Log((float)Math.Min(0.9, b.Pools))) - 0.95f);
        }
        /// <summary>Lakes lie where a slow, fixed noise is high.</summary>
        public bool IsPool(int x, int y)
        {
            if (_deep >= 1) return false;
            const int cell = 6;
            int cx = x / cell, cy = y / cell;
            float fx = x % cell / (float)cell, fy = y % cell / (float)cell;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            static float At(int a, int b) => (Fixed(a * 7919 + b * 104729) & 0xffff) / 65535f;
            return Mathf.Lerp(Mathf.Lerp(At(cx, cy), At(cx + 1, cy), fx), Mathf.Lerp(At(cx, cy + 1), At(cx + 1, cy + 1), fx), fy) > _deep;
        }
    }
    private readonly System.Collections.Generic.Dictionary<(string, int), string> _decor = [], _props = [];
    private string Prop(string name, int variant)
    {
        if (!_props.TryGetValue((name, variant), out var id)) _props[(name, variant)] = id = $"prop_{name}_{variant}";
        return id;
    }
    private string Decor(ManaDef kind, int variant)
    {
        if (!_decor.TryGetValue((kind.Id, variant), out var id)) _decor[(kind.Id, variant)] = id = $"mana_{kind.Id}_{variant}";
        return id;
    }
}
