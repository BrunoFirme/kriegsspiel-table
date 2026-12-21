using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client.Effects;
using KTable.Core.Model;

namespace KTable.App;

public static partial class EffectFx
{
    const int MostTrailParticles = 6000;
    const int TrailFps = 60;

    static List<Emitter> Volley(Node3D host, VolleySpec v, float span, float rise)
    {
        var made = new List<Emitter>();
        var node = new EffectVolley();
        host.AddChild(node);
        List<GpuParticles3D> Fed(List<EffectLayer> layers, ImageTexture points)
        {
            var fed = new List<GpuParticles3D>();
            foreach (var l in layers)
            {
                var each = l.Copy();
                each.Amount = Mathf.Clamp(l.Amount * v.Shots.Count, 1, MostTrailParticles);
                var m = Emit(node, each, null, span, rise, 0);
                if (m.Node.ProcessMaterial is ParticleProcessMaterial pm)
                {
                    pm.EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Points;
                    pm.EmissionPointTexture = points;
                    pm.EmissionPointCount = 1;
                }
                m.Node.FixedFps = TrailFps;
                m.Node.Emitting = false;
                fed.Add(m.Node);
                made.Add(m);
            }
            return fed;
        }
        node.Setup(v, Fed);
        return made;
    }

    static string LayersKey(EffectDef e, List<EffectLayerDef> layers) => "layers|" + e.Color + "|" + string.Join(";", layers.Select(LayerKey));

    static string LayerKey(EffectLayerDef l)
    {
        string look = l.Beam?.Colour ?? l.Shell?.Colour ?? l.Shots?.HeadColour ?? l.Light?.Colour ?? l.Particles?.Sprite + MidColour(l.Particles!).ToHtml();
        return l.Type + (l.Hidden || l.OnPlay ? "-" : "+") + look + (l.Beam?.Tinted ?? l.Shell?.Tinted ?? false);
    }

    static Color MidColour(ParticlesDef p)
    {
        if (p.Colours.Count == 0) return Colors.White;
        var seen = p.Colours.Select(s => Coords.ParseColor(s.Colour, Colors.White)).OrderByDescending(c => c.A).First();
        return seen with { A = Mathf.Max(seen.A, IconLeastSeen) };
    }

    const float IconLeastSeen = 0.6f, IconLineStart = 0.14f, IconLineSpan = 0.72f, IconTop = 0.14f, IconFoot = 0.84f;
    const int IconLineDots = 16, IconArcDots = 44, IconFan = 6, IconTrailDots = 7;

    static void PaintLayers(float[] acc, List<EffectLayerDef> layers, Color tint)
    {
        Color Tone(string hex, bool tinted) => tinted ? Coords.ParseColor(hex, Colors.White) * tint with { A = 1 } : Coords.ParseColor(hex, Colors.White) with { A = 1 };
        foreach (var l in layers.Where(l => !l.Hidden && !l.OnPlay))
        {
            if (l.Beam is { } beam)
            {
                for (int i = 0; i <= IconLineDots; i++)
                {
                    float t = i / (float)IconLineDots, x = IconLineStart + IconLineSpan * t, y = IconFoot - IconLineSpan * t;
                    Stamp(acc, "spark", Tone(beam.Colour, beam.Tinted), x, y, 0.22f, true);
                    Stamp(acc, "spark", Tone(beam.CoreColour, false), x, y, 0.09f, true);
                }
            }
            else if (l.Shell is { } shell)
            {
                for (int i = 0; i <= IconArcDots; i++)
                {
                    float a = Mathf.Pi * i / IconArcDots;
                    Stamp(acc, "spark", Tone(shell.Colour, shell.Tinted), 0.5f + 0.38f * Mathf.Cos(a), IconFoot - 0.56f * Mathf.Sin(a), 0.12f, true);
                }
            }
            else if (l.Shots is { } shots)
            {
                var head = Tone(shots.HeadColour, false);
                for (int k = 0; k <= IconFan; k++)
                {
                    float ex = IconLineStart + IconLineSpan * k / IconFan, ey = IconFoot - (k % 2) * 0.1f;
                    for (int i = 1; i <= IconTrailDots; i++)
                    {
                        float t = i / (float)IconTrailDots;
                        Stamp(acc, "spark", head with { A = 0.5f }, Mathf.Lerp(0.5f, ex, t), Mathf.Lerp(IconTop, ey, t * t), 0.07f, true);
                    }
                    Stamp(acc, "spark", head, ex, ey, 0.16f, true);
                }
            }
            else if (l.Particles is { } p)
            {
                string sprite = p.Sprite == ParticlesDef.OwnPicture ? "puff" : p.Sprite;
                var c = MidColour(p);
                foreach (var (x, y) in new[] { (0.36f, 0.62f), (0.62f, 0.5f), (0.5f, 0.3f) }) Stamp(acc, sprite, p.Tinted ? c * tint with { A = c.A } : c, x, y, 0.44f, p.Add);
            }
            else if (l.Light is { } light) Stamp(acc, "flash", Tone(light.Colour, false) with { A = 0.45f }, 0.5f, 0.5f, 0.8f, true);
        }
    }

    static void Beam(Node3D host, BeamSpec b, float seed)
    {
        var node = new EffectBeam();
        host.AddChild(node);
        node.Setup(b, seed);
    }

    static void Shell(Node3D host, ShellSpec s, float seed)
    {
        var node = new EffectShell();
        host.AddChild(node);
        node.Setup(s, seed);
    }
}

public partial class EffectBeam : MeshInstance3D
{
    const float Attack = 0.04f, Release = 0.12f, LightFade = 1.0f, LightEnergy = 0.9f, LightsApart = 0.3f, LightsAbove = 0.16f;
    const int MostLights = 24;
    static readonly Shader Look = GD.Load<Shader>("res://shaders/effect_beam.gdshader");
    static readonly BoxMesh Volume = new() { Size = Vector3.One };

    readonly ShaderMaterial _material = new() { Shader = Look };
    readonly List<OmniLight3D> _lights = new();
    float _on, _every, _speed, _lightEnergy;
    double _t;

    public void Setup(BeamSpec b, float seed)
    {
        Mesh = Volume;
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        Layers = Table.WorldLayer;
        Vector3 from = new(b.From.X, b.From.Y, b.From.Z), to = new(b.To.X, b.To.Y, b.To.Z);
        float reach = b.Width * Mathf.Max(1, 1 + b.Widen);
        var box = new Aabb(from, Vector3.Zero).Expand(to).Grow(reach);
        CustomAabb = box;
        _material.SetShaderParameter("from_point", from);
        _material.SetShaderParameter("to_point", to);
        _material.SetShaderParameter("width", b.Width);
        _material.SetShaderParameter("core", b.Core);
        _material.SetShaderParameter("colour", new Color(b.Color.R, b.Color.G, b.Color.B, b.Color.A));
        _material.SetShaderParameter("core_colour", new Color(b.CoreColor.R, b.CoreColor.G, b.CoreColor.B, b.CoreColor.A));
        _material.SetShaderParameter("glow", b.Glow);
        _material.SetShaderParameter("body", b.Body);
        _material.SetShaderParameter("flicker", b.Flicker);
        _material.SetShaderParameter("haze", b.Haze);
        _material.SetShaderParameter("run", b.Run);
        _material.SetShaderParameter("fade_in", b.FadeIn);
        _material.SetShaderParameter("fade_out", b.FadeOut);
        _material.SetShaderParameter("widen", b.Widen);
        _material.SetShaderParameter("seed", seed);
        _on = b.On;
        _every = b.Every;
        _speed = b.Speed;
        _t = b.Phase;
        float length = from.DistanceTo(to), apart = Mathf.Max(b.LightRange * LightsApart, 0.01f);
        int lights = b.LightRange > 0 ? Mathf.Clamp(Mathf.CeilToInt(length / apart), 1, MostLights) : 0;
        _lightEnergy = lights > 0 ? LightEnergy * Mathf.Max(length / lights, apart) / apart : 0;
        for (int i = 0; i < lights; i++)
        {
            var light = new OmniLight3D
            {
                LightColor = new Color(b.Color.R, b.Color.G, b.Color.B), OmniRange = b.LightRange, OmniAttenuation = LightFade, ShadowEnabled = false,
                Position = from.Lerp(to, (i + 0.5f) / lights) + Vector3.Up * b.LightRange * LightsAbove, LightEnergy = _lightEnergy,
            };
            AddChild(light);
            _lights.Add(light);
        }
        SetProcess(_on > 0);
        Shine(Lit());
    }

    public override void _Ready() => SetProcess(_on > 0);

    float Lit()
    {
        if (_on <= 0) return 1;
        float since = (float)(_t % _every);
        if (since >= _on) return 0;
        return Mathf.Clamp(since / Attack, 0, 1) * Mathf.Clamp((_on - since) / Release, 0, 1);
    }

    void Shine(float lit)
    {
        _material.SetShaderParameter("lit", lit);
        Visible = lit > 0;
        foreach (var light in _lights) light.LightEnergy = _lightEnergy * lit;
    }

    public override void _Process(double delta)
    {
        _t += delta * _speed;
        Shine(Lit());
    }
}

public partial class EffectShell : MeshInstance3D
{
    const float LightFade = 1.3f, LightEnergy = 1.2f;
    const int Rings = 24, Around = 48;
    static readonly Shader Look = GD.Load<Shader>("res://shaders/effect_shell.gdshader");

    readonly ShaderMaterial _material = new() { Shader = Look };
    OmniLight3D? _light;
    float _flash, _every, _speed;
    double _t;

    public void Setup(ShellSpec s, float seed)
    {
        var size = new Vector3(Mathf.Max(s.Size.X, 0.01f), Mathf.Max(s.Size.Y, 0.01f), Mathf.Max(s.Size.Z, 0.01f));
        var at = new Vector3(s.At.X, s.At.Y, s.At.Z);
        switch (s.Shape)
        {
            case ShellDef.Ball:
                Mesh = new SphereMesh { Radius = 0.5f, Height = 1, RadialSegments = Around, Rings = Rings };
                Position = at + Vector3.Up * size.Y / 2;
                break;
            case ShellDef.Block:
                Mesh = new BoxMesh { Size = Vector3.One };
                Position = at + Vector3.Up * size.Y / 2;
                break;
            default:
                Mesh = new SphereMesh { Radius = 0.5f, Height = 1, IsHemisphere = true, RadialSegments = Around, Rings = Rings };
                Position = at;
                break;
        }
        Scale = size;
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        Layers = Table.WorldLayer;
        _material.SetShaderParameter("colour", new Color(s.Color.R, s.Color.G, s.Color.B, s.Color.A));
        _material.SetShaderParameter("fill", s.Fill);
        _material.SetShaderParameter("rim", s.Rim);
        _material.SetShaderParameter("rim_width", s.RimWidth);
        _material.SetShaderParameter("ripple", s.Ripple);
        _material.SetShaderParameter("ripple_size", s.RippleSize);
        _material.SetShaderParameter("ripple_speed", s.RippleSpeed);
        _material.SetShaderParameter("glow", s.Glow);
        _material.SetShaderParameter("seed", seed);
        _flash = s.Flash;
        _every = s.Every;
        _speed = s.Speed;
        _t = s.Phase;
        if (s.LightRange > 0)
        {
            _light = new OmniLight3D
            {
                LightColor = new Color(s.Color.R, s.Color.G, s.Color.B), OmniRange = s.LightRange, OmniAttenuation = LightFade, ShadowEnabled = false,
                Position = Vector3.Up * 0.5f, LightEnergy = LightEnergy,
            };
            AddChild(_light);
        }
        SetProcess(_flash > 0);
        Shine(Lit());
    }

    public override void _Ready() => SetProcess(_flash > 0);

    float Lit()
    {
        if (_flash <= 0) return 1;
        float since = (float)(_t % _every);
        if (since >= _flash) return 0;
        float left = 1 - since / _flash;
        return left * left;
    }

    void Shine(float lit)
    {
        _material.SetShaderParameter("lit", lit);
        Visible = lit > 0;
        if (_light != null) _light.LightEnergy = LightEnergy * lit;
    }

    public override void _Process(double delta)
    {
        _t += delta * _speed;
        Shine(Lit());
    }
}

public partial class EffectVolley : Node3D
{
    const float FlashSeconds = 0.28f, LeastBurn = 0.12f, WobbleWaves = 9, LightFade = 1.2f, LightBase = 2.4f, LightAbove = 0.6f, Far = 4096;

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

    const int TailSegments = 16, PerVertex = 4;
    static readonly Shader TailLook = GD.Load<Shader>("res://shaders/effect_tail.gdshader");
    readonly List<(ShaderMaterial Material, TailSpec Tail)> _tails = new();

    VolleySpec _spec = new();
    MultiMesh? _heads, _flashes;
    List<GpuParticles3D> _trail = new(), _landing = new();
    Points _aloft = new(1), _landed = new(1);
    Vector3[] _was = System.Array.Empty<Vector3>();
    bool[] _flew = System.Array.Empty<bool>();
    OmniLight3D? _light;
    double _t;

    public void Setup(VolleySpec v, System.Func<List<EffectLayer>, ImageTexture, List<GpuParticles3D>> fed)
    {
        _spec = v;
        int n = v.Shots.Count;
        _aloft = new Points(n * Along);
        _landed = new Points(n);
        _was = new Vector3[n];
        _flew = new bool[n];
        _trail = fed(v.Trail, _aloft.Texture);
        _landing = fed(v.Landing, _landed.Texture);
        foreach (var tail in v.Tails) AddChild(Tail(tail));
        if (v.HeadSize > 0) _heads = Sparks("spark", n);
        if (v.Flash > 0) _flashes = Sparks("flash", n);
        if (v.LightRange > 0)
        {
            var glow = new Color(v.HeadColor.R, v.HeadColor.G, v.HeadColor.B);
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
        material.SetShaderParameter("colour", new Color(t.Color.R, t.Color.G, t.Color.B, t.Color.A));
        material.SetShaderParameter("glow", t.Glow);
        material.SetShaderParameter("wavy", t.Wavy);
        material.SetShaderParameter("ragged", t.Ragged);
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

    MultiMesh Sparks(string sprite, int n)
    {
        var material = EffectFx.Glow(Colors.White);
        material.AlbedoTexture = EffectFx.Sprite(sprite);
        material.VertexColorUseAsAlbedo = true;
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = n };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = Table.WorldLayer,
            CustomAabb = new Aabb(-Vector3.One * Far, Vector3.One * Far * 2),
        });
        return many;
    }

    public override void _Process(double delta)
    {
        _t += delta * _spec.Speed;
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

    void Place()
    {
        float cycle = (float)(_t % _spec.Every), burns = Mathf.Max(_spec.Burns, LeastBurn);
        foreach (var (material, tail) in _tails)
        {
            material.SetShaderParameter("cycle", cycle);
            material.SetShaderParameter("wind", EffectFx.WindNow * tail.Drift);
            var shade = tail.Lit ? Colors.White : EffectFx.ShadeNow;
            material.SetShaderParameter("shade", new Vector3(shade.R, shade.G, shade.B));
        }
        int aloft = 0;
        _aloft.Count = _landed.Count = 0;
        Vector3 middle = Vector3.Zero, burning = Vector3.Zero;
        var head = new Color(_spec.HeadColor.R, _spec.HeadColor.G, _spec.HeadColor.B, _spec.HeadColor.A);
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        for (int i = 0; i < _spec.Shots.Count; i++)
        {
            var s = _spec.Shots[i];
            float since = cycle - s.Starts, down = since - s.Flight;
            bool flying = since >= 0 && down < 0;
            if (flying)
            {
                var p = At(s, since / s.Flight);
                var from = _flew[i] ? _was[i] : p;
                for (int k = 1; k <= Along; k++) _aloft.Add(from.Lerp(p, k / (float)Along));
                _was[i] = p;
                aloft++;
                middle += p;
                if (_heads != null)
                {
                    _heads.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * _spec.HeadSize), p));
                    _heads.SetInstanceColor(i, head);
                }
            }
            else if (_heads != null) _heads.SetInstanceTransform(i, hidden);
            _flew[i] = flying;
            var ground = new Vector3(s.To.X, s.To.Y, s.To.Z);
            if (down >= 0 && down < burns)
            {
                _landed.Add(ground);
                burning += ground;
            }
            if (_flashes == null) continue;
            if (down >= 0 && down < FlashSeconds)
            {
                float k = 1 - down / FlashSeconds;
                _flashes.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * _spec.Flash * (0.55f + 0.45f * k)), ground + Vector3.Up * _spec.Flash * 0.25f));
                _flashes.SetInstanceColor(i, new Color(_spec.FlashColor.R, _spec.FlashColor.G, _spec.FlashColor.B, _spec.FlashColor.A * k * k));
            }
            else _flashes.SetInstanceTransform(i, hidden);
        }
        Feed(_trail, _aloft, Along);
        Feed(_landing, _landed, 1);
        if (_light == null) return;
        int lit = aloft + _landed.Count;
        _light.Visible = lit > 0;
        if (lit == 0) return;
        _light.Position = (middle + burning) / lit + Vector3.Up * LightAbove;
        _light.LightEnergy = LightBase * Mathf.Sqrt(lit / (float)_spec.Shots.Count);
    }

    void Feed(List<GpuParticles3D> fed, Points points, int each)
    {
        if (fed.Count == 0) return;
        points.Send();
        int live = points.Count;
        float share = live / (float)(_spec.Shots.Count * each);
        foreach (var e in fed)
        {
            if (!IsInstanceValid(e)) continue;
            e.Emitting = live > 0;
            if (live == 0) continue;
            e.AmountRatio = share;
            if (e.ProcessMaterial is ParticleProcessMaterial pm) pm.EmissionPointCount = live;
        }
    }
}
