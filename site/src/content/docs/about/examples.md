---
title: Examples
description: The example models that come with Swarf, each pictured as Swarf shows it, and the tutorial that builds it.
sidebar:
  order: 1
---

Swarf comes with five example models. Open one from the palette (**Ctrl+K**, or **Cmd+K** on a Mac): type "example" and
choose it. Each is the finished part of one of the [tutorials](/swarf/tutorials/a-bracket/), so you can open it to
compare with your own, or change its sizes and watch the rest follow. They're in the desktop app and the web app alike.

Each picture below is Swarf with the example open and its last node selected, made by the site's build as the guide's
other pictures are ([about these pictures](/swarf/#about-these-pictures)).

## A bracket

**Example: a bracket.** An 80 × 50 × 8 mm plate with its upright corners rounded, a boss with a bore through it, the
boss's top edge rounded, and a slot cut beside it. The slot's tool is shown see-through in red. Built step by step in
[the first tutorial](/swarf/tutorials/a-bracket/), by picking edges and faces.

![The bracket example: ten nodes in the graph, from the plate to the cut that makes the slot, the last selected, and the bracket in the view with the slot's tool drawn see-through in red.](../../../assets/generated/screens/bracket-finished.png)

## A link, sketched and extruded

**Example: a link, sketched and extruded.** A slot drawn as a sketch with a circle cut from one end, extruded 8 mm,
then a rounded rectangle drawn on its top face and extruded 4 mm onto it. Built in
[a link from a sketch](/swarf/tutorials/a-link-from-a-sketch/).

![The sketched link example: the outline sketch's lines and arcs listed in the graph, and the link in the view with a raised boss on top and a hole at one end, the extrude's 4 mm handle showing.](../../../assets/generated/screens/link-finished.png)

## A constrained sketch, a link

**Example: a constrained sketch, a link.** A link's outline of two lines and two arcs, held by constraints, its length
between centres a number at the top of the graph, extruded 4 mm. Change the number and the sketch follows. Built in
[a constrained sketch](/swarf/tutorials/a-constrained-sketch/).

![The constrained link example: a Number node, length, at the top, the sketch's lines, arcs and constraints listed under it, and the extruded link in the view.](../../../assets/generated/screens/constrained-link.png)

## A parametric spacer

**Example: a parametric spacer, its sizes in an inputs group.** A plate with rounded corners and a hole, whose length,
width, thickness, corner radius and hole size are numbers in a group named `inputs`, used by name everywhere. Built in
[make it parametric](/swarf/tutorials/make-it-parametric/).

![The spacer example: the inputs group's five numbers and a derived group at the top of the graph, the plate, fillet, bore and cut below, and the spacer in the view with the bore's tool drawn in red.](../../../assets/generated/screens/spacer.png)

## A plate of holes, made by a loop and a function

**Example: a plate of holes, made by a loop and a function.** A plate whose length and number of holes are parameters,
shown at the top of the graph, and a loop that calls a function, Hole, once for each hole, spreading them evenly. Built
in [patterns and programs](/swarf/tutorials/patterns-and-programs/).

![The hole plate example: the length and holes parameters above the graph, the Repeat node selected showing its last pass, and a plate with five evenly spaced holes in the view.](../../../assets/generated/screens/hole-plate.png)

## More to come

More sample models are planned before 1.0, among them a generator for Gridfinity bins. They aren't written yet.
