using System.IO;
using System.Threading.Tasks;
using Godot;
using KTable.Core;

namespace KTable.App;

sealed partial class GroundPrimer : Node
{
    public const string Line = "Preparing the ground";
    const string MarkFile = "ground-prepared.txt";
    const int Side = 16, FramesDrawn = 2;
    const double KeptSeconds = 120;

    SubViewport _painted = null!;

    public static string MarkPath => Path.Combine(OS.GetUserDataDir(), MarkFile);

    public static string Made(string build) =>
        string.Join("\n", build, RenderingServer.GetCurrentRenderingDriverName(), RenderingServer.GetVideoAdapterName(), RenderingServer.GetRenderingDevice()?.GetDevicePipelineCacheUuid() ?? "");

    public static bool Stale(string made, string file) => BestEffort.Read(() => File.Exists(file) ? File.ReadAllText(file) : "", "") != made;

    public static void Mark(string made, string file) => BestEffort.Try(() => KTable.Core.Json.WriteAtomic(file, made));

    public static async Task AtLaunch(Node host, Label state)
    {
        string made = Made(TitleStyle.BuildInfo());
        if (DisplayServer.GetName() == "headless" || !Stale(made, MarkPath)) return;
        state.Text = Line;
        await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await Prepare(host);
        Mark(made, MarkPath);
        state.Text = "";
    }

    public static async Task Prepare(Node host)
    {
        var primer = new GroundPrimer { Name = "GroundPrimer" };
        host.AddChild(primer);
        for (int i = 0; i < FramesDrawn; i++) await primer.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        primer._painted.QueueFree();
    }

    public override void _Ready()
    {
        _painted = new SubViewport { Size = new Vector2I(Side, Side), Disable3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        _painted.AddChild(new ColorRect { Size = new Vector2(Side, Side), Material = new ShaderMaterial { Shader = GroundTiles.BakeShader } });
        var built = new Node2D { Material = new ShaderMaterial { Shader = SurfaceBook.Shader } };
        _painted.AddChild(built);
        RenderingServer.CanvasItemAddTriangleArray(built.GetCanvasItem(), [0, 1, 2], [Vector2.Zero, Vector2.Right, Vector2.Down], [Colors.Transparent, Colors.Transparent, Colors.Transparent],
            [Vector2.Zero, Vector2.Zero, Vector2.Zero]);
        AddChild(_painted);
        var raised = new SubViewport { Size = new Vector2I(Side, Side), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        foreach (var shader in new[] { ReliefSurface.GroundShader, GroundTiles.ViewShader })
            raised.AddChild(new MeshInstance3D { Mesh = new QuadMesh(), MaterialOverride = new ShaderMaterial { Shader = shader } });
        AddChild(raised);
        var kept = new Timer { WaitTime = KeptSeconds, OneShot = true, Autostart = true };
        kept.Timeout += QueueFree;
        AddChild(kept);
    }
}
