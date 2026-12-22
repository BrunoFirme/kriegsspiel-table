using System;
using System.Globalization;
using Godot;
using KTable.Client.Effects;
using KTable.Core.Model;

namespace KTable.App;

internal sealed class EffectTime
{
    const float Fastest = 16;

    readonly PieceStudio _s;
    string? _def;
    int _built = -1;
    float? _seek;

    public EffectTime(PieceStudio s) => _s = s;

    public bool Paused { get; private set; }
    public float Clock { get; private set; }

    EffectDef? Shown => !_s.Gone && _s.View == "table" && _s.Sel is { Effect: { Layered: true } e } ? e : null;

    public float Every => Shown is { } e ? (float)Math.Clamp(LayeredEffect.Every(e), 0.5, 120) : (float)LayeredEffect.DefaultEvery;

    public float Head => _seek is { } to && Clock > to ? to : Clock % Every;

    public bool Seeking => _seek != null;

    static void Pace(float rate) => EffectFx.SetRate(rate);

    public void Tick(double delta)
    {
        if (_s.T == null) return;
        var e = Shown;
        string? id = e == null ? null : _s.Sel!.Id;
        if (id != _def)
        {
            string? was = _def;
            (_def, Paused, _seek, Clock) = (id, false, null, 0);
            EffectFx.Previewed = id;
            if (was != null) _s.T.RebuildPiecesOf(was);
            if (id != null) _s.T.RebuildPiecesOf(id);
        }
        if (e == null)
        {
            Pace(1);
            return;
        }
        if (EffectFx.PreviewBuilt != _built) (_built, Clock) = (EffectFx.PreviewBuilt, 0);
        float speed = (float)Math.Clamp(e.Speed, 0.1, 5), step = Mathf.Max((float)delta * speed, 0.0001f), rate = Paused ? 0 : 1;
        if (_seek is { } to)
        {
            rate = Mathf.Clamp((to - Clock) / step, 0, Fastest);
            if (Clock >= to - 0.0005f) (_seek, Paused, rate) = (null, true, 0);
        }
        Pace(rate);
        Clock += step * rate;
    }

    public void Toggle()
    {
        _seek = null;
        Paused = !Paused;
    }

    public void Seek(float seconds)
    {
        if (_def == null) return;
        (_seek, Paused) = (Mathf.Clamp(seconds, 0, Every), false);
        _s.T.RebuildPiecesOf(_def);
    }

    public void Leave()
    {
        EffectFx.Previewed = null;
        (_def, Paused, _seek) = (null, false, null);
        Pace(1);
    }
}

internal sealed partial class EffectHold : Control
{
    public bool Playing = true;

    public override void _Draw()
    {
        float u = Mathf.Min(Size.X, Size.Y) / 20f;
        var at = (Size - Vector2.One * 20 * u) / 2;
        Vector2 P(float x, float y) => at + new Vector2(x, y) * u;
        if (!Playing)
        {
            DrawColoredPolygon(new[] { P(6, 4), P(16, 10), P(6, 16) }, Ui.Ink);
            return;
        }
        DrawRect(new Rect2(P(5, 4), new Vector2(4, 12) * u), Ui.Ink);
        DrawRect(new Rect2(P(11, 4), new Vector2(4, 12) * u), Ui.Ink);
    }
}

internal sealed partial class EffectRuler : Control
{
    const int Marks = 4, MarkTall = 4, Letters = 10;

    public EffectTime? Time;
    public float Every = 5;
    float? _wanted;

    public override void _Ready()
    {
        MouseFilter = Time == null ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.Hsize;
        TooltipText = Time == null ? "" : "Click or drag to stop the effect at a moment of its round";
        SetProcess(Time != null);
    }

    public override void _Process(double delta) => QueueRedraw();

    float At(float x) => Mathf.Clamp(x / Mathf.Max(Size.X, 1), 0, 1) * Every;

    public override void _GuiInput(InputEvent e)
    {
        if (Time == null) return;
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } press)
        {
            if (press.Pressed) _wanted = At(press.Position.X);
            else if (_wanted is { } to)
            {
                _wanted = null;
                Time.Seek(to);
            }
            AcceptEvent();
        }
        else if (e is InputEventMouseMotion move && _wanted != null)
        {
            _wanted = At(move.Position.X);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        float w = Size.X, foot = Size.Y - 1;
        DrawLine(new Vector2(0, foot), new Vector2(w, foot), Ui.Line);
        for (int i = 0; i <= Marks; i++) DrawLine(new Vector2(w * i / Marks, foot - Ui.Px(MarkTall)), new Vector2(w * i / Marks, foot), Ui.Faint);
        var font = Ui.Sans();
        int size = Ui.Px(Letters);
        string end = Every.ToString("0.#", CultureInfo.InvariantCulture) + " s";
        float y = foot - Ui.Px(MarkTall) - 2;
        DrawString(font, new Vector2(0, y), "0", HorizontalAlignment.Left, -1, size, Ui.Faint);
        DrawString(font, new Vector2(w - font.GetStringSize(end, HorizontalAlignment.Left, -1, size).X, y), end, HorizontalAlignment.Left, -1, size, Ui.Faint);
        if (Time == null) return;
        float head = Mathf.Clamp((_wanted ?? Time.Head) / Mathf.Max(Every, 0.01f), 0, 1) * w;
        DrawRect(new Rect2(head - 1, 0, 2, Size.Y), Ui.Accent);
    }
}
