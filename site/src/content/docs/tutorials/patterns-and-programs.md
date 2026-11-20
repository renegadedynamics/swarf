---
title: "5. Patterns and programs"
description: Repeat a feature with a pattern, then with a loop and a function, and choose how many from the top.
sidebar:
  order: 5
---

Parts often repeat a feature: a row of holes, a ring of bosses. Swarf has two ways. A **pattern** copies a solid
along a line or round an axis, in one node. A **loop** runs nodes again and again, and can do anything a node can; with
a **function**, a few nodes become one operation of your own. About twenty minutes.

## A row of holes with a pattern

1. Start a new graph and add a **Box**, `90` × `24` × `6`, named `plate`.
2. Add a **Cylinder**, **Diameter** `6`, **Height** `20`, its **Origin** **Centre**, so it goes through the plate.
3. Add a **Move**, **By** `-36`, `0`, `0`: the first hole's place, near the left end.
4. Add a **Pattern in a line**: **Step** `18`, `0`, `0`, **Count** `5`. Set **Result** to **Cut** and **Target**
   to `plate`.

Five holes, 18 mm apart, cut from the plate in one node. Check **Target**: it must be the plate, not the cylinder the
pattern copies. [A row or a ring of holes](/swarf/how-to/a-row-or-a-ring-of-holes/) covers rings too.

## The same with a loop and a function

Open the palette's **Example: a plate of holes, made by a loop and a function**.

![The hole plate example: the length and number of holes at the top, the Repeat node's body, and the plate with five holes.](../../../assets/generated/screens/hole-plate.png)

Read it from the top:

- **`length` and `holes`** are marked as **parameters**: the numbers you'd change.
- **`pitch`** and **`half`** are worked out from them: the length divided by the number of holes, and half the length.
- **`plate`** is a box whose length is `length`.
- **`drilled`** is a **Repeat** node: it runs the nodes in its **body** `holes` times. Each pass works on the last
  pass's result, starting from its **From**, the plate, and its variable counts the passes from 0.
- In the body, a **Number**, `x`, works out the hole's x as an expression, `(pass + 0.5) × pitch − half`, so the holes
  are spread evenly about the middle; a **Vector** makes it a position.
- The last node calls **Hole**, a function of this graph's: a cylinder of a diameter, moved to a position, cut from a
  shape. Functions are listed in the palette with the operations, and their nodes can be edited like any others.

Now change `holes` to `7`, or `length` to `120`: the loop runs again with the new numbers, and the holes stay evenly
spread.

## Which to use

- **A pattern** when the copies are the same and evenly spaced: one node, quick to read.
- **A loop** when each pass works something out (a position, a size that grows), or makes something a pattern can't.
- **A function** when the same few nodes are used in several places, or you want to give them a name.

[Programs in the graph](/swarf/concepts/programs-in-the-graph/) explains values, conditions, loops, lists and
functions.

**Next:** [designing with Claude](/swarf/tutorials/designing-with-claude/).
