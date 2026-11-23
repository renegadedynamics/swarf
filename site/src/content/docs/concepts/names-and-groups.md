---
title: Names and groups
description: Names let nodes use each other's results, and groups gather nodes so each part of a design keeps its own names.
sidebar:
  order: 2
---

A name is how one node finds another. Names are optional: most nodes in a chain need none, because they're given the
node before them when you add them. Name a node when something further down will use it, or when it's a size you'll
want to find and change. (A node further up that something uses is shown by name, and Swarf names it if it had none.)

## Names

Name a node in the graph, in its row: double-click where its name goes (or select it and press **F2** or **Enter**),
type, and press **Enter**. **Esc** leaves it as it was ([every key](/swarf/reference/shortcuts/)). A selected node with no name shows a faint *name* there. A name:

- is unique where it lives. Two nodes in the same place can't share one, and Swarf says in the row which node already
  has it.
- can't contain a dot or a bracket, because those reach into groups and lists (below).
- can be changed at any time. Nodes that use it follow, because they refer to the node, not the text.

A good name says what the thing is: `plate`, `wall`, `top edges`, `hole spacing`. It also becomes the variable's name
when you [export the graph as C#](/swarf/concepts/files/).

## Groups: nodes together, with names of their own

A **[Group](/swarf/reference/operations/structure/value-group/)** node holds a block of nodes, shown indented beneath
it, under **nodes**. Nodes outside reach the named ones with a dot: `bracket.width`. Groups can hold
groups, as deep as you like. (Before Swarf 0.2, a group was called an object.)

Names inside a group **belong to that group**. A base and a lid can each have a node called `body`, and nothing gets
confused: from outside, they are `base.body` and `lid.body`. The inspector's list of sources shows nodes inside groups by
those full names, so you can't pick the wrong one. Inside a group, `body` means that group's own `body` first.

To reach past it, a reference inside a group can start from **`parent`**, one group out, or **`root`**, the top of the
graph: inside the lid, `parent.body` is the `body` the lid itself can see, and `root.body` is the one at the top. The
graph writes each reference in the shortest form that can't be mistaken, so you'll see `parent.body` in a node's
description wherever plain `body` would mean another node. That's also why `parent` and `root` can't be names.

Nodes inside a block can see out: a node in the lid can use `width` from above the lid. Nodes outside can't see in,
except through the group's name.

A group's **shape** is the last node in it that makes one: a solid, a sketch, or a list of them. Numbers, yes-or-nos,
vectors and selections don't count, so a group can end with its sizes. A part built in a group is that group's shape,
so the group is the finished part:

- **By name:** a Cut whose tool is `lid` cuts the lid's finished shape, while `lid.wall` still reaches inside.
- **As the node before another:** a node added after the group, such as a Move, works on its shape, as after any
  other node.
- **In the view and in exports:** select the group's node and the view shows its shape, as that node's, so you can pick
  on it. The inspector says what it is.

A group with nothing in it that makes a shape, such as `inputs`, has no shape. That's fine until something uses it
where a shape goes, which then says so. If the group's shape fails, the group fails with it, rather than quietly
showing an earlier shape. To see several parts together, put them in a **List**.

A **[List](/swarf/reference/operations/structure/value-list/)** is the same idea without names: each node is an item,
reached by its position from 0, as `holes[0]`, `holes[1]`.

### Putting nodes in a group, and taking them out

To gather steps you've already made, select them, side by side ([several nodes at once](/swarf/concepts/the-graph/#several-nodes-at-once)),
and press **Ctrl+G** (**Cmd+G** on a Mac), or choose **Group these** in the palette or the row's menu. They go into a
new group in their place, named `group1` (rename it with **F2**), selected and open. It is one step: **Ctrl+Z** puts
them back.

The model doesn't change. What used them from below still uses the same nodes, reached in the group:

- a node that used the **last** of them that makes a shape now uses the **group**, whose shape that is: plate, pin and
  cut grouped, the Move after them works on `group1`;
- a node that used **another** of them, or used one as something other than a shape, reaches it **by a path**:
  `group1.plate`. A node a path must reach and that had no name is named, as any node others use is, and Swarf says so.

Some selections can't be grouped, and Swarf says why rather than group them differently: nodes that aren't side by
side (select those between too, or drag them together first); the last node of an If's branch, a loop or a function,
whose owner gives that node; a node in a List that something uses whole (in a List, a group is one item, so the List
would hold fewer); a named node that fails (a group fails with any node it holds by name); and a sketch's own lines.
Grouping the graph's last node asks first, as the graph's result is then the group: the view and STL, 3MF and STEP
exports show its shape, as before, but the exported C# gives the group.

**Ungroup** (**Ctrl+Shift+G**, **Cmd+Shift+G** on a Mac, or the group's menu) lets a group's nodes out into its place
and takes the group away, again as one step. What used the group as a shape uses its shape's node; a path into it,
the node it reached. Where something uses the group as a whole (an If given it, a function's group input), it isn't
ungrouped, and Swarf says what uses it. A name inside the group that's taken outside it is given its next number
(`body2`), and said. Group these, then Ungroup, gives back exactly what you had, but for a name given on the way.

### Changing a value several nodes share

With several nodes selected, a value they all have, a figure or a choice of the same name and kind, is shown once in
the inspector: three Boxes' **Height**, or a Box's and a Cylinder's. Where they hold different values it says **mixed**,
and lists them. A figure typed there is written to all of them in one step. Only plain figures and choices are shared:
a value worked out from a name or an expression, a choice read from a table (a Hole's size), and planes, vectors and
selections are each node's own, and the inspector shows the one the view shows.

## The inputs and derived habit

A design with more than a couple of sizes is easier to follow, and to change, when the sizes are gathered at the top
rather than scattered through the nodes. A habit that works well (and the one Claude follows when it builds a graph for
you):

1. **A group called `inputs`** at the top, holding the numbers you set: `inputs.width`, `inputs.height`,
   `inputs.wall`.
2. **A group called `derived`** after it, holding the numbers worked out from them: Number nodes holding expressions,
   such as `inner_width` as `inputs.width - 2 * inputs.wall`.
3. **A group for each part**, such as `base` and `lid`, each with its own nodes and its own `body`.
4. **The finished design at the end**, outside the groups, putting the parts together, so the graph's last node is
   the whole thing.

One or two numbers can just be plain named nodes at the top; it's when there are many that the groups pay off. To make
a design wider, you then change one node in `inputs` and watch every part follow.

![A graph with an inputs group and a derived group expanded at the top, then a base and a lid group, each with a body node.](../../../assets/generated/screens/inputs-derived.png)

## Parameters

A top-level [Number](/swarf/reference/operations/values/value-number/) node can be marked as a **parameter of the
graph** in the inspector. Parameters are listed together in a strip above the graph, for quick changes, and become the
arguments of the method when you export the graph as C#.
