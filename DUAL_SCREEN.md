# Two screens (AYN Thor)

On Android devices with a second screen, such as the **AYN Thor**, Simitone puts the lot on the main (top) screen
and the lot's controls on the second (bottom) screen. On a phone with one screen nothing changes.

This is the first version. It needs testing on a Thor, and `simitone.log` says what happened (see below).

## What this branch includes

`engine/dual-screen` is the AYN Thor build: the Android port (`engine/android`) with these merged in:
- the controller port (`engine/controller-support`);
- remesh packs (`prog/meshreplace`);
- the TS1 sound fixes (`fix/sound-fixes`);
- sinks cut into counters in 3D (`fix/sink-basins`);
- doors in 3D walls following the 2D rule (`fix/door-cutaway`);
- fast-forward while the household is away (`fix/auto-fast-forward`);
- travel to the expansion packs' lots (`fix/expansion-travel`);
- upstream's `simitone-forked` as of 12 November 2026 (the catalog index and whole-catalog search among it).

Each has a FreeSO side on `simitone/dual-screen`. The code is the same as the local Android combo build, plus the two
screens and the bottom screen's window and drawing.

## Using it

1. Open Simitone on the **top** screen. In AYN's launcher you can long-press Simitone and set *Screen Launch* to
   *Top Screen*. Simitone only uses a second screen that's no bigger than the one it's on (unless the screens are
   swapped: see **Swap screens and TV mode** below).
2. On a lot, the bottom screen shows the same frame in every mode, and nothing in it moves, opens or closes:
   - along the top: the money, and the clock with its four speed buttons (1, 2, 3, pause) always out. One tap picks
     a speed.
   - down the right: the floor (up, its name, down), then the four wall views, each a button of its own, the one in
     use lit: walls down, cut away, walls up, roof. Choosing a floor (here, or with the D-pad) stops the camera
     following the Sim, so it stays on that floor; R3 follows them again. In direct control the view still moves to
     the Sim's floor when they take the stairs.
   - in live mode, down the left: the controlled Sim's pages, by the icons the main panel uses for them: **Needs**
     (two columns, as in the original game), **Job**, **Personality**, **Relationships** and **Inventory**. Tap one
     to show it, or turn the pages with the controller's LT and RT. The pages are laid out for this screen: the
     job's skills and the personality in a grid, and relationships and the inventory as a grid of three rows beside
     their filter buttons, scrolling sideways.
   - after the Sim's pages, a sixth: the **Lot plan** (the build catalog's icon for the house). It shows the floor
     the top screen is on: its walls as lines (fences fainter, and the walls of the floor below fainter still),
     its floors as a faint fill, every Sim as a dot (the one you control in the selection's yellow, the family in
     the panels' green, anyone else white; a Sim on another floor is faint), and a yellow frame round the part of
     the lot the top screen shows. The plan is turned as the camera is and drawn as the same diamond, so up on the
     plan is up on the top screen, and the frame is upright. Touch the plan, or slide along it, and the camera goes
     there. It follows the floor buttons, the camera's turns and what's built. With the 3D camera there's no frame,
     only a cross where the camera looks.
   - in live mode, in the middle: the family, then the page under a title bar saying whose it is, then the Sim's
     actions (the running one large, then the queued ones; tap one to cancel it). Tap a Sim to control them; the one
     you control is ringed. Under each portrait an arc shows that Sim's mood, filled and coloured as the needs' bars
     are, and an orange **!** at its corner shows when one of their needs (other than Room) is at -70 or lower, so
     the whole household can be read without switching Sims.
   - in buy and build mode: the catalog. Its categories run along the top (buy: seating, surfaces, appliances and
     so on; build: walls, floors and roofs; outdoors; doors, windows and more), the open one lit. Under them, the
     category's kinds of item, then its items, in two rows: drag them sideways to scroll. Tap an item to buy it
     (or take the build tool), then place it on the lot on the top screen, at the circle in the middle.
     The picked item's name and price show under the items, with **Back** to go back to the kinds of item, and
     under them its description and what it does for your Sims' needs. With an object picked up off the lot, it
     shows the object's name and what it sells for, with **Sell** and **Put back**; anything in hand can be put back
     from here, and turned: the two round turn buttons (the top screen's own) are beside **Put back**, so a thumb
     on the bottom screen turns the object while the other places it. The top screen's own catalog and info panels
     stay hidden in buy and build mode, so nothing covers the spot where the item goes.

     With a build tool out, **Put away** puts it down (as B does), and the tool's two switches are beside it. For
     floors and wallpaper they're **Whole room** and **Erase**; walls have **Room** (a whole rectangle of walls) and
     **Erase**; raising and lowering the ground has **Fine** and **Smooth**; levelling it has **Smooth**; grass has
     **Gentle** and **Bare earth**; water and pools have only **Erase**; roofs have none. They're what the
     controller's held X and Y and a keyboard's Shift and Ctrl do (the top screen's hints for X and Y use the same
     names), but a tap turns one on (green) and it stays on until it's tapped again, the tool is put away or
     another is taken, so nothing has to be held while the lot is worked on. With **Whole room** on, the room the
     cursor is over is the one shown and filled. If the second screen goes away, they turn off.

     **Search**: the magnifier after the categories searches every item for the mode, as you type. The search box
     takes the categories' place, and a keyboard takes the place of the item info, the mode buttons and the wall
     views (the screen's whole width, so its keys are as wide as they can be): tap the
     keys, or use the controller as on the top screen's keyboard (D-pad to move, A to type, B to delete, Y space, X
     shift, Start or Done to put it away). Each result says which category it's from. Picking one puts the keyboard
     away so you can place it; tap the search box to type again, its x to clear it, and **Close** (or a category)
     to end the search.
   - in options mode: **Save**, **Neighborhood**, **Quit**, **Settings** and **Free Will**, the main panel's own
     buttons, in a row under a title bar. Save says **Saved** when it has; Free Will says whether it's on. What the
     others open is the game's own: the settings open on the top screen, and the question before leaving is asked
     on the bottom one, as the lot's questions are (see below). Under
     them, **Controls** lists the controller's buttons, a mode at a time (**Any mode**, **Live**, **Buy and
     build**), drawn as the top screen's button hints are, for the controller in use. Beside its **Back** is a
     switch for those hints: with the list here they can be turned **Off**, which leaves the top screen to the lot
     (messages, the name of what the controller is on, and the hints of a menu that's open there, a Sim's choices
     or the modes, still show). While a dialog is open on the top screen, these buttons wait for it.
   - **Live**, **Buy**, **Build** and **Options** along the bottom. Each shows its part here. Tap the lit one again
     to go back to Live. In live mode, Live goes back to the needs. The top screen's panel stays closed in every
     mode, however it was opened, so the top screen shows just the lot.
3. The top screen leaves out its own clock, money, cutaway, mode buttons, Sim panels, catalog and action queue
   while the bottom screen shows them. Its touch buttons for placing objects and using build tools (rotate, the
   tool buttons) hide while the controller is in use, and come back when you touch the top screen.
   Pie menus and the keyboard stay on the top screen.
4. **Messages and questions.** On a lot, what the game has to say or ask (a message with OK, a question with Yes
   and No, or Yes, No and Cancel, the ones before quitting and before going back to the neighbourhood among them)
   shows on the bottom screen, and the lot stays in view. It's the game's own dialog (its stripes, title bar,
   picture and buttons), a little smaller and as wide as that screen, and three buttons still fit in a row. Tap
   an answer, or use the controller exactly as before: it's on the dialog's buttons at once, A presses and B is No
   or Cancel, with the outline drawn on the bottom screen. Nothing else on the bottom screen can be tapped until
   it's answered. Meanwhile a small marker at the top of the top screen (the dialogs' title bar, with the
   dialog's title) says there's something to read or answer on the other screen; the lot takes no input until
   then, as with any dialog, and a question that stops the game's clock still does. If the second screen goes away
   while one waits (turned off, or unplugged), the dialog moves to the top screen as it is. These stay on the top
   screen: a message too long for the bottom screen, anything typed into (a name), the settings, the phone
   book, clothes and pets, and the map for going out; and everything outside a lot.
5. The Thor's built-in controls work the lot on the top screen, as with any controller (the controller port,
   `engine/controller-support`, is merged in; its controls are listed in `UILotControlPadHelper`). What they
   change shows on the bottom screen too: the mode (Select), the speed (D-pad left/right), the walls (L3) and the
   Sim (LB/RB). Holding Select opens the mode menu on the top screen. In buy and build mode the controller uses the
   bottom screen's catalog: LT moves the controller between the lot and the catalog, where its focus is outlined;
   the D-pad moves over the kinds of item, then over the items (left/right along the rows, up/down between them);
   A opens a kind or picks an item, which puts it in hand on the lot; B goes back to the kinds of item, then to the
   lot; RT opens the next category; Y searches (B ends the search). The highlighted item's name and price show
   under the items. In live mode LT and RT turn the bottom screen's pages (needs, job, personality, relationships,
   inventory, lot plan), and **Y** moves the controller to the bottom screen's controls, starting on the Sim's actions (or
   the page's button, with none queued). There the D-pad moves between everything on the bottom screen (the speed,
   floor and wall buttons, the family, the pages' buttons, what's on the page, the actions and the mode buttons),
   outlined, and A presses it: on the actions, left and right move along them and A cancels one. LT and RT still
   turn the pages and LB and RB still switch Sims. B (or Y) goes back to the lot. In options mode the controller
   is on the bottom screen throughout: the D-pad moves, A presses, and B goes back from the list of buttons, then
   to live mode (the sticks still move the camera). Touching the bottom screen doesn't take the controls away
   from the game: its window can't take the focus.
6. In the neighbourhood, the top screen shows just the map, and the bottom screen its name, its buttons in a row
   (**Create a family**, **Options**, **Back to the neighborhood** and the other neighbourhoods: Downtown,
   Vacation Island, Studio Town, Magic Town) and, under them, a list of its houses: each with its picture, its
   name or address, and the family that lives there with what they're worth (or **For sale** and its price, or
   **Community lot**). Families come first; while a family is moving in, the lots for sale do. Drag the list to
   scroll it. Pick a house on the map or tap it in the list, and its panel opens on the bottom screen (Enter Lot
   or Move In, and More for evicting), with the house in the middle of the map. The list and the map keep to the
   same house: the one under the pointer or the pad on the map lights up in the list and scrolls into view, and
   the one the pad is on in the list opens up on the map. With the pad, down from the map's lowest house goes to
   the buttons, and down again to the list.
7. In Create a Family, the top screen shows just the lot and the Sims, and the bottom screen each step's panel,
   with **Back** and **Accept** (**Move in**, **Done**) under it:
   - choosing a family: the families (tap one to pick it), with **New family** and **Delete** beside them;
   - a new family: its last name along the top and its Sims along the bottom (+ adds one; tap one to edit or
     delete them), the family standing in the house on the top screen;
   - making a Sim: the Sim's panel (name, gender, age, skin, personality, bio). The head and body carousels stay
     on the top screen, in the 3D view.
   They slide in and out on the bottom screen as they do on the top one. Tap a name or the bio, on either screen,
   and a keyboard comes up on the bottom screen to type it (on Android there was no keyboard for touch before).
8. With the controller, the two screens are one: down from the top screen's lowest house, or from the Sims, carries
   on to the bottom screen's buttons and panels, and up comes back, with the focus outlined on whichever screen it
   is on. A text box on the bottom screen brings up its keyboard for the pad too (A types, B deletes, Y space,
   X shift, Start done); one on the top screen uses the top screen's pad keyboard, as before.
9. Away from a lot, the neighbourhood and Create a Family, the bottom screen shows Simitone's logo.

Behind all of these is Simitone's loading background, dimmed, so the two screens look like one game.

### Sizes

Everything tapped is at least 60 UI units on each side: 7 mm on the Thor's bottom screen (1240 x 1080 at 3.92 inches is
0.117 mm to the unit), and more on any larger screen. Where a picture is smaller than that (the speed buttons, the
wall views, the pages' icons, a queued action), its touch area is 60 all the same. `DualLayout` holds every position
and touch area, and `LiveTouchAreas`, `OptionsTouchAreas` and `CardTouchAreas` list them so they can be checked at
any screen size for overlaps and for anything too small or off the screen. Two things fall short:

- the search keyboard's keys are 64 wide but 49 high on the Thor (5.7 mm): the two rows of results above it leave it
  that much;
- with more than six actions waiting behind the running one, the waiting ones close up to fit the row.

Text on the controls' screen that points at the game's screen says "the other screen", not "the top screen": with
the screens swapped or the game on a TV it isn't the top one, and the game can't tell which it is. The second
screen's own words are in one file, `DualText`; the needs' names come from the game's string tables, and the pages',
categories' and floors' names from the main panel's lists, as the main screen has them.

**Options > Second Screen** (Graphics tab, only on devices with a second screen) turns it off and back on without
a restart. Off, the bottom screen goes back to whatever was there, and the controls return to the top screen (in
options mode, the top screen's own Options panel opens).

## Swap screens and TV mode

**Options > Swap Screens** (Graphics tab, under Second Screen) puts the game on the other screen and the controls
on the device's own:
- on the Thor, the lot on the bottom screen and the controls on the top one;
- on a phone with a TV or monitor plugged in (USB-C or HDMI), the lot on the TV and the controls on the phone:
  **TV mode**. Use a controller for the lot; the phone's screen is the controls, held sideways.

It swaps at once, in the middle of a game, and back again when turned off. Plugging a TV in while it's on puts the
game there; unplugging it brings the game back to the device's screen, with the controls on it, as on any phone. The
game is laid out again for the other screen's shape, as when a desktop window is resized: on the Thor's bottom screen
it's narrower (1240x1080), so wide dialogs have less room. A TV gets the game at the device's screen height (1080 on
the Thor and most phones), scaled to fit, so a 4K TV doesn't make the phone draw at 4K. A TV has no touch: use the
controller, and the phone's screen for the controls. The controls stay where the controller reaches them (Y in live
mode), but with the controller the second screen still counts as *below* the game, even on the Thor swapped, where
it's above.

How it works: the game never moves. Simitone's activity stays on the device's screen, so the controller's buttons
always reach it, but `SecondScreenHost` resizes its view to the other display's shape (at the device's screen
height, so the UI keeps its size) and covers it with a layer for the controls. After each frame, the game's finished
image is copied into a texture (in the game's own OpenGL context, putting its texture and framebuffer bindings back)
and drawn on the window on the other display, which would otherwise show the controls; that window's touches go to
the game's view, rescaled. The game takes the new size as MonoGame's resize: its buffer size is set to the view's
before the view changes, so it isn't letterboxed. The log says `screens swapped: the game at WxH on display N`,
`copying the game's frames`, `first game frame on the other display`, and `screens back the usual way round`.

This needs testing on a Thor and with a phone and a TV. If the other display stays black or shows the controls
while swapped, the log says why (for example `copying the game's frame failed`).

## If it doesn't work

Every display and every step goes to `Download/Simitone/simitone.log`, on lines starting `second screen:`:

- one line per display: size, density, refresh rate, state, flags, and which one Simitone is on;
- the window: `window on display N (WxH), as a presentation`, or as an activity (see below), or why not;
- `surface WxH`, `drawing with a context sharing the game's`, and `first image shown`;
- `system bars left/top/right/bottom`: any bars Android keeps on the second screen (the Thor's bottom screen has its
  own navigation bar). Simitone asks to hide them and keeps its drawing clear of any that stay;
- from the game: `second screen: 1240x1080 px, UI scale 1.93` and `showing the controls`.

The window on the second screen is a **Presentation**, a dialog of Simitone's activity shown on the other display, as
the dual-screen emulators use. If Android won't put one there, Simitone opens a small activity on that display
instead. An empty file named `secondscreen-activity` in Download/Simitone makes it always use the activity.

If drawing fails, the log says why, the second screen is left alone until Simitone restarts, and the controls go
back to the top screen.

### Checking the layouts on a desktop

The desktop builds (Windows, Linux, macOS) can show the controls' screen without a second screen. Start the game
with `-dualpreview`, and it draws what it would put on the Thor's bottom screen (1240 x 1080) over the bottom right
corner of its own window; `-dualpreview=1024x768` (any width x height from 320 to 4096) is another size of screen.
The panel is the device's own, at the device's size and scale, only shown smaller, and the main screen leaves its
controls out as it does on the device.

- The mouse is the finger: a press that starts on the controls is a touch there, wherever it's dragged, and the
  game underneath doesn't see it. While the mouse is over the controls the game is shown a mouse that has left its
  window: nothing is under it, the lot doesn't scroll, and the wheel doesn't zoom. A press that starts on the game
  (any button) stays the game's, wherever it's dragged.
- **F9** makes the controls large in the middle of the window, then hides them, then brings them back to the corner.
- A controller works as on the device: it's the game's, and reaches the controls with **Y**. Its on-screen pointer
  can't touch the controls (it can't cross to another screen there either).
- Options > Second Screen turns it off and on as on the device. Swap Screens does nothing here.

It shows the layouts and what each control does; it doesn't show how a fingertip covers them, or the Thor's
second display, its touch screen and its Android window, which only the device can.

### Testing on a phone

Developer options > **Simulate secondary displays** adds a second display that floats over the phone's screen. Or,
to match the Thor's bottom screen:

    adb shell settings put global overlay_display_devices 1240x1080/420

That shows the drawing and layout, but simulated displays don't take touches. To remove it:

    adb shell settings put global overlay_display_devices null

## How it works

- `Simitone.Client/UI/DualScreen`:
  - `SecondScreen` holds the second-screen state. It works with any platform host (`ISecondScreenHost`): the host
    finds the screen, passes on its touches and shows its images.
  - `UISecondScreen` is everything on the second screen. It's one of FreeSO's `UIExternalContainer`s, so the UI
    layer updates it with its own input and draws it into its own texture. It redraws at up to 30 frames a second,
    and at once on a touch.
  - `UIDualDeck` is the lot's controls. It reuses Simitone's own controls: the clock (`UIClockPanel.Pin` keeps its
    speed buttons out), money, Sim buttons, needs bars, the main panel's page icons, the cutaway panel's wall
    pictures and the mode icons. The UI scale is the phones': the short side is about 560 UI pixels, 1.93 on the
    Thor.
  - `DualLayout` is where everything on the deck goes, for any screen size: geometry only, with no game state.
  - The Sim's pages are the main panel's own (`UIJobSubpanel` and the rest). Given an area (`UISubpanel.Area`), each
    lays itself out for it in place of the main screen's strip; on the main screen they're as before, apart from
    the skills' and personality's third column, which now closes up on a narrow screen where it was cut off.
  - `UIDualChrome` is the look: the background (`UIDualBackground`), the panels' bands, the title bar (the dialogs'
    gradient and title colour) and the logo. `DualText` is the wording.
  - `UISimitoneFrontend` hides the top screen's copies while the second screen is active.
  - `UIDualNeighbourhood` is the neighbourhood's: its buttons press the map's own (`UINeighbourhoodSwitcher`, hidden on
    the top screen), and the house panel (`UIHouseSelectPanel`) is laid out for the bottom screen and opened there.
    Its list of houses is a `UITouchScroll` over the map's `HouseButtons` (made again when the map changes
    neighbourhood, a move in starts or ends, or a house gains or loses its family: an eviction leaves the map as
    it is); a row picks its house with the map's own `SelectHouse`. It reads where the pad's focus is from the
    neighbourhood's pad navigator each update (`TS1GameScreen.NeighPadFocus`), and it opens the map's house for
    the row the pad is on with the house button's `SetPadHover`.
  - `UIDualCAS` is Create a Family's: it takes the families, family and Sim panels (`UIFamiliesCASPanel`,
    `UIFamilyCASPanel`, `UISimCASPanel`) from the top screen while it shows, the first two laid out for the bottom
    screen (`SetLayout`) and scaled to fit, and its Back and Accept press the top screen's.
  - In live mode, `UIDualDeck` is a pad scope of its own: `UILotControlPadHelper` runs its navigator while the pad is
    there (Y), its page buttons are pad targets, and its action queue is one target that moves along the actions.
  - `UIDualPlan` is the lot plan's page, the deck's own (the last of its pages, after the main panel's).
    `DualPlan` is its arithmetic and its picture, free of game state: the game's four views
    (`WorldSpace.GetScreenFromTile`, without its zoom) fitted to the page, and the plan drawn into memory from
    the floor's walls and floors (`VMArchitecture.Walls` and `Floors`; a tile cut by a slanted wall keeps its two
    floors with the wall). `UIDualPlan` makes a texture of it, again when the floor, the turn or what's built
    changes (it looks at what's built every 20 updates, and not at all while hidden), and draws the Sims and the
    camera's frame over it each time. With the 2D camera, `CenterTile` is the ground under the middle of the
    screen, and what's seen there on an upper floor or raised ground is a place further down it (`Rise`: the
    height, 2.95 a floor plus the ground's, as `GetScreenFromTile` draws it): the frame is round that place, and
    a touch sets `CenterTile` to the touched place less the same, and lets go of a followed Sim.
  - `DualPreviewHost` is the desktop's stand-in for the second screen (`-dualpreview`): an `ISecondScreenHost` that
    draws the controls' image over the frame in `Present`, and shares the mouse out each update in a
    `GameThread.NextUpdate` callback, which runs after the mouse is read and before the UI's update.
  - `UIDualOptions` is options mode's part: the main panel's own options (`UIMainPanel.OptionFuncs`) and the list
    of the controller's buttons (the words in `DualText.ControlLines`, the glyphs from `PadDraw`). The pad helper
    runs the deck's navigator for as long as the mode lasts.
  - The build tools' switches set `UILotControl.LatchedModifiers`, which the lot adds to whatever the pad, the
    keyboard or the top screen's touch buttons hold for the tool. For that, FreeSO's `UIFloorPainter` makes its
    room fill for where the cursor is now (it used to keep the room Shift first went down on), and says whether
    its floor can fill a room at all (`FillsRooms`: not water or pools).
  - `DualMessages.Show` is where a lot's messages and questions go (the simulation's, from `UILotControl`, and the
    quit and save questions, from `TS1GameScreen`). With a second screen showing a lot's controls it builds the
    game's own `UIMobileAlert` for that screen (`UIMobileDialog.HostSize`: the alert laid out for a size other than
    the game screen's) and adds it to `UIDualMessages`, the layer over the second screen's content, at 0.8 of its
    size. `UIDualMessageMarker` is the top screen's side: a modal dialog that draws only the marker, so everything
    that holds for a dialog still does, and whose pad targets are the alert's buttons (`IPadScopeRoots`), so the
    dialog navigator works them and the outline is drawn on the second screen. An alert that doesn't fit, or has a
    text box, is shown on the game's screen as before; one whose second screen goes is moved there
    (`UIMobileDialog.Rehost`).
  - `UIDualKeyboard` is the bottom screen's keyboard (catalog search, names): the pad keyboard's layout without the
    number row, for touch and the pad.
  - The pad moves between the screens through two hooks in FreeSO's `UIFocusNavigator` (`ToNavSpace` and
    `DrawsHere`): for choosing where a direction goes, the bottom screen's elements count as below the top screen,
    and an outline on the bottom screen is drawn there.
- `Simitone.Android/SecondScreenHost.cs`:
  - It watches the displays. It shows the window, which can't take the focus, so the built-in controls and keys stay
    with the game, and it queues the window's touches for the game thread.
  - After each frame, on the game thread, it makes a small second OpenGL context current on the second screen's
    surface. That context shares the game's textures, so it can draw the texture over the surface and swap. Then
    the game's context is made current again. The game's own GL state is never touched (apart from the frame copy
    while swapped, which puts it back), and the second screen doesn't wait for its display's refresh.
  - Swapped, it does the same for two surfaces: the game's copied frame on the other display, and the controls on
    the layer over the game's view (see **Swap screens and TV mode**).
- **Options > Second Screen** is `DualScreen` in `config.ini` (on by default); **Swap Screens** is `DualScreenSwap`
  (off by default); the Controls page's hints switch is `DualScreenHints` (on by default).

`Simitone.Android/tools/second_screen_check.py` runs the same drawing sequence with Mesa's GLES 3 (surfaceless EGL,
so no screen is needed): `python3 -I second_screen_check.py`. It finds the game context's config by its ID, makes a
context sharing it, and draws a texture from the first context with these shaders and this quad. It checks the
image's top lands at the top, and that the first context is current again afterwards. `swap_check.py` does the same
for swapped screens: it copies a frame out of the first context's own surface (first with `glCopyTexImage2D`, then
`glCopyTexSubImage2D`) and draws it on a surface twice the size, checking the frame's top lands at the top and that
the first context's texture and framebuffer bindings are as they were.

## Not yet

- Swapping the screens and TV mode haven't been tried on a device yet (see above).
- With the screens swapped on the Thor, the controller still counts the controls as below the game.
- Pie menus, the larger dialogs (settings, the phone book, clothes, typing a name) and the top screen's keyboard
  stay with the game's screen. Away from a lot (the neighbourhood, Create a Family), every dialog still does.
