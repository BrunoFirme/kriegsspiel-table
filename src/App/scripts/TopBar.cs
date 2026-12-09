using System;
using System.Linq;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

sealed class TopBar : HudPart
{
    public PanelContainer Panel = null!;
    public MenuButton? MenuButton;
    public Label Role = null!, Title = null!;
    public Button RunBtn = null!;
    public Button ClockBtn = null!, NextTurnBtn = null!, BackNow = null!, PrevTurn = null!, NextRev = null!;
    public Button? ScenarioBtn;
    public Button? ScaleChip;
    public Label? Said;
    public Control SaidGap = null!;
    ulong _saidAt;
    public PanelContainer SaveWarn = null!;
    Label _saveWhy = null!;
    const int SaveWarnSize = 15, SaveWhySize = 13, SaveWarnPadding = 12, KnockRight = 12;
    public VBoxContainer? Knocks;
    public PeopleList? People;
    ulong _turnEndedAt;

    readonly IHudShell Shell;
    readonly ToolStrip _strip;
    public TopBar(HudContext ctx, IHudShell shell, ToolStrip strip) : base(ctx) { Shell = shell; _strip = strip; }

    public void Build(Control root)
    {
        Panel = new PanelContainer();
        var topStyle = Ui.TopBar();
        topStyle.ContentMarginLeft = Ui.Px(Hud.Gap + 3);
        Panel.AddThemeStyleboxOverride("panel", topStyle);
        Panel.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        root.AddChild(Panel);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Group));
        Panel.AddChild(row);
        row.AddChild(MenuButton = new MainMenu(Ctx, Shell, _strip).Build());
        SaidGap = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Shell.Hook<Action>(h => T.MenuRequested += h, h => T.MenuRequested -= h, () => { if (GodotObject.IsInstanceValid(MenuButton)) MenuButton!.ShowPopup(); });
        row.AddChild(new VSeparator());
        Role = new Label { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MaxLinesVisible = 1 };
        Role.AddThemeFontSizeOverride("font_size", Ui.Px(12));
        row.AddChild(Role);
        Title =
            new Label { Modulate = Ui.Muted, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                CustomMinimumSize = Ui.Px(236, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, MouseFilter = Control.MouseFilterEnum.Ignore, MaxLinesVisible = 1 };
        if (S.IsUmpire) row.AddChild(BuildScenarioButton());
        else row.AddChild(Title);
        if (S.IsUmpire) row.AddChild(BuildScaleChip());
        row.AddChild(new VSeparator());
        BuildClockAndTurns(row);
        BuildRightEnd(row);
        Panel.Resized += Shell.Relayout;
        Knocks = AgentFence.Mark(new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore });
        Knocks.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Row));
        Knocks.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        Knocks.OffsetLeft = Ui.Px(360);
        Knocks.OffsetRight = -Ui.Px(KnockRight);
        Knocks.OffsetTop = Ui.Px(40);
        Knocks.OffsetBottom = Ui.Px(40);
        root.AddChild(Knocks);
    }

    PanelContainer BuildSaveWarn()
    {
        SaveWarn = new PanelContainer
        {
            Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Stop,
        };
        SaveWarn.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Alarm, 3, SaveWarnPadding, 2));
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Group));
        var head = new Label { Text = "NOT SAVED", MaxLinesVisible = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddThemeFontOverride("font", Ui.SansStrong());
        head.AddThemeFontSizeOverride("font_size", Ui.Px(SaveWarnSize));
        head.AddThemeColorOverride("font_color", Colors.White);
        row.AddChild(head);
        _saveWhy = new Label
        {
            MaxLinesVisible = 1, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _saveWhy.AddThemeFontSizeOverride("font_size", Ui.Px(SaveWhySize));
        _saveWhy.AddThemeColorOverride("font_color", Colors.White);
        row.AddChild(_saveWhy);
        SaveWarn.AddChild(row);
        return SaveWarn;
    }

    public void ShowSaveProblem(string? problem)
    {
        SaveWarn.Visible = problem != null;
        SaveWarn.TooltipText = problem ?? "";
        _saveWhy.Text = problem ?? "";
        SaidGap.Visible = problem == null;
        SyncTopLine();
    }

    Button BuildScenarioButton()
    {
        ScenarioBtn =
            new Button { FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                TooltipText = "Scenario properties: joining, clock, script, briefing, distances, north, grid, ground, light, backdrop, wind" };
        ScenarioBtn.AddThemeStyleboxOverride("normal", Ui.Pill(0.07f));
        ScenarioBtn.AddThemeStyleboxOverride("hover", Ui.Pill(0.14f));
        ScenarioBtn.AddThemeStyleboxOverride("pressed", Ui.Pill(0.2f));
        ScenarioBtn.AddThemeStyleboxOverride("disabled", Ui.Pill(0.04f));
        var inner = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        inner.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Row));
        inner.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        inner.OffsetLeft = Ui.Px(8);
        inner.OffsetRight = -Ui.Px(10);
        var mark = new Control { CustomMinimumSize = Ui.Px(18, 18), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        mark.AddChild(new ToolIcon { Kind = "sliders", Color = Ui.Muted });
        inner.AddChild(mark);
        inner.AddChild(Title);
        ScenarioBtn.AddChild(inner);
        ScenarioBtn.Pressed += () => ScenarioDialog.Open(Ctx);
        return ScenarioBtn;
    }

    public const string NoScale = "No scale";

    Button BuildScaleChip()
    {
        ScaleChip = new Button
        {
            Text = NoScale, Visible = false, FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            CustomMinimumSize = Ui.Px(0, 26),
        };
        ScaleChip.AddThemeStyleboxOverride("normal", Ui.Pill(0.07f));
        ScaleChip.AddThemeStyleboxOverride("hover", Ui.Pill(0.14f));
        ScaleChip.AddThemeStyleboxOverride("pressed", Ui.Pill(0.2f));
        ScaleChip.AddThemeFontSizeOverride("font_size", Ui.Px(13));
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" }) ScaleChip.AddThemeColorOverride(state, Ui.AccentInk);
        ScaleChip.Pressed += () => T.SetTool(Tool.Calibrate);
        return ScaleChip;
    }

    void BuildClockAndTurns(HBoxContainer row)
    {
        ClockBtn = Ui.Bare(new Button { FocusMode = Control.FocusModeEnum.None, TooltipText = S.IsUmpire ? "Set the turn, the time and how long a turn lasts" : "Game clock" });
        if (!S.IsUmpire)
            foreach (var state in new[] { "hover", "pressed", "hover_pressed" }) ClockBtn.AddThemeStyleboxOverride(state, ClockBtn.GetThemeStylebox("normal"));
        ClockBtn.Pressed += () => { if (S.IsUmpire) Shell.TogglePanel(ClockPanel.Key); };
        row.AddChild(ClockBtn);
        RunBtn = new Button { Flat = true, FocusMode = Control.FocusModeEnum.None, Visible = false };
        RunBtn.Pressed += () => S.Do(new RunClock { Rate = S.View.Clock.AsOf(ClockPlace).Runs ? 0 : 1, Place = ClockPlace });
        row.AddChild(RunBtn);
        NextTurnBtn = Ui.Primary("Next turn ▸", NextTurn, "Advance the game clock one turn; the table as this turn ended is kept in the turn history");
        row.AddChild(NextTurnBtn);
        PrevTurn = Btn("◂ Turn", () => { if (S.ReviewInfo is { IsTurn: true } ri && ri.Index > 0) N.RequestTurn(ri.Index - 1); }, "The turn before this one");
        NextRev = Btn("Turn ▸", () => { if (S.ReviewInfo is { IsTurn: true } ri) { if (ri.Index + 1 < S.Turns.Count) N.RequestTurn(ri.Index + 1); else S.Review(null, null); } }, "The next turn (after the last one: back to now)");
        BackNow = Btn("Back to now", () => S.Review(null, null), "Return to the live table");
        PrevTurn.Visible = NextRev.Visible = BackNow.Visible = false;
        row.AddChild(PrevTurn);
        row.AddChild(NextRev);
        row.AddChild(BackNow);
        if (S.IsUmpire)
        {
            var history = new Button { Text = "History", Flat = true, FocusMode = Control.FocusModeEnum.None, TooltipText = "The turns so far: look at how any of them ended" };
            history.AddThemeFontSizeOverride("font_size", Ui.Px(12));
            history.AddThemeColorOverride("font_color", Ui.Muted);
            history.Pressed += () => ShowHistory(history);
            row.AddChild(history);
        }
    }

    void ShowHistory(Control at)
    {
        var pm = new PopupMenu();
        if (S.Turns.Count == 0) { pm.AddItem("No turn has ended yet", 0); pm.SetItemDisabled(0, true); }
        foreach (var ti in S.Turns.AsEnumerable().Reverse())
        {
            pm.AddRadioCheckItem($"Turn {ti.Turn}{(ti.Name is { } named ? " · " + named : "")} · {UmpiresPage.ShortClockText(S.View.Clock.Cal, ti.GameTime)} · {ti.Pieces} pcs · ended {UmpiresPage.LocalTime(ti.EndedAt)}", 100 + ti.Index);
            pm.SetItemChecked(pm.ItemCount - 1, S.Reviewing && S.ReviewInfo?.Index == ti.Index);
        }
        if (S.Reviewing)
        {
            pm.AddSeparator();
            pm.AddItem("Back to now", 1);
            if (S.IsHost && N.Saves.SaveInPlay != null && S.ReviewInfo is { IsTurn: true } rv) pm.AddItem($"Load the end of turn {rv.Turn}…", 2);
        }
        if (S.IsHost && N.Saves.SaveInPlay != null)
        {
            pm.AddSeparator();
            pm.AddItem("Saves…", 3);
            MainMenu.KeyColumn(pm, 3, Cfg.Keys.Of("saves"));
        }
        pm.IdPressed += id =>
        {
            if (id == 1) S.Review(null, null);
            else if (id == 2 && S.ReviewInfo is { IsTurn: true } rv) SavesWindow.LoadTurn(Ctx, rv);
            else if (id == 3) SavesWindow.Open(Ctx);
            else if (id >= 100)
            {
                int idx = (int)id - 100;
                if (S.Reviewing && S.ReviewInfo?.Index == idx) S.Review(null, null);
                else N.RequestTurn(idx);
            }
        };
        HudNode.AddChild(pm);
        pm.PopupHide += () => pm.QueueFree();
        var r = at.GetGlobalRect();
        pm.Popup(new Rect2I((int)r.Position.X, (int)(r.Position.Y + r.Size.Y + Ui.Px(2)), 0, 0));
    }

    void BuildRightEnd(HBoxContainer row)
    {
        Said = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MaxLinesVisible = 1,
            HorizontalAlignment = HorizontalAlignment.Left, Modulate = Ui.Muted, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        Said.AddThemeFontSizeOverride("font_size", Ui.Px(12));
        row.AddChild(Said);
        row.AddChild(SaidGap);
        row.AddChild(BuildSaveWarn());
        row.AddChild(_frameRate = new FrameRate { Visible = Cfg.ShowFrameRate });
        People = new PeopleList(Ctx);
        if (AgentEndpoint.Current is { } agent) row.AddChild(AgentPill.Make(agent, () => { DialogPages.LastPage[SettingsPages.Id] = "AI agent"; Shell.ShowSettings(); }));
        row.AddChild(People.Pill());
    }

    public void SetStatus(string text) => People?.SetStatus(text);

    public void Update()
    {
        ShowClock();
        NextTurnBtn.Visible = S.IsUmpire && !S.Reviewing;
        BackNow.Visible = S.Reviewing;
        PrevTurn.Visible = NextRev.Visible = S.ReviewInfo is { IsTurn: true };
        PrevTurn.Disabled = !(S.ReviewInfo?.Index > 0);
        Title.Text = Fmt.OneLine(S.ReviewInfo is { SaveName: { } saveName } ? $"{saveName.ToUpperInvariant()}  ·  read-only"
            : S.Reviewing ? $"TURN {S.ReviewInfo?.Turn} AS IT ENDED  ·  read-only" : S.View.Name);
        Title.CustomMinimumSize = new Vector2(Mathf.Min(Ui.Px(236), Title.GetThemeFont("font").GetStringSize(Title.Text, HorizontalAlignment.Left, -1, Title.GetThemeFontSize("font_size")).X + Ui.Px(6)), 0);
        Title.Modulate = S.Reviewing ? Ui.AccentInk : Colors.White;
        if (ScenarioBtn != null)
        {
            ScenarioBtn.CustomMinimumSize = new Vector2(Title.CustomMinimumSize.X + Ui.Px(42), Ui.Px(26));
            ScenarioBtn.Disabled = S.Reviewing;
        }
        if (ScaleChip != null)
        {
            ScaleChip.Visible = !S.Reviewing && ScenarioDialog.Unscaled(S.View);
            ScaleChip.TooltipText = ScenarioDialog.ScaleTip(S.View);
        }
        UpdatePointerInfo();
        UpdateDoor();
        SyncRole();
    }

    public void SyncRole()
    {
        Role.Text = S.Peers.Count > 1 ? $"{Fmt.RoleCaps(S.Me.Role)}  {S.Me.Name}" : S.Me.Name;
        Role.AddThemeColorOverride("font_color", S.IsUmpire ? Ui.Muted : new Color(0.7f, 0.8f, 0.95f));
    }

    public void UpdateDoor() { }

    public void UpdatePointerInfo() => People?.Sync();

    public void UpdateKnocks()
    {
        if (Knocks == null) return;
        foreach (var c in Knocks.GetChildren()) c.QueueFree();
        Knocks.OffsetTop = Panel.Size.Y + Ui.Px(8);
        Knocks.OffsetBottom = Knocks.OffsetTop;
        bool compassInCorner = Cfg.CompassShown && Cfg.CompassPos is not { Length: 2 };
        Knocks.OffsetRight = -Ui.Px(KnockRight + (compassInCorner ? NorthCompass.Side + Ui.Gap.Group : 0));
        if (!S.IsLead) return;
        foreach (var w in S.Waiting)
        {
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
            card.AddThemeStyleboxOverride("panel", Ui.TopBar());
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", Ui.Px(Ui.Gap.Row));
            row.AddChild(new Label { Text = $"{w.Name} wants to join", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
            foreach (var b in PeopleList.AdmitButtons(S, N, w)) row.AddChild(b);
            card.AddChild(row);
            Knocks.AddChild(card);
        }
    }

    FrameRate? _frameRate;

    public void SyncFrameRate()
    {
        if (_frameRate != null) _frameRate.Visible = Cfg.ShowFrameRate;
    }

    public void SyncTopLine()
    {
        if (MenuButton == null || Said == null) return;
        MenuButton.CustomMinimumSize = Ui.Px(Cfg.StripSize + 4, 0);
        Said.Visible = Cfg.TopLine && !SaveWarn.Visible;
        if (!Cfg.TopLine) Said.Text = "";
        float p = Mathf.Clamp(Cfg.TopLineWidth, 0.25f, 1f);
        Said.SizeFlagsStretchRatio = p;
        SaidGap.SizeFlagsStretchRatio = Mathf.Max(0.0001f, 1f - p);
    }

    public void SayLine(string text)
    {
        if (!Cfg.TopLine || SaveWarn.Visible)
        {
            if (text.Length > 0) Log($"[color=#8a8f98]{Fmt.Bb(text)}[/color]");
            return;
        }
        Said!.Text = Fmt.OneLine(text);
        _saidAt = Time.GetTicksMsec();
    }

    public string? ClockPlace, ClockPlaceName;

    public void ShowClock()
    {
        var clock = S.View.Clock.AsOf(ClockPlace);
        string next = clock.NextDue() is { } timer ? $"  ·  {timer.Name} {ClockWords.Due(clock.Cal, clock.Now, timer.Due)}" : "";
        ClockBtn.Text = Fmt.Clock(clock, ClockPlace != null ? ClockPlaceName : null) + next;
        RunBtn.Visible = S.IsUmpire && !S.Reviewing && (clock.Runs || S.IsLead);
        RunBtn.Text = clock.Runs ? "❚❚" : "▶";
        RunBtn.TooltipText = clock.Runs ? "Pause the clock" : "Let the clock run";
    }

    public void Tick()
    {
        if (Said is { Text.Length: > 0 } && Time.GetTicksMsec() - _saidAt > 12000) Said.Text = "";
    }

    void NextTurn()
    {
        var now = Time.GetTicksMsec();
        if (_turnEndedAt != 0 && now - _turnEndedAt < 1000) return;
        _turnEndedAt = now;
        S.Do(new AdvanceClock());
    }
}
