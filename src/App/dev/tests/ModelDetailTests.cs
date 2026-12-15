using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class ModelDetailTests
{
    const string U = Layers.Umpire;
    const int Around = 48, Rings = 32;
    const int BoxAcross = 12, Charts = 3, PlateAcross = 16, PlateRim = 5;
    static readonly Vector2 InThePatch = new(0.03f, 0.07f);
    const float Bump = 0.06f, PatchFrom = 0.1f, PatchTo = 0.9f, PatchApart = 2, OnEdge = 1e-5f, Flat = 0.999f;

    static string[] Ball()
    {
        var inv = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        for (int j = 0; j <= Rings; j++)
            for (int i = 0; i < Around; i++)
            {
                double u = Mathf.Tau * i / Around, v = Mathf.Pi * j / Rings;
                var p = new Vector3((float)(System.Math.Sin(v) * System.Math.Cos(u)), (float)System.Math.Cos(v), (float)(System.Math.Sin(v) * System.Math.Sin(u)));
                lines.Add(string.Create(inv, $"v {p.X:0.######} {p.Y:0.######} {p.Z:0.######}"));
                lines.Add(string.Create(inv, $"vn {p.X:0.######} {p.Y:0.######} {p.Z:0.######}"));
            }
        int At(int i, int j) => j * Around + i % Around + 1;
        for (int j = 0; j < Rings; j++)
            for (int i = 0; i < Around; i++)
            {
                int a = At(i, j), b = At(i + 1, j), c = At(i + 1, j + 1), d = At(i, j + 1);
                if (j > 0) lines.Add($"f {a}//{a} {b}//{b} {c}//{c}");
                if (j < Rings - 1) lines.Add($"f {a}//{a} {c}//{c} {d}//{d}");
            }
        return lines.ToArray();
    }

    static string[] RoughBall()
    {
        var inv = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        var points = new List<Vector3>();
        for (int j = 0; j <= Rings; j++)
            for (int i = 0; i < Around; i++)
            {
                double u = Mathf.Tau * i / Around, v = Mathf.Pi * j / Rings, noise = System.Math.Sin(i * 12.9898 + j * 78.233) * 43758.5453;
                float bump = j == 0 || j == Rings ? 1 : 1 + Bump * (float)(noise - System.Math.Floor(noise) - 0.5);
                points.Add(new Vector3((float)(System.Math.Sin(v) * System.Math.Cos(u)), (float)System.Math.Cos(v), (float)(System.Math.Sin(v) * System.Math.Sin(u))) * bump);
                lines.Add(string.Create(inv, $"v {points[^1].X:0.######} {points[^1].Y:0.######} {points[^1].Z:0.######}"));
            }
        int At(int i, int j) => j * Around + i % Around;
        int made = 0, cells = Mathf.CeilToInt(Mathf.Sqrt(2 * Around * Rings));
        void Face(int a, int b, int c)
        {
            var n = (points[b] - points[a]).Cross(points[c] - points[a]).Normalized();
            if (n.Dot(points[a] + points[b] + points[c]) < 0) n = -n;
            lines.Add(string.Create(inv, $"vn {n.X:0.######} {n.Y:0.######} {n.Z:0.######}"));
            Vector2 cell = new(made % cells, made / cells);
            foreach (var at in new[] { new Vector2(PatchFrom, PatchFrom), new Vector2(PatchTo, PatchFrom), new Vector2(PatchFrom, PatchTo) })
                lines.Add(string.Create(inv, $"vt {(cell.X + at.X) / cells:0.######} {(cell.Y + at.Y) / cells:0.######}"));
            made++;
            lines.Add($"f {a + 1}/{made * 3 - 2}/{made} {b + 1}/{made * 3 - 1}/{made} {c + 1}/{made * 3}/{made}");
        }
        for (int j = 0; j < Rings; j++)
            for (int i = 0; i < Around; i++)
            {
                if (j > 0) Face(At(i, j), At(i + 1, j), At(i + 1, j + 1));
                if (j < Rings - 1) Face(At(i, j), At(i + 1, j + 1), At(i, j + 1));
            }
        return lines.ToArray();
    }

    static string[] Box()
    {
        var inv = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        var sides = new[]
        {
            (Vector3.Right, Vector3.Up), (Vector3.Left, Vector3.Up), (Vector3.Up, Vector3.Back),
            (Vector3.Down, Vector3.Back), (Vector3.Back, Vector3.Right), (Vector3.Forward, Vector3.Right),
        };
        int row = BoxAcross + 1;
        for (int f = 0; f < sides.Length; f++)
        {
            var (n, right) = sides[f];
            var up = n.Cross(right);
            lines.Add(string.Create(inv, $"vn {n.X:0} {n.Y:0} {n.Z:0}"));
            for (int j = 0; j < row; j++)
                for (int i = 0; i < row; i++)
                {
                    var p = n + right * (-1 + 2f * i / BoxAcross) + up * (-1 + 2f * j / BoxAcross) + Vector3.Zero;
                    lines.Add(string.Create(inv, $"v {p.X:0.######} {p.Y:0.######} {p.Z:0.######}"));
                    float across = (f % Charts + PatchFrom + (PatchTo - PatchFrom) * i / BoxAcross) / Charts, down = (f / Charts + PatchFrom + (PatchTo - PatchFrom) * j / BoxAcross) / 2;
                    lines.Add(string.Create(inv, $"vt {across:0.######} {down:0.######}"));
                }
            int At(int i, int j) => f * row * row + j * row + i + 1;
            for (int j = 0; j < BoxAcross; j++)
                for (int i = 0; i < BoxAcross; i++)
                {
                    int a = At(i, j), b = At(i + 1, j), c = At(i + 1, j + 1), d = At(i, j + 1);
                    lines.Add($"f {a}/{a}/{f + 1} {b}/{b}/{f + 1} {c}/{c}/{f + 1}");
                    lines.Add($"f {a}/{a}/{f + 1} {c}/{c}/{f + 1} {d}/{d}/{f + 1}");
                }
        }
        return lines.ToArray();
    }

    static string[] Plate()
    {
        var inv = CultureInfo.InvariantCulture;
        var lines = new List<string> { "vn 0 1 0" };
        int row = PlateAcross + 1;
        for (int j = 0; j < row; j++)
            for (int i = 0; i < row; i++) lines.Add(string.Create(inv, $"v {-1 + 2f * i / PlateAcross:0.######} 0 {-1 + 2f * j / PlateAcross:0.######}"));
        foreach (float apart in new[] { 0f, PatchApart })
            for (int j = 0; j < row; j++)
                for (int i = 0; i < row; i++) lines.Add(string.Create(inv, $"vt {apart + (float)i / PlateAcross:0.######} {(float)j / PlateAcross:0.######}"));
        for (int j = 0; j < PlateAcross; j++)
            for (int i = 0; i < PlateAcross; i++)
            {
                bool middle = i >= PlateRim && i < PlateAcross - PlateRim && j >= PlateRim && j < PlateAcross - PlateRim;
                int a = j * row + i + 1, b = a + 1, c = a + row + 1, d = a + row, shift = middle ? row * row : 0;
                lines.Add($"f {a}/{a + shift}/1 {b}/{b + shift}/1 {c}/{c + shift}/1");
                lines.Add($"f {a}/{a + shift}/1 {c}/{c + shift}/1 {d}/{d + shift}/1");
            }
        return lines.ToArray();
    }

    static ArrayMesh Read(string[] lines)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ktable-model-{System.Guid.NewGuid():N}.obj");
        File.WriteAllLines(path, lines);
        try { return ObjLoader.Load(path) ?? throw new TestFailure("the model reads"); }
        finally { BestEffort.DeleteFile(path); }
    }

    static List<(float From, int[] Index)> FarLevels(ArrayMesh mesh)
    {
        var found = new List<(float, int[])>();
        if (!RenderingServer.MeshGetSurface(mesh.GetRid(), 0).TryGetValue("lods", out var lods) || lods.VariantType != Variant.Type.Array) return found;
        int wide = mesh.SurfaceGetArrayLen(0) > ushort.MaxValue + 1 ? sizeof(int) : sizeof(ushort);
        foreach (var lod in lods.AsGodotArray())
        {
            var bytes = lod.AsGodotDictionary()["index_data"].AsByteArray();
            var index = new int[bytes.Length / wide];
            for (int i = 0; i < index.Length; i++) index[i] = wide == sizeof(int) ? System.BitConverter.ToInt32(bytes, i * wide) : System.BitConverter.ToUInt16(bytes, i * wide);
            found.Add((lod.AsGodotDictionary()["edge_length"].AsSingle(), index));
        }
        return found;
    }

    static int Levels(ArrayMesh mesh) => FarLevels(mesh).Count;

    static Vector3[] Points(ArrayMesh mesh, Mesh.ArrayType kind) => mesh.SurfaceGetArrays(0)[(int)kind].AsVector3Array();

    static Vector2[] Coords(ArrayMesh mesh, Mesh.ArrayType kind) => mesh.SurfaceGetArrays(0)[(int)kind].AsVector2Array();

    static float MeanEdge(ArrayMesh read)
    {
        var p = Points(read, Mesh.ArrayType.Vertex);
        double sum = 0;
        for (int t = 0; t < p.Length; t += 3) sum += p[t].DistanceTo(p[t + 1]) + p[t + 1].DistanceTo(p[t + 2]) + p[t + 2].DistanceTo(p[t]);
        return (float)(sum / p.Length);
    }

    static bool Painted(Vector2[] patches, Vector2 at)
    {
        for (int t = 0; t < patches.Length; t += 3)
        {
            Vector2 a = patches[t], b = patches[t + 1], c = patches[t + 2];
            float ab = (b - a).Cross(at - a), bc = (c - b).Cross(at - b), ca = (a - c).Cross(at - c);
            if ((ab >= -OnEdge && bc >= -OnEdge && ca >= -OnEdge) || (ab <= OnEdge && bc <= OnEdge && ca <= OnEdge)) return true;
        }
        return false;
    }

    static void FarLevelsHold(ArrayMesh read, ArrayMesh drawn, string what)
    {
        var own = new HashSet<Vector3>(Points(read, Mesh.ArrayType.Vertex));
        var points = Points(drawn, Mesh.ArrayType.Vertex);
        Check.That(points.All(own.Contains), $"{what}: every point of the drawn model is a point the model had");
        var patches = Coords(read, Mesh.ArrayType.TexUV);
        var coords = Coords(drawn, Mesh.ArrayType.TexUV);
        int lighter = drawn.SurfaceGetArrayIndexLen(0);
        float farther = MeanEdge(read) * 0.49f;
        foreach (var (from, index) in FarLevels(drawn))
        {
            Check.That(index.Length < lighter && from >= farther, $"{what}: each far level is lighter and starts farther than the one before: {index.Length / 3} triangles from {from}");
            (lighter, farther) = (index.Length, from);
            for (int i = 0; i < index.Length; i += 3)
            {
                Vector2 a = coords[index[i]], b = coords[index[i + 1]], c = coords[index[i + 2]];
                foreach (var at in new[] { (a + b + c) / 3, (a + b) / 2, (b + c) / 2, (c + a) / 2 })
                    if (!Painted(patches, at)) throw new TestFailure($"{what}: a far triangle of {index.Length / 3} is painted from outside the model's own patches, at {at}");
            }
        }
    }

    [NodeTest]
    static async Task A_model_is_drawn_from_shared_corners_with_lighter_levels_for_far_views_and_keeps_its_triangles_name_and_bounds(TestRunner r)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ktable-ball-{System.Guid.NewGuid():N}.obj");
        File.WriteAllLines(path, Ball());
        try
        {
            var read = ObjLoader.Load(path) ?? throw new TestFailure("the model reads");
            int corners = read.SurfaceGetArrayLen(0), triangles = corners / 3;
            Check.That(read.SurfaceGetArrayIndexLen(0) == 0 && triangles > 2000, $"as read, every triangle has corners of its own: {triangles} triangles");
            var drawn = ModelDetail.ForDrawing(read);
            Check.Equal(corners, drawn.SurfaceGetArrayIndexLen(0), "the drawn model has every triangle it had");
            Check.That(drawn.SurfaceGetArrayLen(0) < corners / 4, $"its triangles share their corners: {drawn.SurfaceGetArrayLen(0)} points for {corners} corners");
            Check.Equal(read.SurfaceGetName(0), drawn.SurfaceGetName(0), "its surface keeps its name");
            Check.That(drawn.GetAabb().IsEqualApprox(read.GetAabb()), "and its bounds");
            Check.That(drawn.GetFaces().Length == read.GetFaces().Length, "what is picked and stood on is still the whole model");
            Check.That(Levels(drawn) >= 3, $"lighter levels are kept for far views: {Levels(drawn)}");
            Check.That(FarLevels(drawn)[0].From >= MeanEdge(read) * 0.49f, $"the first starts only where the model's own triangles are small on screen: {FarLevels(drawn)[0].From} for edges of {MeanEdge(read)}");
            Check.Equal(0, Levels(read), "the model as read had none");
            Check.That(ModelCache.Get(path) is { } kept && kept.SurfaceGetArrayIndexLen(0) == corners && Levels(kept) >= 3, "pieces are drawn from the lighter model");
            Check.That(ModelCache.Frame(path) is { } frame && frame.SurfaceGetArrayIndexLen(0) == 0 && frame.SurfaceGetArrayLen(0) == corners, "a walking figure's frames stay as read, corner for corner");
        }
        finally { BestEffort.DeleteFile(path); }
        await r.Frames(1);
    }

    [NodeTest]
    static async Task A_rough_model_painted_in_small_patches_gets_far_levels_too_made_of_its_own_points_and_painted_only_from_its_own_patches(TestRunner r)
    {
        var read = Read(RoughBall());
        int corners = read.SurfaceGetArrayLen(0);
        var drawn = ModelDetail.ForDrawing(read);
        Check.Equal(corners, drawn.SurfaceGetArrayIndexLen(0), "the drawn model has every triangle it had");
        var levels = FarLevels(drawn);
        Check.That(levels.Count >= 4, $"a model of facets with a patch of paint to each still gets its far levels: {levels.Count}");
        Check.That(levels[0].Index.Length <= corners / 2 && levels[^1].Index.Length <= corners / 32, $"from half its triangles down to a few: {levels[0].Index.Length / 3} to {levels[^1].Index.Length / 3}");
        FarLevelsHold(read, drawn, "the rough ball");
        Check.That(drawn.GetAabb().IsEqualApprox(read.GetAabb()), "its bounds are kept");
        await r.Frames(1);
    }

    [NodeTest]
    static async Task Far_levels_keep_flat_faces_lit_flat_and_never_stretch_paint_across_a_gap_in_the_picture(TestRunner r)
    {
        var box = Read(Box());
        var drawn = ModelDetail.ForDrawing(box);
        var levels = FarLevels(drawn);
        Check.That(levels.Count >= 1 && levels[^1].Index.Length < drawn.SurfaceGetArrayIndexLen(0) / 8, $"a box of many small triangles gets far levels: {levels.Count}");
        FarLevelsHold(box, drawn, "the box");
        var normals = Points(drawn, Mesh.ArrayType.Normal);
        var points = Points(drawn, Mesh.ArrayType.Vertex);
        foreach (var (_, index) in levels)
            for (int i = 0; i < index.Length; i += 3)
            {
                Vector3 a = points[index[i]], b = points[index[i + 1]], c = points[index[i + 2]];
                var lies = Enumerable.Range(0, 3).Where(k => Mathf.Abs(Mathf.Abs(a[k]) - 1) < OnEdge && Mathf.Abs(b[k] - a[k]) < OnEdge && Mathf.Abs(c[k] - a[k]) < OnEdge).ToList();
                for (int e = 0; e < 3; e++)
                {
                    var n = normals[index[i + e]];
                    Check.That(Mathf.Abs(n[(int)n.Abs().MaxAxisIndex()]) > Flat, $"a far corner of the box is lit as one of its flat faces: {n}");
                    if (lies.Count == 1) Check.That(n[lies[0]] * Mathf.Sign(a[lies[0]]) > Flat, $"and as the face its triangle lies in: {n} for a triangle at {a}, {b}, {c}");
                }
            }

        var plate = Read(Plate());
        var flat = ModelDetail.ForDrawing(plate);
        Check.That(Levels(flat) >= 1, "a plate gets far levels");
        var reach = Points(flat, Mesh.ArrayType.Vertex);
        Vector2 On(int at) => new(reach[at].X, reach[at].Z);
        bool Spans(int[] index, int i) => Painted([On(index[i]), On(index[i + 1]), On(index[i + 2])], InThePatch);
        Check.That(FarLevels(flat).Any(l => Enumerable.Range(0, l.Index.Length / 3).Any(t => Spans(l.Index, t * 3))), "some far triangle lies over the patch that is painted elsewhere in the picture");
        FarLevelsHold(plate, flat, "the plate");
        await r.Frames(1);
    }

    [NodeTest]
    static async Task A_model_with_data_its_far_levels_cannot_carry_is_drawn_whole_without_them(TestRunner r)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int j = 0; j < PlateAcross; j++)
            for (int i = 0; i < PlateAcross; i++)
                foreach (var (x, z) in new[] { (i, j), (i + 1, j), (i + 1, j + 1), (i, j), (i + 1, j + 1), (i, j + 1) })
                {
                    st.SetNormal(Vector3.Up);
                    st.SetUV(new Vector2(x, z) / PlateAcross);
                    st.SetUV2(new Vector2(z, x) / PlateAcross);
                    st.AddVertex(new Vector3(x, 0, z));
                }
        var read = st.Commit();
        var drawn = ModelDetail.ForDrawing(read);
        Check.Equal(read.SurfaceGetArrayLen(0), drawn.SurfaceGetArrayIndexLen(0), "every triangle is drawn");
        Check.Equal(0, Levels(drawn), "without far levels");
        Check.Equal(drawn.SurfaceGetArrayLen(0), Coords(drawn, Mesh.ArrayType.TexUV2).Length, "and its second picture mapping is kept, corner for corner");
        await r.Frames(1);
    }

    static void Figures(PackageStore store)
    {
        var dir = Path.Combine(store.Root, "figures", "assets");
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "ball.obj"), Ball());
        var pack = new PackManifest { Id = "figures", Name = "Figures" };
        pack.Assets["ball"] = new AssetEntry { File = "assets/ball.obj", Kind = "mesh" };
        store.RegisterDef(pack, new PieceDef { Id = "man", Name = "Man", Kind = "model", Mesh = "ball", Size = new Size2(1, 1), Thickness = 1, Shape = "box" });
        store.RegisterDef(pack, new PieceDef
        {
            Id = "cube", Name = "Cube", Kind = "model", Mesh = "ball", Size = new Size2(1, 1), Thickness = 1, Shape = "box", Tags = ["die"],
            Faces = [new DieFace { Value = "1", Up = [0, 1, 0] }, new DieFace { Value = "2", Up = [0, -1, 0] }],
        });
    }

    static StandardMaterial3D Worn(PieceNode n) =>
        n.Model is { Mesh: not null } model && model.GetSurfaceOverrideMaterial(0) is StandardMaterial3D worn ? worn : throw new TestFailure($"the model of {n.Piece.Id} is drawn");

    [NodeTest]
    static async Task Figures_of_one_model_and_tint_wear_the_same_materials_a_figure_tinted_apart_wears_its_own_and_dice_never_share(TestRunner r)
    {
        const string Red = "#FF0000";
        var t = OfflineTable.Make(r, pieces: 0, prepare: Figures, arrange: g =>
        {
            foreach (var (id, def, x) in new[] { ("a", "man", -3), ("b", "man", -1), ("c", "man", 1), ("d1", "cube", 3), ("d2", "cube", 5) })
                g.Layers[U].Add(new PieceInstance { Id = id, Def = def, Pos = new Vec2(x, 0) });
        });
        await r.Frames(6);
        Check.That(ReferenceEquals(Worn(t.Node("a")), Worn(t.Node("b"))) && ReferenceEquals(Worn(t.Node("a")), Worn(t.Node("c"))), "figures alike wear one material, so they are drawn together");
        Check.That(ReferenceEquals(t.Node("a").Model!.Mesh, t.Node("b").Model!.Mesh), "and one model");

        t.S.Do(new SetTint { Layer = U, Id = "c", Value = Red });
        await r.Frames(6);
        var plain = Worn(t.Node("a"));
        Check.That(!ReferenceEquals(Worn(t.Node("c")), plain), "a figure tinted apart wears a material of its own");
        Check.That(Worn(t.Node("c")).AlbedoColor.IsEqualApprox(Colors.Red) && plain.AlbedoColor.IsEqualApprox(Colors.White), $"its tint is its own and leaves the others': {Worn(t.Node("c")).AlbedoColor} beside {plain.AlbedoColor}");
        Check.That(ReferenceEquals(Worn(t.Node("b")), plain), "the others still share theirs");
        t.S.Do(new SetTint { Layer = U, Id = "c", Value = null });
        await r.Frames(6);
        Check.That(ReferenceEquals(Worn(t.Node("c")), plain), "with its tint taken off it shares again");

        Check.That(!ReferenceEquals(Worn(t.Node("d1")), Worn(t.Node("d2"))), "each die wears its own material");
        t.S.Do(new SetTint { Layer = U, Id = "d1", Value = Red });
        await r.Frames(6);
        Check.That(Worn(t.Node("d1")).AlbedoColor.IsEqualApprox(Colors.Red) && Worn(t.Node("d2")).AlbedoColor.IsEqualApprox(Colors.White), "a die tinted leaves the other die as it was");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
        t.Table.QueueFree();
    }
}
