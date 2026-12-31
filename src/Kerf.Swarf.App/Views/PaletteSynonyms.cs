using Kerf.Swarf.State;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The words people bring to the palette from other programs (Fusion, FreeCAD, Onshape, Tinkercad, OpenSCAD) and from
/// plain English, for Swarf's operations and commands. Kept here, by the operation's id or the command's title, not in
/// the operations' definitions: they are how the palette finds things, not what the operations are. A test checks
/// every key names something the palette offers, so a rename fails loudly rather than leaving a synonym behind.
/// </summary>
/// <remarks>
/// A word here must be something Swarf really does: a word for something it hasn't got belongs in
/// <see cref="PaletteAbsent"/>, which a test keeps apart from this table. A word the title already has isn't needed.
/// </remarks>
public static class PaletteSynonyms
{
    /// <summary>The synonyms of an operation (by id) or a command (by title); empty if it has none.</summary>
    public static IReadOnlyList<string> For(string key) => Table.GetValueOrDefault(key) ?? [];

    public static readonly IReadOnlyDictionary<string, string[]> Table = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        // ----- Values
        ["value.number"] = ["parameter", "variable", "user parameter", "size", "value", "constant"],
        ["value.boolean"] = ["boolean", "true or false", "checkbox", "toggle", "flag", "switch on or off"],
        ["value.vector"] = ["xyz", "position", "point in space"],

        // ----- Primitives
        ["part.box"] = ["cube", "cuboid", "block", "rectangular prism", "brick"],
        ["part.cylinder"] = ["rod", "disc", "disk", "puck", "post", "wedge of a cylinder", "sector", "pie slice", "half cylinder"],
        ["part.sphere"] = ["ball", "globe", "dome", "hemisphere", "half sphere"],
        ["part.cone"] = ["frustum", "pointed"],
        ["part.torus"] = ["ring", "donut", "doughnut", "o-ring", "bend", "elbow"],
        ["part.wedge"] = ["ramp", "triangular prism", "prism", "slope"],

        // ----- Assemblies
        ["asm.assembly"] = ["mate", "assemble", "components", "several parts", "put together", "product", "subassembly", "sub-assembly", "assembly in an assembly"],
        ["asm.frame"] = ["mate connector", "joint origin", "coordinate system", "datum", "connector", "attachment point"],
        ["asm.joint"] = ["mate", "constraint", "constrain", "hinge", "slider", "slide", "pivot", "revolute", "ball joint", "attach", "connect parts", "fasten", "mechanism", "motion"],
        ["asm.part"] = ["component", "instance", "occurrence", "place a part", "copy of a part", "press fit", "interference fit"],
        ["asm.bom"] = ["bom", "parts list", "part list", "cut list", "count parts", "how many parts", "csv", "spreadsheet"],

        // ----- Placing
        // The old names of the operations merged with D12 (docs/format-4.md), so a maker who types one still finds it.
        ["op.move"] = ["translate", "position", "shift", "nudge", "place", "move sketch", "translate sketch", "position sketch"],
        ["op.rotate"] = ["turn", "orient", "angle", "tilt"],
        ["op.scale"] = ["resize", "enlarge", "shrink", "bigger", "smaller", "scale up", "scale down", "size up", "magnify"],

        // ----- Booleans
        ["op.join"] = ["union", "combine", "merge", "add", "fuse", "weld", "group", "boolean add", "union all", "sketch union", "combine sketches", "merge sketches", "many"],
        ["op.cut"] = ["subtract", "difference", "remove", "minus", "carve", "boolean subtract", "cut all", "sketch cut", "subtract sketches", "difference of sketches"],
        ["op.intersect"] = ["intersection", "common", "overlap", "keep shared", "sketch intersection", "common area"],

        // ----- Features
        ["op.fillet"] = ["round", "rounded edge", "round over", "smooth edges", "radius edges"],
        ["op.chamfer"] = ["bevel", "angled edge", "edge break", "two distances", "distance and angle", "rolling ball", "ball chamfer", "tangent length"],
        ["op.shell"] = ["hollow", "wall thickness", "enclosure", "case", "container"],
        ["op.extrude"] = ["pad", "boss", "pocket", "linear extrude", "linear_extrude", "press pull", "push pull", "raise", "extrude cut", "offset face", "extrude sketch", "extrude to face", "up to face", "through all", "tapered extrude", "taper angle of the sides", "extrude to next", "up to next", "up to last", "slanted extrude", "oblique", "extrude along an axis", "taper with rounded corners", "tapered holes"],
        ["op.hole"] = ["drill", "bore", "counterbore", "countersink", "screw hole", "bolt hole", "clearance hole", "tapped", "tapped hole", "threaded hole", "thread a hole", "heat-set insert", "insert", "brass insert", "nut trap", "captive nut", "hex nut", "nut pocket", "hex pocket", "nut"],
        ["op.thread"] = ["bolt", "external thread", "stud", "threaded rod", "screw thread", "threads", "threaded"],
        ["op.move-faces"] = ["offset face", "offset faces", "push pull", "press pull", "direct edit", "direct modelling", "resize a hole", "widen a hole", "move face", "thicken a wall", "edit an import", "edit a step"],
        ["op.draft"] = ["taper", "draft angle", "mould", "mold", "demould"],
        ["op.thicken"] = ["solidify", "plate", "skin", "offset surface", "thicken one way", "thicken a surface", "surface to solid"],
        ["op.split"] = ["slice", "divide", "separate", "bisect", "lid", "in half", "split by face", "split body", "cut along a surface", "split by surface", "trim with a surface"],
        ["op.revolve"] = ["lathe", "spin", "rotate extrude", "rotate_extrude", "groove", "turned"],
        ["op.loft"] = ["blend", "transition", "morph", "ruled", "nose cone", "tangent loft", "curvature continuous", "loft to a point", "seam", "connectors", "loft vertices", "twist", "rail", "guide curve", "guide rail", "centreline", "centerline", "spine", "closed loft", "ring"],
        ["op.surface-loft"] = ["surface", "sheet", "surface body", "sheet body", "loft curves", "skin", "sail", "wing", "loft open curves", "ruled surface"],
        ["op.patch"] = ["fill", "fill a hole", "filled surface", "boundary surface", "cap", "cover an opening", "surface patch", "n-sided", "surface through points", "dome"],
        ["op.enclose"] = ["sew", "stitch", "knit", "surfaces to solid", "faces to solid", "close surfaces", "boundary fill", "make solid", "solidify"],
        ["sketch.name-point"] = ["tag", "label a corner", "loft connector", "seam", "loft point", "vertex name", "match points"],
        ["op.sweep"] = ["pipe", "tube", "follow path", "handle", "rail", "guide curve", "multisection", "sections along a path", "changing profile", "tapered pipe", "duct", "twist along path"],

        // ----- Patterns
        ["op.mirror"] = ["flip", "reflect", "symmetry", "mirror image"],
        ["op.pattern-line"] = ["array", "linear array", "linear pattern", "rectangular pattern", "repeat", "copy", "duplicate", "grid", "row"],
        ["op.pattern-circle"] = ["array", "circular array", "circular pattern", "polar pattern", "repeat", "copy", "duplicate", "bolt circle"],
        ["op.pattern-path"] = ["array", "curve pattern", "path pattern", "curve driven pattern", "along a curve", "repeat", "copy", "duplicate"],

        // ----- Curves
        ["curve.helix"] = ["spiral", "coil", "spring", "corkscrew"],
        ["sketch.regions"] = ["profile", "profiles", "faces of a sketch", "enclosed areas"],

        // ----- Selectors
        ["select.edges"] = ["pick edges", "edge selection", "choose edges"],
        ["select.faces"] = ["pick faces", "face selection", "choose faces"],

        // ----- Sketches
        ["sketch.drawn"] = ["draw", "drawing", "2d", "profile", "constrain", "constraint", "dimension", "parametric sketch"],
        ["sketch.text"] = ["label", "letters", "lettering", "font", "words", "emboss", "engrave", "inscription", "logo", "text on a curve", "curved text", "text on a path", "text round a circle", "ttf", "otf", "font file"],
        ["op.offset"] = ["inset", "outset", "grow", "shrink", "outline", "offset sketch"],
        ["sketch.section"] = ["cross-section", "cross section", "slice as a sketch", "cut profile", "intersect with a plane"],
        ["sketch.project"] = ["projection", "silhouette", "shadow", "outline of a solid", "edges to sketch", "convert entities", "include geometry", "trace a solid"],
        ["sketch.round-corners"] = ["fillet corners", "sketch fillet", "radius corners"],
        ["sketch.chamfer-corners"] = ["bevel corners", "sketch chamfer", "cut corners"],
        ["sketch.superellipse"] = ["squircle", "soft square", "super ellipse"],
        ["sketch.hull"] = ["convex hull", "wrap round", "rubber band", "belt round", "shrink wrap"],
        ["sketch.full-round"] = ["round end", "round nose", "round over", "full fillet"],
        ["sketch.line-to-shape"] = ["thicken a line", "stroke", "offset both sides", "trace a line", "wall from a line", "expand line", "slot along a path"],
        ["sketch.place"] = ["place on a plane", "place on a face", "sketch on face", "on a face", "face sketch", "sketch plane", "put on"],
        ["plane.offset"] = ["workplane", "work plane", "construction plane", "datum plane", "reference plane", "plane"],
        ["plane.of-face"] = ["workplane", "work plane", "face plane", "datum plane", "plane on face"],
        ["axis.of-edge"] = ["datum axis", "construction axis", "edge axis", "line"],
        ["axis.of-face"] = ["datum axis", "hole axis", "cylinder axis", "centre line", "center line"],
        ["axis.through"] = ["datum axis", "axis through point", "pivot", "hinge"],
        ["plane.between"] = ["mid plane", "midplane", "middle plane", "symmetry plane", "datum plane", "centre plane", "center plane"],
        ["plane.of-sketch"] = ["sketch plane", "datum plane", "work plane"],
        ["axis.along"] = ["datum axis", "construction axis", "direction", "vector axis", "diagonal"],
        ["point.along"] = ["datum point", "reference point", "midpoint", "mid point", "middle of an edge", "point on edge", "point on curve", "divide", "end of an edge"],
        ["point.meeting"] = ["datum point", "reference point", "intersection", "intersection point", "intersect", "pierce", "where they cross", "edge and face"],
        ["curve.line"] = ["3d line", "straight path", "segment", "path"],
        ["curve.polyline"] = ["3d polyline", "path", "pipe run", "bent line", "zigzag", "points", "wire frame"],
        ["curve.spline"] = ["3d spline", "spline through points", "path", "smooth curve", "rail", "guide curve", "points", "interpolate"],
        ["curve.of-edges"] = ["composite curve", "project curve", "extract edges", "edge curve", "rail", "guide curve", "path from edges", "3d curve", "start point", "start of a path", "set the start", "seam"],
        ["curve.opening"] = ["hole in a surface", "gap", "free edge", "open edge", "naked edge", "boundary", "rim", "mouth", "fill a hole", "find holes"],
        ["curve.bridge"] = ["blend curve", "bridge curve", "connect curves", "join curves", "smooth join", "transition curve", "fillet between curves", "tangent curve", "g2", "curvature continuous"],
        ["curve.on-faces"] = ["project curve", "projected curve", "wrap", "curve on surface", "drape", "shadow", "project onto face", "split line"],
        ["curve.where-faces-meet"] = ["intersection curve", "intersect faces", "surface intersection", "section curve", "where they cross", "seam"],
        ["curve.from-views"] = ["two view curve", "combine projections", "plan and elevation", "sketch on sketch", "3d curve from sketches", "projection curve", "handrail"],
        ["axis.of-sketch"] = ["datum axis", "sketch axis", "centre line", "center line"],
        ["Rectangle"] = ["square", "rect"],
        ["Circle"] = ["disc", "disk"],
        ["Polygon"] = ["hexagon", "hex", "triangle", "octagon", "pentagon", "nut"],
        ["Slot"] = ["obround", "stadium", "oblong", "elongated hole"],
        ["Trapezoid"] = ["trapezium", "tapered rectangle", "keystone", "dovetail"],
        ["Rounded rectangle"] = ["rounded square", "rounded box", "pill"],

        // ----- Sketch mode's tools
        ["Sketch: Three-point arc"] = ["3 point arc", "3-point arc", "arc through points"],
        ["Sketch: Ellipse"] = ["oval", "ellipses", "centre ellipse", "center ellipse"],
        ["Sketch: Spline"] = ["splines", "bezier", "curve", "control point spline", "nurbs", "freeform", "free-form curve"],
        ["Sketch: Centre rectangle"] = ["center rectangle", "center point rectangle", "centered rectangle", "rectangle from centre"],
        ["Sketch: Polygon"] = ["regular polygon", "inscribed polygon", "circumscribed polygon", "hexagon sketch"],
        ["Sketch: Fillet"] = ["sketch fillet", "2d fillet", "corner radius", "radius a corner"],
        ["Sketch: Mirror"] = ["sketch mirror", "mirror entities", "symmetric copy"],
        ["Sketch: Pattern in a line"] = ["linear pattern", "linear sketch pattern", "rectangular pattern", "step and repeat", "sketch pattern"],
        ["Sketch: Pattern round a circle"] = ["circular pattern", "circular sketch pattern", "radial pattern", "bolt circle"],
        ["Sketch: Offset"] = ["offset entities", "sketch offset", "offset curve", "parallel copy", "inset", "outset", "wall"],
        ["Sketch: Trim"] = ["power trim", "trim curves", "cut back", "delete segment"],
        ["Sketch: Extend"] = ["extend line", "lengthen"],
        ["Sketch: Model edge"] = ["project", "project edge", "convert entities", "use", "use edge", "external geometry", "include", "reference"],

        // ----- In a sketch only
        ["geometry.point"] = ["dot", "vertex", "hole centre"],
        ["geometry.line"] = ["segment", "straight", "edge"],
        ["geometry.arc"] = ["curve", "radius line"],
        ["constraint.coincident"] = ["constrain", "join points", "connect", "snap together"],
        ["constraint.on"] = ["constrain", "point on curve", "on line"],
        ["constraint.horizontal"] = ["constrain", "level"],
        ["constraint.vertical"] = ["constrain", "upright", "plumb"],
        ["constraint.parallel"] = ["constrain"],
        ["constraint.perpendicular"] = ["constrain", "right angle", "square to", "normal"],
        ["constraint.collinear"] = ["constrain", "in line"],
        ["constraint.tangent"] = ["constrain", "smooth", "touching"],
        ["constraint.equal"] = ["constrain", "same length", "same size", "same radius"],
        ["constraint.concentric"] = ["constrain", "same centre", "same center"],
        ["constraint.midpoint"] = ["constrain", "middle", "centre of line"],
        ["constraint.symmetric"] = ["constrain", "mirror about"],
        ["constraint.fix"] = ["constrain", "lock", "anchor", "ground", "pin"],
        ["dimension.distance"] = ["dimension", "size", "spacing", "gap"],
        ["dimension.hdistance"] = ["dimension", "size", "width"],
        ["dimension.vdistance"] = ["dimension", "size", "height"],
        ["dimension.length"] = ["dimension", "size", "long"],
        ["dimension.radius"] = ["dimension", "size"],
        ["dimension.diameter"] = ["dimension", "size", "dia", "bore size"],
        ["dimension.angle"] = ["dimension", "degrees"],
        ["dimension.arc-angle"] = ["dimension", "included angle"],

        // ----- Programs
        ["value.is-error"] = ["try", "catch", "failed", "fallback"],
        ["list.push"] = ["append", "add to list"],
        ["list.count"] = ["length of list", "number of items", "how many"],
        ["flow.if"] = ["condition", "branch", "else", "when"],
        ["flow.switch"] = ["case", "choose", "match"],
        ["flow.repeat"] = ["loop", "for", "iterate", "times"],
        ["flow.while"] = ["loop", "repeat while"],
        ["flow.until"] = ["loop", "repeat until"],
        ["value.group"] = ["object", "struct", "folder", "inputs"],
        ["value.list"] = ["sequence", "collection", "items"],
        ["New function"] = ["module", "macro", "reusable", "subroutine", "define"],

        // ----- Commands
        ["Undo"] = ["revert", "step back"],
        ["Delete the node"] = ["remove", "erase", "trash"],
        ["Suppress the node"] = ["disable", "turn off", "switch off", "deactivate", "skip", "bypass", "comment out", "exclude"],
        ["Unsuppress the node"] = ["enable", "turn on", "switch on", "activate", "restore", "include"],
        [MainView.GroupTheseTitle] = ["wrap", "group selection", "nest", "put in a group"],
        [MainView.UngroupTitle] = ["unwrap", "flatten", "dissolve", "explode group", "take out of group", "unnest"],
        ["New graph"] = ["new file", "new document", "new design", "new part", "from scratch"],
        ["Open…"] = ["load", "open file"],
        [MainView.ImportTitle] = ["bring in", "open step", "open stl", "open 3mf", "open gltf", "glb", "open brep", "brp", "open freecad", "fcstd", "stp", "logo", "laser file", "supplier", "thingiverse", "printables"],
        [MainView.PictureTitle] = ["picture", "photo", "photograph", "image", "underlay", "background", "blueprint", "scan", "canvas", "png", "jpeg", "jpg"],
        [State.Editable.Command] = ["explode", "convert to sketch", "edit drawing", "unlink", "break link", "edit svg", "edit dxf", "make sketch"],
        [State.ReferenceImages.ScaleCommand] = ["calibrate", "two points", "scale picture", "scale image", "scale photo"],
        ["Save"] = ["store", "write"],
        ["Export as C#…"] = ["code", "csharp", "c sharp", "program"],
        ["Export as STL… (for 3D printing)"] = ["print", "slicer", "download", "mesh", "cura", "prusa", "bambu"],
        ["Export as 3MF… (for 3D printing)"] = ["print", "slicer", "download", "prusa", "bambu", "orca"],
        ["Export as STEP… (for other CAD programs)"] = ["download", "fusion", "freecad", "onshape", "solidworks", "stp", "cad"],
        ["Export as glTF… (to show it: a web page, Blender)"] = ["glb", "blender", "web", "website", "three.js", "threejs", "augmented reality", "render", "download", "mesh"],
        ["Export with proof…"] = ["exact", "accuracy", "accurate", "tolerance", "verify", "verified", "certified", "how sure", "assurance", "download"],
        ["Export as BREP… (for FreeCAD and Open CASCADE)"] = ["brp", "occt", "opencascade", "build123d", "cadquery", "freecad", "download", "cad"],
        ["Draw the selected sketch in the view"] = ["edit sketch", "sketch mode", "enter sketch"],
        ["Move in the view"] = ["triad", "gizmo", "manipulator", "turn in the view", "rotate in the view", "drag to move", "drag to rotate"],
        ["Fit the model in the view"] = ["zoom to fit", "zoom all", "zoom extents", "home", "frame"],
        ["Expand every node"] = ["unfold", "open all", "show blocks"],
        ["Collapse every node"] = ["fold", "close all", "hide blocks"],
        ["Open the guide"] = ["help", "docs", "documentation", "manual", "tutorial", "how to"],
        ["Welcome"] = ["getting started", "start", "begin", "first steps"],
        ["About Swarf"] = ["version", "licence"],
        [MainView.ReportTitle] = ["bug", "report", "fault", "crash", "email", "feedback"],
        ["Section box"] = ["clip", "cross section", "clipping box"],
        ["Section across X"] = ["clip", "cross section", "section plane"],
        ["Section across Y"] = ["clip", "cross section", "section plane"],
        ["Section across Z"] = ["clip", "cross section", "section plane"],
        ["Previous view"] = ["back", "last view"],
        ["Orthographic or perspective"] = ["projection", "parallel", "ortho"],
        ["Hidden edges dashed, or not"] = ["x-ray", "see through", "hidden lines"],
        ["Isolate the picked faces"] = ["solo", "hide others"],
        ["Show all faces and shapes"] = ["unhide", "show hidden", "reveal"],
        ["Focus on the selected shape"] = ["solo", "ghost the rest"],
        ["Pin the measurement"] = ["measure", "ruler", "inspect", "distance"],
        // Check fit: the words other programs use for it (Fusion's and SolidWorks' interference, OrcaSlicer's), and a maker's own.
        ["Check fit: do the parts overlap or touch?"] = ["interference", "check interference", "clearance", "collision", "clash", "intersecting parts", "parts fit", "gap between parts"],
        ["List everything under the cursor"] = ["pick behind", "cycle selection", "select other"],
        [SmoothRuns.Name] = ["tangent chain", "tangent edges", "tangency", "loop", "edge loop", "edge chain", "select chain", "smooth edges"],
        ["Select similar"] = ["select same", "select like", "matching"],
        ["Dark theme"] = ["dark mode", "night"],
        ["Light theme"] = ["light mode", "day"],
        ["Theme as the system's"] = ["auto theme", "follow the system"],
        [MainView.ExplanationsTitle] = ["help text", "descriptions", "documentation", "hide help", "settings panel"],
        [MainView.CompactTitle] = ["dense", "density", "spacing", "smaller", "properties panel", "settings panel"],
        ["Chat with Claude"] = ["ai", "assistant", "llm"],
    };
}
