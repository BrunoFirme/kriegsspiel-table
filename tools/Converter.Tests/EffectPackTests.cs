using System.Text;
using System.Text.Json.Nodes;
using KTable.Client.Effects;
using KTable.Core;
using KTable.Core.Model;

namespace KTable.Converter.Tests;

public sealed class EffectPackTests : ConverterHarness
{
    static string Address(char mark) => $"https://example.org/ugc/1/{new string(mark, 40)}/";

    static JsonObject Bundle(string nick, char mark) =>
        Obj("Custom_Assetbundle", nick, 1, new JsonObject { ["CustomAssetbundle"] = new JsonObject { ["AssetbundleURL"] = Address(mark) } });

    static void OnThisPc(Config cfg, char mark)
    {
        var bundles = Path.Combine(cfg.ModsPath, "Assetbundles");
        Directory.CreateDirectory(bundles);
        File.WriteAllBytes(Path.Combine(bundles, AssetStore.Key(Address(mark)) + ".unity3d"), Encoding.ASCII.GetBytes("UnityFS holds nothing this PC can read"));
    }

    [Fact]
    public void An_effects_module_brings_only_the_effects_firmes_effects_can_play_and_leaves_the_rest_out_by_name_in_its_report()
    {
        var cfg = TempConfig();
        Json.Save(Path.Combine(Packages, EffectKinds.StandardPack, "pack.json"), new PackManifest
        {
            Id = EffectKinds.StandardPack, Name = "Firme's Effects",
            Pieces = { new PieceDef { Id = EffectKinds.StandardPack + ".powder-smoke", Name = "Powder smoke", Size = new Size2(2, 2), Effect = new EffectDef { Kind = "smoke" }, Tags = new() { "effect" } } },
        });
        foreach (char mark in "ABC") OnThisPc(cfg, mark);
        var module = Module("battle effects", Bundle("Smoke column", 'A'), Bundle("", 'B'), Bundle("Oza", 'C'));
        var main = typeof(Config).Assembly.EntryPoint!;

        var code = (int)main.Invoke(null, new object[] { new[] { "import", module, "--config", Path.Combine(_root, "converter.json"), "--out", Packages } })!;

        Assert.Equal(0, code);
        var made = Directory.EnumerateDirectories(Packages).Select(Path.GetFileName).Where(d => d!.Contains("effects") && d != EffectKinds.StandardPack).ToList();
        var pack = Json.Load<PackManifest>(Path.Combine(Packages, Assert.Single(made)!, "pack.json"));
        var effect = Assert.Single(pack.Pieces);
        Assert.Equal(("Smoke column", "smoke"), (effect.Name, effect.Effect?.Kind));
        var table = Json.Load<Scenario>(Path.Combine(Packages, "scenarios", "battle-effects", "scenario.json"));
        Assert.Equal(EffectKinds.StandardPack + ".powder-smoke", Assert.Single(table.UmpireBoard).Def);
        Assert.Contains("2× Custom_Assetbundle (a 3D model or an effect with no counterpart among Firme's effects)", File.ReadAllText(Path.Combine(Packages, "scenarios", "battle-effects", "import-report.md")));
    }
}
