using System.Numerics;

namespace KTable.Client.Effects;

public static class SpriteHull
{
    const int Sides = 8;
    const float Half = 0.5f;

    public static List<Vector2> Of(Func<int, int, bool> drawn, int size, float marginTexels)
    {
        var toward = Enumerable.Range(0, Sides).Select(k => new Vector2(MathF.Cos(k * MathF.Tau / Sides), MathF.Sin(k * MathF.Tau / Sides))).ToArray();
        var reach = new float[Sides];
        Array.Fill(reach, float.NegativeInfinity);
        float cell = 1f / size;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                if (!drawn(x, y)) continue;
                for (int corner = 0; corner < 4; corner++)
                {
                    var p = new Vector2((x + corner % 2) * cell - Half, Half - (y + corner / 2) * cell);
                    for (int k = 0; k < Sides; k++) reach[k] = MathF.Max(reach[k], Vector2.Dot(p, toward[k]));
                }
            }
        var hull = new List<Vector2> { new(-Half, -Half), new(Half, -Half), new(Half, Half), new(-Half, Half) };
        if (float.IsNegativeInfinity(reach[0])) return hull;
        for (int k = 0; k < Sides; k++) hull = Kept(hull, toward[k], reach[k] + marginTexels * cell);
        return hull;
    }

    const float SamePoint = 1e-10f;

    static List<Vector2> Kept(List<Vector2> shape, Vector2 toward, float reach)
    {
        var kept = new List<Vector2>(shape.Count + 1);
        void Add(Vector2 p)
        {
            if (kept.Count == 0 || Vector2.DistanceSquared(kept[^1], p) > SamePoint) kept.Add(p);
        }
        for (int i = 0; i < shape.Count; i++)
        {
            Vector2 a = shape[i], b = shape[(i + 1) % shape.Count];
            float da = Vector2.Dot(a, toward) - reach, db = Vector2.Dot(b, toward) - reach;
            if (da <= 0) Add(a);
            if (da <= 0 != db <= 0) Add(a + (b - a) * (da / (da - db)));
        }
        if (kept.Count > 1 && Vector2.DistanceSquared(kept[0], kept[^1]) <= SamePoint) kept.RemoveAt(kept.Count - 1);
        return kept;
    }

    public static float Area(IReadOnlyList<Vector2> shape)
    {
        float twice = 0;
        for (int i = 0; i < shape.Count; i++)
        {
            Vector2 a = shape[i], b = shape[(i + 1) % shape.Count];
            twice += a.X * b.Y - b.X * a.Y;
        }
        return MathF.Abs(twice) / 2;
    }

    public static bool Holds(IReadOnlyList<Vector2> shape, Vector2 p, float slack = 1e-5f)
    {
        for (int i = 0; i < shape.Count; i++)
        {
            Vector2 a = shape[i], b = shape[(i + 1) % shape.Count], along = b - a, to = p - a;
            if (along.X * to.Y - along.Y * to.X < -slack) return false;
        }
        return true;
    }
}
