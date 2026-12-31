using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>
/// The look of the whole interface, in one place. One surface, one typeface for facts and one for stories.
/// Colour is only used when it means something: rarity, health, danger.
/// </summary>
public static class Ui
{
    // Text, from loud to quiet.
    public const string Ink = "#ebe6dc", Soft = "#c3bdb1", Dim = "#928b7f", Faint = "#625d55";
    // Meanings.
    public const string Good = "#8fbf7f", Warn = "#d9a25f", Bad = "#dd7a6c", Link = "#a9c3d6";

    public static readonly Color Surface = new(0.098f, 0.094f, 0.088f, 0.95f), Raised = new(1, 0.97f, 0.9f, 0.09f), Sunken = new(0, 0, 0, 0.28f), Hair = new(1, 0.97f, 0.9f, 0.1f);

    public static Font Sans { get; private set; } = ThemeDB.FallbackFont;
    public static Font SansMedium { get; private set; } = ThemeDB.FallbackFont;
    public static Font Serif { get; private set; } = ThemeDB.FallbackFont;
    public static Font SerifBold { get; private set; } = ThemeDB.FallbackFont;
    public static Theme Theme { get; private set; } = new();

    public static Color C(string hex) => Color.FromString(hex, Colors.White);

    public static string RarityHex(Rarity r) => r switch
    {
        Rarity.Common => Soft, Rarity.Uncommon => "#92c088", Rarity.Rare => "#7fb0dc", Rarity.Epic => "#b99ae0", Rarity.Legendary => "#e3a857", _ => "#e07f73",
    };

    // ---- Building blocks ----

    public static Label Text(string text, int size = 14, string color = Ink, Font? font = null)
    {
        var l = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", C(color));
        if (font != null) l.AddThemeFontOverride("font", font);
        return l;
    }

    public static Button Button(string text, string tip, Action action, bool toggle = false)
    {
        var b = new Button { Text = text, TooltipText = tip, FocusMode = Control.FocusModeEnum.None, ToggleMode = toggle };
        b.Pressed += action;
        return b;
    }

    /// <summary>The one button of a window that does what the window is for.</summary>
    public static Button Main(Button b)
    {
        b.AddThemeStyleboxOverride("normal", Box(C(Ink), 14, 7));
        b.AddThemeStyleboxOverride("hover", Box(Colors.White, 14, 7));
        b.AddThemeStyleboxOverride("pressed", Box(C(Soft), 14, 7));
        foreach (var s in new[] { "font_color", "font_hover_color", "font_pressed_color" }) b.AddThemeColorOverride(s, new Color(0.1f, 0.095f, 0.09f));
        b.AddThemeFontOverride("font", SansMedium);
        return b;
    }

    public static RichTextLabel Rich(Action<string>? clicked = null, bool story = false)
    {
        var t = new RichTextLabel { BbcodeEnabled = true, FocusMode = Control.FocusModeEnum.None, MetaUnderlined = false, HintUnderlined = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        if (story) { t.AddThemeFontOverride("normal_font", Serif); t.AddThemeFontOverride("bold_font", SerifBold); t.AddThemeFontSizeOverride("normal_font_size", 15); t.AddThemeFontSizeOverride("bold_font_size", 15); }
        if (clicked != null) t.MetaClicked += m => clicked(m.AsString());
        return t;
    }

    /// <summary>Names that somebody has eaten: a quiet gap in the text instead of a bright one.</summary>
    public static string Blackened(string text) => text.Contains('\u2588') ? System.Text.RegularExpressions.Regex.Replace(text, "\u2588+", m => $"[color=#4c4841]{m.Value}[/color]") : text;

    public static StyleBoxFlat Box(Color back, float sides = 0, float ends = 0, int round = 3)
    {
        var s = new StyleBoxFlat { BgColor = back, ContentMarginLeft = sides, ContentMarginRight = sides, ContentMarginTop = ends, ContentMarginBottom = ends, CornerDetail = 4 };
        s.SetCornerRadiusAll(round);
        return s;
    }

    public static PanelContainer Panel(float sides = 16, float ends = 14)
    {
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        p.AddThemeStyleboxOverride("panel", Box(Surface, sides, ends, 4));
        return p;
    }

    public static T Gap<T>(T box, int gap) where T : Container { box.AddThemeConstantOverride("separation", gap); return box; }
    public static Control Spring() => new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
    public static void Clear(Node box) { foreach (var c in box.GetChildren()) { box.RemoveChild(c); c.QueueFree(); } }

    // ---- Texts with markup ----

    /// <summary>Set once at the start, for the rows of rules.</summary>
    public static IReadOnlyList<IsekaiSim.LawDef> Laws = [];
    public static IReadOnlyList<IsekaiSim.DecreeDef> Decrees = [];

    public static string Safe(string s) => s.Replace("[", "[lb]");
    public static string Paint(string color, string text) => $"[color={color}]{text}[/color]";
    public static string Hint(string hint, string text) => $"[hint=\"{Safe(hint).Replace("\"", "'")}\"]{text}[/hint]";
    public static string LinkTo(Creature c, bool full = false) => $"[url={c.Id}][color={Link}]{Safe(full ? c.FullName : c.Name)}[/color][/url]";
    /// <summary>A word that opens its page in the book, or leads to a place. See Main.Follow for what a link can be.</summary>
    public static string Page(string link, string text, string color = Link, string hint = "") => $"[url={link}]{(hint != "" ? Hint(hint, Paint(color, Safe(text))) : Paint(color, Safe(text)))}[/url]";
    public static void Head(StringBuilder sb, string text, string note = "") => sb.Append($"{(sb.Length > 0 ? "\n" : "")}[b]{text}[/b]{(note != "" ? $"  [color={Dim}]{note}[/color]" : "")}\n");

    /// <summary>Two columns: what it is, and its value.</summary>
    public sealed class Facts(StringBuilder sb)
    {
        private bool _open;
        public void Add(string name, string value)
        {
            if (!_open) { sb.Append("[table=2]"); _open = true; }
            sb.Append($"[cell padding=0,2,18,2][color={Dim}]{name}[/color][/cell][cell expand=1 shrink=false padding=0,2,0,2]{value}[/cell]");
        }
        public void End() { if (_open) sb.Append("[/table]\n"); _open = false; }
    }

    // ---- The theme ----

    /// <summary>A small switch, drawn here because the one of the engine disappears on this surface.</summary>
    private static ImageTexture Switch(bool on)
    {
        const int w = 30, h = 16;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        var back = on ? C(Ink) : new Color(1, 0.97f, 0.9f, 0.18f);
        var knob = on ? new Color(0.13f, 0.125f, 0.117f) : C(Soft);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float pill = p.DistanceTo(new Vector2(Mathf.Clamp(p.X, h / 2f, w - h / 2f), h / 2f)) - h / 2f;
                float dot = p.DistanceTo(new Vector2(on ? w - h / 2f : h / 2f, h / 2f)) - (h / 2f - 3);
                var c = back with { A = back.A * Mathf.Clamp(0.5f - pill, 0, 1) };
                img.SetPixel(x, y, c.Lerp(knob, Mathf.Clamp(0.5f - dot, 0, 1)));
            }
        return ImageTexture.CreateFromImage(img);
    }

    public static void Load(string dataFolder)
    {
        Font Read(string name, Font fallback)
        {
            string file = Path.Combine(dataFolder, "fonts", name);
            if (!File.Exists(file)) return fallback;
            var f = new FontFile { Data = File.ReadAllBytes(file), Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.Light, SubpixelPositioning = TextServer.SubpixelPositioning.Auto };
            f.Fallbacks = [ThemeDB.FallbackFont];
            return f;
        }
        Sans = Read("FiraSans-Regular.woff2", ThemeDB.FallbackFont);
        SansMedium = Read("FiraSans-Medium.woff2", Sans);
        Serif = Read("SourceSerif4-Regular.woff2", Sans);
        SerifBold = Read("SourceSerif4-Semibold.woff2", Serif);

        var t = new Theme { DefaultFont = Sans, DefaultFontSize = 14 };
        var none = new StyleBoxEmpty();
        void Colors_(string type, params (string Name, string Color)[] list) { foreach (var (n, c) in list) t.SetColor(n, type, C(c)); }

        foreach (string type in new[] { "Button", "OptionButton", "MenuButton", "CheckBox", "CheckButton" })
        {
            bool field = type == "OptionButton";
            t.SetStylebox("normal", type, Box(field ? Raised with { A = 0.06f } : new Color(0, 0, 0, 0), 9, 5));
            t.SetStylebox("hover", type, Box(Raised, 9, 5));
            t.SetStylebox("pressed", type, Box(Raised with { A = 0.16f }, 9, 5));
            t.SetStylebox("hover_pressed", type, Box(Raised with { A = 0.2f }, 9, 5));
            t.SetStylebox("disabled", type, Box(new Color(0, 0, 0, 0), 9, 5));
            t.SetStylebox("focus", type, none);
            Colors_(type, ("font_color", Soft), ("font_hover_color", Ink), ("font_pressed_color", Ink), ("font_hover_pressed_color", Ink), ("font_disabled_color", Faint), ("font_focus_color", Soft));
        }
        t.SetStylebox("panel", "PanelContainer", none);
        foreach (string state in new[] { "", "_disabled", "_mirrored", "_disabled_mirrored" }) { t.SetIcon("checked" + state, "CheckButton", Switch(true)); t.SetIcon("unchecked" + state, "CheckButton", Switch(false)); }
        t.SetStylebox("panel", "TooltipPanel", Box(new Color(0.06f, 0.057f, 0.053f, 0.98f), 10, 6));
        t.SetColor("font_color", "TooltipLabel", C(Ink));
        t.SetFontSize("font_size", "TooltipLabel", 13);
        t.SetStylebox("panel", "PopupMenu", Box(new Color(0.13f, 0.125f, 0.117f), 6, 6));
        t.SetStylebox("hover", "PopupMenu", Box(Raised, 6, 3));
        t.SetConstant("v_separation", "PopupMenu", 8);
        Colors_("PopupMenu", ("font_color", Soft), ("font_hover_color", Ink));

        foreach (string type in new[] { "LineEdit", "TextEdit", "SpinBox" })
        {
            t.SetStylebox("normal", type, Box(Sunken, 9, 6));
            t.SetStylebox("focus", type, Box(Raised with { A = 0.05f }, 9, 6));
            t.SetStylebox("read_only", type, Box(Sunken, 9, 6));
            Colors_(type, ("font_color", Ink), ("font_placeholder_color", Dim), ("caret_color", Ink));
        }
        foreach (string type in new[] { "VScrollBar", "HScrollBar" })
        {
            t.SetStylebox("scroll", type, Box(new Color(0, 0, 0, 0), 3, 3));
            t.SetStylebox("grabber", type, Box(Raised with { A = 0.18f }, 0, 0, 3));
            t.SetStylebox("grabber_highlight", type, Box(Raised with { A = 0.32f }, 0, 0, 3));
            t.SetStylebox("grabber_pressed", type, Box(Raised with { A = 0.4f }, 0, 0, 3));
        }
        t.SetStylebox("slider", "HSlider", Box(Raised with { A = 0.16f }, 0, 2, 2));
        t.SetStylebox("grabber_area", "HSlider", Box(C(Dim), 0, 2, 2));
        t.SetStylebox("grabber_area_highlight", "HSlider", Box(C(Soft), 0, 2, 2));
        var line = new StyleBoxLine { Color = Hair, Thickness = 1 };
        t.SetStylebox("separator", "HSeparator", line);

        t.SetFont("normal_font", "RichTextLabel", Sans);
        t.SetFont("bold_font", "RichTextLabel", SansMedium);
        t.SetFontSize("normal_font_size", "RichTextLabel", 14);
        t.SetFontSize("bold_font_size", "RichTextLabel", 14);
        t.SetConstant("line_separation", "RichTextLabel", 3);
        t.SetConstant("table_v_separation", "RichTextLabel", 0);
        t.SetConstant("table_h_separation", "RichTextLabel", 0);
        t.SetColor("default_color", "RichTextLabel", C(Ink));
        t.SetColor("font_color", "Label", C(Ink));

        foreach (string type in new[] { "Tree", "ItemList" })
        {
            t.SetStylebox("panel", type, Box(Sunken, 6, 6));
            foreach (var state in new[] { "selected", "selected_focus", "hovered_selected", "hovered_selected_focus" }) t.SetStylebox(state, type, Box(Raised with { A = 0.16f }));
            t.SetStylebox("hovered", type, Box(Raised with { A = 0.05f }));
            t.SetStylebox("focus", type, none);
            Colors_(type, ("font_color", Soft), ("font_selected_color", Ink), ("font_hovered_color", Ink), ("title_button_color", Dim));
        }
        t.SetColor("guide_color", "ItemList", new Color(0, 0, 0, 0));
        t.SetColor("guide_color", "Tree", new Color(0, 0, 0, 0));
        foreach (var state in new[] { "title_button_normal", "title_button_hover", "title_button_pressed" }) t.SetStylebox(state, "Tree", Box(new Color(0, 0, 0, 0), 6, 4));
        Theme = t;
    }
}

public enum Sign { Pause, Play, Next, Close, Follow, Star }

/// <summary>A small button with a drawn sign: pause, play, next, close.</summary>
public partial class SignButton : Button
{
    /// <summary>A small star, filled or only its outline.</summary>
    public static void Star(CanvasItem on, Vector2 m, float r, Color color, bool full)
    {
        var points = new Vector2[11];
        for (int i = 0; i < 11; i++) points[i] = m + Vector2.Up.Rotated(i * Mathf.Pi / 5) * (i % 2 == 0 ? r : r * 0.45f);
        if (full) on.DrawColoredPolygon(points[..10], color); else on.DrawPolyline(points, color, 1.3f, true);
    }

    public Sign Sign;

    public static SignButton Make(Sign sign, string tip, Action action, bool toggle = false)
    {
        var b = new SignButton { Sign = sign, TooltipText = tip, FocusMode = FocusModeEnum.None, ToggleMode = toggle, CustomMinimumSize = new Vector2(30, 28) };
        b.Pressed += action;
        return b;
    }

    public override void _Draw()
    {
        var m = (Size / 2).Round();
        var ink = Ui.C(ButtonPressed || IsHovered() ? Ui.Ink : Ui.Soft);
        void Triangle(float x) => DrawColoredPolygon([m + new Vector2(x - 4, -5), m + new Vector2(x + 5, 0), m + new Vector2(x - 4, 5)], ink);
        switch (Sign)
        {
            case Sign.Pause: DrawRect(new Rect2(m + new Vector2(-5, -5), 3, 10), ink); DrawRect(new Rect2(m + new Vector2(2, -5), 3, 10), ink); break;
            case Sign.Play: Triangle(0); break;
            case Sign.Next: Triangle(-2); DrawRect(new Rect2(m + new Vector2(4, -5), 2, 10), ink); break;
            case Sign.Follow:
                DrawArc(m, 5, 0, Mathf.Tau, 24, ink, 1.5f, true);
                foreach (var d in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right }) DrawLine(m + d * 4, m + d * 8, ink, 1.5f, true);
                break;
            case Sign.Star: Star(this, m, 7, ink, ButtonPressed); break;
            case Sign.Close: DrawLine(m - new Vector2(4, 4), m + new Vector2(4, 4), ink, 1.5f, true); DrawLine(m + new Vector2(-4, 4), m + new Vector2(4, -4), ink, 1.5f, true); break;
        }
    }
}

/// <summary>A thin bar with its name and value.</summary>
public partial class Meter : Control
{
    public string Title = "", Value = "";
    public double Share;
    public Color Fill = Colors.White;

    public Meter() { CustomMinimumSize = new Vector2(0, 27); SizeFlagsHorizontal = SizeFlags.ExpandFill; MouseFilter = MouseFilterEnum.Ignore; }

    public void Show(double share, string value)
    {
        share = Math.Clamp(share, 0, 1);
        if (Math.Abs(share - Share) < 0.002 && value == Value) return;
        (Share, Value) = (share, value);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawString(Ui.Sans, new Vector2(0, 14), Title, HorizontalAlignment.Left, -1, 13, Ui.C(Ui.Dim));
        DrawString(Ui.Sans, new Vector2(0, 14), Value, HorizontalAlignment.Right, Size.X, 13, Ui.C(Ui.Soft));
        DrawRect(new Rect2(0, 20, Size.X, 3), Ui.Raised);
        DrawRect(new Rect2(0, 20, (float)(Size.X * Share), 3), Fill);
    }
}
