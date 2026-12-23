using System.Text.Json.Nodes;
using KTable.Core;
using KTable.Core.Model;

namespace KTable.Converter.Tests;

public sealed class BundleStrengthTests : ConverterHarness
{
    [Theory]
    [InlineData("75880F9A59E3C08B51A3B737B62B3D684495FE24", 2, null)]
    [InlineData("B0CFC98AC32260E7DD6B541C0EE3A0AC695E1FDC", 4, 2.0)]
    public void A_fire_of_a_module_becomes_burning_buildings_as_big_and_as_strong_as_it_showed(string bundle, double across, double? intensity)
    {
        Directory.CreateDirectory(Path.Combine(Packages, "std.effects"));
        var fire = new PieceDef { Id = "std.effects.burning-buildings", Name = "Burning buildings", Size = new Size2(2, 2), Effect = new EffectDef { Kind = "fire" }, Tags = new() { "effect" } };
        Json.Save(Path.Combine(Packages, "std.effects", "pack.json"), new PackManifest { Id = "std.effects", Name = "Effects", Pieces = new() { fire } });
        var url = new JsonObject { ["CustomAssetbundle"] = new JsonObject { ["AssetbundleURL"] = $"https://example.com/ugc/1/{bundle}/" } };
        var made = BundleEffects.Load(Packages).For(new(Obj("Custom_Assetbundle", "", 1, url)));
        Assert.Equal((fire.Id, across / 2, intensity), (made?.Def.Id, made?.Scale, made?.Intensity));
    }
}
