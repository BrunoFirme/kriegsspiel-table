using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using KTable.Core.Model;

namespace KTable.App;

static class Reading
{
    public const string Key = "ruler", BearingSuffix = "-bearing";
    const double MinRise = 0.01, LeastRun = 1e-6;
    const int LengthSize = 15, BesideSize = 13;
    static readonly Color LengthInk = new(1f, 0.95f, 0.85f), BesideInk = new(1f, 0.82f, 0.6f);
    static readonly Vector2 AboveMiddle = new(0, -18), BesideEnd = new(14, -14);

    public static bool IsLabel(string key) => key.StartsWith(Key, StringComparison.Ordinal);

    static Vector3 On(TableContext c, Vec2 p, float lift) => Coords.ToWorld(p, lift + (float)c.S.Ground.At(p));

    public static void Straight(TableContext c, string key, Vec2 a, Vec2 b, float lift)
    {
        var ground = c.S.Ground;
        c.Labels.Set(key, On(c, new Vec2((a.X + b.X) / 2, (a.Z + b.Z) / 2), lift), Fmt.Distance(ground.Overland(a, b), c.S.View), LengthInk, LengthSize, AboveMiddle, centered: true, plate: true);
        if ((b - a).Length <= LeastRun) return;
        double bearing = c.S.View.Calibration.CompassBearing(Mathf.RadToDeg((float)Math.Atan2(b.X - a.X, b.Z - a.Z)));
        double rise = ground.At(b) - ground.At(a);
        var heading = string.Format(CultureInfo.InvariantCulture, "{0:000}°", bearing);
        if (Math.Abs(rise) >= MinRise) heading += $" · {(rise > 0 ? "up" : "down")} {Fmt.Distance(Math.Abs(rise), c.S.View)}";
        c.Labels.Set(key + BearingSuffix, On(c, b, lift), heading, BesideInk, BesideSize, BesideEnd, centered: false, plate: true);
    }

    public static void Along(TableContext c, string key, IReadOnlyList<Vec2> course, Vec2 at, float lift) =>
        c.Labels.Set(key, On(c, at, lift), Fmt.Distance(c.S.Ground.Overland(course), c.S.View), LengthInk, LengthSize, BesideEnd, centered: false, plate: true);

    public static void Across(TableContext c, string key, Vec2 middle, double wide, double deep, float lift) =>
        c.Labels.Set(key, On(c, middle, lift), c.S.View.Calibration.DescribeSize(wide, deep, c.S.View.Grid), LengthInk, LengthSize, centered: true, plate: true);
}
