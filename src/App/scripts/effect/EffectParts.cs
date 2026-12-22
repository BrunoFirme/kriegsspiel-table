using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client;
using KTable.Client.Effects;
using KTable.Core.Model;

namespace KTable.App;

public static partial class EffectFx
{
    const int MostTrailParticles = 6000;
    const int TrailFps = 60;
    const int AcrossTexels = 64;

    static List<Emitter> Volley(Node3D host, VolleySpec v, Texture2D? own, float span, float rise)
    {
        var made = new List<Emitter>();
        var node = new EffectVolley();
        host.AddChild(node);
        GpuParticles3D Fed(EffectLayer l, ImageTexture points)
        {
            var each = l.Copy();
            each.Amount = Mathf.Clamp(l.Amount * v.Shots.Count, 1, MostTrailParticles);
            var m = Emit(node, each, own, span, rise, 0);
            if (m.Node.ProcessMaterial is ParticleProcessMaterial pm)
            {
                pm.EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Points;
                pm.EmissionPointTexture = points;
                pm.EmissionPointCount = 1;
            }
            m.Node.FixedFps = TrailFps;
            m.Node.Emitting = false;
            made.Add(m);
            return m.Node;
        }
        node.Setup(v, own, Fed);
        return made;
    }

    internal static GradientTexture1D Across((float at, Rgba c)[] stops) => new()
    {
        Width = AcrossTexels,
        Gradient = new Gradient { Offsets = stops.Select(s => s.at).ToArray(), Colors = stops.Select(s => new Color(s.c.R, s.c.G, s.c.B, s.c.A)).ToArray() },
    };

    internal static int PatternOf(string? along) => along switch { EffectLineDef.Streaks => 1, EffectLineDef.Torn => 2, EffectLineDef.Dashes => 3, _ => 0 };

    static string LayersKey(EffectDef e, List<EffectLayerDef> layers) => "layers|" + e.Color + "|" + string.Join(";", layers.Select(LayerKey));

    static string LayerKey(EffectLayerDef l)
    {
        string look = l.Line is { } line ? line.Path + line.Along + string.Join(",", line.Across.Select(s => s.Colour))
            : l.Surface is { } surface ? surface.Shape + surface.Colour + (surface.Fill > IconFilled)
            : l.Light is { } light ? light.Colour
            : l.Flight is { } flight ? $"{flight.From}{flight.To}{flight.Arc}" + string.Join(",", flight.Layers.Select(LayerKey))
            : l.Particles!.Sprite + MidColour(l).ToHtml();
        return l.Type + (l.Hidden || l.OnPlay ? "-" : "+") + look + l.Tinted;
    }

    static Color MidColour(EffectLayerDef l)
    {
        if (l.Colours is not { Count: > 0 } colours) return Colors.White;
        var seen = colours.Select(s => Coords.ParseColor(s.Colour, Colors.White)).OrderByDescending(c => c.A).First();
        return seen with { A = Mathf.Max(seen.A, IconLeastSeen) };
    }

    static Color Seen(IEnumerable<EffectStop> stops, bool first)
    {
        var all = stops.Select(s => Coords.ParseColor(s.Colour, Colors.White)).Where(c => c.A > 0.05f).ToList();
        if (all.Count == 0) return Colors.White;
        return (first ? all[0] : all[^1]) with { A = 1 };
    }

    const float IconLeastSeen = 0.6f, IconLineStart = 0.14f, IconLineSpan = 0.72f, IconTop = 0.14f, IconFoot = 0.84f;
    const int IconLineDots = 16, IconArcDots = 44, IconFan = 6, IconTrailDots = 7;

    static void PaintLayers(float[] acc, List<EffectLayerDef> layers, Color tint)
    {
        Color Toned(Color c, bool tinted) => tinted ? c * tint with { A = 1 } : c with { A = 1 };
        foreach (var l in layers.Where(l => !l.Hidden && !l.OnPlay))
        {
            if (l.Line is { } line)
            {
                Color edge = Toned(Seen(line.Across, first: false), l.Tinted), middle = Toned(Seen(line.Across, first: true), l.Tinted);
                for (int i = 0; i <= IconPathDots; i++)
                {
                    float t = i / (float)IconPathDots;
                    if (line.Along == EffectLineDef.Dashes && i / 3 % 2 == 1) continue;
                    var (x, y) = IconPath(line.Path, t);
                    Stamp(acc, "spark", edge, x, y, 0.22f, true);
                    Stamp(acc, "spark", middle, x, y, 0.09f, true);
                }
            }
            else if (l.Surface is { } surface) PaintSurface(acc, surface.Shape, Toned(Coords.ParseColor(surface.Colour, Colors.White), l.Tinted), surface.Fill > IconFilled);
            else if (l.Flight is { } flight)
            {
                var rider = flight.Layers.FirstOrDefault(c => c.Particles != null && c.Shown == EffectLayerDef.AtHead);
                PaintFlight(acc, flight, rider != null ? Toned(MidColour(rider), rider.Tinted) : Colors.White);
            }
            else if (l.Light is { } light)
            {
                var c = Toned(Coords.ParseColor(light.Colour, Colors.White), l.Tinted);
                Stamp(acc, "flash", c with { A = 0.8f }, 0.5f, 0.5f, 0.95f, true);
                Stamp(acc, "spark", c, 0.5f, 0.5f, 0.3f, true);
            }
            else if (l.Particles is { } p)
            {
                string sprite = p.Sprite == ParticlesDef.OwnPicture ? "puff" : p.Sprite;
                var seen = MidColour(l);
                var c = l.Tinted ? seen * tint with { A = seen.A } : seen;
                if (sprite == "flash") Stamp(acc, sprite, c, 0.5f, 0.5f, 0.95f, p.Add);
                else if (sprite is "spark" or "drop" or "streak")
                    foreach (var (x, y) in IconScatter) Stamp(acc, sprite, c, x, y, 0.2f, p.Add);
                else
                    foreach (var (x, y) in new[] { (0.36f, 0.62f), (0.62f, 0.5f), (0.5f, 0.3f) }) Stamp(acc, sprite, c, x, y, 0.44f, p.Add);
            }
        }
    }

    static readonly (float X, float Y)[] IconScatter = { (0.5f, 0.2f), (0.3f, 0.36f), (0.68f, 0.34f), (0.44f, 0.54f), (0.74f, 0.6f), (0.26f, 0.7f), (0.56f, 0.78f) };
    const float IconDot = 0.12f, IconTrail = 0.13f, IconHead = 0.22f;

    const int IconPathDots = 24, IconJags = 6;
    const float IconFilled = 0.2f;

    static (float X, float Y) IconPath(string? path, float t)
    {
        float x = IconLineStart + IconLineSpan * t, y = IconFoot - IconLineSpan * t;
        return path switch
        {
            EffectLineDef.Bowed => (x, IconFoot - 0.12f - 0.56f * 4 * t * (1 - t)),
            EffectLineDef.Jagged => (0.5f + (Mathf.PosMod(Mathf.Floor(t * IconJags), 2) * 2 - 1) * 0.16f * (1 - Mathf.Abs(Mathf.PosMod(t * IconJags, 1) * 2 - 1)), IconTop + (IconFoot - IconTop) * t),
            EffectLineDef.Waving => (x, 0.5f + 0.2f * Mathf.Sin(t * Mathf.Tau * 2)),
            _ => (x, y),
        };
    }

    static void PaintSurface(float[] acc, string shape, Color c, bool filled)
    {
        void Dot(float x, float y) => Stamp(acc, "spark", c, x, y, IconDot, true);
        void Side(float x0, float y0, float x1, float y1)
        {
            for (int i = 0; i <= IconLineDots; i++) Dot(Mathf.Lerp(x0, x1, i / (float)IconLineDots), Mathf.Lerp(y0, y1, i / (float)IconLineDots));
        }
        void Round(float cx, float cy, float rx, float ry, float turn)
        {
            for (int i = 0; i <= IconArcDots; i++) Dot(cx + rx * Mathf.Cos(turn * i / IconArcDots), cy - ry * Mathf.Sin(turn * i / IconArcDots));
        }
        switch (shape)
        {
            case SurfaceDef.Block:
                Side(0.2f, 0.28f, 0.8f, 0.28f);
                Side(0.2f, IconFoot, 0.8f, IconFoot);
                Side(0.2f, 0.28f, 0.2f, IconFoot);
                Side(0.8f, 0.28f, 0.8f, IconFoot);
                break;
            case SurfaceDef.Ball:
                Round(0.5f, 0.5f, 0.34f, 0.34f, Mathf.Tau);
                break;
            case SurfaceDef.Disc:
                Round(0.5f, 0.6f, 0.38f, 0.16f, Mathf.Tau);
                if (filled) Stamp(acc, "mist", c with { A = 0.7f }, 0.5f, 0.6f, 0.7f, true);
                break;
            case SurfaceDef.Column:
                Side(0.36f, IconTop, 0.36f, IconFoot);
                Side(0.64f, IconTop, 0.64f, IconFoot);
                Round(0.5f, IconFoot, 0.14f, 0.05f, Mathf.Tau);
                break;
            case SurfaceDef.Cone:
                Side(0.5f, IconFoot, 0.22f, IconTop);
                Side(0.5f, IconFoot, 0.78f, IconTop);
                Round(0.5f, IconTop, 0.28f, 0.06f, Mathf.Tau);
                break;
            case SurfaceDef.Wall:
                Side(0.16f, 0.36f, 0.84f, 0.2f);
                Side(0.16f, IconFoot, 0.84f, IconFoot - 0.16f);
                Side(0.16f, 0.36f, 0.16f, IconFoot);
                Side(0.84f, 0.2f, 0.84f, IconFoot - 0.16f);
                break;
            default:
                Round(0.5f, IconFoot, 0.38f, 0.56f, Mathf.Pi);
                break;
        }
    }

    static void PaintFlight(float[] acc, FlightDef flight, Color head)
    {
        var trail = head with { A = 0.8f };
        double fall = flight.From.Y - flight.To.Y, over = Math.Sqrt(Math.Pow(flight.From.X - flight.To.X, 2) + Math.Pow(flight.From.Z - flight.To.Z, 2));
        if (Math.Abs(fall) > over)
        {
            float from = fall > 0 ? IconTop : IconFoot, to = fall > 0 ? IconFoot : IconTop;
            for (int k = 0; k <= IconFan; k++)
            {
                float ex = IconLineStart + IconLineSpan * k / IconFan, ey = to - (k % 2) * 0.1f * Math.Sign(fall);
                for (int i = 1; i <= IconTrailDots; i++)
                {
                    float t = i / (float)IconTrailDots;
                    Stamp(acc, "spark", trail, Mathf.Lerp(0.5f, ex, t), Mathf.Lerp(from, ey, t * t), IconTrail, true);
                }
                Stamp(acc, "spark", head, ex, ey, IconHead, true);
            }
            return;
        }
        for (int k = 0; k < 3; k++)
        {
            float high = flight.Arc > 0 ? 0.62f - k * 0.16f : 0, y0 = flight.Arc > 0 ? IconFoot : 0.3f + k * 0.2f, x1 = flight.Arc > 0 ? 0.86f - k * 0.12f : 0.82f;
            for (int i = 0; i <= IconLineDots; i++)
            {
                float t = i / (float)IconLineDots;
                Stamp(acc, "spark", trail, Mathf.Lerp(IconLineStart, x1, t), y0 - high * 4 * t * (1 - t), IconTrail, true);
            }
            Stamp(acc, "spark", head, x1, y0, IconHead, true);
        }
    }

    static void Line(Node3D host, LineSpec b, float seed)
    {
        var node = new EffectLine();
        host.AddChild(node);
        node.Setup(b, seed);
    }

    static void Surface(Node3D host, SurfaceSpec s, float seed)
    {
        var node = new EffectSurface();
        host.AddChild(node);
        node.Setup(s, seed);
    }
}

public partial class EffectLine : MeshInstance3D
{
    const float LightFade = 1.0f, LightEnergy = 0.9f, LightsApart = 0.3f, LightsAbove = 0.16f;
    const int MostLights = 24;
    static readonly Shader Look = GD.Load<Shader>("res://shaders/effect_line.gdshader");
    static readonly BoxMesh Volume = new() { Size = Vector3.One };

    readonly ShaderMaterial _material = new() { Shader = Look };
    readonly List<OmniLight3D> _lights = new();
    readonly Vector3[] _sent = new Vector3[LinePath.Most];
    LineSpec _spec = new();
    float _seed, _lightEnergy, _reach;
    double _t;

    public void Setup(LineSpec b, float seed)
    {
        Mesh = Volume;
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        Layers = Table.WorldLayer;
        (_spec, _seed) = (b, seed);
        float grown = b.Life.Curve is { } curve ? curve.Max(k => k.y) : 1;
        _reach = b.Width * grown * Mathf.Max(1, 1 + b.Widens) + (b.Path == null ? 0 : Mathf.Abs(b.Bend));
        _material.SetShaderParameter("across_look", EffectFx.Across(b.Across));
        _material.SetShaderParameter("pattern", EffectFx.PatternOf(b.Along));
        _material.SetShaderParameter("strength", b.Along == null ? 0 : b.Strength);
        _material.SetShaderParameter("pattern_size", b.PatternSize);
        _material.SetShaderParameter("run", b.Run);
        _material.SetShaderParameter("glow", b.Glow);
        _material.SetShaderParameter("body", b.Body);
        _material.SetShaderParameter("flicker", b.Flicker);
        _material.SetShaderParameter("soft_start", b.SoftStart);
        _material.SetShaderParameter("soft_end", b.SoftEnd);
        _material.SetShaderParameter("widen", b.Widens);
        _material.SetShaderParameter("seed", seed);
        _t = b.Life.Phase;
        float length = System.Numerics.Vector3.Distance(b.From, b.To), apart = Mathf.Max(b.LightRange * LightsApart, 0.01f);
        int lights = b.LightRange > 0 ? Mathf.Clamp(Mathf.CeilToInt(length / apart), 1, MostLights) : 0;
        _lightEnergy = lights > 0 ? LightEnergy * Mathf.Max(length / lights, apart) / apart : 0;
        for (int i = 0; i < lights; i++)
        {
            var light = new OmniLight3D { LightColor = new Color(b.LightColor.R, b.LightColor.G, b.LightColor.B), OmniRange = b.LightRange, OmniAttenuation = LightFade, ShadowEnabled = false };
            AddChild(light);
            _lights.Add(light);
        }
        SetProcess(Moves);
        Shine();
    }

    bool Moves => !_spec.Life.Still || !_spec.Lit || LinePath.Moves(_spec);

    public override void _Ready() => SetProcess(Moves);

    void Shine()
    {
        var now = _spec.Life.At(_t);
        var path = LinePath.Points(_spec, _t, _seed);
        if (now.Turned != 0)
        {
            var middle = (_spec.From + _spec.To) / 2;
            var turn = System.Numerics.Matrix4x4.CreateRotationY(Mathf.DegToRad(now.Turned));
            for (int i = 0; i < path.Length; i++) path[i] = middle + System.Numerics.Vector3.Transform(path[i] - middle, turn);
        }
        var box = new Aabb(new Vector3(path[0].X, path[0].Y, path[0].Z), Vector3.Zero);
        for (int i = 0; i < path.Length; i++)
        {
            _sent[i] = new Vector3(path[i].X, path[i].Y, path[i].Z);
            box = box.Expand(_sent[i]);
        }
        box = box.Grow(_reach);
        CustomAabb = box;
        _material.SetShaderParameter("points", _sent);
        _material.SetShaderParameter("count", path.Length);
        _material.SetShaderParameter("box_middle", box.GetCenter());
        _material.SetShaderParameter("box_size", box.Size);
        _material.SetShaderParameter("width", _spec.Width * now.Size);
        _material.SetShaderParameter("lit", now.Shown);
        _material.SetShaderParameter("tint", new Vector3(now.Tint.R, now.Tint.G, now.Tint.B));
        var shade = _spec.Lit ? Colors.White : EffectFx.ShadeNow;
        _material.SetShaderParameter("shade", new Vector3(shade.R, shade.G, shade.B));
        Visible = now.Shown > 0;
        for (int i = 0; i < _lights.Count; i++)
        {
            var at = LinePath.At(path, (i + 0.5f) / _lights.Count);
            _lights[i].Position = new Vector3(at.X, at.Y, at.Z) + Vector3.Up * _spec.LightRange * LightsAbove;
            _lights[i].LightEnergy = _lightEnergy * now.Shown;
        }
    }

    public override void _Process(double delta)
    {
        _t += delta * _spec.Life.Speed * EffectFx.Rate;
        Shine();
    }
}

public partial class EffectSurface : MeshInstance3D
{
    const float LightFade = 1.3f, LightEnergy = 1.2f, Lifted = 0.02f;
    const int Rings = 24, Around = 48;
    static readonly Shader Look = GD.Load<Shader>("res://shaders/effect_surface.gdshader");
    static readonly Dictionary<string, Mesh> Meshes = new();

    ShaderMaterial _material = new() { Shader = Look };
    OmniLight3D? _light;
    SurfaceSpec _spec = new();
    double _t;

    internal static Mesh MeshOf(string shape)
    {
        if (Meshes.TryGetValue(shape, out var have)) return have;
        Mesh made = shape switch
        {
            SurfaceDef.Ball => new SphereMesh { Radius = 0.5f, Height = 1, RadialSegments = Around, Rings = Rings },
            SurfaceDef.Block => new BoxMesh { Size = Vector3.One },
            SurfaceDef.Disc => new PlaneMesh { Size = Vector2.One },
            SurfaceDef.Column => new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1, RadialSegments = Around, CapTop = false, CapBottom = false },
            SurfaceDef.Cone => new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0, Height = 1, RadialSegments = Around, CapTop = false, CapBottom = false },
            SurfaceDef.Wall => new QuadMesh { Size = Vector2.One },
            _ => new SphereMesh { Radius = 0.5f, Height = 1, IsHemisphere = true, RadialSegments = Around, Rings = Rings },
        };
        return Meshes[shape] = made;
    }

    static float Lift(string shape) => shape is SurfaceDef.Dome ? 0 : shape is SurfaceDef.Disc ? Lifted : 0.5f;

    internal static ShaderMaterial Material(SurfaceSpec s, float seed)
    {
        var material = new ShaderMaterial { Shader = Look };
        material.SetShaderParameter("colour", new Color(s.Color.R, s.Color.G, s.Color.B, s.Color.A));
        material.SetShaderParameter("form", s.Shape switch { SurfaceDef.Disc => 1, SurfaceDef.Wall => 2, _ => 0 });
        material.SetShaderParameter("span", Mathf.Max(s.Size.X, s.Size.Z) / 2);
        material.SetShaderParameter("fill", s.Fill);
        material.SetShaderParameter("rim", s.Rim);
        material.SetShaderParameter("rim_width", s.RimWidth);
        material.SetShaderParameter("fade", s.Fade);
        material.SetShaderParameter("foot", s.Shape == SurfaceDef.Dome ? 0f : -0.5f);
        material.SetShaderParameter("tall", s.Shape == SurfaceDef.Dome ? 0.5f : 1f);
        material.SetShaderParameter("pattern", s.Pattern switch { SurfaceDef.Threads => 1, SurfaceDef.Bands => 2, SurfaceDef.Cells => 3, SurfaceDef.Clouds => 4, _ => 0 });
        material.SetShaderParameter("strength", s.Strength);
        material.SetShaderParameter("pattern_size", s.PatternSize);
        material.SetShaderParameter("pattern_speed", s.PatternSpeed);
        material.SetShaderParameter("glow", s.Glow);
        material.SetShaderParameter("seed", seed);
        return material;
    }

    internal static Transform3D Placed(SurfaceSpec s, Vector3 at, float grown, float turned)
    {
        var size = new Vector3(Mathf.Max(s.Size.X, 0.01f), Mathf.Max(s.Size.Y, 0.01f), Mathf.Max(s.Size.Z, 0.01f)) * Mathf.Max(grown, 0.001f);
        var stood = new Basis(Vector3.Up, Mathf.DegToRad(s.Facing + turned)) * new Basis(Vector3.Right, Mathf.DegToRad(s.Lean));
        float lift = s.Shape == SurfaceDef.Disc ? Lifted : Lift(s.Shape) * size.Y;
        return new Transform3D(stood * Basis.FromScale(size), at + stood * (Vector3.Up * lift));
    }

    public void Setup(SurfaceSpec s, float seed)
    {
        _spec = s;
        Mesh = MeshOf(s.Shape);
        _material = Material(s, seed);
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        Layers = Table.WorldLayer;
        _t = s.Life.Phase;
        if (s.LightRange > 0)
        {
            _light = new OmniLight3D
            {
                LightColor = new Color(s.Color.R, s.Color.G, s.Color.B), OmniRange = s.LightRange, OmniAttenuation = LightFade, ShadowEnabled = false,
                Position = Vector3.Up * 0.5f, LightEnergy = LightEnergy,
            };
            AddChild(_light);
        }
        SetProcess(!s.Life.Still);
        Shine();
    }

    public override void _Ready() => SetProcess(!_spec.Life.Still);

    void Shine()
    {
        var now = _spec.Life.At(_t);
        Transform = Placed(_spec, new Vector3(_spec.At.X, _spec.At.Y, _spec.At.Z), now.Size, now.Turned);
        _material.SetShaderParameter("lit", now.Shown);
        _material.SetShaderParameter("tint", new Vector3(now.Tint.R, now.Tint.G, now.Tint.B));
        Visible = now.Shown > 0;
        if (_light != null) _light.LightEnergy = LightEnergy * now.Shown;
    }

    public override void _Process(double delta)
    {
        _t += delta * _spec.Life.Speed * EffectFx.Rate;
        Shine();
    }
}

public partial class EffectVolley : Node3D
{
    const float WobbleWaves = 9, LightFade = 1.2f, LightBase = 2.4f, LightAbove = 0.6f, Far = 4096, LeastBurn = 0.12f;

    const int Along = 4, Floats = 3;

    sealed class Points
    {
        readonly float[] _at;
        readonly byte[] _bytes;
        readonly Image _image;
        readonly int _width;
        public readonly ImageTexture Texture;
        public int Count;

        public Points(int width)
        {
            _width = Mathf.Max(width, 1);
            _at = new float[_width * Floats];
            _bytes = new byte[_at.Length * sizeof(float)];
            _image = Image.CreateFromData(_width, 1, false, Image.Format.Rgbf, _bytes);
            Texture = ImageTexture.CreateFromImage(_image);
        }

        public void Add(Vector3 p)
        {
            if (Count >= _width) return;
            int i = Count++ * Floats;
            (_at[i], _at[i + 1], _at[i + 2]) = (p.X, p.Y, p.Z);
        }

        public void Send()
        {
            if (Count == 0) return;
            System.Buffer.BlockCopy(_at, 0, _bytes, 0, _bytes.Length);
            _image.SetData(_width, 1, false, Image.Format.Rgbf, _bytes);
            Texture.Update(_image);
        }
    }

    sealed class Feed
    {
        public required FeedSpec Spec;
        public required Points At;
        public required GpuParticles3D Given;
    }

    const int TailSegments = 16, PerVertex = 4;
    static readonly Shader TailLook = GD.Load<Shader>("res://shaders/effect_tail.gdshader");
    readonly List<(ShaderMaterial Material, TailSpec Tail)> _tails = new();
    readonly List<(MultiMesh Many, RiderSpec Rider)> _riders = new();
    readonly List<Feed> _feeds = new();
    readonly List<(MultiMesh Many, CarriedSurface Carried)> _surfaces = new();

    VolleySpec _spec = new();
    List<GpuParticles3D> _trail = new();
    Points _aloft = new(1);
    Vector3[] _was = System.Array.Empty<Vector3>();
    bool[] _flew = System.Array.Empty<bool>();
    OmniLight3D? _light;
    float _burns = LeastBurn;
    double _t;

    public void Setup(VolleySpec v, Texture2D? own, System.Func<EffectLayer, ImageTexture, GpuParticles3D> fed)
    {
        _spec = v;
        int n = v.Shots.Count;
        _aloft = new Points(n * Along);
        _was = new Vector3[n];
        _flew = new bool[n];
        _trail = v.Trail.Select(l => fed(l, _aloft.Texture)).ToList();
        foreach (var f in v.Feeds)
        {
            var at = new Points(n);
            _feeds.Add(new Feed { Spec = f, At = at, Given = fed(f.Layer, at.Texture) });
        }
        foreach (var tail in v.Tails) AddChild(Tail(tail));
        foreach (var rider in v.Riders) _riders.Add((Pictures(rider, own, n), rider));
        foreach (var carried in v.Surfaces) _surfaces.Add((Shapes(carried, n), carried));
        var landing = v.Feeds.Where(f => f.When == EffectLayerDef.WhereItLands).Select(f => f.Delay + f.Seconds)
            .Concat(v.Riders.Where(r => r.When == EffectLayerDef.WhereItLands).Select(r => r.Delay + r.Seconds))
            .Concat(v.Surfaces.Where(c => c.When == EffectLayerDef.WhereItLands).Select(c => c.Delay + c.Seconds));
        _burns = landing.DefaultIfEmpty(LeastBurn).Max();
        if (v.LightRange > 0)
        {
            var glow = new Color(v.LightColor.R, v.LightColor.G, v.LightColor.B);
            _light = new OmniLight3D { LightColor = glow, OmniRange = v.LightRange, OmniAttenuation = LightFade, ShadowEnabled = false, Visible = false };
            AddChild(_light);
        }
        Place();
    }

    MeshInstance3D Tail(TailSpec t)
    {
        int n = _spec.Shots.Count, each = (TailSegments + 1) * 2;
        var from = new Vector3[n * each];
        float[] to = new float[n * each * PerVertex], how = new float[n * each * PerVertex];
        var corners = new int[n * TailSegments * 6];
        for (int i = 0; i < n; i++)
        {
            var s = _spec.Shots[i];
            for (int j = 0; j <= TailSegments; j++)
                for (int side = 0; side < 2; side++)
                {
                    int v = i * each + j * 2 + side, f = v * PerVertex;
                    from[v] = new Vector3(s.From.X, s.From.Y, s.From.Z);
                    (to[f], to[f + 1], to[f + 2], to[f + 3]) = (s.To.X, s.To.Y, s.To.Z, s.Starts);
                    (how[f], how[f + 1], how[f + 2], how[f + 3]) = (s.Flight, s.Wobble, j / (float)TailSegments, side * 2 - 1);
                }
            for (int j = 0; j < TailSegments; j++)
            {
                int a = i * each + j * 2, c = (i * TailSegments + j) * 6;
                (corners[c], corners[c + 1], corners[c + 2], corners[c + 3], corners[c + 4], corners[c + 5]) = (a, a + 1, a + 2, a + 1, a + 3, a + 2);
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = from;
        arrays[(int)Mesh.ArrayType.Custom0] = to;
        arrays[(int)Mesh.ArrayType.Custom1] = how;
        arrays[(int)Mesh.ArrayType.Index] = corners;
        long floats = (long)Mesh.ArrayCustomFormat.RgbaFloat;
        var format = (Mesh.ArrayFormat)((floats << (int)Mesh.ArrayFormat.FormatCustom0Shift) | (floats << (int)Mesh.ArrayFormat.FormatCustom1Shift));
        var mesh = new ArrayMesh();
        mesh.AddSurface(Mesh.PrimitiveType.Triangles, arrays, format);
        var material = new ShaderMaterial { Shader = TailLook };
        material.SetShaderParameter("seconds", t.Seconds);
        material.SetShaderParameter("width", t.Width);
        material.SetShaderParameter("widens", t.Widens);
        material.SetShaderParameter("across_look", EffectFx.Across(t.Across));
        material.SetShaderParameter("pattern", EffectFx.PatternOf(t.Along));
        material.SetShaderParameter("strength", t.Along == null ? 0 : t.Strength);
        material.SetShaderParameter("pattern_size", t.PatternSize);
        material.SetShaderParameter("run", t.Run);
        material.SetShaderParameter("glow", t.Glow);
        material.SetShaderParameter("body", t.Body);
        material.SetShaderParameter("wavy", t.Wavy);
        material.SetShaderParameter("rise", t.Rise);
        material.SetShaderParameter("arc", _spec.Arc);
        material.SetShaderParameter("drop", _spec.Drop);
        material.SetShaderParameter("ease", _spec.Ease);
        material.SetShaderParameter("wobble", _spec.Wobble);
        _tails.Add((material, t));
        return new MeshInstance3D
        {
            Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = Table.WorldLayer,
            CustomAabb = new Aabb(-Vector3.One * Far, Vector3.One * Far * 2),
        };
    }

    MultiMesh Pictures(RiderSpec rider, Texture2D? own, int n)
    {
        var material = EffectFx.Glow(Colors.White);
        material.AlbedoTexture = rider.Picture && own != null ? own : EffectFx.Sprite(rider.Sprite);
        material.VertexColorUseAsAlbedo = true;
        if (!rider.Add) material.BlendMode = BaseMaterial3D.BlendModeEnum.Mix;
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = n };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = Table.WorldLayer,
            CustomAabb = new Aabb(-Vector3.One * Far, Vector3.One * Far * 2),
        });
        return many;
    }

    MultiMesh Shapes(CarriedSurface carried, int n)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = EffectSurface.MeshOf(carried.Surface.Shape), InstanceCount = n };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many, MaterialOverride = EffectSurface.Material(carried.Surface, n), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = Table.WorldLayer,
            CustomAabb = new Aabb(-Vector3.One * Far, Vector3.One * Far * 2),
        });
        return many;
    }

    public override void _Process(double delta)
    {
        _t += delta * _spec.Speed * EffectFx.Rate;
        Place();
    }

    Vector3 At(VolleyShot s, float u)
    {
        Vector3 from = new(s.From.X, s.From.Y, s.From.Z), to = new(s.To.X, s.To.Y, s.To.Z);
        float along = 1 - Mathf.Pow(1 - u, _spec.Ease), down = Mathf.Pow(u, _spec.Drop);
        var p = new Vector3(Mathf.Lerp(from.X, to.X, along), Mathf.Lerp(from.Y, to.Y, down) + _spec.Arc * 4 * u * (1 - u), Mathf.Lerp(from.Z, to.Z, along));
        if (_spec.Wobble <= 0) return p;
        var way = new Vector3(to.X - from.X, 0, to.Z - from.Z);
        var side = way.LengthSquared() > 0.0001f ? way.Normalized().Cross(Vector3.Up) : Vector3.Right;
        return p + side * Mathf.Sin(u * WobbleWaves + s.Wobble) * _spec.Wobble * (1 - u);
    }

    static readonly Transform3D Hidden = new(Basis.FromScale(Vector3.Zero), Vector3.Zero);

    void Ride(MultiMesh many, RiderSpec rider, int i, Vector3 at, float age)
    {
        var c = Sampled.Colour(rider.Ramp, age);
        many.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * rider.Size * Sampled.Size(rider.Curve, age)), at + new Vector3(rider.At.X, rider.At.Y, rider.At.Z)));
        many.SetInstanceColor(i, new Color(c.R, c.G, c.B, c.A));
    }

    void Place()
    {
        float turn = (float)(_t % _spec.Every) - _spec.Starts, cycle = turn < 0 ? turn + _spec.Every : turn;
        foreach (var (material, tail) in _tails)
        {
            material.SetShaderParameter("cycle", cycle);
            material.SetShaderParameter("wind", EffectFx.WindNow * tail.Drift);
            var shade = tail.Lit ? Colors.White : EffectFx.ShadeNow;
            material.SetShaderParameter("shade", new Vector3(shade.R, shade.G, shade.B));
        }
        int aloft = 0, burning = 0;
        _aloft.Count = 0;
        foreach (var f in _feeds) f.At.Count = 0;
        Vector3 middle = Vector3.Zero, burnt = Vector3.Zero;
        for (int i = 0; i < _spec.Shots.Count; i++)
        {
            var s = _spec.Shots[i];
            float since = cycle - s.Starts, down = since - s.Flight;
            bool flying = since >= 0 && down < 0;
            Vector3 start = new(s.From.X, s.From.Y, s.From.Z), ground = new(s.To.X, s.To.Y, s.To.Z), p = start;
            if (flying)
            {
                p = At(s, since / s.Flight);
                var from = _flew[i] ? _was[i] : p;
                for (int k = 1; k <= Along; k++) _aloft.Add(from.Lerp(p, k / (float)Along));
                _was[i] = p;
                aloft++;
                middle += p;
            }
            _flew[i] = flying;
            if (down >= 0 && down < _burns)
            {
                burning++;
                burnt += ground;
            }
            foreach (var (many, rider) in _riders)
            {
                bool head = rider.When == EffectLayerDef.AtHead, lands = rider.When == EffectLayerDef.WhereItLands;
                float after = head ? since : (lands ? down : since) - rider.Delay, lasts = head ? s.Flight : rider.Seconds;
                if (head ? flying : after >= 0 && after < lasts) Ride(many, rider, i, head ? p : lands ? ground : start, after / lasts);
                else many.SetInstanceTransform(i, Hidden);
            }
            foreach (var (many, carried) in _surfaces)
            {
                bool head = carried.When == EffectLayerDef.AtHead, lands = carried.When == EffectLayerDef.WhereItLands;
                float after = head ? since : (lands ? down : since) - carried.Delay, lasts = head ? s.Flight : carried.Seconds;
                if (!(head ? flying : after >= 0 && after < lasts)) { many.SetInstanceTransform(i, Hidden); continue; }
                var now = carried.Surface.Life.At(after / lasts * carried.Seconds);
                var offset = new Vector3(carried.Surface.At.X, carried.Surface.At.Y, carried.Surface.At.Z);
                many.SetInstanceTransform(i, EffectSurface.Placed(carried.Surface, (head ? p : lands ? ground : start) + offset, now.Size, now.Turned));
                many.SetInstanceColor(i, new Color(now.Tint.R, now.Tint.G, now.Tint.B, now.Shown));
            }
            foreach (var f in _feeds)
            {
                float after = (f.Spec.When == EffectLayerDef.WhereItLands ? down : since) - f.Spec.Delay;
                if (after >= 0 && after < f.Spec.Seconds) f.At.Add(f.Spec.When == EffectLayerDef.WhereItLands ? ground : start);
            }
        }
        Give(_trail, _aloft, Along);
        foreach (var f in _feeds) Give(f.Given, f.At, 1);
        if (_light == null) return;
        int lit = aloft + burning;
        _light.Visible = lit > 0;
        if (lit == 0) return;
        _light.Position = (middle + burnt) / lit + Vector3.Up * LightAbove;
        _light.LightEnergy = LightBase * Mathf.Sqrt(lit / (float)_spec.Shots.Count);
    }

    void Give(List<GpuParticles3D> fed, Points points, int each)
    {
        if (fed.Count == 0) return;
        points.Send();
        foreach (var e in fed) Tell(e, points, each);
    }

    void Give(GpuParticles3D fed, Points points, int each)
    {
        points.Send();
        Tell(fed, points, each);
    }

    void Tell(GpuParticles3D e, Points points, int each)
    {
        if (!IsInstanceValid(e)) return;
        int live = points.Count;
        e.Emitting = live > 0;
        if (live == 0) return;
        e.AmountRatio = live / (float)(_spec.Shots.Count * each);
        if (e.ProcessMaterial is ParticleProcessMaterial pm) pm.EmissionPointCount = live;
    }
}
