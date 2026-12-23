using System;
using System.Linq;
using Godot;

namespace KTable.App;

public partial class FloatPanel : PanelContainer
{
    public string Key = "";
    public Action<string, Vector2>? Moved;
    public Action? Closed;
    public VBoxContainer Body;
    public bool Resizable;
    public Func<FloatPanel, Vector2, Vector2>? Snap;
    public Action<FloatPanel>? Grabbed;

    readonly VBoxContainer _frame = new();
    readonly ScrollContainer _scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
    Label _title;
    HBoxContainer _bar;
    bool _dragging;
    bool _resizing;
    Vector2 _loose;
    bool _trimmed;
    float? _pushedUpFrom;

    public FloatPanel(string title)
    {
        _frame.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Row));
        AddChild(_frame);
        _bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop, TooltipText = "Drag to move this panel" };
        _bar.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Tight));
        _frame.AddChild(_bar);
        _title = new Label { Text = Spaced(title), SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        Ui.HeadStyle(_title);
        _bar.AddChild(_title);
        var close = new Button { Text = "✕", Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = Ui.Px(20, 18), TooltipText = "Close" };
        close.AddThemeFontSizeOverride("font_size", Ui.Px(11));
        close.AddThemeColorOverride("font_color", Ui.Muted);
        close.Pressed += () => Closed?.Invoke();
        _bar.AddChild(close);
        _frame.AddChild(new HSeparator());
        Body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        Body.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Row));
        Body.MinimumSizeChanged += MakeRoom;
        _scroll.AddThemeConstantOverride("scrollbar_h_separation", Ui.Px(Ui.Gap.Tight));
        _scroll.AddChild(Body);
        _frame.AddChild(_scroll);
        _bar.GuiInput += BarInput;
        GuiInput += PanelInput;
        ItemRectChanged += PlaceCrown;
        VisibilityChanged += () => { if (!Visible) _pushedUpFrom = null; };
    }

    Control? _crown;

    public void Crown(Control strip)
    {
        _crown = strip;
        strip.TopLevel = true;
        AddChild(strip);
        strip.ItemRectChanged += PlaceCrown;
        strip.VisibilityChanged += () => Callable.From(() => { if (IsInstanceValid(this)) Within(Ceiling, KeepClear); }).CallDeferred();
    }

    float Headroom => _crown is { Visible: true } c ? c.Size.Y : 0;

    const float Edge = 8;
    float _roomWas;

    float Room => GetViewportRect().Size.Y - Ceiling - Headroom - Ui.Px(Edge);

    void MakeRoom()
    {
        if (!IsInsideTree()) return;
        float whole = Body.GetCombinedMinimumSize().Y, around = ContentFloor().Y - _scroll.GetCombinedMinimumSize().Y;
        float shown = Mathf.Clamp(Room - around, 0, whole);
        if (!Mathf.IsEqualApprox(_scroll.CustomMinimumSize.Y, shown)) _scroll.CustomMinimumSize = Vector2.Down * shown;
        foreach (var slider in Body.FindChildren("*", nameof(HSlider), true, false).OfType<HSlider>()) slider.Scrollable = shown >= whole;
    }

    public void Within(float ceiling, Rect2 keepClear)
    {
        (Ceiling, KeepClear) = (ceiling, keepClear);
        if (!Visible) return;
        Clamp();
        if (!Mathf.IsEqualApprox(_roomWas, Room)) Fit();
        _roomWas = Room;
    }

    void PlaceCrown()
    {
        if (_crown is not { } c || !IsInstanceValid(c)) return;
        var at = GlobalPosition - new Vector2(0, c.Size.Y);
        if ((c.GlobalPosition - at).LengthSquared() > 0.01f) c.GlobalPosition = at;
    }

    public void SetTitle(string t) => _title.Text = Spaced(t);

    public void AddToBar(Control c) { _bar.AddChild(c); _bar.MoveChild(c, _bar.GetChildCount() - 2); }

    static string Spaced(string t) => Ui.Spaced(t);

    public void Fit()
    {
        MakeRoom();
        if (CustomMinimumSize != Vector2.Zero && (Resizable || !_trimmed))
        {
            Callable.From(() => { if (IsInstanceValid(this)) { Trim(); Clamp(); } }).CallDeferred();
            return;
        }
        _trimmed = false;
        CustomMinimumSize = Vector2.Zero;
        ResetSize();
        Callable.From(() =>
        {
            if (IsInstanceValid(this))
            {
                ResetSize();
                if (_pushedUpFrom is { } y) Position = new Vector2(Position.X, y);
                Trim();
                Clamp();
            }
        }).CallDeferred();
    }

    void Trim()
    {
        var vp = GetViewportRect().Size;
        float edge = Ui.Px(Edge), room = Room;
        if (Size.Y <= room && Size.X <= vp.X - edge) return;
        CustomMinimumSize = new Vector2(Math.Min(Size.X, vp.X - edge), Math.Min(Size.Y, room));
        Size = CustomMinimumSize;
        _trimmed = true;
    }

    public float Ceiling;
    public Rect2 KeepClear;
    const float PushSlack = 0.5f;

    public void Clamp()
    {
        var vp = GetViewportRect().Size;
        var s = Size;
        float top = Ceiling + Headroom, wanted = Position.Y;
        Position = new Vector2(
            Mathf.Clamp(Position.X, 0, Math.Max(0, vp.X - Math.Min(s.X, vp.X))),
            Mathf.Clamp(Position.Y, top, Math.Max(top, vp.Y - Math.Min(s.Y, vp.Y))));
        if (!_dragging && Position.Y < wanted - PushSlack) _pushedUpFrom ??= wanted;
        if (KeepClear.HasArea() && new Rect2(Position, s).Intersects(KeepClear)) Position = new Vector2(Position.X, Math.Max(top, KeepClear.Position.Y - s.Y));
    }

    public override void _Input(InputEvent e)
    {
        if (!_dragging && !_resizing) return;
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
        {
            _dragging = _resizing = false;
            _pushedUpFrom = null;
            Moved?.Invoke(Key, Position);
        }
        else if (e is InputEventMouseMotion && !Input.IsMouseButtonPressed(MouseButton.Left))
        {
            _dragging = _resizing = false;
            _pushedUpFrom = null;
            Moved?.Invoke(Key, Position);
        }
    }

    void BarInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                _dragging = mb.Pressed;
                if (mb.Pressed)
                {
                    _loose = Position;
                    Grabbed?.Invoke(this);
                }
                AcceptEvent();
                break;
            case InputEventMouseMotion mm when _dragging:
                _loose += mm.Relative;
                Position = Snap?.Invoke(this, _loose) ?? _loose;
                Clamp();
                AcceptEvent();
                break;
        }
    }

    Vector2 ContentFloor()
    {
        return _frame.GetCombinedMinimumSize() + (GetThemeStylebox("panel")?.GetMinimumSize() ?? Vector2.Zero);
    }

    void PanelInput(InputEvent e)
    {
        if (!Resizable) return;
        float grip = Ui.Px(14);
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                bool corner = mb.Position.X > Size.X - grip && mb.Position.Y > Size.Y - grip;
                _resizing = mb.Pressed && corner;
                if (_resizing || !mb.Pressed) AcceptEvent();
                if (!mb.Pressed) Moved?.Invoke(Key, Position);
                break;
            case InputEventMouseMotion mm when _resizing:
                var floor = ContentFloor();
                var from = CustomMinimumSize == Vector2.Zero ? Size : CustomMinimumSize;
                CustomMinimumSize = new Vector2(
                    Mathf.Clamp(from.X + mm.Relative.X, Math.Max(Ui.Px(80), floor.X), GetViewportRect().Size.X - Position.X),
                    Mathf.Clamp(from.Y + mm.Relative.Y, Math.Max(Ui.Px(56), floor.Y), GetViewportRect().Size.Y - Position.Y));
                Size = CustomMinimumSize;
                AcceptEvent();
                break;
        }
    }

    public override void _Draw()
    {
        if (!Resizable) return;
        var c = new Color(1, 1, 1, 0.25f);
        for (int i = 1; i <= 3; i++)
            DrawLine(new Vector2(Size.X - Ui.Pxf(i * 4 + 1), Size.Y - Ui.Pxf(2)), new Vector2(Size.X - Ui.Pxf(2), Size.Y - Ui.Pxf(i * 4 + 1)), c, Ui.Pxf(1.2f), true);
    }
}
