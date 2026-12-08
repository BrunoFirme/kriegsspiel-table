using System.Numerics;
using KTable.Client.Effects;

namespace KTable.Client.Tests;

public class SpriteHullTests
{
    const int Size = 64;
    const float Edge = 2, Half = 0.5f;

    static IEnumerable<Vector2> Corners(int x, int y)
    {
        for (int corner = 0; corner < 4; corner++) yield return new Vector2((x + corner % 2) / (float)Size - Half, Half - (y + corner / 2) / (float)Size);
    }

    static bool Convex(IReadOnlyList<Vector2> shape)
    {
        for (int i = 0; i < shape.Count; i++)
        {
            Vector2 a = shape[i], b = shape[(i + 1) % shape.Count], c = shape[(i + 2) % shape.Count];
            if ((b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X) < -1e-6f) return false;
        }
        return true;
    }

    [Theory]
    [InlineData(31.5f, 31.5f, 20f)]
    [InlineData(20f, 40f, 12f)]
    [InlineData(50f, 14f, 9f)]
    public void The_outline_cut_round_a_sprite_holds_every_drawn_texel_with_its_edge_to_spare_and_leaves_out_most_of_the_empty_square(float cx, float cy, float radius)
    {
        bool Drawn(int x, int y) => (x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy) < radius * radius;

        var outline = SpriteHull.Of(Drawn, Size, Edge);

        Assert.True(Convex(outline));
        Assert.All(outline, p => Assert.True(MathF.Abs(p.X) <= Half + 1e-6f && MathF.Abs(p.Y) <= Half + 1e-6f, $"{p} is on the square"));
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (Drawn(x, y)) Assert.All(Corners(x, y), p => Assert.True(SpriteHull.Holds(outline, p), $"texel {x}, {y} is inside"));
        float disc = MathF.PI * radius * radius / (Size * Size), spared = MathF.PI * (radius + Edge + 1) * (radius + Edge + 1) / (Size * Size);
        Assert.InRange(SpriteHull.Area(outline), disc, spared * 1.06f);
        Assert.True(SpriteHull.Area(outline) < 0.5f);
    }

    [Fact]
    public void A_sprite_drawn_to_its_edges_or_not_at_all_keeps_the_whole_square()
    {
        Assert.Equal(1f, SpriteHull.Area(SpriteHull.Of((_, _) => true, Size, Edge)), 4);
        Assert.Equal(1f, SpriteHull.Area(SpriteHull.Of((_, _) => false, Size, Edge)), 4);
    }
}
