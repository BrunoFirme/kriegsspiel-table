using System.Linq;
using Godot;

namespace KTable.App;

static class GloveCursors
{
    public const Input.CursorShape Open = Input.CursorShape.Help, Closed = Input.CursorShape.Busy, Pinned = Input.CursorShape.Wait;

    const float Size = 32, Drawn = 64, Edge = 4;
    const string Ink = "#1b1a17", Leather = "#fff";
    static readonly Vector2 Knuckles = new(32, 30), ArrowTip = new(10, 5);

    static readonly (string Path, float Width)[] Spread =
    [
        ("M24 38C22.6 32 21.2 27 19.4 21", 8.4f), ("M32 36C31.6 29 31.2 23 30.4 15.4", 8.6f), ("M40 36.4C40.6 30 41.2 24.6 41.6 17.6", 8.4f),
        ("M46.9 39.4C48.4 34.6 49.8 30.4 51 25.6", 7.4f), ("M26 48.6C20.4 46.4 16 42.4 13 36.8", 8.4f),
    ];
    static readonly (string Path, float Width)[] Curled =
    [
        ("M24 38L23.4 29.4", 8.4f), ("M32 36.6L31.8 26.6", 8.8f), ("M40 37L40.3 27.4", 8.6f),
        ("M46.9 39.4L47.8 31.8", 7.6f), ("M26 48.6C20.6 46.4 17.2 43 16.4 38", 8.6f),
    ];
    const string Palm = "M19.4 36.5C25 32.5 45 32.5 50.6 37.5C51.4 43.5 49.6 48.6 46 52.6L46.2 55H25.8L26 52.6C21.8 48.6 19.4 43.5 19.4 36.5Z";
    const string Cuff = "M25.8 53L24.2 60.4Q36 62.4 47.8 60.4L46.2 53Z", Hem = "M26 53.4Q36 55 46 53.4";
    const string SpreadCreases = "M27.2 28.4L28 34.8M36.1 26.6V33.8M45.2 29.6L43.9 35.8";
    const string CurledCreases = "M27.7 28.6L27.9 35.6M36.1 27L36 34.8M44.2 29.6L43.8 36.2M21.2 38.6C21.4 41.6 23 43.8 26 45";
    const float CreaseWidth = 1.7f, HemWidth = 2.2f;

    const string Arrow = "M10 5V43.4L18.8 35L25 49.2L31.8 46.2L25.6 32.6L38 31.8Z";
    const string Shackle = "M42.4 47V42.6A5.1 5.1 0 0 1 52.6 42.6V47", Lock = "M39.6 45.4H55.4A2.6 2.6 0 0 1 58 48V58.4A2.6 2.6 0 0 1 55.4 61H39.6A2.6 2.6 0 0 1 37 58.4V48A2.6 2.6 0 0 1 39.6 45.4Z";
    const string Keyhole = "M47.5 51.4V55.2";
    const float ArrowEdge = 3, ShackleWidth = 3.2f, ShackleEdge = 8.4f;

    static float _madeFor;

    public static void Fit()
    {
        if (Mathf.IsEqualApprox(_madeFor, Ui.Scale)) return;
        _madeFor = Ui.Scale;
        foreach (var shape in new[] { Open, Closed, Pinned })
            if (Picture(shape) is { } image)
                Input.SetCustomMouseCursor(ImageTexture.CreateFromImage(image), shape, Spot(shape));
    }

    public static Vector2 Spot(Input.CursorShape shape) => (shape == Pinned ? ArrowTip : Knuckles) * Ui.Px(Size) / Drawn;

    public static Image? Picture(Input.CursorShape shape)
    {
        var drawing = shape == Open ? Glove(Spread, SpreadCreases) : shape == Closed ? Glove(Curled, CurledCreases) : PinnedArrow;
        var image = new Image();
        var svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {Drawn} {Drawn}\" width=\"{Drawn}\" height=\"{Drawn}\">{drawing}</svg>";
        return image.LoadSvgFromString(svg, Ui.Px(Size) / Drawn) == Error.Ok ? image : null;
    }

    static string PinnedArrow =>
        Solid(Arrow) + Line(Shackle, Ink, ShackleEdge) + Solid(Lock) + Line(Shackle, Leather, ShackleWidth) + Line(Keyhole, Ink, ArrowEdge);

    static string Glove((string Path, float Width)[] fingers, string creases) =>
        string.Concat(fingers.Select(f => Line(f.Path, Ink, f.Width + Edge))) + Filled(Palm, Ink, Edge) + Filled(Cuff, Ink, Edge)
        + Filled(Palm, Leather, 0) + Filled(Cuff, Leather, 0) + string.Concat(fingers.Select(f => Line(f.Path, Leather, f.Width)))
        + Line(creases, Ink, CreaseWidth) + Line(Hem, Ink, HemWidth);

    static string Solid(string path) =>
        System.FormattableString.Invariant($"<path d=\"{path}\" fill=\"{Leather}\" stroke=\"{Ink}\" stroke-width=\"{ArrowEdge}\" stroke-linejoin=\"round\"/>");

    static string Filled(string path, string colour, float edge) =>
        System.FormattableString.Invariant($"<path d=\"{path}\" fill=\"{colour}\" stroke=\"{colour}\" stroke-width=\"{edge}\" stroke-linejoin=\"round\"/>");

    static string Line(string path, string colour, float width) =>
        System.FormattableString.Invariant($"<path d=\"{path}\" fill=\"none\" stroke=\"{colour}\" stroke-width=\"{width}\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>");
}
