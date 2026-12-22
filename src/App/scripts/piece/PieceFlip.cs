using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

public partial class PieceNode
{
    bool _shownFaceDown, _shownNoShadow, _flipping, _held;
    int _settling;
    public bool Held
    {
        get => _held;
        set
        {
            _held = Fit.Lifted(value);
            ShowFarSide();
            Mark.Follows();
        }
    }
    public void BeginSettle() { _settling++; ShowFarSide(); }
    public void EndSettle()
    {
        if (_settling > 0) _settling--;
        ShowFarSide();
    }
    public bool Placed => Held || _settling > 0;
    public bool Flung { get; set; }
    public bool Away => Held || Flung;
    bool _shownElsewhere;
    public bool AtRest => !Placed && !_flipping && !_shownElsewhere && !GlideShown && !Growing;
    public bool Growing { get; set; }
    int _flipGen;
    StandardMaterial3D? _backMat;

    public string CardTitle => Piece.Text.GetValueOrDefault("Name") is { Length: > 0 } nm ? nm : Piece.Label is { Length: > 0 } lb ? lb : Def?.Name ?? Piece.Def;

    public float LiftY => Piece.FaceDown ? _thickness : 0;
    float _poseYaw, _flipA;
    Vector3 Pose(double rotDeg) => PoseFromYaw(Coords.Yaw(rotDeg));
    public Vector3 PoseFromYaw(float yaw)
    {
        _poseYaw = yaw;
        _tilt = Basis.Identity;
        if (!_flipping) _flipA = Piece.FaceDown ? Mathf.Pi : 0;
        return new Vector3(0, _poseYaw, _flipA);
    }
    public Vector3 SlabCentre => Piece.HasTilt ? Transform * SlabMiddle : Position - Vector3.Up * LiftY + Vector3.Up * _thickness / 2;

    StandardMaterial3D BackMat(bool scissor, bool oneSided = false) => _backMat ??= BackPrint(scissor, oneSided);

    StandardMaterial3D BackPrint(bool scissor, bool oneSided)
    {
        if (CurrentBack() is { } back && _s.PackOfDef(Piece.Def) is { } pack && pack.Assets.TryGetValue(back, out var a))
            return Art.Print(pack.Id, a.File, _texSize > 0 ? _texSize : 512, PrintTint(), scissor, oneSided);
        var (pkg, rel, size) = TexKey();
        return Art.Print(pkg, rel, size, PrintTint(), scissor, oneSided);
    }

    void SyncSide()
    {
        if (Piece.FaceDown == _shownFaceDown) return;
        _shownFaceDown = Piece.FaceDown;
        Sounds?.Flip(this);
        _ = FlipAnim(++_flipGen, Piece.FaceDown);
    }

    async Task FlipAnim(int gen, bool toDown)
    {
        _flipping = true;
        ShowFarSide();
        const double dur = 0.36;
        double t = 0;
        float depth = Footprint.X, th = _thickness, from = toDown ? 0 : Mathf.Pi;
        while (t < dur)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsInstanceValid(this) || gen != _flipGen) return;
            t += GetProcessDeltaTime();
            float k = Mathf.Clamp((float)(t / dur), 0, 1);
            float a = from + Mathf.Pi * (1 - Mathf.Cos(Mathf.Pi * k)) / 2;
            var p = Piece;
            _flipA = a;
            if (Placed) { Turn(PoseBasis(_poseYaw, _flipA)); continue; }
            float s = Mathf.Abs(Mathf.Sin(a));
            float lift = depth / 2 * s + th * (1 - Mathf.Cos(a)) / 2 + Mathf.Min(0.35f, depth * 0.15f) * s;
            var (baseY, up, _) = RestAt(p.Pos, p.RotDeg, p.Y, p.Stack);
            _tilt = TiltTo(up);
            Transform = p.HasTilt ? TiltedRest(_tilt, p.Pos, baseY) : new Transform3D(_tilt * Basis.FromEuler(new Vector3(0, _poseYaw, _flipA)), Coords.ToWorld(p.Pos, baseY) + Up * lift);
            Mark.Follows();
        }
        _flipping = false;
        ShowFarSide();
        _flipA = Piece.FaceDown ? Mathf.Pi : 0;
        if (!Placed) Rest(Piece.Pos, Piece.RotDeg, Piece.Y, Piece.Stack);
        else Turn(PoseBasis(_poseYaw, _flipA));
        SyncWidgets(force: true);
    }

    public void TakenInHand() => StopDieAnim();

    public int? PageButtonAt(Vec2 point) =>
        _flipping || Piece.FaceDown ? null : _prints.PageAt(Coords.ToLocal(point, Piece.Pos, Piece.RotDeg));

    public (string name, int value)? CardButtonAt(Vec2 point)
    {
        if (_flipping) return null;
        var local = Coords.ToLocal(point, Piece.Pos, Piece.RotDeg);
        return _prints.ButtonAt(local, Piece.FaceDown);
    }
}
