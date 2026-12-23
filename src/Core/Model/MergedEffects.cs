namespace KTable.Core.Model;

public sealed record MergedEffect(string Def, double Intensity = EffectIntensity.AsMade, double Scale = 1, double Wide = 1, double Deep = 1);

public static class MergedEffects
{
    const string Standard = "std.effects.", Track = Standard + "torpedo-track", Spread = Standard + "torpedo-spread", Rain = Standard + "rain", Melee = Standard + "melee",
        Buildings = Standard + "burning-buildings";

    const double LightFoam = 0.4768, HeavyRain = 2.2, CavalryMelee = 1.6, VillageFire = 2, VillageSize = 2.5, CavalryWide = 4.0 / 3, CavalryDeep = 5.0 / 3;

    static readonly Dictionary<string, MergedEffect> Kinds = new()
    {
        [Track + "-light"] = new(Track, LightFoam), [Track + "-faint"] = new(Track, EffectIntensity.Least),
        [Spread + "-light"] = new(Spread, LightFoam), [Spread + "-faint"] = new(Spread, EffectIntensity.Least),
        [Standard + "rain-shower"] = new(Rain), [Standard + "heavy-rain"] = new(Rain, HeavyRain),
        [Standard + "cavalry-melee"] = new(Melee, CavalryMelee, Wide: CavalryWide, Deep: CavalryDeep),
        [Standard + "burning-farm"] = new(Buildings), [Standard + "burning-village"] = new(Buildings, VillageFire, VillageSize),
    };

    public static MergedEffect? Of(string def) => def.StartsWith(Standard, StringComparison.Ordinal) ? Kinds.GetValueOrDefault(def) : null;

    public static List<string> Earlier(string def) => Kinds.Where(k => k.Value.Def == def).Select(k => k.Key).ToList();

    public static void SetOn(PieceInstance p, MergedEffect merged)
    {
        double by = Math.Clamp((p.Intensity ?? EffectIntensity.AsMade) * merged.Intensity, EffectIntensity.Least, EffectIntensity.Most);
        p.Intensity = by == EffectIntensity.AsMade ? null : by;
        p.Scale = Grown(p.Scale, merged.Scale);
        p.Scales = p.Scales?.Select(s => Grown(s, merged.Scale)).ToList();
        p.Wide = Stretched(p.Wide, merged.Wide);
        p.Deep = Stretched(p.Deep, merged.Deep);
    }

    static double Grown(double scale, double by) => by == 1 || scale * by >= PieceInstance.MostScale ? scale : scale * by;

    static double? Stretched(double? was, double by) => by == 1 ? was : Math.Clamp((was ?? 1) * by, PieceInstance.LeastStretch, PieceInstance.MostStretch);
}
