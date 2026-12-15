using System;
using System.Collections.Generic;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

readonly record struct ModelLook(string MeshPack, string MeshFile, string TexPack, string? TexFile, string? NormalFile, string? FinishFile, Color Tint, Color LayerTint,
    string? Finish, (double Sharpness, double Strength, double Rim)? Shine);

sealed class ModelSkin
{
    const int PictureSide = 2048, DiePictureSide = 1024;

    readonly Assets _assets;
    readonly List<StandardMaterial3D> _worn = new();
    readonly Dictionary<(bool Tinted, SurfaceDraw Draw, float Fit), StandardMaterial3D> _drawn = new();

    public StandardMaterial3D Tinted { get; }
    public StandardMaterial3D Plain { get; }

    public ModelSkin(Assets assets, ModelLook look, PieceDef def, bool die)
    {
        _assets = assets;
        Tinted = Body(look.Tint, die);
        Plain = Body(look.LayerTint, die);
        _worn.Add(Tinted);
        _worn.Add(Plain);
        if (!die)
        {
            PieceFinish.Apply(Tinted, def);
            PieceFinish.Apply(Plain, def);
        }
        if (look.TexFile != null) Dress(look.TexPack, look.TexFile, die ? DiePictureSide : PictureSide, (m, t) => m.AlbedoTexture = t);
        if (look.NormalFile != null) Dress(look.MeshPack, look.NormalFile, PictureSide, (m, t) => { m.NormalEnabled = true; m.NormalTexture = t; });
        if (look.FinishFile != null && !die) Dress(look.TexPack, look.FinishFile, PictureSide, PieceFinish.Painted);
    }

    static StandardMaterial3D Body(Color c, bool die) => die
        ? new StandardMaterial3D { AlbedoColor = c, Roughness = 0.32f, Metallic = 0f, MetallicSpecular = 0.6f, CullMode = BaseMaterial3D.CullModeEnum.Back,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic }
        : new StandardMaterial3D { AlbedoColor = c, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Transparency = PieceArt.SeeThrough(c) ? BaseMaterial3D.TransparencyEnum.Alpha
            : BaseMaterial3D.TransparencyEnum.AlphaScissor };

    void Dress(string pack, string file, int side, Action<StandardMaterial3D, Texture2D> wear)
    {
        var tex = _assets.Texture(pack, file, t => { foreach (var m in _worn) wear(m, t); }, maxSize: side);
        if (tex != null) foreach (var m in _worn) wear(m, tex);
    }

    public void VertexColoured()
    {
        foreach (var m in _worn) (m.VertexColorUseAsAlbedo, m.VertexColorIsSrgb) = (true, true);
    }

    public StandardMaterial3D For(bool tinted, SurfaceDraw draw, float unitsPerMesh)
    {
        var basis = tinted ? Tinted : Plain;
        if (draw == SurfaceDraw.Plain) return basis;
        var key = (tinted, draw, draw.Grain != null ? unitsPerMesh : 0);
        if (_drawn.TryGetValue(key, out var had)) return had;
        var own = PieceArt.Drawn(basis, draw);
        FinishGrain.Fit([own], unitsPerMesh);
        _worn.Add(own);
        return _drawn[key] = own;
    }
}
