---
title: Sketches
description: Flat shapes to extrude, revolve or sweep, started from ready-made shapes or drawn freely, held by constraints and dimensions.
sidebar:
  order: 6
---

A **sketch** is a flat shape: one or more faces, with no thickness. Most parts start as one. You sketch a profile,
then [extrude](/swarf/reference/operations/features/op-extrude/) it into a solid,
[revolve](/swarf/reference/operations/features/op-revolve/) it round an axis, or
[sweep](/swarf/reference/operations/features/op-sweep/) it along a path. Every sketch is a
[Sketch](/swarf/reference/operations/sketches/sketch-drawn/) node: start from one of the palette's shapes, or
draw it freely in the view, held in place by constraints.

## Starter sketches

The palette has six **starter sketches**: **Rectangle**, **Circle**, **Polygon** (it asks how many sides), **Slot**,
**Rounded rectangle** and **Trapezoid**. Each is a [Sketch](/swarf/reference/operations/sketches/sketch-drawn/) node holding
the shape, already finished: held in place, centred on the sketch's origin, and sized by **named dimensions**
(a rectangle's `width` and `height`, a circle's `diameter`, a slot's `centres` and `radius`). Expand it in the graph
and change a dimension's value, or make it use a number above it, and the shape follows.

Where a starter goes depends on what you're doing when you choose it, and the palette says which:

- **While you're drawing in a sketch**, its shape is drawn into that sketch, on its plane, centred on its origin. (If
  the sketch already has something of the same name, a `bottom` or a `width`, the matching drawing tool is chosen
  instead, and you draw the shape with clicks.)
- **With one flat face of a solid picked**, it's a new sketch on that face.
- Otherwise it's a new sketch on XY, centred on the origin.

You combine sketches with the same nodes as solids, [Join](/swarf/reference/operations/booleans/op-join/),
[Cut](/swarf/reference/operations/booleans/op-cut/) and [Intersect](/swarf/reference/operations/booleans/op-intersect/),
and put each where it belongs with [Move](/swarf/reference/operations/placing/op-move/): given sketches, each gives a
sketch. A plate with a hole is a rectangle, a circle moved to where the hole goes, and a cut. [Text](/swarf/reference/operations/sketches/sketch-text/) gives letters as a
sketch.

## Paths and regions

Lines and arcs in a sketch that enclose nothing stay in it as **open curves**. A sketch of nothing else
(its output says *sketch, 3 open curves*) is a path a [Sweep](/swarf/reference/operations/features/op-sweep/) follows. Open
curves beside faces are kept too, but warned about, as they're most often a gap in an outline.

A sketch with curves and **no face**, where one looks meant, says why, naming the curves and where: curves that cross
where neither ends (four lines like a #), ends that nearly meet, or an end lying on another curve without being joined
to it. Join ends that are apart (drag one onto the other); trim back to a crossing (Trim, T) so the ends meet; or add
a Regions node, below, to take the areas the curves enclose as they are.

**Curves that cross where they aren't joined**, in a sketch with faces, are warned about too: a sketch's faces are the
areas its curves enclose between the crossings (where only an open helper line crosses, they're as drawn), so an outline
dragged through itself becomes those pieces. If that's
what you want, leave it; else move the curves apart, make a helper line Construction, or trim away the piece you don't
want. Construction lines may cross anything, and curves that only touch say nothing.

[Regions](/swarf/reference/operations/curves/sketch-regions/) makes a face of every region some sketches' curves
enclose, crossing or dividing each other, largest first. Curves that enclose nothing are named in a warning.

Other nodes make a new shape of a sketch's own curves; [Shapes from a sketch](/swarf/how-to/shapes-from-a-sketch/) shows
each: **Round corners**, **Chamfer corners**, **Full round**, **Hull** and **Line to shape**.

A sketch can also be [made from a part](/swarf/how-to/make-a-sketch-from-a-part/): the cut a plane makes through it (Section),
or its outline, faces or edges drawn on a plane (Project).

**Faces from**, under the sketch's More options, chooses which of those areas are its faces. **Every region**, the
default: each one, so a circle drawn inside a rectangle is a disc, and the rectangle round it a second face with a hole.
**Every closed path**: a closed curve inside another is a hole, and one inside that a face again, as a laser cutter reads
an outline. Choose it to draw a plate with its holes in one sketch and extrude it whole. Open lines and construction are
never faces. Under Every region an open line across a face divides it in two; under Every closed path a face bounded
by an open line, even one whose ends are held on the outline, is refused, saying which line. Each curve's end must meet exactly one other: where
three or more meet (a line joined across the middle of a rectangle, two squares sharing a side), which side is inside
means nothing, so the sketch says where and which curves, and Every region is the choice for it. Every face must be
bounded by closed paths: an outline left open, even by a thousandth of a millimetre, is said with its gap, never quietly
left out.

## A sketch's plane and origin

Every sketch is drawn on a **Plane**: XY unless you choose another, XZ or YZ, a plane moved along its normal
(`XY + 5 mm`), a work plane, or a flat face of a solid. Pick one flat face of a solid and add a **Sketch** (or choose
**Sketch here** beside the pick, offered for one flat face), and the sketch is drawn on that face from the start. On a face, the sketch's origin is
the model's origin dropped onto the face, and it stands upright on a side face; see
[planes and axes](/swarf/concepts/planes-and-axes/) for the rule. Extrude a sketch on a face and Swarf joins the result
to that solid, or cuts it in if you choose Cut (see
[new solid, join, cut and intersect](/swarf/concepts/new-solid-join-cut-intersect/)). [Text](/swarf/reference/operations/sketches/sketch-text/)
takes a plane the same way, and [Place](/swarf/reference/operations/sketches/sketch-place/) puts a finished sketch on
another plane.

Every sketch has an **origin**: the point (0, 0) on its plane. It isn't a node, but a constraint can hold something to
it by its name, `origin`: `coincident hole.center origin` puts a circle's centre there. The starters hold themselves
to it, and clicking on it while drawing holds the point you draw there, coincident with it. While you draw, it's shown
where it is, on the sketch's plane, as a small cross with the word **origin** beside it (on a top face, the model's own
origin mark is under the part). Nothing in a sketch can be called `origin`.

**A sketch's points, used outside it, are points of the model.** Use a sketch's point after it, such as a circle's
centre (`marks.c.center`) to move a pin by, and you get where that point really is, on the sketch's plane: on a side
face, a point on that face. Its sizes (`base.width`, a line's length) are the same on any plane. Inside the sketch,
everything is in its own XY.

**On a face, the sketch is placed from the model's origin.** A sketch on a face has its origin where the model's
origin drops onto the face, not at a corner or an edge of the face. So a hole held only to that origin, though drawn
10 mm from the corner, doesn't stay 10 mm from the corner when the part grows. To keep it there, hold it to the part's
edges, below.

**Model edges.** While you draw, the rest of the model is shown behind the sketch, ghosted, so you can see it through
what stands in front of the sketch's plane; the sketch is always drawn over it. **Model** in the bar, or **Shift+G**,
switches it between **Ghosted** and **Hidden**, a setting of its own apart from the rest of the model's outside sketch
mode (**G** is the Polygon tool here). Choose
**Model edge** (N) and the model is drawn solid: click one of its edges and it becomes a model edge of the sketch, as
**edge1**, a line, circle or arc drawn in long dashes in a colour of its own, where the model puts it. Click a face to
take each edge round its outside (a hole's rim you click on its own). Then draw as usual: a click near a model edge's
end or middle, or on it, is held there, and a dimension from it is a dimension from the model's edge. When the part
changes, the model edge moves with the edge and what you held to it moves with it, so a hole dimensioned 10 mm from
the plate's left and front edges stays 10 mm inside them when the plate grows, shrinks or moves. A model edge isn't
part of the sketch's faces.

When the part changes, the sketch doesn't jump to where the model edges now are: it follows them there in steps, as
it follows your pointer when you drag something, so everything held to them comes along the way you'd expect, on the
side you drew it. If the same change also changes the sketch's own sizes (a parameter that makes the plate longer and
a rib on it longer with it), the sizes go along with the edges, as one change. If something you measured goes across
what you measured it from on the way, or a circle you drew inside another is now round it, or part of the sketch turns
over on the way (a rib held between two edges that come closer than its length now runs the other way, its start past
its end), the sketch warns, and names what and where it now is. If it can't get there at all (something held where it
can't be), the sketch has no answer: its error says how far it got and what it was following. Open the sketch and draw,
add or delete something, or type a value (you can't drag in a sketch with no answer): that solves it afresh against the
part as it now is, and says so; then look at where things landed, as what you held to a model edge may have landed on
another side of it. Any change you make there stores the sketch as it then is.

Following can't tell apart two places closer together than a hundredth of a millimetre, and it watches only for what
it names above. A hole held by its distance from a point has two places it could be, one either side, and so has a
point held on a circle where it crosses something else; nothing tells which but following itself. If a sketch's two
places are that close, or a part moves a long way under such a hole, look.

A line's **start** is, when you make it, its end further left on the sketch (the lower end, if it runs straight up the
sketch); after that, it's the end that keeps the edge running the way it ran when you last drew in the sketch,
whichever way the part's edge happens to run, so `edge1.start` stays the same end when you add a fillet elsewhere or
the part moves. An edge can't tell a small turn from a large one the other way, so if the part turns the edge by more
than 45°, the edge says its ends may have changed places, and that anything held to it or measured from it may now
be at its other end or on its other side, until you next draw in the sketch. Turned by more than
135°, nothing can tell at all: a turn of 150° looks like one of 30° the other way, and a half turn like none, so the
ends are taken the other way round, and only the selector says anything (where it now selects an edge that has
moved). If you turn a part a long way under a sketch held to the ends of its edges, look at the sketch.

A model edge remembers the edge it is, as every selector does: if a change to the part makes it select another edge,
it says so once, on the model edge, and the sketch and what you made from it are listed under it. One the sketch can't
hold is refused, saying why and what would work: an edge that runs straight towards the sketch's plane (seen on it,
it's only a point), and a circle at an angle to the plane (seen on it, it's an ellipse, which a sketch can't hold yet)
or edge-on to it. If nothing in the sketch is held to it, that's a warning, and the sketch carries on without it.

## Sketches with constraints

A [Sketch](/swarf/reference/operations/sketches/sketch-drawn/) is a drawing of lines, circles and arcs. You draw
it roughly, then say how it must be: this line horizontal, these two equal, this arc tangent to that line, this length
40 mm. Kerf's solver moves the drawing to fit.

Everything in it is a node, listed under the sketch: each point, line, circle and arc, where you drew it; each
constraint and dimension that holds them; and any **Number** nodes its dimensions use. A new sketch
starts **empty**, and opens in the view to draw in, saying where to start; until you draw something it is "an empty
sketch", with nothing wrong (extrude it and the Extrude says it's empty, and to draw a closed shape in it first). It starts collapsed in the graph, saying what's in it; expand it to see every node. Each line's output is where the solve put it (its length, an arc's radius), with what's still free; each
constraint says it holds, or is red if it can't. Select a node in the graph and it's marked in the view; select
something in the view and its node is selected in the graph.

Click **Draw in the view** in the inspector, or double-click the sketch's lines in the view, or its row in the graph
(away from its name, which double-clicking names). Double-clicked in the view, what you double-clicked is selected to
work on: a line, or a point near where you clicked. (A double-click on a solid's face, one made from a sketch too,
turns the view to face it, as it always does.) The view looks square at the sketch's plane (straight down, on XY), and
gives you back the view you had when you click **Finish**, or press **Esc** until you're out. A bar above it has the
tools: Select (S), Line (L), Spline (Shift+L), Rectangle (R), Centre rectangle (Shift+R), Circle (C), Ellipse
(Shift+C), Arc (A), Three-point arc, Tangent arc (Shift+A), Point (P), Polygon (G), Slot and Rounded rectangle
(U), then the tools that change
what's drawn, Fillet (Shift+F), Mirror (M), Trim (T) and Extend (X), and Model edge (N) for the model's edges, then
Pattern in a line (Shift+I), Pattern round a circle and Offset (O), with
Construction (Q) for helper lines that aren't part of the faces, Model to show or hide the model behind the sketch, and
**Finish**. [The tools](#the-drawing-and-editing-tools) below says what each does. Every tool is in the
palette too, as **Sketch: Fillet** and so on. The starters' shapes are drawn where you click, held in shape (a slot's
arcs tangent, a polygon's sides equal) for you to size and place. Points that aren't construction stay in the sketch
beside its faces: they're where a [Hole](/swarf/how-to/make-holes-for-screws/) node puts holes, and extruding ignores
them. A tangent arc starts at the end of a line or an arc and leaves it smoothly: click the end, then where the arc
should finish, and it's joined and held tangent there. It carries on from its own end, so a run of lines and arcs can
be drawn in one go; click the same point twice to stop.

**What a click is held to.** As the pointer nears an end, a centre, a point, the middle of a line or an arc, the
origin, or a line or a curve, a click snaps to it and the new point is held there: joined, at the middle, at the
origin, or on the line. A line you draw is made horizontal or vertical when it's nearly so, or perpendicular, parallel
or tangent to the line or arc it starts from, or to a line nearby. Before you click, the view shows what will be added,
a mark and a word beside the pointer such as **M Midpoint** or **⊥ Perpendicular**, and the click adds just that, so
it holds afterwards. Only what can be added cleanly is offered: nothing that would clash with what's there, that
already holds, or that would leave a warning (a join whose height a **Horizontal** already holds, say), and nothing you
have is ever taken away for it. Hold **Alt** (**Option** on a Mac) to draw exactly where you click. Drag a point onto
another and let go, and they're joined the same way, a line's end or a rectangle's corner too. Where a join wouldn't
add cleanly, the view says so before you let go (**Moved, not joined**, with why), and the point is only moved: select
both and choose **Coincident** (or **On**) yourself to join them anyway.

![A line drawn from the end of a slanted line, the view saying Perpendicular beside it before the click.](../../../assets/generated/screens/sketch-inference.png)

**Drawing at a size.** Once a line, rectangle, circle or arc has its first click, type its size: a line's length, a
rectangle's width (then **Tab** and its height), a circle's diameter, an arc's radius. It shows beside the pointer, with
the shape drawn at that size; **Enter** places it towards the pointer and adds the dimension that holds it. Once you've
started typing, letters are part of the size (`25 mm`, `1 in`), not tools, and the size is typed as in any text box:
the arrow keys, **Home** and **End** move along it, **Delete** and **Backspace** delete, and you can paste. **Esc** lets
go of the size, then the shape. A size far bigger than what's drawn (or than your printer's bed, if it's shown) is
warned of beside the pointer, in case a key slipped; **Enter** still places it.

![A line being drawn from a corner of the rectangle, its length typed beside the pointer.](../../../assets/generated/screens/sketch-size.png)

**Names.** Select one point and choose **Name** to give it a name, for a
[loft](/swarf/how-to/loft-between-shapes/#say-which-points-join) to join to the point of the same name on its next section. It
holds nothing.

**Constraints from the toolbar.** Select geometry, and the toolbar beside it offers every constraint and dimension
that fits what you've selected, each with the symbol the view marks it with: horizontal, parallel, tangent, equal,
symmetric, midpoint and the rest, a length, a distance across or up, a radius, an angle, an arc's angle. They're all in
the palette too (**Constrain: Parallel**, **Dimension: Radius**), so the keyboard reaches each. One that can't be added
says why in the bar above the view: what it needs selected, or that it would clash with what's there, or that it
already holds. One you choose that only partly holds already still takes something away, so it's added: **Collinear**
on two lines joined end to end (or with an end of one on the other) is added as **Parallel**, which with that end
puts them in line, and a **Fix** on a point held on a fixed line takes the place of the **On** it makes unneeded. What
was taken away is named by what it held (**On: p on l**) in a message above the graph that stays until you dismiss
it, with a button to put it back. Where the part that already holds is held by a join or a dimension, which Swarf never
takes away, it's added as you chose it, and the sketch warns that it's partly redundant, as the bar says. Where curves
only just touch, Kerf can't count the sketch's freedoms for certain: then what you choose is added as you chose it, its
warnings standing, and the bar's count says **not certain**. A **Distance**
between two lines is the gap between parallel lines: it's offered only for lines that are parallel, and if nothing holds
them so, **Parallel** is added with it and the bar says so. For lines that aren't parallel, make them so first, or
select an end of one and the other line for the distance from that end. **On, within its ends** keeps a point between
a line's or an arc's ends. A dimension of a size the sketch already holds is added **driven**, in brackets: it measures. A click
near a line's end selects just that point, to fix it, join it to another point or dimension the distance between two
points; deleting a selected end deletes its line. With the select tool you can drag points and lines, and the rest moves
as the constraints allow; the sketch's faces follow as you drag. Drag a dimension's value to put its label somewhere
clearer: the dimension line follows it, and the place is saved with the graph.

**Changing a dimension where it is.** Double-click a dimension's value, or click it and press **Enter**, or choose
**Change value** beside it: a box opens on it, its value selected. Type a number (in the document's unit unless you type
one), a number's name or a sum, just as in the inspector, and press **Enter**; **Esc**, or a click anywhere else, leaves
it as it was, and the bar says nothing was changed if you'd typed something. Pressing **Enter** without changing what
it shows changes nothing, so a driven dimension stays driven; it shows what it measures as numbers are shown elsewhere
(millimetres to four places, inches to six). Type a value into a driven dimension and it drives, and
the bar says so. If the sketch can't be solved with the new value, or the value would only repeat a size the sketch
already holds, the box says why, and nothing changes. The box takes the keys a text box does (the arrows, **Home**,
**End**, **Shift** to select, **Delete**, paste), and your keyboard's own way of typing; **Ctrl+S** (**Cmd+S**) still
saves, and undo closes the box and undoes. It's drawn in the view: a click in it puts the caret there, and to select within it, use the keys.

![The rectangle's bottom length being typed over in its box, where it's drawn.](../../../assets/generated/screens/sketch-dimension.png)

**Dimensions take values from anywhere.** A dimension's value can be typed, or any number it can see: a Number in the
sketch, one above it (`inputs.width`), or another dimension. **Name a dimension** and it's one of the sketch's sizes:
other dimensions can use it by name, and nodes after the sketch reach it with a dot (`base.width`), as they reach its
lines (`base.bottom.length`). Change a number the sketch uses and the sketch follows. Open **Example: a constrained
sketch, a link** to see this. A number worked out from the sketch's own solved lines can't size one of its dimensions:
the solve would depend on itself, so that's an error, saying so.

![The constrained link example in sketch mode, the solved outline with constraint symbols and the centres dimension shown, the inspector listing what's free.](../../../assets/generated/screens/sketch-mode.png)

## The drawing and editing tools

Each tool shows what its next click will do, dotted, before you click. Each finished shape or change is one step to
undo, and the bar says what it added. A tool that can't do what you asked says why in the bar, and what to do instead,
naming what's in the way by what it holds (**Tangent: h and arc1**), and leaves the sketch as it was; hover over the bar
for Kerf's own words. If you undo, or change the sketch elsewhere, while a tool is part-way through (a corner chosen to
round, things chosen to mirror, a shape's first click), what has gone is let go of and the tool starts again, saying so.

### Three-point arc

Click where the arc starts, where it ends, then a point it passes through: it runs from the first to the second by way
of the third. With its ends placed, type a radius and press **Enter** for the arc of that radius through both ends,
bulging towards the pointer, held by a radius dimension. A radius so large for its ends that the arc would be all but
straight (more than about 125 times the distance between them) is said beside the pointer, with the largest that works.
Its ends join what they snap to, as a line's do. (**Arc**, A, is the other way: its centre, its start, then its end.)

![A rectangle in sketch mode, a three-point arc from its top left corner to its top right drawn dotted over the top.](../../../assets/generated/screens/sketch-three-point-arc.png)

### Ellipse

Click the centre, then the end of one axis (how far it reaches, and which way), then how far the other reaches: its
distance from the first axis is the other radius. Whichever reaches further is the **major** axis, so an ellipse's
**Major radius** is always its larger. Type the major radius after the centre and press **Enter**, then the minor radius;
each is held by its dimension. Its two axes are drawn as construction lines through its centre, held there, so their four
ends are the ellipse's quadrant points, to snap to, join to and dimension from; they take away none of its five freedoms
(where it is, which way it points, its two radii). Select an ellipse for **Major radius** and **Minor radius**, for
**Horizontal**, **Vertical**, **Parallel** or an **Angle** of its major axis, for **Tangent** to a line, or **Concentric**
with a circle or an arc. Tangent to a circle, an arc or another ellipse holds only where a point is held on both (an end
joined, or a point **On** both): Kerf's solver can't otherwise say where they touch, and says so.
Deleting an ellipse deletes its axes with it, unless something else holds one (a dimension of it), which then stays.

![An ellipse being drawn, its axes dotted as construction lines.](../../../assets/generated/screens/sketch-ellipse.png)

### Spline

Click its control points, one after another; press **Enter**, double-click, or click the last point again to finish,
with three or more. Click the first point to close it: it closes smoothly, held so by a construction line across the
join, whose middle it passes through. A spline is a smooth curve **steered** by its control points: it starts at the first
and ends at the last, leaving and arriving along the first and last legs between them (drawn finely dashed, its control
polygon), and is drawn towards the points between, which it doesn't pass through. Each control point is a point like
any other: drag it, join it, hold it with **Fix** or a distance. Select a spline's start or end and the end of a line,
an arc or another spline for **Tangent**, which holds the way it leaves or arrives along that. It's a cubic (a quadratic
with three points). A spline that passes through the points you click isn't built: Kerf's splines are steered by their
control points only. Deleting a spline deletes its closing line with it; deleting the closing line alone leaves it closed
with a corner where it began.

![A spline being drawn, its control polygon dotted to the pointer.](../../../assets/generated/screens/sketch-spline.png)

### Centre rectangle

Click the centre, then a corner. The rectangle is held symmetric about a construction point at its centre, so a width
or height you give it later keeps it centred where you put it. Type its width, **Tab**, then its height, as for a
rectangle from a corner.

![A centre rectangle being drawn from the middle of a circle, dotted.](../../../assets/generated/screens/sketch-centre-rectangle.png)

### Polygon

Before clicking its centre, type how many sides (3 to 64) and press **Enter**, or press **+** and **−**, or use **Sides**
in the bar. Click the centre, then a corner. It's regular, and held so by what you can see and delete: its sides
**Equal**, its corners **On** a construction circle. Choose **Round the circle** in the bar for a polygon whose sides
touch its circle instead, as a nut's flats do: then the second click is the middle of a side, and a second construction
circle, inside, is the one its sides touch. Type a size after the centre for the circle's diameter: across the corners,
or round the circle across the flats. Where it is, how big and which way round are yours to hold, so a new polygon has
four freedoms (two fewer if its centre snapped to a point).

![An eight-sided polygon being drawn inside a circle, its construction circle and sides dotted.](../../../assets/generated/screens/sketch-polygon.png)

### Fillet

Rounds a corner where two lines meet. Click the corner (or click one line, then the other), then click as far from the
corner as the arc should start, or type its radius and press **Enter**. The corner becomes an arc tangent to both lines,
joined to them, the lines shortened to meet it, and its radius held by a dimension. If the two lines were joined at the
corner, the sketch stays as held as it was; two lines that weren't joined are joined through the arc, so they're held
more than before. You can round every corner of a shape one after another by clicking each.

The old corner has gone, so whatever held it is kept deliberately, never left pointing at nothing:

- What joined the two lines there (their ends joined, or one's end **On** the other) is the arc's join now.
- Anything else on the corner point, a dimension to it, say, or a **Fix**, is moved to a construction point where the
  lines met, named for them (**bottom_right_corner**), so the dimension still measures to the corner as it was.
- What meant a whole line (its length, its being equal to another, a point at its middle) is kept on a construction line
  that is the line as it was (**bottom_as_was**), from its far end to that corner. So a 40 mm side whose corner is
  rounded still has a 40 mm construction line beside it, and the dimension still says 40.

What moved where is said in a message above the graph, each by what it held, until you dismiss it, with **Undo the
fillet** to put the corner back. To change a corner that's already rounded, change its fillet's radius: clicking it with
Fillet again says so. A radius too big for the lines, or two lines that cross or are parallel, is refused, saying why.

![A rectangle's bottom right corner about to be rounded, the arc and the shortened sides dotted.](../../../assets/generated/screens/sketch-fillet.png)

### Mirror

Select what to mirror (Shift adds to the selection), choose **Mirror**, then click the line to mirror about, which may
be a construction line, or choose **About the X axis** or **About the Y axis** in the bar, which draws a fixed
construction line there. Each copy is held **Symmetric** to its original about the line, a circle's by its centre and
**Equal**, so moving or resizing one moves the other; dimensions aren't copied, as the copies take their sizes from
the originals. An arc's copy is held whole where Kerf can do that cleanly; for a half circle it can't without holding
part of it twice, so the copy is held by its centre and one end, its sweep left free, and the bar says so.

![Half a trapezoid with a hole, mirrored about a construction line: both halves, held by S symbols on the line.](../../../assets/generated/screens/sketch-mirror.png)

### Trim

Click the piece of a line, arc or circle to take away: it goes up to where the curve crosses its neighbours. A line or
an arc cut at one side of the piece is shortened; cut at both sides, it's split in two, the part beyond held in line with
the first (or on the same circle), and what was held at its far end, a tangent arc there included, goes with that end.
A circle becomes the arc that's left, keeping its name, its radius and what holds its centre. A curve that crosses
nothing goes whole. Where a new end lands on what cut it, it's joined there. Construction lines cut like any other.

What still means something is kept: a direction, a radius, a point on the line, a dimension to an end that's still
there (moved to the part that has that end now). What can't mean anything any more is taken away: a constraint on an
end that has gone, a line's whole length, two lengths made equal, a midpoint, an arc's angle, a distance between two
lines measured from a start that moved. Each is said by what it
held (**Length: h = 40 mm**) in a message above the graph that stays until you dismiss it, with **Undo the trim** to
put everything back. A curve that's fixed stays fixed, its new ends held where they are rather than joined.

![A hash of four lines, the piece of the top line beyond the right one about to be trimmed, dotted.](../../../assets/generated/screens/sketch-trim.png)

### Extend

Click near the end of a line or an arc: it's carried on to the next thing it meets (round its circle, for an arc), and
joined there. Construction lines count, so a line can stop at a centreline short of the edge beyond: the preview draws
the extension as far as it will go and says what it stops at, so you see that before you click. An end something holds
can't be carried on without parting it from what holds it, so that's refused, naming what holds it; so is a curve whose
length, middle (a **Midpoint**), arc's angle or whole a constraint or dimension holds, as carrying it on would change
that, or quietly move what hangs on it: take that away first.

![A line about to be extended to a wall, the extension dotted.](../../../assets/generated/screens/sketch-extend.png)

### Ellipses and splines with the other tools

**Trim** cuts a line, an arc or a circle where an ellipse or a spline crosses it, joining the new end **On** it, but
won't take a piece of an ellipse or a spline that something crosses, saying why: what's left of an ellipse would be an
elliptical arc, which a sketch can't draw yet, and a spline ends at its first and last control points. An ellipse or a
spline crossed by nothing goes whole. **Extend** carries a line or an arc on to an ellipse or a spline it meets, and
won't carry a spline on. **Mirror** copies a spline point by point, and an ellipse by its centre and its axis's end, its
minor radius drawn the same but free (Kerf has no Equal for ellipses), which the bar says. **Fillet** rounds a corner of
two lines only, and says what else ends there. Extrude, Revolve, Sweep (an open spline is a path), Loft, Offset, Round
corners and the sketch Booleans take ellipses and splines as they take circles and arcs.

### Pattern in a line, Pattern round a circle and Offset

Select what to copy (a hole, a slot's four curves, a whole profile), choose **Pattern in a line**, **Pattern round a
circle** or **Offset** on the bar, in the palette or in the menu a right-click on what's selected opens (**Shift+I**
chooses Pattern in a line, a key you can change on the keys page), then click once; the preview shows what the click will make before
you make it, and **Esc** leaves nothing behind.

- **Pattern in a line:** click where the first copy goes. How far that is from what you selected is the spacing, and the
  way to it is the way the copies run (level or upright within 4°). **Count**, how many in all with the original, is in
  the bar: type it before you click, or press + and −.
- **Pattern round a circle:** click the point the copies turn about (a point, an end, a centre, or the sketch's origin).
  They go all the way round, evenly, **Count** in all.
- **Offset:** click on the side the offset is to go, as far out as it is to go, or type its **Distance** first. Its
  corners are sharp, the sides carried on until they meet, or rounded about each corner with **Round corners**. Corners
  that close up are cut where the curves meet. Lines, arcs and a circle can be offset; an ellipse or a spline can't.

Each becomes a node of its own in the sketch, so its **count, spacing, angle and distance stay values**: change them in
the inspector, type a sum, or take them from a Number or a table, and the copies come and go. The copies are worked out
from what they copy every time the sketch is solved, so they follow it when you edit or drag it. They're real geometry:
they cut the plate, make faces to extrude, cross what they cross (which is said), and take part in the sketch's solve,
each held to what it copies (copy 2 of `hole` is `row[2]/hole`). So you can hold and dimension a copy as any geometry,
and it works both ways: drag a copy and its original moves with it; dimension a copy from an edge and the original
moves to suit. To place a row by dimensioning its last copy from the plate's far edge while its first hole is
dimensioned from the near one, clear **Spacing** in the inspector (or leave `spacing` out of the drawing): the spacing
is then **driven**, set by the solve as a dimension without a value is, and dragging a copy changes it. A pattern round
a circle's angle and an offset's distance are values you set: a dimension that would need one of them to change is a
conflict that names the pattern or the offset, and says which value can't move. A pattern can copy a pattern, which makes a grid. Something held to copy 5 when the count drops to 4
is an error that says which copies there are. An offset inside past a corner smaller than its distance (a small chamfer,
a fillet) drops that corner, its neighbours meeting, as a wall thicker than a box's corner radius should; one that would
collapse altogether or cross itself is refused, saying how far would work. With round corners, a notch smaller than the
distance is rounded past in the same way. An open chain's offset keeps both its ends: if one end piece would have
nothing left, it's refused, saying how far would work. Every offset is measured against the whole chain before it's
shown, and one that would come nearer than its distance anywhere is refused. If the sketch's own dimensions change the
offset's shape as it solves (a chamfer dimensioned smaller than the offset's distance, so that piece drops out), the
offset is worked out again from there; if it still can't settle on one shape, that's said, naming the pieces. An arc
offset inside by more than the radius it solves to would pass its centre, and that's said, naming the copy. A name with `/` or a bracket is refused,
saying why, whether you type it in the name box or an assistant asks for it, because those name a pattern's copies.

### What sketch mode hasn't got

Sketch mode has no elliptical arc and no spline through the points you click, and a pattern's sizes aren't shown as
dimensions in the view (change them in the inspector). To offset a whole sketch's faces, or repeat a solid, use the
**Offset sketch**, **Pattern in a line** and **Pattern round a circle** nodes.

## Degrees of freedom: what's free

Every point, line and circle can move in certain ways: a point left and right, and up and down; a circle can also
grow. Each of those is a **degree of freedom**. Each constraint or dimension takes some away. A sketch is
**fully constrained** when nothing is left free, so its shape and place are settled.

A sketch that isn't fully constrained still gives a result, but its node **warns**, saying how many degrees of freedom
are left and what's free, such as an arc whose radius nothing fixes. In the view, geometry that's held is drawn heavy
in the text colour and free geometry lighter and in blue, and each line or arc in the graph says what of it is free.
That matters because an under-constrained sketch can look right today and slide into a different shape when you change
a dimension. Add constraints or dimensions, and **fix** one point, until the warning goes.

In sketch mode the bar above the view says how many are left, such as **2 free**, or **Fully constrained**, or
**Nothing drawn yet**. Click it to select what can still move: it stays drawn as free, with small squares at its points
for the selection, and an arrow at each of its points shows which ways Kerf says it can move, so you can see what to
dimension next. Kerf says each way on its own, so a point that can only slide along a slanted line shows both arrows.

![The rectangle with its width free: 1 free clicked, what can move selected with arrows across, and the legend.](../../../assets/generated/screens/sketch-free.png)

**The legend.** The view's bottom left says what each kind of line drawn means, with a short line drawn the same way
beside each: held, free, construction (dashed), in conflict, worth a look (dashed), selected (with small squares at its
points), a dimension's lines, and what the next click makes (dotted). Each is drawn at a weight or with dashes of its
own, so colour is never all that tells them apart.

Constraints that can't all hold are the sketch's **error**, and each of them is red, in the graph and in the view;
select one and press **Delete** to remove it. A constraint that adds nothing (it's already implied by others) is a
warning.
