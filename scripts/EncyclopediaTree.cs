using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace IsekaiDungeon;

/// <summary>One form in a tree: an evolved species or a class.</summary>
public sealed class FormNode
{
    public required string Id { get; init; }
    public string Title = "", Status = "", Tip = "";
    public int Tier;
    public Texture2D?[] Pictures = [];
    public string Letter = "?";
    public Color Color = Colors.White;
    /// <summary>Colour of the frame, for example by rarity.</summary>
    public Color? Frame;
    public bool Seen = true, Living, Dim;
    /// <summary>Name of the selected creature, if it has this form.</summary>
    public string Tag = "";
    public readonly List<FormEdge> In = [], Out = [];
    internal int Column;
    internal float Row;
    internal bool Placed;
}

public sealed class FormEdge
{
    public required string Id { get; init; }
    public required FormNode From { get; init; }
    public required FormNode To { get; init; }
    /// <summary>Written in front of the target. Edges of one path share it.</summary>
    public string Label = "";
    public bool Dim;
    /// <summary>0 to 1: how far the selected creature is on this path. Below 0: not its path.</summary>
    public double Progress = -1;
}

/// <summary>Draws forms from left to right by tier, connected by lines. It is only redrawn when something changes.</summary>
public partial class EncyclopediaTree : Control
{
    private const float Head = 30, Edge = 16;
    // Tall cards with the picture on top, or flat ones where many forms stand below each other.
    private float CardW = 140, CardH = 104, RowH = 124;
    private bool _flat;
    private static readonly Color Gold = Ui.C(Ui.Ink), Green = Ui.C(Ui.Good), Line = Ui.C(Ui.Faint);

    public Action<string>? Picked;
    /// <summary>What the columns are called, for example "Tier".</summary>
    public string ColumnName = "Tier";
    public string Current { get; private set; } = "";

    private readonly List<FormNode> _nodes = [];
    private readonly List<FormEdge> _edges = [];
    private float[] _columnX = [];
    private string[] _columnTitle = [];
    private Vector2 _extent = new(1, 1), _offset;
    private float _zoom = 1;
    private bool _userView, _pressed, _dragging;
    private Vector2 _pressedAt;
    private FormNode? _hover;
    private int _smallestTier;
    private readonly HashSet<FormEdge> _related = [];

    public IReadOnlyList<FormNode> Nodes => _nodes;
    public IReadOnlyList<FormEdge> Edges => _edges;

    public override void _Ready()
    {
        ClipContents = true;
        FocusMode = FocusModeEnum.Click;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        Resized += () => { if (!_userView) Fit(); };
        MouseExited += () => { if (_hover != null) { _hover = null; QueueRedraw(); } };
    }

    public void Show(List<FormNode> nodes, List<FormEdge> edges)
    {
        _nodes.Clear();
        _edges.Clear();
        _nodes.AddRange(nodes);
        _edges.AddRange(edges);
        foreach (var n in _nodes) { n.In.Clear(); n.Out.Clear(); n.Placed = false; }
        foreach (var e in _edges) { e.From.Out.Add(e); e.To.In.Add(e); }
        _hover = null;
        Arrange();
        _userView = false;
        Fit();
    }

    public void Mark(string id, bool reveal = false)
    {
        Current = id;
        // Everything on the way to this form, and everything that can come after it.
        _related.Clear();
        if (_nodes.Find(n => n.Id == id) is { } start)
        {
            void Follow(FormNode n, bool back) { foreach (var e in back ? n.In : n.Out) if (_related.Add(e)) Follow(back ? e.From : e.To, back); }
            Follow(start, true);
            Follow(start, false);
        }
        if (reveal && _nodes.Find(n => n.Id == id) is { } node)
        {
            // Move only as far as needed.
            var r = Box(node);
            var move = Vector2.Zero;
            if (r.Position.X < 10) move.X = 10 - r.Position.X; else if (r.End.X > Size.X - 10) move.X = Size.X - 10 - r.End.X;
            if (r.Position.Y < Head + 14) move.Y = Head + 14 - r.Position.Y; else if (r.End.Y > Size.Y - 10) move.Y = Size.Y - 10 - r.End.Y;
            _offset += move;
        }
        QueueRedraw();
    }

    // ------------------------------------------------------------ arranging

    private void Arrange()
    {
        // The column is the tier. If a mod lets two forms of one tier follow each other, the later one moves right.
        _smallestTier = _nodes.Count == 0 ? 0 : _nodes.Min(n => n.Tier);
        foreach (var n in _nodes) n.Column = n.Tier - _smallestTier;
        for (int round = 0; round < _nodes.Count; round++)
        {
            bool moved = false;
            foreach (var e in _edges)
                if (e.From != e.To && e.To.Column <= e.From.Column && e.From.Column + 1 < _nodes.Count + 8 && !Leads(e.To, e.From)) { e.To.Column = e.From.Column + 1; moved = true; }
            if (!moved) break;
        }
        int columns = _nodes.Count == 0 ? 0 : _nodes.Max(n => n.Column) + 1;
        ArrangeTree(columns);
        // A tree keeps lines clear of other forms, but gets very tall when many forms have several origins.
        if (_nodes.Count > 0 && _nodes.Max(n => n.Row) - _nodes.Min(n => n.Row) > 12) ArrangeNet(columns);
        float top = _nodes.Count == 0 ? 0 : _nodes.Min(n => n.Row);
        foreach (var n in _nodes) n.Row -= top;
        _flat = _nodes.Count > 0 && _nodes.Max(n => n.Row) > 8.5f;
        (CardW, CardH, RowH) = _flat ? (178, 50, 62) : (140, 104, 124);

        // Columns are wider apart where a line carries more than a short word.
        _columnX = new float[columns];
        _columnTitle = new string[columns];
        float x = Edge;
        for (int c = 0; c < columns; c++)
        {
            if (c > 0)
            {
                int longest = _edges.Where(e => e.To.Column == c && e.Label != "").SelectMany(e => e.Label.Split('\n')).Select(l => l.Length).DefaultIfEmpty(0).Max();
                x += CardW + Math.Clamp(46 + longest * 6.6f, 70, 190);
            }
            _columnX[c] = x;
            var tiers = _nodes.Where(n => n.Column == c).Select(n => n.Tier).Distinct().ToList();
            _columnTitle[c] = tiers.Count == 1 ? $"{ColumnName} {tiers[0]}" : $"Step {c + 1}";
        }
        _extent = new Vector2(x + CardW + Edge, Head + (_nodes.Count == 0 ? 0 : _nodes.Max(n => n.Row)) * RowH + CardH + Edge + 10);
    }

    /// <summary>For large graphs where many forms have several origins: sorts every column so that lines are short and rarely cross.</summary>
    private void ArrangeNet(int columns)
    {
        var column = Enumerable.Range(0, columns).Select(c => _nodes.Where(n => n.Column == c).ToList()).ToArray();
        foreach (var list in column) for (int i = 0; i < list.Count; i++) list[i].Row = i - (list.Count - 1) / 2f;
        double best = double.MaxValue;
        var kept = _nodes.ToDictionary(n => n, n => n.Row);
        for (int round = 0; round < 60; round++)
        {
            bool right = round % 2 == 0;
            for (int k = 0; k < columns; k++)
            {
                var list = column[right ? k : columns - 1 - k];
                float Wish(FormNode n)
                {
                    var near = (round > 40 ? n.In.Select(e => e.From).Concat(n.Out.Select(e => e.To)) : right ? n.In.Select(e => e.From) : n.Out.Select(e => e.To)).ToList();
                    return near.Count == 0 ? n.Row : near.Average(o => o.Row);
                }
                var wish = list.Select(n => (Node: n, Row: Wish(n))).OrderBy(w => w.Row).ToList();
                // As close to the wishes as possible, but at least one row apart: neighbours that would overlap move as a block.
                var blocks = new List<(float Sum, int Count)>();
                for (int i = 0; i < wish.Count; i++)
                {
                    blocks.Add((wish[i].Row - i, 1));
                    while (blocks.Count > 1 && blocks[^2].Sum / blocks[^2].Count > blocks[^1].Sum / blocks[^1].Count)
                    {
                        blocks[^2] = (blocks[^2].Sum + blocks[^1].Sum, blocks[^2].Count + blocks[^1].Count);
                        blocks.RemoveAt(blocks.Count - 1);
                    }
                }
                int at = 0;
                foreach (var (sum, count) in blocks) for (int i = 0; i < count; i++, at++) wish[at].Node.Row = sum / count + at;
            }
            double cost = _edges.Sum(e => Math.Abs(e.From.Row - e.To.Row));
            for (int i = 0; i < _edges.Count; i++)
                for (int j = i + 1; j < _edges.Count; j++)
                    if (_edges[i].From.Column == _edges[j].From.Column && (_edges[i].From.Row - _edges[j].From.Row) * (_edges[i].To.Row - _edges[j].To.Row) < 0) cost += 1.5;
            if (cost >= best) continue;
            best = cost;
            foreach (var n in _nodes) kept[n] = n.Row;
        }
        foreach (var n in _nodes) n.Row = kept[n];
    }

    private void ArrangeTree(int columns)
    {
        // Forms with one origin sit next to it. Forms with several are placed between them, wherever there is room.
        var taken = new List<float>[Math.Max(1, columns)];
        for (int i = 0; i < taken.Length; i++) taken[i] = [];
        FormNode? Parent(FormNode n)
        {
            var from = n.In.Select(e => e.From).Where(p => p != n && p.Column < n.Column).Distinct().ToList();
            return from.Count == 1 ? from[0] : null;
        }
        var children = _nodes.ToDictionary(n => n, _ => new List<FormNode>());
        var roots = new List<FormNode>();
        foreach (var n in _nodes) if (Parent(n) is { } p) children[p].Add(n); else roots.Add(n);

        float next = 0;
        foreach (var root in roots.OrderBy(r => r.Column))
        {
            // First as if it stood alone, starting at row 0.
            var rows = new Dictionary<FormNode, float>();
            float leaf = 0;
            float Lay(FormNode n)
            {
                if (children[n].Count == 0) return rows[n] = leaf++;
                float sum = 0;
                foreach (var k in children[n]) sum += Lay(k);
                return rows[n] = sum / children[n].Count;
            }
            Lay(root);
            // Every form needs its own place, and so do the lines that pass through a column.
            var cells = new List<(int Column, float Row)>();
            foreach (var (n, row) in rows)
            {
                int from = n == root ? n.In.Select(e => e.From.Column).Where(c => c < n.Column).DefaultIfEmpty(n.Column - 1).Min() : Parent(n)!.Column;
                for (int c = from + 1; c <= n.Column; c++) cells.Add((c, row));
            }
            var above = root.In.Select(e => e.From).Where(p => p.Placed).Distinct().ToList();
            float shift = next;
            if (above.Count > 0)
            {
                float wish = above.Average(p => p.Row) - rows[root];
                bool Free(float s) => cells.TrueForAll(c => taken[c.Column].TrueForAll(t => Math.Abs(t - c.Row - s) > 0.98f));
                shift = wish;
                for (float d = 0; d < 400; d += 0.25f)
                {
                    if (Free(wish + d)) { shift = wish + d; break; }
                    if (Free(wish - d)) { shift = wish - d; break; }
                }
            }
            foreach (var (n, row) in rows) { n.Row = row + shift; n.Placed = true; }
            foreach (var (c, row) in cells) taken[c].Add(row + shift);
            next = Math.Max(next, rows.Values.Max() + shift + 1);
        }
    }

    private static bool Leads(FormNode from, FormNode to)
    {
        var seen = new HashSet<FormNode>();
        var open = new Stack<FormNode>([from]);
        while (open.TryPop(out var n))
        {
            if (n == to) return true;
            if (seen.Add(n)) foreach (var e in n.Out) open.Push(e.To);
        }
        return false;
    }

    // ------------------------------------------------------------ view

    /// <summary>Shows everything if that stays readable, otherwise the beginning.</summary>
    public void Fit(bool everything = false)
    {
        if (Size.X < 20 || Size.Y < 20) return;
        float fit = Math.Min(Size.X / _extent.X, Size.Y / _extent.Y);
        // Too much to be readable as a whole: use the full width and let the reader scroll.
        _zoom = everything ? Math.Clamp(fit, 0.25f, 1.15f) : fit >= 0.74f ? Math.Min(fit, 1.15f) : Math.Clamp(Size.X / _extent.X, 0.74f, 1);
        var used = _extent * _zoom;
        _offset = new Vector2(used.X < Size.X ? (Size.X - used.X) / 2 : 0, used.Y < Size.Y ? Math.Min((Size.Y - used.Y) / 2, 40) : 0);
        _userView = everything;
        if (!everything && Current != "") Mark(Current, reveal: true);
        QueueRedraw();
    }

    public void ZoomBy(float factor, Vector2? at = null)
    {
        var p = at ?? Size / 2;
        float to = Math.Clamp(_zoom * factor, 0.25f, 1.8f);
        _offset = p - (p - _offset) * (to / _zoom);
        _zoom = to;
        Moved();
    }

    private void Moved()
    {
        _userView = true;
        // Some of it always stays in sight.
        var used = _extent * _zoom;
        _offset = _offset.Clamp(new Vector2(Math.Min(0, Size.X * 0.5f - used.X), Math.Min(0, Size.Y * 0.5f - used.Y)), Size * 0.5f);
        QueueRedraw();
    }

    private Rect2 Box(FormNode n) => new(_offset + new Vector2(_columnX[n.Column], Head + 10 + n.Row * RowH) * _zoom, new Vector2(CardW, CardH) * _zoom);
    public Vector2 CenterOf(string id) => _nodes.Find(n => n.Id == id) is { } node ? Box(node).GetCenter() : Vector2.Zero;
    private FormNode? At(Vector2 p) => p.Y < Head ? null : _nodes.Find(n => Box(n).HasPoint(p));

    public override string _GetTooltip(Vector2 at) => At(at)?.Tip ?? "";

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true } b: ZoomBy(1.12f, b.Position); AcceptEvent(); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true } b: ZoomBy(1 / 1.12f, b.Position); AcceptEvent(); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right or MouseButton.Middle } b:
                if (b.Pressed) { (_pressed, _dragging, _pressedAt) = (true, false, b.Position); break; }
                if (_pressed && !_dragging && b.ButtonIndex == MouseButton.Left && At(b.Position) is { } node) Picked?.Invoke(node.Id);
                _pressed = _dragging = false;
                break;
            case InputEventMouseMotion m:
                if (_pressed && (_dragging || m.Position.DistanceTo(_pressedAt) > 6)) { _dragging = true; _offset += m.Relative; Moved(); }
                var over = At(m.Position);
                if (over == _hover) break;
                _hover = over;
                MouseDefaultCursorShape = over != null ? CursorShape.PointingHand : CursorShape.Arrow;
                QueueRedraw();
                break;
        }
    }

    /// <summary>The next form in a direction, for the arrow keys.</summary>
    public string? Neighbour(int dx, int dy)
    {
        if (_nodes.Find(n => n.Id == Current) is not { } from) return _nodes.FirstOrDefault()?.Id;
        IEnumerable<FormNode> options = dx > 0 ? from.Out.Select(e => e.To) : dx < 0 ? from.In.Select(e => e.From) : _nodes.Where(n => n.Column == from.Column && (n.Row - from.Row) * dy > 0);
        return options.Where(n => n != from).OrderBy(n => Math.Abs(n.Row - from.Row)).FirstOrDefault()?.Id;
    }

    // ------------------------------------------------------------ drawing

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.075f, 0.072f, 0.067f));
        for (int c = 0; c < _columnX.Length; c++)
        {
            float x = _offset.X + _columnX[c] * _zoom;
            if (c % 2 == 1) DrawRect(new Rect2(x - 12 * _zoom, 0, (CardW + 24) * _zoom, Size.Y), new Color(1, 1, 1, 0.018f));
        }
        foreach (var e in _edges) if (!_related.Contains(e)) DrawEdge(e, false);
        foreach (var e in _edges) if (_related.Contains(e)) DrawEdge(e, true);
        DrawLabels(font);
        foreach (var n in _nodes) DrawNode(n, font);

        // The headings stay in place while the tree moves below them.
        DrawRect(new Rect2(0, 0, Size.X, Head), new Color(0.098f, 0.094f, 0.088f, 0.95f));
        for (int c = 0; c < _columnX.Length; c++)
            DrawString(font, new Vector2(_offset.X + _columnX[c] * _zoom, 20), _columnTitle[c], HorizontalAlignment.Center, CardW * _zoom, 14, new Color(0.7f, 0.72f, 0.78f));
    }

    private Vector2[] Path(FormEdge e)
    {
        Rect2 a = Box(e.From), b = Box(e.To);
        var from = new Vector2(a.End.X, a.GetCenter().Y);
        var to = new Vector2(b.Position.X, b.GetCenter().Y);
        // The bend lies directly behind the old form. From there the line runs straight to the new one.
        float gap = Math.Max(20 * _zoom, _offset.X + _columnX[Math.Min(_columnX.Length - 1, e.From.Column + 1)] * _zoom - from.X);
        var bend = new Vector2(Math.Min(from.X + Math.Min(gap, 40 * _zoom), to.X), to.Y);
        var points = new Vector2[18];
        float mid = (bend.X - from.X) * 0.55f;
        for (int i = 0; i <= 16; i++) points[i] = from.BezierInterpolate(from + new Vector2(mid, 0), bend - new Vector2(mid, 0), bend, i / 16f);
        points[17] = to;
        return points;
    }

    private void DrawEdge(FormEdge e, bool strong)
    {
        var points = Path(e);
        var color = e.Dim ? new Color(Line, 0.13f) : strong ? new Color(Gold, e.From.Id == Current || e.To.Id == Current ? 0.95f : 0.55f) : new Color(Line, _flat ? 0.28f : 0.5f);
        DrawPolyline(points, color, (strong && !e.Dim ? 2.6f : 1.8f) * Math.Max(0.7f, _zoom), true);
        if (e.Progress < 0 || e.Dim) return;
        // The part of the way that lies behind the selected creature.
        float total = 0, sum = 0;
        for (int i = 1; i < points.Length; i++) total += points[i].DistanceTo(points[i - 1]);
        var done = new List<Vector2> { points[0] };
        for (int i = 1; i < points.Length; i++)
        {
            float step = points[i].DistanceTo(points[i - 1]);
            if (sum + step > total * e.Progress) { done.Add(points[i - 1].Lerp(points[i], step <= 0 ? 0 : (total * (float)e.Progress - sum) / step)); break; }
            sum += step;
            done.Add(points[i]);
        }
        if (done.Count > 1 && e.Progress > 0.01) DrawPolyline(done.ToArray(), Green, 4.5f * Math.Max(0.7f, _zoom), true);
    }

    private void DrawLabels(Font font)
    {
        int size = Mathf.RoundToInt(12.5f * _zoom);
        if (size < 7) return;
        foreach (var n in _nodes)
        {
            var paths = n.In.GroupBy(e => e.Id).ToList();
            if (paths.Count == 0) continue;
            var box = Box(n);
            float y = box.GetCenter().Y - 6 * _zoom;
            foreach (var path in Enumerable.Reverse(paths))
            {
                bool dim = path.All(e => e.Dim);
                double progress = path.Max(e => e.Progress);
                var lines = path.First().Label.Split('\n').ToList();
                if (progress >= 0) lines[^1] = $"{lines[^1]}  {Math.Floor(progress * 100):0}%".Trim();
                foreach (var line in Enumerable.Reverse(lines))
                {
                    if (line == "") continue;
                    float w = font.GetStringSize(line, HorizontalAlignment.Left, -1, size).X;
                    var at = new Vector2(box.Position.X - w - 7 * _zoom, y);
                    DrawStringOutline(font, at, line, HorizontalAlignment.Left, -1, size, 5, new Color(0.075f, 0.072f, 0.067f, 0.9f));
                    DrawString(font, at, line, HorizontalAlignment.Left, -1, size, dim ? new Color(1, 1, 1, 0.2f) : progress >= 0 ? Green : new Color(0.78f, 0.8f, 0.86f));
                    y -= size + 3;
                }
            }
        }
    }

    private void DrawNode(FormNode n, Font font)
    {
        var box = Box(n);
        if (!new Rect2(Vector2.Zero, Size).Intersects(box)) return;
        float alpha = n.Dim ? 0.3f : 1;
        bool current = n.Id == Current;
        var style = new StyleBoxFlat { BgColor = new Color(current ? new Color(0.25f, 0.24f, 0.225f) : _hover == n ? new Color(0.21f, 0.2f, 0.19f) : new Color(0.145f, 0.14f, 0.131f), n.Dim ? 0.6f : 1) };
        style.SetCornerRadiusAll(Mathf.RoundToInt(7 * _zoom));
        style.SetBorderWidthAll(current ? 3 : n.Tag != "" ? 3 : n.Frame != null ? 2 : 1);
        style.BorderColor = new Color(current ? Gold : n.Tag != "" ? Green : n.Frame ?? new Color(1, 1, 1, 0.14f), current || n.Tag != "" ? 1 : n.Frame != null ? 0.75f * alpha : alpha * 0.14f);
        DrawStyleBox(style, box);

        var art = _flat ? new Rect2(box.Position + new Vector2(5, 5) * _zoom, new Vector2(40, 40) * _zoom) : new Rect2(box.Position + new Vector2(CardW / 2 - 29, 6) * _zoom, new Vector2(58, 58) * _zoom);
        if (!n.Seen)
        {
            var light = new StyleBoxFlat { BgColor = new Color(0.27f, 0.26f, 0.245f, 0.8f * alpha) };
            light.SetCornerRadiusAll(Mathf.RoundToInt(10 * _zoom));
            DrawStyleBox(light, art.Grow(2 * _zoom));
        }
        DrawPicture(this, n.Pictures, n.Letter, n.Color, art, !n.Seen, alpha);

        int size = Mathf.RoundToInt(14 * _zoom), small = Mathf.RoundToInt(12 * _zoom);
        if (size < 6) return;
        float left = _flat ? 51 : 4, first = _flat ? 22 : 80, width = box.Size.X - (left + 4) * _zoom;
        var align = _flat ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        while (size > 8 && font.GetStringSize(n.Title, HorizontalAlignment.Left, -1, size).X > width) size--;
        DrawString(font, box.Position + new Vector2(left, first) * _zoom, n.Title, align, width, size, new Color(n.Seen ? Colors.White : Ui.C(Ui.Soft), alpha));
        DrawString(font, box.Position + new Vector2(left, first + 16) * _zoom, n.Status, align, width, small, new Color(n.Living ? Green : Ui.C(Ui.Dim), alpha));

        if (n.Tag == "") return;
        float tag = Math.Min(font.GetStringSize(n.Tag, HorizontalAlignment.Left, -1, small).X + 12 * _zoom, 190 * _zoom);
        var pill = new Rect2(box.GetCenter().X - tag / 2, box.Position.Y - (_flat ? 15 : 10) * _zoom, tag, 18 * _zoom);
        var back = new StyleBoxFlat { BgColor = Green };
        back.SetCornerRadiusAll(Mathf.RoundToInt(8 * _zoom));
        DrawStyleBox(back, pill);
        DrawString(font, pill.Position + new Vector2(6 * _zoom, 13.5f * _zoom), n.Tag, HorizontalAlignment.Center, tag - 12 * _zoom, small, new Color(0.04f, 0.1f, 0.06f), TextServer.JustificationFlag.None);
    }

    /// <summary>Pictures on top of each other, as large as fits. Without any, the letter of the species.</summary>
    public static void DrawPicture(CanvasItem on, Texture2D?[] pictures, string letter, Color color, Rect2 box, bool dark, float alpha = 1)
    {
        var black = new Color(0.02f, 0.022f, 0.03f, alpha);
        bool any = false;
        // Every picture has the same number of pixels per tile, so one factor fits a body and larger clothes.
        var largest = new Vector2(1, 1);
        foreach (var p in pictures) if (p != null) largest = largest.Max(p.GetSize());
        float factor = Math.Min(box.Size.X / largest.X, box.Size.Y / largest.Y);
        foreach (var p in pictures)
        {
            if (p == null) continue;
            any = true;
            var size = p.GetSize() * factor;
            on.DrawTextureRect(p, new Rect2(box.GetCenter() - size / 2, size), false, dark ? black : new Color(1, 1, 1, alpha));
        }
        if (any) return;
        var font = Ui.Sans;
        int height = Math.Max(8, Mathf.RoundToInt(box.Size.Y * 0.72f));
        on.DrawString(font, new Vector2(box.Position.X, box.GetCenter().Y + height * 0.36f), letter, HorizontalAlignment.Center, box.Size.X, height, dark ? black : new Color(color, alpha));
    }
}

/// <summary>A picture on a page of the encyclopedia.</summary>
public partial class EncyclopediaPicture : Control
{
    public Texture2D?[] Pictures = [];
    public string Letter = "?";
    public Color Color = Colors.White;
    public bool Framed = true;

    public override void _Ready() => TextureFilter = TextureFilterEnum.LinearWithMipmaps;

    public override void _Draw()
    {
        if (Framed)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.13f, 0.125f, 0.14f));
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.13f), false, 1);
        }
        float pad = Framed ? 7 : 0;
        EncyclopediaTree.DrawPicture(this, Pictures, Letter, Color, new Rect2(pad, pad, Size.X - 2 * pad, Size.Y - 2 * pad), false);
    }
}

/// <summary>The six attributes as small bars. The scale is not linear, so that weak forms can be told apart too.</summary>
public partial class EncyclopediaBars : Control
{
    public (string Name, double Value, Color Color)[] Values = [];
    public double Largest = 100;

    public override void _Ready() => CustomMinimumSize = new Vector2(0, (Values.Length + 1) / 2 * 23);

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        float half = Size.X / 2;
        for (int i = 0; i < Values.Length; i++)
        {
            var (name, value, color) = Values[i];
            float x = i % 2 * half, y = i / 2 * 23;
            DrawString(font, new Vector2(x, y + 16), name, HorizontalAlignment.Left, -1, 14, Ui.C(Ui.Dim));
            var bar = new Rect2(x + 82, y + 6, Math.Max(20, half - 82 - 56), 11);
            DrawRect(bar, new Color(1, 1, 1, 0.08f));
            float share = (float)Math.Clamp(Math.Sqrt(Math.Max(0, value) / Math.Max(1, Largest)), 0, 1);
            DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * share, bar.Size.Y)), color);
            DrawString(font, new Vector2(bar.End.X + 8, y + 16), EncyclopediaWords.Num(value), HorizontalAlignment.Left, -1, 14);
        }
    }
}
