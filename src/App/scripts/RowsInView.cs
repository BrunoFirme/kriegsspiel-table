using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KTable.App;

sealed partial class RowsInView : Control, IRescaled
{
    const int Spare = 4;

    readonly int _count;
    readonly int _gap;
    readonly Func<int, Control> _make;
    readonly Dictionary<int, Control> _rows = new();
    ScrollContainer? _scroll;
    (int First, int Last) _shown = (0, -1);
    float _high, _pitch;
    bool _kept;

    public RowsInView(int count, int gap, Func<int, Control> make)
    {
        (_count, _gap, _make) = (count, gap, make);
        MouseFilter = MouseFilterEnum.Pass;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    public int Built => _rows.Count;

    public override void _Ready()
    {
        for (var up = GetParent(); up != null && _scroll == null; up = up.GetParent()) _scroll = up as ScrollContainer;
        Measure();
    }

    public override void _Process(double delta) => Fill();

    public void Rescaled()
    {
        foreach (int place in _rows.Keys.ToList()) Drop(place);
        Measure();
    }

    void Measure()
    {
        if (_count == 0) return;
        var first = Row(0);
        _high = first.GetCombinedMinimumSize().Y;
        _pitch = _high + Ui.Px(_gap);
        CustomMinimumSize = CustomMinimumSize with { Y = _pitch * _count - Ui.Px(_gap) };
        Lay(first, 0);
        _shown = (0, -1);
        _kept = true;
        Fill();
    }

    (int First, int Last) InView()
    {
        if (!IsVisibleInTree()) return (0, -1);
        if (_scroll == null) return (0, _count - 1);
        float top = _scroll.GlobalPosition.Y - GlobalPosition.Y;
        int first = (int)MathF.Floor(top / _pitch) - Spare, last = (int)MathF.Floor((top + _scroll.Size.Y) / _pitch) + Spare;
        return last < 0 || first >= _count ? (0, -1) : (Math.Max(first, 0), Math.Min(last, _count - 1));
    }

    void Fill()
    {
        if (_count == 0 || _pitch <= 0) return;
        var want = InView();
        if (want == _shown && !_kept) return;
        bool dragging = GetViewport()?.GuiIsDragging() == true;
        _shown = want;
        _kept = false;
        foreach (int place in _rows.Keys.Where(at => at < want.First || at > want.Last).ToList())
        {
            if (dragging) _kept = true;
            else Drop(place);
        }
        for (int place = want.First; place <= want.Last; place++)
            if (!_rows.ContainsKey(place)) Lay(Row(place), place);
    }

    Control Row(int place)
    {
        if (_rows.TryGetValue(place, out var built)) return built;
        var row = _make(place);
        int before = _rows.Keys.Count(at => at < place);
        _rows[place] = row;
        AddChild(row);
        MoveChild(row, before);
        return row;
    }

    void Lay(Control row, int place)
    {
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        row.OffsetTop = place * _pitch;
        row.OffsetBottom = place * _pitch + _high;
    }

    void Drop(int place)
    {
        if (!_rows.Remove(place, out var row)) return;
        RemoveChild(row);
        row.QueueFree();
    }
}
