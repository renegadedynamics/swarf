# Picks that last: a design

*29 December 2026. The owner agreed its four choices the same day (What's decided, below). Step B12 of [the plan for Kerf 0.14](kerf-0.14.md): designed for Swarf 0.14.0,
first built in 0.15.0. The rest, the file's form included, is **proposed** until it is built. It builds on selectors (C14 in [conventions.md](conventions.md)), and is also
the two steps that C14's file format is waiting for before 1.0: S-3, "made by" followed through later steps, and S-20,
"derived from" and "where … meets".*

## The problem

A maker picks the front edge of a bracket and rounds it. Swarf keeps a **rule** that finds the edge ("top edges, the last along
Y") and remembers what the edge looked like. When the bracket changes, the rule is run again, and Swarf compares what it finds with
what it remembers. A pick that goes astray is nearly always said (C14 lists the few cases known that aren't). But it still goes astray: add a taller boss
and "top" means the boss. The maker has to pick again.

What the maker meant was "the edge where the front of the bracket meets its top". Nothing in Swarf can say that today.

## The idea

**Name each face by where it came from,** and find it by that name after every later step.

- A face of an extrusion is named by its sketch line: "the side from line *front* of Outline, made by Bracket".
- An edge has no name of its own. It is **where two named faces meet**: "where Bracket's *front* meets its *end*".
- A round is named by the edge it replaced: "Fillet 1's round, of the edge where *front* meets *end*".

A name comes from the node that made the face, and from something in that node which the maker controls. It never comes from a place, a
size or a number in a list, so moving, stretching and adding things don't change it.

Kerf 0.14 does the hard part. A face given a **tag** keeps it through later operations, by Kerf's own record of what became of each
face. Swarf puts the tags on as each node is worked out, and asks for them back when a selector needs one.

## What the maker sees

Little that is new. Picking works as it does now, and the bar shows the rule that was found:

> 1 edge picked, kept as: **where Bracket's front meets its end**

- The other rules that fit are still in the list beside it: "top edges" is right for somebody who wants *every* top edge, including those added
  later.
- In the inspector, a name is a step like any other, and steps can follow it: "Bracket's front, the largest".
- Nodes and lines are shown by their names. Renaming either changes the words and not the pick.
- When a name finds nothing, the node says what happened, and offers to pick again: "Line *front* is no longer in Outline."

## What has a name

| Made by | Faces it names |
|---|---|
| Extrude | **start**, **end**, and a **side** for each line, arc or curve of the sketch |
| Revolve, Sweep | the same; no start or end where it closes on itself |
| Loft | **start**, **end**, and a side for each line of the first sketch, where Kerf says which side it became |
| Box, Cylinder and the other solids | **top**, **bottom**, **front**, **back**, **left**, **right** or **side**, as the solid was before it was moved |
| Fillet, Chamfer | the **round** or **slope** of each edge, by the faces that met there |
| Shell | the **inside** of each face, and the **rim** of each opening |
| Hole | its **wall**, **floor**, **seat** or **slope**, by the point it was drilled at |
| Cut, Join, Intersect | nothing new: a pocket's wall keeps the name it had on the tool |
| Pattern, Mirror | every name again, with **which copy** |
| An imported solid | nothing: it has no history, so today's rules are used |

Rectangle, Polygon and the other sketch shapes name their sides, as a box does.

## When the model changes

| What happens | What the pick does |
|---|---|
| The face moves, grows or is trimmed | found, with nothing said |
| Something else is added or taken away | found, with nothing said |
| The face is cut into pieces | every piece has the name, so all are selected. The number has changed, so Swarf warns, as it does now |
| Two faces become one | that face has both names, and either finds it |
| The face is cut away | an error on the node that used it: "nothing is left of Bracket's *front* after Cut 2" |
| Its line is deleted from the sketch | an error, naming the line |
| Its line is split in two | the name stays with one half; Swarf warns, as what it selects is no longer as remembered |
| Kerf can't say what became of it | an error: "Kerf can't tell which face is Bracket's *front* after Split". **Never a guess** |

The last four stop the node. Falling back to a rule of another kind would be a guess shown as an answer.

**What is remembered stays.** A selector still remembers what it selected and still compares (`expect`). A name says which face it is, and
the memory checks it, so a fault in either is caught by the other. Where a name finds the face, the memory no longer has to work out where it went. That should end
most of the warnings Swarf gives today when nothing is wrong, such as when a pitch is made wider.

## In the file

Two new steps, stored as data like the others:

```json
{"step": "from", "node": {"node": "yvp6kqqrrf"}, "what": "side", "of": "front"}
{"step": "meets", "faces": [ [ …steps… ], [ …steps… ] ]}
```

- `node` is the node that made the face, by its id, which never changes. It may be any node before this one. That lifts the limit on **made by**, which can only
  name the selector's own shape today.
- `what` is one of a fixed few words (`start`, `end`, `side`, `round`, `inside`, …), and `of` says which, where there are several: a sketch line's name, a point,
  or for a round the two faces that met.
- `copy` is added inside a pattern: a whole number, which may be an expression, as a group's number can.
- `meets` takes two lists of steps, each selecting faces, and gives the edges between them.
- **Made by** follows the same path, without a `what`: everything the node made that is still there.

Files saved by 0.14.0 or earlier don't change, and their selectors go on working. Nothing is converted, as only the maker knows what was meant.

## How it works inside

- **Tags are put on as each node is worked out,** always, not only where a selector asks. What a node gives mustn't depend on who reads it, or cached results
  would differ.
- **A tag is a short made-up word** and a table held with the result says what each stands for, as Kerf allows 32 characters. They
  start with a mark that a maker's own point names can't have, as those are Kerf tags too.
- **Kerf's warnings about Swarf's own tags are not shown.** Losing a name matters only to a selector that uses it, and that says so.
- **Extrude's far end, a round, a shell's inside and a copy get their tags after the operation,** from Kerf's record of it, since a tag alone doesn't reach
  them (below).
- **Exported C#** writes `WithTag` where a face is made and `TaggedFace` where it is used, only for names that are used. It is clearer than
  today's helpers.

## What was tried

On Kerf 0.14.0-preview.1, 29 December 2026, with a plate whose outline's four lines were tagged:

| Tried | Result |
|---|---|
| Extrude (with and without a taper), Revolve, Sweep, Loft | each side has its line's tag |
| Cut, Join, Mirror, Fillet, Chamfer, Draft, Offset, Shell, a face moved | every tag is kept, on every piece |
| A side cut away | the tag is gone, and Kerf says so |
| Two flush boxes joined, all their faces tagged | 6 faces and 12 edges, as with no tags: **naming faces doesn't change the model** |
| Ten cuts in a plate with 100 holes, all 106 faces tagged | no slower. Tagging takes 2 ms, and asking for every tag 42 ms |
| An extrusion's far end; a round; the inside of a shell | **no tag:** Swarf must add it |
| Two copies joined | both have the **same** tags: Swarf must say which copy |
| Scale, Split | **every tag is lost** |

## What Kerf still needs to do

1. **Keep tags through Scale and Split.** Kerf plans both for the stage after 0.14.0 (its issue 138). If the first version comes before them:
   for Scale, Swarf puts the tags back itself, as every face has one counterpart; for Split, a name can't be followed past it, and the node says so.
2. Nothing else stops the first version.

## The first version, in 0.15.0

In order, each a pull request:

1. Names from Extrude, Revolve and the solids; the `from` step; its errors; the file and the export.
2. The `meets` step, and names offered when picking. **From here it is useful.**
3. Names of rounds, slopes, holes and a shell's inside.
4. Copies in patterns and mirrors; names inside loops and functions.
5. **Made by** followed through later steps.

Loft, Sweep and Thicken come after, before 1.0. The file format can then be frozen.

**How we'll know that it works.** Swarf has a test that makes thousands of random edits to ten parts and counts the selections that go astray (`MovedSelectionWalkTests`). The same edits will be run with names. The aim is that no pick by name
ever selects another face without saying so, and that far fewer need picking again.

## What's decided (owner, 29 December 2026)

1. **A name is the first rule offered for one or two picks,** as they mean those very edges or faces. For more, a general rule such as "top edges" comes first
   where it fits them all.
2. **When a named face is cut into pieces, all of them are selected, with a warning.**
3. **When a name can't be followed, the node stops with an error.** The remembered place is never used instead, as it could be the wrong face.
4. **Old selectors stay as they are,** with a button to turn one into a name.
