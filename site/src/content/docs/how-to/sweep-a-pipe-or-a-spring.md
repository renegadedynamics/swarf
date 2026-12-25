---
title: Sweep a pipe or a spring
description: Move a sketch along a path to make a bent pipe, a spring, a duct that changes shape, or a twisted bar.
sidebar:
  order: 3
---

A sweep moves a sketch (the profile) along a path and makes a solid of everywhere it goes. The path is a sketch of
open curves (lines and arcs that enclose nothing), a curve in space such as a helix or a polyline, or edges picked on a
solid.

## A bent pipe

1. Add a **Circle** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac) and set its `diameter` to 6 mm (expand it in the graph to find
   it). This is the profile. It's on XY about the origin, as for an extrusion; the sweep moves it to the path's start
   and turns it to face along the path.
2. Add a **Sketch**, click **Draw in the view**, and delete the rectangle it starts with. Draw a **Line** from (0, 0)
   to (40, 0), carry on with a **Tangent arc** to (60, 20), then a line to (60, 60), and **Finish**. Don't close it:
   lines and arcs that enclose nothing stay open curves, and the sketch's output says **sketch, 3 open curves**.
3. Add a **Sweep**. Its Path is the sketch before it. Set its Sketch to the circle (it shows as missing until you do).

You should see a 6 mm rod running 40 mm, bending through a quarter turn of radius 20 mm, and running on. For a hollow
pipe, make the profile a **Cut** of a 4 mm circle from the 6 mm one before sweeping.

![A 6 mm rod swept along a line, a tangent arc and a line, the Sweep node selected.](../../../assets/generated/screens/swept-pipe.png)

## A spring

1. Add a **Circle**, its `diameter` 2 mm.
2. Add a **Helix**: Pitch 5 mm (the rise in one turn), Height 20 mm, Diameter 16 mm.
3. Add a **Sweep** and set its Sketch to the circle.

You should see four turns of 2 mm wire, its centre line 8 mm from the Z axis. Keep the pitch larger than the wire, or the turns run
into each other. For a thread's profile, set **Keep facing** to Z, the helix's axis, so the profile keeps facing it.

## A path that isn't flat

A sketch lies in a plane. For a path that goes any way in space, use a curve node:

1. Add a **Circle**, its `diameter` 6 mm.
2. Add a **Polyline**. It starts with three points: (0, 0, 0), (0, 0, 20) and (20, 0, 20). In the inspector, press **Add
   a point** and set the new one to (20, 30, 20).
3. Add a **Sweep** and set its Sketch to the circle.

You should see a 6 mm rod that goes up, across, then back. Each point can be lengths, expressions such as `width / 2`, or
a [point taken from the model](/swarf/concepts/planes-and-axes/#points-taken-from-the-model).

- **[Line in space](/swarf/reference/operations/curves/curve-line/)** joins two points.
- **[Polyline](/swarf/reference/operations/curves/curve-polyline/)** goes straight from point to point, with a corner at
  each.
- **[Curve through points](/swarf/reference/operations/curves/curve-spline/)** goes smoothly through them. **Ends** sets the
  way it starts or ends, or closes it into a loop. A curve given a way bulges a little more or less depending on how it lies to
  the X, Y and Z axes, so the same points and ways turned by 20° make a slightly different curve. Add a point where the shape
  matters.
- **[Curve from edges](/swarf/reference/operations/curves/curve-of-edges/)** makes edges picked on a solid one curve, to use
  in several places or to run the other way.

A curve that crosses itself is made, with a warning saying where. A sweep along it fails there.

## Along a solid's edges

Select a solid's node, click an edge in the view and **Shift**+click the others, then choose **Sweep along**. The new
Sweep node's path is those edges; set its Sketch. Corners chooses how the profile goes round a sharp corner: turned
round it (**Round**, the default), or mitred, the two stretches cut where they meet (**Mitred**).

If the profile isn't the same both ways round, put a **Curve from edges** between the edges and the Sweep. It warns you if an
edit makes the edges start at another corner or run the other way, which a Sweep given the edges directly doesn't. Its **Start** lets you
[choose the corner](/swarf/concepts/planes-and-axes/#choosing-where-a-curve-starts) the profile starts at.

## A shape that changes along the path

A sweep can pass through more sketches after the first, such as a duct that goes from square to round:

1. Add a **Sketch** and draw a rectangle 20 mm by 20 mm about the origin.
2. Add a **List** (under Structure) and, in its block, a **Circle**, its `diameter` 16 mm. The list holds every section after
   the first, in order.
3. Add a **Sketch** for the path: an arc from (0, 0) to (40, 40) about (0, 40).
4. Add a **Sweep**. Set its Path to the arc and its Sketch to the square. Open **More options** and choose the List as its
   **Further sections**.

You should see a duct that starts 20 mm square and ends 16 mm round. With Profile at **At the start**, draw each section on
XY, about the origin: the last goes to the path's end and the rest are spaced evenly along it. With **Where it is**, put each across
the path yourself, the first at its start and the last at its end.

Each section is one shape, and all have the same number of holes. The path must have no sharp corner, so round any first.
Through three sections or more the sweep curves smoothly from one to the next, and never swells or pinches more than 1% past
them. Where it curves you may see an edge at a section, with no crease there. Between just two sections, on a path that
isn't a loop, it runs straight.

It doesn't turn with a section that is turned: each corner runs straight to the one nearest it in the next, so a flat bar turned 80° in
one step swells on the way. Swarf warns you. For a twist, turn each section about 15° further than the last, or use a rail.

## Turn the profile to face a rail

A rail is a second curve beside the path. The profile turns to face it as it goes, and is never stretched. For a bar with a
quarter twist:

1. Add a **Sketch** and draw a rectangle 12 mm by 6 mm about the origin.
2. Add a **Line in space** from (0, 0, 0) to (0, 0, 60): the path.
3. Add a **Helix**: Pitch 240 mm, Height 60 mm, Diameter 30 mm. That is a quarter of a turn about the path.
4. Add a **Sweep**. Set its Path to the line and its Sketch to the rectangle. Under **More options**, choose the helix as its
   **Rail**.

With Profile at **At the start**, the sketch's own X points at the rail. The rail must run beside the path all the way, never
meeting it. A copy of the path moved square to it always does: straight up, for a path drawn flat on XY, which keeps a
handrail level.

Under **Result**, the Sweep then says how far the profile turned and tilted, the radius of the bend where it comes nearest to folding
over itself beside how far the profile reaches towards its inside (with several sections, how far the largest would reach there), and how near the rail comes.

## If it goes wrong

- **"The path must join end to end into one; it makes 4 separate pieces":** the edges or curves don't join, such as
  a box's four upright edges. Pick edges that run end to end, or join the path sketch's lines and arcs.
- **"The path sketch has no open curves to follow":** its lines and arcs close into a face. A path's curves must
  enclose nothing.
- **An error that the profile is edge-on:** with Profile set to **Where it is**, the sketch lies in a plane along the
  path, so it sweeps no area. Use **At the start**, or place the sketch across the path.
- **"The path starts … before the first section" or "The sections aren't in order along the path":** with **Where it is**, put
  the first section at the path's start and the last at its end, and the list in the order the path meets them. Or use **At the
  start**.
- **"The sections are drawn at different heights":** with **At the start**, the path says where each goes, so draw them all on
  XY. To put them where you drew them, choose **Where it is**.
- **"Between sections 2 and 3 two places on its sides come to 0.07 mm apart":** the sweep couldn't be kept between those two.
  Add a section between them, or make them change more gradually.
- **"Section 2 is drawn the same way round as section 1":** with **Where it is** and a rail, turn each section as the rail turns
  the profile there. **At the start** turns them for you.
- **"The Rail doesn't run beside the whole path":** the rail stops short, runs past, or drifts ahead of the path. Make it a copy of the
  path moved square to it.
- **"The Sketch is drawn on a plane 90° from level":** At the start takes a sketch drawn on XY, or level with it at any
  height, and puts it on the path's start for you. Draw it on XY, or, if you've placed it across the path yourself,
  choose **Where it is**.
- **"The Sketch isn't on the path"** or **"isn't square to the path":** with Profile set to **Where it is**, the sketch
  is behind the path's start, past its end, or at a slant to the path where they meet, so the solid would run beside
  the path or come out too thin. Place it square across the path, at an end or anywhere along it, or choose
  **At the start** for a sketch drawn on XY.
- **"This sweep is likely wrong":** Kerf couldn't keep to the path, which mostly happens on a large loop through many points. What you see may
  look right, but don't print it or measure it. Make the path in two or more curves, with a Sweep along each, and join them.
- **A spring of a square wire has an edge across its sides at each turn:** Kerf wouldn't make it whole, so Swarf swept it a turn at a time. It is one solid,
  and its sides are where they should be.
- **"Kerf refused this sweep as one that folds back through itself, and it doesn't":** a fault in Kerf that Swarf found no way round.
  For a spring, give the Helix half the height, **Move** a copy of the Sweep up by that height, and **Join** the two. Or choose *Not given*
  for **Keep facing**, if the wire needn't stay flat to the axis.

The [Sweep](/swarf/reference/operations/features/op-sweep/) and [Helix](/swarf/reference/operations/curves/curve-helix/)
reference pages list every parameter.
