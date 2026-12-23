using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

sealed partial class ScenarioDialog
{
    void AddSurroundings(Lighting now)
    {
        var backdrop = new BackdropPick(now.Backdrop, own: true, editable: S.IsUmpire);
        var pick = backdrop.Pick;
        var colour = backdrop.Colour;
        colour.ColorChanged += _ => PreviewLook(l => l.Backdrop = backdrop.Hex);
        Ui.WhenPicked(colour, c => SendLook(l => l.Backdrop = "#" + c.ToHtml(false)));
        var choose = Btn("Choose a picture…", () => ChooseBackdrop(() => pick.Selected = backdrop.Shown(S.View.Lighting.Backdrop)),
            "A panorama twice as wide as it is tall wraps all the way round; any picture or web link will do");
        choose.Visible = backdrop.IsOwn(pick.Selected);
        pick.ItemSelected += i =>
        {
            choose.Visible = backdrop.IsOwn(i);
            if (backdrop.IsOwn(i)) { ChooseBackdrop(() => pick.Selected = backdrop.Shown(S.View.Lighting.Backdrop)); return; }
            if (BackdropPick.Chosen(i) is not { } chosen) { SendLook(l => l.Backdrop = backdrop.Hex); return; }
            var look = Backdrops.Chosen(Changed(_ => { }), chosen);
            S.Do(new SetLighting { Lighting = look });
            RefreshLook(look);
        };
        var form = Ui.Form(Ui.DialogLabels);
        form.AddChild(new Label { Text = "Backdrop" });
        form.AddChild(backdrop.Row(choose));
        var table = LightRow(form, "Surface", 0, Lighting.SeeThrough, 0.05, now.TableShade, ShadeWord);
        table.TooltipText = SurfaceTip;
        table.Editable = S.IsUmpire;
        Ui.AlignForm(form);
        _box.AddChild(Header("Around the table"));
        _box.AddChild(form);
        bool dragging = false;
        table.DragStarted += () => dragging = true;
        table.ValueChanged += v => { PreviewLook(l => l.TableShade = v); if (!dragging) SendLook(l => l.TableShade = v); };
        table.DragEnded += _ => { dragging = false; SendLook(l => l.TableShade = table.Value); };
    }

    void AddGround()
    {
        var now = S.View.Lighting;
        var style = new OptionButton { CustomMinimumSize = Ui.Px(220, 0), Disabled = !S.IsUmpire, TooltipText = "How ground painted with the Terrain tool is drawn: its colours, outlines and marks" };
        foreach (var (_, name) in MapStyles.All) style.AddItem(name);
        style.Selected = MapStyles.All.ToList().FindIndex(m => m.Id == MapStyles.Of(now.MapStyle));
        style.ItemSelected += i => SendLook(l => l.MapStyle = MapStyles.All[(int)i].Id);
        var mapForm = Ui.Form(Ui.DialogLabels);
        mapForm.AddChild(new Label { Text = "Style" });
        mapForm.AddChild(style);
        bool scaled = S.View.Calibration.UnitsPerMeter is > 0;
        var snow = LightRow(mapForm, "Snow line", 0, SnowLineMost, SnowLineStep, now.SnowLine, v => v <= 0 ? "none" : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0} m", v));
        snow.TooltipText = scaled ? "Above this height every ground takes snow: bare trees, ice on water" : GroundKinds.NeedsScale;
        snow.Editable = S.IsUmpire && scaled;
        bool snowing = false;
        snow.DragStarted += () => snowing = true;
        snow.ValueChanged += v => { PreviewLook(l => l.SnowLine = v); if (!snowing) SendLook(l => l.SnowLine = v); };
        snow.DragEnded += _ => { snowing = false; SendLook(l => l.SnowLine = snow.Value); };
        Ui.AlignForm(mapForm);
        _box.AddChild(Header("Paint"));
        _box.AddChild(mapForm);
        var contours = new CheckBox
        {
            Text = "Contour lines over the relief",
            ButtonPressed = now.Contours,
            Disabled = !S.IsUmpire,
            TooltipText = "Redrawn as the ground is shaped; every fifth line is bolder",
        };
        var spacing = Hint(ContourWords(now));
        var spacingRow = Under(spacing);
        var everyForm = Ui.Form(Ui.DialogLabels);
        string unit = S.View.Calibration.MeasuredIn;
        var every = LightRow(everyForm, "Interval", 0, Contours.Choices.Length, 1, ContourChoice(now.ContourEvery),
            i => i < 1 ? "auto" : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.##} {1}", Contours.Choices[(int)i - 1], unit));
        every.TooltipText = scaled ? "Height between lines, in the scenario's unit; auto fits them to the highest ground" : GroundKinds.NeedsScale;
        every.Editable = S.IsUmpire && scaled;
        Ui.AlignForm(everyForm);
        double Chosen(double i) => i < 1 ? 0 : Contours.Choices[(int)i - 1];
        bool sliding = false;
        every.DragStarted += () => sliding = true;
        every.ValueChanged += i =>
        {
            PreviewLook(l => l.ContourEvery = Chosen(i));
            spacing.Text = ContourWords(Changed(l => l.ContourEvery = Chosen(i)));
            if (!sliding) SendLook(l => l.ContourEvery = Chosen(i));
        };
        every.DragEnded += _ => { sliding = false; SendLook(l => l.ContourEvery = Chosen(every.Value)); };
        everyForm.Visible = spacingRow.Visible = now.Contours;
        contours.Toggled += on => { everyForm.Visible = spacingRow.Visible = on; SendLook(l => l.Contours = on); };
        _box.AddChild(Header("Contours"));
        _box.AddChild(Under(contours));
        _box.AddChild(everyForm);
        _box.AddChild(spacingRow);
        var lamps = new CheckBox
        {
            Text = "Lamps at night", ButtonPressed = !now.LampsOut, Disabled = !S.IsUmpire,
            TooltipText = "Street lamps, lanterns, torches, fires and windows of what is built, by its age, light up when the light is low",
        };
        lamps.Toggled += on => SendLook(l => l.LampsOut = !on);
        _box.AddChild(Header("Buildings"));
        Sizing(now, scaled);
        Raising(now, scaled);
        _box.AddChild(Under(lamps));
        if (Lighting.CrowdsOffered || now.Crowds) Crowding(now, scaled);
        var orders = new CheckBox
        {
            Text = "Orders", ButtonPressed = S.View.OrdersOn, Disabled = !S.IsLead,
            TooltipText = "Pieces and avatars can be sent somewhere and go there as the game clock runs, over built roads and laid ground (right-click → Orders). Leads turn it on or off",
        };
        orders.Toggled += on => S.Do(new AllowOrders { On = on });
        _box.AddChild(Header("Movement"));
        _box.AddChild(Under(orders));
    }

    void Crowding(Lighting now, bool scaled)
    {
        var crowds = new CheckBox
        {
            Text = "Crowds", ButtonPressed = now.Crowds, Disabled = !S.IsHost || !scaled,
            TooltipText = scaled ? "The people of what is built, out and about by the clock. Only the host turns them on or off" : GroundKinds.NeedsScale,
        };
        var form = Ui.Form(Ui.DialogLabels);
        string Metres(double v) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0} m", v);
        var figures = LightRow(form, "Figures within", Lighting.LeastFiguresM, Lighting.MostFiguresM, CrowdStep, now.FiguresM, Metres);
        figures.TooltipText = "Nearer than this people stand as figures; farther, as squares on the map";
        var near = LightRow(form, "Faces within", Lighting.LeastNearM, Lighting.MostNearM, NearStep, now.NearM, Metres);
        near.TooltipText = "Nearer than this people are drawn whole, sixty at most";
        var made = LightRow(form, "Made people", MadeCrowd.LeastCap, MadeCrowd.MostCap, MadeStep, now.MadeMost, v => $"{v:0}");
        made.TooltipText = "Most people the umpires may add to this table";
        made.DragEnded += _ => SendLook(l => l.CrowdMadeMost = (int)made.Value);
        figures.Editable = near.Editable = made.Editable = S.IsHost;
        Ui.AlignForm(form);
        form.Visible = now.Crowds;
        figures.DragEnded += _ => SendLook(l => l.CrowdFiguresM = figures.Value);
        near.DragEnded += _ => SendLook(l => l.CrowdNearM = near.Value);
        crowds.Toggled += on =>
        {
            form.Visible = on;
            SendLook(l => l.Crowds = on);
        };
        _box.AddChild(Under(crowds));
        _box.AddChild(form);
    }

    const double CrowdStep = 50, NearStep = 5, MadeStep = 100;

    void Sizing(Lighting now, bool scaled)
    {
        var form = Ui.Form(Ui.DialogLabels);
        var size = LightRow(form, "Scale", Lighting.LeastBuildingScale, Lighting.SliderBuildingScale, BuildingScaleStep, now.Building,
            v => string.Format(System.Globalization.CultureInfo.InvariantCulture, v < 10 ? "×{0:0.##}" : "×{0:0}", v));
        size.ExpEdit = true;
        size.TooltipText = scaled ? "What is built is drawn this many times its real size; ×1 is life size. Places already built are laid again at the new size" : GroundKinds.NeedsScale;
        size.Editable = S.IsUmpire && scaled;
        Ui.AlignForm(form);
        bool sizing = false;
        async void Send(double v)
        {
            if (Math.Abs(Lighting.HeldBuildingScale(v) - S.View.Lighting.BuildingScale) < 1e-12) return;
            var rescaling = BuildScale.Rescaled(S, Changed(l => l.BuildingScale = Lighting.HeldBuildingScale(v)));
            if (!rescaling.IsCompleted) Say(LayingAtScale);
            var (change, refused) = await rescaling;
            if (change != null) S.Do(change);
            else Say(refused ?? BuildScale.TooBigAtScale);
            if (change == null && GodotObject.IsInstanceValid(size)) size.SetValueNoSignal(S.View.Lighting.Building);
        }
        size.DragStarted += () => sizing = true;
        size.ValueChanged += v => { if (!sizing) Send(v); };
        size.DragEnded += _ =>
        {
            sizing = false;
            Send(size.Value);
        };
        _box.AddChild(form);
    }

    const double BuildingScaleStep = 0.01;
    const string LayingAtScale = "Laying what is built at the new building scale…";

    void Raising(Lighting now, bool scaled)
    {
        var raised = new CheckBox
        {
            Text = "Raised in 3D", ButtonPressed = now.Raised, Disabled = !S.IsHost || !scaled,
            TooltipText = scaled ? "Buildings, walls and trees stand up in 3D near the view, as the map draws them. Only the host turns it on or off" : GroundKinds.NeedsScale,
        };
        var reachForm = Ui.Form(Ui.DialogLabels);
        double most = Lighting.RaisedReachMost;
        var reach = LightRow(reachForm, "Raised reach", Lighting.RaisedReachLeast, most, RaisedReachStep, now.RaisedReachM > 0 ? now.RaisedReachM : most,
            v => v >= most ? "no limit" : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0} m", v));
        reach.TooltipText = "How far from the view buildings and trees stand up in 3D at every seat. Farther costs frame rate";
        reach.Editable = S.IsHost;
        Ui.AlignForm(reachForm);
        reachForm.Visible = now.Raised;
        double Kept(double v) => v >= most ? 0 : v;
        bool reaching = false;
        reach.DragStarted += () => reaching = true;
        reach.ValueChanged += v =>
        {
            if (!reaching) SendLook(l => l.RaisedReachM = Kept(v));
        };
        reach.DragEnded += _ =>
        {
            reaching = false;
            SendLook(l => l.RaisedReachM = Kept(reach.Value));
        };
        raised.Toggled += on =>
        {
            reachForm.Visible = on;
            SendLook(l => l.Raised = on);
        };
        _box.AddChild(Under(raised));
        _box.AddChild(reachForm);
    }

    const double RaisedReachStep = 50;

    const double SnowLineMost = 5000, SnowLineStep = 50;

    static int ContourChoice(double every)
    {
        if (!(every > 0)) return 0;
        int nearest = 0;
        for (int i = 1; i < Contours.Choices.Length; i++)
            if (Math.Abs(Contours.Choices[i] - every) < Math.Abs(Contours.Choices[nearest] - every)) nearest = i;
        return nearest + 1;
    }

    string ContourWords(Lighting look)
    {
        if (S.View.Calibration.UnitsPerMeter is not > 0) return "Calibrate the map's scale to space them in real heights and number the bold ones.";
        return ContourLines.PlanFor(S.View, S.Ground, look) is { Numbered: true } plan
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "Every {0:0.##} {1} of height, numbered every {2:0.##}.", plan.Every, plan.Unit, plan.Every * ContourPlan.IndexEvery)
            : "Spaced in real heights and numbered once the scale is set and there is relief.";
    }

    public const string SurfaceTip = "The table around and under the map sheets: squared paper … grey … black … see-through, with no table under the sheets";

    public static string ShadeWord(double v) => Lighting.IsSeeThrough(v) ? "see-through" : v < 0.1 ? "paper" : v < 0.45 ? "dim paper" : v < 0.6 ? "grey" : v < 0.95 ? "dark" : "black";

    Lighting Changed(Action<Lighting> change)
    {
        var l = KTable.Core.Json.Clone(S.View.Lighting);
        change(l);
        return l;
    }

    void PreviewLook(Action<Lighting> change)
    {
        var l = Changed(change);
        T.ApplyLighting(l.FromClock ? DayLight.At(S.View.Clock, l) : l);
    }

    void SendLook(Action<Lighting> change) => S.Do(new SetLighting { Lighting = Changed(change) });

    void ChooseBackdrop(Action undone)
    {
        var root = S.Store.Root;
        var fd =
            new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, Filters = new[] { ImageFiles.Filter }, Title = "Backdrop", Size = Ui.PxI(900, 600) };
        FileBrowser.Fit(fd);
        FileThumbs.Show(fd);
        bool answered = false;
        void Answer(string? path)
        {
            if (answered) return;
            answered = true;
            if (path == null) { undone(); return; }
            Task.Run(() =>
            {
                string? name = null;
                try { name = KeepBackdrop(root, path); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.PrintErr("[backdrop] " + path + ": " + e.Message); }
                Callable.From(() => Kept(path, name, undone)).CallDeferred();
            });
        }
        PictureLinks.Offer(fd, root, Answer);
        fd.FileSelected += Answer;
        fd.Canceled += () => Answer(null);
        fd.CloseRequested += () => Answer(null);
        HudNode.AddChild(fd);
        fd.PopupCentered();
        Ui.FreeOnClose(fd);
    }

    void Kept(string path, string? name, Action undone)
    {
        if (name == null)
        {
            Log($"[color=#ff7060]{Fmt.Bb(Path.GetFileName(path))} could not be used as a backdrop[/color]");
            undone();
            return;
        }
        var c = new SetLighting { Lighting = Changed(l => l.Backdrop = name) };
        if (N.Server != null) S.Do(c);
        else N.ShareThen(new[] { name }, c);
    }

    internal static string? KeepBackdrop(string root, string path)
    {
        const int Widest = 8192;
        const float Quality = 0.86f;
        if (new FileInfo(path).Length <= WebPictures.MostBytes && PictureLinks.Keep(root, path) is { } kept) return kept;
        using var img = ImageFiles.Load(path);
        if (img == null || img.IsEmpty()) return null;
        if (img.GetWidth() > Widest) img.Resize(Widest, Math.Max(1, img.GetHeight() * Widest / img.GetWidth()), Image.Interpolation.Lanczos);
        return new WebPictures(root).Keep(img.SaveWebpToBuffer(true, Quality));
    }
}
