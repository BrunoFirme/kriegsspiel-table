using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

sealed class PenTool
{
    float PreviewLift => _overlay.Lift;
    readonly TableContext _c;
    readonly ToolOverlay _overlay;
    readonly DrawingLayer _drawings;
    readonly Sighting _sighting;
    readonly InkFill _bucket;
    public PenTool(TableContext c, ToolOverlay overlay, DrawingLayer drawings, Sighting sighting)
    {
        _c = c;
        _overlay = overlay;
        _drawings = drawings;
        _sighting = sighting;
        _bucket = new InkFill(c, drawings);
    }

    public const string FillKind = "fill";

    void Fill(Vec2 at)
    {
        if (_drawings.DrawsSight || _bucket.Region(at) is not { Count: >= 3 } ring) return;
        _c.S.Do(new Draw { Layer = Layers.Umpire, Stroke = new Stroke { Points = ring, Color = StrokeHex(), Width = 0, Board = _drawings.DrawBoard(), Fill = true } });
    }

    public static string Headless(string kind) => kind switch { "arrow" => "line", Polyline.CurvedArrow => Polyline.Curve, _ => kind };

    Stroke Inked(Stroke stroke)
    {
        if (!_drawings.DrawsSight) return stroke;
        stroke.Fill = false;
        SightBoard.Kind(stroke, _sighting.LineKind, _sighting.LineBlur);
        return stroke;
    }

    public string ShapeKind = "line";
    public Color PenColor = new(0.1f, 0.1f, 0.1f);
    public float PenOpacity = 1f;

    public const double ScaledCircle = 500, UnscaledCircle = 10;

    bool Scaled => _c.S.View.Calibration.UnitsPerMeter is { } u && u > 0;

    public double CircleReach
    {
        get => Math.Clamp((Scaled ? _c.Settings.CircleMetres : _c.Settings.CircleUnits) ?? (Scaled ? ScaledCircle : UnscaledCircle), RangeRings.LeastReach, RangeRings.MostReach);
        set
        {
            if (Scaled) _c.Settings.CircleMetres = Math.Clamp(value, RangeRings.LeastReach, RangeRings.MostReach);
            else _c.Settings.CircleUnits = Math.Clamp(value, RangeRings.LeastReach, RangeRings.MostReach);
            _c.Settings.Save();
            if (_c.Tool == Tool.Shape && ShapeKind == "ellipse") _c.Say(ShapeHint());
        }
    }

    public const double LeastPen = 0.01, MostPen = 100_000;
    public const double FirstPenUnits = 0.1;
    const double PenGrow = 1.1, TipLeastPixels = 2.5;

    double PerPixel => Ui.Scale / Math.Max(0.01, _c.Rig.PixelsPerUnit());

    double UnitsPerKept => _c.S.View.Calibration.UnitsPerMeter is { } perMetre && perMetre > 0 ? perMetre : 1;

    double ShownPerKept => Scaled ? _c.S.View.Calibration.PerMetre : 1;

    double? PenKept => Scaled ? _c.Settings.PenMetres : _c.Settings.PenUnits;

    public static double Tidy(double thickness)
    {
        double clamped = Math.Clamp(thickness, LeastPen, MostPen), digit = Math.Pow(10, Math.Floor(Math.Log10(clamped)) - 2);
        return Math.Clamp(Math.Round(Math.Round(clamped / digit) * digit, 6), LeastPen, MostPen);
    }

    public double PenThickness
    {
        get => PenKept is { } kept ? Math.Clamp(kept, LeastPen, MostPen) : Tidy(FirstPenUnits / UnitsPerKept);
        set
        {
            if (Scaled) _c.Settings.PenMetres = Math.Clamp(value, LeastPen, MostPen);
            else _c.Settings.PenUnits = Math.Clamp(value, LeastPen, MostPen);
            _c.Settings.Save();
        }
    }

    public double PenShown
    {
        get => PenThickness * ShownPerKept;
        set => PenThickness = value / ShownPerKept;
    }

    public string PenSaid => SaidFor(PenThickness);

    public string SaidFor(double thickness) => (thickness * ShownPerKept).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " " + _c.S.View.Calibration.UnitName;

    public void PenOfPixels(double pixels) => PenThickness = Tidy(pixels * PerPixel / UnitsPerKept);

    public void Resize(bool larger)
    {
        PenThickness = Tidy(PenThickness * (larger ? PenGrow : 1 / PenGrow));
        _c.Say($"Line {PenSaid} thick");
    }

    double CircleRadius() => _c.S.View.Calibration.UnitsPerMeter is { } upm && upm > 0 ? CircleReach * upm : CircleReach;

    static List<Vec2> Circle(Vec2 at, double r) => Polyline.ShapePoints("ellipse", at - new Vec2(r, r), at + new Vec2(r, r));

    List<Vec2>? _stroke;
    Vec2? _shapeA, _shapeB;
    bool _fromCentre;
    Vec2 _across = new(1, 0);
    Vec2? _rubbedAt;

    List<Vec2>? _knots;
    string _knotsKind = "";
    bool _chain;
    const double ClosePixels = 10, SamePixels = 3, LeastBend = 0.05, ThinPixels = 2;

    public bool Stroking => _stroke != null;
    public int? StrokePoints => _stroke?.Count;
    public bool Shaping => _shapeA != null || _knots != null;
    public Vec2? ShapeEnd => _shapeB;
    public int Knots => _knots?.Count ?? 0;

    ToolOverlay Overlay => _overlay;

    internal const double AngleStep = 15;

    Vec2 KeptStraight(Vec2 from, Vec2 to) => _c.S.View.Calibration.Straightened(from, to, AngleStep);

    bool Boxed => ShapeKind is "rect" or "ellipse";

    Vec2 KeptEven(Vec2 from, Vec2 to) => Boxed ? Polyline.Squared(from, to, _across) : KeptStraight(from, to);

    Vec2 Corner(Vec2 pressed, Vec2 to) => _fromCentre && Boxed ? pressed - (to - pressed) : pressed;

    List<Vec2> Shaped(Vec2 pressed, Vec2 to) => Polyline.ShapePoints(ShapeKind, Corner(pressed, to), to, _across);

    public string Hint() => (_drawings.DrawsSight ? Capital(Sighting.Traced(_sighting.LineKind)) : "Drag to draw on the layer picked in the panel · a click leaves a dot")
        + $" · Shift keeps the line straight, by 15° · hold {_c.Settings.Keys.Label("measureHold")} to measure";

    static string Capital(string words) => words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];

    const string OnLayer = " · on the layer picked in the panel";

    public string ShapeHint() => ShapeKind switch
    {
        FillKind => "Click an area to flood it with the ink",
        "ellipse" => $"Drag the ellipse out · Shift: a true circle · Alt: from the centre · a click lays a circle of radius {RangeRings.Words(CircleReach, _c.S.View.Calibration)}" + OnLayer,
        "rect" => "Drag the rectangle out · Shift: a square · Alt: from the centre" + OnLayer,
        _ => "Drag it out, end to end · Shift: by 15°" + OnLayer,
    };

    public void PressDraw(Vec2 g)
    {
        _stroke = new() { g };
        _ruled = false;
    }
    public void PressShape(Vec2 g, bool shift = false)
    {
        if (ShapeKind == FillKind)
        {
            Fill(g);
            return;
        }
        if (Polyline.IsPath(ShapeKind))
        {
            PressPath(g, shift);
            return;
        }
        _shapeA = g;
        _shapeB = g;
        _across = ScreenAcross(_c.Rig.Cam);
    }

    public bool Chaining => _knots != null && _chain;

    void PressPath(Vec2 g, bool shift)
    {
        if (_knots != null && _knotsKind != ShapeKind) _knots = null;
        if (_knots != null && _chain)
        {
            if (ShapeKind == Polyline.Area && _knots.Count >= 3 && (g - _knots[0]).Length <= ClosePixels * PerPixel) { FinishPath(); return; }
            if ((g - _knots[^1]).Length > SamePixels * PerPixel) _knots.Add(g);
            if (!shift) FinishPath();
            return;
        }
        _knots = new() { g };
        _knotsKind = ShapeKind;
        _chain = shift;
    }

    void ReleasePath()
    {
        if (_knots == null || _chain) return;
        var traced = Polyline.Thin(_knots, ThinPixels * PerPixel);
        _knots = traced;
        if (_knotsKind == Polyline.Area && traced.Count > 3 && (traced[^1] - traced[0]).Length <= ClosePixels * PerPixel) traced.RemoveAt(traced.Count - 1);
        FinishPath();
    }

    public bool PathKey(InputEventKey k)
    {
        if (_knots == null || !k.Pressed || k.Keycode != Key.Backspace) return false;
        _knots.RemoveAt(_knots.Count - 1);
        if (_knots.Count == 0) Drop();
        return true;
    }

    public void FinishPath()
    {
        var knots = _knots;
        _knots = null;
        _chain = false;
        if (knots == null || Polyline.Length(knots) < LeastBend) return;
        bool area = _knotsKind == Polyline.Area;
        if (knots.Count < (area ? 3 : 2)) return;
        var body = Polyline.Smooth(knots, area);
        var head = _knotsKind == Polyline.CurvedArrow && !_drawings.DrawsSight ? Polyline.PathHead(body, PenWidth()) : null;
        _c.S.Do(head == null ? Laid(body, area) : new Batch { Items = new List<Command> { Laid(body), Laid(head) } });
    }

    Draw Laid(List<Vec2> pts, bool fill = false)
    {
        return new() { Layer = Layers.Umpire, Stroke = Inked(new Stroke { Points = pts, Color = StrokeHex(), Width = PenWidth(), Board = _drawings.DrawBoard(), Fill = fill }) };
    }

    List<Vec2>? PathInHand()
    {
        if (_knots == null || _c.Tool != Tool.Shape || _knotsKind != ShapeKind) return null;
        var pts = _knots.ToList();
        if (!_chain || _c.Ground(Pointer.In(_c.Scene.GetViewport())) is not { } at) return pts;
        if ((at - pts[^1]).Length > 1e-6) pts.Add(at);
        return pts;
    }

    public static Vec2 ScreenAcross(Camera3D cam)
    {
        var across = Coords.FromWorld(cam.GlobalPosition + cam.GlobalBasis.X) - Coords.FromWorld(cam.GlobalPosition);
        return across.Length > 1e-6 ? across : new Vec2(1, 0);
    }
    public void PressErase(Vec2 g) { _rubbedAt = null; RubAt(g); }

    public void MoveDraw(Vec2 g, bool straight = false)
    {
        if (_stroke == null) return;
        _ruled = straight;
        if (straight) _stroke = new() { _stroke[0], KeptStraight(_stroke[0], g) };
        else _stroke.Add(g);
    }

    public void MoveShape(Vec2 g, bool even = false, bool fromCentre = false)
    {
        if (_shapeA is { } from) (_shapeB, _fromCentre) = (even ? KeptEven(from, g) : g, fromCentre);
        else if (_knots != null && !_chain && (g - _knots[^1]).Length > SamePixels * PerPixel) _knots.Add(g);
    }

    public void ReleaseDraw()
    {
        if (_stroke is { Count: >= 1 } drawn)
        {
            double width = PenWidth();
            bool dot = Polyline.Length(drawn) < width / 2;
            var stroke = new Stroke { Points = dot ? Polyline.Dot(drawn[0], width) : Polyline.Simplify(drawn), Color = StrokeHex(), Width = dot ? width / 2 : width, Board = _drawings.DrawBoard() };
            if (!(dot && _drawings.DrawsSight)) _c.S.Do(new Draw { Layer = Layers.Umpire, Stroke = Inked(stroke) });
        }
        _stroke = null;
    }

    public void ReleaseShape()
    {
        ReleasePath();
        if (_shapeA is { } at && _shapeB is { } to && ShapeKind == "ellipse" && (to - at).Length <= SamePixels * Ui.Scale / Math.Max(0.01, _c.Rig.PixelsPerUnit()))
            _c.S.Do(Laid(Circle(at, CircleRadius())));
        else if (_shapeA is { } sa && _shapeB is { } sb && (sb - sa).Length > 0.05)
        {
            var body = Laid(Shaped(sa, sb));
            var head = _drawings.DrawsSight ? null : Polyline.ShapeHead(ShapeKind, sa, sb, PenWidth());
            _c.S.Do(head == null ? body : new Batch { Items = new List<Command> { body, Laid(head) } });
        }
        _shapeA = _shapeB = null;
    }

    public void Drop()
    {
        _stroke = null;
        _shapeA = _shapeB = null;
        _knots = null;
        _chain = false;
        _rubbedAt = null;
    }

    public void DrawInHand()
    {
        var mesh = Overlay.Mesh;
        if (_stroke != null && _stroke.Count >= 2)
            Ribbon.Draw(mesh, PenMaterial(), _stroke, PenWidth(), _c.SheetsTop + PreviewLift);
        if (_shapeA is { } pa && _shapeB is { } pb && (pb - pa).Length > 0.01)
        {
            Ribbon.Draw(mesh, PenMaterial(), Shaped(pa, pb), PenWidth(), _c.SheetsTop + PreviewLift);
            if (!_drawings.DrawsSight && Polyline.ShapeHead(ShapeKind, pa, pb, PenWidth()) is { } hd) Ribbon.Draw(mesh, PenMaterial(), hd, PenWidth(), _c.SheetsTop + PreviewLift);
        }
        if (PathInHand() is { Count: >= 2 } path)
        {
            bool area = _knotsKind == Polyline.Area;
            var body = Polyline.Smooth(path, area && path.Count >= 3);
            if (area && path.Count >= 3 && !_drawings.DrawsSight)
            {
                var wash = DrawingLayer.Ink(DrawingLayer.Washed(StrokeColor()));
                wash.NoDepthTest = true;
                Ribbon.Fill(mesh, wash, body, _c.SheetsTop + PreviewLift);
            }
            Ribbon.Draw(mesh, PenMaterial(), body, PenWidth(), _c.SheetsTop + PreviewLift);
            var ph = _knotsKind == Polyline.CurvedArrow && !_drawings.DrawsSight ? Polyline.PathHead(body, PenWidth()) : null;
            if (ph != null) Ribbon.Draw(mesh, PenMaterial(), ph, PenWidth(), _c.SheetsTop + PreviewLift);
        }
        if (Measuring) ReadInHand();
        DrawTip();
    }

    public bool Measuring;
    bool _ruled;
    const string InHandKey = Reading.Key + "-in-hand";
    const double TracedPixels = 1, LeastRead = 0.01;

    void ReadInHand()
    {
        if (_stroke is { Count: >= 2 } stroke)
        {
            if (_ruled) Reading.Straight(_c, InHandKey, stroke[0], stroke[^1], PreviewLift);
            else Reading.Along(_c, InHandKey, Polyline.Thin(stroke, TracedPixels * PerPixel), stroke[^1], PreviewLift);
        }
        else if (_shapeA is { } pressed && _shapeB is { } to && (to - pressed).Length > LeastRead)
        {
            var from = Corner(pressed, to);
            if (Boxed)
            {
                var box = Polyline.ShapePoints("rect", from, to, _across);
                Reading.Across(_c, InHandKey, new Vec2((from.X + to.X) / 2, (from.Z + to.Z) / 2), (box[1] - box[0]).Length, (box[2] - box[1]).Length, PreviewLift);
            }
            else Reading.Straight(_c, InHandKey, from, to, PreviewLift);
        }
        else if (PathInHand() is { Count: >= 2 } path)
            Reading.Along(_c, InHandKey, Polyline.Smooth(_chain ? path : Polyline.Thin(path, ThinPixels * PerPixel), _knotsKind == Polyline.Area && path.Count >= 3), path[^1], PreviewLift);
    }

    StandardMaterial3D PenMaterial() =>
        new() { AlbedoColor = StrokeColor(), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };

    void DrawTip()
    {
        if (_c.Tool is not (Tool.Draw or Tool.Shape or Tool.Erase) || _c.Tool == Tool.Shape && ShapeKind == FillKind) return;
        if (_c.Ground(Pointer.In(_c.Scene.GetViewport())) is not { } at) return;
        bool rub = _c.Tool == Tool.Erase;
        double r = RubRadius();
        var mat = new StandardMaterial3D
        {
            AlbedoColor = rub ? new Color(1, 1, 1, 0.85f) : new Color(StrokeColor(), 0.9f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        var ring = new List<Vec2>();
        for (int i = 0; i <= 36; i++)
        {
            double t = i * Math.Tau / 36;
            ring.Add(new Vec2(at.X + Math.Cos(t) * r, at.Z + Math.Sin(t) * r));
        }
        Overlay.RibbonPx(Overlay.Mesh, mat, ring, 0.06f, 2f);
    }

    Color StrokeColor() => _drawings.DrawsSight ? Coords.ParseColor(SightLine.InkOf(_sighting.LineKind), PenColor) : new(PenColor, PenOpacity);

    string StrokeHex() => "#" + StrokeColor().ToHtml(PenOpacity < 1);

    double PenWidth() => PenThickness * UnitsPerKept;

    public double RubRadius() => Math.Max(PenWidth() / 2, TipLeastPixels * PerPixel);

    public void RubAt(Vec2 p)
    {
        double r = RubRadius();
        if (_rubbedAt is { } was && (p - was).Length < r * 0.33) return;
        _rubbedAt = p;
        var drawings = _drawings;
        var view = _c.S.View;
        var cmds = new List<Command>();
        foreach (var (layer, strokes) in view.Drawings)
        {
            if (!_c.S.CanEdit(layer) || !_c.LayerShown(layer)) continue;
            foreach (var st in strokes.ToList())
            {
                if (!drawings.OnDrawBoard(st.Board) || !(Polyline.Near(st.Points, p, r) || st.Fill && Polyline.Inside(st.Points, p))) continue;
                cmds.Add(new EraseStroke { Layer = layer, StrokeId = st.Id });
                if (st.Text != null || st.Fill || st.Sight == Stroke.SightView) continue;
                foreach (var piece in Polyline.Cut(st.Points, p, r))
                {
                    var left = new Stroke { Points = piece, Color = st.Color, Width = st.Width, Board = st.Board, Round = st.Round, Sight = st.Sight, Blur = st.Blur };
                    cmds.Add(new Draw { Layer = layer, Stroke = left });
                }
            }
        }
        if (cmds.Count == 0)
        {
            var other = view.Drawings.Values.SelectMany(l => l)
                .FirstOrDefault(st => st.Board.Length > 0 && st.Board != drawings.DrawBoard() && drawings.BoardShown(st.Board) && Polyline.Near(st.Points, p, r));
            if (other != null)
                _c.Say($"That drawing is on {view.Boards.FirstOrDefault(b => b.Id == other.Board)?.Name ?? "another layer"} · pick that layer to rub it out.");
            return;
        }
        _c.S.Do(cmds.Count == 1 ? cmds[0] : new Batch { Items = cmds });
    }
}
