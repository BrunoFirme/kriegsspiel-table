using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

static class BuiltNear
{
    public const float ReachM = 32;
    public const float WidestHalfM = 6;
    const float LeastTexelM = 2;
    const int MostSide = 1024, House = 0, Way = 1;

    static readonly string[] Grounds = ["yard", "square", "garden", "pen", "forum", "churchyard", "parade", "threshing", "orchard", "vineyard", "arena", "quarry", "saltpans", "airstrip", "terreplein", "ravelin", "platform", "moat", "drymoat", "glacis", "allotments",
        "pitch", "minefield"];

    static float HalfM(string cls) => cls switch
    {
        "highway" => WidestHalfM,
        "chaussee" => 4.75f,
        "street" or "road" => 3.25f,
        "railway" => 2.4f,
        "quay" => 3,
        "lane" or "causeway" => 1.8f,
        "track" => 1.3f,
        "wall" or "palisade" or "mole" or "dam" or "trench" or "wardwall" => 1.1f,
        "rampart" => 5.5f,
        _ => -1,
    };

    public readonly record struct Field(int Cols, int Rows, byte[] Texels, float WideM, float DeepM);

    public static Field Of(IReadOnlyList<BuiltPainter.Shape> shapes, float fullWidth, float fullHeight, float perMetre)
    {
        if (shapes.Count == 0 || perMetre <= 0) return new Field(1, 1, [255, 255], 0, 0);
        float wideM = fullWidth / perMetre, deepM = fullHeight / perMetre, texel = Mathf.Max(LeastTexelM, Mathf.Max(wideM, deepM) / MostSide);
        int cols = Math.Max(1, Mathf.CeilToInt(wideM / texel)), rows = Math.Max(1, Mathf.CeilToInt(deepM / texel));
        var field = new Field(cols, rows, new byte[cols * rows * 2], wideM, deepM);
        Array.Fill(field.Texels, (byte)255);
        InBands(field, shapes, new Rect2I(0, 0, cols, rows));
        return field;
    }

    const long AcrossCoresFrom = 200_000;

    static void InBands(Field field, IReadOnlyList<BuiltPainter.Shape> shapes, Rect2I within)
    {
        int rows = within.Size.Y, bands = (long)shapes.Count * within.Area < AcrossCoresFrom ? 1 : Math.Clamp(System.Environment.ProcessorCount, 1, rows);
        Parallel.For(0, bands, band =>
        {
            int from = within.Position.Y + (int)((long)rows * band / bands), to = within.Position.Y + (int)((long)rows * (band + 1) / bands);
            foreach (var s in shapes) Lay(field, s, new Rect2I(within.Position.X, from, within.Size.X, to - from));
        });
    }

    public static void Again(Field field, IEnumerable<BuiltPainter.Shape> near, Rect2 uv)
    {
        var size = new Vector2(field.WideM, field.DeepM);
        var box = new Rect2(uv.Position * size, uv.Size * size).Grow(ReachM + WidestHalfM);
        int x0 = Math.Clamp((int)(box.Position.X / field.WideM * field.Cols), 0, field.Cols - 1), x1 = Math.Clamp((int)(box.End.X / field.WideM * field.Cols), 0, field.Cols - 1);
        int y0 = Math.Clamp((int)(box.Position.Y / field.DeepM * field.Rows), 0, field.Rows - 1), y1 = Math.Clamp((int)(box.End.Y / field.DeepM * field.Rows), 0, field.Rows - 1);
        var within = new Rect2I(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        for (int y = y0; y <= y1; y++) Array.Fill(field.Texels, (byte)255, (y * field.Cols + x0) * 2, within.Size.X * 2);
        InBands(field, near.ToList(), within);
    }

    static void Lay(Field field, BuiltPainter.Shape s, Rect2I within)
    {
        bool stands = s.Kind == PartKinds.Block || s.Kind == PartKinds.Area && Array.IndexOf(Grounds, s.Class) >= 0;
        float half = s.Kind == PartKinds.Line ? HalfM(s.Class) : -1;
        if (!stands && half < 0 || s.Uv.Length < 2) return;
        var size = new Vector2(field.WideM, field.DeepM);
        int layer = stands ? House : Way;
        float margin = Math.Max(half, 0);
        int count = stands ? s.Uv.Length : s.Uv.Length - 1;
        for (int i = 0; i < count; i++)
        {
            Vector2 a = s.Uv[stands ? (i + s.Uv.Length - 1) % s.Uv.Length : i] * size, b = s.Uv[stands ? i : i + 1] * size;
            var (x0, y0, x1, y1) = Texels(field, new Rect2(a, Vector2.Zero).Expand(b).Grow(ReachM + margin), within);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    Mark(field, x, y, layer, Mathf.Max(0, Off(Centre(field, x, y), a, b) - margin));
        }
        if (stands) Fill(field, s.Uv, size, layer, within);
    }

    static (int X0, int Y0, int X1, int Y1) Texels(Field field, Rect2 box, Rect2I within) =>
        (Math.Max(within.Position.X, Math.Clamp((int)(box.Position.X / field.WideM * field.Cols), 0, field.Cols - 1)),
         Math.Max(within.Position.Y, Math.Clamp((int)(box.Position.Y / field.DeepM * field.Rows), 0, field.Rows - 1)),
         Math.Min(within.End.X - 1, Math.Clamp((int)(box.End.X / field.WideM * field.Cols), 0, field.Cols - 1)),
         Math.Min(within.End.Y - 1, Math.Clamp((int)(box.End.Y / field.DeepM * field.Rows), 0, field.Rows - 1)));

    static Vector2 Centre(Field field, int x, int y) => new((x + 0.5f) / field.Cols * field.WideM, (y + 0.5f) / field.Rows * field.DeepM);

    static void Mark(Field field, int x, int y, int layer, float off)
    {
        int i = (y * field.Cols + x) * 2 + layer;
        byte near = (byte)Mathf.Clamp(off / ReachM * 255, 0, 255);
        if (near < field.Texels[i]) field.Texels[i] = near;
    }

    static void Fill(Field field, Vector2[] ring, Vector2 size, int layer, Rect2I within)
    {
        var box = new Rect2(ring[0] * size, Vector2.Zero);
        foreach (var p in ring) box = box.Expand(p * size);
        var (x0, y0, x1, y1) = Texels(field, box, within);
        var crossings = new List<float>();
        for (int y = y0; y <= y1; y++)
        {
            float py = Centre(field, 0, y).Y;
            crossings.Clear();
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                Vector2 a = ring[j] * size, b = ring[i] * size;
                if (a.Y > py != b.Y > py) crossings.Add((b.X - a.X) * (py - a.Y) / (b.Y - a.Y) + a.X);
            }
            crossings.Sort();
            for (int k = 0; k + 1 < crossings.Count; k += 2)
                for (int x = x0; x <= x1; x++)
                {
                    float px = Centre(field, x, y).X;
                    if (px > crossings[k] && px < crossings[k + 1]) Mark(field, x, y, layer, 0);
                }
        }
    }

    static float Off(Vector2 p, Vector2 a, Vector2 b)
    {
        var run = b - a;
        float along = run.LengthSquared() <= 0 ? 0 : Mathf.Clamp((p - a).Dot(run) / run.LengthSquared(), 0, 1);
        return (p - (a + run * along)).Length();
    }

}
