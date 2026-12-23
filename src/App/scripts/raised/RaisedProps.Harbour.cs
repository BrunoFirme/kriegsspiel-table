using Godot;

namespace KTable.App;

static partial class RaisedProps
{
    const float SteamerHalfM = 23, SteamerBeamM = 4.2f, SteamerSideM = 3.4f, FunnelM = 1.5f, FunnelHighM = 7.5f;
    const float ShipHalfM = 12, ShipBeamM = 3.2f, ShipSideM = 2.4f, MastM = 0.28f, YardM = 0.16f;
    const float PortalM = 5.5f, PortalHighM = 8, LegM = 0.6f, CabM = 3.2f, JibM = 15, JibRise = 0.55f, CounterM = 3.2f;

    static readonly Color Plating = new(0.16f, 0.16f, 0.18f);
    static readonly Color Deckhouse = new(0.86f, 0.84f, 0.78f);
    static readonly Color Funnel = new(0.58f, 0.2f, 0.16f);
    static readonly Color Sailcloth = new(0.86f, 0.82f, 0.72f);
    static readonly Color Girder = new(0.3f, 0.32f, 0.34f);

    static bool Harbour(Spot s, string cls)
    {
        switch (cls)
        {
            case "steamer":
                Steamer(s);
                return true;
            case "ship":
                Ship(s);
                return true;
            case "dockcrane":
                DockCrane(s);
                return true;
        }
        return false;
    }

    static void Steamer(Spot s)
    {
        var iron = P(Plating, RaisedCodes.Iron);
        Hull(s, SteamerHalfM, SteamerBeamM, -0.4f, SteamerSideM, iron);
        Hull(s with { At = s.At + Vector3.Up * s.U(SteamerSideM) }, SteamerHalfM * 0.93f, SteamerBeamM * 0.78f, 0, 0.12f, P(Wood.Lightened(0.25f), RaisedCodes.Timber));
        Box(s, s.Off(-SteamerHalfM * 0.07f, 0), SteamerHalfM * 0.3f, SteamerBeamM * 1.4f, SteamerSideM, 2.6f, P(Deckhouse, RaisedCodes.Timber));
        Drum(s, s.Off(-SteamerHalfM * 0.1f, 0), FunnelM, SteamerSideM + 2.6f, FunnelHighM - 2.6f, P(Funnel, RaisedCodes.Iron));
        foreach (float hold in new[] { 0.56f, 0.3f, -0.42f }) Box(s, s.Off(SteamerHalfM * hold, 0), SteamerHalfM * 0.17f, SteamerBeamM * 0.84f, SteamerSideM, 0.5f, iron);
        foreach (float mast in new[] { 0.43f, -0.28f }) Drum(s, s.Off(SteamerHalfM * mast, 0), MastM, SteamerSideM, 13, WoodPaint, 6);
    }

    static void Ship(Spot s)
    {
        Hull(s, ShipHalfM, ShipBeamM, -0.3f, ShipSideM, P(Wood.Darkened(0.12f), RaisedCodes.Timber));
        Hull(s with { At = s.At + Vector3.Up * s.U(ShipSideM) }, ShipHalfM * 0.9f, ShipBeamM * 0.74f, 0, 0.1f, P(Wood.Lightened(0.22f), RaisedCodes.Timber));
        Box(s, s.Off(-ShipHalfM * 0.6f, 0), ShipHalfM * 0.4f, ShipBeamM * 1.3f, ShipSideM, 1.5f, WoodPaint);
        var cloth = P(Sailcloth, RaisedCodes.Cloth);
        foreach (var (mast, high) in new[] { (0.42f, 17f), (-0.2f, 14f) })
        {
            var foot = s.Off(ShipHalfM * mast, 0);
            Drum(s, foot, MastM, ShipSideM, high, WoodPaint, 6);
            foreach (float up in new[] { 0.5f, 0.82f })
            {
                Axle(s, foot, s.Z, YardM, ShipBeamM * 3.4f * (1.25f - up * 0.5f), WoodPaint, ShipSideM + high * up);
                Axle(s, foot, s.Z, YardM * 2.4f, ShipBeamM * 3 * (1.25f - up * 0.5f), cloth, ShipSideM + high * up - 0.5f);
            }
        }
    }

    static void DockCrane(Spot s)
    {
        var steel = P(Girder, RaisedCodes.Iron);
        float half = PortalM / 2;
        foreach (var (dx, dz) in new[] { (half, half), (-half, half), (half, -half), (-half, -half) }) Box(s, s.Off(dx, dz), LegM, LegM, 0, PortalHighM, steel);
        Box(s, s.At, PortalM + LegM, PortalM + LegM, PortalHighM, 0.6f, steel);
        Box(s, s.At, CabM, CabM, PortalHighM + 0.6f, 2.6f, P(Plating.Lightened(0.2f), RaisedCodes.Iron));
        var reach = (s.X * 0.92f + s.Z * 0.38f).Normalized();
        var along = (reach + Vector3.Up * JibRise).Normalized();
        float pivot = PortalHighM + 2.2f, flat = Mathf.Sqrt(1 - along.Y * along.Y);
        Axle(s, s.At + reach * s.U(JibM / 2 * flat), along, 0.35f, JibM, steel, pivot + JibM / 2 * along.Y);
        Box(s, s.At - reach * s.U(CounterM), CounterM, CabM * 0.8f, PortalHighM + 0.8f, 1.6f, P(Plating, RaisedCodes.Iron));
    }
}
