using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

sealed class ToolOverlay
{
    readonly TableContext _c;
    public Node3D Root = null!;
    public ImmediateMesh Mesh { get; private set; } = null!;

    public ToolOverlay(TableContext c) { _c = c; }

    public void Build()
    {
        Mesh = new ImmediateMesh();
        var overlay = new MeshInstance3D { Mesh = Mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = Table.LiveOnlyLayer };
        Root.AddChild(overlay);
    }

    public event Action? Drawing;

    public void Redraw()
    {
        Mesh.ClearSurfaces();
        _c.Labels.RemoveWhere(RulerTool.IsLabel);
        Drawing?.Invoke();
    }

    public float Px(float pixels) => pixels * Ui.Scale / Math.Max(0.01f, _c.Rig.PixelsPerUnit());

    const float LiftPx = 2, MostLift = 0.05f;

    public float Lift => Mathf.Min(MostLift, Px(LiftPx));

    public void RibbonPx(ImmediateMesh im, StandardMaterial3D mat, List<Vec2> pts, float y, float pixels = Table.ToolPx) =>
        Ribbon.Draw(im, mat, pts, Px(pixels), _c.SheetsTop + y, _c.S.Ground);

    public void RibbonsPx(ImmediateMesh im, StandardMaterial3D mat, IReadOnlyList<List<Vec2>> lines, float y, float pixels = Table.ToolPx) =>
        Ribbon.DrawMany(im, mat, lines, Px(pixels), _c.SheetsTop + y, _c.S.Ground);

    public void SegPx(ImmediateMesh im, StandardMaterial3D mat, Vec2 a, Vec2 b, float y, float pixels = Table.ToolPx) =>
        Ribbon.Draw(im, mat, new List<Vec2> { a, b }, Px(pixels), _c.SheetsTop + y, _c.S.Ground);

    public const float CasingPx = 2;
    public const int UnderInk = 0, OverCasing = 1;

    public static StandardMaterial3D Flat(Color ink, int over) =>
        new()
        {
            AlbedoColor = ink, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = over,
        };

    public void CasedPx(IEnumerable<List<Vec2>> lines, Color ink, float pixels)
    {
        var casing = Flat(SelectionAura.Casing, UnderInk);
        var top = Flat(ink, OverCasing);
        var all = lines.Where(l => l.Count >= 2).ToList();
        foreach (var line in all) RibbonPx(Mesh, casing, line, Lift, pixels + CasingPx * 2);
        foreach (var line in all) RibbonPx(Mesh, top, line, Lift, pixels);
    }
}
