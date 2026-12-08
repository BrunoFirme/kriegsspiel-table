using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

static class SpriteCutTests
{
    const float Lifted = 0.5f, Alike = 2.5f / 255;
    const int Frames = 4;
    static readonly string[] Sprites = { "puff", "dust", "mist", "flame", "flash", "muzzle", "spark", "drop" };

    static async Task<Image> Seen(TestRunner r, MeshInstance3D shown, Mesh mesh)
    {
        shown.Mesh = mesh;
        await r.Frames(Frames);
        return r.GetViewport().GetTexture().GetImage();
    }

    static float Apart(Image a, Image b)
    {
        float most = 0;
        for (int y = 0; y < a.GetHeight(); y++)
            for (int x = 0; x < a.GetWidth(); x++)
            {
                Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                most = Mathf.Max(most, Mathf.Max(Mathf.Abs(p.R - q.R), Mathf.Max(Mathf.Abs(p.G - q.G), Mathf.Abs(p.B - q.B))));
            }
        return most;
    }

    [NodeTest]
    static async Task Every_effect_sprite_is_drawn_on_a_shape_cut_round_what_shows_smaller_than_its_square(TestRunner r)
    {
        await r.Frame();
        foreach (var name in Sprites)
        {
            var corners = EffectFx.SpriteMesh(name).SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            double area = 0;
            for (int i = 0; i + 2 < corners.Length; i += 3) area += Math.Abs((corners[i + 1] - corners[i]).Cross(corners[i + 2] - corners[i]).Z) / 2;
            Check.That(area > 0.1 && area < 0.9 && corners.All(c => Math.Abs(c.X) <= 0.5f && Math.Abs(c.Y) <= 0.5f && c.Z == 0), $"{name} is drawn on {area:0.00} of its square");
        }
        Check.That(ReferenceEquals(EffectFx.SpriteMesh("puff"), EffectFx.SpriteMesh("puff")), "one shape serves every puff");
    }

    [ScreenTest]
    static async Task A_sprite_on_its_cut_shape_is_the_same_picture_as_on_its_whole_square_close_up_and_small(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0);
        await r.Frame();
        if (!t.Table.Rig.TopDown) t.Table.Rig.ToggleTopDown();
        var shown = new MeshInstance3D { RotationDegrees = new Vector3(-90, 0, 0), Position = Coords.ToWorld(new Vec2(0, 0), Lifted), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        t.Table.AddChild(shown);
        foreach (float across in new[] { 2f, 30f })
        {
            t.Table.Rig.Frame(Coords.ToWorld(new Vec2(0, 0)), across);
            foreach (var name in Sprites)
            {
                shown.MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps, TextureRepeat = false, AlbedoTexture = EffectFx.Sprite(name), AlbedoColor = new Color(0.1f, 0.1f, 0.3f),
                };
                var whole = await Seen(r, shown, new QuadMesh { Size = Vector2.One });
                var cut = await Seen(r, shown, EffectFx.SpriteMesh(name));
                var none = await Seen(r, shown, new QuadMesh { Size = Vector2.Zero });
                Check.That(Apart(whole, none) > 0.2f, $"{name} shows on the table at {across} across");
                float apart = Apart(whole, cut);
                Check.That(apart <= Alike, $"{name} at {across} across: cut and whole differ by {apart * 255:0.0} of 255 at most");
            }
        }
    }
}
