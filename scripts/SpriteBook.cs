using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

namespace IsekaiDungeon;

/// <summary>What makes one creature look different from others of its kind.</summary>
/// <param name="Shade">0 to 1, inherited. Usually light to dark.</param>
/// <param name="Hue">0 to 1, inherited. The kind of colour, such as blue to pink for slimes.</param>
/// <param name="Variant">Any number. Picks hairstyle, hair colour and clothes.</param>
/// <param name="Element">Colour of the mana the creature is attuned to.</param>
/// <param name="ElementStrength">0 not attuned, 1 fully.</param>
public readonly record struct Look(float Shade, float Hue, int Variant, Color Element, float ElementStrength);

/// <summary>
/// Loads all sprites from data/sprites and from the sprites folder of every mod, packs them into one texture and draws them.
/// A sprite consists of layers. A layer is drawn as it is, or multiplied with a colour from a palette.
/// Call Draw only while the target is being drawn, that is, inside its _Draw.
/// </summary>
public sealed class SpriteBook
{
    // Every picture is stored in several sizes, given in pixels per tile. Draw takes the next larger one and shrinks it
    // by less than half, so no line gets lost and pixels stay crisp at every zoom, without mipmaps that would blur.
    private static readonly int[] Sizes = [64, 32, 16, 8, 4];
    private const int Pad = 2;

    private sealed class Picture
    {
        public int W, H;
        public byte[] Pixels = [];
        public bool Tile;
        public Rect2I Crop;                           // the part that is not empty, only this is stored
        public readonly Rect2[] At = new Rect2[Sizes.Length];
    }

    private sealed class Palette
    {
        public string Kind = "";
        public Color[][] Rows = [];
        public float Attune;
        public uint Salt;
    }

    private sealed class Layer
    {
        public Picture[] Pictures = [];
        public string Tint = "";
        public Palette? Palette;
        public uint Salt;
    }

    private sealed class Sprite
    {
        public string Id = "";
        public Layer[] Layers = [];
        public int PixelsPerTile = 16;
        public Vector2 Size;                          // in tiles
        public bool Ground;
        public string Body = "";
        public Vector2? Hand, Grip;                   // in tiles, from the middle
        public Dictionary<string, Sprite>? Fitted;    // versions of an outfit for certain bodies
    }

    private readonly Dictionary<string, Sprite> _sprites = [];
    private readonly Dictionary<string, Palette> _palettes = [];
    private readonly Dictionary<string, Picture?> _pictures = [];
    private readonly Dictionary<string, Texture2D> _icons = [];
    private CanvasTexture? _atlas;
    private Rid _atlasRid;
    private ImageTexture? _texture;
    private byte[] _pixels = [];
    private int _width, _height, _x, _y, _row;        // size of the texture, and where the next picture goes

    // The body drawn last. Outfits and held items drawn at the same place adapt to it.
    private CanvasItem? _target;
    private Rid _targetRid;
    private Sprite? _body;
    private Vector2 _bodyCenter;

    public List<string> Problems { get; } = [];
    /// <summary>In tiles. Zero if there is no such sprite.</summary>
    public Vector2 SizeOf(string id) => _sprites.TryGetValue(id, out var s) ? s.Size : Vector2.Zero;
    public bool Has(string id) => _sprites.ContainsKey(id) || Living(id) != null;

    // ------------------------------------------------------------ drawing

    public bool Draw(CanvasItem target, string id, Vector2 center, float tilePixels, in Look look, float alpha = 1, float scale = 1, bool flip = false, float risen = 1)
    {
        if (Find(id) is not { } s) return false;
        if (!ReferenceEquals(target, _target)) { _target = target; _targetRid = target.GetCanvasItem(); _body = null; }

        float p = tilePixels * scale;
        if (s.Body != "" || s.Hand != null) { _body = s; _bodyCenter = center; }
        else if (_body != null && center == _bodyCenter)
        {
            if (s.Fitted != null && s.Fitted.TryGetValue(_body.Body, out var fitted)) s = fitted;
            if (s.Grip is { } grip && _body.Hand is { } hand)
            {
                var move = (hand - grip) * p;
                center += flip ? new Vector2(-move.X, move.Y) : move;
            }
        }

        int size = 0;
        while (size + 1 < Sizes.Length && Sizes[size + 1] >= p * 0.99f) size++;

        var box = s.Size * p;
        var rect = new Rect2(center - box / 2, box);
        if (s.Ground)
        {
            // Whole pixels, so that neighbouring tiles always touch. The small amount keeps rounding stable at exactly .5.
            var from = (rect.Position + new Vector2(0.501f, 0.501f)).Floor();
            rect = new Rect2(from, (rect.End + new Vector2(0.501f, 0.501f)).Floor() - from);
        }
        if (flip) rect.Size = new Vector2(-rect.Size.X, rect.Size.Y);   // Godot mirrors pictures with a negative width

        foreach (var layer in s.Layers)
        {
            var picture = Pick(layer, look);
            var crop = picture.Crop;
            if (crop.Size.X == 0) continue;
            var color = layer.Palette == null ? Colors.White : ColorOf(layer.Palette, look);
            color.A = alpha;
            var part = rect;
            if (!s.Ground)
            {
                float unit = p / s.PixelsPerTile;
                float left = flip ? picture.W - crop.End.X : crop.Position.X;
                part = new Rect2(rect.Position.X + left * unit, rect.Position.Y + crop.Position.Y * unit, crop.Size.X * (flip ? -unit : unit), crop.Size.Y * unit);
            }
            var region = picture.At[size];
            if (risen < 1)
            {
                // Only the lower part, for something that is still being built.
                float cut = Math.Clamp((rect.Position.Y + rect.Size.Y * (1 - risen) - part.Position.Y) / part.Size.Y, 0, 1);
                if (cut >= 1) continue;
                part = new Rect2(part.Position.X, part.Position.Y + part.Size.Y * cut, part.Size.X, part.Size.Y * (1 - cut));
                region = new Rect2(region.Position.X, region.Position.Y + region.Size.Y * cut, region.Size.X, region.Size.Y * (1 - cut));
            }
            RenderingServer.CanvasItemAddTextureRectRegion(_targetRid, part, _atlasRid, region, color, false, true);
        }
        return true;
    }

    /// <summary>
    /// Like Draw, but turned by an angle in radians (0 is right, clockwise on screen), for example for projectiles.
    /// A transform that was set with DrawSetTransform is reset by this.
    /// </summary>
    public bool DrawTurned(CanvasItem target, string id, Vector2 center, float tilePixels, in Look look, float angle, float alpha = 1, float scale = 1)
    {
        if (!Has(id)) return false;
        var rid = target.GetCanvasItem();
        var (body, bodyCenter) = (_body, _bodyCenter);
        _body = null;                                 // a projectile is not something held in a hand
        RenderingServer.CanvasItemAddSetTransform(rid, new Transform2D(angle, center));
        Draw(target, id, Vector2.Zero, tilePixels, look, alpha, scale);
        RenderingServer.CanvasItemAddSetTransform(rid, Transform2D.Identity);
        (_body, _bodyCenter) = (body, bodyCenter);
        return true;
    }

    public Texture2D? Icon(string id, in Look look)
    {
        if (Find(id) is not { } s) return null;
        var pictures = new Picture[s.Layers.Length];
        var colors = new Color[s.Layers.Length];
        var key = new System.Text.StringBuilder(id);
        for (int i = 0; i < pictures.Length; i++)
        {
            pictures[i] = Pick(s.Layers[i], look);
            colors[i] = s.Layers[i].Palette is { } palette ? ColorOf(palette, look) : Colors.White;
            key.Append('|').Append(Array.IndexOf(s.Layers[i].Pictures, pictures[i])).Append(',').Append(colors[i].ToRgba32());
        }
        if (_icons.TryGetValue(key.ToString(), out var known)) return known;

        var pixels = Compose(pictures, colors);
        int w = pictures[0].W, h = pictures[0].H;
        Bleed(pixels, w, h);
        var (big, bw, bh) = Scaled(pixels, w, h, Math.Max(1, 64 / s.PixelsPerTile), 1);
        var image = Image.CreateFromData(bw, bh, false, Image.Format.Rgba8, big);
        image.GenerateMipmaps();
        if (_icons.Count > 600) _icons.Clear();       // creatures come and go, so old icons must not pile up
        return _icons[key.ToString()] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>Puts coloured layers on top of each other.</summary>
    private static byte[] Compose(Picture[] pictures, Color[] colors)
    {
        var sum = new float[pictures[0].Pixels.Length];               // premultiplied
        for (int l = 0; l < pictures.Length; l++)
        {
            var src = pictures[l].Pixels;
            for (int i = 0; i < sum.Length; i += 4)
            {
                float a = src[i + 3] / 255f;
                for (int k = 0; k < 3; k++) sum[i + k] = src[i + k] * colors[l][k] * a + sum[i + k] * (1 - a);
                sum[i + 3] = a + sum[i + 3] * (1 - a);
            }
        }
        var pixels = new byte[sum.Length];
        for (int i = 0; i < sum.Length; i += 4)
        {
            if (sum[i + 3] <= 0) continue;
            for (int k = 0; k < 3; k++) pixels[i + k] = (byte)Math.Clamp(sum[i + k] / sum[i + 3] + 0.5f, 0, 255);
            pixels[i + 3] = (byte)(sum[i + 3] * 255 + 0.5f);
        }
        return pixels;
    }

    // ------------------------------------------------------------ the dead

    private Sprite? Find(string id)
    {
        if (_sprites.TryGetValue(id, out var s)) return s;
        if (Living(id) is not { } living) return null;
        // Both kinds at once, because the texture has to be sent to the graphics card again.
        var made = new[] { Dead(living, false), Dead(living, true) };
        try { Store(made); }
        catch (Exception e)
        {
            Problems.Add($"{id}: {e.Message}");
            return living;
        }
        foreach (var dead in made) _sprites.TryAdd(dead.Id, dead);
        return _sprites[id];
    }

    /// <summary>For ids like "cave_spider_zombie" that have no picture of their own: the sprite of the living species.</summary>
    private Sprite? Living(string id)
    {
        int end = id.EndsWith("_zombie", StringComparison.Ordinal) ? id.Length - 7 : id.EndsWith("_skeleton", StringComparison.Ordinal) ? id.Length - 9 : 0;
        return end > 0 && _sprites.TryGetValue(id[..end], out var s) && !s.Ground ? s : null;
    }

    /// <summary>Turns a living species into a zombie (washed out, with wounds) or a skeleton (pale edges and ribs, dark hollows).</summary>
    private Sprite Dead(Sprite living, bool bones)
    {
        var look = new Look(0.35f, 0.4f, 0, Colors.White, 0);
        var pictures = living.Layers.Select(l => Pick(l, look)).ToArray();
        var from = Compose(pictures, living.Layers.Select(l => l.Palette is { } p ? ColorOf(p, look) : Colors.White).ToArray());
        int w = pictures[0].W, h = pictures[0].H, n = w * h, unit = Math.Max(1, living.PixelsPerTile / 16);

        float Light(int i) => (from[i * 4] * 0.3f + from[i * 4 + 1] * 0.59f + from[i * 4 + 2] * 0.11f) / 255;
        float Vivid(int i) => (Math.Max(from[i * 4], Math.Max(from[i * 4 + 1], from[i * 4 + 2])) - Math.Min(from[i * 4], Math.Min(from[i * 4 + 1], from[i * 4 + 2]))) / 255f;

        // How far every pixel lies inside the body. The dark outline does not count as body.
        var depth = new int[n];
        for (int i = 0; i < n; i++) depth[i] = from[i * 4 + 3] > 200 && Light(i) > 0.14f ? 99 : 0;
        for (int round = 1; round <= 6 * unit; round++)
            for (int i = 0; i < n; i++)
            {
                if (depth[i] != 99) continue;
                int x = i % w, y = i / w;
                bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                if (edge || depth[i - 1] == round - 1 || depth[i + 1] == round - 1 || depth[i - w] == round - 1 || depth[i + w] == round - 1) depth[i] = round;
            }
        // Few bright, vivid pixels are eyes. They glow in a skeleton and turn blind in a zombie.
        var eyes = Enumerable.Range(0, n).Where(i => from[i * 4 + 3] > 200 && Light(i) > 0.42f && Vivid(i) > 0.55f).ToHashSet();
        if (eyes.Count > 8 * unit * unit) eyes.Clear();

        byte[] main = new byte[n * 4], extra = new byte[n * 4];
        void Set(byte[] to, int i, float r, float g, float b, int alpha)
        {
            to[i * 4] = (byte)Math.Clamp(r * 255, 0, 255);
            to[i * 4 + 1] = (byte)Math.Clamp(g * 255, 0, 255);
            to[i * 4 + 2] = (byte)Math.Clamp(b * 255, 0, 255);
            to[i * 4 + 3] = (byte)alpha;
        }
        for (int i = 0; i < n; i++)
        {
            int alpha = from[i * 4 + 3], y = i / w / unit;
            if (alpha == 0) continue;
            float light = Light(i);
            if (light <= 0.14f) { Set(main, i, 0.09f, 0.075f, 0.12f, alpha); continue; }
            if (bones)
            {
                int d = (depth[i] + unit - 1) / unit;
                // Inside, a backbone and ribs that bend downwards on both sides of it.
                int left = i, right = i;
                while (d > 2 && depth[left - 1] > 2 * unit) left--;
                while (d > 2 && depth[right + 1] > 2 * unit) right++;
                float side = Math.Abs(i - (left + right) / 2f) / unit;
                bool rib = right - left >= 4 * unit && side < 0.8f || (int)(y + 60 - side * 0.45f) % 3 == 0;
                float v = alpha <= 200 || d <= 1 ? 0.72f + light * 0.5f : d == 2 ? 0.5f + light * 0.4f : rib ? 0.62f + light * 0.4f : 0.13f;
                Set(main, i, v, v * 0.98f, v * (v < 0.2f ? 1.25f : 1), alpha);
                if (eyes.Contains(i)) Set(extra, i, 1, 1, 1, 255);
            }
            else
            {
                float v = eyes.Contains(i) ? 1.4f : 0.22f + light * 1.15f;
                float Mix(int k) => v * 0.78f + (0.22f + from[i * 4 + k] / 255f * 1.15f) * 0.22f;
                Set(main, i, Mix(0), Mix(1), Mix(2), alpha);
            }
        }
        if (!bones)
        {
            // Two or three open wounds, always in the same place for one species.
            var inner = Enumerable.Range(0, n).Where(i => depth[i] >= 2 * unit && !eyes.Contains(i)).ToArray();
            uint seed = Salt(living.Id);
            for (int k = 0; k < 3 && inner.Length > 12; k++)
            {
                seed = seed * 1664525 + 1013904223;
                int at = inner[(seed >> 8) % (uint)inner.Length];
                foreach (int i in inner)
                {
                    int dx = (i % w - at % w) / unit, dy = (i / w - at / w) / unit, far = Math.Abs(dx) + Math.Abs(dy);
                    if (far == 0) Set(extra, i, 0.17f, 0.06f, 0.1f, 255);
                    else if (far == 1 || far == 2 && k == 0) Set(extra, i, 0.46f, 0.14f, 0.15f, 255);
                }
            }
        }
        Layer Make(byte[] pixels, string palette)
        {
            Bleed(pixels, w, h);
            return new Layer { Pictures = [new Picture { W = w, H = h, Pixels = pixels }], Palette = palette == "" ? null : _palettes.GetValueOrDefault(palette) };
        }
        return new Sprite
        {
            Id = living.Id + (bones ? "_skeleton" : "_zombie"), PixelsPerTile = living.PixelsPerTile, Size = living.Size, Hand = living.Hand,
            Layers = [Make(main, bones ? "bones" : "rot"), Make(extra, bones ? "soul" : "")],
        };
    }

    // ------------------------------------------------------------ colours

    private static Picture Pick(Layer layer, in Look look) =>
        layer.Pictures.Length == 1 ? layer.Pictures[0] : layer.Pictures[Mixed(look.Variant, layer.Salt) % (uint)layer.Pictures.Length];

    /// <summary>The choice depends on the slot too, so that hair and clothes of one creature vary independently.</summary>
    private static uint Mixed(int variant, uint salt)
    {
        uint h = salt ^ unchecked((uint)variant * 2654435761u);
        h ^= h >> 15;
        h *= 0x2C1B3C6D;
        return h ^ (h >> 12);
    }

    private static uint Salt(string text)
    {
        uint h = 2166136261;
        foreach (char c in text) h = (h ^ c) * 16777619;
        return h;
    }

    private static Color ColorOf(Palette p, in Look look)
    {
        float strength = Math.Clamp(look.ElementStrength, 0, 1);
        if (p.Kind == "element") return p.Rows[0][0].Lerp(look.Element, strength);
        Color c;
        if (p.Kind == "choice") c = p.Rows[0][Mixed(look.Variant, p.Salt) % (uint)p.Rows[0].Length];
        else
        {
            float at = Unit(look.Hue) * (p.Rows.Length - 1);
            int row = Math.Min((int)at, p.Rows.Length - 1);
            c = Along(p.Rows[row], look.Shade);
            if (row + 1 < p.Rows.Length) c = c.Lerp(Along(p.Rows[row + 1], look.Shade), at - row);
        }
        return strength > 0 ? c.Lerp(look.Element, strength * p.Attune) : c;
    }

    private static float Unit(float v) => v >= 0 ? Math.Min(v, 1) : 0;   // also turns NaN into 0

    private static Color Along(Color[] colors, float t)
    {
        float at = Unit(t) * (colors.Length - 1);
        int i = Math.Min((int)at, colors.Length - 1);
        return i + 1 < colors.Length ? colors[i].Lerp(colors[i + 1], at - i) : colors[i];
    }

    // ------------------------------------------------------------ loading

    public static SpriteBook Load(string dataDir, IEnumerable<string> modFolders)
    {
        var book = new SpriteBook();
        try
        {
            book.LoadFolder(Path.Combine(dataDir, "sprites"), required: true);
            foreach (var mod in modFolders) book.LoadFolder(Path.Combine(mod, "sprites"), required: false);
            book.Finish();
        }
        catch (Exception e) { book.Problems.Add($"Sprites could not be loaded: {e.Message}"); book._sprites.Clear(); }
        return book;
    }

    private void LoadFolder(string dir, bool required)
    {
        if (dir.StartsWith("res://") || dir.StartsWith("user://")) dir = ProjectSettings.GlobalizePath(dir);
        if (!Directory.Exists(dir))
        {
            if (required) Problems.Add($"{dir}: folder not found");
            return;
        }
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        foreach (var file in FilesIn(dir, "*.json"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file), options);
                if (doc.RootElement.TryGetProperty("palettes", out var palettes))
                    foreach (var p in palettes.EnumerateObject()) Try($"{file}: palette '{p.Name}'", () => _palettes[p.Name] = ReadPalette(p.Name, p.Value));
                if (doc.RootElement.TryGetProperty("sprites", out var sprites))
                    foreach (var s in sprites.EnumerateObject()) Try($"{file}: sprite '{s.Name}'", () => _sprites[s.Name] = ReadSprite(s.Name, s.Value, Path.GetDirectoryName(file)!, used));
            }
            catch (Exception e) { Problems.Add($"{file}: {e.Message}"); }
        }
        // A picture that no manifest mentions is a sprite of its own, named like the file.
        foreach (var file in FilesIn(dir, "*.png"))
        {
            if (used.Contains(Path.GetFullPath(file))) continue;
            var id = Path.GetFileNameWithoutExtension(file);
            Try(file, () => _sprites[id] = Complete(new Sprite { Id = id, Layers = [new Layer { Pictures = [LoadPicture(file, used)] }] }));
        }
    }

    /// <summary>Everything below a folder, except "ui": those pictures belong to the interface, which loads them itself.</summary>
    private static IEnumerable<string> FilesIn(string dir, string pattern)
    {
        var ui = Path.Combine(dir, "ui") + Path.DirectorySeparatorChar;
        return Directory.GetFiles(dir, pattern, SearchOption.AllDirectories).Where(f => !f.StartsWith(ui, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal);
    }

    private void Try(string what, Action action)
    {
        try { action(); }
        catch (Exception e) { Problems.Add($"{what}: {e.Message}"); }
    }

    private static Palette ReadPalette(string name, JsonElement e)
    {
        Color[] Colors(JsonElement list) => list.EnumerateArray().Select(ReadColor).ToArray() is { Length: > 0 } c ? c : throw new FormatException("a list of colours is empty");
        var p = new Palette { Kind = e.TryGetProperty("kind", out var k) ? k.GetString() ?? "" : "gradient", Salt = Salt(name) };
        if (e.TryGetProperty("attune", out var a)) p.Attune = Math.Clamp(a.GetSingle(), 0, 1);
        p.Rows = p.Kind switch
        {
            "gradient" when e.TryGetProperty("rows", out var rows) => rows.EnumerateArray().Select(Colors).ToArray(),
            "gradient" or "choice" => [Colors(e.GetProperty("colors"))],
            "element" => [[e.TryGetProperty("default", out var d) ? ReadColor(d) : Godot.Colors.White]],
            _ => throw new FormatException($"unknown kind '{p.Kind}', use gradient, choice or element"),
        };
        return p.Rows.Length > 0 ? p : throw new FormatException("it has no colours");
    }

    private static Color ReadColor(JsonElement e)
    {
        var text = e.GetString() ?? "";
        return Color.HtmlIsValid(text) ? Color.FromHtml(text) : throw new FormatException($"'{text}' is not a colour like \"#c08040\"");
    }

    private Sprite ReadSprite(string id, JsonElement e, string dir, HashSet<string> used)
    {
        var s = new Sprite { Id = id };
        Picture Read(JsonElement file) => LoadPicture(Path.Combine(dir, file.GetString() ?? ""), used);
        if (e.ValueKind == JsonValueKind.String) { s.Layers = [new Layer { Pictures = [Read(e)] }]; return Complete(s); }

        s.Layers = e.GetProperty("layers").EnumerateArray().Select(l => new Layer
        {
            Pictures = l.TryGetProperty("files", out var files) ? files.EnumerateArray().Select(Read).ToArray() : [Read(l.GetProperty("file"))],
            Tint = l.TryGetProperty("tint", out var t) ? t.GetString() ?? "" : "",
            Salt = Salt(l.TryGetProperty("pick", out var pick) ? pick.GetString() ?? "" : ""),
        }).ToArray();
        if (e.TryGetProperty("pixels_per_tile", out var ppt)) s.PixelsPerTile = ppt.GetInt32();
        if (e.TryGetProperty("ground", out var g)) s.Ground = g.GetBoolean();
        if (e.TryGetProperty("body", out var b)) s.Body = b.GetString() ?? "";
        Vector2? Point(string name) => e.TryGetProperty(name, out var v) ? new Vector2(v[0].GetSingle() + 0.5f, v[1].GetSingle() + 0.5f) : null;
        s.Hand = Point("hand");
        s.Grip = Point("grip");
        return Complete(s);
    }

    private static Sprite Complete(Sprite s)
    {
        if (Array.IndexOf(Sizes, s.PixelsPerTile) < 0) throw new FormatException("pixels_per_tile must be 4, 8, 16, 32 or 64");
        if (s.Layers.Length == 0 || s.Layers.Any(l => l.Pictures.Length == 0)) throw new FormatException("it has no pictures");
        var first = s.Layers[0].Pictures[0];
        if (s.Layers.Any(l => l.Pictures.Any(p => p.W != first.W || p.H != first.H))) throw new FormatException("all its pictures must have the same size");
        var size = new Vector2(first.W, first.H);
        s.Size = size / s.PixelsPerTile;
        s.Hand = (s.Hand - size / 2) / s.PixelsPerTile;
        s.Grip = (s.Grip - size / 2) / s.PixelsPerTile;
        return s;
    }

    private Picture LoadPicture(string file, HashSet<string> used)
    {
        file = Path.GetFullPath(file);
        used.Add(file);
        if (!_pictures.TryGetValue(file, out var p))
        {
            _pictures[file] = null;
            if (!File.Exists(file)) throw new FileNotFoundException($"picture '{file}' not found");
            using var image = Image.LoadFromFile(file);
            if (image == null || image.IsEmpty()) throw new FormatException($"'{file}' is not a readable picture");
            if (image.GetWidth() > 256 || image.GetHeight() > 256) throw new FormatException($"'{file}' is larger than 256 pixels");
            if (image.IsCompressed()) image.Decompress();
            image.Convert(Image.Format.Rgba8);
            image.ClearMipmaps();
            _pictures[file] = p = new Picture { W = image.GetWidth(), H = image.GetHeight(), Pixels = image.GetData() };
            Bleed(p.Pixels, p.W, p.H);
        }
        return p ?? throw new FormatException($"'{file}' could not be used");
    }

    // ------------------------------------------------------------ atlas

    private void Finish()
    {
        foreach (var s in _sprites.Values)
        {
            foreach (var l in s.Layers)
            {
                if (l.Tint != "" && !_palettes.TryGetValue(l.Tint, out l.Palette)) Problems.Add($"Sprite '{s.Id}' uses the unknown palette '{l.Tint}'");
                if (s.Ground) foreach (var p in l.Pictures) p.Tile = true;
            }
            int dot = s.Id.LastIndexOf('.');
            if (dot > 0 && _sprites.TryGetValue(s.Id[..dot], out var plain)) (plain.Fitted ??= [])[s.Id[(dot + 1)..]] = s;
        }

        Store(_sprites.Values);
    }

    /// <summary>
    /// Adds the pictures of these sprites to the texture: in all sizes, without their empty borders, tallest first, side by side in rows.
    /// What is already there keeps its place, so this also works while the game runs.
    /// </summary>
    private void Store(IEnumerable<Sprite> sprites)
    {
        var ready = new List<(Picture Picture, int Size, byte[] Pixels, int W, int H)>();
        var seen = new HashSet<Picture>();
        foreach (var s in sprites)
            foreach (var p in s.Layers.SelectMany(l => l.Pictures))
            {
                if (!seen.Add(p)) continue;
                int step = Math.Max(1, s.PixelsPerTile / 4);          // so that the smaller sizes still start on whole pixels
                p.Crop = p.Tile ? new Rect2I(0, 0, p.W, p.H) : Used(p, step);
                if (p.Crop.Size.X == 0) continue;
                var part = Cut(p, p.Crop);
                for (int i = 0; i < Sizes.Length; i++)
                {
                    int up = Math.Max(1, Sizes[i] / s.PixelsPerTile), down = Math.Max(1, s.PixelsPerTile / Sizes[i]);
                    var (pixels, w, h) = Scaled(part, p.Crop.Size.X, p.Crop.Size.Y, up, down);
                    p.At[i] = new Rect2(0, 0, (float)p.Crop.Size.X * up / down, (float)p.Crop.Size.Y * up / down);
                    ready.Add((p, i, pixels, w, h));
                }
            }
        if (ready.Count == 0) return;
        ready.Sort((a, b) => b.H.CompareTo(a.H));

        bool first = _width == 0;
        if (first)
        {
            long area = ready.Sum(r => (long)(r.W + 2 * Pad) * (r.H + 2 * Pad));
            _width = area < 2048 * 2600 ? 2048 : area < 4096 * 6000L ? 4096 : 8192;
        }
        var places = new (int X, int Y)[ready.Count];
        for (int i = 0; i < ready.Count; i++)
        {
            int w = ready[i].W + 2 * Pad, h = ready[i].H + 2 * Pad;
            if (_x + w > _width) { _x = 0; _y += _row; _row = 0; }
            places[i] = (_x + Pad, _y + Pad);
            _x += w;
            _row = Math.Max(_row, h);
        }
        int needed = _y + _row, before = _height;
        if (needed > 16384) throw new InvalidOperationException("there is more art than fits into one texture");
        if (needed > _height)
        {
            _height = Math.Min(16384, needed + 512);                  // some room for the dead that appear later
            Array.Resize(ref _pixels, _width * _height * 4);
        }

        for (int i = 0; i < ready.Count; i++)
        {
            var (p, size, pixels, w, h) = ready[i];
            var (px, py) = places[i];
            // The border repeats the edge: visible for ground tiles, invisible for everything else.
            for (int dy = -Pad; dy < h + Pad; dy++)
                for (int dx = -Pad; dx < w + Pad; dx++)
                {
                    int from = (Math.Clamp(dy, 0, h - 1) * w + Math.Clamp(dx, 0, w - 1)) * 4, to = ((py + dy) * _width + px + dx) * 4;
                    pixels.AsSpan(from, 4).CopyTo(_pixels.AsSpan(to, 4));
                    if (!p.Tile && (dx < 0 || dy < 0 || dx >= w || dy >= h)) _pixels[to + 3] = 0;
                }
            p.At[size].Position = new Vector2(px, py);
        }

        using var image = Image.CreateFromData(_width, _height, false, Image.Format.Rgba8, _pixels);
        if (first)
        {
            // The filter belongs to the texture, so it does not matter which one the target uses.
            _texture = ImageTexture.CreateFromImage(image);
            _atlas = new CanvasTexture { DiffuseTexture = _texture, TextureFilter = CanvasItem.TextureFilterEnum.Linear };
            _atlasRid = _atlas.GetRid();
        }
        else if (_height == before) _texture!.Update(image);
        else _texture!.SetImage(image);
    }

    /// <summary>The smallest box around everything visible, on multiples of step.</summary>
    private static Rect2I Used(Picture p, int step)
    {
        int x0 = p.W, y0 = p.H, x1 = 0, y1 = 0;
        for (int y = 0; y < p.H; y++)
            for (int x = 0; x < p.W; x++)
            {
                if (p.Pixels[(y * p.W + x) * 4 + 3] == 0) continue;
                x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x + 1); y1 = Math.Max(y1, y + 1);
            }
        if (x1 == 0) return default;
        x0 = x0 / step * step;
        y0 = y0 / step * step;
        x1 = Math.Min(p.W, (x1 + step - 1) / step * step);
        y1 = Math.Min(p.H, (y1 + step - 1) / step * step);
        return new Rect2I(x0, y0, x1 - x0, y1 - y0);
    }

    private static byte[] Cut(Picture p, Rect2I box)
    {
        var to = new byte[box.Size.X * box.Size.Y * 4];
        for (int y = 0; y < box.Size.Y; y++)
            p.Pixels.AsSpan(((box.Position.Y + y) * p.W + box.Position.X) * 4, box.Size.X * 4).CopyTo(to.AsSpan(y * box.Size.X * 4));
        return to;
    }

    /// <summary>Enlarged by repeating pixels, or shrunk by averaging them.</summary>
    private static (byte[] Pixels, int W, int H) Scaled(byte[] src, int w, int h, int up, int down)
    {
        int nw = (w * up + down - 1) / down, nh = (h * up + down - 1) / down;
        var to = new byte[nw * nh * 4];
        for (int y = 0; y < nh; y++)
            for (int x = 0; x < nw; x++)
            {
                int at = (y * nw + x) * 4;
                if (down == 1) { src.AsSpan((y / up * w + x / up) * 4, 4).CopyTo(to.AsSpan(at, 4)); continue; }
                int r = 0, g = 0, b = 0, a = 0;
                for (int sy = y * down; sy < Math.Min(h, (y + 1) * down); sy++)
                    for (int sx = x * down; sx < Math.Min(w, (x + 1) * down); sx++)
                    {
                        int i = (sy * w + sx) * 4, k = src[i + 3];
                        r += src[i] * k; g += src[i + 1] * k; b += src[i + 2] * k; a += k;
                    }
                if (a == 0) continue;
                to[at] = (byte)(r / a); to[at + 1] = (byte)(g / a); to[at + 2] = (byte)(b / a);
                to[at + 3] = (byte)(a / (down * down));
            }
        if (down > 1) Bleed(to, nw, nh);
        return (to, nw, nh);
    }

    /// <summary>Gives transparent pixels the colour of their neighbours. Otherwise smooth scaling would mix in black.</summary>
    private static void Bleed(byte[] p, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int at = (y * w + x) * 4;
                if (p[at + 3] != 0) continue;
                int r = 0, g = 0, b = 0, n = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (x + dx < 0 || y + dy < 0 || x + dx >= w || y + dy >= h) continue;
                        int i = at + (dy * w + dx) * 4;
                        if (p[i + 3] == 0) continue;
                        r += p[i]; g += p[i + 1]; b += p[i + 2]; n++;
                    }
                if (n > 0) { p[at] = (byte)(r / n); p[at + 1] = (byte)(g / n); p[at + 2] = (byte)(b / n); }
            }
    }
}
