---
title: Programs in the graph
description: Numbers, sums, choices, loops, lists and functions, all as nodes, so a graph can work things out as well as model them.
sidebar:
  order: 3
---

A graph isn't only a list of shapes. Nodes can hold numbers, work things out, choose between alternatives and repeat
steps, so a design can adapt: more holes when the plate is longer, a thicker wall above a certain size. Each of these
is a node like any other, and each has a direct counterpart in C#, so the [exported code](/swarf/concepts/files/) reads
the same way.

## Values and sums

A **[Number](/swarf/reference/operations/values/value-number/)** node says what it holds, its **Kind**, beside its
box: a **Length** (the default), an **Angle**, or a plain **Number**, such as a count. Its value keeps the unit it was
typed in (`mm`, `cm`, `m`, `in`, `ft`, `°`), and a number typed without one is of the Number's kind: a length in the
document's unit, an angle in degrees, a count plain ([units](/swarf/concepts/the-graph/#units)). A value of another kind
than the Number says is refused as you type it, and a Number whose kind is changed under its value is its error until
they agree.

A Number node can also hold a sum, as an **expression**: `inputs.length - 2 * wall`, `(pass + 0.5) * pitch - half`. Its
units are kept: a length plus a length is a length, a length times a plain number is a length, a length divided by a
length is a plain number. A sum Swarf can't give a unit to, such as a length plus an angle, is the node's error, saying
so. Any number box takes an expression, so a sum used once can be written where it's used; a Number node names it, for
several nodes to use or for the graph to read better. [The graph](/swarf/concepts/the-graph/) lists what an expression
can use.

A **[Vector](/swarf/reference/operations/values/value-vector/)** node makes three lengths into one vector, for moving
things to a place that's worked out. A vector typed into a node, such as a Move's **By**, is the same three numbers:
its **x**, **y** and **z** boxes each take whatever a number's box takes, `wall * 2` or `1 in`.

A function's input can have a default, used where a call leaves it out: a number, an expression of numbers, or for a
vector input, three of them, such as `(0, 0, 5 mm)` or `(min(1 mm, 2 mm), 0, 5 mm)`. A default can't use a node, since
it's worked out where the function is. Changing an input's kind removes a default that no longer fits it, and says so.

## Comparing and choosing

A condition is written as an expression too, straight into an If's **Condition** box: `width > 30 and holes < 5`,
`not (count = 4)`. Comparisons are `<`, `<=`, `=`, `!=`, `>=` and `>` (shown as `≤`, `≠`, `≥`), of numbers of the same
kind (a number typed without a unit beside a length is given the document's unit, as in a sum); `=` allows for a sum's
last digits, so
`0.1 + 0.2 = 0.3` is true. Join them with `and`, `or` and `not`, and use brackets; `yes` and `no` are the two values. A
**[Yes or no](/swarf/reference/operations/values/value-boolean/)** node holds a condition by name, for several Ifs to use,
or as the last node of a While's or an Until's condition block.

An **[If](/swarf/reference/operations/flow/flow-if/)** node has two blocks of nodes, *then* and *else*, shown indented
beneath it. It runs one of them, and its result is the last node of the branch taken. The other branch's nodes say "Not
taken", in grey, not as a failure. A **[Switch](/swarf/reference/operations/flow/flow-switch/)** runs the case whose
value matches, or its *default*.

An If, a Switch and each of the loops has an input called **From**: what it works on. A new one is given the node
before it, like any node's first input, and you can choose another. An empty branch gives From as it is, so an If with
an empty *else* reads "do this, or leave it alone". Inside the branches, a node that refers to the If itself means its
From: the first node you add to a branch is given that. With no From, an empty branch is an error that says so, and so
is a node inside that refers to the If. Groups and lists have no From: the nodes inside them refer to the nodes outside
directly.

**[Is error](/swarf/reference/operations/logic/value-is-error/)** is true when a node failed, so an If can try something
else: a smaller fillet when the larger one doesn't fit, say.

## Repeating

**[Repeat](/swarf/reference/operations/flow/flow-repeat/)** runs its nodes a number of times. Its variable counts the passes
from 0, and nodes inside can use it by name ("pass of `drilled`") to place each copy. Each pass works on the last pass's
result: on the first pass, the loop's **From**; then whatever the last pass made. Inside the loop, a node refers to the
loop itself to mean that running result. So a loop that cuts one hole a pass gives a plate with all the holes.

**[While](/swarf/reference/operations/flow/flow-while/)** tests a condition before each pass and
**[Until](/swarf/reference/operations/flow/flow-until/)** after it. Both stop at a limit of passes (1,000 unless you
say otherwise), and reaching the limit is an error saying so, never a quiet stop. A pass that fails stops the loop,
and the loop's error says which pass.

## Lists

A **[List](/swarf/reference/operations/structure/value-list/)** holds items, reached by position from 0. A loop can
build one as it goes: start from an empty list, and in each pass
**[Push](/swarf/reference/operations/lists/list-push/)** a value onto the running list.
**[Count](/swarf/reference/operations/lists/list-count/)** says how many items there are, and
**[Cut](/swarf/reference/operations/booleans/op-cut/)** and **[Join](/swarf/reference/operations/booleans/op-join/)**
take a whole list of solids as their tool, cutting or joining each in turn.

Select a List node and the view shows **all its items together**, each where it is: nothing is moved apart. Exporting
with the list selected writes them all into one file. To pick faces or edges, select one item's node: picking works on
one solid at a time, so a click on an item in the view selects its node.

![A list selected: a plate and a peg, its two items, shown together where they are.](../../../assets/generated/screens/list-shown-together.png)

### The same part twice

**Every node in a list is an item.** So a node that works on an earlier item, such as a **Move** of the lid added
below the lid, is an item too, and the list has the lid twice: as drawn, and moved. With a box and a lid, that is
three bodies. Swarf warns about it on the later node, in the problems list and in the inspector: "lid appears twice in
parts: as item 2, and as item 3, moved, a Move of it." Under the warning are two answers, each one step you can undo:

- **Edit it in place:** the Move takes the lid's place in the list, and its name, so the list holds the lid once, moved.
  The lid as you drew it moves to just before the list, named `lid_drawn`. Where the Move uses something that comes
  after the lid in the list (a Cut by a peg below it, say), it stays where it is instead. Nothing else changes: a node
  that used the lid as drawn, or that reached an item by its position, still gets what it got before.
- **Keep both, it's a copy:** you meant a second lid. The Move is kept as a copy of the lid, saved in the file, and not
  warned of while that is so: if it later moves something else, it is warned of again. The inspector says so, with
  **Not a copy** to undo it.

A node counts as the same part again when the shape it carries on (a Move's or a Fillet's solid, a Cut's target) is an
earlier item. One that only uses an earlier item, such as a Cut that uses it as its tool, a sketch on its face, or a
part placed against it, makes another part, and isn't warned of. A **Mirror**, a **Pattern**, and a node made with
**Duplicate** or pasted from a copy are copies from the start, and not warned of while the node they copy is beside
them in the list: delete that, and the copy is warned of in its place. A node cut and pasted is the node
moved, not a copy, so it is warned of like any other. Several steps one after another (the lid turned, then
moved) are one warning, on the last, and Edit it in place takes them all out of the list together.

Only a list that is the model is asked: the graph's last node, or a list inside one. A list given to a node, such as a
Loft's sections or a Cut's tools, is what that node works with, so a peg and the peg moved there are two holes, never
warned of. A list in a function's body is said on each call of the function that shows it ("In Pick's body: …"), and
answered in the function: open it, and the warning is on the item there, with its two answers, which change every call
of the function.

## Functions

A **function** is a block of nodes with named inputs, which you can then use as an operation of its own. Make one with
**New function** in the palette. Swarf shows its nodes in place of the graph, under a header with its name and inputs;
**Back to the graph** returns. While you edit it, its nodes show a preview, checked against what that call (or its defaults) remembers, worked out with its inputs' defaults (or a
call's inputs, if you choose one).

A function's nodes see only its inputs, not the graph's other nodes, so it works the same wherever it's used. A new
call's first input is given the node before it, as a built-in operation's solid is, so a call fits into a chain.

## Collapsing and expanding

A node with blocks of nodes (an If, a Switch, a loop, a group or a list) has an arrow beside its number. Click it to
collapse the node and hide its blocks, or to expand it again, so a large graph stays easy to find your way round. With
a node selected, **Right** expands it, and **Left** collapses it, or goes up to the node holding it
([every key](/swarf/reference/shortcuts/)). The palette has **Expand every node** and **Collapse every node**.

A graph you open starts as you left it: the nodes you had expanded are expanded again, and the rest collapsed (a graph
you've never opened here starts with every node collapsed). A node you add with blocks starts expanded, ready to fill. Selecting
a node that's inside a collapsed node, by picking it in the view or from an error, say, expands what holds it. A
collapsed node never hides trouble: a mark beside its name says when nodes inside it failed, have warnings, are still
being worked out, or were added by an assistant. Collapsing is only how you're looking at the graph. It isn't saved in
the file, and it isn't an edit to undo: Swarf remembers it on this computer, or in this browser, instead.

## An example: a plate of holes

Open **Example: a plate of holes, made by a loop and a function** from the palette. It has two parameters, `length` and
`holes`, works out the spacing in Number nodes, `pitch` and `half`, then a Repeat node, `drilled`, calls the function `Hole` once a
pass, each time at the next position along the plate. Change `holes` from 5 to 7 and the plate gets seven holes, evenly
spread.

![The hole plate example, the Repeat node expanded to show its body nodes, the plate with five holes in the view.](../../../assets/generated/screens/hole-plate.png)
