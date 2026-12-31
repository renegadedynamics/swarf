# Changelog

What's new in each release of Swarf, newest first. The [user guide](https://renegadedynamics.github.io/swarf/) says
how to use it all.

## 0.13.0 (not yet released)

More of what Kerf can do ([the plan](docs/kerf-features.md)). Files saved by 0.12.0 don't open: the file's draft is 41.

### New

- **A smaller inspector, if you want one.** Two choices, behind the sliders button beside the node's title and in the palette. **Explanations in the inspector, on or off**
  puts the help text away: hover or press a value's name to read it. **Compact inspector, on or off** makes the boxes smaller, each beside its name.
  Errors and warnings always show. Swarf starts as it did, with both as they were.
- **An axis picked from an edge or a face keeps the way it ran.** A Rotate about a level edge used to turn the other way, without a word,
  when a change tilted the edge by a hair. Now the way it pointed when you picked it is written down, for every input that takes an axis.
  **Turn it round** in the inspector points it the other way. Where the line comes within 5° of square to that way, it can't be told, and
  the node is an error that says so. Where one change turns the line by 30° or more, it warns, as the axis may now point the other
  way along it; a line turned right round, by 180° in one change, looks the same and can't be told. Axis of an edge and Axis of a face have it as **Points**. A file written by hand has to say it.
  Place against's **Axes in line** keeps the way of both its faces the same, so a peg in a level hole no longer turns over.
- **Messages speak your unit.** In a document in inches, every length and place in an error, a warning or a report is in
  inches, in the app, at the command line and to Claude; until now they were in millimetres. Change the unit and they change
  at once. A place says its unit too, "at (20, 0, 5) mm", in every document and in exported C#. Kerf's own words, quoted
  after Swarf's, stay in millimetres and say so; exported C# is in millimetres throughout.
- **Move faces.** Pick faces of a solid and move them out or in: a block made taller, a hole wider, a pocket deeper. It is for a part with no step to go back
  to, such as an imported STEP. The faces beside them follow, a round keeps its radius, and a handle in the view drags the distance. A move that goes too far, or that
  runs into another face or takes in another body, is an error that says which, and how far there is room for where that is known. Bodies that already stand against each
  other don't stop it. Where two holes cut partly into each other, moving anything else is an error, as Kerf would get their crossing wrong; and a ball-shaped dish beside a moved face
  warns that it is carried on straight.
- **The whole smooth run.** Pick one edge and press **T**, or **Smooth run**, to take every edge that carries on smoothly from it: a slot's rim, a rounded outline.
  The rule follows the run after each edit. It says where the run stops at a fork, or at a corner too slight to notice.
- **Chamfer by a ball's radius**, a new Kind: the bevel is cut where a ball of that radius touches both faces, so it reaches as far as a fillet would at any angle.
- **How sure is that figure?** Under the figures in the inspector, Measure and Check fit is a quiet **How sure?** Open it and Swarf says
  whether the shape is exact, proved, or only measured, or that Kerf doesn't say, and which step leaves it so. **Check closely** has Kerf look
  again and prove what it can, while you go on working. **Export with proof…** does the same for a STEP, a 3MF or an STL, and can
  refuse to write one that isn't proved. Anything made from a drawn sketch reads "not known" for now, as Kerf doesn't yet say how sure
  it is of a sketch's faces; its edges can still be checked. Nothing with an imported mesh in it is called exact, and where a step has a
  warning, that is what you are told to read first. Claude is told it too, and `swarf how-sure` says it at the command line, exiting with 2
  where the check finds a fault and 3 where it gives no answer.
- **Assemblies.** An **Assembly** puts parts together: each **Part** names a shape made above it, a solid or a mesh, and says where it
  goes, by an Offset and a turn. A shape can be placed many times, and a change to it changes every part of it; a feature made from a
  part, or a face or edge picked on one, goes on its shape, never on another. A new shape goes above the assembly, for a part to place. Each part has its own name, colour and place in the view. A STEP, a 3MF, a
  glTF and the C# keep the parts apart. Check fit names them. The print checks ask for one part at a time.
- **An assembly inside another.** Give a Part an assembly as its Shape and it is placed as one rigid thing: put a hinge together once and use it
  twice. Its own joints hold it inside. Each shape in it is named by the way to it, `left hinge.flap`, and a joint outside can hold any of them, so a door can hang on a hinge's
  flap. A STEP, a 3MF, a glTF and the C# keep one inside the other.
- **Joints.** Hinge a lid to its box, slide a drawer, or fix a pin in its hole. With the assembly shown, Shift+click a face or an edge on each of two
  parts and choose **Hinge**, **Slide**, **Fix** or another; or keep the parts where they are. The part that moves then follows the other. A
  joint's values take expressions, may have limits, and are free when left empty: the assembly says what is free to move, and a handle in the view drags it, as far as its limits. Joints that close a loop are
  refused by name for now. A **Joint frame** is where a joint holds a part, and warns if it may have gone to another hole or face.
- **An assembly explodes along its joints.** The **Explode** slider takes each part out along the joint that holds it, with whatever is joined
  to it, so you can see how it goes together. Only the view moves.
- **An assembly warns of parts that overlap,** naming both and the volume they share. For a press fit, or a plain rod standing in for a
  thread, write the other part's name in **Meant to overlap**. If that name stops excusing anything, it says so. Where it can't tell whether two parts
  overlap, it says that too, and why. Shapes in an assembly inside it count too, by the way to them (`left hinge.pin`).
  A big assembly shows at once when you change it, and its **Overlaps** line says "still looking for any" until they are worked out.
- **Check fit gives the volume shared with a mesh.** A solid's curved face too near a mesh to tell is said to be, with how near that is: 0.01 mm
  for most faces, more for a few that are harder to follow.
- **Bill of materials.** Lists an assembly's parts: each kind, how many, its volume, its size and its colour. Export it as CSV for a spreadsheet, from
  the app, `swarf export` or an assistant. An assembly inside another is counted shape by shape.
- **What you pick on a suppressed step's shape is kept.** With the last step suppressed, the view shows the shape it hands on. An edge or a
  face picked on that is now a new Fillet's or Shell's first pick, where before it was dropped.
- **An assembly says what looks wrong:** two parts of one shape in the same place, and a part whose shape a later step has changed.
- **A new example, a hinged box,** put together as an assembly with joints. Change its lid's angle to open it.
- **Text along a path, and in a font from a file.** A Text can follow a sketch's line, arc or spline, or go round a closed
  shape: on it, astride it or under it, and on the inside, reading from left to right. Its font can be a file (.ttf, .otf or .ttc; drop one on
  the window), kept in the document, so it looks the same on another computer and in the browser.
- **More shapes in sketches.** **Chamfer corners** beside Round corners; a **Trapezoid** starter; **Superellipse**, a squircle;
  **Hull**, the shape a band stretched round everything drawn would make; **Full round**, the end of a shape rounded or
  scooped right across; and **Line to shape**, which gives lines and curves a width, with sharp or round corners and ends.
- **Text read from right to left warns.** Kerf sets every letter from left to right in the order typed, so Hebrew
  and the like may read backwards, on a plane as along a path; until now nothing said so.
- **Section: a sketch from a plane through a solid.** The cut as faces on the plane, holes as holes, to extrude, offset or
  measure. A plane that misses the solid says by how much; one that only touches it says so; and one along a face at a
  step, where the section changes, warns.
- **Project: a solid's outline on a plane, as a sketch.** The filled shape of a solid or of picked faces (its shadow, with a
  hole where you can see right through), or every line of it, or the edges you pick. Pick faces or edges in the view and
  choose **Project to a sketch**.
- **Points taken from geometry.** Point along a curve is part of the way, or a distance, along an edge or a curve. Point
  where a curve meets a face is where an edge or a curve passes through one; where it does so more than once, it lists the
  places until you choose which. Use either wherever a point goes: a Hole's At, a Move, an axis through a point.
- **Curves in space.** Line in space, Polyline, and Curve through points (a spline, open or closed, its ends free or set
  along a direction) give paths that needn't lie in a plane. Curve from edges makes picked edges one curve. Sweep along
  them, put copies along them, or put points on them.
- **Choose where a curve starts.** Curve from edges has a **Start**: click a corner, or give a point, and a sweep, copies, text or
  points along the curve start there. A corner you pick is followed as the model changes, with a warning where a turn may have
  put the start at another; a point you type stays where you typed it. A circle can start anywhere on it. A point
  a little off the curve, by up to a hundredth of its size, is moved to the nearest place on it (an open curve's nearer end), and a
  warning says how far. One further off is an error saying where it could be. Text can follow a Curve from edges
  made from a sketch. With no Start, everything starts where it did.
- **A curve or a point that changes ends says so.** Point along a curve and Curve from edges remember which corner of the part
  picked edges start at and which way they run, and Point where a curve meets a face remembers which place it took, of how
  many. An edit that changes either, such as a bracket's lower arm made longer than its upper, gives a warning naming both
  places, with a button to accept it, and so does the exported C#. Moving, resizing or turning a part warns only when the
  start or the place really changes. A hole put in a plate says nothing; once the plate is resized as well, it may say that
  it can't be told.
- **Lists of points** are typed in the inspector, a row each: lengths, expressions, or a point from another node.
- **The print checks check the solids beside anything else.** A list that also holds a surface, a sketch or a curve was refused.
  Now its solids are checked, and what was left out is named, as it is when you export an STL or a 3MF.
- **Split by a face:** Split's Plane also takes a curved face, or several faces that join edge to edge, and cuts along
  them where they are. Keep's Top is the side the faces point to. Faces that don't join, or don't reach right through
  the solid, are errors that say so. One flat face still means its whole plane, as before.
- **Shell: Corners.** With the walls Outside, the outside edges can be **Sharp** instead of **Rounded** (the default, as
  before), under More options.
- **Thicken: To one side.** A new Direction that sends every face the same way, the way its **Towards** axis points,
  whichever way each face points; **To the other side** sends them against it. A face with no one side that way (one lying along it, or a cylinder's side more than half way
  round) is an error naming it.
- **Part of a turn:** Cylinder, Cone, Sphere and Torus have an **Angle** under More options, 360° by default: 90° is a
  quarter, its axis still on Z. A Sphere also has **From latitude** and **To latitude**: 0° to 90° is a dome.
- **Extrude up to the next face, or the last:** each point of the profile goes until it first meets a solid (or, from
  inside it, first comes out), or to where it leaves it for good, so steps, bosses and overhangs are each met where they
  are. A solid that isn't across the whole profile is an error. The solid is the Target, or any other given for **Of**.
  A curved face is proved not to turn back on itself on the way: one that does is worked round or refused, and one that
  does by next to nothing, or can't be proved either way, is a warning that says which. **Try for**, under More options, is how long working round
  overhangs may take before it is refused, and Try again tries it once more, as for a loft.
- **Extrude: Direction.** **Slanted** leans the whole extrusion over along an axis (**Along**), under More options. The
  Distance is measured along the slant. It can't be tapered too.
- **Extrude: Corners and Holes, with a Taper.** Under More options, once there is a Taper. **Corners** Rounded rounds
  each corner the taper opens, more the further it goes; Sharp, the default, is as before. It also builds some letters a
  sharp taper can't, and the error for those now offers it. **Holes** can Lean with the outside, so a funnel's walls
  keep their thickness, where they always leaned the other way, as a mould needs. How far a taper can go is worked out
  for the choices made, and a choice that changed nothing says so.
- **More tapers build, and a refusal's advice can be followed.** Some letters (an 8, an h, a large 4) were refused a
  slight taper Kerf can build, with a limit that was wrong. They build now, with a warning that Swarf couldn't check
  the solid's size itself. Every Distance, taper or other choice a refusal offers has been built first.
- **The exported C# refuses a length given for an angle,** such as a 6 mm Taper, as Swarf does. It was built as 6°.
- **How a loft leaves its first section and arrives at its last.** Start and End: free, square to the section with a
  taper, along a direction, or carrying on the faces beside it with no crease, or with their curvature too. A weight
  says how far it goes on that way. Kerf's proof of a curvature end has a time limit; Try for gives it longer, and
  Try again, on a node that ran out, tries it once more as it is. A weight too small to see (under 0.1) is warned of.
- **A loft can close to a point:** put a vector, or a sketch of one point, first or last among its sections. Square to
  the section makes a rounded nose of it, and Along a direction one that points the way you say.
- **Say which points of a loft's sections join.** Give a point the same name on each section and set the loft's Join
  corners to **At named points**: the loft runs from each to the next, and the corners between follow in order. One name on
  each is enough to say where the loft starts. In a sketch, select the point and choose **Name**. For text, an imported
  drawing or a rounded sketch, pick the two edges that meet at the corner and choose **Name this corner**, which adds the
  new **Name a point** step. A step that makes a new sketch notes which names it dropped, and a loft that joins without
  them warns, naming the step. A loft that can't find a name another section has is an error.
- **A loft can follow rails, a centreline, or both.** Follow, under More options. The sides run exactly along each **rail**, a
  curve that crosses every section's outline. A **centreline** is a curve the loft is kept square to, so it bends as a pipe
  does. Each may be a sketch's open curve, a curve in space or picked edges. A loft built off a rail is an error, and a section that
  leans from the centreline is a warning.
- **A ring of sections:** set a loft's Ends, under More options, to **Joined in a ring** and the last section runs on to the first.
  Sections whose corners don't come back to where they started round the ring are refused by shape; name a corner to say how they go.
- **See what a loft did.** Its Result, and a Surface loft's, says how far it bulges past its sections, how far it twists, how it leaves
  the first section and arrives at the last, and how it kept to its rails or centreline. Select it, and violet lines in the view show which point of each section
  is joined to which of the next, a hole's too.
- **A loft says when a section or a rail in its List is off** and was left out, however the list reaches it: through a group, a
  function, a loop or a Push. **Polyline** and **Curve through points** say the same of a point that is off.
- **Patch: a surface across a loop of edges.** Pick the edges round an opening and Patch fills it, flat or curved. It can
  carry on the faces beside it with no crease, and pass through points you give. The node says how close it came to its edges and
  points, and how far it rises. One that folds back on itself, or swells far past its loop, warns; one that passes through itself,
  however narrowly, or can't come near enough, is an error; and where Swarf can't tell, it warns. It warns too of one that reaches outside its own edges, and, on a ball, where either part the loop leaves
  could be meant. **Try for** says how long it may take, 2 minutes unless you choose.
- **A Patch can bend as the faces beside it do,** not only meet them with no crease, so a reflection runs on across the join: set
  Beside the loop to **Carry on faces, curvature too**. The node says how nearly it bends as they do, and warns past 0.1%.
- **Opening in faces: the edge round a hole left between faces,** ready for a Patch to fill. Where there are several it lists them
  until you choose the largest or the one nearest a point. Faces that close all round, and a solid, are said to have none.
  It remembers which it took, as the curves below do where there are several: if a change makes another the nearest or the
  largest, it warns, and so does what is made from it. The same one grown or moved a little is followed.
- **Bridge: a curve that joins two others smoothly,** with no corner and bending as each does, to sweep along, to follow as a loft's
  rail, or as a Patch's free edge.
- **Curve on faces** lays a curve on faces, straight along a direction or square to them. **Curve where faces meet** follows the line
  where one face passes through another. **Curve from two views** makes one curve in space from a plan and an elevation. Each says how
  near it lies to where it should, and stops at its **Try for**. A smooth closed one closes smoothly, so a Sweep follows it all
  the way round, and every corner of a path is kept.
- **A Sweep along a curve through many points is right,** in itself, its mesh and what is cut from it, up to a very large one. Where Kerf can't keep to the path, the Sweep warns that it is likely
  wrong.
- **Springs of a square wire that keep facing their axis are made.** A few of many turns are refused, as Kerf can't show them to be clear of themselves; the message says to
  make a shorter one and join copies.
- **A Patch that is refused can be given a Tolerance,** under More options: how far off its edges it may be. The message says when it would help,
  and what to give. Left out, it is as near as it always was.
- **Enclose: a solid from the faces that close round it.** Put patches, other surfaces, sketches and faces picked on solids in a
  List, and Enclose makes a solid of them, or joins it to a target or cuts it from one. A gap is an error that says where it is and how wide.
- **Surfaces.** A **Surface loft** goes through open curves, such as lines, arcs and splines in sketches or in space, or edges
  picked on a solid, and makes a surface: a sail, a wing's skin, a curved lid's underside. **Thicken** makes it a solid,
  and **Split** cuts a solid along it. **Move**, **Rotate** and **Mirror** place it, and the side it faces goes with it. It has
  no volume, so everything else that works on solids refuses it by name.
  The view shows its back darker and striped. It exports as STEP or BREP; STL, 3MF and glTF say why they can't hold it.
- **Don't bulge**, beside Smooth and Straight, keeps a loft's sides between its sections. The three are one choice,
  Between sections, in place of Ruled.
- **Sweep through several sections.** Further sections, under a Sweep's More options, is a List of sketches it passes through
  after the first: a duct that goes from square to round, a pipe that narrows. They are spaced along the path for you, or
  left where you drew them. Holes are kept, and it never swells or pinches more than 1% past its sections, down to a thin
  web or wall. A section turned far from the one before it, which the sweep doesn't turn with, is warned of.
- **Turn a sweep to face a rail**, a second curve beside the path: a twisted bar, a handrail that stays level. A rail that
  isn't beside the whole path, or meets it, is refused or warned of.
- **Such a sweep says what it did**, under Result: where its sections are, how far it turned and tilted, how the bend it comes
  nearest to folding at compares with the profile's reach, and how near the rail comes.
- **Export as glTF** (`.glb`), to show a model on a web page, in a presentation or in Blender: the same triangles as a
  3MF's, each body with its name and a colour from the view's palette, sharp edges sharp and curved faces smooth, at its
  true size and the right way up. In the palette, `swarf export FILE gltf` and the assistants' `export`.
- **Export as BREP** (`.brep`), Open CASCADE's own exact format, for FreeCAD, build123d and CadQuery. It holds no unit,
  names or colours, and the export says so.
- **Import BREP** (`.brep`, `.brp`): its solids, each a body, read as millimetres, with a note of the size read, as the
  format says no unit.
- **Import glTF** (`.glb`, or a `.gltf` that holds its own data) as a mesh, as a 3MF's: each part a body, named and
  placed as the file's scene has it, turned Z up and converted from metres. Swarf warns where the size is unlikely for a
  part, and refuses a file compressed or kept in several, saying how to export it instead. Parts the file hides are left out
  and said, and an extension Swarf doesn't read is named.

### Changed

- **A shell that doesn't really close is an error.** A wall too thick for the curve of a bowl or a vase stopped short of the opening,
  and the solid was made with only a warning. Swarf now measures whether the wall reaches each open face and refuses if it doesn't, with how far short it
  stops. A shell that closes to within its tolerance still builds.
- **A shell that holds more than its walls could is an error.** Kerf can shell a round bar cut by slanted planes with up to twice the
  material it should have, and say nothing. Swarf works out the most walls that thick can hold, and refuses a shell over it. A solid
  with lofted or other free-curved faces isn't looked at.
- **A Sweep with a Rail, or through several sections, is held to the path as a plain one is.** A profile left where it is but
  off the path is an error, and one leaning more than 10° from square is warned of.
- **An edit elsewhere no longer starts a slow step again.** A long loft or Boolean the edit doesn't touch carries on, where
  each quick edit stopped it and began another, and several copies could run at once and slow each other.
- **An input that may be left out can be taken away again**: choose Not given in its list (a Sweep's Keep facing, an
  STL's unit), or empty a number's box (a reference image's distance).
- The command line and the assistants say a node's quiet note as `NOTE`, no longer as `WARNING`, wherever they show it.
- **A solid stored inside out in a FreeCAD document** is turned round and said, as in a BREP. It was left out. (Kerf turns
  a STEP's round itself as it reads it, and doesn't say so.)
- **An imported solid whose faces don't close** (one is missing, say) is said to be so: a FreeCAD document's is left out
  and the rest brought in, where the whole document was called damaged, and a BREP is refused, saying which body it is.
- **Exported C# sweeps along edges picked on a solid.** It built, then failed as it ran.
- **Exported C# refuses a STEP that holds no solid**, as Import STEP does.
- **Exported C#: a Split that misses says so,** as the node does: an error where nothing is on the side kept, a warning
  where nothing was split off.

### Fixed

- **Check fit no longer misses an overlap where a part is a mesh,** 0.12.0's known fault: two thin plates that overlap at a corner, two meshes that
  share a plane, or a part where two pieces of a mesh overlap. Meshes that only touch are no longer said to overlap when they are turned. If you
  relied on its answer for a mesh, check again.
- **Round corners keeps a hole made of two curves.** A drop-shaped hole with one corner was filled in without a word. Kerf 0.13 rounds
  it rightly.
- **A menu stays open.** One opened by a right-click on a node, or with Shift+F10, closed by itself when a volume or a result
  arrived a moment later.
- **Every closed path takes regions metres across.** Kerf couldn't settle on a point inside one, and the node failed.
- **Claude Desktop and Claude Code find a Swarf opened after them.** They looked once, for half a second, as they started, and
  from then on said Swarf wasn't open. They look again whenever a tool needs the open graph.
- **What an export says it rests on is what is in the file.** A hidden body no longer counts as lower than the face put on the bed,
  in the message, the Print panel or the print checks, and a face on a hidden body is said to be hidden.
- **A list of nothing but points** is refused for a STEP as what it is ("2 points and nothing else"), not as empty.
- **A STEP holds an imported mesh as often as it is shown.** One listed twice, or listed beside itself, was written once, unsaid.
- **A selection that moves to another hole of the same size says so.** Chamfer the last hole of a row and suppress that hole, and the
  chamfer went to the hole before it without a word. A selector now remembers which others there were like those it chose, and
  warns if it takes one of them, naming the one that went and the one it has. So does the exported C#. It also tells a part turned by any angle, mirrored,
  or with its cutters turned from a selection that moved, so many ordinary edits that warned for nothing no longer do. What it remembers goes
  along with each edit that changes nothing of its selection, so a long run of edits is told as well as one; and once it has warned, it
  says so until you remember the selection, choose again, or put the part back. Where several edits were made while a selection couldn't be worked out (a step
  before it in error, say), it asks you to check it. An axis taken from a hole or an edge says when its part was turned over under it, so
  that it now runs the other way along the part.
- **A half turn or a mirror that puts an outline back exactly** says nothing of a curve given no start, as the curve is where it was.
- **The status line names the button under the keyboard pointer.** Moved from one button beside the picks to the next, it went on naming the
  first. What a screen reader says was right.
- **A sketch's distance to a line is drawn square to the line,** where it is measured. It was drawn slanting to the line's middle, with the right
  figure on it.

### Kerf 0.13

Swarf is built on Kerf 0.13.1. What that changes in a model:

- **A loft to a point follows a rail from anywhere on the shape,** where it was refused unless the rail started at a corner.
- **A curve through points that starts or ends along a direction may change shape,** usually by a percent or two of its length and
  by a third at most. It used to change when it was turned; now it doesn't.
- **A round side of a loft is one face,** where it was two halves: a loft of circles, or a round hole through any loft. A
  selection that remembers those faces says it has changed.
- **Said now, where nothing was:** a chamfer or fillet that takes too long to work out, a sweep's section that starts off
  square to the path, a part so large that fine detail may be lost, and a gap closed as edges are joined.
- **A pin or a boss lost to a round is said.** A Fillet or Chamfer that takes away faces its edges don't touch warns, and marks
  where they were. So does an Offset that shrinks a sketch until a hole closes round part of it, as the mouth of a C does, and that part is lost.
- **More shells build outside a turned free-form shape:** a bowl leaning out took walls up to about 5 mm, and takes them up to about 30. Past that
  its wall can't reach the rim, and the shell is an error.
- **An outside shell of a turned spline no longer warns of its rim.** Kerf 0.13 makes the rim exactly. Over a lofted side it is still a little
  out of round, and still said.
- **More tapered letters are checked.** Kerf can now offset letters such as A, so a taper of them no longer says it couldn't be checked.
- **A STEP file says where it is less exact than it claims:** edges further from their faces than it states, and a solid that isn't closed.
- **A figure says how it is known.** How far a patch is off its edges, or a loft off its rails, says "as measured" where Kerf
  measured it closely and didn't prove it.
- **Try for is Swarf's own limit now,** and stops a loft or a patch as it did. A longer time also lets Kerf do more of its proof.

## 0.12.0 (not yet released)

The first release, built on Kerf 0.12.1. Swarf's version follows Kerf's: Swarf 0.12 is built on Kerf 0.12, and a later
Swarf 0.12.x is a fix on the same Kerf. 0.1.0, 0.2.0 and 0.11.0 were never released, so this one holds what they were
to: what Kerf 0.12 changed first, then 0.11.0's and 0.2.0's work, then what the 0.1.0 candidates had. "Before" below
means a development build or one of those candidates.

### Known fault

- **Check fit can miss an overlap where a part is a mesh.** With an imported mesh (an STL or a 3MF), it can say two parts are
  apart, or only touch, when they overlap: two thin plates that overlap at a corner, for example. Don't rely on its
  answer for a mesh; look at the parts together as well. Solids aren't affected. To be fixed in 0.13.0.

### Fixed since the third release candidate

- **A shell opened through a face whose edges were rounded first is an error.** Kerf leaves it closed over and says nothing, so a
  box rounded all over and then shelled with its top open would have printed with a lid on. Shell the solid, then round its rim.
- **A sweep's sketch drawn above or below XY goes to the path's start.** With Profile **At the start** it was swept as far ahead of the
  path as it was drawn above XY, skewed, with nothing said: a spring of 2 mm wire, its circle
  drawn 5 mm up, held 534 mm³ for 635. Now its height makes no difference. A sketch that isn't level with XY is refused there, where a tilted one came out too thin; place it across the path and choose
  **Where it is**.
- **A sweep's sketch left Where it is, but off the path, is said.** Behind the path's start or past its end, it is refused; at more than
  10° off square to the path part-way along it, the sweep is made and warns that it is thinner than the sketch.

### Kerf 0.12: changed since development builds on Kerf 0.11

- **Sweep: Turn with the path is gone.** Kerf 0.12 has no Frenet frame for a sweep. For a thread's or a spring's
  profile on a helix, set the new **Keep facing** to the helix's axis (Z), and the profile keeps facing it. Left
  unset, the profile twists as little as it can. A file that still sets Turn with the path shows an error on the node.
- **Sweep: the Transformed corner is gone.** Kerf found it lost volume without saying so (half of it at a right
  angle). Corners are now **Round** (the default) or **Mitred**. A file that asks for Transformed shows an error on the
  node rather than being given another corner.
- **Loft: Kerf's new loft.** A loft of circles has two side faces where it had one, some lofts twist differently, and
  selections on a loft may need remembering again.

### Kerf 0.12: new

- **Loft: Join corners.** By shape (the default) joins each section's corners to the ones most like them, whichever
  corner each section was drawn from; In drawing order joins them from the corner each was drawn from, as before.
- **Notes from Kerf.** What Kerf says is worth knowing but needs no attention (its new "info") is shown as a note,
  never a warning: first, a Boolean Kerf made a second way and checked sound.
- Messages for Kerf 0.12's new refusals: a profile too large for a bend or corner of its path, a closed path with
  sharp corners, an axis to keep facing that runs along the path, a split that can't say which side a piece is on.
  New warnings: a profile tilted to its path by Keep facing, and a loft that bulges past its sections.
- A loft refused because a section lies edge on says which section.

### Kerf 0.12: changed

- **A shelled turned part may say Kerf measured its box.** Kerf 0.12 no longer calls a box known where it can't prove
  it, and a shell of a turned spline profile is such a case: the shell is right, and Swarf says what Kerf says about
  its box. Kerf has been asked to prove these boxes.
- **A chamfer or fillet wider than a face beside its edge is made** where it was refused: it runs past the face's end,
  cut where the part is, and says so, with the most that keeps the face. One wider than a wall cuts through it, and
  says so too.
- A colour or size Kerf refuses is said as Kerf refusing it, as Kerf now says, not as a bug in Kerf.

### Kerf 0.12: fixed

- **Up to a face** says Kerf's own refusal where splitting by the face fails, instead of saying the face doesn't lie
  across the profile's path.
- **A hole into a bore's wall** on a Mac no longer says it couldn't check what lies behind it.

### Where it runs

- **Linux (x64), as an AppImage:** `Swarf.AppImage`, the whole app in one file, updating itself as the installers do.
  The first time it starts, it offers to add itself to your applications menu, with its icon, and to open `.swarf`
  files; the palette adds or removes that whenever you like, and a second copy asks before taking the menu entry from
  the first. Where its folder isn't yours, updating asks for an administrator's password, and Swarf says so first; an
  update that fails is said at the next start, with the reason.
- **Intel Macs:** `Swarf-osx-x64-Setup.pkg`, a package of its own beside Apple silicon's, signed and notarised the same
  way, updating from a feed of its own. The Intel app run on Apple silicon (through Rosetta) says it's the wrong
  package. The `swarf` command line comes for Intel Macs too, as `swarf-osx-x64.tar.gz`.
- **Both are new,** and tried so far only by the release's automatic checks, not yet on a real Linux desktop or Intel
  Mac: the AppImage is started there and made to open and draw a graph; both Mac apps are started (the Intel one under
  Rosetta) and must show their window, work out a graph and make the same shape ready for the view as the others, but
  the build machines have no OpenGL to check the view's drawing with. Reports are welcome.
- **A 3D view with no OpenGL says so,** rather than stay blank: that it hasn't drawn yet, once the window has been shown
  a while, and that it can't, with Avalonia's words, when Avalonia reports it; either goes if the view starts drawing.
  On Linux a machine without a graphics driver, or a VMware guest, draws through the OpenGL it has (Mesa's software
  renderer, or VMware's) where Avalonia would refuse it; `SWARF_AVALONIA_GLX_BLACKLIST=1` restores Avalonia's choice
  if that crashes or glitches.
- **On Windows, an update no longer takes `.swarf` files back** from a program you've since chosen to open them with,
  and uninstalling removes Swarf's own `.swarf` registration whatever you chose, so nothing is left pointing at a
  program that's gone.
- **A failure or a question in the banner stays until you've dealt with it:** what's said meanwhile waits its turn,
  and the banner says how many messages wait. A question your own click asks for (Save before closing? Delete
  plate?) is shown at once, and the message it covers comes back once you've answered. An update that didn't happen
  is said in the offer to try it again.
- **On Linux, Use Swarf in Claude Code** gives the command for the `swarf` released on its own, as the one inside the
  AppImage moves each time it starts.

### Kerf 0.11.0

- **Swarf is built on Kerf 0.11.0,** Kerf's one rename before 1.0. The C# Swarf exports uses its names (`Angle` for
  every angle, `Placement`, `Axis3D`, `GeometryKind`, `Text.Make` with `ModelTextOptions`, …), so a program exported by
  an earlier Swarf needs those changes to build against it.
- **A chamfer by a length and an angle is at that angle** to its first face wherever the faces meet, or Kerf says it
  can't be made. Before, it was at that angle only where the faces met square, and Swarf warned elsewhere; the warning
  has gone.
- **Kerf's warnings travel with the shapes they're about,** so each is said once, by the node that met it, however the
  shape is used after.
- **Check fit trusts a Boolean Kerf made again and says is exact,** where before it called the pair not checked.
- **Placing a part says the overlap isn't known where Kerf's Boolean warns,** as it now passes those warnings on: a box
  placed flush on the outside floor of a shelled bowl was said to overlap 1% less than it did.

### Kerf 0.9.0

- **Swarf is built on Kerf 0.9.0.** Thickening a curved face inwards past its centre, and extruding, revolving,
  sweeping or thickening something with no faces, now fail saying why, where Kerf 0.8.0 gave a wrong or empty solid;
  edges or faces picked from another copy of a shape are refused, not ignored; and a chamfer's time limit holds on a
  busy machine. Models that worked give the same results as before.

### A graph of nodes

- **Name nodes in the graph,** in their row: double-click the name, or press F2 or Enter, and type. A name already taken
  is refused there, saying why. The inspector no longer has a name box, leaving room for the settings that matter.
- **On a Mac, the delete key deletes the node.** It used to take fn+delete, as the Mac's delete key reaches the app as
  Backspace. In the graph, the view and the problems list it now deletes the selected node, asking first as before if
  others use it. On Windows and Linux Backspace still doesn't delete a node, as in their own apps; Delete does.
- **The node's keys are the node's only where you're working on the node.** Delete, Backspace, cut, copy, paste and
  duplicate act on the selected node in the graph, the view and the problems list, or just after clicking a button. If
  you've clicked into anything that holds a value of its own (a box you type in, text you can select, a checkbox, a
  choice, a slider), wherever it is, they are its keys and the node is left alone. Ticking a checkbox in the inspector
  and pressing delete used to delete the node, and so did Delete after choosing in one of the view's drop-downs.
  Enter and Space now press a button you've just clicked, rather than naming the node or opening the palette.
- **A group's block is called "nodes",** not "properties", which suited them better when groups were objects.

- **Sheets are now graphs, and rows are nodes:** on screen, in the guide, on the command line, for the assistants and
  in the file. A Swarf model is a graph of steps that use each other's results, shown as a list; "sheet" suggested a
  spreadsheet, which it isn't.
- **0.2 doesn't open 0.1's files.** The file format changed with the names (version 3). A 0.1 file is refused with a
  message saying so, never opened wrongly. Only Swarf's owner and one tester had used 0.1.
- **Format 3 files no longer open either.** 0.2's file is format 4, the first of a set of changes that settle the
  format before 1.0. A file saved by an earlier 0.2 build (format 3), or by 0.1, is refused with a message saying so;
  nothing converts it. While the changes are being made, a file also records which development build's draft of
  format 4 it is, and a build refuses another draft rather than misread it.
- **A file is read strictly.** Anything in a file that Swarf doesn't know (a field, an operation, a parameter, a choice,
  a block, a setting) is refused, saying what and where, never skipped quietly.
- **Choices are kept by a key.** A file stores `"choice": "to-depth"` where it stored the words shown, "To a depth",
  so a label can be reworded without breaking files. The app shows the names as before; assistants and the command line
  take either the name or the key. Text's alignment now reads **Centre**.
- **One word for each idea,** in the app, the file, the guide, the command line and the assistants' tools: Union is
  **Join** (`op.join`), and a Join's, Cut's or Intersect's first solid is its **Target**, as a feature's is; the
  Offset node is **Vector**, and Move's offset is **By**; an arc's Sweep dimension is its **Arc angle**
  (`arc-angle`, and `angle` on the arc), since Sweep is the feature; Outline is **Curve** (`curve.helix`); and the ids
  follow the names: `value.group`, `sketch.drawn`, `flow.repeat`. A selector's fingerprint reads as what it
  selected when made. Files from an earlier development build aren't opened.
- **Every input is a reference to a node; "the node above" is no longer part of the model.** A new node is still given
  the node before it to work on, but that is now an input kept like any other, by the node's id. So **adding a node
  changes no other node** (a Number or a Cylinder put between a plate and its fillet no longer hands the fillet
  something else), and **deleting a node** leaves each input that used it missing, with its node saying what it needs,
  never pointed at the node before. An input with a default (a size, a condition) keeps its reference and says the node
  has gone, since it would otherwise go back to its default unseen. Where a node works on the one directly before it,
  the list joins them with the rail and leaves that input out of the node's text, if it is what the node mainly works
  on; anything else is written, and a node taking two shapes says which is which (`Cut: tool cyl`). An unnamed node
  before is written "the node before"; a node further up is named, and Swarf names it if it had no name. Inside an if
  or a loop, a new extrusion, hole or other feature is joined to what the block works on (in a loop, each pass's
  result), not to the solid the first pass started from. The inspector always names an input, with an arrow at the node before:
  "The node above" is no longer in its lists. A reference to the node directly before now counts as joined however it
  was made, and the rail joins them.
- **Adding a step says what it took over.** A new node is given the nearest node above it that gives what it takes: a
  Number or a selector node in the way is stepped over, the first node of a group looks above the group, and one in a
  function's body takes the function's first input. A node that carries a shape on (a Fillet, a Move, a Cut, an Extrude
  that joins) then **takes that shape's place for every node below it** in its block: add a Fillet to a plate that a
  boss is already built on, and the boss is on the filleted plate. It isn't asked, it's said, by name ("2 inputs now use
  fillet1: boss's face, part's target"), each node marked in its row and each able to be **put back** from the
  message while it is as the message left it. The message stays until you dismiss it or another edit says something
  (a click elsewhere doesn't take it away), and undo and redo bring back what was said with the graph they go to; "Nothing uses cylinder1" is said too, for a new node in the middle that nothing uses. A Box,
  a Sketch, a Number and anything else that makes something of its own still changes nothing below it.
- **A new Join, Cut or Intersect has the right operands.** It takes the node before it as its **tool**, and as its
  **target** the nearest solid above the tool that the tool wasn't made from, and that isn't a moved copy of the tool:
  the order parts are built in, the body, then the tool, then Cut. (It took the node before as its target, and had no
  tool.) **Swap target and tool** in the inspector exchanges them, and puts back what the wrong guess took over below,
  saying so. The tutorials no longer correct them by hand. The same goes for the sketch Booleans.
- **Deleting a node that others use is asked first,** naming each and what becomes of it ("Delete cut1? fillet1 will
  round plate instead"), with "Don't ask again". A node that used it is handed what it worked on (a deleted Fillet's
  solid, a deleted Cut's target), where it has that and it fits; every other input that used it is left missing. A
  node nothing uses is deleted at once. If something changes while the question is open, it is asked again.
- **Removing a switch's case is asked first, and adding one is said,** with what the switch now gives for that value;
  **removing a function's input is said,** naming each use and call, and asked first where a call gives it.
- **A sketch dimension driven by a deleted number fails, naming it,** where it went on solving with one more degree of
  freedom.
- **A move never changes what a node uses.** Alt+Up, Alt+Down, Alt+Right, Alt+Left and dragging keep every input as it
  was: what a node uses comes up with it and what uses it goes down with it, worked out from what each node really
  uses. The rail is a picture of the references, and a node put between two of them leaves the lower one's input as it
  was, now named in its row. A first node that works on what its
  block starts from is no longer held first. A move that changes what a block gives (an if's branch, a loop's body, a
  function, a group's shape, a list's items) is asked first: "Move box2? test's then branch will give eased instead."
  (Until now such moves were refused without Shift, and a group's shape changed with no word.)
- **A run moves whole.** Grab a run of joined steps (a plate, its fillet, its chamfer) by any of its rows, or move one
  of them with Alt and the arrows, and the whole run goes, head and tail, in its order, still changing no input; before,
  a run dragged by its middle left its head behind. A step that meets another run passes the whole of it, so no run is
  left split on the way. While dragging, every row of the run lifts, and the legend says "holding the whole run of 3:
  Ctrl+Shift for this node alone, as it is; Shift for it alone, spliced". Afterwards Swarf says how many moved, and
  how to move one alone: "Moved 3 nodes, the whole run eased is in: plate, eased, softened. To move eased without its
  run: Ctrl+Shift with the arrows or as you drag moves it as it is; Shift splices it." The run is what the rail joins,
  inside its own block. The assistants' `move` still moves the one node it names.
- **Ctrl+Shift moves one node as it is** (Cmd+Shift on a Mac): with the arrows, or held while dragging, the node goes
  alone, nothing re-linked, every input as it was, even where that leaves its run split.
- **Shift splices.** In place of moving a node on its own, re-linking whatever worked on the node before, Shift takes
  the node out of its chain as deleting it would (what used it is handed what it worked on) and puts it in where it
  lands as adding it there would (it works on the node before its new place and takes that node's place below). It is
  asked first, naming every input that changes: "Splice fillet1? fillet1 will round plate; cut1 will cut from fillet1."
  Only a node that carries a shape on can be spliced. A splice to the top of a block no longer removes an If's or a
  loop's From in silence.
- **Cut, copy and paste:** Ctrl+X, Ctrl+C and Ctrl+V (Cmd on a Mac) cut, copy and paste a node with its blocks, within
  a graph or into another opened since. A paste is a duplicate: new ids, references inside it pointing inside it, and a
  name kept where it's free. What it used that can't be seen where it lands is taken away and said ("1 input is
  missing, as what it used can't be seen where it was pasted: box2's height"); such an input's error says so, not that
  something was deleted. So is a reference to an If or a loop that would mean something else where the copy lands
  (what the block works on inside it, its result outside). A pasted call of a function calls the function it called:
  where the graph has none of that name, the function comes with it; where it has a different one, the copied one comes
  under a free name, and that is said.
- **No node can use what it can't see.** No move, splice or paste leaves a reference to a node below its user, inside
  another node's block, or a loop's count outside that loop, and a file holding one is refused on opening, naming where.
- **The assistants' `move` never changes an input.** Its reply says "No input changed." and lists what moved with it;
  to change an input, an assistant sets it.
- **A move refused names nodes where the maker sees them,** and a Box or a Number used outside can't be moved into an
  If or a loop by any gesture, so its refusal says what to do instead: "To have one inside, copy it and paste the copy
  there; or first change what uses it."
- **Reordering the parameters is said.** The C# export's method takes them in the graph's order, so an edit that puts
  them in another order says so: "The exported method's arguments are now holes, length."
- **No edit can leave a graph that can't be saved.** Swarf checks each edit before making it, and an assistant's
  `input(name)` outside a function, or for an input its function hasn't got, is refused saying which inputs there are.
- **An input whose node was deleted says what it was,** and never falls back to its default: a box whose length was
  `plate.length` reads `(missing: was plate.length)` and fails with "Length needs a length: plate was deleted", where
  it kept a reference to a node that had gone. So nothing in a graph, or a file, refers to a node that isn't there.
- **The last node of a block is its owner's result,** and changing it is no longer silent: adding a node at the end of
  an if's branch, a loop's body, a function or a group says what the owner now gives, and deleting it is asked first.
  A list's items are still reached by the references that reached them when one is added or deleted (`parts[2]`
  becomes `parts[1]`).
- **Duplicate** (Ctrl+D, or the palette): a copy directly below the node, with its blocks. References inside the copy
  point inside it (a loop's body to its own loop and pass, a sketch's constraints to its own lines); references to
  nodes outside are kept; a named node's copy takes the next free number (`holes2`). Nothing uses the copy until you
  give it to a node.
- **The file is at draft 5 of format 4.** A missing input is written as what it was; a file that refers to a node, a
  function's input or a loop that isn't in it is refused, on opening and on saving, naming the node. Files from an
  earlier development build aren't opened.
- **A file that begins with a byte-order mark opens.** Some Windows editors add one, and the reader refused it; Swarf
  never writes one.
- **For assistants and the command line,** `add` says every input that now uses the new node, and `delete` every input
  it changed or left missing; both say what a block's owner now gives and what nothing uses. `delete` asks nothing. A
  Cut given only its tool finds its target as a maker's does. `duplicate` is new (`swarf duplicate FILE NODE`).
- **The guide's pages for Join, Cut and Intersect have their pictures again.** They had none since Target was renamed.
- **If, Switch and the loops take From:** what they work on, said by the node and no longer found by its place. An empty
  branch gives it, a loop's first pass starts with it, and inside their blocks a reference to the node means it (in a
  loop, the running result). A new one is given the node before it. With no From, an empty branch is an error.
- **The file holds no `"above"`,** only references by id, so a file's changes show every change of input. Files from
  an earlier development build aren't opened (the draft of format 4 has risen).
- **Exported C# writes every input by name,** and a loop starts from its From. A loop with no From isn't exported.
- **For assistants and the command line,** `above` is a shorthand, read as the node before when it's given and kept as
  a reference to that node; `show` and `describe` name every input.
- **Numbers keep their units.** Type a length in `mm`, `cm`, `m`, `in` or `ft`, or an angle in `°`, and it stays as
  typed, in the graph, the inspector, the file and the assistants' replies; units mix in one sum, `2 in + 3 mm`.
  **A document has a length unit,** millimetres or inches (**Lengths in inches** in the palette; the status line says
  which): a number typed without a unit into a length is given it, there and then, and results and a sketch's
  dimensions are shown in it. Changing it never changes the model. In a sum, a number without a unit is given the unit
  of what it's beside (`wall + 0.5` is kept as `wall + 0.5 in` in an inch document), and beside `×` or `÷` none; where
  Swarf can't tell what it's beside, it asks for the unit rather than guess. **A decimal comma** is read in a box of one
  number (`2,5`, `2,5 mm`); `1,234`, which could be either, is refused, saying so. **A Number says its kind,** Length,
  Angle or Number, beside its box, and a number typed into it is of that kind. A sum of numbers alone where a length
  goes is in the document's unit (`10 / 2` is `10 in ÷ 2`). What can only fail is refused as you type it, saying what
  to write: `30°` in a length, a length plus a plain number, `1/2 in`, rounding a length. A box shows every figure, so
  `0.015625 in` stays exactly that. In a document in inches the assistants must write every length's unit, and they're
  told every length in inches.
- **A vector is three numbers, each an expression.** A Move's **By** and every other vector takes `wall * 2`, `1 in` or
  `2,5` in each of its x, y and z boxes, and says plainly what it can't read, where it used to ignore it; the "Unknown
  selector" a vector written as a sum showed is gone. A function's vector input can have a default, `(0, 0, 5 mm)`, and
  any input's default can be a sum. The C# export writes millimetres, with what you typed beside it: `50.8 /* 2 in */`.
- **A sketch is solved from its nodes,** not by writing them as its text and reading that back, so the text an
  assistant reads and the sketch that's solved can't differ. Every sketch solves as before. When an assistant or the
  command line rewrites a sketch's text, a dimension sized by another named dimension now keeps pointing at it (it was
  left pointing at nothing), and a dimension sized from outside the sketch keeps its place. A point, line, circle or
  arc whose name has a space, `#`, `=`, `:` or a bracket in it still can't be solved, and now says why.

### Holes, screw tables and choices a parameter drives

- **A Choice node:** a named choice, as a Number is a named number: "M3 or M4", "plain or countersunk". Give it to a
  node's choice from the list ("From screw"), make it a parameter of the graph, and one change sets every node that
  uses it; the exported C# takes it as an argument and switches on it. A Choice can drive only a choice that has every
  one of its options, and one that arrives as something else is the node's error. Its options, like a size's name,
  can't hold a comma or " of ", and typing matches them in any case (`m3, m4` is M3, M4).
- **The screw sizes are in your document.** A Hole's size is a row of the document's own screw table, copied in when
  you first choose it (from your own rows if you've kept one, else Swarf's), so a file makes the same holes on every
  machine whatever a later Swarf ships. A size given to a function's call, or by a Choice, copies its row in the same
  way. Swarf's table has M2 to M12 and #4-40 to 3/8-16, each figure checked against the standard or chart it cites
  (#4-40's free-fit clearance is #30, 0.1285 in; inch counterbores are a 64th of an inch deeper than the head). A
  Hole's inspector shows its size's figures, and changing one changes every hole of that size (open every M3 by a
  tenth for a printer that prints tight); the row's source then says it was edited, and from what. A figure that looks
  like a slip, a clearance wider than its counterbore, warns. **Keep as my own row** offers your figures in later
  documents too, and to Claude and the command line on this computer; **Forget my own row** takes that back. A size the
  document has no row for is the Hole's error, with **Add M5 from Swarf's table** under it. A row Swarf copied in goes
  again once nothing uses it; one you edited stays until you remove it from the document's table. A new Hole starts at
  M3, or #8-32 in an inch document.
- **Pasting holes brings their rows.** Holes pasted into another document bring the rows they use. Where that document
  has the size already with other figures, its own stand, and the message after the paste names each figure that
  differs, with a button to keep the copied figures for the pasted holes.
- **A Hole's inputs are At and Target:** where the holes go (a sketch's points, a point, or a list of points) and the
  solid it drills. **Fit** gives a tapping hole, the drill for a thread, as well as a clearance hole. How far it goes
  is its **Extent**, as an Extrude's is (it was called Ends): **Through** or **To a depth**.
- **A hole that cuts behind where it starts says so.** The Kerf Swarf is built on cuts a hole as far behind its start
  as in front: a through hole into the inside of one arm of a U goes through the other arm too, and a cross-hole beside
  a shoulder notches the shoulder. The Hole warns (`swarf.hole-cuts-behind`), saying how much it cut there; the next
  Kerf cuts one way, and your file won't need to change.
- **Exports are made to the document's own settings:** an STL's or a 3MF's facets stand no further than 0.02 mm off the
  true surface, and turn no more than 15° from one to the next along a curve, where Swarf used Kerf's coarser
  defaults. Both are in the document, set with nothing selected in the inspector, so the same file exports the same
  mesh from the app, the command line and Claude. The Kerf Swarf is built on can't take a tolerance in millimetres, so
  small holes on a large part are meshed much finer than they need, and the file can be five to ten times larger: the
  guide's export page says so, and raising the tolerance makes it smaller.
- **With nothing selected, exporting writes the model you see.** Where the graph ends in a sketch begun for the next
  feature, a plane or a number, an export, the print checks, Check fit and `check` take the last node that makes a part,
  the one the view shows as the model, where an export used to refuse the last node as not a solid; and they say which
  node they took (`swarf.model-end-taken`). The same from the command line and Claude. An imported mesh counts as a
  part of the model. A selected node is exported as before, and one the format can't take (a sketch, for an STL) is
  refused, saying so, where it used to export the last node instead: **Esc** clears the selection to export the model.
  An SVG or DXF still takes a sketch drawn last.
- **A file opens with nothing selected,** where it selected its last node: the view shows what it did, and exporting
  takes the model. **Esc** now ends by clearing the selection, after the picks, several selected and focus.
- **For assistants:** `settings` and `table` tools (and `swarf settings`, `swarf table`, with `mine=keep|forget`);
  `parameter` takes a Choice.

### Planes and axes

- **Planes and axes are values.** Where an operation takes a plane, it takes XY, XZ or YZ, moved along its normal
  (`XY + 5 mm`), a plane node, or **a flat face picked in the view**; where it takes an axis, X, Y or Z, an axis node,
  **a straight edge, or a round face** (a hole's or a cylinder's, which stands for its axis). So a part can be
  **mirrored about its own side face**, **turned about a hole's axis**, patterned round a boss, split by a face, and
  drafted about its bottom face. Mirror, Split, Draft, Place, Rotate, Revolve and Pattern round a circle each take one
  plane or axis, where they took a choice of three through the origin and an offset. Kerf's normals stand: XY's is +Z,
  XZ's is −Y and YZ's is +X.
- **A Revolve turns about its sketch's own vertical,** the up-and-down of the plane the sketch is drawn on, through the
  sketch's origin, unless you choose another axis: so a Revolve straight after a new sketch makes a solid, on XY, on a
  face, or on a face at a slant, and when the sketch is put on another plane, or moved, turned, placed, offset or
  made into regions, the revolution goes with it. A fixed axis that isn't in the sketch's plane is still used, and the
  Revolve warns that the sketch is swept round a line outside it. The
  inspector's Axis list offers The sketch's vertical and The sketch's horizontal first; X, Y, Z and the rest stay
  where they are. A sketch across the axis, or on both sides of it turned more than half a turn, is said before the
  solid is made, with the axes it could turn about. Files from an earlier development build aren't opened (draft 14
  of format 4: a Revolve with no axis turned about Z).
- **Work planes and axes:** five new operations, under Planes and axes in the palette: Offset plane (a plane moved along
  its normal), Plane of a face (its origin the model's, or the face's centre), Axis of an edge, Axis of a round face,
  and Axis through a point. Name one to use it in several nodes.
- **A face stands for a plane by one rule,** Swarf's, the one Kerf is given: its normal out of the solid, its origin the
  model's origin dropped onto it, X along the model's X on a face nearer flat than upright, else Y up the model's Z. A
  box's top, front and right faces are XY, XZ and YZ; every side face stands upright; a face that is resized doesn't
  move it. A face at 45°, such as a chamfer's, always follows the first rule, so resizing a chamfer never turns a sketch
  on it. A selection of one flat face remembers its frame, and warns if the frame turns by more than 30° (a face
  tilted past 45°, where the rule changes), or if the face now faces another way (flipped over, or tipped).
- **An axis from an edge or a round face points one stated way:** up (+Z); for a level one, towards +X; else +Y; never
  the way the model happened to be built, so a hole drilled down and one drilled up turn a part the same way. A positive
  angle turns anticlockwise seen from the axis's tip, and the inspector says which way the axis points ("the axis of the
  cylinder face of bore, pointing up (+Z)"). For the other way, give a negative angle: Revolve and Pattern round a
  circle now take one too, from −360° to 360°.
- **Place on a plane and Place on a face are one Place** (`sketch.place`), taking a sketch and a plane, which may be a
  face. **Sketches placed on faces land differently:** by the rule above, so a sketch drawn about the origin sits over
  the model's origin, not at the face's centre, and a sketch on a side face stands upright. For the face's centre, use
  Plane of a face with its origin at the face's centre. In the sketched link example, the boss now sits over the slot's
  middle, 1.6 mm from where it was; the part is otherwise the same.
- The inspector has a plane editor and an axis editor: what is set in words ("XY, 5 mm up", "the top face of plate"),
  a list of standard ones, faces, edges and nodes, a plane's distance along its normal, and what it refuses. The
  assistants read and write planes as `XY`, `XY + 5 mm` or a selector, and axes as `Z`, `Z through (10 mm, 0 mm, 0 mm)`
  or a selector, and read back whatever they print. Choosing "picked in the view" waits for a pick, saying what to
  pick, rather than starting with a guess that is at once an error. The C# export
  writes Kerf's planes and axes, and the face's rule as a helper only where it is used. Files from an earlier development
  build aren't opened.
- **Patterns and mirrors about the model, and along a path.** A plane can be **midway between two faces** (Plane
  between two faces: a plate's top and bottom; pick both and choose **Plane between them**) or **a sketch's own
  plane** (Plane of a sketch); an axis can be **a flat face's normal**, through its centre, **a line along any
  direction** (Axis along a direction) or **a sketch's own vertical or horizontal** (Axis of a sketch), and a sketch's
  line as an edge. Every operation that takes a plane or an axis takes them all. A picked flat face offers **Mirror
  about it**. **Pattern in a line runs along any direction** (an edge, a face's normal, an axis node), its **Spacing**
  between copies or first to last, as a sketch's pattern's; its Step is gone. **Pattern along a path** is new: copies
  along a sketch's path (open, or a closed loop), a helix or a solid's edges, spread over the whole path or a set
  spacing apart (or as many as fit), measured along its true length, keeping their orientation or turning with the
  path; the solid itself stays where it is, the first. A path too short, a loop the copies come round onto, turning at a
  sharp corner, and copies that cross are each said. Files from an earlier development build aren't opened (draft 24).

### One operation per idea, and defaults that don't surprise

- **A new Box, Cylinder, Sphere, Cone, Torus or Wedge stands on the XY plane,** centred over the origin, as a part
  stands on a printer's bed, where half of it was below. Set its **Align** to **Centre** to centre it on the origin, as
  for a tool that should go right through a part. (It was called Origin in the first builds of format 4; a sketch's
  origin is a point, so the word now means only that, and `origin` given to a primitive is refused, naming `align`.)
- **Round things are sized by diameter,** the size callipers measure and screws are named by: a Cylinder's and a
  Sphere's **Diameter**, a Cone's **Diameter** at the bottom and **Tip diameter** at the top, a Torus's outside
  **Diameter** and **Tube diameter**, a Helix's **Diameter**. Fillets and rounded corners keep their radius. A size
  whose meaning changed changed its name, so an old one (a Cylinder's `radius`, a Cone's `bottom`) is refused, saying
  what it is now, never read as half the size.
- **Move, Rotate, Join, Cut and Intersect work on sketches as on solids:** Move sketch, Sketch union, Sketch cut and
  Sketch intersection have gone into them. The result is what they were given: a Move of a sketch is a sketch. Typing
  an old name in the palette still finds the operation.
- **A Join, a Cut or an Intersect takes a list as its tool,** joining or cutting each in turn, or keeping what is
  inside all of them: Union all and Cut all have gone into them. An item that misses is named ("Item 1 of the tool cut
  nothing"); an empty list is said, and intersecting with one is an error. A new Cut after a list of moved pins cuts
  them from the plate, never from the pin they were copied from.
- **One Extrude,** of a sketch or of faces picked on a solid: its **Profile**. Extrude sketch has gone into it. Its
  **Extent** is One way or **Symmetric**, which goes half the distance each side, so the solid is the distance long,
  where Both ways went the distance each way and made it twice as long.
- **Offset sketch is Offset.** Thicken's **Both ways** is **Each side**: the whole thickness on each side, where
  Extrude's Symmetric puts half on each side.
- **A new Split cuts through the middle of the solid,** where XY, the bottom of every part on the bed, cut nothing; a
  Split whose plane misses the solid warns, naming the plane.
- **Results that were quietly wrong say so:** a solid with no volume is an error (a circle on XY revolved about Z); a
  Mirror that lands on the solid itself warns; a Cut or an Intersect that leaves the part in pieces warns, as a Join of
  solids that don't touch already did.
- **An assistant using an old operation's name** (Union all, Extrude sketch, Move sketch) is told what does its work now
  and how to give it, and the tools' search finds the merged operations by their old names.
- **An intersection that leaves nothing is an error** that says the two don't overlap, for solids, sketches and an
  extrusion's Intersect alike, where it was an empty shape passed on with a warning.
- **Files from an earlier development build aren't opened** (draft 9 of format 4); one naming an operation that has
  gone says which does its work now.

### What a sketch takes

- **A sketch is drawn on a plane:** its **Plane** is XY, XZ or YZ, moved along its normal if you like (XZ + 10 mm), a
  plane node, or a flat face of the model. On a face it is drawn by the face's frame, the same rule Place and Mirror
  use: its origin is the model's origin dropped onto the face, and on a face nearer flat than upright its X is the
  model's X, else its Y is up the model's Z. With one flat face picked, **Sketch on it** (or Sketch from the palette)
  makes a sketch on that face. Extruding it onto the solid joins that solid, as a sketch placed on a face did. Place stays,
  for a finished sketch put on another plane.
- **Sketch mode looks square at the sketch's plane,** wherever it is, and draws and reads your clicks on it: on a side
  face you draw standing up. It keeps that plane while each change is worked out, so a click straight after another is
  read on the face too; if the plane isn't known yet (the model is still being worked out), a click is held back and
  the bar says why. It shows the sketch's own origin where it is, and **Finish** gives you back the view you had. The
  rest of the model isn't shown behind it yet; that comes with drawing in context.
- **A sketch's points, used after it, are points of the model:** a circle's centre on a side face is a point on that
  face. Its sizes are the same on any plane.
- **Every sketch has an origin,** the point (0, 0) on its plane, which a constraint can hold things to by its name:
  `coincident hole.center origin`, `symmetric a.start b.end about origin`. The starters hold themselves to it, where
  they had a point fixed at the origin (a rectangle, slot or rounded rectangle still has its `centre`), and a click on
  it in sketch mode holds the point there the same way. Nothing in a sketch may be called `origin`.
- **A starter goes where you're drawing:** chosen while a sketch is open, it's drawn into that sketch; with one flat
  face picked, it's a sketch on that face; otherwise a sketch on XY, as before.
- **A new sketch starts empty,** where it started as a 40 × 20 rectangle you usually deleted. It opens in sketch mode,
  which says where to start; an empty sketch is "an empty sketch", with no error or warning, and an Extrude of it says
  it's empty and to draw something in it first.
- **Text takes a plane** as a sketch does.
- **Files from an earlier development build aren't opened** (draft 11 of format 4): a primitive's `origin` is refused,
  naming `align`, and a sketch's origin written as a reference to the sketch is refused, saying it is
  `{"sketch": "origin"}` now.

### Selectors

- **A selector knows the shape it selects of, and Fillet, Chamfer, Shell and Draft have no Shape.** A selector, the
  rule that picks edges or faces ("the edges parallel to Z"), now says which solid or sketch it picks them of, and the
  selection it gives carries that shape with it. So these four take their edges or faces and nothing else: they work on
  the solid the edges are of, and a fillet's edges and its solid can no longer be two different solids. In the
  inspector the selector has an **Of** row, where you choose that solid, in place of the node's Shape row. Extrude,
  Thicken and Place on a face, which already took a selection alone, are unchanged. No model changes: every example
  gives the result it gave.
- **The selector editor shows a selector as it is:** **Of**, how many it selects ("Selects 4 edges."), its steps as
  rows to remove and a list to add from, each saying how many it would leave, and **Show what it selects**, which
  works whatever the selector selects of: a node, a part of a group, a function's input, or the loop it is in. Where
  the node warns that the selection has changed, the warning is there with **Remember this selection**, the one
  button that accepts it; a change that doesn't matter (a box made taller) asks nothing of you. Choosing **A
  selector** for an input always makes one that works: for a Fillet, a Chamfer, a Shell and a Draft it is of the
  nearest solid above, never a sketch, and their **Of** list offers solids only. Steps you type that can't be read
  stay in the box, with what was wrong, until you mend them. The editor's controls have names for a screen reader.
- **A selector always remembers what it selected when made,** so one made from the palette, by an assistant or in an
  example now warns when a change above makes it select something quite different, where before one made from the
  palette or by an assistant never could. It remembers what it selected in the model as it stood when the selector
  was made, however quickly the next edit follows: add a hole above a fillet, and the fillet warns that it now rounds
  five edges where it rounded four. Remembering it the first time is not an edit: a file you only opened isn't marked
  as changed, and nothing is asked when you close it. **Remember this selection** is the only thing that replaces
  what a selector remembers. In a loop, a selector remembers what it selected on the last pass, which is the one you
  see, and which pass that was, and is checked at that pass: a loop given one more pass doesn't warn. Run fewer passes,
  and it is checked at the last, saying which pass it speaks of.
- **A step can take which group from a number.** "The third group along X" can be "the group a Number says", or the
  pass of the loop it is in, so a loop can work on one group after another. Type it in the steps box:
  `.GroupBy(Axis.X)[count]`.
- **An edit says what it leaves unused.** If a change leaves a step with nothing using it (a fillet made to work on
  the plate as it was before a hole was cut, say), Swarf says so and names both: "Nothing uses drilled now: rounded
  works on plate, the step before it."
- **A selector with no rule yet** is a thing of its own, not "all" and not an error: a Fillet, a Chamfer, a Shell or a
  Draft with one gives its solid unchanged and warns ("No edges chosen yet: nothing is rounded."), so the nodes after
  it keep working, and anything else says what it needs ("Extrude needs Faces: no faces are chosen yet.").
- **Swarf never chooses edges or faces for you.** A new Fillet, Chamfer, Shell or Draft, an Edges or Faces node, the
  inspector's "A selector", and a node an assistant adds without saying which, start with no rule. The inspector
  offers rules, each with how many it would select: "Outer edges of the top faces · 4", "Top edges · 5", "All edges ·
  15". Before, a new fillet rounded "the top edges", which after a through hole took the hole's rim too. The bracket
  example's second fillet now rounds the boss's outer edge only, as it always meant to. An Extrude or a Thicken added after a sketch
  takes the sketch; after a solid it chooses none of its faces, offers the top ones first, and, joined to its
  target with nothing chosen, gives the target unchanged and says so.
- **The view goes straight to choosing them.** Add a Fillet (or anything else with edges or faces still to choose)
  and the view shows the solid with a bar above it: "Click the edges to round." Each click picks an edge, a second
  click takes it away, and the bar shows the rule Swarf will keep, in words ("2 edges picked, kept as the rule: top
  edges"), with any other rule that fits to choose instead; **Enter** keeps it, **Esc** puts its edges back as they
  were (redo brings back the rule last shown), and undo takes the whole choice back in one step. The rule is found
  with each click, so the node holds what the bar shows from the moment you pick. Edges picked before you add the
  node are its first picks; **Choose in the view** in the inspector chooses again, from what the
  rule selects now. The node's other values can be set while you pick. You can click straight after adding the node;
  a click on a face's middle while choosing edges says to click an edge; picks kept by number say whether no rule
  fits or Swarf failed to find one.
- **Shift+click in the view adds to the picks, as the guide said.** It picked nothing: Shift held as the button went
  down began a box, and a box that didn't move selected nothing. Only a Shift+drag is a box now.
- **Three new kinds of step:** the edges round some faces (`.OuterEdgesOf(faces(@plate: .GroupBy(Axis.Z).Last()))`:
  the top's outer edges and not a hole's rim; `.EdgesOf(…)`, `.HoleEdgesOf(…)`; several faces taken together, so an
  edge between two of them is neither outer nor a hole's, and the loop that reaches furthest is the outside, even
  where the faces aren't flat; a hole touching the outside at a corner is still a hole), a chain (`.Chain()`: each edge
  carried on along those that run smoothly into it) and the nearest a point (`.Near(10 mm, 0 mm, 5 mm)`, a tie being an
  error; its point stays where it is in space while the part moves). A step's axis can come from an axis node
  (`.ParallelTo(@pivot)`). Suggestions from picks try the new rules first, and the nearest a point after the rest.
- **Made by:** a step that keeps what one node made (`.MadeBy(@drilled)`, "made by drilled"): the wall and rims a
  cut or a hole made, the faces a fillet made, a boss's walls and top, by Kerf's own record of the operation, so it
  finds them however the plate is resized or moved. Pick exactly what one node made, or some of it one more step tells
  apart, and it is offered first. For now the node must be the one the selector selects of; another, a move (which
  makes nothing), an operation Kerf keeps no record of (a shell, a split, a sweep), a loop, or a cut with a list of
  tools is the node's error, saying why, never a guess.
- **A selector remembers each edge or face it selected,** what kind, a point on it, how big and how long (or its
  area), and which ways the faces at it face, and is checked against the solid as it is now: each one it remembers
  must still be best matched, among all the solid's edges or faces like it, by one it selects. So a pick that slips to
  an identical hole beside it warns, even one added later, and so does the inside corner chosen in place of the outer
  edge at a shaft's shoulder; while a box made taller, a plate made longer with its holes kept in place or measured
  from an end, a boss's or a fillet's radius changed, a chamfer made larger, a pocket made longer or wider, and a part
  moved or turned a quarter, don't. Its warning says what is selected in place of what. **Where a change could mean
  more than one thing, it says so rather than guess:** a row of holes measured from one end, the plate grown by
  exactly two holes' spacing, or a part the same every way round, turned, warns "This may not be what was chosen: the
  part changed in a way that fits more than one of its edges", and marks each it could be. A part turned by another
  angle warns, as does a selection of more than 256, by the box round it, at more changes. Selected, a node whose
  selection changed shows where the old selection was, dashed, beside what it selects now, with a legend.
- **In a function,** a selector remembers what it selects with the function's reference case (its inputs' defaults
  if every input has one, else its first call). Its warning is shown whichever call is looked at, saying which case it
  is about, and **Remember this selection** there remembers that case's selection. If that first call is never
  reached (it is in a branch not taken), the node says the case can't be worked out, and nothing is remembered from
  the defaults in its place.
- **A selector whose solid was deleted keeps its steps** and says what it selected of: its row reads `top edges of
  (missing: was plate)`, and its node's error is "The selector's shape needs a solid or a sketch: plate was deleted."
  Choose another under **Of**. Before, the node only said it needed a Shape.
- **The Edges and Faces nodes** hold one selector, shown and edited like any other; use the node by name wherever
  edges or faces go. A Fillet added straight after an Edges node takes it as its edges and works on the solid that
  node selects of: the inspector says which, and you change it at the Edges node's **Of**.
- **Files from an earlier development build aren't opened** (draft 10 of format 4: what a selector selected is kept
  as the shape, `"shape"` (its box, `"centre"` and `"size"`, and the mean of its vertices, `"mean"`), and each element,
  `"elements"`, by its `"type"`, a point on it, `"at"`, its box's `"size"`, its length or area, `"measure"`, and the
  ways it faces, `"facing"`; or beyond 256 the box round them all, `"box"`; in a loop's body, with the `"pass"` it was
  remembered at; and steps may be `"of"`, `"chain"` and `"near"`). A selector is written as a selector,
  with the shape it selects of, its steps as data and what it selected when made, where it was a call holding Kerf's
  text:

  ```json
  "edges": { "select": "edges", "of": { "node": "mcqe73p2a6" },
             "steps": [ { "step": "parallel", "to": { "axis": "Z" } } ],
             "expect": { "count": 4, "types": ["line"], "shape": {"centre": [0, 0, 0], "size": [80, 50, 8], "mean": [0, 0, 0]},
                         "elements": [ {"type": "line", "at": [-40, -25, 0], "size": [0, 0, 8], "measure": 8,
                                        "facing": [[-1, 0, 0], [0, -1, 0]]}, … ] } }
  ```

  A Fillet, a Chamfer, a Shell and a Draft have no `"shape"` argument. `"steps"` and `"expect"` are never left out: each is its
  data, or `"unset"`. Which group a step takes is written as any argument is: `"take": { "number": -1 }`.
- **For assistants and the command line,** a selector's text is unchanged (`edges(@plate: .ParallelTo(Axis.Z))`), and
  is now printed exactly as it is read, wherever a selector goes, so what a reply shows can be set back. The shape is
  always named: `@name`, `above` (the node before), a path (`@parts[0]`) or `input(name)`. `shape=` on a Fillet, a
  Chamfer, a Shell or a Draft is refused, saying that it works on the step before unless the selector names another
  solid. An Edges or a Faces node takes `select=edges(@plate: …)`. `edges(@plate)` is all of them; `edges(@plate:
  unset)` is no rule yet. A group's place may be a number from elsewhere: `.GroupBy(Axis.X)[pass(@holes)]`. Setting
  a selector again as printed changes nothing; a new tool, **`remember`** (`swarf remember FILE NODE`), accepts a
  selection that has changed, and its reply says what changed: "remembered anew: 5 edges where it remembered 4". A
  reply says what a newly set selector selects, and what an edit left with nothing using it. A command that only
  reads a file (`check`, `show`, `describe`) never rewrites it, and says what the file still holds unset.
- **Exported C# is as it was** for nearly every graph: `Fillet(plate, plate.Edges().ParallelTo(Axis.Z), 6.0).Value`.
  A selection that passes through a function's input or result, a list, a group, a branch or a loop is written as a
  tuple of its shape and its edges or faces, `(ModelShape Of, ShapeList<Edge> Items)`, so the code still knows which
  solid they are of. A Fillet with no edges chosen yet is written as its solid unchanged, with a comment saying so.

### Errors and warnings

- **Errors say what to try, and where.** A node that fails says what failed in Swarf's words, naming the operation and
  what it was given ("A fillet of radius 16 mm is too large for 2 of its 4 edges (edges 9 and 11)."), then what to try,
  the edges or faces involved by number and place, and Kerf's own words last, marked "Kerf:", in the inspector and when
  you hover. Kerf's words are never the message any more.
- **"Not run" knows its cause:** the inspector names the node whose failure it waits on, however far down the graph.
- **Kerf's warnings show.** A warning Kerf gave about a solid (a fillet with a crease, a shell whose round corners
  had to be mitred) is now on the node; before, only a sketch's were. Every warning has a code, and its own line.
- **For assistants and the command line,** `check` and `describe` give each error's and warning's code, what to try,
  where and Kerf's words, and under a failure the nodes waiting on it.
- **A failure is drawn where it is.** Select a failed node and the view shows the shape it was given, with the edges,
  faces or points the error concerns marked on it: heavier edges, tinted faces, each labelled as the message numbers it
  ("edge 9"), with a legend in the view's corner. Where Kerf named them they're drawn solid in the error's colour; where
  Kerf named none and they're only what the node was given, they're drawn quieter and dashed, and the legend and the
  inspector say so, so an edge is never shown as at fault when Kerf didn't say it was. Hover a place in the inspector
  and its mark lights up, and the reverse. **Show on the model** frames the view on them. Warnings with places are
  marked the same way, in the warning's colour.
- **One list of problems.** The count at the left of the view's status line ("1 error", "No problems") opens a list
  under the view of every error and warning, the root cause of each failure first, with what to try and, folded under
  it, the nodes waiting on it ("3 nodes wait on this"); errors before warnings. Choosing one selects its node and frames
  its places. **F8** goes to the next problem and **Shift+F8** the previous, as in VS Code, and **Ctrl+'** (**Cmd+'** on
  a Mac) does the same. Every entry can be reached and chosen by keyboard. It follows the model as it's worked out,
  and a problem you fix is gone at once.
- **`check` counts as the list does:** a loop, an if, a group or a function's call that failed only because a node
  inside it did is listed under that failure, not as a second error.
- **Check the model,** in the palette, does what the assistants' `check` does, in the app: the list, with the graph's
  result and any nodes an assistant changed that you haven't looked over.
- **A node that didn't run says what it waits on, by name** ("Not run: waits on round"), in its row and the inspector,
  with **Go to round** to select it. Messages wrap and can be selected and copied, and **Copy** takes the whole of one,
  Kerf's words and its code too, for a bug report. Kerf's words fold away under their label.
- **What did nothing, after a change of size, is said.** A counterbore or countersink that reaches the far side of the
  part is an error, where it gave plain holes as wide as the head; less than 1 mm under the head, or a head reaching
  past the side of the part, warns. A pattern's copies that cut nothing, add nothing or don't touch the target are said
  by number ("1 of the pattern's 5 cuts nothing …: the last, number 5, clear of the target"), solid by solid in a
  pattern of a pattern, and a copy only touching the target cuts nothing. A Join whose tool lies wholly inside the
  target, and an Intersect that keeps all of it, warn. A selector in a loop remembered at a pass the loop no longer
  runs says it can't be checked. A changed selection says another like it is about as near only where one is, and
  names it.
- **A pattern's copies that overlap each other warn,** in a line and round a circle as along a path, whatever the
  Result: "The pattern's copies overlap each other: numbers 1 and 2, 2 and 3, 3 and 4 by 5 mm along the Direction",
  with the least Spacing that stands them apart (10 mm, for 10 mm cubes), or a turn between them that does and how many
  fit round, each checked against the copies before it is given. Copies that only touch say nothing. Where they're meant to overlap (a star of six from one box), the new
  switch **Meant to overlap**, under More options and saved in the file, says nothing of it; the warning's **They're
  meant to overlap** button switches it on. Files from an earlier development build aren't opened (draft 33).
- **A warning Kerf gives in measuring a volume stays with the figure,** for whoever reads it later, rather than being
  not only by the node that measured it, and never by a node that only happened to start the measure for another. The
  node that measured it says it, and so do a part placed into another and a hole's cut where their figures rest on it,
  once each; a Move after a shell doesn't say the shell's again.
- **Every place that measures or checks outside a node says Kerf's warnings,** where before they were lost: Measure, the
  inspector's figures, Check fit, the print checks and the way up, an export (with the file's other warnings), and the
  assistants' describe and check, each once, in Swarf's words with Kerf's code and words. A volume Kerf warned in
  measuring reads "(Kerf warned)" where it is summarised, and a graph row's figure so is marked, with Kerf's words on
  hover, though its node said nothing.
- **Thicken says where a corner comes out wrong.** Faces that meet at a corner are each thickened square to themselves.
  On the outside of the corner that leaves a gap: separate solids that only touch, a groove when joined, or a rib when
  cut. At a corner sharper than a right angle, a face's thickness comes out through the face beside it. Both were made
  without a word, and are now warnings, in the exported C# too. No model changes: the solids are what they were.
- **A STEP keeps a list's sketches and curves when a body is hidden or the export is turned for printing.** Only the
  solids were written then, and nothing said so. The sketches and curves are now written beside the solids, turned and
  set down with them, and one that ends up below the bed is said; it no longer makes the solids be said to miss the
  bed. A sketch or a curve hidden in the view is left out, and that is said too, where before it was written. With
  every solid hidden, the sketches still shown are written; a list of curves alone is no longer called hidden. An
  export to be turned with every solid hidden, but a mesh shown, is written as drawn, and says so, where it failed.
- **A STEP turned for printing is set down by its solids, as an STL is.** An imported mesh beside them was counted too, so
  one reaching lower left the solids in the air, though the message said they rested on the bed. A mesh that ends up
  below the bed is now said in a STEP too.
- **Hiding one of two bodies that show the very same shape leaves the other in the file.** A step switched off hands on the
  shape it was given, so a list may hold both; an export and the print checks left out the two together.

### Editing a sketch in the view

- **Change a dimension where it is.** Double-click a dimension's value in sketch mode, or click it and press Enter: a
  box opens on it with its value selected. What you type is read just as the inspector reads it (a number, with its
  unit or in the document's, a number's name, a sum) and kept with its unit. A value the sketch can't be solved with,
  or one that would only repeat a size already held, is said in the box, and nothing changes; Enter with nothing
  changed changes nothing. A driven dimension's box opens on what it measures as the app shows it elsewhere (millimetres
  to four places, inches to six). The box takes the keys a text box does (the arrows, Home, End, Shift to select,
  Delete, paste, your keyboard's own way of typing), Save still saves, undo closes it and undoes, a click in it puts the
  caret there, and a click anywhere else closes it, keeping nothing, the bar saying so.
- **Type a size while drawing.** After a line's, rectangle's, circle's or arc's first click, type its length, width
  (Tab, then height), diameter or radius; it shows beside the pointer, and Enter places the shape at that size with the
  dimension that holds it. While a size is typed, letters are part of it, never a tool's key. A size far bigger than
  what's drawn, or than your printer's bed, is warned of beside the pointer.
- **Clicks snap to more, and say so first.** As well as ends and centres, a click snaps to a line's or an arc's middle,
  the origin, and any point along a line or a curve, and a line is held perpendicular, parallel or tangent to what it
  starts from or a line nearby, as well as level or upright. A mark and a word beside the pointer say what the click
  will add, and it adds exactly that. Only what can be added leaving no warning behind is offered, and nothing you have is
  taken away for it. A point dragged onto another is joined to it when let go, a line's end or a rectangle's corner too;
  where the join wouldn't be clean, the view says so before you let go, and the point is only moved. Alt still draws exactly where
  you click, and the preview now agrees, even after Alt+Tab.
- **Every constraint from the drawing.** The toolbar beside the selection offers every constraint and dimension the
  solver has, each with its symbol: symmetric, a horizontal or vertical distance, an arc's angle and a midpoint on an
  arc, the distance between two parallel lines and On within its ends were only reachable by typing the drawing. The
  palette lists them all while you draw. One that can't be added says why in the bar above the view, and a dimension of
  a size already held is added driven, rather than warned of. One you choose that only partly holds already is still
  added: Collinear on lines that share a point as Parallel, and a Fix in the place of an On it makes unneeded, which
  the message above the graph names (On: p on l) and keeps until you dismiss it, with a button to put it back. Where
  what it repeats is a join or a dimension, which Swarf never takes away, it's added as you chose it, Kerf's warning
  that it's partly redundant stands, and the bar says so. Where Kerf says it can't count the sketch's freedoms for
  certain (curves that only just touch), what you choose is added as chosen and nothing is inferred. The view draws
  perpendicular and parallel as ⊥ and ∥ in the browser too.
- **"2 free" is a button.** Sketch mode's bar says how many degrees of freedom are left, that the sketch is fully
  constrained, or that nothing is drawn yet; click it to select what can still move, still drawn as free, with arrows
  showing which ways.
- **A click on the view takes the keys,** in the browser as on the desktop: what you type next is the sketch's, never
  a box's elsewhere that still had the focus.
- **The measure tool's diameters** are marked Ø, which the browser draws; ⌀ was an empty box there.
- **A legend for the sketch's lines.** The view says what each kind of line means, and each is drawn at a weight or with
  dashes of its own (free lines lighter, construction dashed, what's selected with small squares at its points), so
  colour is never all that tells them apart.
- **A sketch whose dimension is a sum** (`width / 2`) is drawn in sketch mode. It showed nothing there before.

### The sketch tools every rival has

- **A three-point arc** (Shift+A): start, end, then a point it passes through; or type its radius once its ends are
  placed (one too large for its ends is said beside the pointer).
- **A rectangle from its centre** (Shift+R), held symmetric about a construction point there, so sizing it keeps it
  centred.
- **A polygon of any number of sides,** 3 to 64, typed before its centre is placed, stepped with + and −, or set in the
  bar; in its construction circle or round it (sized across the flats, as a nut is), and held regular by equal sides
  and that circle, constraints you can see and delete. It drew six sides only before.
- **Fillet** (E): a corner of two lines rounded by an arc tangent to both, its radius typed or dragged and held by a
  dimension. What held the corner is kept, never left pointing at a corner that's gone: a dimension to the corner is on
  a construction point where the lines met (`bottom_right_corner`), and a line's length on a construction line that is
  the line as it was (`bottom_as_was`), each said in a message that stays until you dismiss it. Every corner of a shape
  can be rounded by clicking each in turn; a corner already rounded says to change its radius instead.
- **Mirror** (I): what's selected copied about a line or an axis, each copy held symmetric to its original, so moving
  one moves the other.
- **Trim** (X) and **Extend** (D): a piece of a line, arc or circle taken away up to where it crosses its neighbours, or
  a line or an arc carried on to what it meets, joined there, the preview saying where it will stop. What can't mean
  anything after a trim (a constraint on an end that's gone, a line's whole length) is taken away and named by what it
  held, in a message that stays until you dismiss it, with a button to undo the trim; what would make an extension move
  something else (a midpoint) is refused, saying what. A side split by a trim keeps the tangent arc at its far end.
- **Every tool is in the palette** (Sketch: Fillet, and "power trim", "center rectangle", "3 point arc" find them too),
  and the bar's tools wrap in a narrow view. An editing tool that would leave the sketch failing, holding something
  twice or with a new warning refuses in the bar, saying why in plain words and what to do, and changes nothing.
  Undoing while a tool is part-way through starts the tool again, saying so, where the next click could fail before.

### Keeping your work

- **Autosave and recovery on the desktop.** While a graph has unsaved changes, Swarf keeps a recovery copy of it (never
  your own file). If Swarf crashes or the power goes, the next start offers it back with the file's name and when it
  was last changed, to restore or discard; it says too if the file has changed on disk since. Saving, or closing without
  saving, removes the copy. A discarded copy is kept aside for 30 days. If a copy can't be written, Swarf says so, with
  why, and keeps the last good one. Two windows, or two browser tabs, never write over each other's copies. The web
  app's copy in the browser now works the same way.
- **Closing with unsaved changes asks** whether to save them, not save them, or cancel.
- **A fault in Swarf no longer takes your work with it.** If something in Swarf's own code goes wrong while you edit,
  what you were doing doesn't happen, your model is left exactly as it was, and Swarf says so in the banner: that it's
  Swarf's fault, not yours, and how to report it, with the technical details folded away to copy. Before, the app
  closed (or the web page stopped), losing what wasn't saved. Faults are written to `faults.log` in Swarf's folder, to
  attach to a report; if Swarf closes because of one anyway, it keeps your unsaved changes as a recovery copy and says
  so the next time it starts. An assistant whose change meets such a fault is told what it left, and on a file
  without Swarf open (the `swarf` command, or `swarf mcp`), that the file wasn't written: a fault never leaves your
  file overwritten.
- **Recent files:** the last ten opened or saved, in the palette ("Open recent: bracket.swarf", with its folder) and on
  the welcome panel; a file that's gone is marked missing and can be taken off the list.
- **Swarf remembers** the theme, the window's size and place (if it still fits a screen), and the sidebar's width and
  split. Preferences that can't be read are kept aside and said, and Swarf starts with the defaults.

### Exploring a large graph

- **Move nodes without breaking the model.** Alt+Up and Alt+Down move a node, with the run it is in, without changing
  what any node uses: going up it collects what it uses, going down it pushes along what uses it. Add Shift to splice it instead (see
  "Shift splices" above), after a question naming what changes. No move can put a node below one that uses it. **Ask again before surprises**, in the palette, turns back on any question you chose not to see again.
  Nodes can be **dragged** too, into and out of blocks, with the same keys held.
- **Dragging pushes.** A dragged node pushes its way through the graph: the nodes it passes slide out of its way,
  whatever has to come with it comes along, and the nodes it's related to are tinted (what it uses, what uses it, and
  what's joined to it). Pushing back puts things back where they were; letting go on the Cancel strip
  at the left edge, or Esc, cancels. A collapsed node opens if you hold the pointer over its output column for a
  moment.
- **Shift splices a node,** dragging or with Alt and the arrows: while dragging, the nodes that would take a different
  input turn amber, and you're asked about them on release. Ctrl (Cmd) is no longer
  needed to move anything. Shift can be pressed or let go mid-drag.
- **A sketch's drawing is nodes.** Constrained sketch is now **Sketch**, and its lines, arcs, circles and points,
  each constraint and each dimension are nodes under it, with any numbers its dimensions use. A new sketch starts
  collapsed, saying what's in it; open it to see each line's length and what of it is free, each arc's radius, and each
  constraint holding, or red, by itself, if it can't. Select a line or a constraint in the graph and it's marked in the
  view; select it in the view and it's selected in the graph.
- **Expressions wherever a number goes:** type `inputs.length - 2 * wall`, `floor(inner / 15)` or `wall + 2` into a
  number's box, and what it comes to shows beneath. Names, units (checked), brackets, and functions such as `min`,
  `round`, `sqrt`, `sin` and `atan2`. The graph shows each as written; assistants and the command line write them too.
- **Conditions are expressions:** an If's condition can be `width > 30 and not (holes = 4)`, and a **Yes or no** node
  holds one by name, for several Ifs or a loop's condition. They replace the Calculate, Compare, And, Or and Not
  nodes: a Number node holds the sum, and a condition is written where it's used.
- **Starter sketches** in the palette: Rectangle, Circle, Polygon (it asks how many sides), Slot and Rounded rectangle,
  each a sketch, finished and sized by named dimensions; sketch mode draws the same shapes. They replace 0.1's
  Rectangle, Circle, Polygon, Slot and Rounded rectangle nodes, and the outline's Line, Line to, Arc to, Radius arc to,
  Tangent arc to and Close: draw those in a sketch.
- **A path is a sketch.** Lines and arcs that enclose nothing stay in a sketch as open curves, and a sketch of nothing
  else ("sketch, 3 open curves") is what Sweep follows.
- **Dimensions take any number,** typed or one the sketch can see (`inputs.width`). **Name a dimension** and it's one
  of the sketch's sizes, used by name by other dimensions and from after the sketch as `base.width`, as its lines are
  (`base.bottom.length`).
- **`parent` and `root` in references.** Inside a group, a name the group's own nodes hide is written `parent.body`
  (one group out) or `root.body` (the top of the graph), wherever it shows; assistants and the command line can write
  them too. `parent` and `root` can no longer be names.
- **Runs show.** Nodes each working on the one before are joined by a rail in the graph's gutter.
  While dragging, each run is drawn as one card, and long runs fold to their ends; the graph scrolls to keep two rows
  in sight beyond what you hold, and the legend explains the colours.
- **Move nodes into and out of blocks** with Alt+Right and Alt+Left, references kept working: a node moved into a
  group is reached as `group.node`, one in a list as `list[2]`. Reordering a list's items keeps `list[2]` on the same
  item.

- **Collapse and expand nodes:** the arrow beside a node with blocks (an if, a loop, a group or a list) hides or shows
  them; **Right** and **Left** do the same for the selected node, and the palette can expand or collapse every node. A
  graph opens as you left it, remembered on this computer or in this browser (not in the file), or collapsed the first
  time. A collapsed node marks nodes inside that failed, have warnings, are still being worked out or
  were added by an assistant, and selecting a node inside, from the view or an error, say, expands what holds it.
- **Select a group or a list to see it.** A list shows all its items together, each where it is; a group shows its
  shape, its last node that makes one. Exporting with one selected writes what's shown.
  While several shapes are shown, a click on one selects its node, for picking on it.
- **A group is its shape:** a part built in a group is used by the group's name, or by a node added after the group,
  as its finished shape (its last node that makes one), while `lid.wall` still reaches inside.
- **Objects are now called groups.** Only the name has changed: `bracket.width`
  works as it did. The command line and the assistant tools call the operation `value.group`.
- **Orthographic views:** **5**, or **Orthographic** under the view, shows parallel lines parallel, as a drawing does,
  keeping what you're looking at the same size as it changes; zooming then changes the scale.
- **Double-click a surface to face it:** the view turns to look straight at it, centred where you clicked.
- **Back and forward through views:** **[** and **]**, or a mouse's back and forward buttons, step through the views
  you've looked from, as a browser steps through pages.
- **The view in the dark theme:** everything the view draws now takes the theme's colours, the toolbar, the list under
  the cursor, a section's caps, the pivot, a Boolean's tool and a sketch's warnings included, and changes with it.
- **Section boxes:** choose **Section box** under the view and drag the handles on its faces to cut away what's
  outside it, each cut face filled and hatched; or put the box round what you've picked, from the palette.
- **Focus on one shape among several:** with a list shown, point at a shape and press **Q**. It stays solid, to pick
  on, and the others are drawn see-through in grey round it; **Q**, **Esc** or **Show all** shows them all again.
- **Exploded views:** while several shapes are shown, the **Explode** slider under the view draws them apart, each
  moving straight out from their middle. Only the view moves: exporting writes them where they are.
- **The view shows where things are:** a grid on Z = 0, the print bed's plane, in 1, 10 and 100 mm squares as you
  zoom; the origin, with the X, Y and Z axes in red, green and blue, each lettered, showing faintly through a model
  that covers it; and, if you turn it on, your printer's bed and build height, from a list of common printers or a
  size of your own, with a warning in the view when the model is too big for it. **Grid**, **Origin** and **Bed** under the
  view, and the palette, show or hide each; Swarf remembers them, and your printer, between runs. The VS Code viewer
  shows the grid and the origin too, with switches to hide them.
- **The view measures what you pick:** an edge's length, and a circle's or an arc's diameter, radius and angle; a
  face's area, a cylinder's diameter and a rectangle's sides; a corner's position; between two things the distance and
  what kind it is (straight, square to parallel faces or edges, **centre to centre** between two holes, from a hole's
  axis, or nearest) and the angle between faces or edges; several things' totals; and with nothing picked, the
  selected node's overall size, volume and area. It's in the sidebar, each number copied with its unit by a click, and
  in a few words under the view; a distance is drawn in the view as a line, an angle as an arc. Two holes on one axis
  give their diameters and say they share it. Measuring is worked out off the UI thread, so a large part never stalls
  the window: until it's done the sidebar says so, with no number. **M** pins a measurement, or with nothing picked the
  node's size, while you pick other things (up to five, each with a ×; **Shift+M** clears them); a pinned one is
  measured again as the model changes, says what it read before when its number changes, and says plainly when what it
  measured is gone. One followed into a changed part by its face's number is shown as a warning, in the sidebar and in
  the view, until it's pinned again. Pins go when another document is opened. Every value is in the document's unit,
  from the model's exact shape, never its mesh. Nothing of it is saved in the file.
- **Memory stays in bounds in a long session:** results kept to make edits fast are let go once the last 25 runs haven't
  used them, so undoing recent edits is still instant.

### Finding things in the palette

- **The palette knows the words you bring.** Type the word from Fusion, FreeCAD, Onshape, Tinkercad, OpenSCAD or
  plain English, and Swarf's own comes up, saying why: "pocket" or "pad" finds Extrude sketch, "subtract" Cut,
  "bevel" Chamfer, "hollow" Shell, "array" the patterns, "round" Fillet ("matches ‘round’"). Words match anywhere in a
  title and in any order ("sketch extrude"), small typing errors are forgiven ("filet", "chamfre"), and descriptions
  are searched last ("funnel" finds Loft). An exact title still comes first.
- **It says what Swarf hasn't got.** "thread", "import", "spline", "scale", "assembly" and a few more say
  plainly that Swarf has none, with the ways round it where there are some (a Helix and a Sweep make a thread),
  rather than a near-match that isn't the answer. A search that finds nothing says what to try.
- **What you used recently comes first** when the box is empty, remembered between launches.
- **No stray "k":** in the browser, the palette's box no longer starts with the "k" of Ctrl+K.

### The web app

- **The basic version opens where the full one can't.** A browser that can't run the web app's threads (one embedded
  in another app, say) now gets the basic version, which freezes while Kerf works and says so. Before, it showed an
  error and Swarf's logo, and never started. A browser with WebAssembly turned off, or one where Swarf can't start
  at all, now says so plainly.
- **The web app is four to five times quicker at modelling.** It's now compiled ahead of time rather than interpreted:
  a change that took a second takes about a fifth of one, and the web app is three to five times slower than the
  desktop rather than about twenty. Its first visit downloads about 21 MB rather than 11; later visits use the
  browser's copy until the next release. Results are the same to the last digit.
- **About Swarf links to the source it was built from:** Swarf at its commit, Kerf at its version, the README's steps
  for rebuilding Swarf with a changed Kerf, and the licences. The web app now serves the LGPL 2.1 and the Open CASCADE
  exception, which cover Kerf's kernel, beside Swarf's licence and NOTICE.

### What the 0.1.0 candidates had

What the release candidates `v0.1.0-rc.1` and `v0.1.0-rc.2` (November 2026) held, all of it in 0.12.0 too, as changed
above. `v0.1.0-rc.1` was published empty and can't be filled, so ignore it.

#### Where it runs

- **Windows x64**, with an installer. It installs just for you, with no administrator's prompt, and opens `.swarf`
  files when you double-click them. It isn't signed yet, so Windows SmartScreen warns the first time it runs:
  choose **More info**, then **Run anyway**.
- **macOS on Apple silicon**, with an installer package. It opens `.swarf` files from Finder. Release candidates may
  be unsigned, and then Gatekeeper blocks them until you allow them under System Settings › Privacy & Security ›
  **Open Anyway**. 0.1.0 itself will be signed and notarised.
- **Updates:** an installed Swarf checks for a newer release when it starts. It offers to update and restart, and
  downloads nothing until you ask.
- **The web app**, in Chrome, Edge, Firefox or Safari. It's invite-only while in beta: you sign in with Microsoft or
  GitHub. It keeps a copy of unsaved changes in your browser, and it has no chat panel yet.
- **The `swarf` command line**, for Windows, macOS and Linux. It comes with the desktop app, and is also on each
  release as its own download.

#### Modelling

- **The sheet:** a model is a list of rows that reads from top to bottom. Every row's result is kept, so you can look
  at the model as it was at any row, and an edit works out again only the rows that depend on it.
- **Programs in the sheet:** inputs and derived values, blocks, loops and functions.
- **Solids:** boxes, cylinders, spheres, cones, tori and wedges. Extrude and revolve, each of which can join, cut or
  intersect in the same row. Union, cut and intersect. Move and rotate.
- **Sketches:** rectangles, circles, polygons, slots and text, combined and offset, with their regions picked and
  extruded.
- **Constrained sketches:** a sketch mode for drawing, with dimensions and constraints, dragging, and holes at the
  sketch's points.
- **Features:** fillets and chamfers, shell, mirror, patterns in a row or a ring, loft, sweep along a path or a
  helix, draft, thicken, split, text engraved or embossed, and counterbored, countersunk and plain holes for M3 to M8
  screws or sizes you give.
- **Picking:** click faces, edges and points in the 3D view, and Swarf writes a selector that finds the same thing
  after an edit.
- **Errors are loud:** a row that fails says why in red, and so do the rows that couldn't run after it. For example,
  a fillet too large for its edges says the most that fits, and a cut that leaves nothing is an error.

#### Files

- **`.swarf` sheets** are plain text, so they work in Git. Sheets saved by 0.1 open in every 0.1 release. Swarf 0.2
  changes the file format (sheets become graphs, rows become nodes) and won't open 0.1's files.
- **Export** to STL, 3MF and STEP, either the sheet's result or the selected row's solid, and to readable C# using
  Kerf.Modeling.
- Swarf doesn't import STEP, STL or other CAD files yet.

#### Designing with Claude

- **The chat panel** on the desktop. It uses your own Anthropic API key, kept in the system's credential store, and
  you can change or forget the key. You can attach pictures and PDFs, and the selection follows what Claude is working
  on.
- **Claude Desktop and Claude Code** can work on the sheet open in Swarf, over MCP. Add Swarf to Claude Desktop, or
  remove it, from the palette.
- **The Swarf skill** for Claude Code, on each release.

#### Help

- **The user guide:** getting started, six tutorials, how-to pages, concepts, a reference generated from the code, and
  help pages. The desktop app carries the guide, so **F1** works offline.
- **Help in the app:** descriptions in the palette and the inspector, a welcome on the first run, and **About Swarf**
  for the version and how to report a problem.
