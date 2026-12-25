using System.ComponentModel;
using System.Globalization;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Kerf.Swarf.Assist;

/// <summary>
/// The assistant tools as an MCP server (C21): served by the desktop app over a local pipe, working live on the graph the
/// maker has open, or by <c>swarf mcp</c> on files when Swarf isn't running. Every tool takes an optional <c>file</c>;
/// without one it works on the open graph. Failures come back as error results with the tools' own words.
/// </summary>
public static class McpTools
{
    /// <summary>What the how sure tool does, for the MCP server and the chat panel alike.</summary>
    public const string HowSureWords =
        "How sure a node's figures are (its volume, area, lengths, and distances measured on it), after a close check: exact, proved, measured but not proved, or not known, and which steps leave it so. " +
        "describe already says how sure Kerf was as it made the shape; this has Kerf look at every edge again and prove it where it can, which can take as long as the shape took to make (it gives up after two minutes). " +
        "Not known by itself is no sign that anything is wrong; WRONG, or a warning it names, is: tell the maker that first. Never tell the maker more than it says: measured isn't proved.";

    /// <summary>What the print check tool does, for the MCP server and the chat panel alike.</summary>
    public const string PrintCheckWords =
        "Will it print: whether what an export would write fits the maker's printer's bed, the overhangs steeper than their limit (45° from vertical to start) " +
        "and the flat ceilings too long to bridge, and the walls thinner than two of the nozzle's lines (0.8 mm for 0.4 mm), each with its code, figures and faces, " +
        "the way up the document says it prints (as drawn, Z up, to start). Advice from the geometry, not errors in the model: never fix the model for them " +
        "unasked. Give face (a face of the result by number) to put it on the bed first (an edit the maker can undo); STL, 3MF, glTF, STEP and BREP exports then turn the part so unless turn_exports is no.";

    /// <summary>What the fit check tool does, for the MCP server and the chat panel alike.</summary>
    public const string FitCheckWords =
        "Check fit: whether the bodies of the model (a list's items, a part of several solids) overlap, touch, or come closer than the least gap the maker wants " +
        "between parts printed together (0.2 mm to start), each pair with its code and figures from Kerf's exact solids: an overlap's shared volume and box, a gap's " +
        "least distance and nearest points. A thread in a tapped hole, or a nut in its trap, is said as its own fit from its allowance. A pair not checked is said, " +
        "never taken as clear. Use it after placing parts against each other, before calling a multi-part design done. Reads only.";

    public const string Instructions = """
        Swarf is a CAD app for makers. A design is a graph: nodes, each one operation (a box, a fillet, a cut, a sketch, a
        loop) with its arguments and its result. These tools read and edit the graph open in Swarf (or a .swarf file,
        given as `file`), through Swarf's own commands: each edit is one undo step for the maker, and the nodes you add
        or change are marked as yours until the maker looks them over.

        Habit: `show` the graph; `operations` for what there is and each parameter (don't guess names); add or change a
        few nodes; `picture` to look at the result, and `describe` to check sizes; `check` at the end. An ERROR or
        WARNING is never noise: fix its cause. Each has its code in brackets, then Try: (what to do), Where: (the edges
        or faces, by number as .Numbered(…) counts them, and place) and Kerf: (Kerf's own words, which may say more,
        such as the most a fillet can be).

        Nodes run top to bottom. Every input that is another node's result is a reference to that node, kept by the
        node itself, not its place: no node comes to use something else by where it sits. Three edits change other
        nodes' inputs on purpose, and the reply says each one. `add` of a node that carries a shape on (a Fillet, a
        Move, a Cut, an Extrude that joins) takes that shape's place for every node below it in its block, so a step
        added early is under everything built on it: the reply lists each input that now uses it, and you set back any
        you meant to keep. `delete` hands a node's users what it worked on (a deleted Fillet's solid, a deleted Cut's
        target) where it has that and the kind fits, and leaves every other input that used it missing, saying what
        it was, never a default. And adding, deleting or duplicating the last node of a block changes what its if,
        loop, group or function gives. `duplicate` copies a node with its blocks; nothing uses the copy until you set
        an input to it. `move` moves the one node named (the app's own moves take its whole run of joined steps; yours
        don't) and never changes an input: what the node uses comes up with it and what uses it goes down
        with it, the reply lists them, and a move that can't keep every input is refused saying why; to change an input,
        `set` it. A move that changes what a block gives (its last node, a list's items, a group's shape) says so. A new node is given, as its lead (its shape, its sketch, a fillet's edges, a loop's From), the nearest node above
        it that gives what the lead takes, unless you give that input. A Number between is stepped over, and so is a
        selector node, except by a node whose lead is a selection: a Fillet, a Chamfer, a Shell or a Draft added after
        an Edges or a Faces node takes that node as its edges or faces, works on the solid that node selects of, and
        can't be spliced (to change the solid, set the Edges node's select); `above` in an argument is shorthand for the node before, read once, when you give it. A Join, Cut or
        Intersect leads from its tool: leave the tool to the node before, or give it, and its target is the nearest
        solid above it that the tool wasn't made from; give both when in doubt, and read them back in the reply. Join,
        Cut and Intersect take two solids or two sketches, and the tool may be a list of them (a pattern's copies, a
        loop's holes); an intersection that leaves nothing is an error, not an empty shape. Move and Rotate take a
        solid or a sketch, and give what they were given. Extrude takes a profile: a sketch, or faces of a solid;
        extent=symmetric goes half the distance each way. A Box, Cylinder, Sphere, Cone, Torus or Wedge stands on the
        XY plane, centred over the origin; align=centre centres it on the origin, as for a tool that goes right
        through a part. Round ones are sized by diameter, as callipers measure them: a Cylinder's diameter, a Cone's
        diameter (at the bottom) and tip, a Torus's diameter (outside) and tube; each takes
        an angle under 360° for part of one, and a Sphere latitudes, from and to (0° to 90° is a dome). A new Split's plane goes through the
        middle of the solid; it also takes a curved face, or several that join, and cuts along them (Top is the side they face). An old operation or parameter name (Union all, op.extrude-sketch, a Cylinder's radius) is
        refused naming what replaced it. A result that may not be what you meant warns, by code: read every warning in
        the reply (a cut into pieces, a split or a mirror that changes nothing, an item of a list that missed). An if,
        a switch and a loop work on their From: an empty branch gives
        it, a loop's first pass starts with it, and inside their blocks a reference to the node itself (@drilled) means
        it, or in a loop the running result. Nodes are named by name or place:
        3, 6.body.2, hole:1. Values are text, as the graph shows them: 40 mm, 1.5 in, 4 cm, 90°, (10, 0, 5) (a vector:
        three numbers or expressions), [(0 mm, 0 mm, 0 mm), @corner] (a list of points, for a curve), yes, a choice by its name
        or its key (Z, "New solid" or new, "To a depth" or to-depth), "text", above,
        a number's expression (inputs.length - 2 * wall, floor(inner / 15 mm), wall + 2 mm: names bare or with @; + - * /,
        min, max, abs, round, floor, ceil, sqrt, sin, cos, tan, asin, acos, atan, atan2, pi), and a condition's
        (width > 30 mm and not (holes = 4): < <= = != >= >, and, or, not; an
        If's condition, or a value.boolean, Yes or no, node),
        @plate (a node by name or place), @design.plate.length, @parent.plate or @root.plate (inside a group, a name its
        own nodes hide: one group out, or the top), pass(@loop), input(radius),
        edges(@plate: .GroupBy(Axis.Z).Last()), faces(above: .Where(GeomType.Plane)), default. A plane is XY, XZ or YZ
        (normals +Z, -Y, +X, as Kerf has them), moved along its normal as XY + 5 mm, a plane node (@plane1), or one flat
        face (faces(@plate: .GroupBy(Axis.Z).Last())), whose frame is Swarf's: origin the model's dropped onto it, X
        along the model's X on a face nearer flat than upright, else Y up the model's Z. An axis is X, Y or Z, one moved
        through a point (Z through (10 mm, 0 mm, 0 mm)), an axis node, one straight edge, one round face (a hole's
        wall: its axis), or one flat face (its normal: a direction for a line pattern). A positive angle turns anticlockwise seen from the axis's tip; an axis from an edge or a face
        says which way it points, edges(@plate: .ParallelTo(Axis.X).First()) towards +X (or -X, +Y, -Y, +Z, -Z), and keeps it; left out, it is filled in
        when set (up, +Z, else +X, else +Y), and for the other way you say the other or give a negative angle. Always write the unit of a
        length or an angle (mm, cm, m, in, ft, °): a number keeps it. Every length and place in a reply is in the
        document's unit, with it, but words quoted from Kerf, which say they are in millimetres where the document isn't;
        `describe` says the unit first. In a document in millimetres a bare length is millimetres; in
        any other a bare length is refused, in arguments, starters, sketch text and points alike. An angle's bare
        number is degrees; beside * / a bare number is plain. A Number says its kind: kind=length (the default),
        angle or number (a count); value=30° makes an angle. Mixes that can only fail (a length plus a plain number,
        width * width, 1/2 in, rounding a length) are refused, saying what to write. Never write a decimal comma:
        (2,5, 0, 1) is four numbers.

        Choices: a choice is given by name or key, or by a Choice node (value.choice, value="M3 of M3, M4": the option
        it holds, then the options it offers), as @screw, each of whose options the choice must have; make the Choice
        node a parameter so one change sets every node using it. A Hole (op.hole) drills its target at a sketch's points,
        a point ((0 mm, 0 mm, 8 mm)) or a list of points, each on a face of the target, into that face; its size is a
        screw (M3, #8-32), read from the document's own screw table, which giving a size copies a row into (the maker's
        own rows first, then Swarf's; the reply says when a row was the maker's), whether given to the Hole, to a Choice
        node it takes, or to a function's call that reaches it; or custom with numbers typed; fit=tap is the tapping
        drill. kind=threaded cuts a real thread (thread M5, M5x0.5, 1/4-20 or custom; allowance 0.2 mm larger than the standard so a printed hole fits a metal screw); kind=insert is a heat-set insert's pocket (insert M3); kind=nut is a nut trap, a hex nut's pocket with the bolt's clearance hole through it (nut M3, nut-kind regular or thin, entry face, far or side with slot-direction and slot-length, bridging none, sacrificial or stepped; it holds no thread, the nut carries it); op.thread cuts a thread on a cylinder's round face, a printed bolt. `table` (table=screws, threads, inserts or nuts) shows and changes the rows (an edited row's source says it was edited); `table` with a size alone
        adds Swarf's row, which is what a Hole's swarf.no-row error needs; mine=keep or mine=forget keeps a row as the
        maker's own, or forgets it. A row whose figures look like a slip warns, swarf.row-figures. Sizes and a Choice
        node's options can't hold a comma or " of ", and are matched in any case. Swarf's holes cut both ways from
        where they start, for now: a hole that takes material away behind its start face (the far arm of a U, the roof over a
        slot, a shoulder beside a cross-hole) warns, swarf.hole-cuts-behind; drill from the outside there. `settings`
        says what STL, 3MF and glTF exports are made to, and changes it; `export` writes a file, each body of a 3MF named by
        its node's name (name the nodes that make the bodies), a sketch or a flat face as SVG or DXF.

        Selectors: a selector picks edges or faces of a shape, and knows that shape. edges(@plate: .ParallelTo(Axis.Z))
        is plate's vertical edges; faces(@plate: .GroupBy(Axis.Z).Last()) its top face. First the shape: @name, above
        (the node before), a path (@parts[0]) or input(name); with none named it is the node before. Then a colon and
        the steps, which are Kerf's: .Where(GeomType.Line), .ParallelTo(Axis.Z), .GroupBy(Axis.Z).Last() (or .First(),
        [1], [^2]; or by a measure, .GroupBy(ShapeKey.Length).Last()); Swarf's own .OuterEdgesOf(faces(@plate:
        .GroupBy(Axis.Z).Last())) (the outer edges of the region the faces make together, not a hole's rim nor an edge
        between two of them; .EdgesOf(…) all, .HoleEdgesOf(…) the holes'),
        .Chain() (the whole smooth run each edge is part of, to a corner or a fork), .Near(10 mm, 0 mm, 5 mm) (the nearest a point; the
        point stays put while the part moves or grows, so after a change it may select another: prefer another rule; a
        tie is an error) and .MadeBy(@drilled) (what that node's operation made: edges(@drilled: .MadeBy(@drilled)
        .Where(GeomType.Circle)) is a hole's rims at any size; the node must be the selector's own shape, and one Kerf
        keeps no history of, a move, a loop or a cut with a list of tools is the node's error); an axis may be a node,
        .ParallelTo(@pivot); and
        .Numbered(3, 7), alone, which always warns.
        No steps, edges(@plate), is all of them. Which group is taken may be a number from elsewhere, in the brackets:
        .GroupBy(Axis.X)[pass(@holes)] is a loop's pass, [@count] a number node. A Fillet, a Chamfer, a Shell and a
        Draft have no shape of their own: they work on the solid their edges, openings or faces are selected of. That
        is the step before, as for any step: leave the shape out of the selector, or write
        edges(above: .ParallelTo(Axis.Z)). Swarf never chooses edges or faces for you: a Fillet, a Chamfer, a Shell, a Draft or a
        selector node added with no selector has none chosen (and warns), so always give the rule you mean.
        Name an earlier solid (edges(@plate: …)) only when you mean to work on that one: every step after it is then
        left out of the result, and the reply says nothing uses it. shape= is refused. An Edges or a Faces node is a
        named selector (select=edges(@plate: .ParallelTo(Axis.Z))), used by name (edges=@uprights). A selector is
        printed exactly as it is read, so what a reply shows can be set back, and setting it back as printed changes
        nothing. It remembers what it selected when it was first worked out, edge by edge (each one's type, a point on
        it, its size, its length or area, and which ways the faces at it face), and is checked against the shape as it
        is now (in a loop's or a function's body, each pass and each call against what it selected itself, so more passes
        or other calls warn of nothing that hasn't changed; a new call or pass says swarf.selection-not-checked, a note,
        until remembered): if a change
        above makes it select something different, its node warns (swarf.selection-changed, saying what is selected in
        place of what; a box made longer, holes kept where they are or dimensioned from an end, a radius or a pocket
        changed, a part moved, turned or mirrored, don't; the last hole's cut suppressed, so that the rule finds the hole
        before it, does); where the change fits more than one reading, as a centred row that gains a hole at each end or
        a ring of holes turned halfway to the next, it warns that this may not be what was chosen, never guessing; look (`picture`, `describe`), and if the
        new selection is right, say so with `remember`, whose reply says what changed (remembered anew: 5 edges where
        it remembered 4). Nothing else accepts a changed selection: until then it goes on warning, whatever is changed next
        ("Said after an earlier change, and not answered yet"), unless the part is put back as it was. An edit that changes nothing of a selection
        needs no remember: the selector goes along with it. Several edits made while a step above was in error, or while the rule found nothing, can't be
        followed: it then warns that it couldn't be, unless the part is plainly as it was. A point.along or a curve.of-edges on picked
        edges remembers in the same way where it starts and which way it runs, and a point.meeting which place it took and
        of how many: an edit above that flips the edge, or adds a meeting before it, warns with the same code, though a part
        moved, resized or turned a quarter doesn't; accept it with `remember`, or mend it with reverse, which or number,
        each of which is a new choice and remembered as one. To choose where a curve starts, give
        curve.of-edges a start (an edge that ends at the corner, or a point on the curve) and use that curve.
        edges(@plate: unset) is a selector with no rule yet, which is not all of them: a Fillet, a Chamfer, a Shell or a Draft then gives its solid unchanged
        and warns (swarf.nothing-chosen), and anything else says it needs them. `selection` gives selectors for what
        the maker has picked in Swarf's view.

        Real objects: find their true sizes before modelling. A maker's datasheet or dimensioned drawing (often a PDF,
        which you can read, drawings and all) beats a description; use the maker's own pictures or drawings when they give
        them. A photo shows proportions, not sizes: scale it from one size you know. Say which sizes came from a drawing
        or datasheet, which from a description, and which you estimated.

        Sketches (sketch.drawn): every sketch is one. For a plain shape, add a starter by name, its sizes as
        arguments: Rectangle (width, height), Circle (diameter), Polygon (sides, radius), Slot (centres, radius), Rounded
        rectangle (width, height, radius); each is centred on the sketch's origin and fully constrained, its sizes named
        dimensions in it. A sketch is drawn on its plane: plane=XY (the default), XZ + 10 mm, @plane1, or one flat face,
        plane=faces(@plate: .GroupBy(Axis.Z).Last()), whose frame is Swarf's (origin the model's dropped onto it). For a
        profile of your own whose sizes and relations matter (a bracket's outline, a plate with tabs), give its drawing. Its geometry and constraints are nodes in its
        geometry and constraints blocks, written and read as its drawing: text, one item a line,
        in the sketch's own XY on its plane, bare numbers in millimetres (in a document not in millimetres, every length with its unit: (40 mm, 0 mm), 0.5 in). Entities: line ID (x, y) (x, y); circle ID (x, y) RADIUS; arc ID (centre) (start) (end),
        counter-clockwise; ellipse ID (centre) (major) MINOR, its major axis from its centre to major, MINOR its minor radius;
        spline ID (x, y) (x, y) (x, y) …, a smooth curve steered by three or more control points from the first to the last
        (it passes through only its ends: a cubic B-spline, a quadratic with three); point ID (x, y); add construction at
        the end for a helper that isn't part of the faces. An entity's points are ID.start, ID.end, ID.center; an
        ellipse's ID.center and ID.major; a spline's ID.start, ID.p1, …, ID.end. A spline is tangent at its ends only
        (tangent s.start l.end). Constraints: coincident A B; horizontal L or vertical L (or two
        points); parallel, perpendicular, collinear, equal, tangent, concentric (two each); on POINT CURVE; midpoint POINT
        LINE; symmetric A B about L; fix POINT; and a: name POINT, which holds nothing but names the point a, for an op.loft
        with joins=At named points to join to the point of that name on its next section. origin is the sketch's own origin, (0, 0) on its plane, a point every sketch
        has: hold to it (coincident c.center origin, symmetric a.start b.end about origin); nothing in a sketch may be called origin. Dimensions: length L, distance A B, hdistance A B, vdistance A B, radius
        C, diameter C, angle L1 L2, arc-angle ARC, major-radius E, minor-radius E, each = 40 mm, or = a number it can see (width, inputs.width), or driven
        (no value: it measures). Copies and offsets: pattern-line ID of A B count N spacing S [whole] [along L] [angle θ];
        pattern-circle ID of A count N [about POINT] [angle θ] (360° all the way round, about the origin if no point);
        offset ID of A B C D distance D outside|inside|left|right [round]; each size one word (5, 10 mm, a name, or a sum in
        brackets); the copies follow what they copy and are named row[2]/hole (its centre row[2]/hole.center), an offset's
        curves wall/bottom, to hold other geometry to (one way: never hold a copy to what moves its own original, which is
        refused); an inward offset past a small corner drops it. Name a dimension to make it one of the sketch's sizes: width: length L = 40 mm, or
        `sketch_dimension`; other dimensions use it by name, and nodes after the sketch reach it as sketch.width (and its
        lines as sketch.bottom.length); read from after the sketch, its points (sketch.bottom.end) are where they are in
        the model, its plane applied, and its sizes are the same on any plane. Add the node with its drawing given whole (arguments drawing = the lines; a new node
        otherwise starts empty, "an empty sketch", with nothing drawn), drawn roughly at the right sizes with ends joined by
        coincident; then constrain and dimension until `sketch` says "Fully constrained", holding one point to origin or
        fixing it. A conflict names the constraints that can't all hold: remove one with `sketch_remove`. Its result is the
        regions its curves enclose, on its plane: extrude it (a sketch on a solid's face is followed back to that solid as
        an Extrude's target). Text takes a plane too. sketch.place still puts a finished sketch on another plane. On a
        face, the sketch's origin is the model's dropped onto it, not a corner, so what is drawn from it doesn't follow a
        corner when the part grows: hold it to a model edge instead. A model edge is a node in the sketch, added with
        add geometry.model-edge into its nodes block (into 3.nodes, before its constraints) with of=edges(@plate:
        .ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()), a selector of exactly one edge of a shape
        before the sketch, and a name (edge1); the edge, seen on the sketch's plane, is a line, circle or arc held where
        the model puts it, which moves with the model, and the sketch follows it there step by step, as it follows a
        drag, its values going with the edges; something gone across what it is measured from on the way is a warning
        (swarf.sketch-side-changed), as is a part turned over on the way on an unbroken path, a line now running the other
        way (swarf.sketch-follow-flipped), and where the sketch can't follow there it has no answer, its error
        (swarf.sketch-follow-jumped; swarf.sketch-not-followed); an edit to it then solves it afresh, and says so. A
        line's start is the end that keeps it running within a quarter turn of the way it ran when the sketch was last
        drawn (it warns, swarf.model-edge-turned-far, where it has turned more than 45°; past 135° nothing can tell);
        when it is made, its end with the smaller x on the sketch's plane (the smaller y where it is upright). Constrain and
        dimension to it by name in the drawing (distance hole.center edge1 = 10 mm; concentric ring edge1; edge1.start).
        It is written model-edge edge1 in the drawing, which keeps it but can't make one. An edge seen end-on, a circle at
        an angle or edge-on, or a selector of more or fewer than one edge is the model edge's error, saying what works.

        Keep the graph tidy, so the maker can follow what uses what:
        - More than two numbers the maker sets go in a group named inputs: add value.group, a
          Group (name inputs), then a value.number node for each into its nodes block (into 1.nodes, if it is
          node 1), named for what it is. Use them as @inputs.width. Values worked out from them go in a second group after
          it, named derived (@derived.inner_length). One or two of either can stay as plain nodes at the top.
        - A design of several independent parts: build each in a group named for the part (base, lid), its nodes in
          the group's nodes block, and put them together at the end, outside the groups, so the last node is the whole
          design. Before the parts, the inputs and derived groups.
        - A thing of several parts that go together (a box, its lid and pins) ends in an assembly: add asm.assembly after
          the shapes, then an asm.part for each part into its nodes block, with shape = the finished shape (@lid, or
          @lid.body), and offset, axis and angle for where it goes: turned first, about an axis through the origin, then
          offset. One shape in several places is several parts of it, never copies made with Move. Name each part: the
          name is what a STEP, a 3MF and a glTF carry. The assembly is several parts, not a solid: change the shapes
          before it, never the assembly or a part. A shape added at the end goes above an assembly that ends the design, and a step
          added there must say its shape. The assembly warns of parts that overlap (swarf.parts-overlap): move one or cut
          room for it, and only where they are meant to (a press fit) name the other part in one's overlaps. `fit_check`
          says how near the others come. asm.bom counts an assembly's parts, and `export` writes it as csv.
        - Parts that move against each other are held by joints: in the assembly's nodes block, add an asm.frame on each of two parts
          (pick = faces(@lid: ...) or edges(@lid: ...), of the part by its name in the assembly: a hole's round face, a rim, a flat face;
          points = out for a flat face; for a round face or an edge, the way along
          it: plus-x, plus-y, plus-z, or minus-x, minus-y, minus-z, of the part as it is drawn), then an
          asm.joint with type (rigid, revolute, slider, cylindrical, planar, ball), move and against = the two frames, and set the
          part that moves to placed-by = joints. ways = facing where two faces meet, same where two axes run the same way; left out, it is
          that. An assembly can be a part of another (shape = @hinge, an assembly above it): it is placed as one rigid thing, its own
          joints holding it inside, and a frame out here may be of a part in it, by names: faces(@left.pin: ...), where left is the part
          that places it. One joint holds a part, even a lid with two hinges on one line. Its
          values (angle, along …) are of the part that moves, measured in the other's frame; left out, a value is free, and `describe`
          says what is free. The joints run out from the fixed parts as a tree: a loop is an error naming them.
        - Names belong to their group: each part can have its own body, and the finished lid is @lid.body. Inside a
          group, @body is that group's own; outside, a name inside a group is reached only through the group
          (@lid.body), and a node to change is addressed the same way (lid.body). A node uses only nodes before it, in its
          block or the blocks around it.
        """;

    /// <summary>The server's options: its name and version, the instructions, and every tool.</summary>
    /// <param name="live">The graph open in Swarf, or null when Swarf isn't running (then every tool needs a file).</param>
    /// <param name="dataFolder">Swarf's data folder, as the head was given it (<see cref="State.DataFolder"/>), whose
    /// preferences hold the maker's own rows for a tool working on a file; null for none.</param>
    public static McpServerOptions Options(Func<IWorkspace?> live, string? dataFolder)
    {
        var tools = new McpServerPrimitiveCollection<McpServerTool>();
        void Add(string name, string description, Delegate run) =>
            tools.Add(McpServerTool.Create(run, new McpServerToolCreateOptions { Name = name, Description = description }));

        Add("show", "The whole graph: every node with its place, name, operation and result, then the functions, then the errors and warnings.",
            ([Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Show()));
        Add("operations", "The operations there are, by category, with each parameter's kind, unit, default and choices. Give words to search.",
            ([Description("Words to search for in names, ids and categories; leave out for all.")] string? words = null) =>
                Text(new AssistantTools(new FileWorkspace(Core.Graphs.Graph.Empty)).Operations(words)));
        Add("describe", "One node in full: its parameters and what each is given, its result in detail (an error's or warning's code, what to try, every edge or face it concerns, and Kerf's words), and the nodes it can refer to.",
            ([Description("The node: its name, or its place (3, 6.body.2, hole:1).")] string node,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Describe(node)));
        Add("how_sure", HowSureWords,
            ([Description("The node: its name, or its place.")] string node,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.HowSure(node)));
        Add("check", "Every error and warning, with each node's place, its code, what to try, where and Kerf's words. Each failure is listed once, at its root, " +
            "with what waits on it under it: the nodes not run until it's fixed, and any loop, if, group or function call that failed only because of it. " +
            "Then the counts (as Swarf's problems list counts them) and the graph's result.",
            ([Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Check()));
        Add("print_check", PrintCheckWords,
            ([Description("The face of the model (its end, as the view shows it) to put on the bed first (an edit), by number from 0, or as-drawn; leave out to keep it.")] string? face = null,
             [Description("yes or no: whether STL, 3MF, glTF, STEP and BREP exports turn the part the way up it prints; leave out to keep it.")] string? turn_exports = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.PrintCheck(face, turn_exports)));
        Add("fit_check", FitCheckWords,
            ([Description("The bodies to check, by name or number from 1, comma between: two or more, the pairs among them; one, it with every other. Leave out for every pair.")] string? bodies = null,
             [Description("The least gap for this check only, such as 0.3 mm; leave out for the maker's (0.2 mm to start).")] string? gap = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.FitCheck(bodies, gap)));
        Add("add", "Adds a node: an operation (an id such as part.box, a name such as Box, or a function's name) with arguments as text. After a node, into a block (6.body) or a function's body (hole:), or at the end. A parameter you leave out is filled in: the lead with the nearest node above that gives what it takes (a Number is stepped over, and so is a selector node, except by a node that takes a selection: a Fillet added after an Edges node takes that node as its edges); a Join, Cut or Intersect takes that as its tool, and as its target the nearest solid above the tool that the tool wasn't made from. A node that carries a shape on (a Fillet, a Move, a Cut, an Extrude that joins) takes that shape's place for every node below it in its block: the reply lists each input that now uses the new node, so set back any you meant to keep. It also says when nothing uses the new node, when it leaves an earlier step with nothing using it (a Fillet of an earlier solid passes over every step since: \"Nothing uses drilled now: rounded works on plate, the step before it\"), and when it changes what an if, a loop, a group, a list or a function gives.",
            ([Description("The operation: an id (part.box), a name (Box) or a function's name.")] string operation,
             [Description("Arguments by parameter name, as text, every length with its unit: {\"length\": \"40 mm\", \"edges\": \"edges(@plate: .GroupBy(Axis.Z).Last())\"}.")] Dictionary<string, string>? arguments = null,
             [Description("Add it after this node (name or place).")] string? after = null,
             [Description("Add it at the end of this block (6.body) or function body (hole:).")] string? into = null,
             [Description("A name for the node, for other nodes to refer to.")] string? name = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Add(operation, arguments, after, into, name)));
        Add("set", "Sets some of a node's arguments, as text; \"default\" takes the parameter's default. A selector given another shape or other steps is another selector: the reply says what it selects, and it remembers that. One set again as it is printed is the selector it was, and keeps what it remembers: to accept a selection that has changed, use `remember`.",
            ([Description("The node: its name, or its place.")] string node,
             [Description("Arguments by parameter name, as text, every length with its unit (40 mm, 1.5 in).")] Dictionary<string, string> arguments,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Set(node, arguments)));
        Add("remember", "Remembers anew what a node's selector selects now: the one way to accept a selection that has changed (swarf.selection-changed), once you have looked and it is right. Use it at the node that says swarf.selection-changed or swarf.selection-cases-full: a node that says swarf.made-from-changed-selection or swarf.made-from-unchecked-selection is made from that one, and is cleared by remembering there, never by remembering its own selectors. Inside a loop or a function each pass and call remembers its own: name the case (a call or a loop by name, every pass or call through it; \"defaults\"; or a way as check prints it), or give a call's or a loop's own node to remember every instance under it; that also clears swarf.selection-not-checked, the note on what was remembered as a call or pass was made. The reply says what changed: \"remembered anew: 5 edges where it remembered 4\". Setting a selector again as printed never does this.",
            ([Description("The node: its name, or its place.")] string node,
             [Description("The input whose selector to remember (edges, openings, plane); \"taken\" for where a curve starts or which meeting a point takes; leave out for all the node holds.")] string? parameter = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null,
             [Description("Inside a loop or a function, which pass or call: a call or a loop by name (every instance through it), \"defaults\", or a way as check prints it.")] string? @case = null) =>
                Run(live, dataFolder, file, t => t.Remember(node, parameter, @case: @case)));
        Add("name", "Names a node, or clears its name.",
            ([Description("The node: its name, or its place.")] string node,
             [Description("The new name; leave out to clear it.")] string? name = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Name(node, name)));
        Add("sketch", "A sketch in full: its state (fully constrained, or what's free, or what conflicts), every entity where the solve put it, every constraint and dimension with its id, the numbers in it and its drawing. Check this after building a sketch: it's done when fully constrained.",
            ([Description("The sketch node: its name, or its place.")] string node,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Sketch(node)));
        Add("sketch_add", "Adds lines to a sketch's drawing, one entity, constraint or dimension a line (line top (0, 8) (50, 8); coincident top.end right.end; horizontal top; length top = 50 mm). Points and radii are millimetres where bare, in a document in millimetres; in any other, write their units ((0 mm, 8 mm)). Checked before they're kept.",
            ([Description("The sketch node.")] string node,
             [Description("The lines to add, one a line.")] string lines,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.SketchAdd(node, lines)));
        Add("sketch_remove", "Removes an entity (with the constraints and dimensions that refer to it), or one constraint or dimension, from a sketch, by its id (`sketch` lists them). What used anything removed (a path from outside, outline.top.length) is left missing, saying it was deleted, and the reply lists it: set it to something else.",
            ([Description("The sketch node.")] string node,
             [Description("The entity's, constraint's or dimension's id.")] string id,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.SketchRemove(node, id)));
        Add("sketch_dimension", "Adds a named dimension, one of the sketch's sizes: what it measures, its name, and its value (40 mm, 30°, or a number it can see, @inputs.width). Other dimensions use it by name; nodes after the sketch reach it as sketch.name.",
            ([Description("The sketch node.")] string node,
             [Description("What it measures, without a value: length bottom, distance a.end b.start, radius hole, angle a b.")] string dimension,
             [Description("The dimension's name, such as width.")] string name,
             [Description("Its value, as text: 40 mm, 30°, @inputs.width.")] string value,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.SketchDimension(node, dimension, name, value)));
        Add("delete", "Deletes a node, with its blocks. A node that used it is handed what it worked on (its base: a deleted Fillet's solid, a deleted Cut's target), where it has one and the kind fits; every other input that used it is left missing and says what it needs. The reply lists every input changed and every input left missing, what an if, a loop, a group, a list or a function now gives if that changed, and what nothing uses any more. Nothing is asked. Several siblings, named together (\"a, b, c\"), are deleted in one step: a node whose base is deleted too is handed what that one worked on.",
            ([Description("The node: its name, or its place. Several in one block: their names or places, separated by commas.")] string node,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Delete(node)));
        Add("duplicate", "Duplicates a node, with its blocks: a copy directly below it, with new ids. References inside the copy point inside the copy (a loop's body to its own loop and variable, a sketch's constraints to its own geometry); references to nodes outside are kept. A named node's copy takes the next free number (holes2). Nothing uses the copy until you set an input to it. Several siblings, named together (\"a, b\"), are copied together below the last, in one step, what they use of each other used among the copies.",
            ([Description("The node: its name, or its place. Several in one block: their names or places, separated by commas.")] string node,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Duplicate(node)));
        Add("move", "Moves a node up or down in its block, in (into the block shown above it) or out (after its block's owner). It moves the one node named, not the whole run of joined steps the app's own moves take. It never changes an input: what the node uses comes up with it, what uses it goes down with it, and the reply says \"No input changed\" and lists what moved with it. A move that would leave a node using something it can't see is refused, saying why. A move that changes what a block gives (an if's branch, a loop's body or a function: its last node; a list's items; a group's shape) says so. To change what a node uses, set its input. Several siblings side by side, named together (\"a, b\"), move together, in one step.",
            ([Description("The node: its name, or its place. Several side by side in one block: their names or places, separated by commas.")] string node,
             [Description("up, down, in or out.")] string how,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Move(node, how)));
        Add("settings", "The document's settings: its length unit, and what STL, 3MF and glTF exports of it are made to, a tolerance (how far a facet may stand off the true surface, a length, reported in the document's unit; 0.01 mm to start, 0.05 mm for a large model) and an angle between facets along a curve (15° to start). Give a tolerance or an angle to change them: an edit the maker can undo. Every export, the maker's or yours, is made to these.",
            ([Description("A tolerance, a length with its unit (0.01 mm); leave out to keep it.")] string? tolerance = null,
             [Description("An angle (15°); leave out to keep it.")] string? angle = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => Task.FromResult(t.Settings(tolerance, angle))));
        Add("table", "One of the document's tables: screws by default (M3, #8-32: clearance, tap, counterbore, counterbore-depth, countersink, countersink-angle), threads (M5, M5x0.5, 1/4-20: major, pitch), inserts (M3: diameter, depth, wall) or nuts (M3: flats, thickness, thin, clearance); every row it holds, each figure with its unit and where it comes from, and the sizes Swarf's table has that it hasn't. A Hole (and a Thread) reads its size from the document's row only; giving it a size copies Swarf's row in. Give a size and figures to set the document's row: an existing row changed (every hole of that size follows), Swarf's copied in and changed, or a new size with every figure and its source.",
            ([Description("A size, the row's key (M3, 1/4-20); leave out to list the table.")] string? size = null,
             [Description("Figures by column, each with its unit: {\"clearance\": \"3.5 mm\"}.")] Dictionary<string, string>? figures = null,
             [Description("Where the figures come from, for a new size or to say so anew.")] string? source = null,
             [Description("keep: keep the document's row of the size as the maker's own, offered to later documents in place of Swarf's; forget: forget one of the maker's own (documents that hold it keep it).")] string? mine = null,
             [Description("Which table: screws (the default), threads, inserts or nuts.")] string? table = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => Task.FromResult(t.Table(size, figures, source, mine, table))));
        Add("parameter", "Makes a top-level Number or Choice node one of the graph's parameters, or not.",
            ([Description("The node: its name, or its place.")] string node,
             [Description("true to make it a parameter, false to stop.")] bool on,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.MakeParameter(node, on)));
        Add("suppress", "Suppresses a node (on true), or switches it back on (on false): the model is worked out without it, as a delete would leave it, and every value it has is kept. What used it is handed what it worked on (a fillet's solid, a cut's target); what a delete would leave with nothing (what uses a suppressed box or sketch) is off with it. Only a whole step of the model can be, never a sketch's own lines. Several siblings, named together (\"a, b\"), in one step; none, saying why, where any can't be.",
            ([Description("The node: its name, or its place. Several in one block: their names or places, separated by commas.")] string node,
             [Description("true to suppress it, false to switch it back on.")] bool on,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Suppress(node, on)));
        Add("edit_in_place", "Answers swarf.part-again, a List's item that works on an earlier item's part (a Move of the bracket, in the List with the bracket), so the model has the part twice: the item takes the part's place and name in the List, which then holds the part once, as changed; the part as first given moves out just before the List, and every reference keeps reaching what it reached. One step.",
            ([Description("The item warned of: its name, or its place.")] string node,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.EditInPlace(node)));
        Add("keep_as_copy", "Answers swarf.part-again the other way: the item is meant to stand beside the part it works on (a second bracket, moved), so it is kept as a copy (on true) and not warned of; on false stops keeping it so. Changes nothing the model makes.",
            ([Description("The item warned of: its name, or its place.")] string node,
             [Description("true to keep it as a copy, false to stop.")] bool on,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.KeepAsCopy(node, on)));
        Add("add_case", "Adds a case to a switch node, before its default.",
            ([Description("The switch node.")] string node,
             [Description("The case's value.")] string key,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.AddCase(node, key)));
        Add("new_function", "Makes a function with inputs written name:kind=default (kinds: solid, sketch, length, angle, number, vector, yes-or-no, text, list, group, surface); a default is a number, an expression of numbers or a vector that names no node. Add its nodes with into \"name:\".",
            ([Description("The function's name.")] string name,
             [Description("Its inputs, as [\"shape:solid\", \"radius:length=3 mm\", \"at:vector=(0, 0, 5 mm)\"].")] string[]? inputs = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => Task.FromResult(t.NewFunction(name, inputs ?? []))));
        Add("new_graph", "Makes an empty .swarf file.",
            ([Description("The new file's path.")] string file) => NewGraph(file));
        Add("picture", "A picture (PNG) of a node's result, or of the graph's result: look at it to check your work. A selector node shows its faces marked.",
            ([Description("The node (name or place); leave out for the graph's result.")] string? node = null,
             [Description("iso, top, front or right.")] string? view = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Picture(live, file, node, view ?? "iso"));
        Add("export", "Writes a node's result, or the model (its end, as the view shows it: the last node that gives a part, said where that isn't the last node), to a file: stl or 3mf (a mesh for 3D printing, made to the document's export tolerance; a 3MF has each body as its own object, named by its node's name), gltf (the same mesh as a .glb, each body named and in its colour, for a web page or Blender), step (exact, for other CAD programs), brep (exact, Open CASCADE's own format, for FreeCAD, build123d and CadQuery; it holds no unit, names or colours), or svg or dxf (a sketch's outline, or a flat face's by its number, at true size in millimetres, construction left out), or csv (a Bill of materials, asm.bom, in the document's unit, for a spreadsheet). Of the graph alone, as the command line's export: never of what the maker has selected or hidden in the view. The reply gives the size and every note with its code (a body unnamed, a curve written as points, a mesh not closed).",
            ([Description("stl, 3mf, gltf, step, brep, svg, dxf or csv.")] string format,
             [Description("The file to write, with its extension.")] string path,
             [Description("The node (name or place); leave out for the model.")] string? node = null,
             [Description("For svg or dxf: a face of the node's result, by its number (as check and describe number faces), to write that flat face's outline in place of a sketch.")] int? face = null,
             [Description("Leave out unless the maker wants proof. say: Kerf checks the model closely first, and the reply says whether it is proved. require: the file is written only if it is proved. Either can take as long as the model took to make.")] string? proof = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Export(format, path, node, face, proof: proof)));
        Add("import", "Imports a file into the graph as a node, by its kind: STEP (.step, .stp) as solids, each a body; a FreeCAD document (.FCStd) as the solids FreeCAD shows, each a body named by its label, with no history (hidden shapes, links and what is not a solid left out and said); BREP (.brep, .brp: Open CASCADE's text format) as solids, read as millimetres, as it says no unit or names; STL (.stl), 3MF (.3mf) or glTF (.glb, or a .gltf holding its own data) as a mesh with a report of its health (not a solid: mesh.solid makes a sound one a solid; a 3MF's or a glTF's parts are its bodies, named from the file, a 3MF in its own unit, a glTF from metres); SVG (.svg) or DXF (.dxf) as a sketch at true size, its closed paths faces; a picture (.png, .jpg) as a reference image to draw over, never part of the model (scale it by setting scale=points with its two points' pixels and the distance); a font (.ttf, .otf, .ttc) as a Text in it. Only the file named is read (an ordinary file of one of those kinds), nothing it refers to. Kept in the document up to 2 MB, by its path beyond, unless embed says. An STL says no unit: ask the maker and give units; never guess (a unit given is taken as the maker's, and nothing warns of it). Without units it is read as millimetres and warned. The reply says what it became and every warning (what was left out, a unit assumed, a mesh's faults).",
            ([Description("The file to import, with its extension.")] string path,
             [Description("true to keep it in the document, false to keep it by its path beside the document; leave out for Swarf's choice by size.")] bool? embed = null,
             [Description("The node to put it after (name or place); leave out for the end of the graph.")] string? after = null,
             [Description("A name for the node; leave out to name it after the file.")] string? name = null,
             [Description("For an STL only: the unit its numbers are in, mm, cm, m or in, as the maker says; never a guess from the part's size. Leave out and it is read as millimetres, with the warning swarf.mesh-unit-assumed.")] string? units = null,
             [Description("A .swarf file; leave out for the graph open in Swarf.")] string? file = null) =>
                Run(live, dataFolder, file, t => t.Import(path, embed, after, name, units)));
        Add("selection", "What the maker has selected and picked in Swarf's view (the open graph only), with selectors that pick exactly those faces or edges.",
            () => Selection(live));

        return new McpServerOptions
        {
            ServerInfo = new Implementation { Name = "swarf", Version = typeof(McpTools).Assembly.GetName().Version?.ToString(3) ?? "0" },
            ServerInstructions = Instructions,
            ToolCollection = tools,
        };
    }

    // Which of the two can't be told from here (C21): a call that finds no Swarf looks for a moment, and the next looks again.
    private const string NotOpen = "Swarf isn't open, or didn't answer, so there's no open graph: once it's open, call again; or give a .swarf file as `file`";

    private static async Task<CallToolResult> Run(Func<IWorkspace?> live, string? dataFolder, string? file, Func<AssistantTools, Task<string>> work)
    {
        try
        {
            if (file is null)
            {
                var workspace = live() ?? throw new AssistException(NotOpen + " (new_graph makes one).");
                return Text(await AssistantTools.Noting(workspace, () => work(new AssistantTools(workspace))).ConfigureAwait(false));
            }

            // Saved if the tool edited it; a tool that only reads never writes the file, and says what it left (D6). A fault
            // in Swarf is thrown before anything is saved, saying the file wasn't written.
            var (said, note) = await GraphFiles.Work(file, files => work(new AssistantTools(files)), dataFolder).ConfigureAwait(false);
            return Text(note is null ? said : $"{said.TrimEnd()}\n{note}");
        }
        catch (Exception e) when (e is AssistException or FileNotFoundException or Core.Files.GraphFileException)
        {
            return Error(e.Message);
        }
        catch (SwarfFaultException e)
        {
            // A fault in Swarf while the tool worked: its words say what the model, or the file, was left as, with the detail.
            return Error(e.Message);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return Error(Failed(e));
        }
    }

    // Not a mistake in the request but Swarf failing: loud, with what failed, never a bare "an error occurred". A bug in Kerf
    // is said as Kerf's, as the store's boundary says it (SwarfFault.IsKerfs, C10).
    internal static string Failed(Exception e) => SwarfFault.IsKerfs(e)
        ? $"Swarf failed because of a fault in Kerf, the modelling library Swarf is built on (a bug in Kerf), not in the request: {e.GetType().Name}: {e.Message}"
        : $"Swarf failed: {e.GetType().Name}: {e.Message}";

    private static async Task<CallToolResult> NewGraph(string file)
    {
        if (File.Exists(file))
        {
            return Error($"{Path.GetFullPath(file)} already exists; new_graph won't overwrite it.");
        }

        await GraphFiles.Save(file, Core.Graphs.Graph.Empty).ConfigureAwait(false);
        return Text($"Made an empty graph, {Path.GetFullPath(file)}.");
    }

    private static async Task<CallToolResult> Picture(Func<IWorkspace?> live, string? file, string? node, string view)
    {
        try
        {
            var workspace = file is null
                ? live() ?? throw new AssistException(NotOpen + ".")
                : new FileWorkspace(await GraphFiles.Load(file).ConfigureAwait(false), Path.GetFileName(file));
            var drawn = await new AssistantTools(workspace).Picture(node, view, 800, 600).ConfigureAwait(false);
            // What the picture can't show (drawn by a damaged part's edges' extent, C32) said beside it.
            return new CallToolResult
            {
                Content = drawn.Note is { } note ? [ImageContentBlock.FromBytes(drawn.Png, "image/png"), new TextContentBlock { Text = InWords.Shown(note) }]
                    : [ImageContentBlock.FromBytes(drawn.Png, "image/png")],
            };
        }
        catch (Exception e) when (e is AssistException or FileNotFoundException or Core.Files.GraphFileException)
        {
            return Error(e.Message);
        }
        catch (SwarfFaultException e)
        {
            // A picture never writes its file; the fault's words say so of the file, or of the open graph.
            return Error(file is null || e.File is not null ? e.Message : new SwarfFaultException(e.Fault, Path.GetFullPath(file)).Message);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return Error(Failed(e));
        }
    }

    private static CallToolResult Selection(Func<IWorkspace?> live) =>
        live() is { } workspace ? Text(SelectionText(workspace)) : Error("Swarf isn't open, or didn't answer, so nothing is selected. Once it's open, call again.");

    /// <summary>What the maker has selected and picked, with selectors that pick exactly the picks: for MCP and the panel.</summary>
    public static string SelectionText(IWorkspace workspace)
    {
        var s = workspace.State;
        var lines = new List<string>
        {
            s.SelectedNode is { } node ? $"Selected: node {Addresses.Of(s.Graph, node.Id)}{(node.Name is { } n ? $" ({n})" : "")}." : "No node is selected.",
        };
        if (s.Picked.Count == 0)
        {
            lines.Add("Nothing is picked in the view.");
            return string.Join('\n', lines);
        }

        var items = s.Picked.Select(p => p.Item).Distinct().ToList();
        var kinds = s.Picked.Select(p => p.Kind).Distinct().ToList();
        var numbers = s.Picked.Select(p => p.Index).Order().ToArray();
        var source = items.Count != 1 ? null : PartPicks.Direct(s, items[0]) ?? (s.Graph.Find(new NodeId(items[0])) is not null ? new NodeId(items[0]) : (NodeId?)null);
        var where = source is { } within && items[0] != within.Value ? $"{PartPicks.Called(s, items[0])}, a part inside the assembly another part places: node {Addresses.Of(s.Graph, within)}" : source is { } id ? $"node {Addresses.Of(s.Graph, id)}" : "more than one node";
        lines.Add($"Picked: {kinds[0].ToString().ToLowerInvariant()}{(numbers.Length == 1 ? "" : "s")} {string.Join(", ", numbers.Select(x => x.ToString(CultureInfo.InvariantCulture)))} of {where}.");
        // On a part of an assembly, the rule is of the part's shape as it was drawn, which is where anything made from it goes.
        if (source is { } part && PartPicks.IsPart(s, part))
        {
            source = PartPicks.Shape(s, part)?.Node;
            lines.Add(source is { } made ? $"That is a part of an assembly: a feature goes on its shape, node {Addresses.Of(s.Graph, made)}, and changes every part of that shape."
                          : PartPicks.Problem(s, part));
        }

        if (source is { } from && kinds is [ElementKind.Edge] or [ElementKind.Face] && Shown.ShapeOf(s.ResultOf(from)) is Kerf.Modeling.Part or Kerf.Modeling.Sketch)
        {
            var of = kinds[0] == ElementKind.Edge ? Selects.Edges : Selects.Faces;
            var shape = Shown.ShapeOf(s.ResultOf(from))!;
            var found = Selectors.MadeByFirst(s, from, shape, of, numbers, SelectorSearch.Suggest(shape, of, numbers, count: 3));
            var word = of == Selects.Edges ? "edges" : "faces";
            lines.Add(found.Count == 0
                ? $"No selector picks exactly these; by number (which Swarf warns about): {word}(@{Addresses.Of(s.Graph, from)}: .Numbered({string.Join(", ", numbers)}))."
                : $"Selectors for exactly these: {string.Join("; ", found.Select(f => $"{word}(@{Addresses.Of(s.Graph, from)}: {Selectors.Text(s.Graph, null, f.Bound(new NodeReference(from)))})"))}" +
                  (found.Any(f => f.Steps.Any(step => step is Core.Selection.NearStep)) ? " (the nearest a point: the point stays put while the part moves, so prefer another where one is offered)." : "."));
        }

        return string.Join('\n', lines);
    }

    // Everything a tool answers goes through these: a length no one wrote in the document's unit reads in millimetres, with it
    // (InWords.Shown), never as what carries it.
    private static CallToolResult Text(string text) => new() { Content = [new TextContentBlock { Text = InWords.Shown(text) }] };

    private static CallToolResult Error(string text) => new() { Content = [new TextContentBlock { Text = InWords.Shown(text) }], IsError = true };
}
