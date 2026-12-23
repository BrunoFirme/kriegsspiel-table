using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using KTable.Client;
using KTable.Core.Model;
using KTable.Core.Protocol;
using Json = KTable.Core.Json;

namespace KTable.App;

static class GroundColourTests
{
    const int SettleFrames = 40;
    const float ViewAcross = 4, Close = 0.03f;
    const int Block = 16, Band = 150, Inking = 15, Floor = 25;
    const double Half = 0.5, SurveyScale = 0.02, LeastInk = 0.1, OneLine = 1.3;
    const byte Field = 2;

    static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) < Close && Math.Abs(a.G - b.G) < Close && Math.Abs(a.B - b.B) < Close;

    static async Task<Color> PaperSeen(TestRunner r, HudTests.Rig h, Lighting light)
    {
        h.S.Do(new SetLighting { Lighting = light });
        await r.Frames(SettleFrames);
        var shot = r.GetViewport().GetTexture().GetImage();
        return shot.GetPixel(shot.GetWidth() / 2, shot.GetHeight() / 2);
    }

    [NodeTest]
    static async Task Every_map_style_has_its_lettering_and_its_built_hand(TestRunner r)
    {
        Check.Equal(MapStyles.ShaderOrder.Count, MapLettering.Styles, "names on the map have an ink and a paper for every style");
        Check.Equal(MapStyles.ShaderOrder.Count, ContourLines.Styles, "contour numbers have an ink and a face for every style");
        Check.Equal(MapStyles.ShaderOrder.Count * GroundKinds.All.Count, ReliefSurface.Palette().Length, "the shader's palette holds every style's kinds");
        Check.That(BuiltHand.Of(MapStyles.Index(MapStyles.Staff)) != BuiltHand.Of(MapStyles.Index(MapStyles.Survey)), "the staff sheet has a built hand of its own");
        Check.That(BuiltHand.Of(MapStyles.Index(MapStyles.Medieval)) != BuiltHand.Of(MapStyles.Index(MapStyles.Survey)), "the medieval map has a built hand of its own");
        await r.Frame();
    }

    [ScreenTest]
    static async Task Bare_ground_shows_its_paper_s_own_colour_whatever_the_colour_of_the_light(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0, sheets: 1);
        var id = h.S.View.Sheets[0].Id;
        var flat = ReliefGrid.Flat(20, 20);
        var (sha, _) = ReliefImport.Save(flat, h.S.Store.Root);
        h.S.Relief.Remember(sha, flat);
        h.S.Do(new SetSheetRelief { Id = id, Relief = sha, Height = 1 });
        h.Hud.Visible = false;
        if (!h.Table.Rig.TopDown) h.Table.Rig.ToggleTopDown();
        h.Table.Rig.Frame(Coords.ToWorld(h.S.View.Sheets[0].Pos), ViewAcross);
        var paper = Color.FromHtml(GroundKinds.Color(Field, MapStyles.Modern));
        var modern = Json.Clone(h.S.View.Lighting);
        modern.MapStyle = MapStyles.Modern;
        var ceiling = await PaperSeen(r, h, modern);
        Check.That(Near(ceiling, paper), $"under the ceiling light the paper is {paper.ToHtml(false)}, seen {ceiling.ToHtml(false)}");
        var lamp = Json.Clone(LightPresets.Named("Warm lamp")!);
        lamp.MapStyle = MapStyles.Modern;
        var warm = await PaperSeen(r, h, lamp);
        Check.That(Near(warm, paper), $"a warm lamp leaves the paper's hue alone, seen {warm.ToHtml(false)}");
        var night = Json.Clone(LightPresets.Named(LightPresets.MoonlitNight)!);
        night.MapStyle = MapStyles.Modern;
        var dim = await PaperSeen(r, h, night);
        Check.That(dim.R < paper.R * 0.85f, $"a moonlit night dims the paper, seen {dim.ToHtml(false)}");
        Check.That(Math.Abs(dim.R / dim.B - paper.R / paper.B) < 0.06f, $"and still leaves its hue alone, seen {dim.ToHtml(false)}");
    }

    const int Patch = 40;

    static async Task<float> WoodSeen(TestRunner r, HudTests.Rig h, string id, int forest)
    {
        var wood = ReliefGrid.Flat(20, 20);
        Array.Fill(wood.Kind, GroundKinds.Wood);
        Array.Fill(wood.Detail, GroundKinds.WithForest(GroundKinds.Levels(80, 0), forest));
        var (sha, _) = ReliefImport.Save(wood, h.S.Store.Root);
        h.S.Relief.Remember(sha, wood);
        h.S.Do(new SetSheetRelief { Id = id, Relief = sha, Height = 1 });
        await r.Frames(SettleFrames);
        var shot = r.GetViewport().GetTexture().GetImage();
        float sum = 0;
        for (int y = 0; y < Patch; y++)
            for (int x = 0; x < Patch; x++) sum += shot.GetPixel(shot.GetWidth() / 2 - Patch / 2 + x, shot.GetHeight() / 2 - Patch / 2 + y).Luminance;
        return sum / (Patch * Patch);
    }

    static async Task<HudTests.Rig> TopDown(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0, sheets: 1);
        h.Hud.Visible = false;
        if (!h.Table.Rig.TopDown) h.Table.Rig.ToggleTopDown();
        h.Table.Rig.Frame(Coords.ToWorld(h.S.View.Sheets[0].Pos), ViewAcross);
        return h;
    }

    static async Task<Image> Banded(TestRunner r, HudTests.Rig h, string style, Func<double, byte> kind)
    {
        var g = ReliefGrid.Flat(10, 10);
        for (int i = 0; i < g.Kind.Length; i++) g.Kind[i] = kind((i % g.Cols) / (g.Cols - 1.0));
        var (sha, _) = ReliefImport.Save(g, h.S.Store.Root);
        h.S.Relief.Remember(sha, g);
        h.S.Do(new SetSheetRelief { Id = h.S.View.Sheets[0].Id, Relief = sha, Height = 1 });
        var light = Json.Clone(h.S.View.Lighting);
        light.MapStyle = style;
        h.S.Do(new SetLighting { Lighting = light });
        await r.Frames(SettleFrames);
        return r.GetViewport().GetTexture().GetImage();
    }

    static double[] Across(Image shot)
    {
        int mid = shot.GetHeight() / 2;
        return Enumerable.Range(0, shot.GetWidth()).Select(x => Enumerable.Range(mid - Band, 2 * Band).Average(y => (double)shot.GetPixel(x, y).Luminance)).ToArray();
    }

    static double Inked(double[] seen, int edge)
    {
        double Below(int from, int baseFrom)
        {
            double floor = seen.Skip(baseFrom).Take(Floor).Average();
            return seen.Skip(from).Take(Inking).Sum(v => Math.Max(0, floor - v));
        }
        return Below(edge - Inking, edge - Inking - Floor - 5) + Below(edge, edge + Inking + 5);
    }

    static double[] Blocks(Image shot)
    {
        int across = shot.GetWidth() / Block, down = shot.GetHeight() / Block;
        double Mean(int i) => Enumerable.Range(0, Block * Block).Average(k => shot.GetPixel(i % across * Block + k % Block, i / across * Block + k / Block).Luminance);
        var seen = Enumerable.Range(0, across * down).Select(Mean).ToArray();
        double all = seen.Average();
        return seen.Select(v => v / all - 1).ToArray();
    }

    [ScreenTest]
    static async Task A_field_against_grass_is_bounded_by_its_own_line_alone_in_the_survey_style(TestRunner r)
    {
        var h = await TopDown(r);
        h.S.Do(new SetCalibration { UnitsPerMeter = SurveyScale });
        var grass = Across(await Banded(r, h, MapStyles.Survey, u => u < Half ? GroundKinds.Grass : Field));
        var bare = Across(await Banded(r, h, MapStyles.Survey, u => u < Half ? GroundKinds.None : Field));
        int c = grass.Length / 2;
        double mid = (grass.Skip(c - 3 * Floor).Take(Floor).Average() + grass.Skip(c + 2 * Floor).Take(Floor).Average()) / 2;
        int edge = Enumerable.Range(c - 2 * Floor, 4 * Floor).First(x => grass[x] < mid);
        double against = Inked(grass, edge), alone = Inked(bare, edge);
        Check.That(alone > LeastInk && against < alone * OneLine, $"the field's edge inks {against:0.###} against grass and {alone:0.###} against bare paper");
    }

    [ScreenTest]
    static async Task Paint_on_papyrus_lets_the_weave_show_through_softly(TestRunner r)
    {
        var h = await TopDown(r);
        var bare = Blocks(await Banded(r, h, MapStyles.Ancient, _ => GroundKinds.None));
        var grass = Blocks(await Banded(r, h, MapStyles.Ancient, _ => GroundKinds.Grass));
        double through = bare.Zip(grass).Sum(z => z.First * z.Second) / bare.Sum(v => v * v);
        Check.That(through is > 0.15 and < 0.7, $"{through:0.##} of the papyrus weave shows through painted grass");
    }

    const int RiverCells = 30, RiverWide = 3, RiverSeenCells = 12;
    const float WaterLight = 0.55f, WoodDark = 0.35f, Leafy = 0.06f, Alike = 0.06f;
    const int LeastLooked = 10000, MostStray = 5;

    static async Task<Image> RiverSeen(TestRunner r, HudTests.Rig h, byte wood, byte water)
    {
        var grid = new ReliefGrid(RiverCells, RiverCells);
        for (int i = 0; i < grid.Kind.Length; i++)
            (grid.Kind[i], grid.Detail[i]) = Math.Abs(i % grid.Cols - i / grid.Cols / 2 - RiverCells / 4) < RiverWide ? (GroundKinds.Water, water) : (GroundKinds.Wood, wood);
        var (sha, _) = ReliefImport.Save(grid, h.S.Store.Root);
        h.S.Relief.Remember(sha, grid);
        h.S.Do(new SetSheetRelief { Id = h.S.View.Sheets[0].Id, Relief = sha, Height = 1 });
        var light = Json.Clone(h.S.View.Lighting);
        (light.MapStyle, light.Raised) = (MapStyles.Survey, false);
        h.S.Do(new SetLighting { Lighting = light });
        await r.Frames(SettleFrames);
        return r.GetViewport().GetTexture().GetImage();
    }

    static (int Of, int Changed) Compared(Image one, Image other, Func<Color, bool> looked)
    {
        int of = 0, changed = 0;
        for (int y = 0; y < one.GetHeight(); y += 2)
            for (int x = 0; x < one.GetWidth(); x += 2)
            {
                var (a, b) = (one.GetPixel(x, y), other.GetPixel(x, y));
                if (!looked(a)) continue;
                of++;
                if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 3 * Alike) changed++;
            }
        return (of, changed);
    }

    [ScreenTest]
    static async Task A_river_and_the_wood_it_runs_through_each_keep_their_own_look_up_to_the_bank(TestRunner r)
    {
        const byte Dense = GroundKinds.LevelSteps, Open = 0;
        var h = await TopDown(r);
        h.S.Do(new SetCalibration { UnitsPerMeter = SurveyScale });
        h.Table.Rig.Frame(Coords.ToWorld(h.S.View.Sheets[0].Pos), (float)h.S.View.Sheets[0].Size.W * RiverSeenCells / RiverCells);
        var river = await RiverSeen(r, h, Dense, 0);
        var open = await RiverSeen(r, h, Open, 0);
        var sea = await RiverSeen(r, h, Dense, Dense);
        var water = Compared(open, river, c => c.Luminance > WaterLight && c.B > c.R);
        var wood = Compared(river, sea, c => c.Luminance < WoodDark && c.G > c.B + Leafy);
        Check.That(water.Of > LeastLooked && water.Changed <= MostStray, $"{water.Changed} of {water.Of} points of the river changed with the trees beside it");
        Check.That(wood.Of > LeastLooked && wood.Changed <= MostStray, $"{wood.Changed} of {wood.Of} points of the wood changed with the water beside it");
    }

    const float InkDark = 0.2f;
    const int InkedLeast = 1, InkedMost = 4;

    [ScreenTest]
    static async Task The_ink_along_a_painted_border_keeps_its_width_and_never_breaks(TestRunner r)
    {
        var h = await TopDown(r);
        h.S.Do(new SetCalibration { UnitsPerMeter = SurveyScale });
        var shot = await Banded(r, h, MapStyles.Survey, u => u < Half ? GroundKinds.Sand : Field);
        int left = shot.GetWidth() / 2 - Band / 2;
        var widths = Enumerable.Range(shot.GetHeight() / 4, shot.GetHeight() / 2).Select(y => Enumerable.Range(left, Band).Count(x => shot.GetPixel(x, y).Luminance < InkDark)).ToList();
        Check.That(widths.Min() >= InkedLeast && widths.Max() <= InkedMost, $"the border's ink is {widths.Min()} to {widths.Max()} points wide");
    }

    [ScreenTest]
    static async Task A_conifer_wood_is_painted_darker_than_a_broadleaf_one(TestRunner r)
    {
        var h = await HudTests.Host(r, pieces: 0, sheets: 1);
        var id = h.S.View.Sheets[0].Id;
        h.Hud.Visible = false;
        if (!h.Table.Rig.TopDown) h.Table.Rig.ToggleTopDown();
        h.Table.Rig.Frame(Coords.ToWorld(h.S.View.Sheets[0].Pos), ViewAcross);
        float broad = await WoodSeen(r, h, id, GroundKinds.Broadleaf), conifer = await WoodSeen(r, h, id, GroundKinds.Conifer);
        Check.That(broad > 0.01f && conifer < broad * 0.97f, $"conifer {conifer:0.###} against broadleaf {broad:0.###}");
    }
}
