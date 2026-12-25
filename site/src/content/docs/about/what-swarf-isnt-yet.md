---
title: What Swarf isn't (yet)
description: What Swarf doesn't do, why, and when it might, from Swarf's own plan of work.
sidebar:
  order: 2
---

Swarf is for designing things you'll 3D print, cut or machine. This page says plainly what it doesn't do, why, and when
it might. The "when" comes from Swarf's roadmap, which sets an order of work, not dates: where it says "after 1.0",
that's all there is to say, and none of it is promised.

## 2D drawings

**What's missing:** drawings for a workshop, with views of a part, dimensions and tolerances, as engineering CAD makes
them.

**Why:** Swarf is for people who make the part themselves. A 3D printer's slicer takes 3MF or STL, a CNC program takes
STEP, and a laser takes the outline itself, so a drawing is seldom what a maker needs, and drawings and tolerances
matter less here than in engineering CAD.

**What there is instead:** Swarf exports a sketch or a flat face as SVG or DXF, at true size, for a laser or vinyl
cutter
([exporting](/swarf/how-to/export-for-3d-printing-and-other-cad/#for-laser-and-vinyl-cutters-svg-or-dxf)). In the view, hidden edges can be drawn
dashed, and [measuring](/swarf/start/the-window/#measuring) gives sizes.

**When:** after 1.0.

## Linkages and motion

**What's missing:** parts joined in a closed loop, such as a four-bar linkage; dragging a part itself about, as its joints allow;
motion played as a film; and an assembly inside another that still moves there (it goes in as [one rigid thing](/swarf/how-to/put-parts-together/#one-assembly-inside-another)).

**Why not yet:** a loop needs a solver for joints from Kerf, the kernel Swarf is built on.

**What there is instead:** an **Assembly** [puts parts together](/swarf/how-to/put-parts-together/), and
[joints](/swarf/how-to/join-parts-so-they-move/) let them turn and slide, as long as they run out from a fixed part without closing a loop. A
joint's value can be an expression, so one number can open a lid. **Place against** puts one shape on a face
of another, flush with it or with their axes in line, and keeps it there when the other changes; an assembly warns of parts that
overlap, and **Check fit** shows where, and which are too close ([check that parts fit](/swarf/how-to/check-that-parts-fit/)); and an exploded view
pulls the parts out along their joints to look at.

**When:** before 1.0.

## Relief from an image

**What's missing:** a picture made into a relief on a flat face or a sketch's plane: a base thickness and a relief
depth, dark high or light high, embossed into a face, engraved into it, or a plate of its own, a lithophane among them.

**Why not yet:** there are two ways to make it, as exact curved surfaces through Kerf or as a mesh, and which works well
enough, at what sizes and how finely, isn't known. It's to be tried first, and the way chosen from what that finds.
Until then, Swarf would rather not have it than have one that's slow or quietly wrong.

**What there is instead:** text can be engraved or embossed ([engrave or emboss text](/swarf/how-to/engrave-or-emboss-text/)),
and a photograph or a scan can be laid on a plane at its true size, to draw a sketch over
([draw over a picture](/swarf/how-to/draw-over-a-picture/)).

**When:** not before 1.0. It's among the work planned soon after 1.0, on flat faces first and curved faces later still.

## A screen reader in the browser

**What's missing:** the web app can't be used with a screen reader.

**Why:** the web app draws everything, its buttons and lists as well as the model, on one canvas, so a screen reader
finds nothing in it. The only way round that is a hidden copy of the window's lists and controls in the page, kept in
step with it, which is a large piece of work of its own.

**What there is instead:** the desktop app, which gives every control and every node a name for a screen reader
([with a screen reader](/swarf/start/the-window/#with-a-screen-reader)). That page says what hasn't been tried yet: no
one has used it with VoiceOver, Narrator or Orca on a real window.

**When:** after 1.0.

## Not done yet, planned before 1.0

Among the things on the way, but not in Swarf yet:

- **A signed installer for Windows**, so that Windows doesn't warn the first time
  ([download](/swarf/download/#before-10)). Swarf's macOS releases are signed and notarised.
- **The promise about files:** from 1.0, every later Swarf opens every file. Until then, a file saved by a preview may
  not open in every later version.
- **The public web app**, open to everyone. Until then it's by invitation ([the web app](/swarf/download/web-app/)).
- **Swarf in other languages:** German, French, Spanish, Brazilian Portuguese, Italian, Polish, Dutch, Japanese,
  Simplified Chinese and Korean, translated by AI and marked as such until someone who speaks the language has
  reviewed it. The guide is translated after 1.0.
- **More sample models**, among them a generator for Gridfinity bins ([examples](/swarf/about/examples/)).
- **A guided first project** in the app, on a real part, and an optional tour after it.

## Planned after 1.0

Besides relief from an image, 2D drawings and a screen reader in the browser, the roadmap names these for soon after
1.0, with no dates:

- a fit profile for your printer;
- a model's parameters as a customiser, then a page to share one;
- deeper selectors, and repairing one when a change upstream breaks it;
- text on curved faces;
- splitting a part with connectors;
- a shared library of functions;
- fillets whose radius varies, and shells with a different thickness for each face;
- variants of one part;
- colour by body in 3MF;
- checks that an assistant can assert;
- curated hardware;
- the basics for laser cutting.

A 3D mouse is planned on Linux before 1.0. On Windows and macOS it's on the roadmap's later list, once Swarf's own
trial of it has been read over and the maker of the mice's terms checked.

## Not planned at all

Some things Swarf leaves out on purpose, so that it stays a small, clear tool for making parts:

- **CAM and slicing.** Export STEP for a CAM program, or 3MF and STL for your slicer.
- **Simulation, generative design, photoreal rendering and sculpting.**
- **Mass estimates.**
- **Cosmetic threads.** A thread in Swarf is a real one.
- **One-shot text-to-CAD**, and an AI that fills in a sketch's constraints for you. Swarf shows what is still free to
  move instead. Claude can help you design, step by step, if you want it to ([Swarf with Claude](/swarf/claude/the-chat-panel/)).
- **A canvas of nodes and wires**, a scripting language of Swarf's own, or a ribbon, workbenches or modes. The graph is
  a list you read top to bottom, it can be a program when you need one, and it exports as C#.
- **Accounts, cloud storage, licence keys, metered AI or paid export.** Your files are `.swarf` files on your own
  computer. The web app's beta asks you to sign in only because it's by invitation.
- **A vendor's catalogue** of parts.

## Not in the plan either way

**Sheet metal** (flanges, bends and flat patterns) is neither planned nor ruled out: Swarf's roadmap doesn't name it.

If something you need isn't here, or you think it should be, write to
[swarf@renegadedynamics.co.uk](mailto:swarf@renegadedynamics.co.uk).
