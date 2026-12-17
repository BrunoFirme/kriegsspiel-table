using System;
using Godot;

namespace KTable.App;

readonly struct SheetSight
{
    const int MostCorners = 16, BoxFaces = 6, FaceCorners = 4;
    readonly Plane[] _edges;
    readonly Vector3 _eye, _ahead;
    readonly float _near, _flatPerPixel, _perPixelAtOne;

    public float Bias { get; }

    public readonly record struct Stamp(Transform3D From, Camera3D.ProjectionType Lens, float Open, float Near, Vector2 Offset, Vector2 Screen, float Bias);

    public static Stamp StampOf(Camera3D cam)
    {
        var view = cam.GetViewport();
        bool lens = cam.Projection == Camera3D.ProjectionType.Perspective;
        return new Stamp(cam.GlobalTransform, cam.Projection, lens ? cam.Fov : cam.Size, cam.Near, cam.FrustumOffset + new Vector2(cam.HOffset, cam.VOffset),
            view.GetVisibleRect().Size * view.Scaling3DScale, view.TextureMipmapBias);
    }

    public SheetSight(Camera3D cam)
    {
        var view = cam.GetViewport();
        var screen = view.GetVisibleRect().Size * view.Scaling3DScale;
        var from = WorldShift.ToTable(cam.GlobalTransform);
        bool flat = cam.Projection == Camera3D.ProjectionType.Orthogonal;
        float pixels = Math.Max(1, cam.KeepAspect == Camera3D.KeepAspectEnum.Height ? screen.Y : screen.X);
        float open = cam.Projection == Camera3D.ProjectionType.Perspective ? 2 * Mathf.Tan(Mathf.DegToRad(cam.Fov) / 2) : cam.Size / Math.Max(cam.Near, 1e-6f);
        _edges = [.. WorldShift.ToTable(cam.GetFrustum())];
        _eye = from.Origin;
        _ahead = -from.Basis.Z.Normalized();
        _near = cam.Near;
        _flatPerPixel = flat ? cam.Size / pixels : 0;
        _perPixelAtOne = flat ? 0 : open / pixels;
        Bias = view.TextureMipmapBias;
    }

    public SheetSight(Plane[] edges, Vector3 eye, Vector3 ahead, float near, float flatPerPixel, float perPixelAtOne, float bias)
    {
        _edges = edges;
        _eye = eye;
        _ahead = ahead.Normalized();
        _near = near;
        _flatPerPixel = flatPerPixel;
        _perPixelAtOne = perPixelAtOne;
        Bias = bias;
    }

    public float? PerPixel(Transform3D sheet, float halfWide, float halfDeep, float rise)
    {
        Span<Vector3> face = stackalloc Vector3[FaceCorners];
        if (rise <= 0)
        {
            Face(sheet, halfWide, halfDeep, 0, 0, face);
            return PerPixel(face);
        }
        var within = sheet.AffineInverse() * _eye;
        if (Math.Abs(within.X) <= halfWide && Math.Abs(within.Z) <= halfDeep && within.Y >= 0 && within.Y <= rise) return At(_near);
        float? least = null;
        for (int side = 0; side < BoxFaces; side++)
        {
            Face(sheet, halfWide, halfDeep, rise, side, face);
            if (PerPixel(face) is { } seen && !(least <= seen)) least = seen;
        }
        return least;
    }

    static void Face(Transform3D sheet, float w, float d, float rise, int side, Span<Vector3> face)
    {
        (Vector3 a, Vector3 b, Vector3 c, Vector3 e) = side switch
        {
            0 => (new Vector3(-w, 0, -d), new Vector3(w, 0, -d), new Vector3(w, 0, d), new Vector3(-w, 0, d)),
            1 => (new Vector3(-w, rise, -d), new Vector3(w, rise, -d), new Vector3(w, rise, d), new Vector3(-w, rise, d)),
            2 => (new Vector3(-w, 0, -d), new Vector3(w, 0, -d), new Vector3(w, rise, -d), new Vector3(-w, rise, -d)),
            3 => (new Vector3(-w, 0, d), new Vector3(w, 0, d), new Vector3(w, rise, d), new Vector3(-w, rise, d)),
            4 => (new Vector3(-w, 0, -d), new Vector3(-w, 0, d), new Vector3(-w, rise, d), new Vector3(-w, rise, -d)),
            _ => (new Vector3(w, 0, -d), new Vector3(w, 0, d), new Vector3(w, rise, d), new Vector3(w, rise, -d)),
        };
        (face[0], face[1], face[2], face[3]) = (sheet * a, sheet * b, sheet * c, sheet * e);
    }

    public float? PerPixel(ReadOnlySpan<Vector3> patch)
    {
        Span<Vector3> kept = stackalloc Vector3[MostCorners], cut = stackalloc Vector3[MostCorners];
        int count = Math.Min(patch.Length, MostCorners);
        patch[..count].CopyTo(kept);
        foreach (var edge in _edges)
        {
            count = Cut(kept[..count], edge, cut);
            if (count == 0) return null;
            cut[..count].CopyTo(kept);
        }
        if (_perPixelAtOne <= 0) return _flatPerPixel;
        float nearest = float.MaxValue;
        foreach (var corner in kept[..count]) nearest = Math.Min(nearest, (corner - _eye).Dot(_ahead));
        return At(Math.Max(nearest, _near));
    }

    float At(float depth) => _perPixelAtOne <= 0 ? _flatPerPixel : depth * _perPixelAtOne;

    static int Cut(ReadOnlySpan<Vector3> shape, Plane edge, Span<Vector3> cut)
    {
        int count = 0;
        for (int i = 0; i < shape.Length && count < cut.Length - 1; i++)
        {
            Vector3 here = shape[i], next = shape[(i + 1) % shape.Length];
            float from = edge.DistanceTo(here), to = edge.DistanceTo(next);
            if (from <= 0) cut[count++] = here;
            if (from <= 0 != to <= 0) cut[count++] = here + (next - here) * (from / (from - to));
        }
        return count;
    }
}
