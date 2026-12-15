using Godot;

namespace KTable.App;

public partial class LandingMark : Decal
{
    internal const float Reach = 8, Gap = 0.02f;
    const float LineWidth = 0.03f, LineShade = 0.15f, LineAlpha = 0.6f;
    readonly PieceNode _piece;
    Texture2D? _texture;
    Rect2 _area;
    MeshInstance3D? _line;
    Transform3D? _at;
    Vector3 _size;
    bool _hidden;
    (Transform3D At, float Aloft)? _lineAt;

    internal LandingMark(PieceNode piece)
    {
        _piece = piece;
        UpperFade = 0;
        LowerFade = 0;
        NormalFade = 0;
        Layers = Table.LiveOnlyLayer;
    }

    internal Rect2 Area => _area;
    internal bool DrawsLine => _line is { Visible: true };
    internal static int Fits { get; private set; }

    internal static bool Drawn(VisualInstance3D vi) => vi is LandingMark || vi.GetParent() is LandingMark;

    public static void Under(PieceNode piece) => piece.Mark.Lay();

    internal void Look()
    {
        (var texture, _area) = TopShadow.Of(_piece);
        if (texture != _texture) TextureAlbedo = _texture = texture;
        Fit(null);
    }

    internal void Fit(Transform3D? pieceAt)
    {
        bool hidden = _piece.Piece.NoShadow;
        if (hidden != _hidden)
        {
            _hidden = hidden;
            Modulate = hidden ? Colors.Transparent : Colors.White;
        }
        var piece = pieceAt ?? _piece.Transform;
        if (Mathf.IsZeroApprox(piece.Basis.Determinant())) return;
        float k = piece.Basis.Scale.X, aloft = (float)_piece.Piece.Aloft, reach = Reach + aloft;
        var turn = new Basis(Vector3.Up, _piece.Heading);
        var middle = _area.GetCenter();
        var size = new Vector3(_area.Size.X * k, reach, _area.Size.Y * k);
        var back = piece.Basis.Inverse();
        var at = new Transform3D(back * turn, back * (turn * new Vector3(middle.X * k, 0, middle.Y * k) - Vector3.Up * (_piece.LiftY + reach / 2 + Gap)));
        if (_at is not { } was || !was.IsEqualApprox(at) || !_size.IsEqualApprox(size))
        {
            Fits++;
            _at = at;
            _size = size;
            Size = size;
            Transform = at;
        }
        FitLine(turn, aloft, reach);
    }

    void FitLine(Basis turn, float aloft, float reach)
    {
        if (aloft <= 0 || _piece.Held || !_piece.Ringed)
        {
            if (_line != null) _line.Visible = false;
            return;
        }
        _line ??= MakeLine();
        _line.Visible = true;
        var at = new Transform3D(turn.Inverse(), Vector3.Up * (reach / 2 + Gap - aloft / 2));
        if (_lineAt is { } was && was.Aloft == aloft && was.At.IsEqualApprox(at)) return;
        _lineAt = (at, aloft);
        ((BoxMesh)_line.Mesh).Size = new Vector3(LineWidth, aloft, LineWidth);
        _line.Transform = at;
    }

    MeshInstance3D MakeLine()
    {
        var line = new MeshInstance3D
        {
            Mesh = new BoxMesh(), Layers = Table.LiveOnlyLayer, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(LineShade, LineShade, LineShade, LineAlpha), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            },
        };
        AddChild(line);
        return line;
    }
}

sealed class PieceMark(PieceNode piece)
{
    LandingMark? _mark;

    public bool Drawn => _mark != null;

    bool Wanted => piece.Held || piece.Piece.Flies;

    public void Lay()
    {
        if (piece.IsDie || _mark != null || !Wanted) return;
        piece.AddChild(_mark = new LandingMark(piece));
        _mark.Look();
    }

    public void Follows(Transform3D? at = null)
    {
        if (_mark == null) return;
        if (Wanted) _mark.Fit(at);
        else Lift();
    }

    public void Looks()
    {
        if (_mark == null) return;
        if (Wanted) _mark.Look();
        else Lift();
    }

    public bool Forget()
    {
        bool had = _mark != null;
        _mark = null;
        return had;
    }

    void Lift()
    {
        _mark?.QueueFree();
        _mark = null;
    }
}
