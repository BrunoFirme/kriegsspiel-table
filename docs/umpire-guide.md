# The umpire's guide

Hosting puts the table on your PC for your co-umpires and anyone you let in to watch. Keys below are the defaults; [Keys and mouse](keys.md) shows yours.

## Before the game

### Packs

A pack is a set of pieces. **Piece studio** on the title screen makes a new pack; **Import** brings one in from
a `.ktpack` or a digital tabletop module. The standard dice are always there. The order you give packs there is the
order the table's pieces panel lists them in.

### Scenarios

A scenario is a map plus the pieces on it. **Scenarios → New blank scenario…** (the first card), then add map
sheets in the **Map** drawer (PNG, JPG, WebP, BMP, TIFF, or a GIMP `.xcf`; only TIFF and `.xcf` go past 16,384
pixels a side). **Import** on the title screen makes one from a module or takes one shared as a `.ktpack`
file. Right-click a card to rename or duplicate it, give it a picture of your own in place of its map, file, export or delete it. **Open** puts the table on your PC only: nobody joins until you invite them, so
preparing a scenario and hosting it are the same step.

**Find** (Ctrl+F) looks through every folder, and the cards are ordered by **Your order**, **Last opened**,
**Name**, **Newest** or **Oldest**. In your order, cards stay where you drag them. Drop one on a folder to file it, on the path above the cards to
take it out, or on **Trash** to delete it; **New folder** makes a folder in the one shown, folders hold folders, and
each shows the first four of what it holds. Trash keeps what you delete for thirty days, and its tile is always last.

### Saves

The table saves itself within a second. **Saves…** (Menu, Ctrl+S or a card's ⋯; host only) shows the scenario's
saves as tiles in folders, in `%LOCALAPPDATA%\KriegsspielTable\saves\<scenario>\`.

- **A save is a whole game:** the table and every turn it ended. The one on the table is marked and is written as
  you play. **New save…** starts another from the scenario's start, or from the save or turn chosen;
  **New save** on a card starts one from the scenario's start.
- **Save** keeps a copy of the table under a name. **New folder** sorts your saves.
- **Load** puts a save on the table for everyone and play goes on in it; the save that was on the table is written
  first and stays as it is. **Look** shows a save without loading it.
- **Turns** lists a save's ended turns with their pictures: **Look** at one, or **Load** it as a new save beside it.
- **Right-click** a save to rename or move it, or drag it onto a folder. The save on the table stays where it is
  until another is loaded.
- **Pick several** with Ctrl+click, Shift+click or Ctrl+A; Delete or Backspace removes them. Title-screen lists work
  the same.
- **Trash**, at the foot of the folders, keeps deleted saves thirty days, to **Restore**.
- **Co-umpires** keep a copy of the game on the table. If your PC fails, they host from
  **Scenarios → Mirrored games**, with the packs and map their PC fetched.

## Hosting and the door

1. **Open** the scenario; the button reads **Resume** once it has a game. **Continue**, at the top of the title's menu,
   resumes the newest game in play at once.
2. **Invite…** (Menu, or the connection at the top right) shows your addresses and the **Password**: type one
   there, or leave it empty for an open door. Send them to the people you want.
   - Same network: the LAN address.
   - Internet: your public address. The app asks your router to open the UDP port; if the dialog says it
     could not, forward the port yourself.
   - Big game? **Export…** each pack listed there and post it first: people who install it download almost nothing
     from you when they join.
3. People who knock appear as a card under the top bar. Pick **Lead**, **Umpire**, **Observer** or **Refuse**.
   Their PC remembers the answer next time, also when your address changes or a co-umpire hosts the mirror. On a
   new PC, **Returning as** lets someone back in as who they were: same name, role and zones.
4. Once others are in, the connection at the top right also shows each umpire in their colour and how many watch.
   Click it for the list: the host and leads change roles, put people out and answer the door from there. Your
   own dot is faded while the others can't see your pointer. Leads also see everyone let in who is **Away**;
   **Forget…** ends that person's way back in, so they knock like anyone new.

### Roles

| Role | Can |
|---|---|
| Host umpire | everything; the game runs on your PC |
| Lead umpire | everything but the saves and other leads' roles: lets people in, sets roles, draws zones |
| Umpire | change the table; once zones exist, only pieces inside their own zone, in any way |
| Observer | watch the whole board; never sees zones, pointers or dice-panel rolls; changes nothing |

A table seats 40, as many as 32 of them umpires.

## At the table

The tool strip runs down the left. Point at any tool and press **F1** for its section here.

- **Menu → Sidebar**, or a right-click on the strip, lists its buttons: untick one to take it off the strip, tick it to
  bring it back. Its key still works. Map, Pieces, Zones, Select and Chat log always stay.
- **Esc** puts down whatever is in hand; pressed again, it opens the menu.
- The top line says what just happened (a roll, a measurement), then goes quiet.
- Panels open beside their button, to the right of any panel already open there, and the Chat log in the bottom right
  corner; each stays where you drag it by the title bar. Pieces, Chat log, Decals and a holder's window resize from the corner.
- Every box that takes a number takes a sum: **12*1.5**, **(3+4)/2**, or one that starts from the value already there,
  **\*1.5**, **/2**, **+10**, **x-1.5** (x is the value now). A bare **-1.5** takes 1.5 off where nothing can be below
  zero. A single comma is a decimal point, as a full stop is; a comma after a full stop is refused. Spaces may group thousands, as 1 500 000. A sum that cannot be worked out changes nothing.
- Your pointer is an open glove over a piece you can pick up and a closed one while you carry it. Over a locked piece
  it is an arrow with a padlock; over a piece that is not yours to move it stays an arrow, and the piece's outline is faint.
- Other umpires' pointers show as gloved hands in their colour, with their names; a hand closes over what it
  carries. **Share my pointer** (the people at the top right) shows yours; Scenario properties
  can rule that **Umpires cannot hide their pointer**.

### Camera

| Do | To |
|---|---|
| Right-drag | orbit |
| Middle-drag, Space+drag, WASD | pan |
| Wheel | zoom (over a selected piece it turns it) |
| Zoom, at the foot of the sidebar | **+** and **−** step, the slider dials, closer upward; the number under it is how much of the map the screen takes in from side to side: click it and type a width |
| Home | frame the map |
| N | turn the view north-up, as a click on the compass does |
| F2 | flat map view and back |
| Ctrl+1–9 | keep this view (unless carrying or with several picked); also in the right-click menu and Menu → Views |
| Shift+1–9 | go back to a kept view; 1–9 alone only change a piece's state |

Kept views are yours, for each scenario. Forget one with Menu → Views → Forget, or a right-click on it in the right-click menu.

### Selecting and moving

- Drag a piece to carry it; it drops where you let go. Drag the empty table to box-select.
- **Ctrl+click** a piece to add it to the selection or take it out; it never carries the piece, even if the mouse moves.
- **Right-click** a piece, a free map sheet or a name for its name, its size and what can be done to it. On a piece,
  **Centre on it** glides the view onto it at the zoom you have.
- **Arrows** nudge what is picked a step to that side of the screen: 0.05 units, **Ctrl** 0.01, **Shift** a whole unit.
- **Undo** and **Redo** are at the foot of the tool strip, and on **Ctrl+Z** and **Ctrl+Y**.
- **Q / E** turn 15° (Ctrl 5°, Shift 1°) the piece under the pointer, as F turns it over, or with the pointer on a
  selected piece or on nothing, the selection; **= / −** resize (1/50 to 50 times). The wheel over a selected piece turns it
  10° (Ctrl 2°, Shift ½°); **Alt+wheel** zooms there. With **Wheel turns the piece under the pointer** on
  (Settings → Table), it turns any piece you may move without selecting it first.
- The same keys mean the same in every tool: **Q / E** turn, **= / −** size, **[ ]** step one less or one more,
  and the wheel zooms, except over selected pieces. **Ctrl+wheel** sizes what a tool holds: the brush, a decal, the
  POV reach.
- **Ctrl+1–9** form rows while carrying or with several picked, **Ctrl+A** selects all, **Ctrl+X / C / V** cut,
  copy and paste (Ctrl+C copies the piece under the pointer, like F; with the pointer on nothing, the selection), **Delete** deletes.
- **Ctrl+Z / Ctrl+Y** undo and redo your own changes. If another umpire has changed the same thing since, the undo
  is refused, says who, and stops there. The host and lead umpires also undo what scripts did by themselves since
  their own last change.
- What you copy waits on the clipboard until you copy again, so **Ctrl+V** pastes it into another scenario, or after the app
  is closed and opened. Pieces keep their counters, text, notes and scripts, and the packs they need come into that game
  with them; pieces whose pack is not on the PC are left out and the hint says which. A stack is pasted as it stood.
- **Right-click** a piece for everything else: states, counters, markers, lock, POV, Properties. Beside its name
  the card says how big the piece is. **Options** opens its ticks, tint, sizes and sliders; point at a tick for what it does.
  Point at an option and a pin shows beside it: it keeps the option on the card's first page, beside the rows of its kind; the pin
  there takes it off again.
  Pins are your own and hold at every table. **Options** → **Lock rotation** keeps a piece's facing against every turn by hand
  (the wheel, Q and E, the ring, Rotate 180°, a turn while carried), while it can still be moved.
- **Settings → Table** has **Lift**, how high a held piece rises (a flying piece rises that much over its altitude), and a tick that lights the piece an attached piece
  rides on when you point at the attached one.

### Turn and resize

**T** puts a ring round the selection: the round knob turns it, the square on the ring resizes. **Shift** snaps the turn
to 15° and the size to tenths. From the ring's middle, the arrow lettered **X** slides the selection along X and
the one lettered **Y** along Y, and nowhere else (**Shift**: whole units). The upright arrow, **Z**, lifts a piece
off the table: let go and it is **Flying** at that height (**Shift**: half units); pulled back down it stops on the
ground it stands on, never under it, and lands. Seen from straight above there is no upright arrow. With one piece picked, hold **Alt** and the arrows
turn to the piece's own sides and end in squares: pull one and only that size changes, across the piece
(**Size X**), front to back (**Size Y**) or how tall it stands (**Size Z**), up to ten times and down to a tenth of the
piece's own (**Shift**: tenths of a unit). Pieces standing on a piece made taller rise with its top. Its window takes exact numbers:
where the selection stands (**X**, **Y**, the middle of several pieces), **Z**, how high it flies (0 stands it on
the ground), its **Turn**, **Tilt X** and **Tilt Y**, how far it leans forward or back and to its side in degrees (0
stands it level, as for a piece that came in tilted from a module), its **Size**, and its **Size X**, **Size Y** and **Size Z**, each apart, to
make a piece or an effect wider, deeper or taller than its own shape (smoke over an area, a longer wall, a higher
tower). Once the map has a scale, the switch under them puts every place, height and side in table units (**u**) or in the
scenario's measure (metres, yards, paces, whichever is picked), to read and to type; the piece's size in the other one, X × Y × Z, shows beside it.
With a map sheet picked the window takes the
sheet's **X**, **Y**, **Turn**, **Size X** and **Size Y**, and with a name picked its **X**, **Y**, **Turn** and **Size**
(see Draw).
**Keep the proportions** holds a sheet's two sides together; **With its pieces** moves, turns and spreads the pieces
standing on the sheet with it, however it is moved.

### Formations

**G** opens the Formations tool. With pieces selected, pick a formation from its panel or press its key. The panel
groups them, and names what each was used for, from the phalanx to the tank platoon:

- **Lines:** **L** line, **Shift+L** stretch in a line, **X** chequer, **Shift+C** crescent, **Z** / **Shift+Z**
  echelon right / left, **Shift+X** open order.
- **Columns:** **I** column (one abreast is single file, many abreast a block), **Shift+I** staggered column,
  **H** herringbone.
- **Shapes:** **Shift+B** square, **C** ring, **Y** wedge, **U** vee, **Shift+Y** diamond.

- The pieces march the shortest way to their places round where they stand; markers on them ride along. One undo.
- Pick pieces as with Select: click one, **Shift+click** to add or take one out, drag a box on the empty table
  (**Shift** adds), click the empty table to let them all go. **Double-click** a piece for every piece of its kind in view.
- **Right-drag** where the front should stand: the drag sets which way it faces, and how far you drag sets how many
  stand in the front rank. For a column the right-drag is its line of march instead: it faces along the drag, its
  head where the drag ends. A right-click alone still opens the menu; **Alt+right-drag** turns the view.
- In stretch in a line, the right-drag draws the line itself, straight, curved or in an S: the pieces are strung evenly
  along it, the first at its start and the last at its end, each facing across it the way a line drawn left to right
  faces the top. Never closer than the interval: on a line too short for them, the last run on past its end, and the
  status line says so. Draw it round on itself and they go evenly all the way round. Draw back over it to shorten
  it; the line bends at most 60° in a piece's width, so a sharp corner comes out rounded rather than folded.
- Until the tool has formed the selected pieces up, **Q / E**, **= / −** and **[ ]** act on them as at the table,
  and no formation key is also a key of the table. Once it has:
- In stretch in a line, tick **Stop at the interval** in the panel and the pieces follow the line as it is drawn,
  closing up on a short one, until they stand the interval apart; drawn longer, the line stops there, where it
  would otherwise spread them to its ends however far.
- **Q / E** wheel the whole formation (Ctrl 5°, Shift 1°); a drawn stretch turns whole, keeping its shape. **= / −** set the
  interval between pieces side by side (0 is shoulder to shoulder), a drawn stretch keeping its line, and
  **Shift+= / Shift+−** the distance between ranks; both are counted in a piece's width, so 100% is full interval or
  full distance. The panel has a slider for each. **[ ]** the ranks of a line, or how many abreast in a column. The wheel over the pieces turns each in place, as everywhere; off them it zooms.
- Drag one of the pieces to carry the formation as it stands.

### Orders

A piece on an order goes there by itself as the game clock runs, the same on every screen, so a march takes game
time rather than a drag. Orders are off until a lead turns them on: Scenario properties → Surroundings → **Orders**.

- Right-click a piece, or one of several picked, → **Orders**. The row shows where a piece can be routed: on a sheet
  with built roads or laid ground and the map's scale set, or when it already has an order.
- The **Orders** card: **By** picks foot, rider, cart, coach or a traveller a pack adds, at the pace the scenario's
  period and packs give it; **Pace** speeds it up or slows it down; **Stop** ends the picked pieces' orders where they
  stand.
- Click where to go and the order is given at once. For stops on the way, turn **Add** on, click them, turn it off,
  then click where to go (**Shift+click** sets a stop too; **Clear**, or **Backspace**, takes them back). **Esc** or
  closing the card leaves with nothing given. Several pieces go together, each keeping its place beside the first.
- The route follows the built roads and crosses laid ground; water without a bridge or ford is not crossed.
- The clock moves it: steps, jumps, Next turn and the running clock (**Flow**). Stepping back brings it back.
- A new order starts from where the piece is, and moving the piece by hand ends its order; undo puts it back on its
  way. Selected, a piece shows the road still ahead of it.
- The Chat log tells the umpires when an order is given, ends, and arrives.

### Pieces

- **Placing:** open the **Pieces** panel and drag a piece onto the table (Shift keeps placing).
- **Turning over:** middle-click or **F**. F turns over the piece under the pointer; with the pointer on a selected
  piece or on nothing, it turns the selection over. Counters show where the maker put them, with − / + to click.
- **Notes:** the **Note** in Firme's Effects and Props is a message form. Click its title or its lines and type:
  in the title Enter keeps it; in the lines Enter starts a new line and Ctrl+Enter keeps it; Esc leaves it as it
  was. Ctrl+click picks the note out instead.
  A short note is written a line to a rule, a longer one two lines to a rule; right-click → **Options** → **Writing** sets it
  yourself: **Large** is a line to a rule, **Small** two, **Auto** as large as fits. Notes take the digital tabletop's
  formatting codes: `[b]`, `[i]`, `[u]`, `[s]`, `[sub]`, `[sup]`, and a colour such as `[ff0000]` until `[-]`.
  Point at a note to read all of it.
  A module's notecards, Notes and Notebook pages come in as these notes.
- **States:** point at a piece and press **1–9** (0 is the tenth), or **[ ]** to step.
- **Books:** a PDF brought in from a module, or made in the piece studio, is a book. Double-click it, or
  right-click → **Read…**, to turn its pages in a window of your own; **Show on the table** turns the piece
  itself to the page you are on, for everyone.
- **Label and description:** right-click a piece and type them at the top of its card, or use **Properties…**.
  With several pieces picked, what you type goes to all of them once you confirm; one undo takes it back.
  Both show on hover to everyone, observers included, and are in the scenario file: not a hiding place.
- **Markers and stacks:** what lies on a piece goes with it when you carry, turn, nudge or order that piece, however
  many lie on each other. Nothing is attached by lying there: lift it off and it is free. Right-click → **Options** →
  **Carry stack** switches this off for a piece. A stack you pick, copy or throw stays as you built it.
- **Attached pieces:** in the **Pieces** panel, **On the table** lists what rides on what. Drag rows onto another
  piece's row to attach them to it: moving it carries them and everything riding on them, however far away they
  stand, while one moved alone goes alone and stays attached. Drop rows between two rows to ride on what those
  ride on, or below the list to free them. With several picked, right-click → **Attach to** does the same.
  An attached piece set down off the piece it lies on comes loose.
  The rows picked in the list are the pieces picked on the table, and the other way round.
- **Holding:** a piece that holds pieces keeps them off the table, as a bag does. Hold pieces, effects too, over it a moment: a
  ring fills round it and they sink towards it; let go then and they go in, or move off first to keep them out. Pieces
  dropped on its window go in too. Right-click → **Open** shows what it holds beside the piece, until it leaves the
  view: drag one out onto the table, double-click to set it beside, **Take all out** for a row. Right-click →
  **Options** → **Holds pieces** switches it on or off for any piece; the piece studio's **Holds pieces** sets where a kind starts,
  and the box, chest and crate of Firme's Effects and Props start on. A held piece keeps everything it had. A holder
  goes inside a holder seven deep and no deeper, as a matter of taste: nothing good is kept further down.
- **Ready piece:** one held piece can be its holder's ready piece, smoke or dust for instance. The first piece put
  into an empty holder becomes it; right-click another in the holder's window → **Ready piece** to change it. It is
  listed first. **B** with the pointer over the holder (or with it selected) releases it onto the table; dragging it
  out of the holder's window does too. **B** over the holder or the piece recalls it. Out on the table it is attached
  to its holder until recalled, moving and turning with it; Formations leave it be, and a selection box takes it only
  with its holder. A holder with states can have a ready piece for each: right-click a held piece → **Ready in state n**,
  or **Not ready** to clear it from every state; a state without its own takes the plain ready piece. Turning the
  holder to another state puts the old state's ready piece away and brings the new state's out where it stood, if it
  was out when that state was left. Recalled, it remembers where it stood, so it
  comes out there again, moved and turned with the holder. Also in the right-click menu.
- **Locked:** right-click → **Lock** pins a piece, and **Unlock** frees it: it can be read, not carried or turned by hand. A selection box
  leaves it out and the Delete key leaves it be; right-click → **Delete** removes it. Selected, the **Turn / resize**
  tool still moves it: its ring, its arrows and the numbers in its window.
- **Tint:** right-click → **Options** → **Tint** colours every selected piece: a swatch, **+** for any colour, **Reset** for the
  colour it was made with. Where it shows follows the module: a token's picture, a tile's sides, the colour of a text; decals keep their colours.
- **Effects** (smoke, fire, volleys, melee, mist) and props are pieces of **Firme's Effects and Props**; resized, an effect
  covers more ground. Right-click → **Options** → **Running** stops or starts one, and **Play** plays it through once on every
  screen. The slider under **Play** is the effect's strength. **Smoke** goes from very fine, which leaves the pieces under it readable,
  through fine, standard and dense to very dense; dense hangs and trails downwind, at most as far as real powder smoke goes in the
  scenario's wind. Dust has the same slider, named **Dust**; with smoke and dust selected together, one slider moves
  both. **Intensity**, on everything but smoke, mist and dust, makes an effect weaker or stronger: shots, volleys, bursts
  and falling stones come further apart or closer together; rain goes from a drizzle to a downpour, a torpedo track from
  faint to broad, a fire from a smouldering barn to a village ablaze. A prop with a fire of its own has both under
  **Options**. To change one for good, copy it into a pack of your own in the piece studio (＋ New piece).
- **Flying:** right-click → **Options** → **Flying** puts a piece in the air: it is drawn at its **Altitude** over the ground, up to 1000 units (slide it, or
  click the number and type it), with its shadow straight down and, while it is picked, a line to the ground; pieces pass under it
  and are never stood on it. Untick to land it; it keeps its altitude for the next take-off. Air units fight each other at the
  umpire's word. **Options** → **Shadow**, unticked, leaves a piece without its shadow on the table and without the
  mark under it in flight.
- **Snap to grid:** while the scenario has a grid, right-click → **Options** → **Snap to grid** decides for that piece alone
  whether it lands on the centre of a cell, whatever the scenario's grid says.
- **Worth:** pieces a module gave a worth (chips, supply) add up at the head of the right-click menu when several are chosen.
- **Scripts:** a piece's buttons, boxes and panels work with a click. Right-click → **Scripting…** opens its script;
  see the [scripting guide](scripting.md).
- **Changing a kind:** at a table you host, right-click a piece of a pack of your own, or several from one such pack,
  → **Edit in studio…**.
  The studio opens in 3D on that piece where it stands on the table, among its neighbours, with its state, size and
  facing; turning the view turns the table with it. The last button on the left switches to the studio's plain
  background and back. Only those kinds can be changed, and the game goes on for everyone else. Several pieces line up:
  **‹ ›** on the top bar, or **PgDn / PgUp**, go along the line with the tool in hand, and the first change to each asks
  whether it becomes a **New kind for this piece**, changes every piece of its kind, or is undone. Your pieces of that kind
  change as you work; only you see them. **Confirm** sends the changes to everyone at the table; **Discard**, or leaving without
  confirming, puts the pieces back as they were. A standard piece is copied into a pack of your own first
  (＋ New piece).

### Dice

The **Dice** button shows or hides the dice panel: tap d4 to d20 (twice for two), then **Roll**. The result stays in the
panel for the next roll. Or drag dice from the standard pack and throw them, shake them in your hand before letting go,
or press **R** to roll in place; a die set down gently keeps its face. A die counts the face it lands on and the Chat log shows it; with **Physical roll**
unticked under its right-click **Options** the host's PC draws its result instead, as it does for the panel's rolls. Hover a die for its result;
right-click → **Options** for its **Tint**. To turn a die by hand, point at it and press the side's number.
Right-click several dice to see what they show and their total. For bigger dice or dice of your own, copy them into a
pack of your own in the piece studio (＋ New piece, **Dice**).

### Ruler

**M**, then drag, or hold **Tab** in the select, turn / resize, formations or drawing tools and let go to return to it. It reads in the scenario's one measure (table units until the map has a scale or the measure is
grid cells), with ticks, the bearing and, over relief, the rise or fall. Hold **Shift** while dragging to keep the
line on the nearest of the eight compass points. The pin beside the reading keeps that line on the table through any tool, while you
measure others, until you click its pin again. Pinned lines are yours alone, kept on this PC
for this table.

### Ranging

Pick the rings and click a piece: type the reach in the **Ranging** panel or set it with the wheel, and a piece with a **range** counter uses its own.

### Map scale

While a map has no scale, **No scale** stands on the top bar beside the scenario's name. Click it to take the scale
tool in hand: drag along the map's scale bar, type what it measures and pick the measure it is drawn in (metres,
kilometres, yards, miles or paces). Distances then read in that measure, the scenario's one measure. Afterwards
Scenario properties → **Map** → **Distances** shows the **Scale**, its **Set…** takes the tool again, and **Written
in** changes the measure (metres, kilometres, yards, miles, paces, or cells of the grid, which need no scale). Every
length is written in that measure, short or long.

### Draw

Freehand, shapes (line, arrow, curve, curved arrow, area, rectangle, ellipse), a fill, a name and a rubber that takes away
only what it passes over. The panel holds what the tool in hand takes (**Width**, an ellipse's **Radius**, the fill's **Reach**), the **Ink** with **+** for any other colour and its **Opacity**, and the layers. The width
is a length on the map, the same at any zoom, a tenth of a map unit until you set it; Ctrl+wheel or **= / −**
change it, and the box takes a typed length. The rubber is as wide as the pen. A curve or an area is dragged along its course and laid on release, or set bend by bend with
**Shift**+click, a plain click laying the last (on an area's first point it closes); **Backspace** takes a point back, and an area is washed in the ink. A click with the pen leaves a dot as wide as the pen. With **Shift**
a drawn or ruled line keeps to steps of 15°, an ellipse is a circle and a rectangle a square. With **Alt** an ellipse or
a rectangle grows from its centre, where the drag began. With the ellipse, a click
lays a circle of the **Radius** set in the panel, in the scenario's distances. Hold **Tab** to have
the ruler in hand while drawing; let go and the pen is back. Held while a line is being drawn, **Tab** reads its
length instead: a straight line with its bearing, a freehand line, a curve or an area along its course, a rectangle
or an ellipse by its two sides.

**Fill** is the bucket, as in the piece studio: a click floods the area round it with the ink, washed as an area is,
and it erases and hides with its layer like any drawing. The drawings on the layers shown stop it, so a circle drawn
over a map fills inside; the map, painted ground and pieces never do, and a hidden layer does not. **Reach** sets
how different an ink may be and still be flooded. While the scenario has a grid, **Stop at the grid** keeps the fill
inside the cell clicked, and a cell flooded whole is filled on its exact edges. Small marks inside are washed over.

**Name** (the **Aa** button) writes on the map, right where it goes: click, or drag a path, and type; the
letters stand on the map as you type them, inside a box that shows where you are writing. **Shift** while dragging
keeps the path straight, in steps of 15°. **Ctrl**+drag draws a text box: its lines wrap to the box's width, and the
handles on its sides change the width later (a clicked name has them too, so it can become a box). **Shift+Enter**
starts a new line; on a path the next line runs below it. Drag the box's body
to move the name, a corner to size it about its middle, and the round knob above it to turn it (**Shift** in
steps of 15°, **Ctrl** of 1°). The panel sets the name's ink (the first swatch is the map's own), its **Font**
(the map style's own lettering for places, for water and for regions, as it letters its own names, then Didone,
Sans, Fraktur, Script and Capitals, the same on every PC), its
**Style** (**B** bold, **I** italic), its **Size**, how tall the letters stand, a map length that is the same at
any zoom (as tall as the map's place names until you set it), its **Spacing**, room added between the letters,
and its **Align**: left starts the name at the click, centre centres it there, right ends it there; on a dragged
path the name starts, centres or ends on the path, and spread runs its letters the whole length; in a box, spread
fills each wrapped line to the box's width. **Enter** or a
click elsewhere lays the name, **Esc** drops what was typed; changing the panel while typing changes the name in
hand. Click a laid name to write in it again, its box and handles round it (the panel takes its ink, font, size,
spacing and alignment); a drag on it moves it, and a move, turn or size of a laid name is laid at once. Clear
all its letters and lay it, and the name is rubbed out. **= / −** or **Ctrl+wheel** size the letters: of the name
being typed, of the name under the pointer, or else of the next one. The rubber takes a name whole. A name is a
drawing: it sits on its layer and undoes like a stroke.

With **Select**, a click picks a name, boxed with the same handles: drag its body, a corner or its knob as above,
**Q / E** turn it, **= / −** size it, the arrows nudge it, **Delete** rubs it out, and a double-click or **Enter**
writes in it. With **Turn / resize** the ring turns, sizes and moves it and the window takes its numbers.
Right-click a name to **Edit** or **Remove** it.

### Decals

Pictures stamped on the table or on a piece: blood where a fight is, arrows, marks. The panel holds the
scenario's decals; **Add a decal…** takes a picture file or a web link, and right-click takes one out. Pick a
decal and click to stamp it: on a piece it rides with the piece, elsewhere it lies on the table; 3D models, dice
and effects take none, so there it lands on the table. **Q / E** turn it 15° (Shift 1°), **= / −** or
**Ctrl+wheel** size it, the status line shows its turn and size, and clicking a stamped decal lifts it off.
**Lift every stamp off** clears the table and leaves the pieces' decals. A converted module brings its decals and
those already stamped.

### Layers

The Draw panel lists its layers at its foot. Drawings sit on layers, like tracing paper. The eye hides a layer
**on your screen only**: handy before a screenshot. Click a name to draw on it; the rubber works on that layer
alone. **+** adds a layer, a double-click renames it, the copy button copies it with its drawings just below, **✕** removes it with its drawings, and the rubber beside
**+** rubs out everything on the layer drawn on.

On the **Sight** layer the pen draws the POV capture's kept lines: the panel offers **Block**, **Blur** and
**View** in place of the ink, the same pick as the POV window's **Lines**, and what is drawn there counts in every
POV capture at once, also with one open while you draw. Arrows and names stay off it, and a click leaves no dot.

### POV capture

A turn report as a picture, from one piece's point of view or from what several see together. **Mode** picks the
picture: **Round**, **Square**, **Drawn**, **Grid** (while the scenario has a grid) or **FPV**, first person view. The
window shows every setting of that mode on one page, a row only once it changes the picture, with the profile tabs over it.

1. Select the piece, or several, and press **V** (or right-click → **POV capture**).
2. Set how far it sees (**Ctrl+wheel**, **= / −**, or the Radius field); the wheel zooms in to trace. **Blur**
   pulls a ring in from the edge: past it the picture blurs, gently at first and hard at the edge, as distance takes
   detail; all the way right is **None**, sharp everywhere. **Edge blur**, there while it blurs, sets how strong it gets
   at the edge. The reach, the ring and the blur are kept with the scenario.
3. Drag to trace what blocks the view: walls, wood edges, ridges. What lies behind is left out. **Ctrl+Z** takes
   back the last line and **Ctrl+Y** puts it back, **Clear** takes all of them. **Lines** sets what the next line does: **Block** (red) leaves out what
   lies behind it; **Blur** (green, dashed) blurs it, as strongly as **Line blur** says (there once a Blur line is drawn), for a border or ground too far
   to make out; **View** (blue) is drawn round ground the piece sees over what would hide it, such as a hilltop, a
   tower or the far slope of a ridge, and shows it whatever lines or ground lie between, inside the reach.
   The **pin** at the end of the Lines row keeps the lines you draw on the table, on the **Sight** drawing layer,
   instead of this picture alone, so every later POV capture uses them: trace a wood or a town once for the whole
   game. The **Sight layer** button beside the pin takes up the pen on it. Click a kept line to
   pick it: drag a corner to move it, pick another kind under **Lines** (or another **Line blur**), or press
   **Delete**. The Sight layer is listed with the Draw panel's layers, and is never in a picture or
   a capture; its eye there shows or hides the kept lines, and hidden they count for nothing; its copy button keeps
   another set, such as one for night.
   In **Drawn**, nothing is traced: drag round what the piece sees, as with a freehand snip, and the stroke closes
   into the picture's outline. The picture is cut to that outline and drawn finer the smaller it is; a new stroke
   replaces it, **Ctrl+Z** goes back to the one before. **Blur in** sets how far in from the drawn edge the picture
   blurs. Lines traced in Round or Square wait there until you switch back.
   In **Grid**, nothing is traced either: the picture is every hex or square within **Radius** of the piece's own,
   counted in cells and cut on their edges, as a hex map's vision is drawn by hand. **Ctrl+wheel** or **= / −** add or
   take a ring. Several pieces give every cell any of them sees.
   Turn **Viewshed** on, under Radius, with any format, and the ground does the tracing: the picture keeps the ground the piece's eye can see, so what lies
   behind a crest is left out and a far slope shows again. The table shows it as you work, the unseen ground
   dimmed. **Eye height**, under Viewshed while it is on, sets how high the eye stands over the piece, up to 150 m: a man's, 1.7 m, until you change it; a flying piece looks
   from its altitude and that much more. The **Radius** reaches 300 km, finer the shorter it is. A piece is in the picture when some
   of the ground under it is seen. Lines you trace still cut off what lies behind them: use them for woods and
   villages, which the ground does not have. On a table with no relief it changes nothing.
4. **Enter** or **Capture**. The picture goes to the clipboard and the capture folder (**Settings → Captures**
   chooses which), its file named for the scenario, the turn and the time. A picture from above has no
   background: past what the piece sees it is see-through, and it is trimmed to what is seen.

The picture holds the pieces in sight at the moment it is taken, wherever they stood when the tool came out, and
a GIF follows them as they move. Zones and other umpires' pointers are never in it.

**Several pieces at once**, such as every unit a player has: select them all (drag a box, **Ctrl+click**, or
double-click for every piece of that kind in view) and press **V**. Each looks out from where it stands with the same
reach, and the one picture holds what any of them sees; the count under the Lines row says how many look out. Pieces standing close
together look out as one. A traced line cuts off what lies behind it for each piece, and a viewshed looks from each
piece's own eye. FPV needs a single piece.

**FPV** looks out from the piece's front edge, the way it faces: drag to look around, or pick
**N E S W** under **Facing** to hold a direction (dragging lets go). **Lens** sets how many degrees the picture
takes in across, 20° to 120°; at 90° the four directions make the whole circle. **Height** slides the viewpoint between
the ground at the piece's feet and well over its head: drop it to look out from behind a crest. There is nothing to trace from the eye; **Ctrl+wheel** or
**= / −** still set the reach.
Lines traced in 2D still cut off what lies behind them. Each Capture is one picture.

**Quality** sets the picture's pixels, 1× to 4×: higher for names that stay readable when zoomed in, at a larger file. The
**T** at its end hides names, counters, notes and the studio's own lettering from the picture, and off the
table while the tool is out. Words baked into imported pictures stay.

**Record** takes a GIF instead of a picture. **Stop** or **Enter** ends it, **Cancel** drops it. From above it is
720 × 720, from the eye 768 × 432, 10 frames a second, and it stops by itself at 60 s or 20 MB, Discord's upload
limit. At **Quality** 2× or more both sides are 1.5 times as long, for a sharper, shorter GIF.
It goes to the capture folder, and to the clipboard as a file: Ctrl+V in Discord uploads it. While it records
the reach stays as it was.

Nothing is sent: paste it into that side's channel.

### Capture

**Ctrl+Shift+C** and drag a region: it goes to the clipboard and the capture folder. **Ctrl+Shift+X** repeats
it. Tools, zones and pointers are left out.

For a moving picture, choose **Shot → GIF** in the Capture panel, then drag the region: it records, 10 frames a
second, while you keep playing (move pieces, roll dice, turn the view). **Stop** in the panel or **Enter** ends it
and hands it over like a picture; **Cancel** drops it. It stops by itself at 60 s or 20 MB; **Size → Large**
records at twice the size, for a shorter GIF.

For the same area every turn, choose **Area → Map box** and drag a box on the map. Pull a knob on its side, drag
inside it to move it, or type **X**, **Y**, **Size X** and **Size Y** in map units, and the picture's longer side in
**Pixels** (256 to 4096). **Capture** or **Enter** takes it from straight above, wherever the view is, and
**Ctrl+Shift+X** repeats it. The box is kept for the scenario on this PC; **Clear** takes it away. The **+** tab on
the window's top edge keeps the box and its pixels as a profile, as the POV window keeps its settings: a tab puts that
box back, and a right-click saves over it, renames or deletes it.

Names too small in the picture? Set **Quality** in the Capture window to 4× (in the POV window too, kept with each profile), shrink the POV reach,
or turn up **Settings → Table → Text size**.

### POV profiles

Tabs above the POV capture panel keep sets of its settings for this scenario, such as one for player reports
and one for the after-action report. **+** keeps the settings in use as a new profile and asks its name; a
tab puts them all back: view, format, shot, GIF size, text, lens, eye height, reach, sharp ring and edge blur. The
tab whose settings are in use is lit. Right-click a tab to save the settings in use over it, rename it or delete it;
double-click renames too. Up to six per scenario, kept on this PC.

### Map sheets

In the **Map** page: add sheets (files or web links), hide one on your screen with its eye, lock one with its
padlock, then set the map's scale (see **Map scale**). A sheet just added is picked and free: drag it into place, then lock it.
The list runs from the top sheet down: where two overlap, the upper one hides the lower. Drag a row to restack
it, or right-click the sheet on the table for **Bring to front** and **Send to back**.

- With **Map** open, a click picks a free sheet and a drag moves it; with Map shut, a click or drag on the map is
  for pieces. A locked sheet is ground: pick it with **Alt+click** or its row in the Map page. Picked, the
  **Turn / resize** tool still moves it.
- Right-click a free sheet for its size, **Lock**, **Hide for me**, **Bring to front**, **Send to back**,
  **Frame** and **Remove…**, and for the free sheets lying under it. A locked sheet is done: right-clicked, it
  offers nothing of itself, only the table's rows; its padlock in the Map page frees it.
- A picked sheet has a thin outline, and only its corners while it moves, so the seam with its neighbour stays in
  sight. Dragged, its edges meet the other sheets' from a few pixels away, and a white line marks the seam: zoom
  in to place it finer, or hold **Alt** to place it freely.
- **Arrows** nudge it, **Q / E** turn it, **= / −** size it, and **T** opens its numbers.

**Opacity** lets what lies under a sheet show through it, to line an old map up over another. At 0% the sheet is
hidden for everyone, and its row shows a closed eye.
**Crop…** trims borders; the sheet keeps its scale. **Left 90°**, **180°** and **Right 90°** turn the
sheet, every sheet joined to it and the pieces on them as one, about the map's middle.

**Menu → Export map sheets…** saves the sheets ticked there as one PNG or TIFF picture, as they lie on the table
with their crops and turns, the painted ground and what is built on them, at the sharpest sheet's detail. A sheet
with no picture comes out as its painted ground, eight pixels to a relief cell.

### Relief

A sheet can carry hills as well as a picture. Pieces, drawings, zones, other sheets and the ruler all follow the
ground.

- **Add map sheets…** takes 3D terrain (glTF/GLB, FBX, OBJ, STL, PLY, Collada; Blender files when Blender is
  installed) and heightmaps (16-bit PNG, GeoTIFF, .asc, .hgt, .xyz).
- Picked with pictures, each relief gets a row to choose its picture: the model's own texture, a picture (a
  matching name is chosen for you), another file, or none. Tiles cut from one map meet without a step.
- Or add the relief alone, then the map picture as an ordinary sheet over it: the picture drapes over the hills.
- **New blank ground…** adds flat ground of any size, to build terrain from nothing. **Detail** sets how fine
  its cells are: **Usual**, **Fine** (twice as many each way) or **Finest** (four times), for a small close map.
- The selected sheet's **Relief** group: **Height ×** (0 flat, 1 true proportions), **Add / Replace / Remove
  relief…** and **Picture…**. **Cells** shows how many cells the ground has and their size in metres; **Finer**
  doubles them each way, so shaping and paint can be finer. The ground and its paint stay as they are, and
  one undo brings the coarser ground back.
- The **Terrain** window (the hill on the tool strip) has three tabs. **Shape** raises, lowers, smooths,
  flattens and sets heights; **Paint** lays grass, field, wood, marsh, water, earth, rock, sand or snow, and **Rub out** takes paint
  off; **Build** is below. The paint follows the brush and shows at once.
  On a sheet without relief, the first stroke gives it flat ground to shape. **Raise** and **Lower** work in
  metres: hold the button and the ground under the brush climbs or sinks at the **Rate**, the same for any brush
  size; **Up to** stops a rise at a height, **Down to** stops a cut; **Ctrl** turns one into the other. The top
  line shows the height and slope under the pointer, and the inner ring marks half strength. **Set height**
  lays an exact height in metres, typed or taken from the map with **Alt+click**; **Smooth** reaches further
  with a wider brush; **Hardness** runs from a soft bell to flat across with a short edge. **Smoothing** above
  **Off**, on any ground brush, trails the brush behind the pointer on a string that many pixels long, so a shaky
  hand lays a steady stroke. Four forms are laid
  whole, at a **Height** in metres and a **Profile** (Round, Sharp, Flat): **Hill**, dragged from its summit
  to its foot, or a click for one of the **Radius**; **Ridge** and **Valley**, clicked along their line as a road is; and **Slope**, dragged from
  top to foot for one even grade: its **Rise** stands the top that many metres over the foot, and at **as it
  lies** it grades between the heights the ground has there. **Contours** follows a map: click along a contour
  line, end it on its last point or close it on its first, and it takes the **Height**, which then moves on by
  the **Step**; **Raise the ground** fits the relief through every line drawn and uses them up. Three passes
  finish a whole sheet at a click on it: **Roughen** makes the ground naturally uneven, **Erode** cuts gullies
  where the relief gathers water, and **Lift all** raises or lowers everything, so a valley can be cut into
  ground that was flat. **Heights**, ticked, tints the ground in bands by height while the Shape tab is open,
  and red where it is steeper than thirty degrees and nothing can be built; a strip of its bands shows under the tick, each with its heights on its tooltip. **= / −** or
  **Ctrl+wheel** size the brush; each stroke is one undo. Roads, towns and everything else people made are laid with **Build**.
- It needs the map's scale: set it with **No scale** on the top bar, let **New blank ground…** set it, or add a GeoTIFF,
  `.asc` or `.hgt` with **Set the map's scale from the file** ticked. Painted ground is
  drawn at that scale, in the style's own hand, with its own natural signs, afresh every time it is painted. Wood
  takes **Trees**, open wood to closed forest, and its forest under the ground types: **Regional** (the trees of its culture and place),
  **Broadleaf**, **Conifer**, **Mixed**, **Birch** or **Palm & olive**, on the map and in the raised view alike. Roads, towns, plots
  and farms painted in an earlier version become built things when the host opens the map: the same roads and
  places, drawn afresh. One undo gives the painted ground back.
- The **Paint** tab is laid out as **Draw** is: its tools (**Brush**, **Line**, **Curve**, **Area**, **Rectangle**, **Ellipse**, **Fill**
  and **Rub out**), the **Ground** types with the choices of the one in hand, the rows, and **Layers**. **Line**, dragged, and
  **Curve**, clicked along its bends, lay a band of the **Width** in metres with clean edges; a band too narrow for the
  sheet's cells makes them finer first, as **Finer** does.
- Each ground **layer** holds its own paint, and an upper layer's covers a lower's: paint a river on a layer above
  and lock it, and grass, fields and woods painted on the layers below never touch it. Painting goes on the chosen
  row; **Rub out** takes paint off that layer alone and shows what lies under it. The padlock locks a layer for
  the table, so nothing paints or rubs it out; the eye hides its ground on your screen only. Drag a row's grip to
  restack, **Remove** takes the layer and its ground off every sheet, and the eraser at the foot rubs out all it
  holds. Each is one undo. Roads and towns laid with **Build** change the layer whose ground shows where they lie.
- Painting: **Fill** colours the whole patch clicked, up to other ground types (a bare sheet whole), so a map starts
  with one click of grass; on its own kind it lays the patch afresh. While the scenario has a grid, **Stop at the grid**
  keeps it inside the cell clicked, so hexes are painted one by one. The **rectangle** and **ellipse** beside it paint a field, a wood or a pond in one drag
  (**Shift** for a square or a circle, lined up with the view; **Alt** from its centre; a click with the ellipse paints a circle of the
  **Radius**); the **polygon** paints the shape of its corners,
  clicked in turn and closed on the first or with a double-click (**Esc** drops it). Each shape is one undo.
  The brush is **Round**, **Square** or **Diamond**, for painting and for shaping alike.
  A painted river is cut into the ground and shows which way it runs: toward the sea, else toward its lowest ground, else the way the brush went.
  Water never climbs: a pond, a lake or a moat lies level at its lowest bank with the ground cut down to it, a river or stream is cut through any rise in its way, and a moat or ditch on a slope too steep to hold water is left dry.
  **Density** below 100% lays the ground in clumps: sparse wood, scattered rock, broken
  marsh; with ✕ it thins a wood. **Shift+click** runs straight on from the last stroke, for rivers and
  ridges. **Alt+click** picks up the ground under the cursor.
- **Sea** is painted beside water, as open water with no current: fine coast lines in the survey style, wave
  signs with the odd ship and sea beast in the ancient, darker steps from the shore in the modern. No road is
  bridged across it, and a place on it gets a harbour.
- Close to, every ground is painted as it lies: turf with clover and flowers, marsh tussocks and pools, dunes
  with rippled hollows, cracked earth, bedded rock with stones and lichen, drifted snow, crowns over a forest
  floor, swell and surf on the sea. The map's signs fade as that comes in.
- **Ground** in the scenario's properties sets, for everyone, the **Style** painted ground is drawn
  in (**Ancient**, **Medieval**, **18th-century survey**, **Modern topographic** or the one-ink **Staff sheet**) and turns on **contour lines** over every
  relief: redrawn as the ground is shaped, stepping in round heights once the map's scale is calibrated, every fifth
  line numbered. **Snow line** whitens every ground above a height in metres, once the map's scale is set.
  **Medieval** draws woods as trees seen from the side, open fields in strips,
  main roads with a red line, tracks as dots, a compass rose and its rhumb lines on the sea, and names in
  blackletter with regions in red capitals.
  **Lamps at night**, on unless turned off, lights what is built when the light is low (from dusk, or a dark
  light set by hand): in the Modern style electric street lamps, works floodlights and lit windows; in the
  18th-century styles lanterns along a town's streets, at its gates, church and inn, and candlelit windows;
  in the Ancient style torches at the gates, fires before the temples and on the squares, and hearths. They
  are real lights on the ground and the pieces, and need the map's scale. **Settings → Graphics → Lamp reach**
  sets how far from the view they light; farther costs frame rate. **Build → Change → Lamps** puts out
  single lamps or a whole quarter.
  **Raised in 3D**, which only the host turns on, stands what is built up in 3D near the view: houses, churches,
  walls and towers rise on the outlines the map draws, with the roofs, coverings and walls of their culture and age,
  chimneys, doors and windows; carts, wells, stalls, boats and bridges stand up beside them, and painted woods
  grow trees where their crowns are painted. Close to the view, streets, squares and yards show their cobbles,
  flagstones, earth, mud and grass, and the map's flat roofs and drawn shadows give way to the raised houses;
  whoever walks the table is stopped by raised houses and walls, walks through a gatehouse by its passage and over a drawbridge, and climbs to a wall-walk by the stairs inside the wall;
  far off, houses stand as plain blocks. It needs the map's scale. **Raised reach**, also the host's, sets
  how far from the view they stand at every seat; **Settings → Graphics → Raised reach** lets one PC draw them
  less far, never farther, and **Building detail** how far they keep their full detail before they turn plain;
  farther costs frame rate.
  Painted water under 100 m wide
  shows its current wherever the relief falls: strokes and an arrow pointed downhill, ticks across the flow
  where it drops two in a hundred, a step mark where it drops five metres in a stride.
- Pieces lean with the slope under them and follow the ground when it changes.
- The table's light dims and shades painted ground but never tints it: a style keeps its colours under any light.

### Build

Roads, settlements, forts, buildings and the details of the country are built, not painted. Each is a thing laid
on the map over the ground, drawn in the map style's hand, generated once and kept as laid. Everything built
is true to size in metres at the map's scale: a road is as wide as a road, a wall as thick as a wall, a tree
as wide as its crown. From afar a thing is never drawn smaller than it takes to be seen; close up it shows its
detail, the two slopes of a roof and its chimney, the stakes of a palisade, the posts of a fence, the bushes of
a hedge, the ruts of a road, the graves in a churchyard. So a map can be a whole country at 50 m to the unit
or one town at 5, and the same detail is there when you come near. A place is furnished as one would be: a
market of its culture's own wares (booths and trestles, rugs and baskets, parasol stalls, hurdle pens, kiosks,
barrows) round the well and its trough, or a street lined with them where the culture keeps no square, and in
a town its fountain, column or cross and the stocks; shop fronts of the age, from shutter counters to reed mats
and canvas; streets with the life of their age, mud, puddles, gutters, dunghills and pigs in a medieval town,
donkeys and camels in the East, stepping stones across a Roman street; roads of the age and culture, earth and
gravel before the tarred streets of the 1940s, a town paving its main and richer streets while a village stays earth; footpaths to every house, steading and ground no street reaches;
richer streets by the market and the castle, with larger houses of finer roofs and walled gardens, and poorer ones
toward the edge, the water and the tanners and dyers downstream, with cottages, sties and dunghills; a town of the
18th century or the 1940s grows a planned quarter beside its old core; plots that never lie over one another, a house or a road; an inn with its signboard
and a smithy on the street; doors on the houses, some roofs hipped;
woodpiles, privies and beehives in the yards; a jetty and boats where the place meets the water; a keep in
a walled town, battlements on its wall, a gun on each bastion of a fort; rocks and, outside a town, the
gallows. Each is a thing of its own that Pick can move or remove. The ground shows
through a place: its yards, gardens and squares are washes over the land, never a patch on top of it. The
**Build** tab of the **Terrain** window needs the map's scale, as painting does. Its top row names what you make: **Town**
generates a whole settlement, **Fortifications** a fort or the walls, ditches and hedges you draw, **Road** and **Building** put
down roads and buildings exactly where you draw them, **Country** settles the land under a brush, and **Change** changes what is
built: **Pick** moves and reshapes things, and **Houses**, **Lamps**, **Wealth**, **Outline** and **Block** work on the settlement under
them. What you draw is kept as drawn, and a settlement generates the rest around it. Every line is drawn the same way: drag
its course and let go, or **Shift+click** its corners and click the last; **Backspace** or **Ctrl+Z** takes the last corner back and
**Esc** drops it.

- **Town**, with **Shape** on **Round**: drag from its middle outward; a ghost of the plan follows, and letting go lays it (a click lays nothing, for a fort or a fieldwork too). The
  circle you drag is the most ground it may take, not its outline: the place fits the land inside it. It keeps
  off water, marsh and woods, meets hills as its builders did (below), runs out along the roads that reach it, and crosses a river at one
  bridge, with a smaller quarter on the far bank. It takes the road that crosses it as its main street, or lays
  main streets of its own along the line you dragged; streets and lanes drawn inside its circle are its only
  main streets, and it grows its side streets from them. Its other streets follow the slope, the shore and each
  other until they meet, so the blocks close. It is closest built at the middle and loosens toward its edge.
  No two come out alike. It fronts its streets with
  houses, and keeps a square with buildings on every side, a well and a church in its yard. Houses come plain or with a wing, with sheds,
  fenced crofts and orchards behind them; barns and ricks stand at the lane ends, with a pond, wayside shrines,
  lone trees, a windmill on the high ground and a watermill where a built stream runs by. Nothing of it stands
  on a built watercourse, on ground steeper than 30°, or inside another place. **Houses** runs from scattered houses with
  gardens to packed streets. **Spread** runs from a close huddle to a place straggling out along its roads.
  **Order** runs from streets winding as they grew to straight ones laid out by line; from the middle up a grown
  town gains planned quarters, each square to its own road, and a grid keeps its plan further out. The drag's
  size says hamlet, village, town or city.
- **Town** takes two more shapes. With **Shape** on **Painted**, drag the brush over the ground the settlement
  should fill, a valley floor or the length of a road, and letting go lays it there, built to the ends of the
  stroke; **Size** is the brush. With **Traced**, drag round its outline and let go, or **Shift+click** its corners and
  click the first again. A settlement with an outline keeps inside it, and its wall stands on the outline. It is laid by the
  plans that follow streets (Grown, Street, Grid, Maze, Shore, Rows, Scatter), so **Plan** offers those; with
  bastions asked it takes a plain wall. **Change → Outline** on **Grow** adds the ground you brush to the settlement under the
  brush and **Shrink** gives it up; either lays the settlement again over its new outline, and what is kept
  stays. A round settlement grown or shrunk becomes an outlined one. With an outlined settlement picked, drag a
  corner of its outline to reshape it, the middle of a side for a new corner, or a corner onto the next to take it out.
- **On hills** a place meets the ground the way its builders did. While you drag, the top bar names the ground
  under the middle, as in "Spur · 22% · faces south". Houses on a slope stand level: on a pad cut into the hill,
  with a retaining wall drawn where an edge stands a metre or more (American, Rus', Tribal, Mongol and Pacific
  builders bank the cut in earth instead); as a bank house with its lower storey downhill (Gothic, Continental,
  Northern, American, North African); on a stone ground floor (Byzantine, Ottoman); cut back with each roof the
  yard of the house above (Persian, Saracen); or on stilts (Pacific). A house's door is at the street it fronts,
  so it sinks at most a storey into the hill behind and shows at most two below; where the ground falls more
  under it, or on a brink, no house is built. The pad goes with its
  house when you move it. A hill village keeps its church and square, or its castle, on the top; a valley village
  takes the sunny side and keeps off the floodplain; a Kabyle village keeps to the ridge, a Soviet one to the valley
  floor, a Mongol camp to level ground; an old Egyptian, Saracen or Persian town on a floodplain stands on its
  tell, and a village by the marsh on its mound. Where the map's ground is too coarse to carve a pad, the pad and
  its wall are drawn and the ground is left as it is. Places laid before this version keep their ground until
  they are laid again.
- **Plan** is the form the place grew in, and each culture offers its own, the first being the one it takes
  unasked; a small place of a culture that plans its towns (Roman, Chinese, American, Japanese, Soviet) takes
  Street unasked, as its villages did. **Grown**: streets that grew from the roads and the lie of the land, round a market. **Street**: one street, a row of houses each
  side, a long strip plot behind every house. **Green**: the street parts round a common green that holds the
  pond and the church. **Round**: a horseshoe of farmsteads on a small green with one way in. **Grid**: streets
  laid out square on two main streets crossing in the middle, looser where the place outgrew its plan. **Maze**: narrow winding lanes
  and blind alleys. **Wards**: broad avenues to the points of the compass with a walled ward in each block.
  **Rows**: close parallel rows of like houses inside a rectangle. **Shore**: houses strung along the water's edge. **Scatter**: fenced steadings standing apart, with no streets.
- **Walls** go round what is built, and the map's age says which there are. In every age **Walled** fences a
  village with a palisade and gives a town (large, or with **Houses** high) a wall with towers, a gatehouse
  where each road or street passes and a ditch outside; the wall keeps to dry, buildable ground. A walled
  **Japanese** town has a moated castle in its middle instead, a walled **Rus'** town a kremlin in a palisade, a walled **Tribal** town an earth bank with a palisade on it, open at its gates, and a
  **Mongol** camp a ring of carts. In the **18th-century survey** and **Staff
  sheet** styles **Bastioned** fits a trace of bastions round the town, with its ditch, ravelins and glacis,
  and a gate with a bridge where each main street leaves. In the **Modern** style the choice is **Defended**:
  trenches and wire round the place, a pillbox and a block on each road in.
- **Fortifications** offers, under **Forts**, the fort of the culture in hand. **Camp** (Roman): a rampart shaped like a playing card
  with a dry ditch, four gates, two crossing streets and rows of barracks. **Hillfort** (Tribal): banks and
  ditches ringing a height, the way in staggered, round houses inside. **Fortress** (Persian, Egyptian,
  Chinese): a square of thick walls with close-set towers. **Star fort** (18th century): four to eight
  **Bastions** with **Outworks**: **None**, **Glacis** or **Ravelins**; barracks, a magazine, quarters, a well
  and its flag inside. **Castle** (Japanese): a keep on its stone base inside a second enclosure, ringed by a
  wide moat. **Strongpoint** (Modern): trenches all round behind wire, bunkers, gun pits, a minefield. The
  second tile is the age's fieldwork: a **Redoubt** in the 18th century, a **Battery** of gun pits in the
  Modern style, none on an ancient map. The drag sets its size and the way it faces. A castle takes a **Plan** of
  its culture's (Gothic: Motte, Enclosure, Quadrangle, Concentric or Spur; Byzantine: Kastron, Enclosure or Concentric;
  Saracen: Citadel or Concentric), or **Any** to roll one; a picked castle's **Plan** lays it again in another. A
  concentric castle's inner wall and towers stand taller than the outer, so its defenders shoot over the outer ring.
  A picked castle or fort with walls takes **Tower**: a click on its wall stands a tower there, a click on one of its
  wall towers takes it down.
- **Fortifications → Works** and **Fields** draw walls where you want them: **Wall**, **Palisade**, **Rampart** and **Ditch**
  (the Modern style has **Trench** and **Wire** in place of the palisade and rampart), and in every age **Stone wall**,
  **Hedge** and **Fence**. Drag the course and let go, or Shift+click its corners and click the last; letting go or
  clicking on its start closes it. A stone wall is laid in straight legs with **Towers**: **None**, **Few** at its
  corners, ends and gates, or **Many** along it too. Palisades, hedges and fences keep the curve you drew. A gate opens
  where a road crosses it, houses under it make way, it stops at water, and **Ditch** digs a ditch outside it. An arrow points out of a wall's outside while you draw it and when it is picked: outwards on a closed wall, away from a town it stands by, otherwise the left of its course. Closed
  round a town, a wall or palisade becomes the town's wall; one drawn from the town's wall and back to it takes in the
  ground between, and the old stretch stays as an inner wall. An end drawn onto another wall joins it. Pick a wall to
  change its **Kind**, **Towers** and **Ditch**, to open or close a **Gate** and stand or take down a **Tower** where you
  click; drag a corner to move it, the middle of a side for a new corner, a corner onto the next to take it out, or a gatehouse along its wall to move its gate. A
  town's own wall picks the same way, in the **Wall** section of the picked town.
- A place takes its living from the land round it. On a river: a fishermen's row with boats, nets and racks,
  a ferry where the water is wide and unbridged, the mill where the stream falls, tanner and dyer by the bank.
  A water meadow lies by the river, a toll house stands by a bridge, and landing steps go down to the water
  in the Egyptian manner. On the sea: a harbour in the sheltered bend of the shore, with a stone quay, piers, boats and a ship, a hull on
  the slip, a crane, warehouses, a custom house, a ropewalk, a net loft, fish stalls, and for a large place a mole with its
  beacon, or the beacon on a headland; salt pans and a dune fence on a sandy shore. By a wood: woodcutters'
  huts, log stacks, a sawpit and charcoal clamps, and a forester's lodge for a larger place. Houses nearest a wood are of timber under shingle, those nearest rock of stone under stone slates. By a marsh: peat
  cuttings, reed stacks, a duck pond, a causeway into it, a drain and a wind pump. By rock: a quarry with its
  track, cut stone, a lime kiln and now and then a mine mouth. The church takes the higher side of the square,
  vines the slope that faces the sun, and a wall's corners move out to the brow of a slope. Where fields lie
  near, a lane leads out to them and a barn stands at their edge. A road that finds its own way bridges a river
  where it is narrow, a street stops at the bank of painted water, and a built river opens into a mouth where
  it meets the sea. Each is a part like any other: Pick moves or removes it, and
  **Building** stands more. New buildings keep off a road that is already there.
- The ground answers what is built on it, and heals when the thing is moved or removed: trees stand back from
  buildings and roads, with stumps in the felled margin; grass is trodden by the houses; field strips and marsh
  stop at the closes and leave a verge along a road; water is darker along a quay. Nothing is repainted in the
  relief.
- A quarry, salt pans, a water meadow, a quay, a mole, a causeway and a dam are also in the catalogue, to stand by hand. A walled town's
  gates have their bridges over the ditch, and a bastioned town's bastions are pulled by their tips, the moat following, until the
  place is laid again. A place's name stops growing on the screen as the view comes near.
- A fort is not laid over the buildings of a place that is already there: it looks for clear ground close by,
  or is not laid.
- Earthworks are real ground, and painted water is dug in the same way, when the stroke ends. A star fort, a
  redoubt, a castle and a bastioned trace are set to one fixed section: the inside level, the rampart to its
  crest, the ditch to its floor, the covered way, and the glacis falling to the ground as it lies. A fort is
  level whatever the slope it stands on; a town's trace follows its ground. Ravelins stand in the ditch, and a
  gate is cut through at the level of the inside. A causeway, a quay and a mole are raised, and so is a road
  where it crosses marsh; a river, a pond, the sea, a ditch, a trench and a quarry are cut; a road is cut
  through a rise and banked over a dip, and a watermill on a narrow stream has its dam, so
  pieces stand on the bank and the ruler measures it. The stored relief is not changed, and the earthwork moves
  with its thing. A sheet that carries earthworks is drawn on finer ground; on a sheet more than about two
  kilometres wide a rampart is narrower than the ground can show sharply. On flat
  ground at the table's level the whole sheet rises by the depth of its deepest cut, so a moat is sunk.
- Close to, built things show what they are made of: setts on a street and a square, rutted earth on a road
  and a yard, flagstones in the Roman manner, each roof covering laid course by course, planked jetties, decks
  and crates, hewn stone, cloth awnings, leafy crowns, rows in a garden.
- **Culture** is what the place is built in: its plan, its houses and roofs, its great buildings, its fort,
  and how much of it farms. It is the first choice on **Town**, **Fortifications**, **Road**, **Building** and **Country**, since the rest of the page
  follows it, and is chosen from a list with a sign for each, grouped by age: every culture of every age is offered
  whatever the map's style, a place keeps its culture when the style changes, and each age has five. **Ancient**: **Roman** (a red-tiled grid in a rectangle, forum, basilica, temple, baths, a theatre,
  an aqueduct, fountains at the corners), **Tribal** (fenced steadings of round thatched houses and raised granaries,
  a great house by the clearing, a cattle kraal), **Persian** (buff mud-brick courts, domes and wind towers along
  blind alleys, a columned hall on its terrace, qanat shafts running in from the hills, pigeon towers),
  **Egyptian** (close rows of like flat-roofed houses in a rectangle, grain bins on the roofs, a temple behind its
  pylon with an avenue of sphinxes and a sacred lake, palms) and **Chinese** (avenues to the compass points, walled
  wards of grey-tiled courtyard houses, a walled hall, drum and bell towers, memorial arches over the streets, a pagoda). **Medieval**: **Gothic** (timber-framed houses under weathered tile and shingle on long plots along mud
  streets with their gutters, round a market and its cross, a church in
  every quarter facing east, a market hall, friaries, a cathedral in a city, a castle on the wall, suburbs along the roads
  out of its gates; a village has its moated manor and fishponds), **Rus'** (log houses in fenced yards with their stores, a
  timber kremlin with its churches in the middle of a palisaded town, plank streets, a church to every few streets,
  monasteries outside), **Byzantine** (red-tiled houses
  packed inside towered walls, an acropolis on the wall, a colonnaded main street, many small domed churches, a walled
  monastery, baths, a cistern, olive groves), **Saracen** (whitewashed flat-roofed courts
  packed along blind alleys, wind catchers on the roofs, a bazaar street of rugs and baskets, a great Friday mosque and quarter mosques turned to the qibla, a covered suq, a madrasa, khans by the
  gates, a madrasa with its founder's tomb, baths, a citadel on the wall, domed tombs outside the gates, palm gardens) and **Mongol** (felt tents in rings
  round the khan's great tent, carts and herds; a small place is a herding camp, a fort a laager of carts).
  **18th-century survey** and **Staff sheet**: **Continental** (tile and slate round a market
  square and its plague column, a spire, a palace with its parterre and avenue), **Northern** (grey timber and
  thatch along one street with long plots, well sweeps, a domed wooden church), **Ottoman** (hipped tile houses in
  walled gardens along winding lanes, a mosque to each quarter with a tomb by the great one, a covered bazaar,
  baths and a han under lead domes, cypress cemeteries outside the gates), **American** (white timber houses with
  porches on a grid of wide streets, a courthouse on its green, hitching rails at the stores) and **Japanese**
  (narrow shop-houses under dark tile in tight blocks, white storehouses, fire watchtowers, temples at the edge,
  stone lanterns at the shrine gate). **Modern**: **Continental** (an old tiled core, tenement courts and
  workers' rows, in some cities a ring boulevard along the crooked line where the walls stood, a tramway down its main streets, advertising
  columns, a war memorial, a school, a filling station, air-raid shelters, a cemetery), **Soviet** (blocks of flats on a wide main street, rows of barracks behind them and log houses at the
  edge, a plant on the railway as large as the town; a small place is a log village; plank boardwalks along earth streets, a collective farm with
  its barns, machine shed and tractors, a school, shelters), **North African** (white flat-roofed courts along blind alleys, mosques with square minarets, an arcaded street,
  a palm avenue out of town, white-domed marabouts in the country),
  **Pacific** (houses on stilts under palm thatch, rusted iron sheds, a meeting house, copra racks, canoes drawn up
  on the shore, a palm plantation in rows) and
  **Japanese** (dense blocks of dark tile and tin, a school with its yard, a bathhouse, fire watchtowers). A small or scattered place farms: crofts behind the houses,
  coops, sties, barns and ricks. A large, close-built one lives by trade, and the less it farms the fewer of
  these it has; in the Modern style a place counts as a town at half the **Houses** an older one needs. A
  walled town of any age grows suburbs of unequal length along up to three roads out of its gates, with an inn
  at the gate, and a few houses at some of its other gates; a bastioned one keeps its glacis clear and its suburbs
  begin beyond it. A Modern town spreads out along up to three of its roads. A medieval town of some size often
  has a castle, as most cities and about half the towns did, and nearly every Rus' town its kremlin; it stands on the
  wall of a walled town, or on the highest ground at the edge of an open one, its gate turned to the town, the
  market gathered at its foot and a street leading up to it. Castles differ by culture and seed: a
  Gothic one is a motte and bailey, a walled enclosure, a moated quadrangle round its court, a concentric castle or a
  spur castle along its ridge, with round, square or drum towers and a square or round keep; a Rus' kremlin is a
  palisade of timber towers round its churches; a Byzantine kastron an irregular wall of close square towers; a
  Saracen citadel a ring of great drum towers with a bent gate, its palace and mosque; a Japanese castle baileys nested
  in their moats round the keep. Fortresses of the other old cultures vary in their proportions, towers, gates and
  what stands inside.
- A Modern town stands on the railway. Laid beside a line that is there, it puts its station on it; laid
  alone, it lays a stretch of its own. It has a station square and a street to it, sidings and a goods shed,
  a water tower, factories with a gasholder and rows of workers' houses along the line, allotments, a sports
  ground, a graveyard and a school; a Soviet town a grain elevator, and a Soviet place of any size its
  collective farm; a Pacific place its plantation and copra shed. A Continental, Soviet or Japanese town of
  the Modern style has its plant beside the line as well: long halls under saw-tooth roofs, a power house with
  its chimneys and cooling towers, tanks, sidings run into the yard, a spoil heap, a fenced yard with a gate
  square and offices, and rows of workers' housing by the gate. A Soviet town has a culture palace and its
  park on the square where another has its church. A Modern village keeps its farms and gains
  a machine shed, a silo and a pump. A fort, a single building and a stretch of country take a Culture too.
- A place also has the surroundings of its culture. **Persian**: a walled garden cut in four by water, fed by a
  line of wells running uphill. **Ottoman**: a graveyard under cypresses outside the town and fountains in its
  streets. **North African**: a palm grove and cisterns. **Chinese** and **Tribal**: burial mounds. **Japanese**:
  a shrine in a grove of trees with its gate. **Roman**: tombs along the road out of a town.
- A town is roofed in one covering: about one house in seven differs, and a quarter of another culture has its
  own. So one Continental town is tile, another slate, a third thatch.
- Close to, every building shows its roof: gabled, hipped, half-hipped, mansard, double-ridged, vaulted, flat,
  domed or conical, in tile, pantile, dark tile, slate, thatch, palm thatch, shingle, grey board, lead, tin,
  painted iron, tar, mud, silt, lime or turf. A place fills itself with its trades (shops under awnings,
  bakery, tavern, cooper, wheelwright, potter with a kiln, weaver, fuller); a bastioned town has its
  barracks, parade, arsenal and magazine.
  A picked place also has **Built by** and **Adorned by**, under **Mix**: another culture, of any age, can raise its
  walls and roofs, or give it what rises above them, while the first still lays it out. Every culture adorns
  in its own way, on the great building and on the hall: Ottoman minarets and lead domes, a North African
  square minaret and white dome, Chinese gate towers and a tiered roof, a Japanese tiered tower and shrine gate,
  a Persian columned porch and corner towers, an American white porch and cupola, Pacific crossed gable ends
  and a bell frame, Northern and Soviet onion domes, a Continental lantern, an Egyptian pylon with obelisks,
  Roman columns, Tribal stones and posts. Mud and lime roofs stay flat and thatch never takes a dome, whoever
  builds. **Quarter** gives one part of the place, by **Its share**, to another culture to build and adorn.
- **Add mix…**, at the foot of the Culture list, makes a culture of your own: choose the **Culture** that
  lays it out, who it is **Built by** and **Adorned by**, a **Quarter** if it has one, give it a **Name**, and
  **Save mix**. It joins the Culture list under its name and is kept in the scenario, so everyone at the table
  has it; **Remove mix**, shown while it is chosen, takes it off.
  On a picked place that is already mixed, type a **Mix name** under **Mix** and **Keep mix** does the same.
- In a village the plots behind a row of houses share their boundaries and run back to one lane; at the top
  of **Houses** a street's front closes into rows, wall to wall. Above four fifths of **Houses** a town also builds
  behind its fronts, back houses across small yards as far as the middle of each block, and a house in a narrow block
  is built shallower to fit. A walled place laid against an older wall or a
  fort ends its wall on it, and a gate is opened between the two. A farm in the country is a long house alone, a house
  and barns round a yard, or a manor farm with its granary, dovecote, sties and fishpond. A wall keeps to the bank
  of water it meets. Under **Country**, **Fields** set to **Shares** lays boundaries of one width running out from
  the stroke, each as far as water, wood or a place. In the **Modern** style a town has its factory, gasholder
  and station, and its harbour has a steamer at a stone pier and dock sheds with cranes in place of the ship,
  warehouses and ropewalk. **Works** in the list of buildings adds a dock shed, a dock crane, a steamer, a hangar
  and an airstrip with its runway markings.
- **Name it**: a settlement or fort is lettered with its name beside it. Ticked, a box opens at the place
  for it, and **Enter** lays it; left off, the place is bare. A picked place's name is typed, changed or cleared
  in its **Name** box. The name moves and goes with its place.
- **Road**: pick a line of any age, drag its course and let go, or Shift+click its waypoints and click the
  last. Track, Lane, Street and Road belong to every age (water is painted, in the **Paint** tab); under the
  **Later** mark the Chaussée, lined by a tree every 9 m on either side; under **Modern** the **Highway** (a metalled
  motor road) and the **Railway**. Every line is offered on any map; roads carry pole lines on a Modern map. Trenches and wire are under **Fortifications**. With **Finds its way** the line takes the easiest path over the relief between
  waypoints. A road bridges the water it crosses from bank top to bank top, the deck as wide as the road: a track or lane,
  and any road of a timber-building culture (Northern, Rus', American, Japanese, Tribal, Mongol) before the modern age,
  crosses on timber, others on stone arches. A track fords a narrow stream. A street or lane drawn inside a settlement is part of its plan when it is laid.
  **Surface** gives a road earth, mud, sand, grass, gravel, cobbles, flags, planks or tar in place of what its kind and culture give it;
  planks lays its bridges in timber, cobbles, flags or tar in stone. A road runs from where you press to where you let go, even beside another road. Hold **Ctrl** as you
  start it, as you end it, or both, and that end joins the nearest road: on the dead end of a road of its kind it carries that road on as one road, and a way of another kind starts on that end.
- **Change → Block**: drag round a block inside a settlement and let go, or Shift+click its corners and click the
  first again. The settlement is laid again with houses round the block's edges, and its own streets and houses keep out
  of it; the rest of it is generated as before. Blocks show in brass while you draw or pick, never at the table.
  Pick a block and **Delete** takes it out, and the place is laid again.
- **Building**: choose any thing from the catalogue, of any age, by section, each with its picture and those of one age
  under its mark (**Ancient**, **Medieval and later** and so on), from a house or
  a well to a quay or an airstrip; the ancient ones include a round temple, mausoleum, triumphal arch,
  colonnade, amphitheatre and circus. **Find** above the list finds a building of any section by its name. A building leaves the
  list as a piece leaves Pieces: drag it onto the map and it is in your hand, its place marked under it, and stands where you let go
  (let go over the window and it is gone); or click it and then click the map. Hold **Shift** as you let go or click to keep placing;
  **Esc** lets it go. **Q / E** or the wheel turn it in the hand; beside a road it turns its front to the road and stands along its
  edge, and **Alt** leaves it as you hold it. A building that stands is moved the same way: drag it and it lifts off the map, let go
  and it is set down, **Esc** puts it back. With **Wheel turns the piece under the pointer** on in Settings, the wheel over a building
  turns it as it turns a piece, 10° a notch, **Ctrl** 2°, **Shift** ½°; off, the wheel zooms there and **Q / E** turn the picked one. Moving, turning or reshaping
  a building never changes how it looks. A quay, an airstrip and the other lines and
  grounds are dragged out to their length, and with **From** on **Corner** a building runs from one corner to the opposite one.
  **Q / E** and **= / −** turn and size the last one stood. The building just stood
  is picked: drag a side to move that side alone, a corner to move two, and in Pick choose **Wing** and drag out
  from a side to add a wing, which makes L, T and U shapes and courtyards. Inside a settlement it joins it, clearing what stood there, and
  stays when the place is laid again; elsewhere it stands alone, in the **Culture** chosen. **Arms → Bridge tower**
  stands across the deck of the bridge clicked, turned to its road, on a pier down to the water, the road running
  through its gate; it joins the bridge's road and stays when the road is laid again.
- **Change → Houses**: on **Fill**, drag over streets to front them with packed houses, in a place or along a road
  outside it; on **Thin**, drag over houses to take about half of them and leave gardens. It works on any
  settlement under the brush, none picked first, and both stay when the place is laid again.
- **Country**: drag the brush over the country and it settles what it passes, plot boundaries by **Plots** and
  farmsteads by **Buildings**, each farm joined to the nearest road by a track, with its barns, orchard, ricks
  and trees; hedges and ditches carry trees along them and stop at a settlement or fort. A stroke over country
  that is already settled takes the place of what lay under the brush; a kept part stays. The country is
  divided as its culture divides it: Continental hedged closes, Northern long fenced strips, American rail
  fences squared to the compass, Roman tracks and ditches on a square survey, small Tribal fields, Egyptian
  and Chinese plots between channels, Japanese paddy banks, a few shelter belts on Soviet collective land,
  and hardly a boundary in the Pacific or North Africa. **= / −** or **Ctrl+wheel** size
  the brush.
- **Change → Lamps**: a brush over the lamps of what is built. With **Lamps** on **Out** a stroke puts out the lamps it
  passes, on **Lit** it lights them again; rings near the brush show each lamp, brass when lit, grey when out,
  by day too. A part laid afresh comes back lit. **= / −** or **Ctrl+wheel** size the brush.
- **Change → Wealth**: a brush over houses. With **Wealth** on **Richer** a stroke makes the houses it passes one step
  richer, on **Poorer** one step poorer: a rich or a poor quarter, each house grown or shrunk as Pick's Wealth does it.
  The host and the lead umpires only.
- **Pick**: click a built thing, or anywhere inside a settlement, to pick it; what a click would take is outlined
  under the pointer. Click it again for one building with all that belongs to it (a temple with its avenue of sphinxes, a church with its yard and steeple, a house with its shed and garden), and once more for one part alone. On a map raised in 3D a click on a wall or a roof picks that building. A drag moves what is picked, **Delete** removes it, and **Again** lays the whole thing afresh another way; a part moved by hand stays.
  A picked settlement or fort shows its **Name** to retype.
  A picked settlement also shows its **Culture**, **Houses**, **Spread**, **Order**, **Ravaged** (the share of its homes damaged as
  its age did it: burned shells before guns, shelled and fallen houses with shell craters in the age of guns, rubble,
  gutted shells and bomb craters in the 1940s; the damage stays through laying again), **Walls** and **Plan**, and a star fort its **Bastions** and
  **Outworks**: change one and the place is laid again on the same seed, keeping what you moved or added.
  What a settlement is also shows there: **Lives on** (its living from the land; laid again too), **State** (**Peace** or **War**),
  **Held by** (the culture of the troops holding it) and their **Coat**; a picked building shows its own **Culture** and
  **Wealth** (**Poor**, **Middling**, **Rich**); a culture of its own redraws it, and its wealth dresses a house as its culture
  builds the rich or the poor (a town house or a cottage, a villa or a plain house), on its own plot; Storeys, Roof and
  Covering set by hand still win. A rich house also grows from its street front, as far as its neighbours, streets,
  water and its own yard leave room, and its garden fence becomes a wall; a poor one shrinks; its laid wealth gives back the
  size it was laid at. Each shows what the place was laid
  with until changed. State, Held by and Coat change nothing on the map yet. The host and the lead umpires set these;
  other umpires see them.
  **Q / E** turn what is picked, a whole place, one building or one part; **= / −** size a building or a part, a well, tree or shrine too.
  A picked building part shows its **Size X** (along its front) and **Size Y** (front to back) in metres, to set one alone.
  A picked building also shows its **Storeys**, **Roof** and **Covering**, to set by hand; the map and the raised house take them alike, and **As built** gives each back to its culture.
  A picked wall tower shows its **Shape**, any culture's (**Round**, **Tiled**, **Crenellated**, **Lead**, **Log**, **Pavilion**,
  **Platform**, **Blockhouse**), and its **Storeys**. A picked road shows its **Surface**; a picked bridge shows its **Surface** too, **Flags** for stone or **Planks** for timber,
  and **= / −** make its deck wider or narrower.
  **Keep** on a part holds it where it is when the place is laid again; whatever you move, turn, size or stand is
  kept already. **Keep** on a whole place holds all of it: **Again** and its settings go until you let it go.
  A picked place with a wall or palisade shows a ring at each corner of it: drag one and the wall follows.
  **Wall → Gate** then a click on the wall opens a gate there, and a click on a gate closes it; a gate where a
  street passes stays open. A road laid through a wall opens a gate where it passes. A wall changed by hand is kept, and the place is laid again inside it.
  **Alt+click** anywhere in the Terrain window's tools takes what is under the pointer: a built thing is picked,
  painted ground becomes the paint in hand.
- Nothing is built on water, marsh or a slope over thirty degrees. Each laying, move and removal is one undo.

### Umpires and zones

The **Zones** page holds the zones. **Split the board…** gives ground to one umpire; a zone takes its
umpire's colour. Once any zone exists, an umpire edits only the pieces inside their own zone, and
cannot drop or place one outside it. Host and leads are never limited by zones. The **Zones** button appears
once another umpire is in; the eye in the page's head shows or hides the zones on your screen.

### Views

- **3D** (F2) switches between the table in three dimensions and the map read flat from above.
- **Aa** (P) puts plates behind the labels pieces write beside themselves, so they read on a busy map; text on the
  piece itself is left alone.
- **Frame** (Home) shows the whole map.
- The **compass** shows north, as the scenario sets it; click it, or press **N**, to turn north-up.
- The **zoom** sits at the foot of the sidebar: **+** and **−** step in and out, and its slider dials, closer upward. The
  number under it is how much of the map the screen takes in from side to side, in the scenario's measure (2.4k is 2,400):
  click it and type a width for the same view every time, in 3D or 2D. Right-click the sidebar to hide it.

### Chat log

What people wrote, rolls, turns, who came and went and who changed what, in one stream with a find box. Write at
its foot (**/** puts the cursor there): pick who reads the line, **Everyone**, **Umpires** or one person, then
Enter. An umpire's line starts on **Umpires** and stays with the last of these picked. A player writes too unless **Write** is taken from them on their card; umpires read every line. **▸** on
the title bar opens the whole log: pick the kinds to show; **Who**, **Anyone**, a person or the **Picked piece**;
**When**, **All**, **This turn** or a past turn; or **Near view** for only what happened where the view looks.
Lines there carry the game time instead of the time of day. A line said or noted at a place has its time
underlined: click it and the view goes there. While the panel is shut its button counts the lines written
since. Talk, rolls and turns are kept in the save, and for the umpires who changed what over the last three turns:
open the game again, or join again, and each person
has back the lines they were sent.

Once a player is at the table or a piece is worn, the same list offers the piece you wear, or the one piece you
have picked, and the log's kinds add **Speech** and **Hotline**: **Whisper as**, **Say as** and
**Shout as** it reach the pieces within about 2, 15 and 60 metres by the map's scale, with a bubble over the
speaker; a player reads the line only when their body heard it (their right **Speak**). A whisper never
passes a wall or a floor; inside a building a say reaches its own storey and goes out only through an open door,
and a shout passes walls and floors at half its reach; a say or shout from outside comes in the same way. With a
second piece picked (an umpire picks two, the first picked speaks) **Whisper to** it reaches that piece alone,
and the line names it. For umpires,
**Hotline to** a piece reaches only the player wearing it and the umpires ticked under **Directed by** on the
piece's **Options** page (the host and leads tick them), unseen by the other umpires, and **Note here** pins
a line to the spot the view looks at. The console of scripts is separate (Menu → Scripting).

### Places

**Places**, under **Pieces** on the left, lists where things are, for umpires only: each map sheet, the built
things on it that have a name, the pieces that are buildings, and your own pins; a building or pin stands under
the town it is in. Beside each place are the players whose body stands there now, or how many. **Find** narrows
the list.

- Click a place to bring the camera there.
- **Place here** pins the spot the camera looks at under a name, with the view as it is.
- Right-click a place: **Send ‹player› here** or **Send everyone here** moves their bodies there; a pin also has
  **Rename** and **Forget**.

Pins are kept in the save and never sent to players or observers.

### Turns and the clock

**Next turn ▸** moves the clock on by the turn's length and keeps a snapshot; nothing else ends a turn. Pick a past
turn under **History** to look back (read only); pick it again to return.

Click the clock for the **Clock** panel:

- **Turn** and **Name:** the turn's number, and a name for the turn in play, kept beside it in History.
- **Time:** type a date and time, day first (`22 July 1812 06:00` or `22/07/1812 06:00`; `15 March 44 BC` before year 1;
  `1812-07-22 06:00` works too) or a time of day to jump there, or pick a day on the calendar beside it: a day click jumps
  there at the time of day typed under the month. Click the month's name for the year's months, then the title again for
  years, decades, centuries and millennia; a pick zooms back in.
- **Step:** ‹ and › move the time back or on by that much and end no turn; **…** changes the steps.
- **Each turn:** how long a turn lasts, in seconds, minutes, hours or days, or **none**: Next turn then only counts
  the turn.
- **Flow:** the clock runs by itself at ×1, ×10, ×60 or ×600 game seconds a second, or at a typed rate, until
  paused; ▶ and ❚❚ beside the clock do the same. The host and leads set it running, any umpire pauses it, and a
  game opens paused.
- **Timers:** a name and when it is due: a time of day (`14:00`), a date and time, or a span from now (`2 h`,
  `90 min`). The next one due shows beside the clock, and the top line and the Chat log say when the time passes it.
  The eye shows a timer to the players too.

A place can keep a clock of its own: right-click a map sheet, a built place or a building in **Places** → **Clock
apart** (the host and leads). Its row then shows its time; the clock on the top bar and the Clock panel follow the
place you look at, a player's the place their body stands in, and the light with them; where places lie inside
one another the innermost with a clock counts. A clock apart starts with a turn length of none, so Next turn
leaves it be until it is given one. **Take the table's time** and **Give the table this time** bring the two
together again, and unticking **Clock apart** returns the place to the table's clock.

The game's calendar is chosen in the scenario's properties, under **Game**: Gregorian, Julian, or one a pack brings.

### The scenario

The scenario's name in the top bar, or **Menu → Scenario properties…**, opens its properties: **Game** (clock,
password and pointers, the global script), **Briefing**, **Map** (distances, north, grid), **Ground** (style, snow line,
contours, raised buildings and lamps), **Light**, and **Surroundings** (backdrop, the table under the map, wind).

- **Briefing:** the situation you play from. Leads write it here and every umpire reads it here; **Read it…** opens it in a
  window of its own, with find. Observers never see it.
- **Light** and **Surroundings:** presets and sliders, or **Follow the game clock** for dawn, day and dusk, the sun rising
  in the east and setting in the west. Under it, **Daylight** says when: type **Sunrise** and **Sunset** (as 05:30),
  or pick **Latitude and date** and give the **Latitude** (north above zero), and the game's date sets how long the
  day is, how high the noon sun stands and whether it passes to the south or the north; **From** and **Height** place the sun (click or drag the rose, Shift: 1°), and a
  low sun from one side brings out hills, which cast **Shadows** with the pieces; a backdrop past
  the table's edge (a room, a garden, a coast, open country, a sky by day, at sundown or at night, a solid colour or
  your own panorama; a sky sets its light; a **Painted sky**, plain or with blocky stars, northern lights or true stars (a darker night that the moon's light lifts), is drawn by the light, and with **Follow the game clock** it turns through dawn, day, dusk and night, the sun, moon and stars keeping to the **Daylight** you set); the table under the map, which grows to hold what is on it, from paper to
  black or see-through, which leaves the sheets and pieces over the backdrop alone.
- **North:** for a map drawn turned, drag the rose until its N points where north is on the map, or turn it with
  Q and E (Shift: 1°). The compass, bearings, the wind, the sun and the sighting buttons follow it.
- **Grid:** squares or hexes over the table, in thin lines over the ground, the relief and what is built on it. With **Pieces snap to the cells** ticked, a piece set down by hand lands on the centre of the nearest cell (the smaller cells when squares are divided); a group keeps its shape. Hexes have pointed tops and sit in rows; **Top → Flat** stands them in columns, as on most printed hex maps. To lay the grid on a printed map, measure one printed hex across its flats, type that as **Across**, and move the map sheet in the **Map** page until a printed hex sits on a grid hex.
- **Ground:** the style, contour lines, snow line and lamps at night of [painted ground](umpire-guide.md#relief).
- **Wind:** where it blows from and how strong. Smoke drifts with it.

## Play by post

- Close the game any time; host it again to go on. The password and the people let in stay.
- **To hand it over:** leave the table, **Export…** the scenario from its card and set **Saves** to
  **The save on the table** (or **Every save**). The other umpire resumes where you left off.
- **A turn went wrong:** **History** → the turn → **Load the end of turn N…** (host). The table goes back for
  everyone and play goes on in a new save beside the old one, which stays as it is.

## If something goes wrong

| Problem | Do |
|---|---|
| Someone cannot connect | Check password, address and UDP port (the port: **Settings → Network**). "LAN only" at the top right, or "not open" in **Invite**: the router kept the port shut. |
| A piece is a grey square | Its picture is still coming from the host, or that PC lacks the pack. |
| A co-umpire's table looks wrong | They leave and rejoin; the table is sent again. |
| **NOT SAVED** in the top bar | The Chat log says why (disk full, folder gone). It clears once saving works. Disk full: **Settings → Storage** on the title screen clears what imports and joins downloaded. |
| The card says **Save damaged** | **Resume** continues from the newest copy; the damaged file is kept beside it. |
| You deleted something | **Scenarios → Trash** or **Piece studio → Trash**: thirty days to **Restore**. |
| The host's PC is gone | An umpire who was there: **Mirrored games** → **Host from the copy**. |
| A panel is off screen | **Settings → Interface → Put the panels back**. |
| The table stutters on a big map | **Settings → Display**: lower Render scale; **Show the frame rate** puts frames a second in the top bar. **Settings → Graphics**: lower Smooth edges and Map pictures, or set **Detail distance** to **Low**. |
| Far pieces or buildings look plain on a strong PC | **Settings → Graphics → Detail distance**: **High** or **Everything** keeps their detail farther from the view. The rows under it set each alone: **Piece detail** for 3D models and flat pieces, **Lettering reach**, **Raised reach**, **Building detail** and **Lamp reach**. |
| The app closed and says **The graphics driver stopped** | Update the graphics card's driver. If it happens again, **Restart through Direct3D 12** on that page (or **Settings → Display → Draw through**). On a laptop, power from the wall and a **Frame limit** keep the card cooler. |
| Text and buttons are too small | **Settings → Interface → Interface size** sets them larger or smaller. The interface is sharpest at 100%; it doubles by itself on a 4K screen and follows Windows' own display scale. |
| Colours are hard to tell apart | Umpires' colours are chosen for colour-blind eyes. For maps and pieces, Windows has **Settings → Accessibility → Colour filters**. |
