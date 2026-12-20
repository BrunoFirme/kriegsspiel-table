using System.Text;
using KTable.Client.Prefs;

namespace KTable.Client.Docs;

public static class KeysPage
{
    public const string File = "keys.md";

    public static string Markdown(Keymap keys)
    {
        string K(string action) => keys.Label(action);
        var sb = new StringBuilder();
        sb.Append("# Keys and mouse\n\n");
        sb.Append("Your bindings; **Settings → Keys** at the table changes them. The same keys mean the same everywhere: ")
            .Append($"**{K("turnLeft")} {K("turnRight")}** turn (Shift by 1°), **{K("smaller")} {K("larger")}** size, ")
            .Append($"**{K("statePrev")} {K("stateNext")}** step one less or one more, and the **wheel** zooms, except over selected pieces, where it turns them. ")
            .Append("**Ctrl+wheel** sizes what a tool holds: the brush, a decal, the POV reach.\n\n");

        sb.Append("## At the table\n\n");
        Table(sb, "Pieces", new[]
        {
            ("Left-drag", "pick up; drops with physics when let go"),
            ("Right-click", "everything that can be done to a piece; on the empty table, paste and the tools"),
            ($"{K("turnLeft")}  {K("turnRight")}", "turn 15° (Ctrl 5°, Shift 1°) the piece under the pointer; on a selected piece or on nothing, the selection"),
            ($"{K("larger")}  {K("smaller")}", "larger, smaller"),
            (K("flip") + ", middle-click", "turn over the piece under the pointer; on a selected piece or on nothing, the selection"),
            (K("delete"), "delete; a locked piece only from its right-click menu"),
            ("Ctrl+1 … 9", "while carrying or with several picked: form that many rows"),
            (K("ready"), "release or recall a holder's ready piece"),
            ($"{K("cut")}  {K("copy")}  {K("paste")}", "cut the selection; copy the piece under the pointer, or on a selected piece or on nothing the selection; paste at the pointer"),
            (K("selectAll"), "select all"),
            ($"{K("statePrev")}  {K("stateNext")}", "previous and next state"),
            ("1 … 9  0", "set the state of the piece under the pointer; a die, its side"),
            ("Wheel", "over a selected piece, turn 10° (Ctrl 2°, Shift ½°; with Alt, zoom); elsewhere, zoom. Settings → Table lets it turn any piece under the pointer"),
            ("Shift / Ctrl+click", "add to the selection or take out"),
            ("Drag the table", "box-select, leaving locked pieces out"),
            (K("roll"), "roll the dice under the pointer or selected"),
            ("Esc", "put down what is in hand; again, the menu"),
        });
        Table(sb, "View", new[]
        {
            ("Right-drag", "orbit"),
            ("Middle-drag, Space+drag, WASD", "pan"),
            ("Wheel", "zoom; the zoom at the foot of the sidebar takes a typed width"),
            (K("map2d"), "flat map or 3D table"),
            (K("frame"), "frame the whole map"),
            (K("north"), "turn the view north-up, as a click on the compass does"),
            ($"{K("storeyDown")}, {K("storeyUp")}", "umpire: the storey shown in buildings with their walls cut"),
            ("Ctrl+1 … 9", "keep this view, unless carrying or with several picked"),
            ("Shift+1 … 9", "go back to a kept view"),
            (K("labelPlates"), "plates behind labels beside pieces"),
            (K("fullscreen"), "window or full screen"),
        });
        Table(sb, "Tools", new[]
        {
            (K("ruler"), "ruler; Shift keeps its line to the eight compass points"),
            (K("gizmo"), "turn / resize ring, and its window for exact numbers"),
            (K("formations"), "form the selected pieces up; the panel shows each formation's key"),
            ($"{K("smaller")}  {K("larger")}  {K("statePrev")}  {K("stateNext")}", "in the formations tool: interval (with Shift, distance), ranks or abreast"),
            (K("measureHold"), "held: the ruler, until it is let go, from the select, turn / resize, formations and drawing tools; held while a line is being drawn: its length"),
            ("Shift while drawing", "a line by 15°, an ellipse a circle, a rectangle a square"),
            ("Alt while drawing", "an ellipse or a rectangle grows from its centre"),
            (K("capture"), "capture a region to the clipboard"),
            (K("captureAgain"), "capture the same region again"),
            (K("sighting"), $"POV capture from the selected pieces; Ctrl+wheel or {K("smaller")} {K("larger")} set its reach"),
            ($"{K("turnLeft")}  {K("turnRight")}  {K("smaller")}  {K("larger")}", "with a decal picked: turn it (Shift by 1°), size it; Ctrl+wheel sizes it too"),
            ($"{K("smaller")}  {K("larger")}", "in the Terrain window: brush size; Ctrl+wheel too"),
            ("Drag  Shift+click", "Build: lay a road, wall, block or outline along the drag, or Shift+click its corners and click the last; Backspace takes one back, Esc drops it"),
            ("Click  Alt+click", "pick a free map sheet, a locked one"),
            ("Click  double-click a name", "pick it, write in it; Enter writes in a picked name, Delete rubs it out"),
            ("Turn / resize arrows", "drag to move along X or Y alone; the upright one lifts a piece into flight"),
            ("Turn / resize squares", "the one on the ring resizes; one on a piece's side or top pulls that size alone"),
            ("Arrows", "nudge the picked sheet, name or pieces; Ctrl the finest step, Shift a whole unit"),
            ($"{K("undo")}  {K("redo")}", "undo, redo (umpire)"),
            (K("chat"), "write in the Chat log"),
            (K("mute"), "sound on / off"),
            (K("saves"), "the scenario's saves (host)"),
            ("F1", "help; over a tool, that tool's section"),
        });
        Table(sb, "Scripts", new[]
        {
            (K("scriptWindow"), "the scripts window"),
            (K("scriptConsole"), "the script console"),
            ("F1 in a script", "the API reference at that word"),
        });

        sb.Append("## Lists\n\n");
        Table(sb, "Scenarios, packs, saves and trash", new[]
        {
            ("Ctrl+click", "pick one more, or drop one"),
            ("Shift+click", "pick everything between"),
            ("Ctrl+A", "pick all"),
            ("Delete, Backspace", "delete what is picked"),
        });

        Studio(sb);
        return sb.ToString();
    }

    static void Studio(StringBuilder sb)
    {
        sb.Append("## Piece studio\n\n");
        Table(sb, "Anywhere", new[]
        {
            ("Ctrl+N", "new piece"),
            ("Alt+1 / 2 / 3", "the views: 3D, 2D, Try it"),
            ("Ctrl+S", "save now (it also saves a second after each change)"),
            ("Ctrl+Z  Ctrl+Y", "undo, redo: strokes, shapes and the piece's settings alike"),
            ("F", "turn the piece over"),
            ("Ctrl+Enter", "save and run the script"),
            ("PgDn  PgUp", "next, previous piece of a line: several pieces brought from the table, or lined up in Edit several"),
            ("F1", "this page"),
        });
        Table(sb, "2D", new[]
        {
            ("V B E U T G I", "move, brush, rubber, shapes, text, fill, colour picker"),
            ("C O M H", "crop, outline, measure, hand"),
            ("N", "the counters and text lines in the Piece tab"),
            ("−  =", "smaller / larger brush, or a thinner / thicker line for shapes"),
            ("Shift+click  Backspace", "set a bend or corner of a curve, area or polygon, a plain click lays the last; take its last point back"),
            ("Arrows", "nudge the picked layer or shape a pixel; Shift ten"),
            ("Delete, Backspace", "remove the picked layer or shape"),
            ("Esc", "let go of the shape in hand"),
            ("X", "swap the two colours"),
            ("Alt+click", "take a colour off the picture"),
            ("Space-drag, middle-drag", "move the view"),
            ("Wheel", "zoom; Ctrl+wheel brush size"),
            ("Ctrl+C  Ctrl+V  Ctrl+D", "copy, paste, duplicate a layer; Ctrl+D copies a picked shape"),
            ("Ctrl+0  Ctrl+1", "fit, actual pixels"),
            ("Ctrl+'  Ctrl+;  Y", "grid, snap, symmetry"),
            ("Ctrl+right-click", "copy the point in piece units, for a script"),
        });
        Table(sb, "3D", new[]
        {
            ("H V R B E G I D", "look round, move shapes, turn shapes, paint, rub out, fill, colour picker, decal"),
            ("Drag, middle-drag, wheel", "turn the model, slide it, come closer"),
            ("1  3  7  5", "look from the front, the right, the top (Shift: the other side); the flat view"),
            ("−  =", "brush or decal size; Ctrl+wheel too"),
            ("Q  E", "with a decal picture held, or with turn shapes: turn it 15° (Shift 1°)"),
            ("Home", "frame the model"),
        });
        Table(sb, "Try it", new[] { ("As at the table", "drag, right-click, middle-click turns over, [ ] change the state") });
    }

    static void Table(StringBuilder sb, string title, (string keys, string what)[] rows)
    {
        sb.Append("### ").Append(title).Append("\n\n| Keys | Does |\n|---|---|\n");
        foreach (var (keys, what) in rows)
            sb.Append("| ").Append(Cap(keys)).Append(" | ").Append(what.Replace("|", "\\|")).Append(" |\n");
        sb.Append('\n');
    }

    static string Cap(string keys) =>
        string.Join(" ", keys.Split("  ", StringSplitOptions.RemoveEmptyEntries).Select(k => "`" + k.Trim().Replace("`", "ˋ") + "`"));
}
