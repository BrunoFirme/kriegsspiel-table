using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.Core.Tests;

public class ReliefTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "ktable-relief-tests", Guid.NewGuid().ToString("N"));

    public void Dispose() => BestEffort.DeleteFolder(_dir);

    static ReliefGrid Slope(int cols, int rows, float rise)
    {
        var g = new ReliefGrid(cols, rows);
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++) g.H[y * cols + x] = rise * x / (cols - 1);
        return g;
    }

    static SheetDef Sheet(string id, double x = 0, double z = 0, double w = 100, double h = 50, double rot = 180, int layer = 0, double height = 1) =>
        new() { Id = id, Name = id, Image = "pic", Package = "sheets", Pos = new Vec2(x, z), Size = new Size2(w, h), RotDeg = rot, Z = layer, Relief = new string('a', 64), Height = height };

    [Fact]
    public void A_relief_saved_in_chunks_reads_back_the_same()
    {
        var g = Slope(130, 70, 0.1f);
        g.Kind[5 * 130 + 7] = GroundKinds.Of("wood")!.Value;
        var (sha, written) = ReliefFiles.Save(_dir, g);
        var index = ReliefFiles.LoadIndex(Path.Combine(_dir, ReliefFiles.HeaderRel(sha)));
        var back = ReliefFiles.Load(index, rel => Path.Combine(_dir, rel));
        Assert.Equal(g.H, back.H);
        Assert.Equal(g.Kind, back.Kind);
        Assert.Contains(ReliefFiles.HeaderRel(sha), written);
        Assert.Equal(sha, ReliefFiles.Sha(File.ReadAllBytes(Path.Combine(_dir, ReliefFiles.HeaderRel(sha)))));
        Assert.All(ReliefFiles.Files(sha, index), rel => Assert.True(ReliefFiles.IsReliefPath(rel), rel));
    }

    [Fact]
    public void Saving_the_same_relief_again_writes_nothing_and_a_change_writes_only_its_chunks()
    {
        var g = Slope(200, 200, 0.05f);
        ReliefFiles.Save(_dir, g);
        Assert.Empty(ReliefFiles.Save(_dir, g).written);
        g.H[10] += 0.01f;
        var (_, written) = ReliefFiles.Save(_dir, g);
        Assert.Equal(2, written.Count);
    }

    [Fact]
    public void Flat_and_unpainted_chunks_take_no_file()
    {
        var (sha, written) = ReliefFiles.Save(_dir, new ReliefGrid(100, 100));
        Assert.Equal(new[] { ReliefFiles.HeaderRel(sha) }, written);
    }

    [Fact]
    public void A_damaged_header_is_refused()
    {
        var path = Path.Combine(_dir, "bad.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, """{ "cols": 100, "rows": 100, "heights": ["", ""], "ground": ["", ""] }""");
        Assert.Throws<InvalidDataException>(() => ReliefFiles.LoadIndex(path));
        File.WriteAllText(path, """{ "cols": 10, "rows": 10, "heights": ["../../evil"], "ground": [""] }""");
        Assert.Throws<InvalidDataException>(() => ReliefFiles.LoadIndex(path));
    }

    [Fact]
    public void The_ground_is_flat_without_relief()
    {
        Assert.False(Ground.Flat.Any);
        Assert.Equal(0, Ground.Flat.At(new Vec2(3, 4)));
        Assert.Equal(GroundKinds.None, Ground.Flat.KindAt(new Vec2(3, 4)));
    }

    [Fact]
    public void The_ground_follows_the_relief_scaled_by_the_sheet_and_its_height()
    {
        var s = Sheet("s1", height: 2);
        var ground = new Ground(new[] { s }, _ => Slope(11, 6, 0.1f));
        Assert.True(ground.Any);
        Assert.Equal(0, ground.At(new Vec2(-50, 0)), 6);
        Assert.Equal(0.1 * 100 * 2, ground.At(new Vec2(50, 0)), 4);
        Assert.Equal(0.05 * 100 * 2, ground.At(new Vec2(0, 0)), 4);
        Assert.Equal(0, ground.At(new Vec2(80, 0)));
        Assert.Equal(20, ground.Highest, 4);
    }

    [Fact]
    public void Overland_runs_up_the_slope_and_is_never_shorter_than_the_climb()
    {
        var steep = new Ground(new[] { Sheet("s1", height: 20) }, _ => Slope(11, 6, 0.1f));
        Vec2 foot = new(-50, 0), top = new(50, 0);
        double climb = steep.At(top) - steep.At(foot);
        Assert.Equal(Math.Sqrt(100 * 100 + climb * climb), steep.Overland(foot, top), 3);
        Assert.True(steep.Overland(foot, top) > climb);
        Assert.Equal(100, Ground.Flat.Overland(foot, top), 6);
    }

    [Fact]
    public void Overland_along_a_course_adds_up_its_legs_and_one_leg_reads_as_its_two_ends_do()
    {
        var steep = new Ground(new[] { Sheet("s1", height: 20) }, _ => Slope(11, 6, 0.1f));
        Vec2 foot = new(-40, 0), half = new(0, 0), top = new(40, 0), aside = new(0, 15);
        Assert.Equal(steep.Overland(foot, top), steep.Overland(new[] { foot, top }), 9);
        Assert.Equal(steep.Overland(foot, top), steep.Overland(new[] { foot, half, top }), 6);
        Assert.Equal(steep.Overland(foot, aside) + steep.Overland(aside, top), steep.Overland(new[] { foot, aside, top }), 6);
        Assert.True(steep.Overland(new[] { foot, aside, top }) > (aside - foot).Length + (top - aside).Length);
        Assert.Equal(130, Ground.Flat.Overland(new[] { new Vec2(0, 0), new Vec2(30, 0), new Vec2(30, 100) }), 6);
        Assert.Equal(0, steep.Overland(new[] { foot }));
        Assert.Equal(0, steep.Overland(Array.Empty<Vec2>()));
    }

    [Fact]
    public void A_turned_and_cropped_sheet_maps_points_both_ways()
    {
        var s = Sheet("s1", 10, -5, 40, 30, rot: 63);
        s.Crop = new FaceBox { X = 0.1, Y = 0.2, W = 0.6, H = 0.5 };
        foreach (var (u, v) in new[] { (0.15, 0.25), (0.5, 0.45), (0.69, 0.69) })
        {
            var p = Ground.FromUv(s, u, v);
            var back = Ground.Uv(s, p);
            Assert.NotNull(back);
            Assert.Equal(u, back!.Value.u, 9);
            Assert.Equal(v, back.Value.v, 9);
        }
        Assert.Null(Ground.Uv(s, Ground.FromUv(s, 0.05, 0.5)));
    }

    [Fact]
    public void The_top_sheet_with_a_relief_wins()
    {
        var low = Sheet("low", layer: 1);
        var high = Sheet("high", layer: 2);
        var lowGrid = Slope(5, 5, 0.1f);
        var highGrid = new ReliefGrid(5, 5);
        Array.Fill(highGrid.H, 0.02f);
        var ground = new Ground(new[] { low, high }, s => s.Id == "low" ? lowGrid : highGrid);
        Assert.Equal(2, ground.At(new Vec2(40, 0)), 4);
        Assert.Equal("high", ground.ReliefAt(new Vec2(40, 0))?.Id);
    }

    [Fact]
    public void A_piece_rests_on_the_highest_ground_under_it()
    {
        var ground = new Ground(new[] { Sheet("s1") }, _ => Slope(101, 51, 0.1f));
        double centre = ground.At(new Vec2(0, 0));
        double under = ground.Under(new Vec2(0, 0), 180, 10, 4);
        Assert.True(under > centre);
        Assert.Equal(ground.At(new Vec2(5.1, 0)), under, 3);
    }

    [Fact]
    public void A_piece_on_flat_ground_sits_level()
    {
        var ground = new Ground(new[] { Sheet("s1") }, _ => new ReliefGrid(11, 6));
        var seat = ground.SeatOn(new Vec2(3, 2), 180, 4, 2);
        Assert.Equal(0, seat.Y, 9);
        Assert.Equal(1, seat.UpY, 9);
        Assert.Equal(0, seat.TiltDeg, 6);
    }

    [Fact]
    public void A_piece_on_a_slope_leans_with_it_and_its_heading_does_not_matter()
    {
        var ground = new Ground(new[] { Sheet("s1") }, _ => Slope(101, 51, 0.1f));
        double rise = 0.1 * 100 / 100;
        foreach (var rot in new[] { 0.0, 37, 90, 180, 300 })
        {
            var seat = ground.SeatOn(new Vec2(0, 0), rot, 4, 2);
            Assert.Equal(Math.Atan(rise) * 180 / Math.PI, seat.TiltDeg, 3);
            Assert.True(seat.UpX < 0, "the top leans away from the rising side");
            Assert.Equal(0, seat.UpZ, 6);
            Assert.Equal(ground.At(new Vec2(0, 0)), seat.Y, 3);
        }
    }

    [Theory, InlineData(180), InlineData(90), InlineData(33)]
    public void The_drawn_ground_meets_the_relief_at_every_corner_of_its_mesh_and_runs_flat_between_them(double rot)
    {
        var bumps = new ReliefGrid(41, 21);
        var rng = new Random(1809);
        for (int i = 0; i < bumps.H.Length; i++) bumps.H[i] = (float)rng.NextDouble() * 0.02f;
        var sheet = Sheet("s1", x: 3, z: -2, w: 40, h: 20, rot: rot);
        var ground = new Ground(new[] { sheet }, _ => bumps);
        var (nx, nz, _) = Ground.LatticeOf(sheet, bumps);
        Vec2 Corner(double i, double j) => Ground.FromLocal(sheet, (i / nx - 0.5) * sheet.Size.W, (j / nz - 0.5) * sheet.Size.H);
        for (int j = 1; j < nz - 1; j += 3)
            for (int i = 1; i < nx - 1; i += 3)
            {
                Assert.Equal(ground.At(Corner(i, j)), ground.DrawnAt(Corner(i, j)), 5);
                double a = ground.DrawnAt(Corner(i, j)), b = ground.DrawnAt(Corner(i + 1, j)), c = ground.DrawnAt(Corner(i, j + 1));
                Assert.Equal((b + c) / 2, ground.DrawnAt(Corner(i + 0.5, j + 0.5)), 5);
                Assert.Equal(a + (b - a) * 0.25 + (c - a) * 0.25, ground.DrawnAt(Corner(i + 0.25, j + 0.25)), 5);
                var inside = Corner(i + 0.2, j + 0.3);
                var under = ground.DrawnUnder(inside);
                const double Step = 1e-4;
                Assert.Equal((ground.DrawnAt(inside + new Vec2(Step, 0)) - ground.DrawnAt(inside - new Vec2(Step, 0))) / (2 * Step), under.SlopeX, 4);
                Assert.Equal((ground.DrawnAt(inside + new Vec2(0, Step)) - ground.DrawnAt(inside - new Vec2(0, Step))) / (2 * Step), under.SlopeZ, 4);
            }
    }

    [Fact]
    public void A_piece_on_a_steep_or_bumpy_spot_leans_no_more_than_the_most_and_never_sinks()
    {
        var steep = new Ground(new[] { Sheet("s1") }, _ => Slope(101, 51, 3f));
        var seat = steep.SeatOn(new Vec2(0, 0), 180, 4, 2);
        Assert.Equal(Ground.MostTiltDeg, seat.TiltDeg, 3);
        var bump = new ReliefGrid(101, 51);
        bump.H[25 * 101 + 50] = 0.05f;
        var ground = new Ground(new[] { Sheet("s1") }, _ => bump);
        var on = ground.SeatOn(new Vec2(0, 0), 180, 4, 4);
        double a = on.UpX / on.UpY, b = on.UpZ / on.UpY;
        for (double x = -2; x <= 2; x += 1)
            for (double z = -2; z <= 2; z += 1)
                Assert.True(on.Y - a * x - b * z >= ground.At(new Vec2(x, z)) - 1e-6, $"sinks at {x},{z}");
    }

    [Fact]
    public void A_piece_sits_on_the_ground_as_it_is_drawn_not_on_relief_finer_than_the_drawing()
    {
        var fine = new ReliefGrid(801, 601);
        var sheet = Sheet("s1", w: 58.6667, h: 44);
        var (nx, nz, step) = Ground.LatticeOf(sheet, fine);
        Assert.Equal((266, 200, 3), (nx, nz, step));
        fine.H[301 * 801 + 401] = 0.05f;
        var ground = new Ground(new[] { sheet }, _ => fine);
        var spike = Ground.FromUv(sheet, 401 / 800.0, 301 / 600.0);
        Assert.Equal(0.05 * sheet.Size.W, ground.At(spike), 3);
        Assert.Equal(0, ground.DrawnAt(spike), 6);
        foreach (var rot in new[] { 0.0, 90, 180 })
        {
            Assert.Equal(0, ground.SeatOn(spike, rot, 0.1, 0.1).Y, 6);
            Assert.Equal(0, ground.Under(spike, rot, 0.1, 0.1), 6);
        }
    }

    [Fact]
    public void Raise_lower_flatten_and_paint_change_only_under_the_brush()
    {
        var g = new ReliefGrid(65, 65);
        var box = ReliefBrush.Dab(g, 0.5, 0.5, 6, new Brush(BrushMode.Raise, 0, 1));
        Assert.False(box.Empty);
        Assert.True(g.H[32 * 65 + 32] > 0);
        Assert.Equal(0, g.H[0]);
        ReliefBrush.Dab(g, 0.5, 0.5, 6, new Brush(BrushMode.Lower, 0, 1));
        ReliefBrush.Dab(g, 0.5, 0.5, 6, new Brush(BrushMode.Lower, 0, 1));
        Assert.All(g.H, h => Assert.True(h >= 0));
        var hill = Slope(65, 65, 0.2f);
        ReliefBrush.Dab(hill, 0.5, 0.5, 4, new Brush(BrushMode.Flatten, 0, 1, Level: 0.05));
        Assert.Equal(0.05, hill.H[32 * 65 + 32], 4);
        ReliefBrush.Stroke(g, new List<(double, double)> { (0.2, 0.2), (0.8, 0.2) }, 3, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Of("road")!.Value));
        Assert.Equal(GroundKinds.Of("road"), g.KindAt(0.5, 0.2));
        Assert.Equal(GroundKinds.None, g.KindAt(0.5, 0.8));
    }

    [Fact]
    public void Smoothing_softens_a_spike()
    {
        var g = new ReliefGrid(33, 33);
        g.H[16 * 33 + 16] = 1;
        ReliefBrush.Dab(g, 0.5, 0.5, 4, new Brush(BrushMode.Smooth, 0, 1));
        Assert.True(g.H[16 * 33 + 16] < 1);
        Assert.True(g.H[16 * 33 + 17] > 0);
    }

    [Fact]
    public void Ground_kinds_are_named_both_ways()
    {
        for (byte i = 0; i < GroundKinds.All.Count; i++) Assert.Equal(i, GroundKinds.Of(GroundKinds.Name(i)));
        Assert.Null(GroundKinds.Of("lava"));
    }

    static GameState Table() => new() { Sheets = { Sheet("s1") } };

    [Fact]
    public void A_sheet_takes_a_relief_and_undo_gives_the_old_one_back()
    {
        var g = Table();
        var sha = new string('b', 64);
        Assert.Null(StateMachine.Apply(g, new SetSheetRelief { Id = "s1", Relief = sha, Height = 2.5 }, out var inverse));
        Assert.Equal(sha, g.Sheets[0].Relief);
        Assert.Equal(2.5, g.Sheets[0].Height);
        Assert.Null(StateMachine.Apply(g, inverse!, out _));
        Assert.Equal(new string('a', 64), g.Sheets[0].Relief);
        Assert.Equal(1, g.Sheets[0].Height);
    }

    [Theory]
    [InlineData("../tiles", 1)]
    [InlineData(null, -1)]
    [InlineData(null, 999)]
    [InlineData(null, double.NaN)]
    public void A_bad_relief_or_height_is_refused(string? relief, double height)
    {
        var g = Table();
        Assert.NotNull(StateMachine.Apply(g, new SetSheetRelief { Id = "s1", Relief = relief, Height = height }, out _));
        Assert.Equal(new string('a', 64), g.Sheets[0].Relief);
    }

    [Fact]
    public void The_first_change_to_the_reach_its_ring_and_blur_undoes_back_to_the_defaults()
    {
        var g = Table();
        Assert.Null(StateMachine.Apply(g, new SetVisionRadius { Radius = 25, Sharp = 0.4, Blur = 0.2 }, out var inverse));
        Assert.Equal((25.0, 0.4, 0.2), (g.VisionRadius, g.VisionSharp, g.VisionBlur));
        Assert.Null(StateMachine.Apply(g, inverse!, out _));
        Assert.Null(g.VisionSharp);
        Assert.Null(g.VisionBlur);
        Assert.NotNull(StateMachine.Apply(g, new SetVisionRadius { Radius = 25, Blur = -0.1 }, out _));
    }

    [Fact]
    public void A_sheet_fades_saves_its_opacity_only_when_faded_and_undo_brings_it_back()
    {
        var g = Table();
        Assert.Null(StateMachine.Apply(g, new SetSheetOpacity { Id = "s1", Opacity = 0.35 }, out var inverse));
        Assert.Equal(0.35, g.Sheets[0].Seen);
        Assert.Contains("\"opacity\"", Json.Serialize(g.Sheets[0]), StringComparison.OrdinalIgnoreCase);
        Assert.Null(StateMachine.Apply(g, inverse!, out _));
        Assert.Null(g.Sheets[0].Opacity);
        Assert.Equal(1, g.Sheets[0].Seen);
        Assert.DoesNotContain("\"opacity\"", Json.Serialize(g.Sheets[0]), StringComparison.OrdinalIgnoreCase);
        foreach (var bad in new[] { -0.1, 1.5, double.NaN })
            Assert.NotNull(StateMachine.Apply(g, new SetSheetOpacity { Id = "s1", Opacity = bad }, out _));
        Assert.NotNull(StateMachine.Apply(g, new SetSheetOpacity { Id = "nope", Opacity = 0.5 }, out _));
    }

    [Fact]
    public void A_sheet_keeps_a_picture_or_a_relief()
    {
        var g = Table();
        Assert.Null(StateMachine.Apply(g, new SetSheetRelief { Id = "s1", Relief = null }, out _));
        Assert.NotNull(StateMachine.Apply(g, new SetSheetPicture { Id = "s1", Image = "" }, out _));
        Assert.Equal("pic", g.Sheets[0].Image);
    }

    [Fact]
    public void A_new_picture_comes_off_with_undo_and_brings_the_crop_back()
    {
        var g = Table();
        g.Sheets[0].Crop = new FaceBox { X = 0.1, Y = 0.1, W = 0.5, H = 0.5 };
        Assert.Null(StateMachine.Apply(g, new SetSheetPicture { Id = "s1", Image = "new", Package = "sheets", Size = new Size2(10, 5) }, out var inverse));
        Assert.Null(g.Sheets[0].Crop);
        Assert.Equal("new", g.Sheets[0].Image);
        Assert.Null(StateMachine.Apply(g, inverse!, out _));
        Assert.Equal("pic", g.Sheets[0].Image);
        Assert.Equal(0.5, g.Sheets[0].Crop!.W);
        Assert.Equal(new Size2(100, 50), g.Sheets[0].Size);
    }

    [Fact]
    public void Only_hash_named_relief_files_in_the_sheets_folder_may_be_uploaded()
    {
        var sha = new string('c', 64);
        Assert.True(UploadAsset.PathAllowed("sheets", ReliefFiles.HeaderRel(sha)));
        Assert.True(UploadAsset.PathAllowed("sheets", ReliefFiles.ChunkRel(sha)));
        Assert.False(UploadAsset.PathAllowed("sheets", "relief/../../x.json"));
        Assert.False(UploadAsset.PathAllowed("sheets", "tiles/abc/index.json"));
        Assert.False(UploadAsset.PathAllowed("scenarios/x", ReliefFiles.HeaderRel(sha)));
    }
    static int Count(ReliefGrid g, byte kind) => g.Kind.Count(k => k == kind);

    [Fact]
    public void Sparse_paint_covers_about_its_density_in_clumps_and_adds_nothing_on_a_second_pass()
    {
        var g = new ReliefGrid(201, 201);
        byte wood = GroundKinds.Of("wood")!.Value;
        var brush = new Brush(BrushMode.Paint, 0, 1, wood, Density: 0.4);
        ReliefBrush.Stroke(g, new List<(double, double)> { (0.5, 0.5) }, 400, brush);
        double share = Count(g, wood) / (double)g.Kind.Length;
        Assert.InRange(share, 0.3, 0.5);
        int alike = 0, pairs = 0;
        for (int i = 0; i + 1 < g.Kind.Length; i++)
            if ((i + 1) % g.Cols != 0) { pairs++; if ((g.Kind[i] == wood) == (g.Kind[i + 1] == wood)) alike++; }
        Assert.True(alike / (double)pairs > 0.7, "neighbours mostly agree, so the wood comes in clumps");
        var once = (byte[])g.Kind.Clone();
        ReliefBrush.Stroke(g, new List<(double, double)> { (0.5, 0.5) }, 400, brush);
        Assert.Equal(once, g.Kind);
        ReliefBrush.Stroke(g, new List<(double, double)> { (0.5, 0.5) }, 400, brush with { Density = 0.7 });
        Assert.True(Count(g, wood) > once.Count(k => k == wood));
        Assert.All(Enumerable.Range(0, once.Length).Where(i => once[i] == wood), i => Assert.Equal(wood, g.Kind[i]));
    }

    [Fact]
    public void Fill_paints_the_patch_of_like_ground_up_to_other_types()
    {
        var g = new ReliefGrid(40, 40);
        byte road = GroundKinds.Of("road")!.Value, grass = GroundKinds.Of("grass")!.Value;
        for (int y = 0; y < g.Rows; y++) g.Kind[y * g.Cols + 20] = road;
        var box = ReliefBrush.Fill(g, 0.1, 0.5, grass, 1);
        Assert.Equal(new CellBox(0, 0, 19, 39), box);
        Assert.Equal(20 * 40, Count(g, grass));
        Assert.Equal(40, Count(g, road));
        Assert.True(ReliefBrush.Fill(g, 0.1, 0.5, grass, 1).Empty);
        ReliefBrush.Fill(g, 0.9, 0.5, grass, 1);
        Assert.Equal(39 * 40, Count(g, grass));
    }

    [Fact]
    public void A_road_across_water_is_a_bridge_until_water_is_painted_back()
    {
        var g = new ReliefGrid(40, 40);
        for (int y = 0; y < g.Rows; y++)
            for (int x = 18; x <= 22; x++) g.Kind[y * g.Cols + x] = GroundKinds.Water;
        var road = new Brush(BrushMode.Paint, 0, 1, GroundKinds.Road);
        ReliefBrush.Stroke(g, new List<(double, double)> { (0.1, 0.5), (0.9, 0.5) }, 2, road);
        Assert.Equal(GroundKinds.Bridge, g.KindAt(0.5, 0.5));
        Assert.Equal(GroundKinds.Road, g.KindAt(0.2, 0.5));
        Assert.Equal(GroundKinds.Water, g.KindAt(0.5, 0.2));
        ReliefBrush.Stroke(g, new List<(double, double)> { (0.5, 0.5) }, 2, road);
        Assert.Equal(GroundKinds.Bridge, g.KindAt(0.5, 0.5));
        ReliefBrush.Dab(g, 0.5, 0.5, 2, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Water));
        Assert.Equal(GroundKinds.Water, g.KindAt(0.5, 0.5));
        Assert.False(ReliefBrush.Fill(g, 0.5, 0.2, GroundKinds.Road, 1).Empty);
        Assert.Equal(5 * 40, Count(g, GroundKinds.Bridge));
        Assert.Equal(GroundKinds.Road, GroundKinds.BrushOf(GroundKinds.Bridge));
        Assert.DoesNotContain(GroundKinds.Bridge, GroundKinds.Brushes);
        Assert.DoesNotContain(GroundKinds.Road, GroundKinds.Brushes);
    }

    [Fact]
    public void Fill_on_bare_ground_covers_the_whole_sheet()
    {
        var g = new ReliefGrid(30, 20);
        ReliefBrush.Fill(g, 0.5, 0.5, GroundKinds.Of("field")!.Value, 1);
        Assert.All(g.Kind, k => Assert.Equal(GroundKinds.Of("field")!.Value, k));
    }

    static List<(double, double)> Cells(ReliefGrid g, params (double x, double y)[] corners) =>
        corners.Select(c => (c.x / (g.Cols - 1), c.y / (g.Rows - 1))).ToList();

    [Fact]
    public void A_shape_paints_every_cell_inside_it_and_on_its_edges_and_nothing_else()
    {
        var g = new ReliefGrid(40, 40);
        byte field = GroundKinds.Of("field")!.Value;
        var box = ReliefBrush.Shape(g, Cells(g, (2, 3), (5, 3), (5, 6), (2, 6)), field, 1);
        Assert.Equal(new CellBox(2, 3, 5, 6), box);
        Assert.Equal(16, Count(g, field));
        Assert.True(ReliefBrush.Shape(g, Cells(g, (2, 3), (5, 3), (5, 6), (2, 6)), field, 1).Empty);
        Assert.True(ReliefBrush.Shape(g, Cells(g, (2, 3), (5, 3)), field, 1).Empty);
        Assert.True(ReliefBrush.Shape(g, Cells(g, (8, 3), (12, 3), (10, 3)), field, 1).Empty);
        ReliefBrush.Shape(g, Cells(g, (-10, -10), (50, -10), (50, 50), (-10, 50)), field, 1);
        Assert.All(g.Kind, k => Assert.Equal(field, k));
    }

    [Fact]
    public void A_turned_shape_paints_its_own_outline_and_a_notched_polygon_leaves_its_notch()
    {
        var g = new ReliefGrid(41, 41);
        byte wood = GroundKinds.Of("wood")!.Value;
        ReliefBrush.Shape(g, Cells(g, (20, 4), (36, 20), (20, 36), (4, 20)), wood, 1);
        Assert.Equal(wood, g.Kind[20 * 41 + 20]);
        Assert.Equal(wood, g.Kind[20 * 41 + 5]);
        Assert.Equal(GroundKinds.None, g.Kind[5 * 41 + 5]);
        Assert.Equal(GroundKinds.None, g.Kind[35 * 41 + 35]);
        Assert.InRange(Count(g, wood), 16 * 16 * 2 * 0.95, 16 * 16 * 2 * 1.1);
        var h = new ReliefGrid(41, 41);
        ReliefBrush.Shape(h, Cells(h, (0, 0), (40, 0), (40, 40), (20, 10), (0, 40)), wood, 1);
        Assert.Equal(wood, h.Kind[5 * 41 + 20]);
        Assert.Equal(GroundKinds.None, h.Kind[30 * 41 + 20]);
        Assert.Equal(wood, h.Kind[30 * 41 + 2]);
    }

    [Fact]
    public void A_shape_drawn_on_a_turned_sheet_lands_where_it_was_drawn()
    {
        var s = Sheet("s1", 10, -5, 40, 40, rot: 63);
        var g = new ReliefGrid(41, 41);
        byte field = GroundKinds.Of("field")!.Value;
        var world = new[] { (0.25, 0.25), (0.75, 0.25), (0.75, 0.75), (0.25, 0.75) }.Select(c => Ground.FromUv(s, c.Item1, c.Item2)).ToList();
        ReliefBrush.Shape(g, world.Select(p => Ground.UvOf(s, p)).ToList(), field, 1);
        Assert.Equal(21 * 21, Count(g, field));
        Assert.Equal(field, g.KindAt(0.5, 0.5));
        Assert.Equal(GroundKinds.None, g.KindAt(0.2, 0.5));
        var beyond = Ground.UvOf(s, Ground.FromUv(s, 1.5, -0.5));
        Assert.Equal(1.5, beyond.u, 9);
        Assert.Equal(-0.5, beyond.v, 9);
        Assert.Null(Ground.Uv(s, Ground.FromUv(s, 1.5, -0.5)));
    }

    [Fact]
    public void A_shape_keeps_the_paint_rules_bridge_density_and_rubbing_out()
    {
        var g = new ReliefGrid(40, 40);
        for (int y = 0; y < g.Rows; y++)
            for (int x = 18; x <= 22; x++) g.Kind[y * g.Cols + x] = GroundKinds.Water;
        ReliefBrush.Shape(g, Cells(g, (5, 10), (35, 10), (35, 12), (5, 12)), GroundKinds.Road, 1);
        Assert.Equal(5 * 3, Count(g, GroundKinds.Bridge));
        Assert.Equal(26 * 3, Count(g, GroundKinds.Road));
        ReliefBrush.Shape(g, Cells(g, (0, 0), (39, 0), (39, 39), (0, 39)), GroundKinds.None, 1);
        Assert.All(g.Kind, k => Assert.Equal(GroundKinds.None, k));
        var big = new ReliefGrid(201, 201);
        byte rock = GroundKinds.Of("rock")!.Value;
        ReliefBrush.Shape(big, Cells(big, (0, 0), (200, 0), (200, 200), (0, 200)), rock, 0.3);
        Assert.InRange(Count(big, rock) / (double)big.Kind.Length, 0.2, 0.4);
    }

    [Fact]
    public void Every_map_style_colours_every_ground_type_and_unknown_styles_read_as_the_survey()
    {
        Assert.Equal(MapStyles.Survey, MapStyles.Of(null));
        Assert.Equal(MapStyles.Survey, MapStyles.Of("baroque"));
        Assert.Equal(MapStyles.Modern, MapStyles.Of(" Modern "));
        Assert.Equal(MapStyles.Staff, MapStyles.Of("staff"));
        Assert.Equal(3, MapStyles.Index(MapStyles.Staff));
        Assert.Equal(MapStyles.Medieval, MapStyles.Of("Medieval"));
        Assert.Equal(4, MapStyles.Index(MapStyles.Medieval));
        Assert.Equal("#C5C1AB", GroundKinds.Color(GroundKinds.Of("field")!.Value, MapStyles.Staff));
        Assert.Equal(MapStyles.All.Count, MapStyles.ShaderOrder.Distinct().Count());
        foreach (var (id, _) in MapStyles.All)
            for (byte k = 1; k < GroundKinds.All.Count; k++)
                Assert.Matches("^#[0-9A-F]{6}$", GroundKinds.Color(k, id));
        Assert.Equal(GroundKinds.All[3].Color, GroundKinds.Color(3, MapStyles.Survey));
        Assert.NotEqual(GroundKinds.Color(6, MapStyles.Ancient), GroundKinds.Color(6, MapStyles.Modern));
    }

    const double DeepChroma = 15;

    static (double L, double C) Lch(string hex)
    {
        double Linear(int i)
        {
            double c = Convert.ToInt32(hex.Substring(1 + 2 * i, 2), 16) / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        double r = Linear(0), g = Linear(1), b = Linear(2);
        static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16 / 116.0;
        double fx = F((0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047), fy = F(0.2126 * r + 0.7152 * g + 0.0722 * b), fz = F((0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883);
        return (116 * fy - 16, Math.Sqrt(Math.Pow(500 * (fx - fy), 2) + Math.Pow(200 * (fy - fz), 2)));
    }

    [Fact]
    public void The_medieval_map_is_darker_than_the_survey_by_deep_colour_not_by_grey()
    {
        foreach (var name in new[] { "grass", "field", "wood", "water" })
        {
            byte kind = GroundKinds.Of(name)!.Value;
            var survey = Lch(GroundKinds.Color(kind, MapStyles.Survey));
            var medieval = Lch(GroundKinds.Color(kind, MapStyles.Medieval));
            Assert.True(medieval.L < survey.L, $"{name} is darker on the medieval map");
            Assert.True(medieval.C >= DeepChroma, $"{name} keeps its colour on the medieval map, chroma {medieval.C:0}");
        }
    }

    [Fact]
    public void Border_distances_grow_away_from_where_ground_types_meet()
    {
        var g = new ReliefGrid(20, 4);
        Assert.All(GroundEdges.Distances(g), d => Assert.Equal(GroundEdges.Far, d));
        for (int y = 0; y < g.Rows; y++)
            for (int x = 10; x < g.Cols; x++) g.Kind[y * g.Cols + x] = GroundKinds.Of("water")!.Value;
        var d = GroundEdges.Distances(g);
        Assert.Equal(GroundEdges.StepsPerCell / 2, d[1 * g.Cols + 10]);
        Assert.Equal(GroundEdges.StepsPerCell / 2, d[1 * g.Cols + 9]);
        Assert.Equal(GroundEdges.StepsPerCell * 5 / 2, d[1 * g.Cols + 12]);
        Assert.True(d[1 * g.Cols + 19] > d[1 * g.Cols + 15]);
    }

    [Fact]
    public void Contours_step_in_round_heights_and_in_real_units_once_the_map_is_calibrated()
    {
        Assert.Equal(0, Contours.Interval(0));
        Assert.Equal(2, Contours.Interval(17));
        Assert.Equal(50, Contours.Interval(390));
        var plain = Contours.Plan(19.5, 1, new Calibration())!;
        Assert.Equal(2, plain.Step);
        Assert.False(plain.Numbered);
        var metres = Contours.Plan(19.5, 1, new Calibration { UnitsPerMeter = 0.05 })!;
        Assert.Equal(50, metres.Every);
        Assert.Equal(2.5, metres.Step, 9);
        Assert.Equal("m", metres.Unit);
        Assert.Equal(5, Contours.Plan(39, 2, new Calibration { UnitsPerMeter = 0.05 })!.Step, 9);
        Assert.Null(Contours.Plan(19.5, 0, new Calibration()));
        Assert.Null(Contours.Plan(0, 1, new Calibration()));
    }

    [Fact]
    public void A_chosen_contour_interval_is_kept_in_the_scenario_unit_and_bounded()
    {
        var yards = new Calibration { UnitsPerMeter = 0.05, Units = Calibration.Yards };
        var plan = Contours.Plan(19.5, 1, yards, 10)!;
        Assert.Equal(10, plan.Every);
        Assert.Equal("yd", plan.Unit);
        Assert.Equal(10 * 0.9144 * 0.05, plan.Step, 9);
        Assert.Equal(Contours.Choices[0], Contours.Plan(19.5, 1, yards, 1e-9)!.Every);
        Assert.Equal(Contours.Choices[^1], Contours.Plan(19.5, 1, yards, 1e9)!.Every);
        Assert.Equal(Contours.Plan(19.5, 1, yards)!.Every, Contours.Plan(19.5, 1, yards, double.NaN)!.Every);
        Assert.False(Contours.Plan(19.5, 1, new Calibration(), 10)!.Numbered);
        Assert.Equal(2, Contours.Plan(19.5, 1, new Calibration(), 10)!.Step);
        var look = new Lighting { ContourEvery = 25 };
        Assert.Equal(25, KTable.Core.Json.Clone(look).ContourEvery);
        Assert.DoesNotContain("ontourEvery", KTable.Core.Json.Serialize(new Lighting()));
        Assert.Contains("ontourEvery", KTable.Core.Json.Serialize(look));
    }

    [Fact]
    public void A_stroke_lays_its_salt_and_levels_with_the_kind_and_a_repaint_changes_the_salt_alone()
    {
        var g = new ReliefGrid(40, 40);
        byte grass = GroundKinds.Of("grass")!.Value;
        ReliefBrush.Dab(g, 0.5, 0.5, 6, new Brush(BrushMode.Paint, 0, 1, grass, Salt: 17, Detail: 0x52));
        int mid = 20 * 40 + 20;
        Assert.Equal(grass, g.Kind[mid]);
        Assert.Equal(17, g.Salt[mid]);
        Assert.Equal(0x52, g.Detail[mid]);
        Assert.Equal(0, g.Salt[0]);
        var box = ReliefBrush.Fill(g, 0.5, 0.5, new Brush(BrushMode.Paint, 0, 1, grass, Salt: 99, Detail: 0x00));
        Assert.False(box.Empty);
        Assert.Equal(grass, g.Kind[mid]);
        Assert.Equal(99, g.Salt[mid]);
        Assert.Equal(0, g.Detail[mid]);
        ReliefBrush.Dab(g, 0.5, 0.5, 2, new Brush(BrushMode.Paint, 0, 1, GroundKinds.None, Salt: 5, Detail: 0x11));
        Assert.Equal(GroundKinds.None, g.Kind[mid]);
        Assert.Equal(0, g.Salt[mid]);
        Assert.Equal(0, g.Detail[mid]);
    }

    [Fact]
    public void Salt_and_levels_round_trip_in_chunks_and_a_header_without_them_loads_each_kind_at_its_default_levels()
    {
        var g = Slope(130, 70, 0.1f);
        var plain = ReliefFiles.Save(_dir, g);
        g.Kind[7] = GroundKinds.Of("wood")!.Value;
        g.Salt[7] = 200;
        g.Detail[7] = 0x3C;
        var (sha, written) = ReliefFiles.Save(_dir, g);
        Assert.NotEqual(plain.sha, sha);
        var index = ReliefFiles.LoadIndex(Path.Combine(_dir, ReliefFiles.HeaderRel(sha)));
        Assert.NotNull(index.Seeds);
        Assert.NotNull(index.Details);
        var back = ReliefFiles.Load(index, rel => Path.Combine(_dir, rel));
        Assert.Equal(g.Salt, back.Salt);
        Assert.Equal(g.Detail, back.Detail);
        Assert.All(ReliefFiles.Files(sha, index), rel => Assert.True(File.Exists(Path.Combine(_dir, rel)), rel));
        var old = ReliefFiles.LoadIndex(Path.Combine(_dir, ReliefFiles.HeaderRel(plain.sha)));
        Assert.Null(old.Seeds);
        Assert.DoesNotContain("seeds", File.ReadAllText(Path.Combine(_dir, ReliefFiles.HeaderRel(plain.sha))));
        var unseeded = ReliefFiles.Load(old, rel => Path.Combine(_dir, rel));
        Assert.All(unseeded.Salt, s => Assert.Equal(0, s));
        Assert.All(Enumerable.Range(0, unseeded.Detail.Length), i => Assert.Equal(GroundKinds.DefaultLevels(unseeded.Kind[i]), unseeded.Detail[i]));
        Assert.Equal(GroundKinds.Levels(50, 0), GroundKinds.DefaultLevels(GroundKinds.Road));
        Assert.Equal(0, GroundKinds.DefaultLevels(GroundKinds.Water));
    }

    [Fact]
    public void A_town_keeps_the_roads_under_it_and_lays_nothing_on_water_and_its_distance_field_grows_away_from_it()
    {
        Assert.Equal(GroundKinds.Road, GroundKinds.Laid(GroundKinds.Road, GroundKinds.Town));
        Assert.Equal(GroundKinds.Bridge, GroundKinds.Laid(GroundKinds.Bridge, GroundKinds.Town));
        Assert.Equal(GroundKinds.Water, GroundKinds.Laid(GroundKinds.Water, GroundKinds.Town));
        Assert.Equal(GroundKinds.Town, GroundKinds.Laid(GroundKinds.Of("grass")!.Value, GroundKinds.Town));
        Assert.Equal(GroundKinds.Road, GroundKinds.Laid(GroundKinds.Town, GroundKinds.Road));
        var r = new ReliefGrid(8, 8);
        ReliefBrush.Shape(r, [(0, 0.4), (1, 0.4), (1, 0.6), (0, 0.6)], new Brush(BrushMode.Paint, 0, 1, GroundKinds.Road, Salt: 3, Detail: GroundKinds.Levels(100, 0)));
        ReliefBrush.Shape(r, [(0, 0), (1, 0), (1, 1), (0, 1)], new Brush(BrushMode.Paint, 0, 1, GroundKinds.Town, Salt: 5, Detail: GroundKinds.Levels(20, 0)));
        Assert.Equal(GroundKinds.Road, r.Kind[3 * 8 + 3]);
        Assert.Equal(GroundKinds.Levels(100, 0), r.Detail[3 * 8 + 3]);
        Assert.Equal(3, r.Salt[3 * 8 + 3]);
        Assert.Equal(GroundKinds.Town, r.Kind[1 * 8 + 3]);
        Assert.DoesNotContain(GroundKinds.Town, GroundKinds.Brushes);
        Assert.Equal(new[] { "Houses", "Walls" }, GroundKinds.Parameters(GroundKinds.Town).Select(p => p.Name));
        var g = new ReliefGrid(64, 64);
        for (int y = 20; y < 30; y++)
            for (int x = 20; x < 30; x++) g.Kind[y * 64 + x] = x == 24 ? GroundKinds.Road : GroundKinds.Town;
        g.Kind[5 * 64 + 5] = GroundKinds.Water;
        var fields = GroundEdges.Derive(g.Cols, g.Rows, g.Kind, g.Hold);
        int At(int x, int y, int channel) => fields[(y * 64 + x) * GroundEdges.Channels + channel];
        Assert.True(At(10, 5, 1) > At(6, 5, 1) && At(6, 5, 1) > 0, "the water field grows away from the water");
        Assert.Equal(GroundEdges.Distances(g)[25 * 64 + 25], At(25, 25, 0));
    }

    [Fact]
    public void A_bridge_is_no_edge_of_its_road()
    {
        var g = new ReliefGrid(64, 64);
        for (int y = 0; y < 64; y++)
            for (int x = 20; x < 23; x++) g.Kind[y * 64 + x] = y is 30 or 31 ? GroundKinds.Bridge : GroundKinds.Road;
        var edges = GroundEdges.Distances(g);
        Assert.Equal(edges[10 * 64 + 21], edges[30 * 64 + 21]);
    }

    [Fact]
    public void A_road_goes_round_rock_and_crosses_a_river_where_it_is_narrow_and_a_river_runs_down_to_water()
    {
        const int n = 40;
        var g = new ReliefGrid(n, n);
        var h = g.H;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                g.Kind[i] = GroundKinds.Of("grass")!.Value;
                if (x >= 18 && x <= 22 && y >= 5 && y <= 27) g.Kind[i] = GroundKinds.Of("rock")!.Value;
                if (x < 20 ? y >= 30 && y <= 32 : y >= 28 && y <= 34) g.Kind[i] = GroundKinds.Water;
                h[i] = 0.5f * (n - 1 - y) / (n - 1);
            }
        (int x, int y) CellOf((double u, double v) p) => ((int)Math.Round(p.u * (n - 1)), (int)Math.Round(p.v * (n - 1)));
        static HashSet<(int x, int y)> Trodden(List<(int x, int y)> corners)
        {
            var cells = new HashSet<(int x, int y)>();
            for (int i = 1; i < corners.Count; i++)
            {
                int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(Math.Pow(corners[i].x - corners[i - 1].x, 2) + Math.Pow(corners[i].y - corners[i - 1].y, 2)) * 2));
                for (int s = 0; s <= steps; s++)
                {
                    double f = (double)s / steps;
                    cells.Add(((int)Math.Round(corners[i - 1].x + (corners[i].x - corners[i - 1].x) * f), (int)Math.Round(corners[i - 1].y + (corners[i].y - corners[i - 1].y) * f)));
                }
            }
            return cells;
        }
        var road = Trodden(GroundRoute.Road(g, h, 1, [(0.25, 0.5), (0.75, 0.5)]).Select(CellOf).ToList());
        Assert.True(road.Count > 21, "the road goes round");
        Assert.DoesNotContain(road, c => g.Kind[c.y * n + c.x] != GroundKinds.Of("grass"));
        var crossing = Trodden(GroundRoute.Road(g, h, 1, [(0.6, 0.65), (0.6, 0.95)]).Select(CellOf).ToList());
        var wet = crossing.Where(c => g.Kind[c.y * n + c.x] == GroundKinds.Water).ToList();
        Assert.InRange(wet.Count, 1, 6);
        Assert.True(wet.All(c => c.x < 20), "crossed where the river is narrow, not at " + string.Join(" ", wet.Select(c => $"{c.x},{c.y}")) + " along " + string.Join(" ", GroundRoute.Road(g, h, 1, [(0.6, 0.65), (0.6, 0.95)]).Select(CellOf).Select(c => $"{c.x},{c.y}")));
        var river = GroundRoute.River(g, h, (0.3, 0.1), out var pond, 0.01);
        var mouth = CellOf(river[^1]);
        Assert.Equal(GroundKinds.Water, g.Kind[mouth.y * n + mouth.x]);
        Assert.Empty(pond);
        Assert.True(GroundRoute.RiverRadius(2, 5000) > GroundRoute.RiverRadius(2, 0), "a river widens as it runs");
        for (int y = 10; y <= 14; y++)
            for (int x = 30; x <= 34; x++) h[y * n + x] -= 0.1f;
        GroundRoute.River(g, h, (0.8, 0.15), out pond, 0.01);
        Assert.Contains(12 * n + 32, pond);
        Assert.DoesNotContain(8 * n + 32, pond);
        var laid = GroundRoute.Lay(g, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Water), [(0.8, 0.15)], 1, 50, 100);
        Assert.False(laid.Empty);
        Assert.Equal(GroundKinds.Water, g.Kind[12 * n + 32]);
        Assert.Equal(GroundKinds.Water, g.Kind[6 * n + 31]);
        var road2 = GroundRoute.Lay(g, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Road, Detail: GroundKinds.Levels(50, 0)), [(0.1, 0.1), (0.4, 0.1)], 1, 50, 100);
        Assert.False(road2.Empty);
        Assert.Equal(GroundKinds.Road, g.Kind[4 * n + 10]);
    }

    [Fact]
    public void A_square_brush_paints_its_corners_and_a_diamond_only_its_points()
    {
        byte Corner(BrushTip tip, int dx, int dy)
        {
            var g = new ReliefGrid(41, 41);
            ReliefBrush.Dab(g, 0.5, 0.5, 10, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Water, Tip: tip));
            return g.Kind[(20 + dy) * 41 + 20 + dx];
        }
        Assert.Equal((GroundKinds.Water, GroundKinds.None, GroundKinds.None), (Corner(BrushTip.Square, 7, 7), Corner(BrushTip.Round, 7, 7), Corner(BrushTip.Diamond, 7, 7)));
        Assert.Equal((GroundKinds.Water, GroundKinds.Water, GroundKinds.Water), (Corner(BrushTip.Square, 8, 0), Corner(BrushTip.Round, 8, 0), Corner(BrushTip.Diamond, 8, 0)));
        Assert.Equal((GroundKinds.Water, GroundKinds.Water, GroundKinds.None), (Corner(BrushTip.Square, 5, 5), Corner(BrushTip.Round, 5, 5), Corner(BrushTip.Diamond, 5, 5)));
        Assert.Equal(BrushTip.Round, ReliefBrush.TipOf("no such tip"));
    }

    [Fact]
    public void A_painted_river_on_level_ground_runs_to_the_sea_or_out_of_the_sheet()
    {
        const int n = 48;
        var h = new float[n * n];
        var kinds = new byte[n * n];
        Array.Fill(kinds, GroundKinds.Grass);
        for (int x = 0; x < n; x++)
            for (int y = 20; y < 23; y++) kinds[y * n + x] = GroundKinds.Water;
        var leaving = GroundStreams.Flow(n, n, h, kinds, 30, 1000);
        Assert.Equal(GroundStreams.Flows, leaving.Current[21 * n + 24]);
        for (int y = 15; y < 28; y++)
            for (int x = 0; x < 4; x++) kinds[y * n + x] = GroundStreams.SeaWater;
        var toSea = GroundStreams.Flow(n, n, h, kinds, 30, 1000);
        Assert.Equal((GroundStreams.Flows, GroundStreams.Headings / 2), (toSea.Current[21 * n + 24], toSea.Heading[21 * n + 24]));
        for (int i = 0; i < kinds.Length; i++) kinds[i] = GroundKinds.Grass;
        for (int x = 10; x < 30; x++) kinds[21 * n + x] = GroundKinds.Water;
        Assert.Equal(GroundStreams.Still, GroundStreams.Flow(n, n, h, kinds, 30, 1000).Current[21 * n + 20]);
    }

    [Fact]
    public void A_river_painted_across_level_ground_runs_the_way_the_brush_went()
    {
        byte Heading(double from, double to)
        {
            var g = new ReliefGrid(49, 49);
            ReliefBrush.Stroke(g, [(from, 0.5), (0.5, 0.52), (to, 0.5)], 1.6, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Water));
            var flow = GroundStreams.Flow(g.Cols, g.Rows, g.H, GroundStreams.Waters(g), 30, 1000);
            Assert.Equal(GroundStreams.Flows, flow.Current[24 * 49 + 20]);
            return flow.Heading[24 * 49 + 20];
        }
        Assert.Equal(0, Heading(0, 1));
        Assert.Equal(GroundStreams.Headings / 2, Heading(1, 0));
        var sea = new ReliefGrid(9, 9);
        ReliefBrush.Stroke(sea, [(0, 0.5), (1, 0.5)], 1.6, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Water, Detail: GroundKinds.SeaLevels));
        Assert.All(sea.Detail, d => Assert.Equal(0, GroundKinds.FlowOf(d)));
    }

    [Theory]
    [InlineData(0.1, 0.2, 0.9, 0.7)]
    [InlineData(0.9, 0.7, 0.1, 0.2)]
    public void A_river_cut_into_level_ground_runs_one_way_from_the_first_end_drawn_to_the_last(double u0, double v0, double u1, double v1)
    {
        const double Width = 150, UnitsPerMetre = 0.0314;
        const int Cells = 1025;
        var g = new ReliefGrid(Cells, Cells);
        Array.Fill(g.Kind, GroundKinds.Earth);
        ReliefBrush.Band(g, [(u0, v0), (u1, v1)], 4.5, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Water));
        var cut = Earthworks.Shaped(g, [], Width, Width, UnitsPerMetre, Width);
        Assert.True(cut.H.Max() - cut.H.Min() > 0);
        var flow = GroundStreams.Flow(cut.Cols, cut.Rows, cut.H, GroundStreams.Waters(cut), Width / (Cells - 1) / UnitsPerMetre, Width / UnitsPerMetre, cut.Lies);
        double toward = Math.Atan2(v1 - v0, u1 - u0);
        var runs = Enumerable.Range(0, flow.Current.Length).Where(i => flow.Current[i] > GroundStreams.Still && Near(i)).ToList();
        Assert.NotEmpty(runs);
        Assert.All(runs, i => Assert.True(Math.Cos(flow.Heading[i] * 2 * Math.PI / GroundStreams.Headings - toward) > 0.9));

        bool Near(int i)
        {
            double along = ((i % Cells / (Cells - 1.0) - u0) * (u1 - u0) + (i / Cells / (Cells - 1.0) - v0) * (v1 - v0)) / ((u1 - u0) * (u1 - u0) + (v1 - v0) * (v1 - v0));
            return along is > 0.05 and < 0.95;
        }
    }

    [Fact]
    public void Streams_gather_down_a_valley_and_a_pit_drains_out()
    {
        const int n = 64;
        var h = new float[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++) h[y * n + x] = 0.3f * x / 63 + 0.2f * Math.Abs(y - 32) / 32f;
        for (int y = 2; y < 6; y++)
            for (int x = 50; x < 54; x++) h[y * n + x] = 0.01f;
        var kinds = new byte[n * n];
        Array.Fill(kinds, GroundKinds.Of("grass")!.Value);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < 3; x++) kinds[y * n + x] = GroundKinds.Water;
        var flow = GroundStreams.Flow(n, n, h, kinds, 50, 1000);
        var (order, direction, node) = (flow.Order, flow.Direction, flow.Node);
        Assert.Equal(0, order[32 * n + 1]);
        Assert.Equal(GroundStreams.Still, flow.Current[32 * n + 1]);
        Assert.Equal(GroundStreams.NoFlow, direction[32 * n + 1]);
        Assert.Equal(4, direction[32 * n + 3]);
        Assert.All(node, p => Assert.True(Math.Abs(p.x) <= 0.45f && Math.Abs(p.y) <= 0.45f, "a stream node stays in its cell"));
        Assert.Equal(4, (int)GroundStreams.Packed(4, (0, 0)) & 15);
        Assert.True(order[32 * n + 5] >= 2, "the valley floor near the mouth carries a brook or more");
        Assert.Equal(0, order[32 * n + 61]);
        Assert.Equal(0, order[5 * n + 30]);
        Assert.Equal(4, direction[32 * n + 20]);
        Assert.True(direction[3 * n + 51] != GroundStreams.NoFlow, "the pit is filled and drains");
        Assert.All(Enumerable.Range(0, n * n).Where(i => order[i] > 0 && i % n > 2 && i % n < n - 1 && i / n > 0 && i / n < n - 1), i => Assert.NotEqual(GroundStreams.NoFlow, direction[i]));
    }

    [Fact]
    public void Painted_water_runs_downhill_where_it_is_narrow_and_marks_its_rapids_and_falls()
    {
        const int n = 64;
        var h = new float[n * n];
        var drops = new float[n];
        for (int x = 1; x < n; x++) drops[x] = drops[x - 1] + (x >= 40 && x < 50 ? 0.0003f : 0.0001f) + (x == 52 ? 0.006f : 0);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++) h[y * n + x] = 1 - drops[x];
        var kinds = new byte[n * n];
        Array.Fill(kinds, GroundKinds.Of("grass")!.Value);
        for (int y = 30; y < 33; y++)
            for (int x = 0; x < n; x++) kinds[y * n + x] = GroundKinds.Water;
        for (int y = 5; y < 20; y++)
            for (int x = 5; x < 25; x++) kinds[y * n + x] = GroundKinds.Water;
        var flow = GroundStreams.Flow(n, n, h, kinds, 10, 1000);
        Assert.Equal(GroundStreams.Flows, flow.Current[31 * n + 20]);
        Assert.Equal(0, flow.Heading[31 * n + 20]);
        Assert.Equal(GroundStreams.Rapids, flow.Current[31 * n + 45]);
        Assert.Equal(GroundStreams.Fall, flow.Current[31 * n + 51]);
        Assert.Equal(GroundStreams.Still, flow.Current[12 * n + 15]);
        Assert.Equal(GroundStreams.Still, flow.Current[40 * n + 15]);
        Assert.Equal(GroundStreams.NoFlow, flow.Direction[31 * n + 20]);
        Assert.Equal(0, flow.Order[31 * n + 20]);
        int code = (int)GroundStreams.Packed(flow, 31 * n + 45);
        Assert.Equal(GroundStreams.NoFlow, code & 15);
        Assert.Equal(GroundStreams.Rapids, code >> 9 & 3);
        Assert.NotEqual(0, code >> 14 & 1);
        Assert.Equal((int)GroundStreams.Packed(flow.Direction[40 * n + 15], flow.Node[40 * n + 15]), (int)GroundStreams.Packed(flow, 40 * n + 15));
    }

    [Fact]
    public void Each_kind_names_its_own_parameters_and_their_levels_fit_a_byte()
    {
        byte field = GroundKinds.Of("field")!.Value, wood = GroundKinds.Of("wood")!.Value;
        Assert.Empty(GroundKinds.Parameters(field));
        Assert.Equal(new[] { "Trees" }, GroundKinds.Parameters(wood).Select(p => p.Name));
        Assert.Equal(new[] { "Road" }, GroundKinds.Parameters(GroundKinds.Road).Select(p => p.Name));
        Assert.Equal(new[] { "Road" }, GroundKinds.Parameters(GroundKinds.Bridge).Select(p => p.Name));
        Assert.Empty(GroundKinds.Parameters(GroundKinds.Water));
        Assert.Null(GroundKinds.Parameter(field, "plots"));
        Assert.NotNull(GroundKinds.Parameter(wood, "trees"));
        Assert.Null(GroundKinds.Parameter(wood, "plots"));
        Assert.Null(GroundKinds.Parameter(GroundKinds.Road, "trees"));
        Assert.Equal((100, 0), GroundKinds.LevelsOf(GroundKinds.Levels(100, 0)));
        Assert.Equal((0, 100), GroundKinds.LevelsOf(GroundKinds.Levels(0, 100)));
        var (first, second) = GroundKinds.LevelsOf(GroundKinds.Levels(40, 15));
        Assert.InRange(first, 37, 43);
        Assert.InRange(second, 12, 18);
        Assert.Equal(0, GroundKinds.Levels(-5, 0));
    }

    [Fact]
    public void Blurred_heights_keep_flat_ground_soften_a_step_and_hold_the_mean()
    {
        var flat = new ReliefGrid(30, 20);
        Array.Fill(flat.H, 2.5f);
        Assert.All(GroundHeights.Blurred(flat, 3), h => Assert.Equal(2.5f, h, 5));
        var step = new ReliefGrid(40, 10);
        for (int y = 0; y < 10; y++)
            for (int x = 20; x < 40; x++) step.H[y * 40 + x] = 1;
        Assert.Equal(step.H, GroundHeights.Blurred(step, 0));
        var soft = GroundHeights.Blurred(step, 2);
        for (int x = 1; x < 40; x++) Assert.True(soft[5 * 40 + x] >= soft[5 * 40 + x - 1], "rises across the step");
        Assert.Equal(0, soft[5 * 40 + 10], 5);
        Assert.Equal(1, soft[5 * 40 + 30], 5);
        Assert.InRange(soft[5 * 40 + 19], 0.3f, 0.5f);
        Assert.InRange(soft[5 * 40 + 20], 0.5f, 0.7f);
        Assert.Equal(step.H.Sum(), soft.Sum(), 3);
    }

    [Fact]
    public void Heights_read_in_roman_numerals_for_the_ancient_style_only_when_whole()
    {
        Assert.Equal("CCL", Roman.Of(250));
        Assert.Equal("MCMXCIV", Roman.Of(1994));
        Assert.Equal("XLIX", Roman.Of(49));
        Assert.Null(Roman.Of(2.5));
        Assert.Null(Roman.Of(0));
        Assert.Null(Roman.Of(4000));
    }

    static ReliefGrid Country()
    {
        var g = new ReliefGrid(160, 120);
        byte water = GroundKinds.Of("water")!.Value, field = GroundKinds.Of("field")!.Value;
        for (int y = 0; y < g.Rows; y++)
            for (int x = 0; x < g.Cols; x++)
            {
                int i = y * g.Cols + x;
                g.H[i] = (float)(Math.Sin(x * 0.11) * 3 + Math.Cos(y * 0.07) * 2 + (x * y) % 7 * 0.1);
                g.Kind[i] = y == 60 || x == 80 ? GroundKinds.Road : x > 100 && y < 30 ? GroundKinds.Town : x < 20 && y > 90 ? water : field;
                g.Salt[i] = (byte)(i % 251);
                g.Detail[i] = (byte)(i % 17);
            }
        return g;
    }

    [Fact]
    public void Edges_derived_in_a_window_match_the_whole_grid_around_the_box()
    {
        var g = Country();
        var fields = GroundEdges.Derive(g.Cols, g.Rows, g.Kind, g.Hold);
        var box = new CellBox(70, 50, 95, 70);
        var changed = (byte[])g.Kind.Clone();
        for (int y = box.Y0; y <= box.Y1; y++)
            for (int x = box.X0; x <= box.X1; x++) changed[y * g.Cols + x] = GroundKinds.Water;
        var wholeFields = GroundEdges.Derive(g.Cols, g.Rows, changed, g.Hold);
        var windowFields = (byte[])fields.Clone();
        GroundEdges.Derive(g.Cols, g.Rows, changed, g.Hold, box, windowFields);
        var touched = box.Grow(GroundEdges.Reach).Clip(g.Cols, g.Rows);
        for (int y = touched.Y0; y <= touched.Y1; y++)
            for (int x = touched.X0; x <= touched.X1; x++)
            {
                int i = y * g.Cols + x;
                for (int ch = 0; ch < GroundEdges.Channels; ch++) Assert.Equal(wholeFields[i * GroundEdges.Channels + ch], windowFields[i * GroundEdges.Channels + ch]);
            }
    }

    [Fact]
    public void Heights_blurred_in_a_window_match_the_whole_grid_around_the_box()
    {
        var g = Country();
        var soft = GroundHeights.Blurred(g, 5);
        var box = new CellBox(30, 40, 60, 55);
        for (int y = box.Y0; y <= box.Y1; y++)
            for (int x = box.X0; x <= box.X1; x++) g.H[y * g.Cols + x] += 4;
        var whole = GroundHeights.Blurred(g, 5);
        GroundHeights.Blurred(g.H, g.Cols, g.Rows, 5, box, soft);
        for (int i = 0; i < soft.Length; i++) Assert.Equal(whole[i], soft[i], 4);
    }

    [Fact]
    public void Ground_made_finer_has_twice_the_cells_each_way_and_is_the_same_ground()
    {
        var g = new ReliefGrid(5, 3);
        for (int i = 0; i < g.H.Length; i++) g.H[i] = i * 0.01f;
        foreach (int i in new[] { 6, 7, 11, 12 }) (g.Kind[i], g.Salt[i], g.Detail[i]) = (GroundKinds.Water, 9, 0x5A);
        var fine = g.Finer();
        Assert.Equal((9, 5), (fine.Cols, fine.Rows));
        for (int y = 0; y < g.Rows; y++)
            for (int x = 0; x < g.Cols; x++) Assert.Equal(g.H[y * g.Cols + x], fine.H[2 * y * fine.Cols + 2 * x], 6);
        Assert.Equal((g.H[0] + g.H[1]) / 2, fine.H[1], 6);
        Assert.Equal((g.H[0] + g.H[1] + g.H[5] + g.H[6]) / 4, fine.H[fine.Cols + 1], 6);
        Assert.Equal((GroundKinds.Water, (byte)9, (byte)0x5A), (fine.Kind[3 * fine.Cols + 3], fine.Salt[3 * fine.Cols + 3], fine.Detail[3 * fine.Cols + 3]));
        Assert.Equal(g.HeightAt(0.37, 0.61), fine.HeightAt(0.37, 0.61), 5);
        Assert.InRange(fine.Kind.Count(k => k == GroundKinds.Water), 8, 16);
    }

    [Fact]
    public void Ground_made_four_times_finer_keeps_a_slanting_painted_edge_slanting_instead_of_cutting_it_into_steps()
    {
        const int Side = 17, Times = 4;
        const byte WoodSalt = 9, WoodDetail = 0x5A, GrassSalt = 3, GrassDetail = 0x11;
        var g = new ReliefGrid(Side, Side);
        for (int y = 0; y < Side; y++)
            for (int x = 0; x < Side; x++)
            {
                bool wood = x > y;
                (g.Kind[y * Side + x], g.Salt[y * Side + x], g.Detail[y * Side + x]) = wood ? (GroundKinds.Wood, WoodSalt, WoodDetail) : (GroundKinds.Grass, GrassSalt, GrassDetail);
            }
        var fine = g.Finer(Times);
        int n = fine.Cols;
        double worst = 0;
        for (int y = Times * 2; y < n - Times * 2; y++)
        {
            int first = Enumerable.Range(0, n).First(x => fine.Kind[y * n + x] == GroundKinds.Wood);
            worst = Math.Max(worst, Math.Abs(first - (y + Times / 2.0)));
        }
        Assert.True(worst <= 1, $"the edge stays within a fine cell of the slant it was drawn on: {worst}");
        for (int i = 0; i < fine.Kind.Length; i++)
            Assert.Equal(fine.Kind[i] == GroundKinds.Wood ? (WoodSalt, WoodDetail) : (GrassSalt, GrassDetail), (fine.Salt[i], fine.Detail[i]));
    }

    [Fact]
    public void A_stream_one_cell_wide_is_still_a_whole_stream_after_the_ground_is_made_four_times_finer()
    {
        const int Side = 17, Times = 4, Row = 8;
        var g = new ReliefGrid(Side, Side);
        Array.Fill(g.Kind, GroundKinds.Grass);
        for (int x = 0; x < Side; x++) g.Kind[Row * Side + x] = GroundKinds.Water;
        var fine = g.Finer(Times);
        int n = fine.Cols;
        for (int x = Times * 2; x < n - Times * 2; x++)
        {
            int wet = Enumerable.Range(0, n).Count(y => fine.Kind[y * n + x] == GroundKinds.Water);
            Assert.InRange(wet, 3, 4);
            Assert.Equal(GroundKinds.Water, fine.Kind[Row * Times * n + x]);
        }
    }

    [Fact]
    public void Ground_made_twice_finer_keeps_a_gently_slanting_painted_edge_smooth_instead_of_cutting_it_into_steps()
    {
        const int Side = 33, Times = 2, Run = 3;
        const byte WoodSalt = 9, WoodDetail = 0x5A, GrassSalt = 3, GrassDetail = 0x11;
        var g = new ReliefGrid(Side, Side);
        for (int y = 0; y < Side; y++)
            for (int x = 0; x < Side; x++)
            {
                bool wood = y * Run > x;
                (g.Kind[y * Side + x], g.Salt[y * Side + x], g.Detail[y * Side + x]) = wood ? (GroundKinds.Wood, WoodSalt, WoodDetail) : (GroundKinds.Grass, GrassSalt, GrassDetail);
            }
        var fine = g.Finer(Times);
        int n = fine.Cols;
        int First(int x) => Enumerable.Range(0, n).First(y => fine.Kind[y * n + x] == GroundKinds.Wood);
        int highest = 0;
        double worst = 0;
        for (int x = Times * 2; x < n - Times * 2; x++)
        {
            highest = Math.Max(highest, First(x + 1) - First(x));
            worst = Math.Max(worst, Math.Abs(First(x) - (x / (double)Run + 1)));
        }
        Assert.True(highest == 1, $"no step of the edge is higher than one fine cell: {highest}");
        Assert.True(worst <= 1, $"the edge stays within a fine cell of the slant it was drawn on: {worst}");
        for (int i = 0; i < fine.Kind.Length; i++)
            Assert.Equal(fine.Kind[i] == GroundKinds.Wood ? (WoodSalt, WoodDetail) : (GrassSalt, GrassDetail), (fine.Salt[i], fine.Detail[i]));
    }

    [Fact]
    public void A_stream_one_cell_wide_is_still_a_whole_stream_after_the_ground_is_made_twice_finer()
    {
        const int Side = 17, Times = 2, Row = 8;
        const byte Salt = 7, Detail = 0x21;
        var g = new ReliefGrid(Side, Side);
        Array.Fill(g.Kind, GroundKinds.Grass);
        for (int x = 0; x < Side; x++) (g.Kind[Row * Side + x], g.Salt[Row * Side + x], g.Detail[Row * Side + x]) = (GroundKinds.Water, Salt, Detail);
        var fine = g.Finer(Times);
        int n = fine.Cols;
        for (int x = Times * 2; x < n - Times * 2; x++)
        {
            Assert.Equal(Times, Enumerable.Range(0, n).Count(y => fine.Kind[y * n + x] == GroundKinds.Water));
            Assert.Equal(GroundKinds.Water, fine.Kind[Row * Times * n + x]);
        }
        for (int i = 0; i < fine.Kind.Length; i++)
            if (fine.Kind[i] == GroundKinds.Water) Assert.Equal((Salt, Detail), (fine.Salt[i], fine.Detail[i]));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void A_stream_the_map_draws_as_dashes_keeps_every_dash_after_the_ground_is_made_finer(int times)
    {
        const int Side = 33, From = 6, Dashes = 8, DashCells = 2, WideEnoughToShow = 4;
        var g = new ReliefGrid(Side, Side);
        Array.Fill(g.Kind, GroundKinds.Grass);
        for (int d = 0; d < Dashes; d++)
            for (int c = 0; c < DashCells; c++) g.Kind[(From + d) * Side + From + d * DashCells + c] = GroundKinds.Water;
        var fine = g.Finer(times);
        int n = fine.Cols;
        for (int d = 0; d < Dashes; d++)
        {
            int y = (From + d) * times, x = (From + d * DashCells) * times + times / 2, wet = 0;
            for (int j = -times; j <= times; j++)
                for (int i = -times; i <= times; i++)
                    if (fine.Kind[(y + j) * n + x + i] == GroundKinds.Water) wet++;
            Assert.True(wet >= WideEnoughToShow, $"dash {d} keeps {wet} cells of water");
        }
    }

    [Fact]
    public void A_bump_one_cell_wide_on_a_painted_edge_widens_along_the_edge_and_not_outward()
    {
        const int Side = 9, Times = 2, Edge = 4, Bump = 8;
        var g = new ReliefGrid(Side, Side);
        for (int i = 0; i < g.Kind.Length; i++) g.Kind[i] = i / Side >= Edge ? GroundKinds.Wood : GroundKinds.Grass;
        var fine = g.Finer(Times);
        int n = fine.Cols, top = Enumerable.Range(0, n).First(y => fine.Kind[y * n + Bump] == GroundKinds.Wood);
        fine.Kind[(top - 1) * n + Bump] = GroundKinds.Wood;
        DrawnEdge.Widen(g.Held, Side, Side, fine.Held, new CellBox(0, 0, n - 1, fine.Rows - 1), Times);
        Assert.Equal(GroundKinds.Grass, fine.Kind[(top - 2) * n + Bump]);
        Assert.Equal(2, Enumerable.Range(0, n).Count(x => fine.Kind[(top - 1) * n + x] == GroundKinds.Wood));
    }

    [Fact]
    public void Ground_in_layers_made_finer_shows_what_its_layers_hold()
    {
        const int Side = 33, Times = 2, River = 16, Rise = 3;
        const string Rivers = "g-rivers";
        string[] order = [Rivers, GroundLayerDef.BaseId];
        var g = new ReliefGrid(Side, Side);
        for (int y = 0; y < Side; y++)
            for (int x = 0; x < Side; x++) g.Kind[y * Side + x] = y * Rise > x ? GroundKinds.Wood : GroundKinds.Grass;
        g.Aim(Rivers, order);
        ReliefBrush.Stroke(g, [(River / (double)(Side - 1), 0), (River / (double)(Side - 1), 1)], 1.2, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Water));
        g.Settle(order, Rivers);
        var fine = g.Finer(Times);
        var composed = fine.Copy();
        composed.Compose(order);
        Assert.True(fine.Kind.AsSpan().SequenceEqual(composed.Kind), "the finer ground is what its layers show");
        Assert.DoesNotContain(GroundKinds.Wood, fine.Cells(Rivers).Kind);
        Assert.DoesNotContain(GroundKinds.Water, fine.Cells(GroundLayerDef.BaseId).Kind);
        Assert.Contains(GroundKinds.Water, fine.Kind);
        Assert.Contains(GroundKinds.Wood, fine.Kind);
    }

    [Fact]
    public void A_painted_rectangle_keeps_its_size_and_straight_sides_after_the_ground_is_made_twice_finer()
    {
        const int Side = 21, Times = 2, From = 6, Across = 8, CornerCells = 3, MostRoundedOff = 16;
        var g = new ReliefGrid(Side, Side);
        Array.Fill(g.Kind, GroundKinds.Grass);
        for (int y = From; y < From + Across; y++)
            for (int x = From; x < From + Across; x++) g.Kind[y * Side + x] = GroundKinds.Field;
        var fine = g.Finer(Times);
        int n = fine.Cols;
        var rows = Enumerable.Range(0, n).Select(y => Enumerable.Range(0, n).Count(x => fine.Kind[y * n + x] == GroundKinds.Field)).Where(c => c > 0).ToList();
        var cols = Enumerable.Range(0, n).Select(x => Enumerable.Range(0, n).Count(y => fine.Kind[y * n + x] == GroundKinds.Field)).Where(c => c > 0).ToList();
        Assert.Equal(Across * Times, rows.Count);
        Assert.Equal(Across * Times, cols.Count);
        Assert.All(rows.Skip(CornerCells).SkipLast(CornerCells), c => Assert.Equal(Across * Times, c));
        Assert.All(cols.Skip(CornerCells).SkipLast(CornerCells), c => Assert.Equal(Across * Times, c));
        Assert.InRange(rows.Sum(), Across * Times * Across * Times - MostRoundedOff, Across * Times * Across * Times);
    }

    [Theory]
    [InlineData(0.31)]
    [InlineData(1)]
    [InlineData(2.4)]
    public void A_band_narrower_than_a_cell_is_laid_unbroken_however_it_slants(double rise)
    {
        const int Side = 41, From = 4, To = 36;
        const double HalfBandCells = 0.2;
        var g = new ReliefGrid(Side, Side);
        Array.Fill(g.Kind, GroundKinds.Grass);
        double Uv(double cell) => cell / (Side - 1);
        double run = To - From, across = rise <= 1 ? run : run / rise, up = rise <= 1 ? run * rise : run;
        ReliefBrush.Band(g, [(Uv(From), Uv(From)), (Uv(From + across), Uv(From + up))], HalfBandCells, new Brush(BrushMode.Paint, 0, 1, GroundKinds.Water));
        var wet = Enumerable.Range(0, g.Kind.Length).Where(i => g.Kind[i] == GroundKinds.Water).ToHashSet();
        Assert.True(wet.Count >= run, $"the band is laid along its whole course: {wet.Count} cells");
        var reached = new HashSet<int> { wet.Min() };
        var todo = new Queue<int>(reached);
        while (todo.Count > 0)
        {
            int at = todo.Dequeue();
            foreach (int next in new[] { at - 1, at + 1, at - Side, at + Side })
                if (wet.Contains(next) && reached.Add(next)) todo.Enqueue(next);
        }
        Assert.Equal(wet.Count, reached.Count);
    }

    [Fact]
    public void A_band_narrower_than_the_cells_asks_for_ground_as_many_times_finer_as_it_needs_in_one_step()
    {
        var coarse = ReliefGrid.Flat(40, 30);
        Assert.Equal(1, ReliefBrush.TimesFiner(coarse, ReliefBrush.LeastBandCells));
        Assert.Equal(2, ReliefBrush.TimesFiner(coarse, ReliefBrush.LeastBandCells / 2));
        Assert.Equal(4, ReliefBrush.TimesFiner(coarse, ReliefBrush.LeastBandCells / 20));
        Assert.Equal(1, ReliefBrush.TimesFiner(ReliefGrid.Flat(40, 30, 4), ReliefBrush.LeastBandCells / 20));
    }

    [Fact]
    public void Ground_is_made_finer_only_up_to_the_largest_grid_and_new_ground_is_laid_as_fine_as_asked()
    {
        Assert.True(ReliefGrid.Flat(40, 30).CanBeFiner());
        Assert.True(ReliefGrid.Flat(40, 30, 2).CanBeFiner());
        Assert.False(ReliefGrid.Flat(40, 30, 4).CanBeFiner());
        Assert.Equal((1025, 769), (ReliefGrid.Flat(40, 30, 2).Cols, ReliefGrid.Flat(40, 30, 2).Rows));
        Assert.Equal(ReliefGrid.MaxSide, ReliefGrid.Flat(40, 30, 4).Cols);
        Assert.Equal(ReliefGrid.MaxSide, ReliefGrid.Flat(40, 30, 16).Cols);
        Assert.Equal(ReliefGrid.Flat(40, 30).Finer().Cols, ReliefGrid.Flat(40, 30, 2).Cols);
    }

    [Fact]
    public void A_grid_takes_back_only_the_cells_of_a_box_and_refuses_one_of_another_size()
    {
        var before = Slope(20, 10, 0.5f);
        before.Kind[3 * 20 + 4] = GroundKinds.Water;
        var shown = before.Copy();
        ReliefFinish.Lift(shown, 0.25);
        shown.Kind[3 * 20 + 4] = GroundKinds.None;
        var box = new CellBox(-5, -5, 6, 4);
        shown.Take(before, box);
        for (int y = 0; y < 10; y++)
            for (int x = 0; x < 20; x++)
            {
                int i = y * 20 + x;
                Assert.Equal(x <= box.X1 && y <= box.Y1 ? before.H[i] : before.H[i] + 0.25f, shown.H[i], 5);
            }
        Assert.Equal(GroundKinds.Water, shown.Kind[3 * 20 + 4]);
        Assert.Throws<ArgumentException>(() => shown.Take(new ReliefGrid(10, 10), box));
    }
}
