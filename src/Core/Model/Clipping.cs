namespace KTable.Core.Model;

public sealed class ClippedShape
{
    public double Wide { get; set; } = 1;
    public double Deep { get; set; } = 1;
    public double Thick { get; set; }
    public double Across { get; set; }
    public double Back { get; set; }
    public string Outline { get; set; } = "box";
}

public sealed class ClippedRest
{
    public string On { get; set; } = "";
    public double Lift { get; set; }
}

public sealed class ClippedPiece
{
    public PieceInstance Piece { get; set; } = new();
    public ClippedShape? Shape { get; set; }
    public ClippedRest? Held { get; set; }
    public List<ClippedRest>? Rests { get; set; }
}

public sealed class Clipping
{
    public const int CurrentFormat = 1;
    public int Format { get; set; } = CurrentFormat;
    public string From { get; set; } = "";
    public List<string> Packs { get; set; } = new();
    public Vec2 Center { get; set; }
    public List<ClippedPiece> Pieces { get; set; } = new();
}
