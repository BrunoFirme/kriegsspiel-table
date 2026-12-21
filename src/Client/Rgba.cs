using KTable.Client.Geometry;

namespace KTable.Client;

public readonly record struct Rgba(float R, float G, float B, float A)
{
    public static readonly Rgba White = new(1, 1, 1, 1);

    public Rgba(float r, float g, float b) : this(r, g, b, 1) { }

    public static Rgba Hex(string? colour)
    {
        var h = colour?.TrimStart('#') ?? "";
        if (h.Length is 3 or 4) h = string.Concat(h.Select(ch => new string(ch, 2)));
        if (h.Length is not (6 or 8) || !h.All(Uri.IsHexDigit)) return White;
        float Part(int at) => Convert.ToInt32(h.Substring(at, 2), 16) / 255f;
        return new Rgba(Part(0), Part(2), Part(4), h.Length == 8 ? Part(6) : 1);
    }

    public Rgba Lerp(Rgba to, float weight) => new(Mathf.Lerp(R, to.R, weight), Mathf.Lerp(G, to.G, weight), Mathf.Lerp(B, to.B, weight), Mathf.Lerp(A, to.A, weight));
}
