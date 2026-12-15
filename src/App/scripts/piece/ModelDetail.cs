using System.Collections.Generic;
using Godot;

namespace KTable.App;

static class ModelDetail
{
    public const int MostTrianglesWithLevels = 400_000;
    const int Corners = 3;

    public static ArrayMesh ForDrawing(ArrayMesh read)
    {
        var surfaces = new List<(Godot.Collections.Array Arrays, string Name)>();
        long triangles = 0;
        for (int s = 0; s < read.GetSurfaceCount(); s++)
        {
            if (read.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) return read;
            var st = new SurfaceTool();
            st.CreateFrom(read, s);
            st.Index();
            st.OptimizeIndicesForCache();
            var arrays = st.CommitToArrays();
            if (arrays[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.PackedInt32Array) return read;
            triangles += arrays[(int)Mesh.ArrayType.Index].AsInt32Array().Length / Corners;
            surfaces.Add((arrays, read.SurfaceGetName(s)));
        }
        if (surfaces.Count == 0) return read;
        var made = new ArrayMesh();
        foreach (var (arrays, name) in surfaces)
        {
            made.AddSurface(Mesh.PrimitiveType.Triangles, arrays, levels: triangles <= MostTrianglesWithLevels ? ModelLevels.Of(arrays) : null);
            made.SurfaceSetName(made.GetSurfaceCount() - 1, name);
        }
        return made;
    }
}
