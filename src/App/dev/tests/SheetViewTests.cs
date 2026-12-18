using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class SheetViewTests
{
    const int Side = 1024, LoadFrames = 900, Megabyte = 1 << 20;
    const double Wide = 10, Apart = 40;
    const float Close = 1, Afar = 400, Steep = -1.4f;

    static TileIndex Pyramid(int side)
    {
        var index = new TileIndex { TileSize = 256, SourceW = side, SourceH = side };
        for (int level = 0, w = side; ; level++, w = Math.Max(1, w / 2))
        {
            index.Levels.Add(new TileLevel { Level = level, W = w, H = w, Cols = (w + 255) / 256, Rows = (w + 255) / 256 });
            if (w <= 256) return index;
        }
    }

    static long Held(IReadOnlyList<SheetPlan.Sheet> sheets, int[] levels) => sheets.Select((s, i) => s.At(levels[i])).Sum();

    static bool Alike(SheetPlan.Sheet a, SheetPlan.Sheet b) => a.Sought == null && b.Sought == null && a.Index.SourceW == b.Index.SourceW && a.Alpha == b.Alpha;

    static int Even(IReadOnlyList<SheetPlan.Sheet> sheets, long budget)
    {
        int level = 0, deepest = sheets.Max(s => s.Coarsest);
        while (level < deepest && sheets.Sum(s => s.At(level)) > budget) level++;
        return level;
    }

    [NodeTest]
    static Task Pictures_that_all_fit_the_memory_are_wanted_whole_whoever_looks(TestRunner r)
    {
        var big = Pyramid(4096);
        var sheets = new List<SheetPlan.Sheet> { new(big, false, null, 50), new(big, false, 3, 0), new(Pyramid(2048), true, 0, 9), new(big, false, null, 900) };
        var levels = SheetPlan.Levels(sheets, sheets.Sum(s => s.At(0)));
        Check.That(levels.All(l => l == 0), "every sheet at full detail when all of them fit: " + string.Join(",", levels));
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task When_the_memory_is_short_what_a_camera_shows_is_served_first_and_none_of_it_coarser_than_an_even_share(TestRunner r)
    {
        var rng = new Random(5);
        int served = 0, tight = 0;
        for (int round = 0; round < 400; round++)
        {
            var sheets = new List<SheetPlan.Sheet>();
            int count = rng.Next(1, 40);
            for (int i = 0; i < count; i++)
            {
                var index = Pyramid(1024 << rng.Next(0, 4));
                sheets.Add(new(index, rng.Next(6) == 0, rng.Next(3) == 0 ? rng.Next(0, index.Levels.Count) : null, (float)rng.NextDouble() * 500));
            }
            long least = sheets.Sum(s => s.At(s.Coarsest)), most = sheets.Sum(s => s.At(0));
            long budget = least + (long)((most - least) * rng.NextDouble());
            var levels = SheetPlan.Levels(sheets, budget);
            int even = Even(sheets, budget);
            Check.That(Held(sheets, levels) <= budget, $"round {round}: the plan keeps within the memory, {Held(sheets, levels)} of {budget}");
            for (int i = 0; i < count; i++)
            {
                if (sheets[i].Sought is not { } sought) continue;
                Check.That(levels[i] <= Math.Max(sought, Math.Min(even, sheets[i].Coarsest)), $"round {round}: a sheet in view wanting level {sought} got {levels[i]}, coarser than the even share {even}");
                if (levels[i] < Math.Min(even, sheets[i].Coarsest)) served++;
            }
            for (int i = 0; i < count; i++)
                for (int j = 0; j < count; j++)
                    if (Alike(sheets[i], sheets[j]) && sheets[i].Far < sheets[j].Far)
                        Check.That(levels[i] <= levels[j], $"round {round}: of two like sheets no camera shows, the nearer is never the coarser");
            for (int i = 0; i < count; i++)
            {
                if (levels[i] == 0) continue;
                long step = sheets[i].At(levels[i] - 1) - sheets[i].At(levels[i]);
                Check.That(Held(sheets, levels) + step > budget, $"round {round}: no memory is left that would have made sheet {i} one size finer");
            }
            if (budget < most) tight++;
        }
        Check.That(served > 100 && tight > 300, $"{served} sheets in view were given more than an even share over {tight} short rounds, too few to tell");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Memory_goes_first_to_what_a_camera_shows_and_what_is_left_to_the_sheets_nearest_the_middle_of_the_view(TestRunner r)
    {
        var small = Pyramid(Side);
        SheetPlan.Sheet Sheet(int? sought, float far) => new(small, false, sought, far);
        var planned = SheetPlan.Levels(new[] { Sheet(0, 0), Sheet(null, 10), Sheet(null, 20) }, Megabyte);
        Check.Equal("0,1,1", string.Join(",", planned), "one megabyte holds the sheet in view whole and the two others at half size");
        var spare = SheetPlan.Levels(new[] { Sheet(2, 100), Sheet(null, 0), Sheet(null, 50) }, Megabyte);
        Check.Equal("1,0,1", string.Join(",", spare), "memory left over goes to the sheet nearest the middle of the view, not to a far one shown small");
        var roomy = SheetPlan.Levels(new[] { Sheet(0, 0), Sheet(null, 10), Sheet(null, 20) }, Megabyte + Megabyte / 2);
        Check.Equal("0,0,1", string.Join(",", roomy), "half a megabyte more makes the nearer of the two whole as well");
        var moved = SheetPlan.Levels(new[] { Sheet(null, 30), Sheet(null, 10), Sheet(0, 0) }, Megabyte);
        Check.Equal("1,1,0", string.Join(",", moved), "when the view moves on, the sheet left behind gives its detail to the one now in view");
        var far = SheetPlan.Levels(new[] { Sheet(0, 400), Sheet(null, 0), Sheet(null, 10) }, Megabyte);
        Check.Equal("0,1,1", string.Join(",", far), "a sheet a camera shows comes before nearer ones that none does");
        return Task.CompletedTask;
    }

    static (SubViewport View, Camera3D Cam) Looking(TestRunner r, Vector2I screen, bool flat)
    {
        var view = new SubViewport { Size = screen, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        var cam = new Camera3D { Projection = flat ? Camera3D.ProjectionType.Orthogonal : Camera3D.ProjectionType.Perspective, Fov = 50, Size = 30, Near = 0.5f, Far = 5000 };
        view.AddChild(cam);
        r.AddChild(view);
        return (view, cam);
    }

    [NodeTest]
    static async Task A_sheet_is_measured_at_the_nearest_spot_of_it_a_camera_sees(TestRunner r)
    {
        const int Across = 240;
        const float HalfWide = 40, HalfDeep = 25, Between = 0.45f;
        var (view, cam) = Looking(r, new Vector2I(800, 600), false);
        await r.Frame();
        var rng = new Random(9);
        var corners = new[] { new Vector3(-HalfWide, 0, -HalfDeep), new Vector3(HalfWide, 0, -HalfDeep), new Vector3(HalfWide, 0, HalfDeep), new Vector3(-HalfWide, 0, HalfDeep) };
        int seen = 0, unseen = 0;
        for (int round = 0; round < 300; round++)
        {
            var eye = new Vector3((float)(rng.NextDouble() - 0.5) * 300, 1 + (float)rng.NextDouble() * 150, (float)(rng.NextDouble() - 0.5) * 300);
            var at = new Vector3((float)(rng.NextDouble() - 0.5) * 160, 0, (float)(rng.NextDouble() - 0.5) * 120);
            if (round % 3 == 0) at = eye with { Y = 0 } + new Vector3(Mathf.Cos(round), 0, Mathf.Sin(round)) * (30 + (float)rng.NextDouble() * 300);
            cam.GlobalTransform = WorldShift.ToGlobal(new Transform3D(Basis.Identity, eye).LookingAt(at, Vector3.Up));
            cam.ForceUpdateTransform();
            var sight = new SheetSight(cam);
            var ahead = -WorldShift.ToTable(cam.GlobalTransform).Basis.Z.Normalized();
            float perPixelAtOne = 2 * Mathf.Tan(Mathf.DegToRad(cam.Fov) / 2) / 600, nearest = float.MaxValue;
            for (int j = 0; j <= Across; j++)
                for (int i = 0; i <= Across; i++)
                {
                    var spot = new Vector3(Mathf.Lerp(-HalfWide, HalfWide, i / (float)Across), 0, Mathf.Lerp(-HalfDeep, HalfDeep, j / (float)Across));
                    if (cam.IsPositionInFrustum(WorldShift.ToGlobal(spot))) nearest = Math.Min(nearest, (spot - eye).Dot(ahead));
                }
            var measured = sight.PerPixel(corners);
            if (nearest == float.MaxValue)
            {
                unseen++;
                Check.That(measured == null || measured > 0, $"round {round}: a sheet out of view is measured at {measured}");
                continue;
            }
            seen++;
            Check.That(measured != null, $"round {round}: a sheet with spots in view is not seen at all");
            float sampled = nearest * perPixelAtOne, least = Math.Max(cam.Near, nearest - Between) * perPixelAtOne;
            Check.That(measured <= sampled * 1.001f && measured >= least * 0.999f, $"round {round}: the sheet is measured at {measured} a pixel, its nearest sampled spot at {sampled}");
        }
        Check.That(seen > 100 && unseen > 20, $"the camera saw the sheet {seen} times and missed it {unseen} times, too few of one to tell");
        cam.GlobalTransform = WorldShift.ToGlobal(new Transform3D(Basis.Identity, new Vector3(500, 40, 0)).LookingAt(new Vector3(900, 0, 0), Vector3.Up));
        cam.ForceUpdateTransform();
        Check.That(new SheetSight(cam).PerPixel(corners) == null, "a sheet behind the camera is not seen");
        view.QueueFree();
    }

    [NodeTest]
    static async Task A_camera_straight_above_and_one_among_the_hills_are_measured_too(TestRunner r)
    {
        var sheet = new Transform3D(Basis.Identity, new Vector3(5, 0, -3));
        var (view, cam) = Looking(r, new Vector2I(1000, 500), true);
        await r.Frame();
        cam.GlobalTransform = WorldShift.ToGlobal(new Transform3D(Basis.Identity, new Vector3(5, 100, -3)).LookingAt(new Vector3(5, 0, -3), Vector3.Forward));
        cam.ForceUpdateTransform();
        var flat = new SheetSight(cam).PerPixel(sheet, 20, 20, 0);
        Check.That(flat is { } even && Mathf.Abs(even - 30f / 500) < 1e-5f, $"a flat camera 30 units tall on 500 pixels sees 0.06 units a pixel everywhere, not {flat}");
        cam.Projection = Camera3D.ProjectionType.Perspective;
        var above = new SheetSight(cam).PerPixel(sheet, 20, 20, 0);
        float atGround = 100 * 2 * Mathf.Tan(Mathf.DegToRad(cam.Fov) / 2) / 500;
        Check.That(above is { } down && Mathf.Abs(down - atGround) < atGround * 0.001f, $"a lens straight above at 100 units measures the ground at {atGround}, not {above}");
        var raised = new SheetSight(cam).PerPixel(sheet, 20, 20, 60);
        Check.That(raised is { } hills && Mathf.Abs(hills - atGround * 0.4f) < atGround * 0.001f, $"over hills 60 high it measures their tops, {atGround * 0.4f}, not {raised}");
        cam.GlobalTransform = WorldShift.ToGlobal(new Transform3D(Basis.Identity, new Vector3(5, 30, -3)).LookingAt(new Vector3(40, 30, -3), Vector3.Up));
        cam.ForceUpdateTransform();
        var among = new SheetSight(cam).PerPixel(sheet, 20, 20, 60);
        float atLens = cam.Near * 2 * Mathf.Tan(Mathf.DegToRad(cam.Fov) / 2) / 500;
        Check.That(among is { } close && Mathf.Abs(close - atLens) < atLens * 0.001f, $"an eye among the hills may have ground right before it: {atLens}, not {among}");
        view.QueueFree();
    }

    static OfflineTable Laid(TestRunner r, int sheets)
    {
        var t = OfflineTable.Make(r, pieces: 1, prepare: s => SheetPackedTests.Painted(s, Side, Side, false), arrange: g =>
        {
            for (int i = 0; i < sheets; i++)
                g.Sheets.Add(new SheetDef { Id = "s" + i, Image = SheetPackedTests.Map, Package = SheetPackedTests.Package, Pos = new Vec2(i * Apart, 0), Size = new Size2(Wide, Wide), Z = i });
        });
        return t;
    }

    static bool Loading(int frame, ulong since) => frame < LoadFrames || Time.GetTicksMsec() - since < LoadMsec;

    static void Look(OfflineTable t, double x, float distance) =>
        t.Table.Rig.Show(new CameraRig.View(Coords.ToWorld(new Vec2(x, 0)), distance, t.Table.Rig.Now.Yaw, Steep, false));

    static async Task Settled(TestRunner r, OfflineTable t)
    {
        ulong since = Time.GetTicksMsec();
        for (int i = 0; Loading(i, since); i++)
        {
            await r.Frame();
            if (t.Table.Sheets.Settled && t.Table.Sheets.Nodes.All(n => n.Picture is { Busy: false, Behind: false })) return;
        }
        throw new TestFailure("the map's pictures never settled: " + t.Table.Sheets.Stats());
    }

    static string Told(OfflineTable t) =>
        t.Table.Sheets.Stats() + " view " + t.Table.Rig.Now + " on " + t.Table.GetViewport().GetVisibleRect().Size + " x" + t.Table.GetViewport().Scaling3DScale + " fov " + t.Table.Rig.Cam.Fov + " "
        + string.Join(" ", t.Table.Sheets.Nodes.Select(n => $"{n.Def.Id}:sought {n.Sought} level {n.Picture?.Level} wants {n.Picture?.Target}"));

    static SheetPicture Picture(OfflineTable t, int sheet) =>
        t.Table.Sheets.TryGet("s" + sheet, out var node) && node.Picture is { } picture ? picture : throw new TestFailure($"sheet {sheet} has no picture");

    static long Loaded(OfflineTable t) => t.Table.Sheets.Nodes.Sum(n => n.Picture?.Bytes ?? 0);

    [NodeTest]
    static async Task A_map_that_fits_its_memory_comes_to_full_detail_everywhere_wherever_the_view_is(TestRunner r)
    {
        var t = Laid(r, 4);
        Look(t, 0, Afar);
        await Settled(r, t);
        Check.That(Enumerable.Range(0, 4).All(i => Picture(t, i).Level == 0), "every sheet whole though the view is far off: " + t.Table.Sheets.Stats());
    }

    [NodeTest]
    static async Task A_map_too_big_for_its_memory_is_whole_where_the_view_is_and_follows_the_view(TestRunner r)
    {
        var t = Laid(r, 4);
        t.Table.Settings.MapPictureMemory = 1;
        Look(t, 0, Close);
        t.Table.Sheets.PlanLevels();
        await Settled(r, t);
        Check.Equal(0, Picture(t, 0).Level, "the sheet in view is whole, where an even share gave every sheet half size: " + Told(t));
        Check.That(Enumerable.Range(1, 3).All(i => Picture(t, i).Level >= 1), "the sheets out of view make room: " + t.Table.Sheets.Stats());
        Check.That(Loaded(t) <= Megabyte, $"within the megabyte allowed: {Loaded(t)}");
        ulong whole = Picture(t, 0).Texture!.GetInstanceId(), coarse = Picture(t, 3).Texture!.GetInstanceId();
        Look(t, 3 * Apart, Close);
        t.Table.Sheets.PlanLevels();
        await r.Frame();
        Check.That(Picture(t, 3).Busy || Picture(t, 3).Level == 0, "the sheet now in view is fetched at once, before the others have made room");
        Check.That(Picture(t, 3).Level == 0 || Picture(t, 3).Holds > Picture(t, 3).Bytes, "and while on its way it counts for the memory it will take");
        ulong since = Time.GetTicksMsec();
        for (int i = 0; Loading(i, since) && !(t.Table.Sheets.Settled && t.Table.Sheets.Nodes.All(n => n.Picture is { Busy: false, Behind: false })); i++)
        {
            Check.That(Picture(t, 2) is { Busy: false, Level: 2 } || Picture(t, 0).Level == 2 && Picture(t, 1).Level == 2,
                $"frame {i}: a sheet out of view takes more detail only once the others have made room for it: " + t.Table.Sheets.Stats());
            await r.Frame();
        }
        Check.Equal(0, Picture(t, 3).Level, "the sheet the view moved to is whole");
        Check.That(Picture(t, 0).Level >= 1 && Loaded(t) <= Megabyte, "and the one it left gave its detail up: " + t.Table.Sheets.Stats());
        Check.That(!GodotObject.IsInstanceIdValid(whole) && !GodotObject.IsInstanceIdValid(coarse), "the pictures they showed before are freed at once, not when the collector runs");
    }

    [NodeTest]
    static async Task Every_sheet_shows_something_before_any_is_fetched_again_for_more_detail(TestRunner r)
    {
        const int Many = 160, Looked = 77;
        var t = Laid(r, Many);
        Look(t, Looked * Apart, Close);
        bool waited = false;
        ulong since = Time.GetTicksMsec();
        for (int i = 0; Loading(i, since); i++)
        {
            await r.Frame();
            var nodes = t.Table.Sheets.Nodes.Where(n => n.Picture != null).ToList();
            Check.Equal(Many, nodes.Count, "every sheet has its picture's index from the first frame");
            bool waiting = nodes.Any(n => n.Picture!.Level < 0 && !n.Picture.Busy);
            waited |= waiting;
            if (waiting) Check.That(nodes.All(n => n.Picture!.Level < 0 || !n.Picture.Busy), $"frame {i}: no sheet is fetched again while another shows nothing and waits its turn");
            Check.That(nodes.All(n => !n.AwaitsFiles), $"frame {i}: a sheet whose files are on this PC is never one to mark as loading");
            if (nodes.All(n => n.Picture!.Level >= 0)) break;
        }
        Check.That(waited, "some sheets did wait their turn, so the order was put to the test");
        await Settled(r, t);
    }

    [NodeTest]
    static async Task What_a_camera_shows_is_fetched_before_the_rest_and_the_nearest_of_the_rest_next(TestRunner r)
    {
        const int Many = 160, Looked = 77;
        var t = Laid(r, Many);
        Look(t, Looked * Apart, Close);
        await r.Frames(2);
        var nodes = t.Table.Sheets.Nodes.Where(n => n.Picture != null).ToList();
        var begun = nodes.Where(n => n.Picture!.Busy || n.Picture.Level >= 0).ToList();
        var held = nodes.Except(begun).ToList();
        Check.That(nodes.Count == Many && held.Count > 0 && begun.Count > 0, $"some of the {Many} pictures are begun and some wait their turn: {begun.Count} and {held.Count}");
        Check.That(t.Table.Sheets.TryGet("s" + Looked, out var inView) && inView.Sought != null && begun.Contains(inView), "the sheet in view is among the first");
        Check.That(begun.All(b => held.All(w => b.Sought != null || w.Sought == null && b.Far <= w.Far)), "and none that waits is nearer than one begun");
        await Settled(r, t);
        Check.That(nodes.All(n => n.Picture!.Level == 0), "in the end every sheet is whole");
    }

    [NodeTest]
    static async Task A_camera_lent_to_the_map_gets_the_detail_its_own_picture_shows_and_a_wait_holds_until_it_has(TestRunner r)
    {
        var t = Laid(r, 4);
        t.Table.Settings.MapPictureMemory = 1;
        Look(t, 0, Afar);
        t.Table.Sheets.PlanLevels();
        await Settled(r, t);
        Check.That(Picture(t, 2).Level >= 1, "from afar within a megabyte no sheet is whole: " + t.Table.Sheets.Stats());
        var view = new SubViewport { Size = new Vector2I(Side, Side), World3D = t.Table.GetViewport().FindWorld3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = (float)Wide, Near = 1, Far = 500 };
        view.AddChild(cam);
        r.AddChild(view);
        var over = WorldShift.ToGlobal(Coords.ToWorld(new Vec2(2 * Apart, 0)));
        cam.GlobalPosition = over + Vector3.Up * 100;
        cam.LookAt(over, Vector3.Forward);
        t.Table.Sheets.Lend(cam);
        Check.That(!t.Table.Sheets.Settled, "a camera just lent has yet to be answered");
        await GroundTiles.WhenSettled(r);
        Check.Equal(0, Picture(t, 2).Level, "when the wait ends the sheet under the lent camera is whole");
        Check.That(Loaded(t) <= Megabyte, $"still within the megabyte: {Loaded(t)}");
        t.Table.Sheets.Unlend(cam);
        view.QueueFree();
        Look(t, 0, Close);
        await Settled(r, t);
        Check.That(Picture(t, 0).Level == 0 && Picture(t, 2).Level >= 1, "once it is taken back the detail goes to the live view again: " + t.Table.Sheets.Stats());
    }

    [NodeTest]
    static async Task A_picture_from_a_piece_s_eye_waits_for_the_map_under_it_to_sharpen(TestRunner r)
    {
        const int Pixels = 1024;
        var t = Laid(r, 4);
        t.Table.Settings.MapPictureMemory = 1;
        t.S.Do(new MovePiece { Layer = Layers.Umpire, Id = "p1", Pos = new Vec2(Apart, 0) });
        Look(t, 3 * Apart, Afar);
        t.Table.Sheets.PlanLevels();
        await Settled(r, t);
        Check.That(Picture(t, 1).Level >= 1, "before the picture the sheet under the piece is not whole: " + t.Table.Sheets.Stats());
        t.Table.Settings.SightingFirstPerson = false;
        t.Table.Selection.Set(new[] { "p1" });
        Check.That(t.Table.Sighting.Begin(Wide / 2), "the tool begins on the picked piece");
        var recorded = new PovFrames(t.Table.Sighting, t.Table.Draft!, true);
        ulong before = Engine.GetProcessFrames();
        await recorded.Open(() => true);
        ulong took = Engine.GetProcessFrames() - before;
        recorded.Close();
        Check.That(took <= HurriedFrames && Picture(t, 1).Level >= 1, $"a recording from it that is told to hurry opens without the map: {took} frames");
        var shot = await t.Table.Sighting.OpenPicture(t.Table.Draft!, Pixels);
        try { Check.Equal(0, Picture(t, 1).Level, "the picture opens once the map under it is whole"); }
        finally { t.Table.Sighting.ClosePicture(shot); }
        t.Table.Sighting.Cancel();
        Look(t, 3 * Apart, Close);
        await Settled(r, t);
        Check.That(Picture(t, 3).Level == 0 && Picture(t, 1).Level >= 1, "once the picture is closed its camera asks for nothing more: " + t.Table.Sheets.Stats());
    }

    [NodeTest]
    static async Task A_sheet_is_asked_for_one_step_finer_than_the_pixels_of_a_view_call_for(TestRunner r)
    {
        var t = Laid(r, 1);
        await Settled(r, t);
        Check.That(t.Table.Sheets.TryGet("s0", out var node) && node.Picture is { Coarsest: 2 }, "a 1,024 pixel picture has three sizes");
        var view = new SubViewport { Size = new Vector2I(Side, Side), World3D = t.Table.GetViewport().FindWorld3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Near = 1, Far = 500 };
        view.AddChild(cam);
        r.AddChild(view);
        var over = WorldShift.ToGlobal(Coords.ToWorld(new Vec2(0, 0)));
        cam.GlobalPosition = over + Vector3.Up * 100;
        cam.LookAt(over, Vector3.Forward);
        foreach (var (tall, plain, sharpened) in new[] { (10f, 0, 0), (20f, 0, 0), (39f, 0, 0), (41f, 1, 0), (79f, 1, 0), (81f, 2, 1), (159f, 2, 1), (161f, 2, 2), (3000f, 2, 2) })
        {
            cam.Size = tall;
            view.TextureMipmapBias = 0;
            Check.Equal(plain, node.Called(new SheetSight(cam)) ?? -1, $"a view {tall / (float)Wide} picture pixels to the pixel calls for size {plain}");
            view.TextureMipmapBias = -1;
            Check.Equal(sharpened, node.Called(new SheetSight(cam)) ?? -1, $"and for size {sharpened} where far detail is set a step sharper");
        }
        view.TextureMipmapBias = 0;
        cam.Size = (float)Wide;
        cam.GlobalPosition = over + new Vector3(900, 100, 0);
        Check.That(node.Called(new SheetSight(cam)) == null, "a view that does not show the sheet calls for nothing");
        t.Table.Sheets.Show("s0", false);
        cam.GlobalPosition = over + Vector3.Up * 100;
        Check.That(node.Called(new SheetSight(cam)) == null, "nor does any view of a hidden sheet");
        view.QueueFree();
    }

    [NodeTest]
    static async Task A_sheet_whose_finest_tiles_are_missing_shows_what_it_has_and_is_not_fetched_over_and_over(TestRunner r)
    {
        const string Bare = "bare";
        var t = OfflineTable.Make(r, pieces: 0, prepare: s =>
        {
            SheetPackedTests.Painted(s, Side, Side, false);
            string tiles = System.IO.Path.Combine(s.Root, SheetPackedTests.Package, "tiles");
            System.IO.Directory.Delete(System.IO.Path.Combine(tiles, SheetPackedTests.Map, "0"), true);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(tiles, Bare));
            System.IO.File.Copy(System.IO.Path.Combine(tiles, SheetPackedTests.Map, "index.json"), System.IO.Path.Combine(tiles, Bare, "index.json"));
        }, arrange: g =>
        {
            g.Sheets.Add(new SheetDef { Id = "s0", Image = SheetPackedTests.Map, Package = SheetPackedTests.Package, Size = new Size2(Wide, Wide) });
            g.Sheets.Add(new SheetDef { Id = "s1", Image = Bare, Package = SheetPackedTests.Package, Pos = new Vec2(Wide, 0), Size = new Size2(Wide, Wide), Z = 1 });
        });
        Look(t, Wide / 2, Close);
        SheetNode? half = null, none = null;
        ulong since = Time.GetTicksMsec();
        for (int i = 0; Loading(i, since) && !(half?.Picture is { Level: 1, Busy: false } && none?.Picture is { Stuck: true, Busy: false }); i++)
        {
            await r.Frame();
            t.Table.Sheets.TryGet("s0", out half!);
            t.Table.Sheets.TryGet("s1", out none!);
        }
        Check.That(half?.Picture is { Level: 1, Busy: false } && half.Loaded, "a sheet without its finest tiles shows the finest size it has, and counts as loaded: " + t.Table.Sheets.Stats());
        Check.That(none?.Picture is { Level: < 0, Stuck: true, Busy: false }, "a sheet without any tiles shows none and has stopped asking");
        int built = SheetPicture.Composed, read = SheetPicture.Reused;
        for (int i = 0; i < 40; i++)
        {
            t.Table.Sheets.PlanLevels();
            await r.Frame();
            Check.That(half!.Loaded && !half.Picture!.Busy && !half.Picture.Behind, $"frame {i}: the first is not fetched again while its tiles are known to be missing");
            Check.That(!none!.Picture!.Busy && !none.Picture.Behind, $"frame {i}: nor is the second");
        }
        Check.That(SheetPicture.Composed == built && SheetPicture.Reused == read, "and nothing was built or read meanwhile");
        Check.That(t.Table.Sheets.Settled, "sheets that cannot do better hold no capture up");
    }

    [NodeTest]
    static async Task A_sheet_taken_off_the_table_gives_its_picture_s_memory_back_at_once(TestRunner r)
    {
        var t = Laid(r, 3);
        await Settled(r, t);
        var held = new List<ulong>();
        foreach (string id in new[] { "s0", "s1", "s2" })
        {
            Check.That(t.Table.Sheets.TryGet(id, out var node) && node.Picture?.Texture != null, id + " shows its picture");
            held.Add(node.Picture!.Texture!.GetInstanceId());
        }
        t.Table.Sheets.Remove("s0");
        t.Table.Sheets.Recut("s1");
        await r.Frames(3);
        Check.That(!GodotObject.IsInstanceIdValid(held[0]), "the picture of a sheet removed is freed without waiting for the collector");
        Check.That(!GodotObject.IsInstanceIdValid(held[1]), "so is the old picture of a sheet cut again");
        Check.That(GodotObject.IsInstanceIdValid(held[2]), "a sheet left alone keeps its picture");
        t.Table.Sheets.Clear();
        await r.Frames(3);
        Check.That(!GodotObject.IsInstanceIdValid(held[2]), "and a table cleared frees them all");
    }

    const int Tall = 4096, Big = 2048, SettleFrames = 20;
    const ulong LoadMsec = 90000;

    static bool Calm(OfflineTable t) => t.Table.Sheets.Settled && t.Table.Sheets.Nodes.All(n => n.Picture is { Busy: false, Behind: false });

    static async Task Until(TestRunner r, Func<bool> done, Func<string> otherwise)
    {
        for (ulong since = Time.GetTicksMsec(); !done(); await r.Frame())
            if (Time.GetTicksMsec() - since > LoadMsec) throw new TestFailure(otherwise());
    }

    static async Task Written(TestRunner r)
    {
        string kept = System.IO.Path.Combine(KTable.Client.Caches.Display, "sheets");
        for (int last = -1, calm = 0; calm < SettleFrames; await r.Frame())
        {
            int files = System.IO.Directory.Exists(kept) ? System.IO.Directory.GetFiles(kept).Length : 0;
            calm = files == last ? calm + 1 : 0;
            last = files;
        }
    }

    static async Task Forgotten(TestRunner r)
    {
        await Written(r);
        string kept = System.IO.Path.Combine(KTable.Client.Caches.Display, "sheets");
        if (System.IO.Directory.Exists(kept)) System.IO.Directory.Delete(kept, true);
    }

    static float Showing(OfflineTable t, int size)
    {
        Check.That(t.Table.Sheets.TryGet("s0", out var node) && node.Picture != null, "the sheet has its picture");
        for (float away = Close; away < Afar * 40; away *= 1.1f)
        {
            Look(t, 0, away);
            if (node.Called(new SheetSight(t.Table.Rig.Cam)) == size) return away;
        }
        throw new TestFailure($"no distance makes the view call for size {size}");
    }

    static async Task<string> Sizes(TestRunner r, OfflineTable t, double x, float away)
    {
        t.Table.Sheets.Recut("s0");
        Look(t, x, away);
        var shown = new List<int>();
        await Until(r, () =>
        {
            if (t.Table.Sheets.TryGet("s0", out var node) && node.Picture is { Level: >= 0 } pic && (shown.Count == 0 || shown[^1] != pic.Level)) shown.Add(pic.Level);
            return shown.Count > 0 && Calm(t);
        }, () => "the sheet never settled: " + Told(t));
        return string.Join(",", shown);
    }

    [NodeTest]
    static async Task A_sheet_in_view_comes_first_at_the_size_the_view_calls_for_and_then_at_the_size_planned(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 1, prepare: s => SheetPackedTests.Painted(s, Tall, Tall, false),
            arrange: g => g.Sheets.Add(new SheetDef { Id = "s0", Image = SheetPackedTests.Map, Package = SheetPackedTests.Package, Size = new Size2(Wide, Wide) }));
        Look(t, FarApart, Close);
        await Until(r, () => Calm(t) && t.Table.Sheets.Nodes.Any(n => n.Picture is { Level: 0 }), () => "the sheet never came whole: " + Told(t));
        Check.That(t.Table.Sheets.TryGet("s0", out var first) && first.Picture is { Coarsest: 4 }, "a 4,096 pixel picture has five sizes");
        float near = Showing(t, 0), nearish = Showing(t, 1), further = Showing(t, 2), middling = Showing(t, 3);
        await Forgotten(r);
        int built = SheetPicture.Composed;
        Check.Equal("4,2,0", await Sizes(r, t, 0, near), "seen close with nothing kept: the smallest, then the largest of few tiles, then the whole");
        Check.Equal(built + 3, SheetPicture.Composed, "each of the three is built once");
        await Forgotten(r);
        Check.Equal("4,2,1,0", await Sizes(r, t, 0, nearish), "a little further: the same quick one, the size the view calls for, the size planned");
        await Forgotten(r);
        Check.Equal("4,3,2,0", await Sizes(r, t, 0, further), "further still: a picture pixel to the screen's pixel first, then one step finer, then the size planned");
        await Forgotten(r);
        Check.Equal("4,3,0", await Sizes(r, t, 0, middling), "seen from further off: the size that view calls for, then the size planned");
        await Written(r);
        built = SheetPicture.Composed;
        Check.Equal("3,0", await Sizes(r, t, 0, middling), "laid again with its pictures kept: the view's size at once, then the whole");
        Check.Equal(built, SheetPicture.Composed, "and nothing is built for it");
        await Forgotten(r);
        Check.Equal("4,0", await Sizes(r, t, FarApart, Close), "out of view: the smallest, then straight to the size planned");
    }

    [NodeTest]
    static async Task A_sheet_in_view_that_lacks_detail_is_fetched_before_the_sheets_that_give_detail_up(TestRunner r)
    {
        const int Many = 200, Megabytes = 20;
        var t = Laid(r, Many);
        t.Table.Settings.MapPictureMemory = Megabytes;
        Look(t, 0, Close);
        t.Table.Sheets.PlanLevels();
        await Until(r, () => Calm(t), () => "the map never settled: " + t.Table.Sheets.Stats());
        int halved = Enumerable.Range(1, Many - 1).Count(i => Picture(t, i).Level == 1);
        Check.That(Picture(t, 0).Level == 0 && Picture(t, Many - 1).Level == 2, "the sheet in view is whole and the far end at its smallest: " + t.Table.Sheets.Stats());
        Check.That(halved > SheetLayer.MostLight, $"{halved} sheets near the view hold half size, more than begin in one frame");
        Look(t, (Many - 1) * Apart, Close);
        t.Table.Sheets.PlanLevels();
        await r.Frame();
        int givingUp = Enumerable.Range(0, Many).Count(i => Picture(t, i).Shrinks);
        Check.That(givingUp > SheetLayer.MostLight, $"{givingUp} sheets are to give detail up now the view has gone");
        Check.That(Picture(t, Many - 1).Busy || Picture(t, Many - 1).Level < 2, "the sheet now in view is fetched in the first frame, ahead of all that give detail up");
        await Until(r, () => Calm(t), () => "the map never settled again: " + t.Table.Sheets.Stats());
        Check.That(Picture(t, Many - 1).Level == 0 && Loaded(t) <= Megabytes * (long)Megabyte, "it comes whole and the map keeps within its memory: " + t.Table.Sheets.Stats());
    }

    [NodeTest]
    static async Task Pictures_built_from_many_tiles_are_begun_only_a_few_at_a_time(TestRunner r)
    {
        const int Many = 30;
        var t = OfflineTable.Make(r, pieces: 1, prepare: s => SheetPackedTests.Painted(s, Big, Big, false), arrange: g =>
        {
            for (int i = 0; i < Many; i++)
                g.Sheets.Add(new SheetDef { Id = "s" + i, Image = SheetPackedTests.Map, Package = SheetPackedTests.Package, Pos = new Vec2(i * Apart, 0), Size = new Size2(Wide, Wide), Z = i });
        });
        Look(t, -FarApart, Close);
        int most = 0;
        await Until(r, () =>
        {
            var pictures = t.Table.Sheets.Nodes.Where(n => n.Picture != null).Select(n => n.Picture!).ToList();
            int building = pictures.Count(p => p.Building);
            most = Math.Max(most, building);
            Check.That(building <= SheetPicture.MostBuilding, $"{building} pictures of many tiles are on their way at once, more than the {SheetPicture.MostBuilding} allowed");
            return pictures.Count == Many && pictures.All(p => p.Level == 0);
        }, () => "the sheets never came whole: " + t.Table.Sheets.Stats());
        Check.That(most > 1, $"several were on their way together, so the limit was put to the test: {most}");
    }

    [NodeTest]
    static async Task A_sheet_with_a_middle_size_missing_still_comes_whole_at_once(TestRunner r)
    {
        const ulong SoonMsec = 8000;
        var t = OfflineTable.Make(r, pieces: 0, prepare: s =>
        {
            SheetPackedTests.Painted(s, Side, Side, false);
            System.IO.Directory.Delete(System.IO.Path.Combine(s.Root, SheetPackedTests.Package, "tiles", SheetPackedTests.Map, "1"), true);
        }, arrange: g => g.Sheets.Add(new SheetDef { Id = "s0", Image = SheetPackedTests.Map, Package = SheetPackedTests.Package, Size = new Size2(Wide, Wide) }));
        Look(t, 0, Close);
        SheetNode? node = null;
        for (ulong since = Time.GetTicksMsec(); Time.GetTicksMsec() - since < SoonMsec && node?.Picture is not { Level: 0 }; await r.Frame()) t.Table.Sheets.TryGet("s0", out node!);
        Check.That(node?.Picture is { Level: 0, Stuck: false }, "the half size it would have passed through is missing, so it goes straight to the whole: " + t.Table.Sheets.Stats());
    }

    [NodeTest]
    static async Task While_a_sheet_in_view_lacks_detail_no_picture_of_many_tiles_is_begun_for_the_rest(TestRunner r)
    {
        const int Many = 12;
        var t = OfflineTable.Make(r, pieces: 1, prepare: s => SheetPackedTests.Painted(s, Big, Big, false), arrange: g =>
        {
            for (int i = 0; i < Many; i++)
                g.Sheets.Add(new SheetDef { Id = "s" + i, Image = SheetPackedTests.Map, Package = SheetPackedTests.Package, Pos = new Vec2(i * FarApart, 0), Size = new Size2(Wide, Wide), Z = i });
        });
        Look(t, FarApart / 2, Close);
        await Until(r, () => Calm(t), () => "the map never settled: " + t.Table.Sheets.Stats());
        float away = Showing(t, 1);
        await Forgotten(r);
        foreach (var sheet in t.Table.Sheets.Nodes.Select(n => n.Def.Id).ToList()) t.Table.Sheets.Recut(sheet);
        Look(t, 0, away);
        int lacked = 0, waited = 0;
        await Until(r, () =>
        {
            var nodes = t.Table.Sheets.Nodes.Where(n => n.Picture != null).ToList();
            bool lacking = nodes.Any(n => n.Sought != null && !n.Sharp);
            int building = nodes.Count(n => n.Sought == null && n.Picture!.Building);
            if (lacking) lacked++;
            if (lacking && nodes.Any(n => n.Sought == null && n.Picture is { Level: > 0, Busy: false })) waited++;
            if (lacking) Check.That(building == 0, $"{building} whole pictures out of view are being built while the sheet in view still lacks detail");
            return nodes.Count == Many && nodes.All(n => n.Picture!.Level == 0);
        }, () => "the sheets never came whole: " + t.Table.Sheets.Stats());
        Check.That(lacked > 0 && waited > 0, $"the sheet in view lacked detail for {lacked} frames, {waited} of them with others ready to be built: enough to tell");
    }

    const double FarApart = 400, HalfWay = 1.5;

    static async Task<(HudTests.Rig Rig, SheetPicture Under, Func<int> Finest)> Hosted(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0, sheets: 4, pictured: true, prepare: s => SheetPackedTests.Painted(s, Side, Side, false));
        for (int i = 0; i < 4; i++) h.S.Do(new MoveSheet { Id = "s" + i, Pos = new Vec2(i * FarApart, 0), RotDeg = 0, Z = i, Size = new Size2(Wide, Wide) });
        h.Table.Settings.MapPictureMemory = 1;
        h.Table.Settings.CaptureToClipboard = h.Table.Settings.CaptureToFolder = false;
        var view = h.Table.GetViewport();
        var cam = h.Table.Rig.Cam;
        double texel = Wide / Side, pixels = view.GetVisibleRect().Size.Y * view.Scaling3DScale;
        double depth = Math.Pow(2, HalfWay + 1 - view.TextureMipmapBias) * texel * pixels / (2 * Math.Tan(Mathf.DegToRad(cam.Fov) / 2));
        h.Table.Rig.Show(new CameraRig.View(Coords.ToWorld(new Vec2(0, 0)), (float)depth, h.Table.Rig.Now.Yaw, Steep, false));
        h.Table.Sheets.PlanLevels();
        ulong since = Time.GetTicksMsec();
        for (int i = 0; Loading(i, since); i++)
        {
            await r.Frame();
            if (h.Table.Sheets.Settled && h.Table.Sheets.Nodes.All(n => n.Picture is { Busy: false, Behind: false })) break;
        }
        Check.That(h.Table.Sheets.TryGet("s0", out var node) && node.Picture is { Level: 1 }, "on the screen the sheet in view calls for half size and has it: " + h.Table.Sheets.Stats());
        var under = node.Picture!;
        int finest = under.Level;
        under.Changed += () => finest = Math.Min(finest, under.Level);
        return (h, under, () => finest);
    }

    [ScreenTest]
    static async Task A_capture_larger_than_the_screen_waits_for_the_map_at_the_size_it_shows(TestRunner r)
    {
        var (h, under, finest) = await Hosted(r);
        Check.That(h.Table.Settings.CaptureScale > 1, "captures are taken larger than the screen");
        var window = h.Table.GetViewport().GetVisibleRect().Size;
        await h.Hud.Captures.Region(new Rect2(window / 4, window / 2));
        Check.Equal(0, finest(), "the sheet in the capture was whole when the picture was taken");
    }

    [ScreenTest]
    static async Task A_picture_from_straight_above_waits_for_the_map_at_the_size_it_shows(TestRunner r)
    {
        var (h, under, finest) = await Hosted(r);
        var img = await MapView.Shot(h.Hud, h.Table, new Vec2(0, 0), Wide, new Vector2I(Side, Side));
        Check.That(img != null, "the picture is taken");
        Check.Equal(0, finest(), "the sheet in it was whole when the picture was taken");
    }

    [ScreenTest]
    static async Task A_recording_of_part_of_the_screen_waits_for_the_map_at_the_size_it_shows(TestRunner r)
    {
        var (h, under, finest) = await Hosted(r);
        var window = h.Table.GetViewport().GetVisibleRect().Size;
        var frames = new RegionFrames(h.Table, h.Hud, new Rect2(window / 2 - new Vector2(100, 75), new Vector2(200, 150)), true);
        var size = await frames.Open(() => false);
        try
        {
            Check.That(size.X > 200, $"a large recording is drawn bigger than its part of the screen: {size}");
            Check.Equal(0, finest(), "the sheet in it is whole before the first frame is drawn");
        }
        finally { frames.Close(); }
    }

    const ulong HurriedFrames = 4;

    [ScreenTest]
    static async Task A_recording_of_part_of_the_screen_that_is_hurried_does_not_wait_for_the_map(TestRunner r)
    {
        var (h, _, _) = await Hosted(r);
        var window = h.Table.GetViewport().GetVisibleRect().Size;
        var frames = new RegionFrames(h.Table, h.Hud, new Rect2(window / 2 - new Vector2(100, 75), new Vector2(200, 150)), true);
        ulong before = Engine.GetProcessFrames();
        var size = await frames.Open(() => true);
        ulong took = Engine.GetProcessFrames() - before;
        try { Check.That(size.X > 200 && took <= HurriedFrames, $"told to hurry, it is ready to draw at once: {took} frames"); }
        finally { frames.Close(); }
    }
}
