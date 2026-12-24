---
title: Put parts together in an assembly
description: Place a design's parts where they go, one shape as many times as it is used, each with its own name and colour, in the view and in a STEP, a 3MF and a glTF.
sidebar:
  order: 15
---

A box, its lid and the pins between them are four things, not one solid. An **Assembly** holds them as four **parts**:
each names a shape made above it and says where that shape goes. A shape is made once and placed as often as you like,
so when the shape changes, every part of it does.

## Steps

1. Make each shape above, and name it: `base`, `lid`, `hinge pin`. A
   [group](/swarf/concepts/names-and-groups/) for each is tidy, but any node that makes a solid will do, and so will an
   imported mesh.
2. Add an **Assembly** from the palette ([**Ctrl+K**](/swarf/reference/shortcuts/), **Cmd+K** on a Mac).
3. With the assembly selected, add a **Part**. It places the nearest shape that isn't placed yet, a solid before another assembly; choose another as its
   **Shape** if you mean another. Add one for each piece, and name each: `pin 1`, `pin 2`.
4. Put each where it goes with its **Offset** and its **Angle**, or drag its handles in the view. A part is turned first,
   about its **Axis** through the assembly's origin, and then offset. With neither, it is where it was drawn, so parts
   designed in place need nothing.

## One assembly inside another

A hinge is a leaf, a flap and a pin, and a door has two of them. Put the hinge together once, in an Assembly of its own above the
door's, and give a **Part** the hinge as its **Shape**. It goes where that part goes, all of it, as one rigid thing.

- **Each shape in it is named by the way to it:** `left hinge.flap` and `right hinge.flap`. That is how the bodies, the messages
  and the files tell one from the other. A part with no name is shown as `part 2`, but nothing can be joined to it by that: a pick on it
  names it, or give it a name.
- **Click a shape in it** and the whole hinge is selected. Click again and you are inside, on that part of the hinge itself; a change there changes both
  hinges.
- **Its joints work inside it.** Open the hinge's own joint and both hinges open, and whatever is
  [joined to a flap](/swarf/how-to/join-parts-so-they-move/#joining-to-a-part-inside-another-assembly) goes with it. A joint left free inside is held where it is drawn, and the door's inspector says so, under **Free inside**.
- **Colours:** a shape has one colour wherever it is used. A Custom colour on the part paints the whole hinge.

An assembly can't be in itself, however far down, and Swarf names the part that would put it there.

## Adding shapes and sizes later

Another shape later? With the assembly selected, or nothing, add it as usual: it goes just above the assembly, ready for
a part to place.

Both the Offset and the Angle take [expressions](/swarf/tutorials/make-it-parametric/), so a lid whose Angle is `-inputs.lid_angle` opens as you change that number.

To see one, open **Example: a hinged box, put together as an assembly** from the palette and change **lid_angle** in its
inputs.

## What you should see

- **Each part is a body of its own** in the view and in the list of bodies, by its name. Parts of one shape have one
  colour; set a part's **Colour** to **Custom** to give it its own.
- The row says how many parts there are and which is **grounded**: the one that stays still while [**Explode**](/swarf/how-to/join-parts-so-they-move/#see-how-it-goes-together) moves
  the others out from it. It is the first, unless another's **Grounded** is on. Suppress the grounded part and the row
  says nothing is grounded, and why.
- **Work on a part's face or edge and the shape itself changes.** Pick an edge of `pin 1` and add a Fillet: it goes on
  `hinge pin`, so `pin 2` has it too. The panel says so before you do it. The same goes for anything you add
  with a part selected. Where a shape comes from a loop, a list or a function there is no one step to add to, and Swarf
  says that instead of guessing.
- **Parts that overlap are warned of,** by name, with the volume they share. Parts that only touch aren't. The inspector's
  **Overlaps** line sums it up. See [parts that overlap](#parts-that-overlap) below.
- **Volume** is the parts' volumes added up, so what two parts share is counted twice.

## Parts that overlap

Two real parts can't be in one place, so where two of them share space the assembly says so: "pin 1 and base overlap:
they share 12.3 mm³". Move one, or cut room for it in the other. Next to nothing doesn't count, as parts that only touch may
seem to share that much by rounding:

- **Any two parts** must share more than a millionth of a cubic millimetre, and more than a thousand-millionth of the
  smaller one. A layer thinner than a millionth of a millimetre may count as a touch, however wide it is.
- **Where one is a mesh,** what they share must be thicker still: more than the rounding in a mesh file: about a hundred-thousandth of a
  millimetre for parts 100 mm across. A file with fewer figures than most (some text STLs have only four decimals) is rounded more than that,
  so parts that only touch may be said to overlap by a very little once one is turned.

Some parts are meant to: a pin pressed into a hole a little too small for it, or a plain rod standing in for a threaded
one. Write the other part's name in either part's **Meant to overlap**, with commas between several. That pair is no
longer warned of, though the inspector still shows what the two share. Any other pair still is.

The names are kept to. If the part is renamed or deleted, or the two no longer overlap, the assembly says that the name
excuses nothing, so an old excuse can't hide a new mistake. A name that two parts have excuses neither, and capitals alone don't tell
two apart: give each a name of its own.

With [an assembly inside](#one-assembly-inside-another), every shape in it is checked against the parts outside it, and named by the way to it: "left hinge.pin
and door overlap". Write that whole name in **Meant to overlap**, or `left hinge` alone for anything in it. Two parts inside one assembly
are checked there, not again out here, so say there what they are meant to overlap.

If Swarf can't work out whether two parts overlap, it says so and why, and never takes them as clear:

- **A mesh that isn't closed** has no inside, so whether another part is in it can't be told.
- **Meshes with very many triangles** where they meet, long thin ones above all, may be too fine to compare.
- **A solid's curved face within 0.01 mm of a mesh** is too near to tell, as the solid is turned into triangles to compare the two. A few faces,
  such as the inside of a hollowed loft, are harder to follow, and the message gives the larger distance. A
  mesh of a rod in a hole of its own size is one such, and so may be a part with rounded lower edges standing on a mesh. **Mesh to solid** makes the mesh a solid, for an exact answer.
  Once one names the other in **Meant to overlap**, nothing is said of a pair that is only too near to tell. A pair that couldn't be checked for any other reason still
  is.

A volume shared with a mesh is "about" so much where a curved face makes it less than exact. It isn't given where the mesh isn't closed, or has pieces
that overlap one another just there.

Overlaps are worked out after the assembly is shown, so a change or a drag never waits for them. While a big one is still being compared, its
**Overlaps** line says "still looking for any". An export waits until it is done.

To see where two parts overlap, or how close the others come, run [**Check fit**](/swarf/how-to/check-that-parts-fit/).
Of a pair both have checked, they always say the same.

## A bill of materials

Select the assembly, and add a **Bill of materials**. It lists each kind of part, how many there are, the volume of one, its
size as it was drawn, its colour and the parts that use it. An assembly inside is counted shape by shape. To have it as a spreadsheet, select it and choose **Export as
CSV…** from the palette. The volumes and sizes are in the document's units, which the headings give.

Parts are one kind where they place **the same shape, called the same, in the same colour**, however each is turned:

- **A mirrored part is another kind,** as a left hand and a right hand are.
- **A part with a colour of its own is another kind,** so red bolts and blue bolts are counted apart.
- **Two shapes drawn apart are two kinds,** even if they come out alike. Where their volume and size are the same, the
  bill points it out: place one shape in all of those parts to have them counted together.

It also says which parts it left out because they are suppressed, and which are one shape twice in one place and so perhaps
counted once too often. A volume or a size it can't work out is left empty, and it says that too.

In the CSV, a name that begins with =, +, - or @ has an apostrophe put before it, so that a spreadsheet reads it as a name
and not as a sum to work out.

## What comes out

- **STEP** keeps the assembly: its name, and each part in its place with its colour. A STEP names a shape, not each place
  it is used in, so two pins alike are both written as `hinge pin`, and the banner says which. Give each a colour of its
  own to have it written by its own name.
- **3MF** and **glTF** have an object for each part, by its name; a glTF has the colours too.
- **An assembly inside** stays one: a sub-assembly in a STEP, one object in a 3MF, so a slicer moves it whole, and one node in a glTF, each with its parts in it.
- **STL** and **BREP** have the shapes in their places, but not which is which, and the banner says so.
- **C#** builds the same assembly with Kerf, gives the same warnings of parts that overlap, and writes the same bill of
  materials.
- **CSV** is the [bill of materials](#a-bill-of-materials).

**To print, select a part's shape**, not the assembly. Parts put together have no one way up, so the
[print checks](/swarf/how-to/will-it-print/) refuse an assembly, and an export of one isn't turned for the bed.

## If it goes wrong

- **"It places base as it was before a later step, … , changed it":** a step after the one the part names has changed the
  shape. After an If or a loop it says "which may change it". Give the part's Shape the later step. If you mean both, place both, each in a part, and nothing is said.
- **"… are one shape in one place, so they look like one part":** one was added and not yet moved.
- **"Its parts … each say they are the grounded one":** only one can stay still. Turn Grounded off on the others.
- **"… isn't a colour":** a custom colour is `#` and six figures, as `#d94a4a`.
- **"Nothing was added: Fillet works on a shape, and box is an assembly":** an Assembly isn't a solid, so a Fillet, a Cut
  or a Move of one is refused. Select one of its parts, or the shape itself, and add it there; to move a part, set its
  Offset. A sketch or a surface can't be a part.
- **"… is an assembly, and a face or an edge is of one of its parts":** a joint's frame has to be on one shape. Choose the part inside, as `left hinge.flap`.

A part stays where its Offset and Angle put it. To have it follow another part, or turn or slide against it,
[join them](/swarf/how-to/join-parts-so-they-move/).
