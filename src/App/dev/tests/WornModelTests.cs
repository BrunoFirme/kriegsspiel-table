using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Core;
using KTable.Core.Model;
using KTable.Core.Protocol;

namespace KTable.App;

static class WornModelTests
{
    const string U = Layers.Umpire;
    const float Near = 0.02f;

    static void Box(string dir, string name, double wide, double deep)
    {
        string x = (wide / 2).ToString(CultureInfo.InvariantCulture), z = (deep / 2).ToString(CultureInfo.InvariantCulture);
        File.WriteAllLines(Path.Combine(dir, name + ".obj"), new[]
        {
            $"v -{x} 0 -{z}", $"v {x} 0 -{z}", $"v {x} 0 {z}", $"v -{x} 0 {z}",
            $"v -{x} 0.1 -{z}", $"v {x} 0.1 -{z}", $"v {x} 0.1 {z}", $"v -{x} 0.1 {z}",
            "f 1 2 3 4", "f 5 8 7 6", "f 1 5 6 2", "f 2 6 7 3", "f 3 7 8 4", "f 4 8 5 1",
        });
    }

    static void Formations(PackageStore store)
    {
        var dir = Path.Combine(store.Root, "lines", "assets");
        Directory.CreateDirectory(dir);
        Box(dir, "column", 1, 1.09);
        Box(dir, "line", 3, 0.24);
        var pack = new PackManifest { Id = "lines", Name = "Lines" };
        pack.Assets["column"] = new AssetEntry { File = "assets/column.obj", Kind = "mesh" };
        pack.Assets["line"] = new AssetEntry { File = "assets/line.obj", Kind = "mesh" };
        store.RegisterDef(pack, new PieceDef
        {
            Id = "regiment", Name = "Regiment", Kind = "model", Mesh = "column", Size = new Size2(1.4, 0.763), LocalUnit = new Size2(1.4, 0.7), HeightScale = 1, Thickness = 0.1, Shape = "box",
        });
        store.RegisterDef(pack, new PieceDef
        {
            Id = "line", Name = "Line", Kind = "model", Mesh = "line", Size = new Size2(3.9, 0.312), LocalUnit = new Size2(1.3, 1.3), HeightScale = 1, Thickness = 0.1, Shape = "box",
        });
    }

    static Vector3 Drawn(PieceNode n)
    {
        var model = n.GetChildren().OfType<MeshInstance3D>().First(m => m.Mesh is ArrayMesh);
        return (model.GlobalTransform * model.Mesh.GetAabb()).Size;
    }

    static bool Close(float a, float b) => Mathf.Abs(a - b) < Near;

    [NodeTest]
    static async Task A_stretched_block_keeps_its_stretch_in_the_formation_it_wears(TestRunner r)
    {
        var t = OfflineTable.Make(r, pieces: 0, prepare: Formations, arrange: g => g.Layers[U].Add(new PieceInstance { Id = "regiment", Def = "regiment", Pos = new Vec2(3, 2) }));
        await r.Frames(20);
        var own = Drawn(t.Node("regiment"));
        Check.That(Close(own.X, 1.4f) && Close(own.Z, 0.763f), $"it starts as its own column: {own}");
        t.S.Do(new SetPicture { Layer = U, Id = "regiment", Picture = "line" });
        await r.Frames(20);
        var n = t.Node("regiment");
        var line = Drawn(n);
        Check.That(Close(line.X, 4.2f) && Close(line.Z, 0.168f), $"in line it is drawn at its own stretch, not at the line kind's: {line}");
        Check.That(Close(n.Footprint.X, 4.2f) && Close(n.Footprint.Y, 0.168f), $"its footprint follows: {n.Footprint}");
        Check.That(Close(line.Y, own.Y), $"it stands as tall as before: {line.Y:0.000} against {own.Y:0.000}");
        t.S.Do(new SetPicture { Layer = U, Id = "regiment", Picture = "" });
        await r.Frames(20);
        var back = Drawn(t.Node("regiment"));
        Check.That(Close(back.X, own.X) && Close(back.Z, own.Z), $"back in column it is as it started: {back}");
        Check.Equal(0, t.Errors.Count, string.Join("; ", t.Errors));
    }
}
