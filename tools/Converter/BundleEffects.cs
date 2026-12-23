using System.Text.RegularExpressions;
using KTable.Client.Effects;
using KTable.Core;
using KTable.Core.Model;

namespace KTable.Converter;

public sealed class BundleEffects
{
    const double ReachByName = 3;
    const double Digits = 4;
    const double Village = 2;

    sealed record Known(string Preset, double Reach, int Loop = 0, double? Intensity = null);

    static readonly Dictionary<string, Known> Bundles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["B89A13D24198F5D661BB3327FB2A516BD4B00EE8"] = new("smoke-cloud", 6.5, 0),
        ["936CFA9C80F455F7CD5560613ED189A82476DF17"] = new("powder-smoke", 8, 0),
        ["F00D2016A0B4205FD9CE2CA105D5FD1B1B21C698"] = new("bivouac-fire", 4, 2),
        ["103ED7C68BD6B03789A610904FB2931CABCF86AF"] = new("burning-buildings", 2.7, 0),
        ["B2D57713BFFD619F77490690B49B2A9A990CDF9C"] = new("burning-buildings", 2, 2),
        ["1743CD5CF4C5925B97A1B71868D931C12C240DEE"] = new("gun-firing", 4, 2),
        ["3259CD2646D7C3C9EC7F1103F80567181AAB20E5"] = new("shell-burst", 4, 2),
        ["AD4FD523D8560A54AC88CA26C716C3FD187134FB"] = new("shell-burst", 2, 0),
        ["A80B03D01C9FED5B2192926BD0FEEDECDC6F267D"] = new("roundshot-in-water", 3, 2),
        ["835F8AF098C7FD1746671D9215DAF89BF2493554"] = new("torches", 3, 2),
        ["B0CFC98AC32260E7DD6B541C0EE3A0AC695E1FDC"] = new("burning-buildings", 4, 0, Village),
        ["24FCEE3A1444E8547A92A175B79239A9C4359CD3"] = new("burning-buildings", 3, 0, Village),
        ["EBB552BFB00C5E69E7355FCD1CCA326DBF2C1B99"] = new("burning-buildings", 3, 0, Village),
        ["A1C785BE57822DE882402288E86870688EE4AA2F"] = new("burning-buildings", 3, 0, Village),
        ["560653E1E89DE78650125B30EDBFE0C9757ECBE9"] = new("burning-buildings", 4, 0, Village),
        ["0B3D5F79BFA4C3F4509FA5DD9E2F3B91F4B389A0"] = new("burning-buildings", 2, 0, Village),
        ["75880F9A59E3C08B51A3B737B62B3D684495FE24"] = new("burning-buildings", 2, 0),
        ["B0F3235BDB34CEAFDBAC47823E9094F78304BDAC"] = new("burning-buildings", 2, 0),
        ["7FD60F00A58950F4DF5517C3A6800DBF182F9433"] = new("burning-buildings", 2, 0),
        ["4BD684A7AB4C90A025C98621E690E23582E92A59"] = new("burning-buildings", 2, 0),
        ["57C1819AE1A7EC8C428A88DA749AFD3F71B0C56B"] = new("burning-buildings", 2.5, 0),
        ["9D3FD46C05BA806727DF2355BDF22131B862C76C"] = new("burning-buildings", 1.5, 0),
        ["D2C93C6379A5D4CE701FA9FB97ADB19DD3225281"] = new("burning-buildings", 1, 0),
        ["8EE6C351C97E8C1016A4D610696B3D8E212F3138"] = new("burning-buildings", 1, 0),
        ["B815CB61843B16A88FAA665DCFCE825009953284"] = new("burning-buildings", 1, 0),
        ["80B7AA8E982CF16D8098FC99030C6E64878853E2"] = new("burning-buildings", 3, 2),
        ["517F3625489E7A80F31469D45AD4850D574063B7"] = new("burning-buildings", 2, 2),
        ["FF30A7D55B32EA292A5C6104EFC4ECBAC1E7296B"] = new("burning-buildings", 2, 2),
        ["C919A48589E0DE463F834855EDDAACBD2CED8E44"] = new("morning-mist", 12, 1),
        ["F61DB8155A9F53B4AE89CD6FFF758F1B9EA9E0E5"] = new("morning-mist", 8, 0),
        ["3C3ADA0562A7796BAC79D849E43C75A722272235"] = new("rain", 4, 2),
        ["C99214EE263A75A5CBDF7194C3DE121FBBC49F53"] = new("rain", 12, 2),
        ["04F7E144E71CBFA242E5C2C0B6CAE40D7AD59DD1"] = new("embers", 3, 2),
        ["079837F7F8F156CF5B79A4DC554973210CD4CBA9"] = new("embers", 3, 2),
        ["6E8EBE0510E96850480FB787A8606F6145B24230"] = new("embers", 1, 0),
        ["0D98971C3BE35FEFB955FA778E13419B6078985F"] = new("embers", 4, 0),
        ["ED410C2D038E3A96FF75EAEF2E4EA477B076F8D6"] = new("embers", 3, 5),
        ["030E20EE8CDFC806EFE88789809827FB49D06AB0"] = new("embers", 3, 2),
    };

    static readonly Dictionary<string, string> PresetOfKind = new()
    {
        ["powder"] = "musket-volley", ["cannon"] = "gun-firing", ["burst"] = "shell-burst", ["fire"] = "burning-buildings",
        ["lamps"] = "torches", ["smoke"] = "powder-smoke", ["dust"] = "cavalry-dust", ["fog"] = "battle-haze",
        ["rain"] = "rain", ["snow"] = "snowfall", ["spray"] = "roundshot-in-water", ["sparks"] = "embers",
        ["rocket"] = "congreve-rockets", ["flare"] = "star-shell", ["barrage"] = "artillery-barrage", ["tracer"] = "machine-gun-tracers",
        ["column"] = "shell-splashes", ["broadside"] = "main-battery-salvo", ["screen"] = "chemical-smoke-screen", ["oil"] = "ship-on-fire",
        ["wake"] = "torpedo-track",
    };

    readonly Dictionary<string, PieceDef> _presets;

    BundleEffects(Dictionary<string, PieceDef> presets) => _presets = presets;

    public static BundleEffects Load(string packagesRoot)
    {
        var path = Path.Combine(packagesRoot, EffectKinds.StandardPack, "pack.json");
        var presets = File.Exists(path)
            ? Json.Load<PackManifest>(path).Pieces.Where(p => p.Effect != null).ToDictionary(p => p.Id)
            : new Dictionary<string, PieceDef>();
        return new BundleEffects(presets);
    }

    public bool Installed => _presets.Count > 0;

    public static bool IsEffect(ModuleObj o) => Match(o) != null;

    public (PieceDef Def, double Scale, double? Intensity)? For(ModuleObj o)
    {
        if (Match(o) is not { } match) return null;
        if (!_presets.TryGetValue(EffectKinds.StandardPack + "." + match.Preset, out var def)) return null;
        double across = Math.Sqrt(def.Size.W * def.Size.H);
        double moduleScale = (Math.Abs(o.ScaleX) + Math.Abs(o.ScaleZ)) / 2;
        return across <= 0 ? null : (def, Math.Round(match.Reach * moduleScale / across, (int)Digits), match.Intensity);
    }

    static Known? Match(ModuleObj o)
    {
        if (o.BundleUrl is not { } url) return null;
        if (Regex.Match(url, "[0-9A-Fa-f]{40}") is { Success: true } sha && Bundles.TryGetValue(sha.Value, out var known) && known.Loop == o.LoopingEffect)
            return known;
        var name = o.Nickname.Length > 0 ? o.Nickname : FileWords(url);
        return EffectKinds.KindOf(name) is { } kind && PresetOfKind.TryGetValue(kind, out var preset) ? new Known(preset, ReachByName) : null;
    }

    static string FileWords(string url)
    {
        var file = Uri.UnescapeDataString(url.Split('?')[0].TrimEnd('/'));
        file = file[(file.LastIndexOf('/') + 1)..];
        return Regex.IsMatch(file, "^[0-9A-Fa-f]{40}$") ? "" : Path.GetFileNameWithoutExtension(file);
    }
}
