namespace KTable.Core.Model;

public static class GroundHold
{
    public const byte Whole = 0;
    const double Steps = 255, Thinnest = 0.75, ThinBelow = 1, ThinGain = 0.6;

    public static byte Of(double cellsFromEdge) => cellsFromEdge >= 1 ? Whole : (byte)Math.Clamp((int)Math.Round(cellsFromEdge * Steps), 1, (int)Steps);

    public static double Share(byte hold) => hold == Whole ? 1 : hold / Steps;

    public static byte Least(byte a, byte b) => a == Whole ? b : b == Whole ? a : Math.Min(a, b);

    public static byte Most(byte a, byte b) => a == Whole || b == Whole ? Whole : Math.Max(a, b);

    public static double Laid(double halfCells)
    {
        double half = Math.Max(Thinnest, halfCells), thin = Math.Max(0, ThinBelow - half);
        return half + ThinGain * thin * thin;
    }
}
