using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;

namespace KTable.App;

enum PrefEffect { Kept, Scale, Strip, TopLine, Sound, Display, Graphics, Lettering, Pointers, FrameRate }

sealed record Pref(string Name, string Page, string Meaning, string Allowed, Func<Settings, JsonNode?> Get, Func<Settings, JsonElement, string?> Set, PrefEffect Effect);

static class Preferences
{
    static readonly string[] EdgeSteps = { "off", "2", "4", "8" };
    static readonly string[] ShadowSteps = { "low", "medium", "high" };
    static readonly string DistanceNames = string.Join(", ", DetailDistance.Presets.Select(p => p.Name.ToLowerInvariant()));

    public static readonly IReadOnlyList<Pref> All = new[]
    {
        Number("interface_size", "Interface", "how big the interface draws, on top of the size fitted to the window and screen", Settings.UiScaleMin, Settings.UiScaleMax,
            c => c.UiScale, (c, v) => c.UiScale = v, PrefEffect.Scale),
        new Pref("interface_tint", "Interface", "the interface's tint from the next start; a colour gives its hue and strength, never its brightness",
            "\"\" for charcoal, a colour as #rrggbb, or one of: " + string.Join(", ", InterfaceTint.Presets.Skip(1).Select(p => p.Name.ToLowerInvariant())), c => c.Tint, SetTint, PrefEffect.Kept),
        Number("sidebar_buttons", "Interface", "sidebar button size in pixels", Settings.StripSizeMin, Settings.StripSizeMax, c => c.StripSize, (c, v) => c.StripSize = MathF.Round(v), PrefEffect.Strip),
        Flag("top_line", "Interface", "the top bar says what just happened (off: only the log does)", c => c.TopLine, (c, on) => c.TopLine = on, PrefEffect.TopLine),
        Number("top_line_length", "Interface", "share of the top bar that line may take", Settings.TopLineWidthMin, 1, c => c.TopLineWidth, (c, v) => c.TopLineWidth = v, PrefEffect.TopLine),
        Flag("text_on_pieces", "Table", "the counters and text placed on pieces (off: names on hover only)", c => c.FaceText, (c, on) => c.FaceText = on, PrefEffect.Lettering),
        Number("name_size", "Table", "how big names print on pieces", Settings.FaceTextScaleMin, Settings.FaceTextScaleMax, c => c.FaceTextScale, (c, v) => c.FaceTextScale = v, PrefEffect.Lettering),
        Number("lift", "Table", "how high a piece rises off the table while it is held, in table units; 0 slides it on the table", Settings.LiftLeast, Settings.LiftMost, c => c.LiftHeight, (c, v) => c.LiftHeight = v, PrefEffect.Kept),
        Flag("wheel_turns_hovered", "Table", "the wheel turns the piece under the pointer with no need to select it (off: it turns selected pieces and zooms over the rest)",
            c => c.WheelTurnsHovered, (c, on) => c.WheelTurnsHovered = on, PrefEffect.Kept),
        Flag("hover_lights_carrier", "Table", "pointing at a piece attached to another lights the piece it rides on too", c => c.HoverLightsCarrier, (c, on) => c.HoverLightsCarrier = on, PrefEffect.Kept),
        Flag("system_file_browser", "Interface", "files are picked in the system's own window: its shortcuts and search, no picture previews or web links",
            c => c.SystemFileDialog, (c, on) => c.SystemFileDialog = on, PrefEffect.Kept),
        Choice("map_picture_memory", "Graphics", "megabytes of graphics memory the map's pictures may take (0: fitted to this PC's card)",
            Settings.MapPictureMemoryChoices.Select(mb => mb.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
            c => Math.Max(0, Array.IndexOf(Settings.MapPictureMemoryChoices, c.MapPictureMemory)), (c, i) => c.MapPictureMemory = Settings.MapPictureMemoryChoices[i], PrefEffect.Graphics),
        Choice("ground_detail", "Graphics", "megabytes of graphics memory for the painted ground's close detail; more keeps the ground sharp farther from the view",
            Settings.GroundSlotChoices.Select(n => Settings.GroundMegabytes(n).ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
            c => Math.Max(0, Array.IndexOf(Settings.GroundSlotChoices, c.GroundSlots)), (c, i) => c.GroundSlots = Settings.GroundSlotChoices[i], PrefEffect.Graphics),
        Choice("smooth_edges", "Graphics", "multisampling samples on the 3D table", EdgeSteps, c => c.Antialias, (c, i) => c.Antialias = i, PrefEffect.Graphics),
        Flag("smooth_fine_lines", "Graphics", "also smooth cut-out pictures and thin lines (small lettering softens a little)", c => c.SmoothFineEdges, (c, on) => c.SmoothFineEdges = on, PrefEffect.Graphics),
        Choice("far_detail", "Graphics", "how sharp a map's fine lines stay in the distance", new[] { "soft", "crisp", "crisper" }, c => c.FarDetail, (c, i) => c.FarDetail = i, PrefEffect.Graphics),
        Choice("render_scale", "Display", "the table is drawn at this many times the screen's pixels: over 1 is cleaner and costs frame rate in proportion, under 1 is softer and lighter on a weak graphics card",
            Graphics.RenderScales.Select(n => n.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
            c => Graphics.RenderScaleStep(c.RenderScale), (c, i) => c.RenderScale = Graphics.RenderScales[i], PrefEffect.Graphics),
        Choice("shadows", "Graphics", "shadow detail where the scenario's light casts shadows; high also keeps them zoomed far out", ShadowSteps, c => c.ShadowDetail, (c, i) => c.ShadowDetail = i, PrefEffect.Graphics),
        Flag("contact_shading", "Graphics", "soft shade where pieces meet the table", c => c.ContactShade, (c, on) => c.ContactShade = on, PrefEffect.Graphics),
        Flag("eye_haze", "Graphics", "while walking, the distance fades into the sky and shade takes the sky's light", c => c.EyeHaze, (c, on) => c.EyeHaze = on, PrefEffect.Graphics),
        Flag("eye_sun", "Graphics", "while walking, the map's painted hill shading gives way to the sun", c => c.EyeSun, (c, on) => c.EyeSun = on, PrefEffect.Graphics),
        Flag("eye_relief", "Graphics", "while walking, the near paint's grain, stones and joints catch the sun", c => c.EyeRelief, (c, on) => c.EyeRelief = on, PrefEffect.Graphics),
        Flag("eye_footing", "Graphics", "while walking on a raised map, a soft shade at the foot of buildings, walls, trees and props", c => c.EyeFooting, (c, on) => c.EyeFooting = on, PrefEffect.Graphics),
        Flag("eye_grass", "Graphics", "while walking, grass, reeds and crops stand on the painted ground nearby", c => c.EyeGrass, (c, on) => c.EyeGrass = on, PrefEffect.Graphics),
        Flag("eye_filmic", "Graphics", "while walking, light rolls off in the highlights like film instead of clipping", c => c.EyeFilmic, (c, on) => c.EyeFilmic = on, PrefEffect.Graphics),
        Number("field_of_view", "Graphics", "how wide, in degrees across, the view is while walking", Settings.EyeFovLeast, Settings.EyeFovMost, c => c.EyeFovDeg, (c, v) => c.EyeFovDeg = v, PrefEffect.Kept),
        Flag("eye_clouds", "Graphics", "while walking, cloud shadows drift over the land", c => c.EyeClouds, (c, on) => c.EyeClouds = on, PrefEffect.Graphics),
        Number("grass_reach", "Graphics", "how far from the eye, in metres, grass stands while walking", Settings.EyeGrassReachLeast, Settings.EyeGrassReachMost, c => c.EyeGrassReachM, (c, v) => c.EyeGrassReachM = v, PrefEffect.Kept),
        Number("lamp_reach", "Graphics", FormattableString.Invariant($"how far from the view, in metres, lamps at night light the table ({Settings.LampReachOff}: no limit)"), Settings.LampReachLeast, Settings.LampReachOff,
            c => c.LampReachM, (c, v) => c.LampReachM = v, PrefEffect.Kept),
        Number("raised_reach", "Graphics", FormattableString.Invariant($"how far from the view, in metres, this PC raises buildings and trees when the host raises the map; never farther than the host's reach ({Settings.RaisedReachOff}: as the host)"), Settings.RaisedReachLeast,
            Settings.RaisedReachOff, c => c.RaisedReachM, (c, v) => c.RaisedReachM = v, PrefEffect.Kept),
        Number("building_detail", "Graphics", "how far from the view, in metres, buildings and trees keep their full detail before they turn plain", Settings.RaisedDetailLeast,
            Settings.RaisedDetailMost, c => c.RaisedDetailM, (c, v) => c.RaisedDetailM = v, PrefEffect.Kept),
        Choice("window", "Display", "windowed; borderless fills the screen as a window, quick to switch away from; fullscreen takes the screen over", new[] { "windowed", "borderless", "fullscreen" },
            c => Math.Clamp(c.WindowMode, Settings.Windowed, Settings.Fullscreen), (c, i) => c.WindowMode = i, PrefEffect.Display),
        Flag("vsync", "Display", "keep frames in step with the screen", c => c.VSync, (c, on) => c.VSync = on, PrefEffect.Display),
        Choice("frame_limit", "Display", "frames a second at most (0: none)", Graphics.FrameLimits.Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
            c => Math.Max(0, Array.IndexOf(Graphics.FrameLimits, c.FrameLimit)), (c, i) => c.FrameLimit = Graphics.FrameLimits[i], PrefEffect.Display),
        Flag("rest_when_idle", "Display", FormattableString.Invariant($"at most {Settings.RestingFrames} frames a second while the window is behind others or untouched for two minutes"),
            c => c.RestWhenIdle, (c, on) => c.RestWhenIdle = on, PrefEffect.Display),
        Flag("frame_rate", "Display", "the top bar shows frames a second and the time each frame takes", c => c.ShowFrameRate, (c, on) => c.ShowFrameRate = on, PrefEffect.FrameRate),
        Choice("draw_through", "Display", "the graphics API on Windows, from the next start", Settings.Renderers,
            c => Math.Max(0, Array.IndexOf(Settings.Renderers, c.Renderer)), (c, i) => c.Renderer = Settings.Renderers[i], PrefEffect.Display),
        Number("lettering_reach", "Graphics", FormattableString.Invariant($"how far pieces keep names, counters and buttons, in their own sizes ({Settings.ReachOff}: no limit)"), Settings.ReachMin, Settings.ReachOff,
            c => c.LetteringReach, (c, v) => c.LetteringReach = v, PrefEffect.Lettering),
        Number("piece_detail", "Graphics",
            FormattableString.Invariant($"how far pieces keep their full shape, in times the usual distance: a 3D model before it is drawn lighter, a flat piece before it is a flat print ({Settings.PieceDetailOff}: no limit)"),
            Settings.PieceDetailLeast, Settings.PieceDetailOff, c => c.PieceDetail, (c, v) => c.PieceDetail = v, PrefEffect.Graphics),
        new Pref("detail_distance", "Graphics", "sets piece_detail, lettering_reach, raised_reach, building_detail and lamp_reach together", DistanceNames + "; reads custom when they match none",
            c => DetailDistance.PresetOf(c) is var i and >= 0 ? DetailDistance.Presets[i].Name.ToLowerInvariant() : "custom", SetDistance, PrefEffect.Graphics),
        Number("volume", "Sound", "table sound volume", 0, 1, c => c.SoundVolume, (c, v) => c.SoundVolume = v, PrefEffect.Sound),
        Flag("silent", "Sound", "no table sounds", c => c.SoundMuted, (c, on) => c.SoundMuted = on, PrefEffect.Sound),
        Flag("sound_in_background", "Sound", "heard while the window is behind others", c => c.SoundInBackground, (c, on) => c.SoundInBackground = on, PrefEffect.Sound),
        new Pref("new_backdrop", "Table", "the backdrop a new blank scenario starts with; a sky also sets its light", "\"\" for the app's own, a colour as #rrggbb, or one of: " + string.Join(", ", KTable.Client.Backdrops.All.Select(b => b.Id)),
            c => c.NewBackdrop, SetBackdrop, PrefEffect.Kept),
        Number("new_table_surface", "Table", "the table surface a new blank scenario starts with: 0 squared paper, 0.5 grey, 1 black, 1.05 see-through", 0, (float)KTable.Core.Model.Lighting.SeeThrough,
            c => (float)c.NewTableShade, (c, v) => c.NewTableShade = Math.Round(v, 2), PrefEffect.Kept),
        Flag("share_pointer", "Table", "the other umpires see this pointer", c => c.ShareCursor, (c, on) => c.ShareCursor = on, PrefEffect.Pointers),
        Flag("show_pointers", "Table", "show the other umpires' pointers", c => c.ShowCursors, (c, on) => c.ShowCursors = on, PrefEffect.Pointers),
        Flag("capture_to_clipboard", "Captures", "captures are copied to the clipboard", c => c.CaptureToClipboard, (c, on) => c.CaptureToClipboard = on, PrefEffect.Kept),
        Flag("capture_to_folder", "Captures", "captures are saved to the capture folder", c => c.CaptureToFolder, (c, on) => c.CaptureToFolder = on, PrefEffect.Kept),
        new Pref("capture_folder", "Captures", "the folder captures are saved to", "a folder that exists", c => c.CaptureFolder, SetFolder, PrefEffect.Kept),
        Number("capture_resolution", "Captures", "screen captures render at this many times the screen's resolution (the Capture window's Size)", 1, Settings.CaptureScaleMost, c => c.CaptureScale, (c, v) => c.CaptureScale = (int)MathF.Round(v), PrefEffect.Kept),
        Number("pov_size", "Captures", "POV pictures are this many times 620 pixels across (the POV capture window's Quality)", 1, Settings.CaptureScaleMost, c => c.PovScale, (c, v) => c.SightingScale = (int)MathF.Round(v), PrefEffect.Kept),
        Number("hosting_port", "Network", "the UDP port people connect to when this PC hosts; Invite shows it with the address", AppSettings.LeastPort, AppSettings.MostPort,
            c => c.Port, (c, v) => c.Port = (int)MathF.Round(v), PrefEffect.Kept),
        Flag("check_updates", "Network", "look for a new version at start", c => c.CheckUpdates, (c, on) => c.CheckUpdates = on, PrefEffect.Kept),
    };

    public static Pref? Find(string name) => All.FirstOrDefault(p => p.Name == name);

    public static void Apply(IEnumerable<PrefEffect> effects, Settings cfg, Window root, Hud? hud, Table? table = null)
    {
        if (hud != null && !GodotObject.IsInstanceValid(hud)) hud = null;
        table = hud?.T ?? table;
        if (table != null && !GodotObject.IsInstanceValid(table)) table = null;
        foreach (var e in effects.Distinct())
        {
            switch (e)
            {
                case PrefEffect.Scale:
                    Ui.ApplyScale(root, cfg);
                    break;
                case PrefEffect.Sound:
                    Sfx.Current?.Apply();
                    break;
                case PrefEffect.Display:
                    Graphics.ApplyDisplay(cfg);
                    break;
                case PrefEffect.Graphics:
                    table?.ApplyGraphics();
                    break;
                case PrefEffect.Lettering:
                    table?.ApplyLettering();
                    break;
            }
            if (hud == null) continue;
            switch (e)
            {
                case PrefEffect.Scale:
                    Callable.From(((IHudShell)hud).Relayout).CallDeferred();
                    break;
                case PrefEffect.Strip:
                    hud.Strip.Rebuild();
                    Callable.From(((IHudShell)hud).Relayout).CallDeferred();
                    break;
                case PrefEffect.TopLine:
                    hud.Top.SyncTopLine();
                    break;
                case PrefEffect.FrameRate:
                    hud.Top.SyncFrameRate();
                    break;
                case PrefEffect.Pointers:
                    hud.T.ShowCursors = cfg.ShowCursors;
                    hud.Top.UpdatePointerInfo();
                    break;
            }
        }
    }

    static Pref Flag(string name, string page, string meaning, Func<Settings, bool> get, Action<Settings, bool> set, PrefEffect effect) =>
        new(name, page, meaning, "true or false", c => get(c),
            (c, v) => v.ValueKind is JsonValueKind.True or JsonValueKind.False ? Done(() => set(c, v.GetBoolean())) : $"{name} takes true or false", effect);

    static Pref Number(string name, string page, string meaning, float min, float max, Func<Settings, float> get, Action<Settings, float> set, PrefEffect effect)
    {
        var range = FormattableString.Invariant($"{min:0.##} to {max:0.##}");
        return new(name, page, meaning, range, c => Math.Round(get(c), 3),
            (c, v) => v.ValueKind == JsonValueKind.Number && v.GetDouble() is var d && double.IsFinite(d) && d >= min && d <= max
                ? Done(() => set(c, (float)d)) : $"{name} takes a number from {range}", effect);
    }

    static Pref Choice(string name, string page, string meaning, string[] steps, Func<Settings, int> get, Action<Settings, int> set, PrefEffect effect) =>
        new(name, page, meaning, string.Join(", ", steps), c => steps[Math.Clamp(get(c), 0, steps.Length - 1)],
            (c, v) => Array.IndexOf(steps, StepOf(v)) is var i and >= 0 ? Done(() => set(c, i)) : $"{name} takes one of: {string.Join(", ", steps)}", effect);

    static string? StepOf(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString()?.Trim().ToLowerInvariant(),
        JsonValueKind.Number => v.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => null,
    };

    static string? SetDistance(Settings c, JsonElement v)
    {
        int i = Array.FindIndex(DetailDistance.Presets, p => p.Name.Equals(StepOf(v), StringComparison.OrdinalIgnoreCase));
        return i < 0 ? $"detail_distance takes one of: {DistanceNames}" : Done(() => DetailDistance.Presets[i].Set.Into(c));
    }

    static string? SetTint(Settings c, JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.String || v.GetString() is not { } t) return "interface_tint takes \"\", a colour as #rrggbb, or a tint's name";
        var named = InterfaceTint.Presets.FirstOrDefault(p => p.Name.Equals(t, StringComparison.OrdinalIgnoreCase)).Tint;
        if (named == null && !InterfaceTint.IsTint(t)) return $"no tint {t}: read_settings lists them";
        c.Tint = InterfaceTint.Kept(named ?? t);
        return null;
    }

    static string? SetBackdrop(Settings c, JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.String || v.GetString() is not { } b) return "new_backdrop takes a backdrop's id, a colour as #rrggbb, or \"\"";
        if (b.Length > 0 && !KTable.Client.Backdrops.IsColour(b) && KTable.Client.Backdrops.Find(b) == null) return $"no backdrop {b}: read_settings lists them";
        c.NewBackdrop = b;
        return null;
    }

    static string? SetFolder(Settings c, JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.String || v.GetString() is not { Length: > 0 } path) return "capture_folder takes a folder's full path";
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path)) return $"no folder {path} on this PC";
        c.CaptureFolder = path;
        return null;
    }

    static string? Done(Action set) { set(); return null; }
}
