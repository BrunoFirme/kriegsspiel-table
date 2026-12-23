using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

static class RaisedTests
{
    const float Upm = 0.1f, SideM = 9, LongM = 14, ReachM = 0.9f;

    static readonly string[] Classes = ["house", "townhouse", "cottage", "barn", "shed", "steeple", "keep", "tower", "warehouse", "insula", "domus", "flats", "factory", "terrace",
        "public", "mill", "silo", "dovecote", "roundhouse", "markethall", "baths", "tomb", "bunker", "hangar"];

    static BuiltPainter.Shape House(string cls, int culture, Vector2 uv) =>
        new(PartKinds.Block, cls, [uv, uv + new Vector2(0.01f, 0), uv + new Vector2(0.01f, 0.01f), uv + new Vector2(0, 0.01f)], new Rect2(uv, Vector2.One * 0.01f), 0, 0, Upm, culture);

    static Vector3[] Footprint(Vector3 at) =>
        [at, at + new Vector3(LongM * Upm, 0, 0), at + new Vector3(LongM * Upm, 0, SideM * Upm), at + new Vector3(0, 0, SideM * Upm)];

    static bool Within(Vector3 p, Vector3[] ring, float grown)
    {
        float x0 = ring.Min(q => q.X) - grown, x1 = ring.Max(q => q.X) + grown, z0 = ring.Min(q => q.Z) - grown, z1 = ring.Max(q => q.Z) + grown;
        return p.X >= x0 && p.X <= x1 && p.Z >= z0 && p.Z <= z1;
    }

    const float SlopeLow = 10, SlopeHigh = 14, Unit = 1;

    [NodeTest]
    static async Task A_raised_house_on_a_slope_stands_on_the_footing_of_its_culture(TestRunner r)
    {
        await r.Frame();
        Vector3[] corners = [new(0, SlopeLow, 0), new(8, SlopeLow, 0), new(8, SlopeHigh, 10), new(0, SlopeHigh, 10)];
        float Floor(Footing foot, out float bottom) => TableRaised.Footing(corners, Unit, out bottom, (int)foot).Y;
        float pad = Floor(Footing.Pad, out float padBottom), yard = Floor(Footing.RoofYard, out _), bank = Floor(Footing.Bank, out _), stilts = Floor(Footing.Stilts, out float stiltBottom);
        float facingUp = TableRaised.Footing([corners[2], corners[3], corners[0], corners[1]], Unit, out _, (int)Footing.Bank).Y;
        Check.That(pad > SlopeLow && pad < (SlopeLow + SlopeHigh) / 2 + 1, $"a pad floor {pad} is cut into the slope");
        Check.That(yard < pad, $"a roof-yard floor {yard} lies lowest");
        Check.That(Mathf.IsEqualApprox(bank, facingUp - (float)Footings.StoreyM, 1e-3f), $"a bank house fronting the lower street is sunk one storey into the slope ({bank}, {facingUp})");
        Check.That(facingUp >= SlopeHigh && facingUp < SlopeHigh + 1, $"a bank house fronting the upper street has its floor at that street ({facingUp})");
        Check.That(padBottom < SlopeLow && stiltBottom >= SlopeHigh - 1e-3f && stiltBottom < stilts, $"walls reach the ground under a pad ({padBottom}) and stand on posts on stilts ({stiltBottom})");
    }

    [NodeTest]
    static Task Every_raised_building_stands_on_the_outline_the_map_draws(TestRunner r)
    {
        var at = new Vector3(3, 0, 5);
        var ring = Footprint(at);
        int raised = 0;
        foreach (var culture in Manners.All.Select(m => m.Number))
            foreach (var cls in Classes)
            {
                var mesh = new RaisedMesh { PerMetre = Upm };
                var shape = House(cls, culture, new Vector2(0.3f + culture * 0.01f, 0.4f));
                string style = MapStyles.All.First(s => Manners.Age(s.Id) == Manners.Named(culture).Epoch).Id;
                RaisedBuildings.Add(mesh, shape, new RaisedBuildings.Site(ring, 0.2f, 0.1f, style));
                bool round = RaisedLooks.Of(shape, style, SideM, LongM).Form is Form.Cone or Form.Dome;
                Check.That(mesh.Count > 0, $"a {cls} of the {Manners.Id(culture)} culture stands up");
                Check.That(mesh.Points.All(p => Within(p, ring, ReachM * Upm)), $"a {cls} of the {Manners.Id(culture)} culture stays on its outline, eaves aside");
                foreach (var corner in ring)
                    Check.That(mesh.Points.Any(p => new Vector2(p.X - corner.X, p.Z - corner.Z).Length() < 1e-3f) || round,
                        $"a {cls} of the {Manners.Id(culture)} culture has a wall at each corner the map draws");
                raised++;
            }
        Check.That(raised == Manners.All.Count * Classes.Length, "every culture raised every class");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Row_houses_close_the_gap_between_them_and_a_house_further_off_stands_alone(TestRunner r)
    {
        var left = Footprint(Vector3.Zero);
        var right = Footprint(new Vector3((LongM + 0.6f) * Upm, 0, 0));
        var gaps = RaisedRows.Of([left, right], Upm);
        Check.That(gaps[0] is { } g && !float.IsNaN(g[1]) && Mathf.Abs(g[1] - 0.6f * Upm) < 1e-4f, "the house on the left finds its neighbour 0.6 m away");
        var a = RaisedRows.Closed(left, gaps[0]);
        var b = RaisedRows.Closed(right, gaps[1]);
        Check.That(Mathf.Abs(a[1].X - b[0].X) < 1e-4f && Mathf.Abs(a[2].X - b[3].X) < 1e-4f, "their walls meet halfway across the gap");
        Check.That(RaisedRows.Of([left, Footprint(new Vector3((LongM + 3) * Upm, 0, 0))], Upm)[0] == null, "a house 3 m off stands alone");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_stone_wall_bent_at_a_corner_is_closed_round_the_outside_of_the_bend(TestRunner r)
    {
        var wall = new BuiltPainter.Shape(PartKinds.Line, "wall", [Vector2.Zero, Vector2.One * 0.01f], new Rect2(Vector2.Zero, Vector2.One * 0.01f), 0, 0, Upm, Manners.Continental);
        int Triangles(Vector3[] world)
        {
            var mesh = new RaisedMesh { PerMetre = Upm, Plain = true };
            RaisedLines.Add(mesh, wall, world, _ => 0, MapStyles.Survey);
            return mesh.Triangles;
        }
        const float LegM = 18;
        int straight = Triangles([Vector3.Zero, new Vector3(LegM * Upm, 0, 0), new Vector3(2 * LegM * Upm, 0, 0)]);
        int bent = Triangles([Vector3.Zero, new Vector3(LegM * Upm, 0, 0), new Vector3(LegM * Upm, 0, LegM * Upm)]);
        const int CornerFaces = 6;
        Check.That(bent - straight >= CornerFaces, $"the bend adds its outer walls and tops: {bent} triangles against {straight} along a straight run");
        return Task.CompletedTask;
    }

    static readonly BuiltPainter.Shape StoneWall = new(PartKinds.Line, "wall", [Vector2.Zero, Vector2.One * 0.01f], new Rect2(Vector2.Zero, Vector2.One * 0.01f), 0, 0, Upm, Manners.Continental);

    static bool Topped(RaisedMesh mesh, Vector3 at, float top)
    {
        const float Slack = 1e-4f;
        static float Cross(Vector3 a, Vector3 b, Vector3 p) => (b.X - a.X) * (p.Z - a.Z) - (b.Z - a.Z) * (p.X - a.X);
        for (int i = 0; i + 2 < mesh.Corners.Count; i += 3)
        {
            Vector3 a = mesh.Points[mesh.Corners[i]], b = mesh.Points[mesh.Corners[i + 1]], c = mesh.Points[mesh.Corners[i + 2]];
            if (new[] { a, b, c }.Any(p => Mathf.Abs(p.Y - top) > Slack)) continue;
            float ab = Cross(a, b, at), bc = Cross(b, c, at), ca = Cross(c, a, at);
            if (ab >= -Slack && bc >= -Slack && ca >= -Slack || ab <= Slack && bc <= Slack && ca <= Slack) return true;
        }
        return false;
    }

    [NodeTest]
    static Task A_closed_wall_is_joined_at_every_corner_its_start_included(TestRunner r)
    {
        const float SquareM = 30, Inside = 0.3f;
        var corners = new[] { Vector3.Zero, new Vector3(SquareM, 0, 0), new Vector3(SquareM, 0, SquareM), new Vector3(0, 0, SquareM) }.Select(c => c * Upm).ToArray();
        var mesh = new RaisedMesh { PerMetre = Upm, Plain = true };
        RaisedLines.Add(mesh, StoneWall, [.. corners, corners[0]], _ => 0, MapStyles.Survey);
        float top = mesh.Points.Max(p => p.Y), half = RaisedLines.WideM(StoneWall, MapStyles.Survey) / 2 * Upm;
        var middle = new Vector3(SquareM / 2, 0, SquareM / 2) * Upm;
        foreach (var corner in corners)
            Check.That(Topped(mesh, corner + (corner - middle).Normalized() * (half * Inside), top), $"the corner at {corner / Upm} is closed round its outside");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_wall_s_battlements_stay_on_the_left_of_its_course_along_a_wavering_run(TestRunner r)
    {
        const float LegM = 30, WaverM = 3, MerlonFromM = 0.05f;
        Vector3[] line = [.. Enumerable.Range(0, 5).Select(i => new Vector3(i * LegM, 0, i % 2 * WaverM) * Upm)];
        var mesh = new RaisedMesh { PerMetre = Upm };
        RaisedLines.Add(mesh, StoneWall, line, _ => 0, MapStyles.Survey);
        float top = RaisedLines.HighM(StoneWall, MapStyles.Survey);
        float Off(Vector3 p)
        {
            int leg = Mathf.Clamp((int)(p.X / Upm / LegM), 0, line.Length - 2);
            var (a, b) = (line[leg], line[leg + 1]);
            return (p.Z - Mathf.Lerp(a.Z, b.Z, (p.X - a.X) / (b.X - a.X))) / Upm;
        }
        var merlons = mesh.Points.Where(p => p.Y / Upm > top + MerlonFromM).ToList();
        Check.That(merlons.Count > 0, "the wall has its battlements");
        Check.That(merlons.All(p => Off(p) < 0), $"every battlement stands on the left of the course, north of a run drawn east: {merlons.Count(p => Off(p) >= 0)} of {merlons.Count} south of it");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Each_wall_reaches_the_3D_with_its_outside_on_its_left_and_its_towers_turned_along_it(TestRunner r)
    {
        const double Side = 60, MetresToTheUnit = 25;
        var site = new BuiltSite { Width = Side, Height = Side, UnitsPerMetre = 1 / MetresToTheUnit, Grid = ReliefGrid.Flat(Side, Side), HeightUnit = 1, Manner = Manners.Gothic };
        var middle = new Spot(Side / 2, Side / 2);
        var castle = Defences.Lay(site, "s", Defences.Castle, middle, 3, 2, 0, 0, 0);
        var old = castle.Clone();
        old.Settings.Remove(Works.Sided);
        foreach (var part in old.Parts.Where(p => p.Kind == PartKinds.Line && p.Class == Works.Wall))
            part.At = BuiltGeometry.Flat(BuiltGeometry.Points(part.At).AsEnumerable().Reverse());
        var centre = new Vector2((float)(middle.X / Side), (float)(middle.Y / Side));
        foreach (var thing in new[] { castle, old })
        {
            var walls = BuiltPainter.ShapesOf(thing, Side, Side, Upm).Where(s => s.Kind == PartKinds.Line && s.Class == Works.Wall).ToList();
            Check.That(walls.Count > 0, "the castle has its walls");
            foreach (var wall in walls)
            {
                float away = 0;
                for (int i = 0; i + 1 < wall.Uv.Length; i++)
                {
                    var leg = wall.Uv[i + 1] - wall.Uv[i];
                    away += new Vector2(leg.Y, -leg.X).Dot((wall.Uv[i] + wall.Uv[i + 1]) / 2 - centre);
                }
                Check.That(away > 0, $"a wall of the {(thing == old ? "older" : "new")} castle reaches the 3D with its outside on its left");
            }
        }
        var diagonal = Works.Lay(site, "s", [new Spot(10, 10), new Spot(30, 30)], Works.Wall, Works.ManyTowers, false);
        var towers = BuiltPainter.ShapesOf(diagonal, Side, Side, Upm).Where(s => s.Kind == PartKinds.Sign && s.Class == "tower").ToList();
        Check.That(towers.Count > 0 && towers.All(t => t.Turn == 450), $"towers stand square to their diagonal wall: {string.Join(", ", towers.Select(t => t.Turn))}");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_wall_stair_is_laid_only_where_the_wall_runs_straight_past_it(TestRunner r)
    {
        const float LegM = 18, OnwardM = 40;
        var asked = new List<Vector3>();
        bool Stands(Vector3 p)
        {
            asked.Add(p);
            return false;
        }
        Vector3[] line = [Vector3.Zero, new Vector3(LegM, 0, 0) * Upm, new Vector3(LegM, 0, OnwardM) * Upm];
        RaisedLines.Add(new RaisedMesh { PerMetre = Upm }, StoneWall, line, _ => 0, MapStyles.Survey, Stands);
        float inner = LegM - RaisedLines.WideM(StoneWall, MapStyles.Survey) / 2;
        Check.That(asked.Count > 0, "the long straight leg takes a stair");
        Check.That(asked.All(p => p.X / Upm <= inner + 1e-3f), $"no stair runs past the inward corner into the next leg: furthest at {asked.Max(p => p.X) / Upm:0.0} m against {inner:0.0} m");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_whole_metre_wall_gets_every_window_its_length_holds(TestRunner r)
    {
        var mesh = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        var arched = new RaisedMesh.Paint(Colors.White, (int)Fabric.Plaster + 16 * (int)Glazing.Arched, Door: 0.3f, Storeys: 2);
        mesh.Wall(Vector3.Zero, new Vector3(13 * Upm, 0, 0), 0, 7 * Upm, new Vector3(0, 0, -1), arched);
        const int CornersAWindow = 16, Windows = 8;
        Check.That(mesh.Fine!.Count == Windows * CornersAWindow, $"a 13 m wall of arched windows takes four a storey on two storeys ({mesh.Fine.Count / CornersAWindow})");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Painted_wood_raises_its_trees_where_the_map_paints_them_and_nowhere_else(TestRunner r)
    {
        const int Cells = 40;
        var sheet = new SheetDef { Id = "w", Name = "Wood", Image = "", Size = new Size2(40, 40), Height = 1 };
        var grid = new ReliefGrid(Cells, Cells);
        for (int y = 0; y < Cells; y++)
            for (int x = 0; x < Cells; x++)
            {
                int i = y * Cells + x;
                grid.Kind[i] = x < Cells / 2 ? GroundKinds.Wood : GroundKinds.Grass;
                grid.Salt[i] = 7;
                grid.Detail[i] = (byte)GroundKinds.LevelSteps;
            }
        var ground = new Ground([sheet], _ => grid);
        var chunks = new Dictionary<(int, int), RaisedChunk>();
        foreach (var _ in RaisedForest.Plant(sheet, ground, 0, Upm, 16, chunks, new List<BuiltPainter.Shape>())) { }
        var trees = chunks.Values.SelectMany(c => c.TreesAt).ToList();
        Check.That(trees.Count > 50, $"a closed wood of 20 by 40 units holds its trees ({trees.Count})");
        Check.That(trees.All(t => Ground.UvOf(sheet, Coords.FromWorld(t)).u < 0.5 + 1e-6), "no tree stands on the grass half");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Trees_on_a_wood_s_stepped_edge_grow_as_the_wood_does_whatever_is_painted_beside_it(TestRunner r)
    {
        const int Cells = 40;
        const byte Sparse = 2, Birches = GroundKinds.Birch << 4 | GroundKinds.LevelSteps;
        var sheet = new SheetDef { Id = "w", Name = "Wood", Image = "", Size = new Size2(40, 40), Height = 1 };
        List<(TreeKind Kind, Vector3 At)> Planted(byte wood, byte beside, byte salt)
        {
            var grid = new ReliefGrid(Cells, Cells);
            for (int i = 0; i < grid.Kind.Length; i++)
            {
                bool wooded = i % Cells + i / Cells / 2 < Cells / 2;
                (grid.Kind[i], grid.Salt[i], grid.Detail[i]) = wooded ? (GroundKinds.Wood, (byte)7, wood) : (GroundKinds.Water, salt, beside);
            }
            var chunks = new Dictionary<(int, int), RaisedChunk>();
            foreach (var _ in RaisedForest.Plant(sheet, new Ground([sheet], _ => grid), 0, Upm, 16, chunks, new List<BuiltPainter.Shape>())) { }
            return chunks.Values.SelectMany(c => c.Planted.SelectMany(kind => kind.Value.Select(t => (Kind: kind.Key, At: t.At.Origin + c.Origin)))).OrderBy(t => t.At.X).ThenBy(t => t.At.Z).ToList();
        }
        foreach (byte wood in new[] { (byte)GroundKinds.LevelSteps, Sparse, Birches })
        {
            var beside = Planted(wood, 0, 7);
            Check.That(beside.Count > 20 && beside.SequenceEqual(Planted(wood, GroundKinds.PalmAndOlive << 4 | 1, 99)), $"a wood of {wood} grows the same trees beside any water ({beside.Count})");
        }
        return Task.CompletedTask;
    }

    static string StyleOf(int culture) => MapStyles.All.First(s => Manners.Age(s.Id) == Manners.Named(culture).Epoch).Id;

    [NodeTest]
    static Task A_far_house_keeps_its_walls_and_roof_and_leaves_the_small_work_behind(TestRunner r)
    {
        var shape = House("townhouse", Manners.Gothic, new Vector2(0.31f, 0.42f));
        var site = new RaisedBuildings.Site(Footprint(Vector3.Zero), 0.2f, 0.1f, StyleOf(Manners.Gothic));
        var near = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        var plain = new RaisedMesh { PerMetre = Upm, Plain = true };
        RaisedBuildings.Add(near, shape, site);
        RaisedBuildings.Add(plain, shape, site);
        int nearTriangles = near.Triangles + near.Fine!.Triangles;
        Check.That(plain.Count > 0 && plain.Triangles * 2 < nearTriangles, $"the far house draws less than half the triangles of the near one ({plain.Triangles} of {nearTriangles})");
        Check.That(plain.Points.Max(p => p.Y) > 0.2f + RaisedLooks.StoreyM * Upm, "the far house still rises above its first storey under a roof");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Near_map_tiles_leave_raised_buildings_unpainted_and_far_ones_keep_them(TestRunner r)
    {
        var shape = House("house", Manners.Continental, new Vector2(0.305f, 0.405f));
        var uv = new Rect2(0.3f, 0.4f, 0.02f, 0.02f);
        const float Pixels = 256, FullWidth = 100;
        int Batches(BuiltLayer.Raising raised, float pixels)
        {
            var layer = new BuiltLayer([shape], uv, pixels, pixels / (uv.Size.X * FullWidth), 1, 0, raised);
            layer.Make();
            int made = layer.Batches;
            layer.Free();
            return made;
        }
        Check.That(Batches(BuiltLayer.Raising.None, Pixels) > 0, "a plain map paints the house");
        Check.That(Batches(new BuiltLayer.Raising(2, false), Pixels) == 0, "a near tile of a raised map leaves it to the raised house");
        Check.That(Batches(new BuiltLayer.Raising(2, false), Pixels / 16) > 0, "a far tile still paints it");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_near_tile_shades_the_foot_of_a_raised_house_only_while_walking_asks_for_it(TestRunner r)
    {
        var shape = House("house", Manners.Continental, new Vector2(0.305f, 0.405f));
        var uv = new Rect2(0.3f, 0.4f, 0.02f, 0.02f);
        const float Pixels = 256, FullWidth = 100;
        int Points(BuiltLayer.Raising raised)
        {
            var layer = new BuiltLayer([shape], uv, Pixels, Pixels / (uv.Size.X * FullWidth), 1, 0, raised);
            layer.Make();
            int made = 0;
            for (int i = 0; i < layer.Batches; i++) made += layer.PointsIn(i);
            layer.Free();
            return made;
        }
        Check.That(Points(new BuiltLayer.Raising(2, true)) == 0, "a near tile of a raised map leaves the house to the raised one");
        int footed = Points(new BuiltLayer.Raising(2, true, Footed: true));
        Check.That(footed > 0, "with the footing asked for it lays a soft shade where the raised house stands");
        Check.That(Points(new BuiltLayer.Raising(0, false, Footed: true)) == Points(BuiltLayer.Raising.None), "a plain map draws the house as it always did");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Every_ground_photo_the_tiles_sample_is_shipped_and_sized(TestRunner r)
    {
        string shader = FileAccess.GetFileAsString("res://shaders/built.gdshader");
        var sizes = System.Text.RegularExpressions.Regex.Match(shader, @"PHOTO_M\[(\d+)\]");
        var means = System.Text.RegularExpressions.Regex.Match(shader, @"photo_means\[(\d+)\]");
        Check.That(sizes.Success && int.Parse(sizes.Groups[1].Value) == GroundPhotos.Layers.Length, "the shader sizes every ground photo");
        Check.That(means.Success && int.Parse(means.Groups[1].Value) == GroundPhotos.Layers.Length, "and takes a mean for each");
        foreach (var id in GroundPhotos.Layers) Check.That(ResourceLoader.Exists("res://textures/ground/" + id + "_diff.jpg"), $"{id} is shipped");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_windmill_turns_its_sails_above_its_tower_a_barrow_stands_on_its_wheel_and_legs_and_a_market_cross_has_its_head(TestRunner r)
    {
        RaisedMesh Prop(string cls)
        {
            var mesh = new RaisedMesh { PerMetre = Upm };
            Check.That(RaisedProps.Add(mesh, cls, Vector3.Zero, Vector3.Right, 0.5f), $"{cls} has a model");
            return mesh;
        }
        var mill = Prop("mill");
        float top = mill.Points.Max(p => p.Y) / Upm, low = mill.Points.Min(p => p.Y) / Upm;
        Check.That(top > RaisedProps.SailHubM + RaisedProps.SailReachM * 0.6f, $"the sails reach up to {top:0.0} m");
        Check.That(low > RaisedProps.SailHubM - RaisedProps.SailReachM * 0.8f, $"and stay clear of the ground: lowest {low:0.0} m");
        var barrow = Prop(Markets.Barrow);
        Check.That(barrow.Points.Min(p => p.Y) <= 0.001f && barrow.Points.Max(p => p.X) / Upm > 0.6f && barrow.Points.Min(p => p.X) / Upm < -0.8f,
            "a barrow stands on the ground with its wheel ahead and its handles behind");
        var cross = Prop("marketcross");
        Check.That(cross.Points.Where(p => p.Y / Upm > 3.6f).Max(p => Mathf.Abs(p.X)) / Upm > 0.5f, "a market cross has arms at its head");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_church_s_aisle_roofs_rise_to_the_nave_on_both_sides(TestRunner r)
    {
        var f = RaisedFrame.Of([new Vector3(0, 0, 0), new Vector3(30, 0, 0), new Vector3(30, 0, 16), new Vector3(0, 0, 16)]);
        float Off(Vector3 p) => Mathf.Abs((p - f.Centre).Dot(f.Across));
        foreach (var (from, to) in new[] { (0f, 0.2f), (0.8f, 1f) })
        {
            var lean = RaisedSacred.AisleLean(f.Part(0, 0.85f, from, to), from);
            Check.That(Off((lean.A2 + lean.A3) / 2) < Off((lean.A0 + lean.A1) / 2), $"the aisle from {from} to {to} rises toward the nave");
        }
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Every_building_texture_is_shipped_and_sized_and_rubble_lies_under_its_own(TestRunner r)
    {
        string shader = FileAccess.GetFileAsString("res://shaders/raised.gdshader");
        foreach (string table in new[] { "means", "TILE_M", "TINTED", "CONTRAST", "ALT" })
        {
            var size = System.Text.RegularExpressions.Regex.Match(shader, table + @"\[(\d+)\]");
            Check.That(size.Success && int.Parse(size.Groups[1].Value) == RaisedTextures.Layers.Length, $"the shader's {table} holds every texture");
        }
        foreach (var id in RaisedTextures.Layers)
            Check.That(ResourceLoader.Exists("res://textures/raised/" + id + "_diff.jpg") && ResourceLoader.Exists("res://textures/raised/" + id + "_nor.jpg"), $"{id} is shipped");
        var rubble = System.Text.RegularExpressions.Regex.Match(shader, $@"code == {RaisedCodes.Rubble}\) return (\d+);");
        Check.That(rubble.Success && int.Parse(rubble.Groups[1].Value) == System.Array.IndexOf(RaisedTextures.Layers, "rubble"), "rubble is painted with the rubble photo");
        return Task.CompletedTask;
    }

    static BuiltPainter.Shape Shaped(string kind, string cls, Vector2[] uv, int culture, float ravaged = 0) =>
        new(kind, cls, uv, new Rect2(uv[0], Vector2.One * 0.01f), 0, 0, Upm, culture, Ravaged: ravaged);

    [NodeTest]
    static Task Theatres_and_arenas_rise_in_tiers_and_an_aqueduct_arches_over_a_dip(TestRunner r)
    {
        var chunk = new RaisedChunk(Vector3.Zero);
        string style = StyleOf(Manners.Roman);
        var bowl = Enumerable.Range(0, 9).Select(i => new Vector3(Mathf.Cos(Mathf.Pi * i / 8) * 3, 0, Mathf.Sin(Mathf.Pi * i / 8) * 3)).ToArray();
        var theatre = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        RaisedAreas.Add(chunk, theatre, Shaped(PartKinds.Area, Hallmarks.Theatre, [new(0.3f, 0.3f)], Manners.Roman), bowl, _ => 0, style);
        float tiers = theatre.Points.Max(p => p.Y) / Upm;
        Check.That(tiers > 8 && tiers < 10, $"a theatre's seats climb four tiers to about 9 m ({tiers:0.0} m)");
        var oval = Enumerable.Range(0, 16).Select(i => new Vector3(Mathf.Cos(Mathf.Tau * i / 16) * 4, 0, Mathf.Sin(Mathf.Tau * i / 16) * 3)).ToArray();
        var arena = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        RaisedAreas.Add(chunk, arena, Shaped(PartKinds.Area, "arena", [new(0.3f, 0.3f)], Manners.Roman), oval, _ => 0, style);
        Check.That(Mathf.Abs(arena.Points.Max(p => p.Y) / Upm - 12) < 0.01f, "an arena's outer wall stands 12 m");
        var aqueduct = new RaisedMesh { PerMetre = Upm };
        float Dip(Vector3 p) => -Mathf.Max(0, 1 - Mathf.Abs(p.X - 5) / 2) * 1.2f;
        RaisedArcades.Aqueduct(aqueduct, [new Vector3(0, 0, 0), new Vector3(10, 0, 0)], Dip, new RaisedMesh.Paint(Colors.White, (int)Fabric.Stone));
        var over = aqueduct.Points.Where(p => Mathf.Abs(p.X - 5) < 0.3f).ToList();
        Check.That(over.Count > 0 && over.Max(p => p.Y) - Dip(new Vector3(5, 0, 0)) > 12 * Upm, "over a 12 m dip the channel stays up on its arches");
        Check.That(aqueduct.Triangles > 300, $"a 100 m aqueduct is built of piers and arches ({aqueduct.Triangles} triangles)");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_bridge_spans_its_stored_banks_and_a_tree_above_the_snow_line_stands_bare(TestRunner r)
    {
        const int Cells = 40;
        var sheet = new SheetDef { Id = "w", Name = "River", Image = "", Size = new Size2(40, 40), Height = 1 };
        var grid = new ReliefGrid(Cells, Cells);
        for (int y = 0; y < Cells; y++)
            for (int x = 0; x < Cells; x++)
            {
                grid.Kind[y * Cells + x] = x is >= 18 and < 22 ? GroundKinds.Water : GroundKinds.Grass;
                grid.Detail[y * Cells + x] = (byte)GroundKinds.LevelSteps;
            }
        var ground = new Ground([sheet], _ => grid);
        var mid = Coords.ToWorld(Ground.FromUv(sheet, 0.5, 0.5));
        var east = Coords.ToWorld(Ground.FromUv(sheet, 0.6, 0.5)) - mid;
        var chunk = new RaisedChunk(mid);
        var bank = Coords.ToWorld(Ground.FromUv(sheet, 0.45, 0.5));
        var far = Coords.ToWorld(Ground.FromUv(sheet, 0.55, 0.5));
        var bridge = Shaped(PartKinds.Sign, "bridge", [new(0.5f, 0.5f), new(0.45f, 0.5f), new(0.55f, 0.5f)], Manners.Continental);
        chunk.Add(bridge, [mid, bank, far], StyleOf(Manners.Continental), ground, 0, Upm, east.Normalized());
        float reach = chunk.Built.Max(p => p.Dot(east.Normalized())) - chunk.Built.Min(p => p.Dot(east.Normalized()));
        Check.That(reach / Upm > 40, $"the bridge spans the 40 m river bank to bank ({reach / Upm:0} m)");
        RaisedChunk.SnowY = 1;
        chunk.Tree(mid + Vector3.Up * 2, TreeKind.Broad, Upm, 0.3f);
        chunk.Tree(mid + Vector3.Up * 2, TreeKind.Conifer, Upm, 0.3f);
        RaisedChunk.SnowY = float.PositiveInfinity;
        Check.That(chunk.Grows(TreeKind.Bare) && !chunk.Grows(TreeKind.Broad) && chunk.Grows(TreeKind.Conifer), "above the snow line a broadleaf stands bare and a conifer keeps its needles");
        return Task.CompletedTask;
    }

    static Dictionary<(int, int), RaisedChunk> Wooded(int side, float chunk)
    {
        var chunks = new Dictionary<(int, int), RaisedChunk>();
        for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                var piece = new RaisedChunk(new Vector3((x + 0.5f) * chunk, 0, (z + 0.5f) * chunk));
                piece.Tree(new Vector3((x + 0.2f) * chunk, 1, (z + 0.7f) * chunk), TreeKind.Broad, Upm, 0.3f);
                piece.Tree(new Vector3((x + 0.6f) * chunk, 2, (z + 0.4f) * chunk), TreeKind.Conifer, Upm, 0.6f);
                chunks[(x, z)] = piece;
            }
        return chunks;
    }

    [NodeTest]
    static Task A_forest_too_big_for_the_renderer_is_drawn_in_fewer_bigger_groves(TestRunner r)
    {
        const int CrashedSide = 245;
        var chunks = Wooded(CrashedSide, 1);
        int span = RaisedGroves.Span(chunks);
        Check.That(RaisedGroves.Batches(chunks, 1) > RaisedGroves.Budget, "one batch per piece and kind would pass the budget");
        Check.That(span > 1 && RaisedGroves.Batches(chunks, span) <= RaisedGroves.Budget, $"grouped by {span} the forest keeps under the budget ({RaisedGroves.Batches(chunks, span)})");
        Check.That(RaisedGroves.Span(Wooded(4, 1)) == 1, "a small wood keeps one grove per piece");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_wood_too_wide_to_raise_every_tree_is_thinned_evenly_to_the_most_this_PC_may_hold(TestRunner r)
    {
        const int Cells = 40;
        const float Side = 40, WoodUpm = 0.02f, Slack = 0.05f;
        var sheet = new SheetDef { Id = "w", Name = "Wood", Image = "", Size = new Size2(Side, Side), Height = 1 };
        var grid = Woods(Cells);
        var ground = new Ground([sheet], _ => grid);
        int Planted(float thinned, out int west)
        {
            var chunks = new Dictionary<(int, int), RaisedChunk>();
            foreach (var _ in RaisedForest.Plant(sheet, ground, 0, WoodUpm, 16, chunks, new List<BuiltPainter.Shape>(), thinned: thinned)) { }
            var at = chunks.Values.SelectMany(c => c.TreesAt).ToList();
            west = at.Count(t => Ground.UvOf(sheet, Coords.FromWorld(t)).u < 0.5);
            return at.Count;
        }
        int all = Planted(1, out _);
        double foreseen = RaisedForest.Expected(sheet, grid, WoodUpm);
        Check.That(System.Math.Abs(foreseen - all) < all * Slack, $"the count foreseen from the painted wood is the count planted: {foreseen:0} against {all}");
        Check.That(RaisedForest.Thinned(foreseen) == 1 && RaisedForest.Thinned(RaisedForest.MostTrees) == 1, "a wood within the most trees is planted whole");
        float share = RaisedForest.Thinned(foreseen, all / 4);
        Check.That(share <= 0.26f && share > 0.19f, $"one four times too big is thinned to about a quarter or the step below: {share}");
        int kept = Planted(share, out int west);
        Check.That(kept <= all / 4 * (1 + Slack) && kept > all * share * (1 - 2 * Slack), $"thinned it holds that share of its trees and no more than it may: {kept} of {all}");
        Check.That(System.Math.Abs(west - kept / 2.0) < kept * Slack, $"they stay spread over the whole wood: {west} of {kept} in its west half");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Grouped_groves_keep_every_tree_where_it_was_planted(TestRunner r)
    {
        const float ChunkM = 160;
        var chunks = Wooded(4, ChunkM * Upm);
        var planted = chunks.Values.SelectMany(c => c.TreesAt).ToList();
        var drawn = RaisedGroves.Nodes(chunks, ChunkM, Upm, new StandardMaterial3D(), 2).OfType<RaisedGroves.Placed>().Select(p => p.Drawn).ToList();
        Check.That(drawn.Count == 16, $"four groves of two kinds, near and far ({drawn.Count})");
        var groves = RaisedGroves.Packed(chunks, ChunkM * Upm, 2);
        var at = groves.SelectMany(g => Enumerable.Range(0, g.Data.Length / RaisedGroves.PerInstance)
            .Select(i => g.Origin + new Vector3(g.Data[i * RaisedGroves.PerInstance + 3], g.Data[i * RaisedGroves.PerInstance + 7], g.Data[i * RaisedGroves.PerInstance + 11]))).ToList();
        Check.That(groves.Count == 8 && at.Count == planted.Count && planted.All(p => at.Any(q => q.DistanceTo(p) < 1e-4f)), $"every tree stands where it was planted ({at.Count} of {planted.Count})");
        Check.That(drawn.All(d => d.BeginM < RaisedChunk.TreeNearM || d.EndM > RaisedChunk.TreeNearM), "near and far groves overlap instead of leaving a gap");
        foreach (var d in drawn) d.Node.Free();
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Building_detail_moves_where_buildings_and_trees_turn_plain_and_the_reach_still_ends_them(TestRunner r)
    {
        var built = new RaisedChunk.Drawn(null!, 0, RaisedChunk.PlainFromM, Handed: true);
        var plain = new RaisedChunk.Drawn(null!, RaisedChunk.PlainFromM, float.PositiveInfinity, Handed: true);
        var fine = new RaisedChunk.Drawn(null!, 0, RaisedChunk.FineM);
        var tree = new RaisedChunk.Drawn(null!, 0, RaisedChunk.TreeNearM);
        float usual = 1, most = Settings.RaisedDetailMost / Settings.RaisedDetailUsual, open = float.PositiveInfinity;
        Check.That(TableRaised.ShownOf(built, open, usual).EndM == RaisedChunk.PlainFromM && TableRaised.ShownOf(plain, open, usual).BeginM == RaisedChunk.PlainFromM,
            "at the usual detail buildings turn plain where they always did");
        Check.That(TableRaised.ShownOf(plain, open, usual).EndM == 0, "plain buildings have no end of their own");
        Check.That(TableRaised.ShownOf(built, open, most).EndM == Settings.RaisedDetailMost && TableRaised.ShownOf(plain, open, most).BeginM == Settings.RaisedDetailMost,
            "at the most detail buildings keep their detail as far as the slider says");
        Check.That(TableRaised.ShownOf(fine, open, most).EndM == RaisedChunk.FineM * most && TableRaised.ShownOf(tree, open, most).EndM == RaisedChunk.TreeNearM * most,
            "small details and near trees go as far in step");
        float reach = Settings.RaisedDetailUsual;
        var cut = TableRaised.ShownOf(built, reach, most);
        Check.That(cut.EndM == reach && cut.EndMarginM > 0, "the raised reach still ends detailed buildings first, fading");
        return Task.CompletedTask;
    }

    internal static ReliefGrid Woods(int cells)
    {
        var grid = new ReliefGrid(cells, cells);
        for (int i = 0; i < cells * cells; i++)
        {
            grid.Kind[i] = GroundKinds.Wood;
            grid.Salt[i] = 7;
            grid.Detail[i] = (byte)GroundKinds.LevelSteps;
        }
        return grid;
    }

    [NodeTest]
    static Task A_stroke_on_the_ground_marks_only_the_blocks_it_touched_and_a_moved_house_its_old_and_new_place(TestRunner r)
    {
        const int Cells = 100;
        var grid = Woods(Cells);
        var before = RaisedChanges.Blocks(grid);
        grid.Kind[70 * Cells + 40] = GroundKinds.Grass;
        grid.H[70 * Cells + 41] = 0.5f;
        var changed = RaisedChanges.Changed(before, RaisedChanges.Blocks(grid), Cells, Cells).ToList();
        Check.That(changed.Count == 1 && changed[0].HasPoint(new Vector2I(40, 70)) && changed[0].HasPoint(new Vector2I(41, 70)), $"one block holds the stroke ({changed.Count})");
        var changes = new RaisedChanges();
        var house = new Rect2(1, 1, 2, 2);
        changes.Keep([new RaisedChanges.Grid("w", Cells, Cells, before)], new Dictionary<string, (long Key, Rect2 Box)> { ["a"] = (1, house), ["b"] = (2, new Rect2(9, 9, 1, 1)) });
        var moved = changes.ThingsChanged(new Dictionary<string, (long Key, Rect2 Box)> { ["a"] = (3, new Rect2(5, 1, 2, 2)), ["c"] = (4, new Rect2(20, 20, 1, 1)) }).ToList();
        Check.That(moved.Count == 3 && moved.Any(m => m.Encloses(house) && m.HasPoint(new Vector2(6, 2))), "the moved house marks where it was and where it is");
        Check.That(moved.Any(m => m.HasPoint(new Vector2(9.5f, 9.5f))) && moved.Any(m => m.HasPoint(new Vector2(20.5f, 20.5f))), "a removed and an added thing mark their places");
        Check.That(changes.GroundChanged(new RaisedChanges.Grid("w", Cells, Cells, before), out bool unknown).Count == 0 && !unknown, "unchanged ground marks nothing");
        changes.GroundChanged(new RaisedChanges.Grid("w", Cells + 1, Cells, before), out unknown);
        Check.That(unknown, "a grid of another size is laid again whole");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_wood_planted_again_in_a_few_pieces_grows_the_same_trees_there_and_none_elsewhere(TestRunner r)
    {
        const int Cells = 40;
        const float Chunk = 6;
        var sheet = new SheetDef { Id = "w", Name = "Wood", Image = "", Size = new Size2(40, 40), Height = 1 };
        var ground = new Ground([sheet], _ => Woods(Cells));
        var whole = new Dictionary<(int, int), RaisedChunk>();
        foreach (var _ in RaisedForest.Plant(sheet, ground, 0, Upm, Chunk, whole, new List<BuiltPainter.Shape>())) { }
        var only = whole.Keys.Where(k => k.Item1 == 1 || k == (-2, 2)).ToHashSet();
        var again = new Dictionary<(int, int), RaisedChunk>();
        foreach (var _ in RaisedForest.Plant(sheet, ground, 0, Upm, Chunk, again, new List<BuiltPainter.Shape>(), Manners.Continental, only)) { }
        Check.That(only.Count > 3 && again.Keys.All(only.Contains), $"only the chosen pieces grow trees ({again.Count} of {only.Count})");
        foreach (var key in only)
        {
            var was = whole[key].TreesAt.ToList();
            var now = again.TryGetValue(key, out var piece) ? piece.TreesAt.ToList() : [];
            Check.That(was.Count == now.Count && was.Zip(now).All(p => p.First.DistanceTo(p.Second) < 1e-5f), $"piece {key} grows the same {was.Count} trees ({now.Count})");
        }
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_ravaged_town_scorches_its_houses_and_its_ruins_keep_charred_rafters(TestRunner r)
    {
        var ring = Footprint(Vector3.Zero);
        string style = StyleOf(Manners.Gothic);
        int scorched = 0;
        for (int i = 0; i < 20; i++)
        {
            var house = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
            RaisedBuildings.Add(house, House("house", Manners.Gothic, new Vector2(0.3f + i * 0.013f, 0.4f)) with { Ravaged = 1 }, new RaisedBuildings.Site(ring, 0.2f, 0.1f, style));
            if (house.Scorch > 0) scorched++;
        }
        Check.That(scorched is > 5 and < 20, $"a town ravaged whole scorches most of its houses, not all ({scorched} of 20)");
        var ruin = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        RaisedBuildings.Add(ruin, House(Settlements.Ruin, Manners.Gothic, new Vector2(0.35f, 0.4f)), new RaisedBuildings.Site(ring, 0.2f, 0.1f, style));
        Check.That(ruin.Scorch == 1 && ruin.Fine!.Count > 100, $"a medieval ruin is burnt and keeps rafters and fallen timber ({ruin.Fine.Count} corners)");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_square_courtyard_house_keeps_its_court_open_under_a_level_roof_and_a_pitched_one(TestRunner r)
    {
        const float CourtM = 12, Floor = 0.2f;
        var centre = new Vector3(4, 0, 6);
        foreach (int culture in new[] { Manners.NorthAfrican, Manners.Western, Manners.Roman })
            for (int turn = 0; turn < 12; turn++)
            {
                float a = turn * 0.13f;
                Vector3 x = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (CourtM / 2 * Upm), z = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * (CourtM / 2 * Upm);
                Vector3[] ring = [centre - x - z, centre + x - z, centre + x + z, centre - x + z];
                var mesh = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
                RaisedBuildings.Add(mesh, House(culture == Manners.Roman ? "domus" : "villa", culture, new Vector2(0.31f + turn * 0.017f, 0.42f)), new RaisedBuildings.Site(ring, Floor, 0.1f, StyleOf(culture)));
                Check.That(!Blocked(mesh, centre with { Y = 30 * Upm }, centre with { Y = Floor + 0.3f * Upm }), $"the court of a square {Manners.Id(culture)} house turned {turn} lies open to the sky");
                Check.That(Blocked(mesh, (centre + x * 0.8f) with { Y = 30 * Upm }, (centre + x * 0.8f) with { Y = Floor + 0.3f * Upm }), "and its wings are roofed");
            }
        var level = new RaisedMesh { PerMetre = Upm };
        var plot = Footprint(new Vector3(3, 0, 5));
        var villa = House("villa", Manners.NorthAfrican, new Vector2(0.3f, 0.4f));
        RaisedBuildings.Add(level, villa, new RaisedBuildings.Site(plot, Floor, 0.1f, StyleOf(Manners.NorthAfrican)));
        float eaves = Floor + RaisedLooks.Of(villa, StyleOf(Manners.NorthAfrican), SideM, LongM).EavesM * Upm;
        Check.That(level.Points.Max(p => p.Y) > eaves + 0.4f * Upm, "a level courtyard roof has a parapet round it");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Each_culture_s_sacred_place_is_modelled_and_what_the_towns_lay_has_a_model(TestRunner r)
    {
        var at = new Vector3(3, 0, 5);
        var ring = Footprint(at);
        RaisedMesh Raise(int culture)
        {
            var mesh = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
            RaisedBuildings.Add(mesh, House("church", culture, new Vector2(0.33f, 0.41f)), new RaisedBuildings.Site(ring, 0.2f, 0.1f, StyleOf(culture)));
            return mesh;
        }
        var temple = Raise(Manners.Egyptian);
        var top = temple.Points.MaxBy(p => p.Y);
        Check.That(top.X > at.X + 0.85f * LongM * Upm, "an Egyptian temple is highest at its pylon, at its front");
        Check.That(temple.Points.Where(p => p.X < at.X + 0.2f * LongM * Upm).Max(p => p.Y) < top.Y * 0.7f, "and lowest at its sanctuary");
        Check.That(temple.Points.All(p => Within(p, ring, ReachM * Upm)), "and stays on its outline");
        var hall = Raise(Manners.Persian);
        Check.That(hall.Fine!.Count > 0 && hall.Points.All(p => Within(p, ring, ReachM * Upm)), "a Persian hall stands on columns within its terrace");
        Check.That(Raise(Manners.Tribal).Count > 0, "a Tribal holy place raises its standing stones");
        var mosque = Raise(Manners.NorthAfrican);
        var plain = Raise(Manners.Ottoman);
        Check.That(mosque.Points.Max(p => p.Y) > 0.2f + 15 * Upm && plain.Points.Max(p => p.Y) > 0.2f + 15 * Upm, "a mosque has its minaret");
        foreach (string cls in new[] { "dog", "hens", "geese", "pigs", "sheep", "cattle", "horses", Streetlife.Donkeys, Streetlife.Camels, "racks", "nets", "anvil", "wheels", "sweep", "cistern",
                     "watertower", "clamp", "ovoo", "stocks", "roadblock", "lookout", "tree", "woodpile", "well" })
            Check.That(RaisedProps.Modelled(cls), $"{cls} has a model");
        foreach (string cls in new[] { Streetlife.Puddle, "bridge", "pits", Streetlife.SteppingStones })
            Check.That(!RaisedProps.Modelled(cls), $"{cls} stays drawn on the ground");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_house_takes_the_storeys_roof_and_covering_set_on_it_by_hand(TestRunner r)
    {
        const float Floor = 0.2f;
        var ring = Footprint(new Vector3(3, 0, 5));
        string style = StyleOf(Manners.Continental);
        var plain = House("house", Manners.Continental, new Vector2(0.3f, 0.4f));
        var set = plain with { Storeys = 5, Roof = "flat", Cover = "lead" };
        var look = RaisedLooks.Of(set, style, SideM, LongM);
        Check.That(look.Storeys == 5 && Mathf.IsEqualApprox(look.EavesM, 5 * RaisedLooks.StoreyM) && look.Form == Form.Flat && look.Cover == Cover.Lead, "a house stands as tall and roofed as it was set by hand");
        var own = RaisedLooks.Of(plain, style, SideM, LongM);
        Check.That(own.Storeys < 5, $"where its culture alone gives it {own.Storeys} storeys");
        var drawn = RoofBook.Set(set, RoofBook.Of("house", Manners.Continental, Manners.Continental, SideM, LongM, 0.3f, 0.3f));
        Check.That(drawn == (look.Form, look.Cover), "and the map draws the same roof the raised house has");
        var mesh = new RaisedMesh { PerMetre = Upm };
        RaisedBuildings.Add(mesh, set, new RaisedBuildings.Site(ring, Floor, 0.1f, style));
        float top = mesh.Points.Max(p => p.Y), eaves = Floor + look.EavesM * Upm;
        Check.That(top >= eaves - 1e-3f && top < eaves + 1.5f * Upm, $"its flat roof lies at its eaves ({(top - eaves) / Upm:0.0} m above)");
        Check.That(RaisedLooks.Of(plain with { Roof = "flat", Cover = "thatch" }, style, SideM, LongM).Form != Form.Flat, "a covering that cannot lie flat keeps its pitch");
        Check.That(RaisedLooks.Of(plain with { Roof = "nonsense" }, style, SideM, LongM).Form == own.Form, "and a roof the app does not know leaves the culture's own");
        return Task.CompletedTask;
    }

    static bool Blocked(RaisedMesh m, Vector3 from, Vector3 to)
    {
        for (int i = 0; i + 2 < m.Corners.Count; i += 3)
            if (Geometry3D.SegmentIntersectsTriangle(from, to, m.Points[m.Corners[i]], m.Points[m.Corners[i + 1]], m.Points[m.Corners[i + 2]]).VariantType != Variant.Type.Nil) return true;
        return false;
    }

    [NodeTest]
    static Task A_wall_tower_takes_its_shape_and_storeys_and_a_gatehouse_on_a_deck_stands_on_a_pier_with_the_road_through_it(TestRunner r)
    {
        RaisedMesh Tower(RaisedTowers.Kind kind, int storeys)
        {
            var m = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
            RaisedTowers.Add(m, Manners.Gothic, Vector3.Zero, Vector3.Right, 0.4f, kind, storeys);
            return m;
        }
        Check.Equal(RaisedTowers.Kind.Log, RaisedTowers.KindOf("log", Manners.Gothic), "a tower's own shape wins over its culture's");
        Check.Equal(RaisedTowers.KindOf(Manners.Gothic), RaisedTowers.KindOf(null, Manners.Gothic), "with none it takes its culture's");
        Check.Equal(Looks.TowerShapes.Count, System.Enum.GetValues<RaisedTowers.Kind>().Length, "every tower shape has its model");
        foreach (var kind in System.Enum.GetValues<RaisedTowers.Kind>())
        {
            float usual = Tower(kind, 0).Points.Max(p => p.Y), six = Tower(kind, 6).Points.Max(p => p.Y);
            Check.That(six - usual > 5 * Upm, $"{kind}: six storeys stand taller ({usual / Upm:0.0} m, then {six / Upm:0.0} m)");
        }
        const float BedM = -3, HalfWaterM = 10, SpanM = 24;
        float Ground(Vector3 p) => Mathf.Abs(p.X) < HalfWaterM * Upm ? BedM * Upm : 0;
        Vector3[] ring = [new Vector3(-3, 0, -4.8f) * Upm, new Vector3(-3, 0, 4.8f) * Upm, new Vector3(3, 0, 4.8f) * Upm, new Vector3(3, 0, -4.8f) * Upm];
        var (floor, under) = RaisedArcades.Stood(Upm, Vector3.Zero, Vector3.Right, SpanM, Ground, false, ring);
        Check.That(floor > 1 * Upm, $"the tower stands at the deck's height, above the banks ({floor / Upm:0.0} m)");
        Check.That(under < (BedM - 1) * Upm, $"its pier is founded below the river bed ({under / Upm:0.0} m)");
        var gate = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        RaisedBuildings.Add(gate, House("gatehouse", Manners.Gothic, new Vector2(0.37f, 0.41f)), new RaisedBuildings.Site(ring, floor, under, StyleOf(Manners.Gothic), Pier: true));
        Check.That(gate.Points.Min(p => p.Y) <= under + 0.01f * Upm, "its pier reaches down into the river");
        Vector3 Walk(float x, float z, float y) => new(x * Upm, y, z * Upm);
        float walking = floor + 2 * Upm, beneath = floor - 1.5f * Upm;
        Check.That(!Blocked(gate, Walk(-20, 0, walking), Walk(20, 0, walking)), "the road passes through it along the deck");
        Check.That(Blocked(gate, Walk(0, -20, walking), Walk(0, 20, walking)), "and it stands shut across the deck");
        Check.That(Blocked(gate, Walk(-20, 0, beneath), Walk(20, 0, beneath)), "under the deck its pier is solid");
        var ashore = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        RaisedBuildings.Add(ashore, House("gatehouse", Manners.Gothic, new Vector2(0.37f, 0.41f)), new RaisedBuildings.Site(ring, floor, under, StyleOf(Manners.Gothic)));
        Check.That(ashore.Points.Min(p => p.Y) > floor - Upm, "a gatehouse on the ground has no pier");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Roman_towns_stand_low_with_square_towers_and_a_gatehouse_lets_the_road_through(TestRunner r)
    {
        string roman = StyleOf(Manners.Roman);
        var storeys = Enumerable.Range(0, 40).Select(i => RaisedLooks.Of(House("insula", Manners.Roman, new Vector2(0.2f + i * 0.0137f, 0.4f)), roman, 14, 18).Storeys).ToList();
        Check.That(storeys.Max() <= 3, $"a small Roman town's insulae stand two or three storeys (mean {storeys.Average():0.0})");
        var rome = Enumerable.Range(0, 40)
            .Select(i => RaisedLooks.Of(House("insula", Manners.Roman, new Vector2(0.2f + i * 0.0137f, 0.4f)) with { ReachM = 1500, Core = i % 2 == 0 }, roman, 14, 18).Storeys).ToList();
        Check.That(rome.Min() >= 4 && rome.Max() == 6, $"Rome's insulae stand four to six storeys, within Augustus's seventy feet ({rome.Min()} to {rome.Max()})");
        var square = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        RaisedTowers.Add(square, Manners.Roman, Vector3.Zero, Vector3.Right, 0.4f, RaisedTowers.KindOf(Manners.Roman));
        var round = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        RaisedTowers.Add(round, Manners.Gothic, Vector3.Zero, Vector3.Right, 0.4f, RaisedTowers.KindOf(Manners.Gothic));
        Check.That(square.Points.Max(p => p.Y) < round.Points.Max(p => p.Y), "a Roman wall tower has a low tiled roof, a Gothic one a tall cone");
        var ring = Footprint(Vector3.Zero);
        var gate = new RaisedMesh { PerMetre = Upm, Fine = new RaisedMesh { PerMetre = Upm } };
        RaisedBuildings.Add(gate, House("gatehouse", Manners.Gothic, new Vector2(0.37f, 0.41f)), new RaisedBuildings.Site(ring, 0.2f, 0.1f, StyleOf(Manners.Gothic)));
        var centre = RaisedFrame.Middle(ring) with { Y = 0.2f + 2 * Upm };
        var crossings = new[] { Vector3.Right, Vector3.Back }.Select(d => !Blocked(gate, centre - d * 20 * Upm, centre + d * 20 * Upm)).ToList();
        Check.That(crossings.Count(open => open) == 1, "a gatehouse opens one passage straight through at walking height and stays shut across it");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task Houses_stand_taller_as_the_town_grows_and_in_its_centre_as_their_culture_built(TestRunner r)
    {
        float[] reaches = [0, 300, 700, 1500], picks = Enumerable.Range(0, 10).Select(i => i / 10f + 0.05f).ToArray();
        double Mean(int culture, float reachM, bool core = false) => picks.Average(p => RaisedLooks.StoreysOf("house", culture, p, reachM, core));
        foreach (var culture in Manners.All.Select(m => m.Number))
            for (int i = 1; i < reaches.Length; i++)
                Check.That(Mean(culture, reaches[i]) >= Mean(culture, reaches[i - 1]), $"{Manners.Id(culture)} houses never stand lower in a bigger town ({reaches[i - 1]} m to {reaches[i]} m)");
        Check.That(Mean(Manners.Continental, 0) <= 2 && Mean(Manners.Continental, 1500) >= 5, "a Continental village stands one or two storeys, a great city five or six");
        Check.That(Mean(Manners.Continental, 700, true) > Mean(Manners.Continental, 700), "houses in a city's centre stand taller than at its edge");
        Check.That(Mean(Manners.Tribal, 1500, true) == 1 && Mean(Manners.Japanese, 1500, true) == 2, "tribal steadings stay one storey and Edo houses two however big the place");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_bridge_at_a_medieval_gatehouse_is_a_drawbridge_on_the_map_and_in_3D_and_an_ancient_one_is_not(TestRunner r)
    {
        BuiltThing Gate(int culture, double away)
        {
            var thing = new BuiltThing { Kind = BuiltKinds.Settlement, Settings = { [Manners.Setting] = culture } };
            var at = new Spot(20, 20);
            thing.Parts.Add(BuiltSite.Block("gatehouse", at, new Spot(1, 0), 0.2, 0.15));
            thing.Parts.Add(BuiltSite.Sign("bridge", at + new Spot(0, away), 0));
            return thing;
        }
        string Bridged(int culture, double away = 0.3) => BuiltPainter.ShapesOf(Gate(culture, away), 40, 40, 0.02f).Single(s => s.Kind == PartKinds.Sign).Class;
        Check.That(Bridged(Manners.Gothic) == BuiltShapes.Drawbridge, "a Gothic gate bridge is a drawbridge");
        Check.That(Bridged(Manners.Roman) == "bridge", "a Roman gate bridge stays a bridge");
        Check.That(Bridged(Manners.Gothic, away: 2) == "bridge", "a Gothic bridge a hundred metres from the gate stays a bridge");
        return Task.CompletedTask;
    }

    [NodeTest]
    static Task A_stored_drawbridge_spans_its_length_with_its_posts_and_chains_at_the_gate(TestRunner r)
    {
        var thing = new BuiltThing { Kind = BuiltKinds.Fort, Settings = { [Manners.Setting] = Manners.Roman } };
        thing.Parts.Add(BuiltSite.GateBridge(new Spot(20, 20), new Spot(20, 20.4), true));
        Check.Equal(BuiltShapes.Drawbridge, BuiltPainter.ShapesOf(thing, 40, 40, 0.02f).Single(s => s.Kind == PartKinds.Sign).Class, "a stored drawbridge is drawn as one whatever its culture");
        var bridge = new RaisedMesh { PerMetre = Upm };
        RaisedArcades.Drawbridge(bridge, Vector3.Zero, new Vector3(1, 0, 0), 20, _ => 0, new RaisedMesh.Paint(Colors.White, RaisedCodes.Timber), new RaisedMesh.Paint(Colors.Black, RaisedCodes.Iron));
        var high = bridge.Points.Where(p => p.Y > 3 * Upm).ToList();
        Check.That(high.Count > 0 && high.All(p => p.X < -9 * Upm), "its posts and the chains' high ends stand at the gate end");
        float deck = (bridge.Points.Max(p => p.X) - bridge.Points.Min(p => p.X)) / Upm;
        Check.That(deck > 19.5f, $"its deck spans the 20 m asked ({deck:0.0} m)");
        return Task.CompletedTask;
    }

    static int Doubled(RaisedMesh m)
    {
        var seen = new HashSet<string>();
        int doubled = 0;
        for (int i = 0; i + 2 < m.Corners.Count; i += 3)
        {
            var corners = new[] { m.Points[m.Corners[i]], m.Points[m.Corners[i + 1]], m.Points[m.Corners[i + 2]] };
            if (!seen.Add(string.Join(";", corners.Select(p => $"{p.X:0.0000},{p.Y:0.0000},{p.Z:0.0000}").Order()))) doubled++;
        }
        return doubled;
    }

    const float SpanM = 40, BedM = 4, PileUnderM = 2;

    [NodeTest]
    static Task A_stone_bridge_rises_in_one_hump_with_no_face_laid_twice_and_a_timber_one_stands_on_piles_as_wide_as_its_road(TestRunner r)
    {
        float Bed(Vector3 p) => -Mathf.Max(0, 1 - Mathf.Abs(p.X) / (SpanM / 2 * Upm)) * BedM * Upm;
        var stone = new RaisedMesh { PerMetre = Upm };
        RaisedArcades.Bridge(stone, Vector3.Zero, Vector3.Right, SpanM, RaisedArcades.BridgeWideM, Bed, new RaisedMesh.Paint(Colors.White, (int)Fabric.Stone));
        Check.Equal(0, Doubled(stone), "no face of a stone bridge is laid twice over another, as the two halves once met at the crown");
        var top = stone.Points.MaxBy(p => p.Y);
        Check.That(Mathf.Abs(top.X) < 4 * Upm, $"its deck is highest at the middle ({top.X / Upm:0.0} m off)");
        float lane = RaisedArcades.BridgeWideM * BuiltSite.DeckPercent("lane") / BuiltPart.WholeSize;
        var timber = new RaisedMesh { PerMetre = Upm };
        RaisedArcades.Trestle(timber, Vector3.Zero, Vector3.Right, SpanM, lane, Bed, new RaisedMesh.Paint(Colors.White, RaisedCodes.Timber));
        float across = (timber.Points.Max(p => p.Z) - timber.Points.Min(p => p.Z)) / Upm;
        Check.That(Mathf.Abs(across - lane) < 0.05f, $"a lane's timber bridge is {lane:0.0} m wide ({across:0.0} m)");
        var piles = timber.Points.Where(p => p.Y < Bed(p) - PileUnderM * Upm).Select(p => Mathf.Round(p.X / Upm)).Distinct().Count();
        Check.That(piles >= 6, $"it stands on rows of piles driven into the bed ({piles} rows)");
        Check.Equal(0, Doubled(timber), "no face of a timber bridge is laid twice");
        var thing = new BuiltThing { Kind = BuiltKinds.Road, Settings = { [Manners.Setting] = Manners.Gothic } };
        var span = BuiltSite.Spanning("bridge", new Spot(20, 20), new Spot(20.8, 20));
        span.Surface = Looks.Planks;
        span.SizePercent = BuiltSite.DeckPercent("highway");
        thing.Parts.Add(span);
        var shape = BuiltPainter.ShapesOf(thing, 40, 40, 0.02f).Single(s => s.Kind == PartKinds.Sign);
        Check.That(shape.Paved == Looks.Planks && Mathf.Abs(shape.Wide - span.Size) < 1e-4f && Mathf.Abs(shape.PerMetre - 0.02f) < 1e-6f,
            $"a stored span reaches the 3D in its timber and its road's width, not scaled whole ({shape.Paved}, {shape.Wide:0.00}, {shape.PerMetre})");
        return Task.CompletedTask;
    }

    [NodeTest]
    static async Task Ground_and_building_pictures_are_packed_by_the_app_itself_so_a_release_keeps_them_small(TestRunner r)
    {
        Image Picture(Color c)
        {
            var img = Image.CreateEmpty(64, 64, false, Image.Format.Rgb8);
            img.Fill(c);
            img.GenerateMipmaps();
            return img;
        }
        var packed = RaisedTextures.Packed([Picture(Colors.Red), Picture(Colors.Blue)]);
        Check.That(packed.All(p => p.GetFormat() == Image.Format.Dxt1 && p.HasMipmaps()), $"every picture is block-packed with its mipmaps: {string.Join(", ", packed.Select(p => p.GetFormat()))}");
        var bare = Image.CreateEmpty(64, 64, false, Image.Format.Rgb8);
        var mixed = new List<Image> { Picture(Colors.Red), bare };
        Check.That(ReferenceEquals(RaisedTextures.Packed(mixed)[1], bare) && RaisedTextures.Packed(mixed)[0].GetFormat() == Image.Format.Rgb8, "a set that cannot all be packed stays as it was, so the array keeps one format");
        var layers = new Texture2DArray();
        Check.Equal(Error.Ok, layers.CreateFromImages(new Godot.Collections.Array<Image>(packed)), "the packed pictures make a texture array");
        await r.Frames(1);
    }

    [NodeTest]
    static async Task A_quit_stops_the_packing_and_waits_for_work_still_calling_the_engine(TestRunner r)
    {
        var pictures = new List<Image> { Image.CreateEmpty(64, 64, true, Image.Format.Rgb8), Image.CreateEmpty(64, 64, true, Image.Format.Rgb8) };
        int asked = 0;
        var cut = RaisedTextures.Packed(pictures, () => ++asked > 1);
        Check.That(ReferenceEquals(cut, pictures) && asked == 2, $"packing stops before the next picture once a quit is asked: asked {asked} times");
        Check.That(Assets.WorkersDone(10000), "nothing is left at work from before");
        using var hold = new ManualResetEventSlim();
        bool plainEnded = false, awaitedEnded = false;
        var plain = Assets.Worker(() => { hold.Wait(); plainEnded = true; });
        var awaited = Assets.Worker(async () =>
        {
            await Task.Run(hold.Wait);
            await Task.Delay(60);
            awaitedEnded = true;
        });
        Check.That(!Assets.WorkersDone(60), "work in flight holds a quit");
        _ = Task.Run(() => { Thread.Sleep(120); hold.Set(); });
        try { Assets.Quiesce(); }
        finally { Assets.Quitting = false; }
        Check.That(plainEnded && awaitedEnded, $"the quit went on only once the work had ended: plain {plainEnded}, awaited {awaitedEnded}");
        await Task.WhenAll(plain, awaited);
        Check.Equal(7, await Assets.Worker(() => 7), "work that gives a value gives it");
        Check.That(Assets.WorkersDone(1000), "and nothing is left at work");
        await r.Frames(1);
    }

    [NodeTest]
    static async Task The_3D_map_is_laid_again_whole_when_the_map_scale_or_a_sheet_s_relief_or_its_height_changes(TestRunner r)
    {
        var view = new GameState();
        view.Calibration.UnitsPerMeter = 0.02;
        view.Sheets.Add(new SheetDef { Id = "g", Size = new Size2(40, 40), Relief = "a", Height = 1 });
        var none = new HashSet<string>();
        int before = TableRaised.LayoutOf(view, none);
        Check.Equal(before, TableRaised.LayoutOf(view, none), "the same table keeps its layout");
        view.Sheets[0].Height = 2;
        int taller = TableRaised.LayoutOf(view, none);
        Check.That(taller != before, "a sheet's relief raised higher lays the map again whole");
        view.Sheets[0].Relief = "b";
        int other = TableRaised.LayoutOf(view, none);
        Check.That(other != taller, "a sheet given another relief lays the map again whole");
        view.Calibration.UnitsPerMeter = 0.04;
        Check.That(TableRaised.LayoutOf(view, none) != other, "a new map scale lays the map again whole");
        await r.Frames(1);
    }
}
