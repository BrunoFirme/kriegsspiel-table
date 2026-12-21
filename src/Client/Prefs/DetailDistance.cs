using System;

namespace KTable.Client.Prefs;

public readonly record struct DetailDistance(float PieceDetail, float LetteringReach, float RaisedReachM, float RaisedDetailM, float LampReachM)
{
    const float BodySizes = 80, NearestBody = 30, FarthestBody = 1500, Same = 0.01f;
    const float LowPieces = 0.5f, LowLettering = 32, LowRaisedM = 1000, LowLampsM = 400, HighPieces = 2, HighRaisedDetailM = 1600;

    public static readonly (string Name, DetailDistance Set)[] Presets =
    {
        ("Low", new(LowPieces, LowLettering, LowRaisedM, Settings.RaisedDetailLeast, LowLampsM)),
        ("Usual", new(Settings.PieceDetailUsual, Settings.ReachOff, Settings.RaisedReachOff, Settings.RaisedDetailUsual, Settings.LampReachOff)),
        ("High", new(HighPieces, Settings.ReachOff, Settings.RaisedReachOff, HighRaisedDetailM, Settings.LampReachOff)),
        ("Everything", new(Settings.PieceDetailOff, Settings.ReachOff, Settings.RaisedReachOff, Settings.RaisedDetailMost, Settings.LampReachOff)),
    };

    public static DetailDistance Of(Settings c) => new(c.PieceDetail, c.LetteringReach, c.RaisedReachM, c.RaisedDetailM, c.LampReachM);

    public static int PresetOf(Settings c) => Array.FindIndex(Presets, p => p.Set.Near(Of(c)));

    public void Into(Settings c) =>
        (c.PieceDetail, c.LetteringReach, c.RaisedReachM, c.RaisedDetailM, c.LampReachM) = (PieceDetail, LetteringReach, RaisedReachM, RaisedDetailM, LampReachM);

    bool Near(DetailDistance o) =>
        Close(PieceDetail, o.PieceDetail) && Close(LetteringReach, o.LetteringReach) && Close(RaisedReachM, o.RaisedReachM) && Close(RaisedDetailM, o.RaisedDetailM) && Close(LampReachM, o.LampReachM);

    static bool Close(float a, float b) => Math.Abs(a - b) <= Same * Math.Max(1, Math.Abs(b));

    public static bool Unlimited(float pieceDetail) => pieceDetail >= Settings.PieceDetailOff;

    public static float LevelPixels(float pieceDetail) => Unlimited(pieceDetail) ? 0 : 1 / Math.Max(pieceDetail, Settings.PieceDetailLeast);

    public static float BodyRange(float longest, float pieceDetail) => Unlimited(pieceDetail) ? 0 : Math.Clamp(longest * BodySizes, NearestBody, FarthestBody) * pieceDetail;
}
