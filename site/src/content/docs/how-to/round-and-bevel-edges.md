---
title: Round and bevel edges
description: Fillet or chamfer a solid's edges, picked in the view, and read the error that says the most that fits.
sidebar:
  order: 11
---

A fillet rounds edges; a chamfer bevels them. You'll round the four upright edges of a 30 × 20 × 10 mm box, then bevel
its top.

## Steps

1. Add a **Box** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac), 30 × 20 × 10 mm.
2. With the box's node selected, click one upright edge in the view, then **Shift**+click the other three
   (**Shift**+click a picked edge to unpick it). Orbit to reach the back ones.
3. The panel lists the selectors that pick exactly those edges, simplest first, such as "parallel to Z". Choose one:
   a selector describes the edges, so it still finds them after you change the box.
4. Choose **Fillet**. The new node is inserted straight after the box, and the nodes that used the box now use the
   rounded one: Swarf says which, and each can be put back from the message.
5. Set Radius, say 3 mm.
6. Add a **Chamfer** from the palette. A Chamfer or Fillet node added from the palette starts with no edges chosen:
   Swarf never chooses them for you, and until you do it bevels nothing and says so. The view goes straight to
   choosing them: the bar above it says **Click the edges to bevel.** Each click picks an edge, and a second click on
   it takes it away; the bar shows the rule the picks make, and **Enter** keeps it. Or choose a rule in the inspector,
   where each is offered with how many edges it would select: choose **Top edges** to bevel the top all round. Set
   Length to 1 mm: how far the bevel cuts back along each face.

A Fillet or a Chamfer has no Shape to set: it works on the solid its edges are selected of. Its **Edges** input says
both, in the inspector: **Of**, the solid; how many edges it selects; and the selector's steps. To change which edges
a node uses, add or remove steps there, and press **Show what it selects** to see them highlighted. To round another
solid's edges, choose that solid under **Of**.

![A 30 × 20 × 10 mm box with its four upright edges rounded 3 mm and its top edges chamfered 1 mm.](../../../assets/generated/screens/filleted-box.png)

## What you should see

The box with rounded corners and a narrow bevel round its top, following the rounded corners.

## A whole smooth run

Where edges carry on smoothly from one to the next, as round a slot or a rounded outline, pick one and take the rest: press **T**, or **Smooth run** in the
bar while you choose, or beside the picks before you add the node. The rule kept is "with their whole smooth runs", so it takes the
whole outline again after an edit, however many edges it then has.

![A plate with rounded corners, one top edge picked and the rest of its outline taken with it, ready to bevel.](../../../assets/generated/screens/smooth-run.png)

The run stops at a corner. It also stops, and says so in the bar, where you might not expect it to:

- **"The run stops where more than one edge carries on smoothly":** the edge forks, as where a boss stands flush with the side of a block. Swarf never
  chooses for you: pick the edge you mean too, and take the run again.
- **"The run stops at a slight corner, of 2°":** the edges look smooth and aren't quite. Up to half a degree counts as smooth, as an
  imported part's edges are often a little out. Pick the edge past the corner too, if you want it.

## A bevel as wide as a fillet

Choose **By a ball's radius** for the Kind, and the bevel is cut where a ball of the **Ball radius** touches both faces: as far back as a fillet of that radius
would reach, whatever angle the faces meet at. Where they meet square it is the same as Equal lengths. Use it to swap a fillet for a bevel, or
to keep bevels in proportion on a part whose faces meet at several angles. A few runs that mix curves of different kinds can't be cut this way yet; the error says to
use Equal lengths where the faces are square.

## A bevel longer on one face

A chamfer's **Kind** is Equal lengths unless you choose otherwise. Choose **Two lengths** for a bevel that cuts back
further along one face than the other, or **Length and angle** for a bevel at an angle to one face. Either asks for a
**First face**: choose **A selector** under it and click the face the Length lies on, say the box's top. The Length is
measured along that face and the Second length (or the Angle) along the other face at each edge; every edge chamfered
must be one of the first face's edges, or the node says which isn't. To swap the sides, swap the two lengths. An angle
is exact only where the faces meet square: anywhere else the node warns, with the angle they meet at.

## The most that fits

A radius or length too large for the edges is an error naming the edges, with Kerf's own words beneath saying how
large it can be, and why:

> A fillet of radius 50 mm is too large for all 4 of its edges (edges 1, 5, 9 and 11).
>
> Kerf: The fillet with a radius of 50 is too large for these 4 edges: the most that fits is 10, where it uses up the
> whole width of a face beside the edge. …

That's the box's top edges with a 50 mm radius: the box is only 10 mm tall, so 10 mm is the limit, and 10 mm works.
After the 3 mm fillet, a 20 mm chamfer says the most that fits is 3, the radius of the rounded corners. Use the number
the error gives, or less.

A pin or a small boss standing where the round goes is taken away with it. Swarf warns, and marks where it stood: make the round
smaller, or add the pin after the fillet.

Nodes that use a failed node show "Not run", naming the node that failed, until you fix it.

## Other errors

- **"These edges are none: the selector selects nothing":** after a change above, the selector finds no edges. Edit
  its steps, or pick the edges again.
- **"No edges chosen yet: nothing is rounded"** (a warning): the selector has a solid but no rule yet, so the node
  gives the solid unchanged. Press **Choose in the view** under its edges in the inspector to pick them in the view,
  or choose steps in the inspector.
- **"The selector's shape needs a solid or a sketch: plate was deleted":** the solid the edges were selected of has
  gone. Choose another under **Of**, or undo the delete.
- **"A fillet rounds a solid's edges, and these are a sketch's":** choose a solid under **Of**.
- **A warning that the edges have changed:** the selector now picks edges unlike those it picked when it was made.
  Check them, then choose **Remember this selection** in the inspector if they're right.
- **"Picked by number":** no selector picks exactly those edges. After a change above, the numbers can mean other
  edges.

See [Fillet](/swarf/reference/operations/features/op-fillet/), [Chamfer](/swarf/reference/operations/features/op-chamfer/)
and [Edges](/swarf/reference/operations/selectors/select-edges/) in the reference.
