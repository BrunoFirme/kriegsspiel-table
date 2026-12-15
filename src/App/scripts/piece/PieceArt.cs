using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KTable.App;

public sealed class PieceArt
{
    public static List<Vector2> Outline(string shape, float w, float h) =>
        KTable.Client.Geometry.PieceShapes.Outline(shape, w, h).ConvertAll(p => new Vector2(p.X, p.Y));

    readonly Assets _assets;
    public PieceArt(Assets assets) => _assets = assets;

    public PieceLook Look { get; } = new();

    public static readonly Color Placeholder = new(0.62f, 0.60f, 0.56f);

    readonly Dictionary<(string shape, float w, float h, float t, bool sameUnderside), ArrayMesh> _slabs = new();
    readonly Dictionary<(Vector2 size, bool flip), PlaneMesh> _planes = new();
    readonly Dictionary<(string tex, float w, float h, float t), ArrayMesh?> _walls = new();
    readonly Dictionary<(string pkg, string rel, int size, Color tint, bool scissor, bool oneSided), StandardMaterial3D> _prints = new();
    readonly Dictionary<Color, StandardMaterial3D> _edges = new();
    readonly Dictionary<ModelLook, ModelSkin> _skins = new();

    readonly Dictionary<(string shape, float w, float h, bool under, bool sameUnderside), ArrayMesh> _caps = new();

    public int Meshes => _slabs.Count + _planes.Count + _walls.Count + _caps.Count;
    public int Materials => _prints.Count + _edges.Count;

    internal ModelSkin Skin(ModelLook look, KTable.Core.Model.PieceDef def) => _skins.TryGetValue(look, out var had) ? had : _skins[look] = new ModelSkin(_assets, look, def, die: false);

    public ArrayMesh Slab(string shape, float w, float h, float t, bool sameUnderside)
    {
        var key = (shape, w, h, t, sameUnderside);
        if (_slabs.TryGetValue(key, out var m)) return m;
        return _slabs[key] = BuildSlab(Outline(shape, w, h), w, h, t, sameUnderside);
    }

    static readonly Vector3 TurnedOver = new(0, 0, 180);

    public (Mesh Face, Mesh Under, Vector3 UnderTurn) FarFaces(string shape, Vector2 footprint, bool sameUnderside)
    {
        if (shape is "box" or "alpha") return (Plane(footprint), Plane(footprint, flip: sameUnderside), sameUnderside ? Vector3.Zero : TurnedOver);
        return (Cap(shape, footprint.X, footprint.Y, under: false, sameUnderside), Cap(shape, footprint.X, footprint.Y, under: true, sameUnderside), Vector3.Zero);
    }

    ArrayMesh Cap(string shape, float w, float h, bool under, bool sameUnderside)
    {
        var key = (shape, w, h, under, sameUnderside);
        if (_caps.TryGetValue(key, out var m)) return m;
        var mesh = new ArrayMesh();
        AddCap(mesh, Outline(shape, w, h), w, h, 0, under, sameUnderside);
        return _caps[key] = mesh;
    }

    public PlaneMesh Plane(Vector2 size, bool flip = false)
    {
        var key = (size, flip);
        if (_planes.TryGetValue(key, out var m)) return m;
        return _planes[key] = new PlaneMesh { Size = size, FlipFaces = flip };
    }

    internal static Color PictureTint(bool tintsPictures, bool spoken, Color tint, Color layer) =>
        tintsPictures ? tint : spoken ? layer with { A = 0 } : layer;

    public ArrayMesh? Walls(string texKey, AlphaMask mask, float w, float h, float t)
    {
        var key = (texKey, w, h, t);
        if (_walls.TryGetValue(key, out var m)) return m;
        return _walls[key] = SilhouetteWalls(mask, w, h, t);
    }

    readonly Dictionary<(List<List<KTable.Core.Model.Vec2>> outline, float w, float h, float t), ArrayMesh?> _outlineWalls = new();

    public ArrayMesh? Walls(List<List<KTable.Core.Model.Vec2>> outline, float w, float h, float t)
    {
        var key = (outline, w, h, t);
        if (_outlineWalls.TryGetValue(key, out var m)) return m;
        return _outlineWalls[key] = OutlineWalls(outline, w, h, t);
    }

    readonly Dictionary<(List<List<KTable.Core.Model.Vec2>> outline, float w, float h, float t), ArrayMesh?> _pictureWalls = new();

    public ArrayMesh? PictureWalls(List<List<KTable.Core.Model.Vec2>> outline, float w, float h, float t)
    {
        var key = (outline, w, h, t);
        if (_pictureWalls.TryGetValue(key, out var m)) return m;
        return _pictureWalls[key] = PictureWallsOf(outline, w, h, t);
    }

    internal static ArrayMesh? PictureWallsOf(List<List<KTable.Core.Model.Vec2>> outline, float w, float h, float t)
    {
        const int Fewest = 3;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int quads = 0;
        foreach (var loop in outline.Where(l => l.Count >= Fewest))
        {
            Vector3 P(KTable.Core.Model.Vec2 g, float y) => new(((float)g.X - 0.5f) * w, y, ((float)g.Z - 0.5f) * h);
            double area = 0;
            for (int i = 0; i < loop.Count; i++) area += loop[i].X * loop[(i + 1) % loop.Count].Z - loop[(i + 1) % loop.Count].X * loop[i].Z;
            for (int i = 0; i < loop.Count; i++)
            {
                var (a, b) = (loop[i], loop[(i + 1) % loop.Count]);
                var (ua, ub) = (new Vector2((float)a.X, (float)a.Z), new Vector2((float)b.X, (float)b.Z));
                var along = P(b, 0) - P(a, 0);
                var outward = (area > 0 ? new Vector3(along.Z, 0, -along.X) : new Vector3(-along.Z, 0, along.X)).Normalized();
                st.SetNormal(outward);
                foreach (var (v, uv) in new[] { (P(a, 0), ua), (P(b, 0), ub), (P(b, t), ub), (P(a, 0), ua), (P(b, t), ub), (P(a, t), ua) }) { st.SetUV(uv); st.AddVertex(v); }
                foreach (var (v, uv) in new[] { (P(a, 0), ua), (P(b, t), ub), (P(b, 0), ub), (P(a, 0), ua), (P(a, t), ua), (P(b, t), ub) }) { st.SetUV(uv); st.AddVertex(v); }
                quads++;
            }
        }
        if (quads == 0) return null;
        var mesh = new ArrayMesh();
        st.Commit(mesh);
        return mesh;
    }

    internal static ArrayMesh? OutlineWalls(List<List<KTable.Core.Model.Vec2>> outline, float w, float h, float t)
    {
        const int Fewest = 3;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int quads = 0;
        foreach (var loop in outline.Where(l => l.Count >= Fewest))
        {
            Vector3 P(KTable.Core.Model.Vec2 g, float y) => new(((float)g.X - 0.5f) * w, y, ((float)g.Z - 0.5f) * h);
            for (int i = 0; i < loop.Count; i++)
            {
                var a = loop[i];
                var b = loop[(i + 1) % loop.Count];
                foreach (var v in new[] { P(a, 0), P(b, 0), P(b, t), P(a, 0), P(b, t), P(a, t) }) st.AddVertex(v);
                quads++;
            }
        }
        if (quads == 0) return null;
        st.GenerateNormals();
        var mesh = new ArrayMesh();
        st.Commit(mesh);
        return mesh;
    }

    internal static ArrayMesh? SilhouetteWalls(AlphaMask mask, float w, float h, float t)
    {
        const int N = AlphaMask.N;
        bool S(int x, int y) => x >= 0 && y >= 0 && x < N && y < N && mask.Solid[y * N + x];
        var next = new Dictionary<(int, int), List<(int, int)>>();
        void Edge(int x0, int y0, int x1, int y1)
        {
            if (!next.TryGetValue((x0, y0), out var l)) next[(x0, y0)] = l = new List<(int, int)>();
            l.Add((x1, y1));
        }
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                if (!S(x, y)) continue;
                if (!S(x, y - 1)) Edge(x, y, x + 1, y);
                if (!S(x + 1, y)) Edge(x + 1, y, x + 1, y + 1);
                if (!S(x, y + 1)) Edge(x + 1, y + 1, x, y + 1);
                if (!S(x - 1, y)) Edge(x, y + 1, x, y);
            }
        if (next.Count == 0) return null;
        var loops = new List<List<Vector2>>();
        while (next.Count > 0)
        {
            var start = next.Keys.First();
            var loop = new List<Vector2>();
            var at = start;
            while (next.TryGetValue(at, out var outs) && outs.Count > 0)
            {
                loop.Add(new Vector2(at.Item1, at.Item2));
                var to = outs[^1];
                outs.RemoveAt(outs.Count - 1);
                if (outs.Count == 0) next.Remove(at);
                at = to;
                if (at == start) break;
            }
            if (loop.Count >= 3) loops.Add(loop);
        }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int quads = 0;
        foreach (var raw in loops)
        {
            var pts = raw;
            for (int pass = 0; pass < 4; pass++)
            {
                var sm = new List<Vector2>(pts.Count);
                for (int i = 0; i < pts.Count; i++) sm.Add((pts[(i + pts.Count - 1) % pts.Count] + pts[i] * 2 + pts[(i + 1) % pts.Count]) / 4);
                pts = sm;
            }
            var thin = new List<Vector2>();
            for (int i = 0; i < pts.Count; i++)
            {
                var prev = thin.Count > 0 ? thin[^1] : pts[^1];
                var nxt = pts[(i + 1) % pts.Count];
                var d = nxt - prev;
                float dev = d.LengthSquared() < 1e-6f ? 0 : Mathf.Abs(d.Cross(pts[i] - prev)) / d.Length();
                if (dev > 0.08f || thin.Count == 0) thin.Add(pts[i]);
            }
            if (thin.Count < 3) continue;
            Vector3 P(Vector2 g, float y) => new((g.X / N - 0.5f) * w, y, (g.Y / N - 0.5f) * h);
            for (int i = 0; i < thin.Count; i++)
            {
                var a = thin[i];
                var b = thin[(i + 1) % thin.Count];
                var a0 = P(a, 0);
                var b0 = P(b, 0);
                var a1 = P(a, t);
                var b1 = P(b, t);
                foreach (var v in new[] { a0, b0, b1, a0, b1, a1 }) st.AddVertex(v);
                quads++;
            }
        }
        if (quads == 0) return null;
        st.GenerateNormals();
        var mesh = new ArrayMesh();
        st.Commit(mesh);
        return mesh;
    }

    public StandardMaterial3D Print(string? pkg, string? rel, int size, Color tint, bool scissor, bool oneSided = false)
    {
        var key = (pkg ?? "", rel ?? "", size, tint, scissor, oneSided);
        if (_prints.TryGetValue(key, out var m)) return m;
        m = new StandardMaterial3D
        {
            Roughness = 1f, Metallic = 0f, SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            AlbedoColor = tint,
            Transparency = SeeThrough(tint) ? BaseMaterial3D.TransparencyEnum.Alpha : scissor ? BaseMaterial3D.TransparencyEnum.AlphaScissor : BaseMaterial3D.TransparencyEnum.Disabled,
            AlphaScissorThreshold = 0.5f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            TextureRepeat = false,
            CullMode = oneSided ? BaseMaterial3D.CullModeEnum.Back : BaseMaterial3D.CullModeEnum.Disabled,
        };
        _prints[key] = m;
        if (pkg != null && rel != null)
        {
            _assets.Texture(pkg, rel, _ => Dress(key, m), maxSize: size);
            Dress(key, m);
        }
        return m;
    }

    MutedFaces? _muted;

    public bool TextMuted { get; private set; }

    public bool FacesPending => _muted is { Pending: true };

    public void MuteText(bool on, Node host)
    {
        _muted ??= new MutedFaces(_assets, host);
        _muted.Host = host;
        if (TextMuted == on) return;
        TextMuted = on;
        foreach (var (key, m) in _prints) Dress(key, m);
    }

    void Dress((string pkg, string rel, int size, Color tint, bool scissor, bool oneSided) key, StandardMaterial3D m)
    {
        if (key.pkg.Length == 0 || key.rel.Length == 0) return;
        var muted = TextMuted ? _muted!.Texture(key.pkg, key.rel, () => Dress(key, m)) : null;
        var tex = muted ?? _assets.Texture(key.pkg, key.rel, null, maxSize: key.size);
        if (tex == null) { m.AlbedoColor = Placeholder * key.tint; return; }
        m.AlbedoTexture = tex;
        m.AlbedoColor = key.tint;
    }

    public StandardMaterial3D Edge(Color c)
    {
        if (_edges.TryGetValue(c, out var m)) return m;
        return _edges[c] = new StandardMaterial3D
        {
            AlbedoColor = c, Roughness = 1f, Metallic = 0f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Transparency = SeeThrough(c) ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        };
    }

    const float Opaque = 0.999f, FullCut = 0.98f;

    public static bool SeeThrough(Color tint) => tint.A < Opaque;

    public static void Wear(MeshInstance3D node, ArrayMesh mesh, StandardMaterial3D basis, List<StandardMaterial3D> worn, float unitsPerMesh = 1)
    {
        node.Mesh = mesh;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            if (ObjLoader.Surface(mesh, s).Draw is var draw && draw == KTable.Core.Model.SurfaceDraw.Plain) continue;
            var own = Drawn(basis, draw);
            worn.Add(own);
            node.SetSurfaceOverrideMaterial(s, own);
        }
        FinishGrain.Fit(worn, unitsPerMesh);
    }

    public static StandardMaterial3D Drawn(StandardMaterial3D basis, KTable.Core.Model.SurfaceDraw draw)
    {
        var m = (StandardMaterial3D)basis.Duplicate();
        m.CullMode = draw.OneSided ? BaseMaterial3D.CullModeEnum.Back : BaseMaterial3D.CullModeEnum.Disabled;
        if (draw.Metal) PieceFinish.Wear(m, PieceFinish.Metal);
        if (draw.Grain is { } grain) FinishGrain.Wear(m, grain);
        if (basis.Transparency == BaseMaterial3D.TransparencyEnum.Alpha) return m;
        m.Transparency = draw.Alpha switch
        {
            KTable.Core.Model.SurfaceAlpha.Opaque => BaseMaterial3D.TransparencyEnum.Disabled,
            KTable.Core.Model.SurfaceAlpha.Blend => BaseMaterial3D.TransparencyEnum.Alpha,
            _ => BaseMaterial3D.TransparencyEnum.AlphaScissor,
        };
        m.AlphaScissorThreshold = Mathf.Min((float)draw.Cutoff, FullCut);
        return m;
    }

    public void Clear()
    {
        _slabs.Clear();
        _planes.Clear();
        _walls.Clear();
        _prints.Clear();
        _edges.Clear();
        _skins.Clear();
    }

    static ArrayMesh BuildSlab(List<Vector2> outline, float w, float h, float t, bool sameUnderside)
    {
        var mesh = new ArrayMesh();
        AddCap(mesh, outline, w, h, t, under: false, sameUnderside: true);
        var side = new SurfaceTool();
        side.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < outline.Count; i++)
        {
            var a = outline[i];
            var b = outline[(i + 1) % outline.Count];
            var a0 = new Vector3(a.X, 0, a.Y);
            var b0 = new Vector3(b.X, 0, b.Y);
            var a1 = a0 with { Y = t };
            var b1 = b0 with { Y = t };
            foreach (var v in new[] { a0, b0, b1, a0, b1, a1 }) side.AddVertex(v);
        }
        side.GenerateNormals();
        side.Commit(mesh);
        AddCap(mesh, outline, w, h, 0, under: true, sameUnderside);
        return mesh;
    }

    static void AddCap(ArrayMesh mesh, List<Vector2> outline, float w, float h, float y, bool under, bool sameUnderside)
    {
        var cap = new SurfaceTool();
        cap.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 1; i + 1 < outline.Count; i++)
            foreach (var p in under ? new[] { outline[0], outline[i + 1], outline[i] } : new[] { outline[0], outline[i], outline[i + 1] })
            {
                cap.SetUV(new Vector2(under && !sameUnderside ? 0.5f - p.X / w : p.X / w + 0.5f, p.Y / h + 0.5f));
                cap.SetNormal(under ? Vector3.Down : Vector3.Up);
                cap.AddVertex(new Vector3(p.X, y, p.Y));
            }
        cap.Commit(mesh);
    }
}
