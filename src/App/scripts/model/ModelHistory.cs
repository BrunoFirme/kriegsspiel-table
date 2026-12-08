using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Client.Studio;

namespace KTable.App;

internal sealed class ModelPartView
{
    public required ModelPart Part;
    public required MeshData Data;
    public MeshInstance3D Node = null!;
    public ShaderMaterial Mat = null!;
    public required Image Base;
    public int W, H;
    public required byte[] Paint;
    public Image PaintImg = null!;
    public ImageTexture PaintTex = null!;
    public bool PaintDirty;
    public Vector3[] Centre = null!;
    public float[] Radius = null!;
    public string? Face;
    public bool Fixed;
    public string? OpenSha;
    public bool FlipFront;
    public string Layer = ArtDoc.NewId();
    public byte[]? Saved;
    public Transform3D Xf = Transform3D.Identity;
    public MeshInstance3D? TwinNode;
    public int Build, SavedBuild, Gen;

    public string StrokeKey => Build > 0 ? Part.Id + "#" + Build : Part.Id;
    public Transform3D[] Places => TwinNode is { } t ? new[] { Xf, t.Transform } : new[] { Xf };

    int[]? _margins;
    object? _marginsOf;

    public int[] Margins()
    {
        if (_margins == null || !ReferenceEquals(_marginsOf, Data.UV) || _margins.Length != W * H)
        {
            _margins = ModelBake.MarginMap(Data.UV, Data.Tris, W, H);
            _marginsOf = Data.UV;
        }
        return _margins;
    }

    UvSurface? _surface;
    object? _surfaceOf;

    public UvSurface Surface()
    {
        if (_surface == null || !ReferenceEquals(_surfaceOf, Data.UV) || _surface.W != W || _surface.H != H)
        {
            var pos = new float[Data.V.Count * 3];
            for (int i = 0; i < Data.V.Count; i++)
            {
                pos[i * 3] = Data.V[i].X;
                pos[i * 3 + 1] = Data.V[i].Y;
                pos[i * 3 + 2] = Data.V[i].Z;
            }
            var uv = new float[Data.UV.Count * 2];
            for (int i = 0; i < Data.UV.Count; i++) { uv[i * 2] = Data.UV[i].X; uv[i * 2 + 1] = Data.UV[i].Y; }
            _surface = new UvSurface(pos, uv, W, H);
            _surfaceOf = Data.UV;
        }
        return _surface;
    }

    public byte[] Shown() => Part.Kind == "block" ? Paint : ModelBake.WithMargins(Paint, Margins());

    byte[]? _finish;
    public byte[] Finish => _finish ??= new byte[W * H];
    public Image FinishImg = null!;
    public ImageTexture FinishTex = null!;
    public bool Glassy;

    public byte[] ShownFinish() => Part.Kind == "block" ? Finish : ModelBake.WithMargins(Finish, Margins(), 1);

    Image? _look, _sheen;
    (int Gen, string? Tint, object? Uv, int W, int H) _lookOf, _sheenOf;

    public Image Look(int w, int h)
    {
        var now = (Gen, Part.Tint, (object?)Data.UV, w, h);
        if (_look != null && _lookOf == now) return _look;
        var look = ModelBake.Composite(this);
        if (w != W || h != H) look.Resize(w, h, Image.Interpolation.Lanczos);
        _lookOf = now;
        return _look = look;
    }

    public Image Sheen(int w, int h)
    {
        var now = (Gen, (string?)null, (object?)Data.UV, w, h);
        if (_sheen != null && _sheenOf == now) return _sheen;
        var sheen = ModelBake.FinishLook(this);
        if (w != W || h != H) sheen.Resize(w, h, Image.Interpolation.Nearest);
        _sheenOf = now;
        return _sheen = sheen;
    }

    byte[]? _sentPaint, _sentFinish;

    public byte[] PaintToSend() => Part.Kind == "block" ? Paint : ModelBake.WithMargins(Paint, Margins(), 4, _sentPaint ??= new byte[Paint.Length]);

    public byte[] FinishToSend() => Part.Kind == "block" ? Finish : ModelBake.WithMargins(Finish, Margins(), 1, _sentFinish ??= new byte[Finish.Length]);
    public bool Finished => Finish.AsSpan().ContainsAnyExcept((byte)0);
    public bool HasGlass => Finish.AsSpan().Contains(GlassCode);
    public bool Slotted => HasGlass || Finish.AsSpan().IndexOfAny(GrainCodes) >= 0;
    static readonly byte[] GrainCodes = Array.ConvertAll(KTable.Core.Model.Finishes.Grained, KTable.Core.Model.Finishes.Code);
    static readonly byte GlassCode = KTable.Core.Model.Finishes.Code(KTable.Core.Model.Finishes.Glass);
    public bool Blank => !Paint.AsSpan().ContainsAnyExcept((byte)0) && !Finished;

    public byte[] Layers()
    {
        var l = new byte[Paint.Length + Finish.Length];
        Paint.CopyTo(l, 0);
        Finish.CopyTo(l, Paint.Length);
        return l;
    }

    public bool TakeLayers(byte[] l)
    {
        if (l.Length != Paint.Length + Finish.Length) return false;
        Array.Copy(l, Paint, Paint.Length);
        Array.Copy(l, Paint.Length, Finish, 0, Finish.Length);
        Repaint();
        return true;
    }

    public void CopyLayers(ModelPartView from)
    {
        if (from.W != W || from.H != H) return;
        Array.Copy(from.Paint, Paint, Paint.Length);
        Array.Copy(from.Finish, Finish, Finish.Length);
        Repaint();
    }

    public void Repaint()
    {
        PaintDirty = true;
        Gen++;
        Node.SetMeta("upload", true);
    }
}

internal sealed class ModelHistory
{
    readonly List<(string part, byte[] before, byte[]? after)> _stroke = new();
    readonly List<object> _undo = new(), _redo = new();
    readonly List<long> _undoAt = new(), _redoAt = new();

    public long UndoStamp => _undoAt.Count > 0 ? _undoAt[^1] : 0;
    public long RedoStamp => _redoAt.Count > 0 ? _redoAt[^1] : 0;

    readonly HashSet<string> _kept = new();

    public void BeginStroke(IEnumerable<ModelPartView> painted)
    {
        _stroke.Clear();
        _kept.Clear();
        foreach (var v in painted) Keep(v);
    }

    public void Keep(ModelPartView v)
    {
        if (_kept.Add(v.StrokeKey)) _stroke.Add((v.StrokeKey, v.Layers(), null));
    }

    public bool EndStroke(IEnumerable<ModelPartView> all)
    {
        var views = all.GroupBy(v => v.StrokeKey).ToDictionary(g => g.Key, g => g.First());
        var changed = _stroke.Select(s => (s.part, s.before, after: views.TryGetValue(s.part, out var v) ? v.Layers() : null))
            .Where(s => s.after != null && s.after.Length == s.before.Length && !s.before.AsSpan().SequenceEqual(s.after))
            .Select(s => (s.part, s.before, (byte[]?)s.after)).ToList();
        _stroke.Clear();
        _kept.Clear();
        if (changed.Count == 0) return false;
        Add(changed);
        return true;
    }

    public void Add(List<(string part, byte[] before, byte[]? after)> strokes)
    {
        Push(strokes);
    }

    public void Snapshot(string doc)
    {
        Push(doc);
    }

    void Push(object step)
    {
        _undo.Add(step);
        _undoAt.Add(StudioClock.Next());
        _redo.Clear();
        _redoAt.Clear();
        Trim();
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _undoAt.Clear();
        _redoAt.Clear();
    }

    public void ForgetUndo() { _undo.Clear(); _undoAt.Clear(); }

    public IEnumerable<string> Texts => _undo.Concat(_redo).OfType<string>();

    public object? Take(bool undo)
    {
        var from = undo ? _undo : _redo;
        var at = undo ? _undoAt : _redoAt;
        if (from.Count == 0) return null;
        var e = from[^1];
        from.RemoveAt(from.Count - 1);
        at.RemoveAt(at.Count - 1);
        return e;
    }

    public void Give(bool undo, object step)
    {
        (undo ? _redo : _undo).Add(step);
        (undo ? _redoAt : _undoAt).Add(StudioClock.Next());
    }

    void Trim()
    {
        static long Weight(object e) => e switch
        {
            string s => s.Length * 2L,
            List<(string part, byte[] before, byte[]? after)> l => l.Sum(x => (long)x.before.Length + (x.after?.Length ?? 0)),
            _ => 0,
        };
        long total = _undo.Sum(Weight);
        while (_undo.Count > 1 && (_undo.Count > 40 || total > (320L << 20)))
        {
            total -= Weight(_undo[0]);
            _undo.RemoveAt(0);
            _undoAt.RemoveAt(0);
        }
    }
}
