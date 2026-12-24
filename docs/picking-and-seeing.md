# Picking and seeing: a plan

*Written 19 November 2026, for release 0.2.0 (release-0.2.0.md, "The way to 0.2.0", step 2). For the owner's approval
before any of it is built.*

## What's agreed

From vision.md, "Seeing inside and behind", and the owner's order of 18 November 2026:

- **Section boxes,** dragged in the view, with the cut faces filled and hatched, as section planes are now.
- **Focus:** the selection solid, everything else ghosted (translucent, with outlines).
- **Exploded views** of models with several bodies.

The roadmap held the last two back (step 8): "they wait for models of several bodies (one item a body would break
C17's 'an index picked is Kerf's index', which selectors depend on)". That wait is over in one sense. Since #106 and
#130, a list (or a group whose shape is a list) is shown as several scene items, one per node, each keeping Kerf's
numbering. It isn't over in the other: one result that is several solids, such as a line pattern or a split kept both
ways, is one Kerf part and one scene item.

## What a body is

**A body is a scene item:** one shape the view shows, with its own node. A list of parts shows one body per item, a
plate and its pattern shown together are two. Several solids inside one result are one body.

- *Why:* every face, edge and vertex the maker picks still carries Kerf's index in its own result (C17), so selectors
  from picks keep working, in a focused or exploded view as anywhere.
- *What it costs:* a pattern's copies don't explode apart. Splitting one result into a body per solid would renumber
  its faces, so a pick there couldn't become a selector on that result. That belongs with assemblies (before 1.0), where
  parts are bodies in their own right.

## Section boxes

- **A choice in the section list:** "Section box", beside "Section across X, Y, Z". The plane and the box are
  alternatives: one or the other.
- **Square to the axes** (X, Y and Z). A box at an angle can come later if it's asked for.
- **It starts round the shown shape,** a little larger, so nothing is cut until a face is dragged.
- **Six handles,** one on the middle of each face, each dragged along its axis as the plane's handle is. A face can't
  be dragged past the one opposite.
- **Caps on every face** where it passes through a solid, filled and hatched as the plane's are.
- **Kept is inside:** what's outside is drawn nowhere and picked never, as beyond the plane.
- **Box round the picks:** a palette command sets the box to the picked faces' and edges' bounds, a little larger,
  for looking into one corner of a model.
- **In the app state, not undone,** as the plane is (ViewOptions).

*How it's drawn:* the shaders take up to six clip planes rather than one. A cap on one face is counted in the stencil
with only that face's plane cutting, then drawn only within the other five, so the caps meet at the box's edges.

## Focus

- **What's focused:** the bodies of what's picked, or, with nothing picked, the selected node's own body when the view
  shows several. Everything else is ghosted in a neutral grey, with its outlines, and can't be picked.
- **How:** **Q**, the palette's "Focus on the picked bodies", and a button in the picks panel. The view fits the
  focused bodies. **Q** again, **Escape** or **Show all** (A) leave it.
- **With one body,** focus is the same as showing it, so the command says there's nothing else to ghost, rather than
  doing nothing quietly.
- **In the app state, not undone** (ViewOptions), and cleared when what's shown changes to something without those
  bodies.

## Exploded views

- **An Explode slider** under the view, shown only when the view shows several bodies: from together (0) to apart (1).
- **Each body moves straight out** from the middle of everything shown, along the line from that middle to its own
  middle, by up to the shown shape's size at 1. A body at the middle moves up. Moving is the view's only: nothing in
  the graph changes, and the model's values don't move.
- **Picking works exploded:** a pick on a moved body finds the same face of the same result, and the toolbar and marks
  follow the body. The viewer moves each body with its own offset and takes the ray back by it when picking.
- **Exporting writes the model as it is,** not exploded: an exploded view is for looking at, and a file of moved parts
  would be wrong without saying so. The status line says when the view is exploded.
- **In the app state, not undone** (ViewOptions), kept while the same bodies are shown, back to 0 otherwise.

## Decisions

Recommendations for the owner:

1. **A body is a scene item**, not a solid within one result (above). *Recommended:* it keeps C17 and picking intact;
   solids within a result explode with assemblies, before 1.0.
2. **Section boxes square to the axes.** *Recommended:* it covers looking into a corner, a slot or a pocket; boxes at
   an angle need a way to set the angle that nobody has asked for yet.
3. **Q for focus.** *Recommended:* it's free, next to the view's other keys, and F (fit) is taken. Shift+F was the
   other candidate.
4. **Exploding outward from the middle,** by a slider. *Recommended:* it's what makes sense for a list of parts with no
   assembly to say which way each goes. Directions set per body wait for assemblies.
5. **Export unexploded.** *Recommended:* wrong must be loud, and a file whose parts have quietly moved is wrong.

## The order of work

Three pull requests, each after the one before is merged:

1. **Section boxes.**
2. **Focus.**
3. **Exploded views.**

Each with the guide's page on the window, the roadmap and the changelog, and tests in Viewer and App (headless; the
GL view itself is tried on the desktop).

## As built

*Part 1, section boxes (19 November 2026):*

- **The viewer:** `SectionBox` (a min and max corner, its six faces as `SectionPlane`s, +X, −X, +Y, −Y, +Z, −Z, and
  `WithFace` to move one, never past the face opposite). `ViewerSession.SectionBox` beside `Section`, both cutting if
  both are set (the app sets one or the other); `SectionBoxChanged` when a handle is dragged; `SectionHandles()` gives
  every handle (the plane's first, then the box's faces). A face may be dragged a little past the scene, where it
  starts, and no further.
- **The renderer:** every shader takes six clip planes (`clips[6]`), unused ones not cutting. Each face's caps are
  counted in the stencil, cleared first, with only that face's plane cutting, and the cap is drawn only within the
  other five, so the caps meet at the box's edges.
- **The app:** "Section box" in the section list, and the palette's **Section box** and **Section box round the
  picks** (the picked elements' bounds, 5% larger; with nothing picked it says so). `ViewOptions.SectionBox`, not
  undone; choosing a plane clears the box and the other way round.

*Part 2, focus (19 November 2026):*

- **What's focused:** the selected node's shape, among the others of the nearest list or group it's shown with
  (`Shown.FocusAmong`: the innermost block holding it whose shapes, shown together, are several and include it).
  `ViewOptions.Focus` holds that list or group; `Shown.For` then gives the one shape as usual, picked on as any one
  node's, with the rest as `Others`, which the view ghosts in a neutral grey (from the theme's view-cube text towards
  its background). Ghosts were already neither hovered nor picked, so nothing in the viewer changed.
- **How:** **Q** and the palette's **Focus on the selected shape**. With a list shown whole, it's the shape under the
  cursor (selected, then focused); otherwise the selected node's shape. No button in the picks panel after all: picks
  are only ever on the focused shape, so a button there would only leave focus, which Q, Esc and Show all already do.
- **Leaving:** **Q** again, **Esc** once the picks are let go, or **Show all** (A, and the button, shown while focused)
  select the list or group again, so every shape shows solid, rather than leaving the one shape alone. Selecting a
  node outside it leaves focus too; one inside keeps it, focused on that one.
- **Nothing to ghost:** a shape shown on its own says so ("Nothing else is shown with … so there's nothing to ghost"),
  and with a list shown and nothing under the cursor, it says to point at one.
- **Fitting:** the view fits the focused shape once when focus starts or moves to another shape, not on every edit.
- The status line says what's focused, among how many, and how to leave.

*Part 3, exploded views (19 November 2026):*

- **The scene holds the offsets:** `SceneModel` takes an offset for each item (`OffsetOf`, `WithOffsets`, `Moved`),
  and its bounds, its picking and `BoundsOf` are where items are drawn. Picking takes the ray back by each item's
  offset and puts what it hits forward again, so a hit is still the item's own element (C17), at the point it's drawn,
  and a section keeps or cuts it where it's drawn. A new scene of the same items re-uploads nothing.
- **The renderer** adds an `offset` uniform to the mesh and edge shaders (`world = position + offset`, set before each
  item's faces or edges), and moves highlighted edges and vertices as it builds them. Box selection and facing a
  surface (a double-click) work where items are drawn too.
- **How far** (`Exploding.Offsets`): each body straight out from the middle of them all by up to the largest body's
  size at 1, so bodies on one line from the middle move alike and none passes another. One body at the middle moves
  up, as planned. *Changed from the plan:* several at the middle (parts each modelled at the origin, the usual case
  for a list of parts) would all move up together and still overlap, so they spread round a ring in the XY plane
  instead, wide enough that neighbours the largest body's size don't meet.
- **The app:** an **Explode** slider under the view, shown while several shapes are (a list whole, or one focused
  among the rest); a Boolean's tool doesn't move. `ViewOptions.Exploded` holds the list or group and the amount, not
  undone; it's dropped when the selection leaves that list or group, so the shapes come back together, and kept
  while focusing on one of them. The toolbar near the picks sits where they're drawn; focusing fits where the shape is
  drawn. Exports use the shapes themselves, unmoved, and the status line says so while exploded.
- **An assembly** (23 December 2026) explodes along its joints instead, by the same slider: C35 in conventions.md has the rule.
