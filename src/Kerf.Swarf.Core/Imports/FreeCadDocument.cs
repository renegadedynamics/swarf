// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever the program imports a FreeCAD document: so the node and the exported code choose the
// same objects from the file, read them by the same code, and say the same of what they leave out. It uses only System,
// LINQ and Kerf (and ImportNames, Swarf's one rule for a body's name from a file, exported beside it), and names every
// other type in full, so it reads alike in both places.

using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A FreeCAD document (<c>.FCStd</c>) read as its final shapes (C28, the owner's ruling of 1 December 2026): each solid it
/// shows comes in as a body named by its Label, with no history. A <c>.FCStd</c> is a zip holding <c>Document.xml</c> (the
/// objects and their properties), <c>GuiDocument.xml</c> (how each is shown) and each object's shape as OCCT's BREP, which
/// Kerf reads.
/// <para>
/// <b>What comes in is what FreeCAD shows.</b> Every object that stores a shape is a candidate, except a PartDesign Body's
/// own features (the Body's stored shape is its Tip's, placed: its features are its history). A candidate shown is read; one
/// hidden that another object uses (a Cut's tool, an Extrude's sketch) is an intermediate shape, counted; one hidden that
/// nothing uses is left out and said by its label. A container that places what it holds (by the extensions Document.xml
/// lists for it: an <c>App::Part</c>, an Assembly, a Python container with a GeoFeatureGroup) hides what it holds when it
/// is hidden, as FreeCAD draws it, and its placement, composed with those of the containers above it, places it; a shape's
/// BREP already carries its object's own placement. FreeCAD's lengths are millimetres, always.
/// </para>
/// <para>
/// <b>Wrong is loud:</b> a shape that doesn't read, one missing from the zip, an object (or anything it depends on, by a
/// link, an expression or a container) that may be stale (never recomputed, its last recompute failed, reading another
/// document, naming an object that isn't there), a link (to another file or within this one), what isn't a solid, a solid
/// stored mirrored or placed farther than Swarf imports, a container Swarf doesn't know, a newer format: each
/// said by label. <b>Someone else's data:</b> the zip is never extracted; its entries are counted from its end record before
/// its directory is read, every name is judged before any is read, each entry's bytes are counted as they decompress (never
/// the sizes the zip claims), the XML is read with no DTD and no resolver and its depth bounded, every label is cut in what
/// is said, each shape is read by Kerf within Kerf's limits on what its data makes the reading do (from Kerf
/// 0.10.0-offline.22), and the whole reading is behind one boundary that says what is thrown as whose it is (C10): a damaged
/// file as the file's, in Swarf's words, a bug in Kerf as Kerf's.
/// </para>
/// </summary>
public static class FreeCadDocument
{
    // <exported>
    /// <summary>The bounds a FreeCAD document is read within, each past any real document: the tests give smaller ones.</summary>
    public sealed record FreeCadLimits
    {
        /// <summary>The most entries in the zip: a shape file per object, and FreeCAD's few of its own.</summary>
        public int MaxEntries { get; init; } = 20_000;

        /// <summary>The most bytes Document.xml or GuiDocument.xml may decompress to: a document of thousands of objects is a
        /// few megabytes.</summary>
        public long MaxXmlBytes { get; init; } = 64L * 1024 * 1024;

        /// <summary>The most bytes one shape may decompress to: Swarf's largest file (256 MB).</summary>
        public long MaxShapeBytes { get; init; } = 256L * 1024 * 1024;

        /// <summary>The most bytes every entry read may decompress to together.</summary>
        public long MaxTotalBytes { get; init; } = 1024L * 1024 * 1024;

        /// <summary>The deepest the XML nests: FreeCAD's is under ten.</summary>
        public int MaxDepth { get; init; } = 64;

        /// <summary>The most objects a document may hold.</summary>
        public int MaxObjects { get; init; } = 20_000;

        /// <summary>The most solids the shapes read may hold together, each counted every place it is used, as many as
        /// <see cref="MaxObjects"/>.</summary>
        public long MaxSolids { get; init; } = 20_000;

        /// <summary>The most parts the shapes read may hold together: every solid, shell, face, wire, edge and vertex
        /// counted each place it is used, the shapes themselves and their compounds too, counted over each shape's distinct
        /// parts once Kerf has read it. What Swarf's walks over a shape cost (its solids found, each solid checked) follows
        /// this count, not the shape's bytes, as a compound of placed copies of a compound of copies is a few hundred bytes a
        /// level. A box is 86; a part of 300 faces about 5,000; a 20 by 20 array of that part about 2 million; 20,000 boxes
        /// 1.7 million.</summary>
        public long MaxShapeParts { get; init; } = 5_000_000;

        /// <summary>The most placement items Kerf's readings of the shapes may make together (review 6, M1), by Kerf's own
        /// count (its <c>ReadLimits.MaxPlacementItems</c>, from Kerf 0.10.0-offline.22): a BREP's placement is a chain of
        /// items, and a product of earlier placements copies its right-hand chain, so a line of 18 bytes can make 1,000 items
        /// (about 170 bytes each). Kerf bounds each shape's reading; what a shape's placements make stays with its bodies, so
        /// the document's shapes are bounded together too, each read within what is left. Kerf doesn't say how many it
        /// counted, so each shape is charged the limit it was read within, measured from 10 and doubled each time Kerf
        /// refuses it for that alone: at most twice Kerf's count, or 10. A solid placed once is charged 10 (Kerf counts
        /// 2), so 20,000 such shapes 200,000; a compound of 20,000 copies moved once to three times 163,840 (Kerf counts
        /// 133,333); a plate cut by 3,000 located holes 20,480 (Kerf counts 4 a hole). At the bound Kerf keeps at most
        /// about 340 MB of placements, and its reading of one shape takes about a quarter of a second.</summary>
        public long MaxPlacementItems { get; init; } = 2_000_000;

        /// <summary>The most steps Kerf's walks of one shape may take where its listings, not its size, set their length
        /// (Kerf's <c>ReadLimits.MaxWalkSteps</c>, from Kerf 0.10.0-offline.22): its check of every sub-shape's placement at
        /// every place it is used, each curve of an edge compared as another is added, each version-1 face's edges. Counted by
        /// Kerf before each walk and refused past it, so a shape listing its parts many times over is refused as too large.
        /// Half Kerf's own 200,000,000 (the coordinator's ruling on review 8, S2): real shapes cost Kerf 1.6 to 5 steps a part,
        /// and up to 9.7 as version-1 data, so at the parts' bound about 50 million at most, and OCCT's own data 18.8 million;
        /// a shape made to be slow within it (boxes whose every sub-shape is placed by a chain of 700 moves) takes Swarf about
        /// half the 6.5 minutes it took at Kerf's figure, Cancel heard throughout. Kerf's own refusals in a read are told
        /// apart by their limits, so it isn't set to 0, nor to a measure of the placements (10 doubled).</summary>
        public long MaxWalkSteps { get; init; } = 100_000_000;

        /// <summary>The farthest from the origin, in millimetres, a container may be placed or a solid may reach (10 km): what
        /// lies farther (a site's survey coordinates, a placement gone wrong) isn't a part Swarf models, so it is left out and
        /// said, never brought in.</summary>
        public double MaxReach { get; init; } = 1e7;

        /// <summary>The most characters of a label, a type or a file's name said in a message: a label of millions of
        /// characters is someone else's data, and a message is read by a person.</summary>
        public int MaxSaid { get; init; } = 200;

        /// <summary>The default bounds.</summary>
        public static FreeCadLimits Default { get; } = new();
    }

    /// <summary>A body read: the label FreeCAD gives it (with a number where its shape holds several solids), its name in
    /// Swarf (the label by <c>ImportNames</c>, Swarf's one rule for a name from a file), its solid in millimetres, placed, and
    /// the object it came from.</summary>
    public sealed record FreeCadBody(string Label, string Name, global::Kerf.Topology.Shape Solid, string Object);

    /// <summary>Something said of the reading: Swarf's code, its words, what to try, and Kerf's words where Kerf said it.</summary>
    public sealed record FreeCadNote(string Code, string Words, string Try = "", string? Detail = null);

    /// <summary>A document read: its bodies in the document's order, what was said, and a line saying what it was.</summary>
    public sealed record FreeCadRead(System.Collections.Generic.IReadOnlyList<FreeCadBody> Bodies, System.Collections.Generic.IReadOnlyList<FreeCadNote> Notes, string Summary);

    /// <summary>The newest Document.xml schema Swarf knows: FreeCAD's from 0.14 to 1.0.</summary>
    public const int KnownSchema = 4;

    /// <summary>The newest file version Swarf knows, written by FreeCAD 0.19 to 1.0.</summary>
    public const int KnownFileVersion = 1;

    /// <summary>
    /// A FreeCAD document's final solids, or why it can't be read (<see cref="Refused"/>, a code and words a maker can act
    /// on). The one boundary, sorting what the reading throws by whose it is (C10, <see cref="KerfFaults"/>): the zip's or the
    /// XML's own readers refusing the data, or Kerf refusing what the data asks of it, is the file being damaged, said with
    /// where; a bug in Kerf ends the reading as Kerf's (<see cref="KerfFaulted"/>), with Report a problem… offered; anything
    /// else, Swarf's own or whose can't be told, goes on as it was thrown, to be said as a fault in Swarf or Kerf, never as
    /// the file's. A cancellation is passed on.
    /// </summary>
    public static FreeCadRead OpenFreeCad(byte[] bytes, string fileName, System.Threading.CancellationToken cancellationToken, FreeCadLimits? limits = null)
    {
        var where = new string[] { "its zip's directory" };
        try
        {
            return FreeCadReadAll(bytes, fileName, limits ?? FreeCadLimits.Default, where, cancellationToken);
        }
        catch (System.OutOfMemoryException)
        {
            // Never said as damage (review 4, N5): the file may be whole, and too much to read.
            throw new Refused("swarf.import-too-large", $"{fileName} needs more memory to read ({where[0]}) than Swarf has, so it isn't read.",
                "Split the document in FreeCAD, or copy the parts you need into a document of their own, and import each; a pattern of many copies is better imported once and repeated in Swarf.");
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: false, out var threw) || e is System.IO.InvalidDataException)
        {
            // A bug in Kerf ends the reading as Kerf's (KerfFaults.Caught throws it). The zip's reader refusing its data (a
            // damaged directory or entry), or Kerf's refusal of what the data asks of it, is the file's; but Kerf's refusal only
            // where Kerf marked it so: one thrown inside Kerf that Kerf doesn't mark may be a refusal or a bug, and goes on, to be
            // said as a fault in Swarf or Kerf, to report (C10, as the search for a pick's rule says it).
            KerfFaults.Caught(e, threw, $"reading {where[0]} of {fileName}", asked: true);
            if (threw == KerfThrew.Refusal && !(e is global::Kerf.Modeling.ModelingException || global::Kerf.Diagnostic.IsKernelFailure(e) || global::Kerf.Diagnostic.IsKernelArgumentError(e)))
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
            }

            throw new Refused("swarf.import-freecad-damaged", $"{fileName} is damaged ({where[0]}), so Swarf can't read it.",
                "Open it in FreeCAD and save it again.");
        }
    }

    /// <summary>
    /// How many entries a zip's directory says it holds, read from its end record (and the zip64 one where that says so)
    /// before the directory itself is read, so a zip claiming millions of entries is refused without reading one. Null where
    /// there is no end record: not a zip.
    /// </summary>
    public static long? ZipEntryCount(System.ReadOnlySpan<byte> zip)
    {
        // The end record is 22 bytes and a comment of up to 65,535 after it: looked for from the end.
        for (var at = zip.Length - 22; at >= System.Math.Max(0, zip.Length - 22 - 65_535); at--)
        {
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(zip[at..]) != 0x06054b50)
            {
                continue;
            }

            long count = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(zip[(at + 10)..]);
            if (count == 0xFFFF && at >= 20 && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(zip[(at - 20)..]) == 0x07064b50)
            {
                // Zip64: the locator says where the zip64 end record is, which holds the true count.
                var record = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(zip[(at - 20 + 8)..]);
                if (zip.Length < 56 || record > (ulong)(zip.Length - 56) || System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(zip[(int)record..]) != 0x06064b50)
                {
                    return long.MaxValue; // a zip64 record that isn't where it says: as good as unbounded
                }

                var big = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(zip[((int)record + 32)..]);
                count = big > long.MaxValue ? long.MaxValue : (long)big;
            }

            return count;
        }

        return null;
    }

    /// <summary>Whether a name within a zip stays within it: no <c>..</c> or <c>.</c> part, no backslash, no drive, no empty
    /// part, nothing that names another computer, no control character.</summary>
    public static bool ZipNameStaysInside(string name)
    {
        if (name.Length == 0 || name.Contains('\\', System.StringComparison.Ordinal) || name.Contains(':', System.StringComparison.Ordinal) ||
            name.StartsWith('/') || name.Any(char.IsControl))
        {
            return false;
        }

        return name.Split('/').All(p => p.Length > 0 && p != ".." && p != ".");
    }

    // How an object holds what its Group lists, which decides whether it places and hides them.
    private enum FreeCadHolding
    {
        None,       // holds nothing
        Plain,      // a plain group: holds without placing or hiding (FreeCAD sets its members' eyes one by one)
        Placing,    // a GeoFeatureGroup (App::Part, an Assembly, a Python one): places and hides what it holds
        Body,       // a PartDesign Body: what it holds is its history
        Origin,     // an origin: its axes and planes are FreeCAD's, not the document's
        LinkGroup,  // App::LinkGroup: how it places what it holds isn't established, so that is left out and said
        Unknown,    // holds by a Group of a kind Swarf doesn't know
    }

    // An object of Document.xml as the reading needs it. Every text in it is bounded as it is read, once (review 3, M1):
    // nothing later can then cost more for a long text, however many shapes, links or notes reach it.
    private sealed class FreeCadObject
    {
        public required string Name { get; init; }          // its key (Key, in the reading)
        public string Type { get; set; } = "";               // cut
        public string Label { get; set; } = "";              // cut, as said
        public string? LabelKey { get; set; }                // its key, which a <<label>> finds; null where it has none
        public string Stem { get; set; } = "";               // its body's name, by ImportNames from the whole label
        public bool StemChanged { get; set; }
        public bool Touched { get; set; }
        public bool Invalid { get; set; }
        public string? Error { get; set; }                   // cut to ten times MaxSaid
        public string? ShapeFile { get; set; }               // at most the longest name a zip holds
        public bool HasShape { get; set; }
        public bool ShapeInline { get; set; }
        public bool? Visible { get; set; }
        public bool? ShownInGui { get; set; }
        public uint? Colour { get; set; }
        public double[]? Placement { get; set; }
        public FreeCadHolding Holds { get; set; }
        public System.Collections.Generic.List<string> Extensions { get; } = [];
        public System.Collections.Generic.List<string> Group { get; } = [];
        public System.Collections.Generic.List<string> Elements { get; } = [];
        public System.Collections.Generic.List<string> Uses { get; } = [];
        public System.Collections.Generic.List<string> Named { get; } = [];
        public System.Collections.Generic.HashSet<string>? NamedOnce { get; set; } // what Named holds: each word kept once
        public System.Collections.Generic.List<string> OtherFiles { get; } = [];   // distinct, at most ten, each cut
        public bool MoreOtherFiles { get; set; }
        public System.Collections.Generic.List<string> Missing { get; } = [];      // distinct keys, at most ten
        public bool MoreMissing { get; set; }
        public string? Tip { get; set; }
        public string? LinkedTo { get; set; }
        public string? LinkedFile { get; set; }
        public bool HiddenGroup { get; set; }    // holds by a Group of FreeCAD's hidden scope, as a Draft Layer does
        public bool? LayerClass { get; set; }    // whether its Python class is Draft's Layer; null where no class is written
        public string Said { get; set; } = "";
        public string FromWords { get; set; } = "";     // " (from a.FCStd, b.FCStd)", made once
        public string MissingWords { get; set; } = "";  // " (naming “X”, which the document doesn't hold)", made once
    }

    // Where an object sits: what the containers above it do to it.
    // Its placement is one transformation, composed as each container is passed (null where none moves it), never a chain of
    // locations as deep as the nesting.
    // Unplaced says why what it holds can't be placed; Far, that the reason is a container placed farther than Swarf imports.
    private sealed record FreeCadFrame(bool InBody, bool Hidden, FreeCadObject? LinkGroup, FreeCadObject? Unknown, global::Kerf.Geometry.Transform3D? Place, string? Unplaced, bool Far);

    // Why a shape may not be current: one state, "may be stale", whatever its cause. Each cause is an object's own (it changed
    // and wasn't recomputed, its recompute failed, it reads another document, it names an object the document doesn't hold),
    // and each is spread the same way, from the object that has it to everything that depends on it, however far: FreeCAD
    // marks only the object itself. A cause added here is spread, said on what is imported and said by the backstop alike.
    private enum FreeCadStale
    {
        Failed,          // Invalid: its last recompute failed (FreeCAD's error said)
        NotRecomputed,   // Touched: changed and not recomputed before saving
        OtherDocument,   // reads another document (an XLink with a file), whose shapes may have changed since
        Missing,         // names by a link an object the document doesn't hold, so its stored shape can't be made again
    }

    private static readonly FreeCadStale[] FreeCadStaleCauses = [FreeCadStale.Failed, FreeCadStale.NotRecomputed, FreeCadStale.OtherDocument, FreeCadStale.Missing];

    private static bool FreeCadStaleOwn(FreeCadStale cause, FreeCadObject o) => cause switch
    {
        FreeCadStale.Failed => o.Invalid,
        FreeCadStale.NotRecomputed => o.Touched,
        FreeCadStale.OtherDocument => o.OtherFiles.Count > 0,
        _ => o.Missing.Count > 0,
    };

    // Kinds that make no shape a solid is built from by any edge Swarf doesn't follow, or reach a solid only through an
    // expression naming them, which Swarf follows (C28, review 2's S2). Chosen from FreeCAD's documented object kinds, by
    // workbench, as Document.xml writes their types: TechDraw's pages, templates, views, dimensions, balloons and annotations;
    // the spreadsheet, the VarSet and the Assembly's bill of materials (a spreadsheet: values, which reach a shape only by an
    // expression); App's annotations, text documents and measurements, and Measure's; meshes and point clouds (Mesh, Points,
    // Inspection), FEM's analyses and CAM's jobs (still written `Path::` in every FreeCAD so far; there is no `CAM::` type);
    // and a reference image. Most of them make no shape at all; the few that do (a TechDraw projection's edges, a CAM area's
    // faces) make one that only a link or an expression would carry into a solid, and Swarf follows those. So one of these
    // changed and reaching nothing imported can't have changed a solid, and the backstop doesn't say it: a document with
    // drawings left out of date ("Keep updated" off) would otherwise warn on every import. Every other kind, a Python
    // feature's above all, stays in the backstop.
    private static readonly string[] FreeCadNeverDrives =
    [
        "TechDraw::", "Spreadsheet::", "App::VarSet", "Assembly::BomObject", "App::Annotation", "App::TextDocument", "App::MeasureDistance",
        "Measure::", "Mesh::", "Points::", "Inspection::", "Fem::", "Path::", "Image::",
    ];

    // The longest name a zip's entry can have (its length is a 16-bit count): a shape's file named longer can't be in the
    // zip, so its name is kept only to be said.
    private const int FreeCadLongestEntry = 65_535;

    // The counts of a shape Kerf read (FreeCadHeld), again, from the shape Kerf built, which decides what Swarf walks: each
    // distinct sub-shape (Kerf's TShape, so a shape listed in many places is counted
    // once, its counts used at each) is counted once from its own sub-shapes', hearing Cancel. Every sub-shape is taken
    // at no placement, so its children come with their own placements alone and nothing is composed.
    private static FreeCadHeld FreeCadCountHeld(global::Kerf.Topology.Shape shape, System.Threading.CancellationToken token)
    {
        const long most = 1L << 60;
        static long Sum(long a, long b) => System.Math.Min(a + b, most);
        var held = new System.Collections.Generic.Dictionary<global::Kerf.Topology.Shape, FreeCadHeld>(global::Kerf.Topology.ShapeComparer.Same);
        var steps = 0;

        // Depth first, without recursion: each shape is entered, then summed once its children are.
        var stack = new System.Collections.Generic.Stack<(global::Kerf.Topology.Shape Shape, bool Entered)>();
        var root = shape.Located(new global::Kerf.Topology.Placement());
        stack.Push((root, false));
        while (stack.Count > 0)
        {
            if (++steps % 4096 == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            var (s, entered) = stack.Pop();
            if (held.ContainsKey(s))
            {
                continue;
            }

            if (!entered)
            {
                stack.Push((s, true));
                foreach (var child in s.Children)
                {
                    if (++steps % 4096 == 0)
                    {
                        token.ThrowIfCancellationRequested();
                    }

                    var bare = child.Located(new global::Kerf.Topology.Placement());
                    if (!held.ContainsKey(bare))
                    {
                        stack.Push((bare, false));
                    }
                }

                continue;
            }

            var type = s.Type;
            long parts = 1, solids = type == global::Kerf.Topology.ShapeType.Solid ? 1 : 0;
            long loose = type is global::Kerf.Topology.ShapeType.Face or global::Kerf.Topology.ShapeType.Edge or global::Kerf.Topology.ShapeType.Vertex ? 1 : 0;
            foreach (var child in s.Children)
            {
                if (++steps % 4096 == 0)
                {
                    token.ThrowIfCancellationRequested();
                }

                var of = held[child.Located(new global::Kerf.Topology.Placement())];
                parts = Sum(parts, of.Parts);
                if (type != global::Kerf.Topology.ShapeType.Solid)
                {
                    solids = Sum(solids, of.Solids);
                    loose = Sum(loose, of.Loose);
                }
            }

            held[s] = new FreeCadHeld(parts, solids, type == global::Kerf.Topology.ShapeType.Solid ? 0 : loose);
        }

        return held[root];
    }

    // What a shape's BREP holds, counted from its own table of shapes before Kerf reads it (review 4, M1): Parts, every
    // sub-shape each place it is used, the shape too; Solids, each solid likewise; Loose, each face, edge or vertex held
    // other than by a solid (what is said as left out beside a shape's solids). BREP stores each sub-shape once and refers to
    // it by number, each time with a placement, so a compound of ten placed copies of a compound of ten copies of … a box is
    // a few hundred bytes a level and holds ten to the power of its depth. Every walk over a shape (Kerf's own as it reads,
    // within its limits; Swarf's, its solids and a solid's faces) costs what it holds, not what it weighs: so it is counted
    // first, linearly, each sub-shape's counts the sums of its own sub-shapes', worked out once in the order the table lists
    // them (each after what it holds), and a shape past the bounds is never handed to Kerf. A count stops growing at 2^60, so
    // never wraps.
    private readonly record struct FreeCadHeld(long Parts, long Solids, long Loose);

    // How a shape's table was counted: Held where it was; NoTable where the data holds no table Kerf could read (so Kerf, which
    // then makes no shape, says why); Why where it can't be followed as Kerf follows it, which Kerf would refuse too (but
    // Swarf never hands Kerf what it couldn't count). Names: every sub-shape the table's lists name, in every entry, whether
    // the root uses it or not, as Kerf builds each one as it reads the table (about 200 bytes apiece), and bounds them only by
    // the data's bytes (review 8, M1).
    private readonly record struct FreeCadCounted(FreeCadHeld? Held, bool NoTable, string? Why, long Names = 0);

    // Counts a BREP's table of shapes as Kerf reads it, text or binary (Kerf tells them apart by the first line, as here). The
    // table follows the placements and the geometry, which Kerf counts and bounds itself; it is found by its word, "TShapes",
    // which a table Kerf reads starts with and which OCCT writes once: data holding it twice isn't counted. From there it is
    // read exactly as Kerf's reader reads it (OCCT's BRepTools_ShapeSet and BinTools_ShapeSet, ported): text character by
    // character, as a stream of words whatever its lines, so a name is counted whatever its orientation's character and
    // wherever its line breaks (review 8, M1: a count by lines, and by the orientations OCCT writes, missed names Kerf reads);
    // binary entry by entry, its geometry's fields skipped by their layout (review 8, S1: a bound by the bytes refused real
    // shapes at a third of the parts' bound). So the shapes counted are the ones Kerf would build: each shape's type, its
    // geometry's fields, its flags and its list of sub-shapes, each "orientation, number from the end, placement", ending
    // "*". It is Swarf's counter of reviews 4 to 7, checked there against Kerf on thousands of forms and fuzzed tables, its
    // reading of the placements, which Kerf now counts itself (Kerf 0.10.0-offline.22), taken out.
    private static FreeCadCounted FreeCadCount(byte[] data, System.Threading.CancellationToken token)
    {
        var start = 0;
        while (start < data.Length && data[start] is (byte)'\r' or (byte)'\n')
        {
            start++;
        }

        var binary = new System.ReadOnlySpan<byte>(data, start, data.Length - start).StartsWith("Open CASCADE Topology V"u8);
        var table = System.MemoryExtensions.IndexOf(new System.ReadOnlySpan<byte>(data), "TShapes"u8);
        if (table >= 0 && System.MemoryExtensions.IndexOf(new System.ReadOnlySpan<byte>(data, table + 1, data.Length - table - 1), "TShapes"u8) >= 0)
        {
            return new FreeCadCounted(null, false, "It holds two tables of shapes, which OCCT never writes.");
        }

        // With no table of shapes Kerf makes no shape, and says why.
        if (table < 0)
        {
            return new FreeCadCounted(null, true, null);
        }

        var reader = new FreeCadBrep(data, token);
        try
        {
            return (binary ? reader.Binary(table) : reader.Text(table)) with { Names = reader.Names };
        }
        catch (FreeCadBrep.Stop)
        {
            return new FreeCadCounted(null, false, "Its table of shapes can't be followed as OCCT writes one.", reader.Names);
        }
    }

    // OCCT's BREP table of shapes read as Kerf reads it, to count its shapes and nothing more (FreeCadCount).
    private sealed class FreeCadBrep(byte[] data, System.Threading.CancellationToken token)
    {
        // Where Kerf's reader would throw, or its stream fail and then throw: the table can't be followed.
        public sealed class Stop : System.Exception;

        // How many sub-shapes the table's lists have named so far, in every entry.
        public long Names { get; private set; }

        private const long Most = 1L << 60;
        private const int Compound = 0, CompSolid = 1, Solid = 2, Shell = 3, Face = 4, Wire = 5, Edge = 6, Vertex = 7;
        private int _at;
        private bool _fail, _eof;
        private int _format;
        private long[] _parts = [];
        private long[] _solids = [];
        private long[] _loose = [];
        private int _shapes;
        private int _steps;

        // Each loop of the reading takes a step: Cancel is heard every few thousand.
        private void Step()
        {
            if (++_steps % 4096 == 0)
            {
                token.ThrowIfCancellationRequested();
            }
        }

        private static bool Space(int c) => c is ' ' or '\t' or '\n' or '\v' or '\f' or '\r';

        private static long Sum(long a, long b) => System.Math.Min(a + b, Most);

        // What the shape being read holds, summed as its list is read (a list may name millions, so none is kept).
        private long _p, _s, _l;

        // The shape being read starts its list.
        private void Begin() => _p = _s = _l = 0;

        // A shape of the table read (its number from the start, 1 on), from its type and what its list held.
        private void Add(int type)
        {
            _shapes++;
            _parts[_shapes] = Sum(1, _p);
            _solids[_shapes] = type == Solid ? 1 : _s;
            _loose[_shapes] = type == Solid ? 0 : Sum(type is Face or Edge or Vertex ? 1 : 0, _l);
        }

        // A sub-shape of the shape being read, named; a list may be long, so Cancel is heard along it.
        private void Held(int sub)
        {
            _p = Sum(_p, _parts[sub]);
            _s = Sum(_s, _solids[sub]);
            _l = Sum(_l, _loose[sub]);
            Names++;
            Step();
        }

        private FreeCadCounted Counted(int root) =>
            new(root == 0 ? new FreeCadHeld(0, 0, 0) : new FreeCadHeld(_parts[root], _solids[root], _loose[root]), false, null);

        private void Begin(int count)
        {
            _parts = new long[count + 1];
            _solids = new long[count + 1];
            _loose = new long[count + 1];
        }

        // ----- Text: OCCT's C++ stream reading, as Kerf's StreamUtilities emulates it, and BRepTools_ShapeSet's order.

        private static readonly string[] TextVersions = ["CASCADE Topology V1, (c) Matra-Datavision", "CASCADE Topology V2, (c) Matra-Datavision", "CASCADE Topology V3, (c) Open Cascade"];

        // A formatted read's start: fails on a stream that isn't good, then skips white space.
        private bool Sentry()
        {
            if (_fail || _eof)
            {
                _fail = true;
                return false;
            }

            while (_at < data.Length && Space(data[_at]))
            {
                _at++;
            }

            if (_at >= data.Length)
            {
                _eof = _fail = true;
                return false;
            }

            return true;
        }

        // A word of at most `most` characters: its first character's place and its length, or -1 where there is none.
        private int Word(int most, out int first)
        {
            first = _at;
            if (!Sentry())
            {
                return -1;
            }

            first = _at;
            while (_at - first < most)
            {
                if (_at >= data.Length)
                {
                    _eof = true;
                    break;
                }

                if (Space(data[_at]))
                {
                    break;
                }

                _at++;
            }

            return _at - first;
        }

        // A word into OCCT's buffer of 255: one that doesn't fit is refused by Kerf; none fails the stream.
        private int Buffer(out int first)
        {
            var length = Word(255, out first);
            if (length >= 255)
            {
                throw new Stop();
            }

            if (_fail)
            {
                throw new Stop();
            }

            return length;
        }

        // `IS >> int`: an optional sign and digits; none, or too many for an int, fails the stream.
        private int Int()
        {
            if (!Sentry())
            {
                throw new Stop();
            }

            var negative = false;
            if (data[_at] is (byte)'+' or (byte)'-')
            {
                negative = data[_at] == '-';
                _at++;
            }

            long value = 0;
            var digits = false;
            while (_at < data.Length && data[_at] is >= (byte)'0' and <= (byte)'9')
            {
                digits = true;
                value = System.Math.Min((value * 10) + (data[_at] - '0'), (long)int.MaxValue + 2);
                _at++;
            }

            if (_at >= data.Length)
            {
                _eof = true;
            }

            value = negative ? -value : value;
            if (!digits || value > int.MaxValue || value < int.MinValue)
            {
                throw new Stop();
            }

            return (int)value;
        }

        // GeomTools::GetReal: nothing at the end of the text, else a word of at most 30 characters (its value doesn't matter
        // here: one Kerf refuses ends its reading, which only makes this count one more than Kerf would build).
        private void Real()
        {
            if (!_eof)
            {
                Word(30, out _);
            }
        }

        // `IS.getline(buffer, count, '\n')`: the line's first character, or -1 where it is empty.
        private int Line(int count)
        {
            int stored = 0, taken = 0, firstChar = -1;
            if (!_fail && !_eof)
            {
                while (true)
                {
                    if (_at >= data.Length)
                    {
                        _eof = true;
                        break;
                    }

                    if (data[_at] == '\n')
                    {
                        _at++;
                        taken++;
                        break;
                    }

                    if (stored >= count - 1)
                    {
                        _fail = true;
                        break;
                    }

                    if (stored == 0)
                    {
                        firstChar = data[_at];
                    }

                    _at++;
                    stored++;
                    taken++;
                }
            }

            if (taken == 0)
            {
                _fail = true;
            }

            return firstChar;
        }

        // The C string from a buffer's second character, by atoi.
        private int Atoi(int first, int length)
        {
            var i = first + 1;
            var end = first + length;
            var negative = false;
            if (i < end && data[i] is (byte)'+' or (byte)'-')
            {
                negative = data[i] == '-';
                i++;
            }

            long value = 0;
            for (; i < end && data[i] is >= (byte)'0' and <= (byte)'9'; i++)
            {
                value = System.Math.Min((value * 10) + (data[i] - '0'), (long)int.MaxValue + 1);
            }

            return (int)System.Math.Clamp(negative ? -value : value, int.MinValue, int.MaxValue);
        }

        // A reference to a shape read: its number from the start, or 0 for "*", the end of a list. The root's placement
        // number may be missing: Kerf then places it at none and builds it all the same, where in a list it stops.
        private int TextReference(int count, bool root = false)
        {
            var length = Buffer(out var first);
            if (data[first] == '*')
            {
                return 0;
            }

            var index = (long)count - Atoi(first, length) + 1;
            if (index < 1 || index > _shapes)
            {
                throw new Stop();
            }

            if (!root)
            {
                Int(); // its placement's number
            }

            return (int)index;
        }


        public FreeCadCounted Text(int table)
        {
            // The version, from the lines before the table, as Kerf finds it: the first line that is one (after a Draw header).
            _format = 0;
            while (_format == 0)
            {
                Step();
                var from = _at;
                Line(100);
                if (_fail || from >= table)
                {
                    return new FreeCadCounted(null, true, null);
                }

                var length = _at - from;
                if (length > 0 && data[_at - 1] == '\n')
                {
                    length--;
                }

                var nul = System.Array.IndexOf(data, (byte)0, from, length);
                length = nul >= 0 ? nul - from : length;
                while (length > 1 && data[from + length - 1] is (byte)'\r' or (byte)'\n')
                {
                    length--;
                }

                _format = System.Array.IndexOf(TextVersions, System.Text.Encoding.Latin1.GetString(data, from, length)) + 1;
            }

            // The placements, which follow the version, are Kerf's to count and bound (its ReadLimits.MaxPlacementItems).
            if (table >= data.Length)
            {
                return new FreeCadCounted(null, true, null);
            }

            // The table's word as Kerf compares it, a C string: up to a NUL, if the word holds one.
            _at = table;
            _fail = _eof = false;
            var wordLength = Word(255, out _);
            if (wordLength >= 255)
            {
                throw new Stop();
            }

            if (wordLength != 7 && data[table + 7] != 0)
            {
                return new FreeCadCounted(null, true, null);
            }

            var count = Int();
            if (count < 0 || count > data.Length / 8)
            {
                throw new Stop();
            }

            Begin(count);
            for (var i = 1; i <= count; i++)
            {
                Step();
                var length = Buffer(out var first);
                var c0 = data[first];
                var c1 = length > 1 ? data[first + 1] : 0;
                var type = c0 switch
                {
                    (byte)'V' => Vertex,
                    (byte)'E' => Edge,
                    (byte)'W' => Wire,
                    (byte)'F' => Face,
                    (byte)'S' => c1 == 'h' ? Shell : Solid,
                    _ => c0 == 'C' && c1 == 'S' ? CompSolid : Compound,
                };
                TextGeometry(type);
                Buffer(out _); // the flags
                Begin();
                for (int sub; (sub = TextReference(count)) != 0;)
                {
                    Held(sub);
                }

                Add(type);
            }

            var root = count < 1 ? 0 : TextReference(count, root: true);
            return Counted(root);
        }


        private void TextGeometry(int type)
        {
            switch (type)
            {
                case Vertex:
                    Real();
                    Real();
                    Real();
                    Real();
                    for (var kind = 1; kind > 0;)
                    {
                        Step();
                        Real();
                        kind = Int();
                        switch (kind)
                        {
                            case 1:
                                Int();
                                break;
                            case 2:
                                Int();
                                Int();
                                break;
                            case 3:
                                Real();
                                Int();
                                break;
                        }

                        if (kind > 0)
                        {
                            Int();
                        }
                    }

                    break;
                case Edge:
                    Real();
                    Int();
                    Int();
                    Int();
                    for (var kind = 1; kind > 0;)
                    {
                        Step();
                        kind = Int();
                        switch (kind)
                        {
                            case 1:
                                Int();
                                Int();
                                Real();
                                Real();
                                break;
                            case 2:
                            case 3:
                                Int();
                                if (kind == 3)
                                {
                                    Int();
                                    Buffer(out _); // the regularity
                                }

                                Int();
                                Int();
                                Real();
                                Real();
                                if (_format == 2)
                                {
                                    Real();
                                    Real();
                                    Real();
                                    Real();
                                }

                                break;
                            case 4:
                                Buffer(out _);
                                Int();
                                Int();
                                Int();
                                Int();
                                break;
                            case 5:
                                Int();
                                Int();
                                break;
                            case 6:
                            case 7:
                                Int();
                                if (kind == 7)
                                {
                                    Int();
                                }

                                Int();
                                Int();
                                break;
                        }
                    }

                    break;
                case Face:
                    var restriction = Int();
                    if (restriction is 0 or 1)
                    {
                        Real();
                        Int();
                        Int();
                    }
                    else if (restriction == 2)
                    {
                        Int();
                        break;
                    }

                    Line(256);
                    Line(256);
                    if (_fail)
                    {
                        throw new Stop();
                    }

                    break;
            }
        }

        // ----- Binary: BinTools_ShapeSet's order, over the bytes as Kerf's BinTools reads them.


        private static readonly string[] BinaryVersions = ["Open CASCADE Topology V1 (c)", "Open CASCADE Topology V2 (c)", "Open CASCADE Topology V3 (c)", "Open CASCADE Topology V4, (c) Open Cascade"];

        private int Get() => _at < data.Length ? data[_at++] : throw new Stop();

        private void Skip(int bytes)
        {
            if (data.Length - _at < bytes)
            {
                throw new Stop();
            }

            _at += bytes;
        }

        private int Integer()
        {
            Skip(4);
            return System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(new System.ReadOnlySpan<byte>(data, _at - 4, 4));
        }

        // A reference to a shape: its number from the start, or 0 for "*"; and its placement's number.
        private int BinaryReference(int count, out int place)
        {
            place = 0;
            int c;
            do
            {
                c = Get();
            }
            while (Space(c));

            if (c == '*')
            {
                return 0;
            }

            if (c > 3)
            {
                throw new Stop();
            }

            var index = (long)count - Integer() + 1;
            if (index < 1 || index > _shapes)
            {
                throw new Stop();
            }

            place = Integer();
            return (int)index;
        }


        public FreeCadCounted Binary(int table)
        {
            // The version line, as BinTools finds it.
            _format = 0;
            while (_format == 0)
            {
                Step();
                var from = _at;
                var length = 0;
                var failed = false;
                while (true)
                {
                    if (_at >= data.Length)
                    {
                        failed = length == 0;
                        break;
                    }

                    if (data[_at] == '\n')
                    {
                        _at++;
                        break;
                    }

                    if (length == 99)
                    {
                        failed = true;
                        break;
                    }

                    _at++;
                    length++;
                }

                if (failed || from >= table)
                {
                    return new FreeCadCounted(null, true, null);
                }

                var nul = System.Array.IndexOf(data, (byte)0, from, length);
                length = nul >= 0 ? nul - from : length;
                while (length > 1 && data[from + length - 1] is (byte)'\r' or (byte)'\n')
                {
                    length--;
                }

                _format = System.Array.IndexOf(BinaryVersions, System.Text.Encoding.Latin1.GetString(data, from, length)) + 1;
                if (_at >= data.Length && _format == 0)
                {
                    return new FreeCadCounted(null, true, null);
                }
            }

            // The placements, which follow the version, are Kerf's to count and bound (its ReadLimits.MaxPlacementItems).
            if (table >= data.Length)
            {
                return new FreeCadCounted(null, true, null);
            }

            // "TShapes", the white space after it, the count as text, then the line's end.
            _at = table + 7;
            if (_at >= data.Length || !Space(data[_at]))
            {
                return new FreeCadCounted(null, true, null);
            }

            _at++;
            while (_at < data.Length && Space(data[_at]))
            {
                _at++;
            }

            var negative = _at < data.Length && data[_at] == '-';
            if (_at < data.Length && data[_at] is (byte)'+' or (byte)'-')
            {
                _at++;
            }

            long count = 0;
            var digits = false;
            while (_at < data.Length && data[_at] is >= (byte)'0' and <= (byte)'9')
            {
                digits = true;
                count = (count * 10) + (data[_at] - '0');
                if (count > (long)int.MaxValue + 1)
                {
                    throw new Stop();
                }

                _at++;
            }

            count = negative ? -count : count;
            if (!digits || count < 0 || count > int.MaxValue)
            {
                throw new Stop();
            }

            Get(); // the line's end
            if (count > (data.Length - _at) / 9)
            {
                throw new Stop();
            }

            Begin((int)count);
            for (var i = 1; i <= count; i++)
            {
                Step();
                var type = Get();
                if (type > Vertex)
                {
                    throw new Stop();
                }

                BinaryGeometry(type);
                Skip(7); // the flags
                Begin();
                for (int sub; (sub = BinaryReference((int)count, out _)) != 0;)
                {
                    Held(sub);
                }

                Add(type);
            }

            // The root; its placement's number is Kerf's to judge.
            var root = BinaryReference((int)count, out _);
            return Counted(root);
        }


        private void BinaryGeometry(int type)
        {
            switch (type)
            {
                case Vertex:
                    Skip(32);
                    for (var kind = 1; kind > 0;)
                    {
                        Step();
                        if (_format == 3)
                        {
                            kind = Get();
                            if (kind is > 0 and <= 3)
                            {
                                Skip(8);
                            }
                        }
                        else
                        {
                            // The parameter first, as older files store it, stepping back where the byte after it isn't a kind.
                            var from = _at;
                            Skip(8);
                            kind = Get();
                            if (kind is not (1 or 2 or 3))
                            {
                                _at = from;
                                kind = Get();
                                if (kind is > 0 and <= 3)
                                {
                                    Skip(8);
                                }
                            }
                        }

                        switch (kind)
                        {
                            case 0:
                                break;
                            case 1:
                                Skip(4);
                                break;
                            case 2:
                                Skip(8);
                                break;
                            case 3:
                                Skip(12);
                                break;
                            default:
                                throw new Stop();
                        }

                        if (kind > 0)
                        {
                            Skip(4);
                        }
                    }

                    break;
                case Edge:
                    Skip(11);
                    for (var kind = 1; kind > 0;)
                    {
                        Step();
                        kind = Get();
                        switch (kind)
                        {
                            case 0:
                                break;
                            case 1:
                                Skip(24);
                                break;
                            case 2:
                            case 3:
                                Skip(kind == 3 ? 9 : 4);
                                Skip(24);
                                if (_format is 2 or 3)
                                {
                                    Skip(32);
                                }

                                break;
                            case 4:
                                Skip(17);
                                break;
                            case 5:
                                Skip(8);
                                break;
                            case 6:
                            case 7:
                                Skip(kind == 7 ? 16 : 12);
                                break;
                            default:
                                throw new Stop();
                        }
                    }

                    break;
                case Face:
                    Skip(17);
                    if (Get() == 2)
                    {
                        Skip(4);
                    }

                    break;
            }
        }
    }

    // Kerf's code for data past one of its read limits, and for data it can't read as BREP.
    private const string FreeCadLimitExceeded = "exchange.limit-exceeded";
    private const string FreeCadMalformed = "exchange.malformed";

    // The first measure of a shape's placements (FreeCadReadShape): what a FreeCAD shape's placements cost Kerf, a placement
    // or two of one to three items each counted as made and as numbered, is a few items.
    private const long FreeCadFirstPlacements = 10;

    // One stored shape read by Kerf (Kerf.Exchange.Brep.Read) within Kerf's own limits (from Kerf 0.10.0-offline.22, Swarf's
    // request 70): its bytes, the steps of its walks (FreeCadLimits.MaxWalkSteps), and the items its table of placements
    // makes, each counted by Kerf before the work and refused past it; Kerf hears Cancel throughout. A scaled root, which Kerf
    // makes part of the geometry without a word, is refused instead: no copy is allowed for it (MaxExpandedShapes 0), so Kerf
    // refuses it as past that limit, told from any other by the limit 0 (FreeCadScaledRoot).
    //
    // The document's placements (review 6, M1): Kerf bounds a shape's, but a document holds many shapes, and what a shape's
    // placements make stays with its bodies, so every shape is read within what is left of the document's
    // (FreeCadLimits.MaxPlacementItems). Kerf counts the items but doesn't say how many it counted, so the count is
    // measured with Kerf's own limit: the shape is read first within FreeCadFirstPlacements, and, each time Kerf refuses it
    // for that limit alone, within twice as many, up to what is left. The limit it was read within is what it is charged:
    // at most twice what Kerf counted, or the first measure. Each refused reading stops as its count passes the limit,
    // before anything is built (the placements are the data's first section), so the readings before the last cost less
    // than it together. Returns the read and the charge.
    private static (global::Kerf.Result<global::Kerf.Topology.Shape> Read, long Charged) FreeCadReadShape(byte[] brep, FreeCadLimits limits, long left, System.Threading.CancellationToken token)
    {
        for (var measure = FreeCadFirstPlacements; ; measure *= 2)
        {
            var within = System.Math.Max(1, System.Math.Min(measure, left));
            using var stream = new System.IO.MemoryStream(brep, writable: false);
            var read = global::Kerf.Exchange.Brep.Read(stream, new global::Kerf.Exchange.ReadLimits
            {
                MaxBytes = limits.MaxShapeBytes,
                MaxPlacementItems = within,
                MaxWalkSteps = limits.MaxWalkSteps,
                MaxExpandedShapes = 0,
            }, token);
            // <not-exported>
            // Through the seam, so a test can plant a failure of Kerf's reader that no file is known to make (KerfSeam.Faults).
            read = KerfSeam.Planted("brep-read", read);
            // </not-exported>
            if (within < left && FreeCadPastPlacements(read, within))
            {
                // A measure Kerf refused: a probe, thrown away, so nothing it warned of is kept.
                continue;
            }

            // What Kerf warns of as it reads a shape is kept as every Kerf warning is: the node's, and the program's to say.
            Warned.Keep(read.Diagnostics);
            return (read, within);
        }
    }

    // Whether Kerf refused the read past the placements' limit it was given: its code, and its limit, which no other of
    // the read's limits is (the steps' is MaxWalkSteps, the scaled root's 0, Kerf's own guards 64 and 100,000,000, the
    // bytes' MaxShapeBytes; the measures are 10 doubled, or what is left, and never 0 here).
    private static bool FreeCadPastPlacements(global::Kerf.Result<global::Kerf.Topology.Shape> read, long within) =>
        read.Error is { } e && e.Code.Value == FreeCadLimitExceeded && within > 0 && e.TryGetValue("limit", out var limit) && limit == within;

    // Whether Kerf refused the read as its root is scaled: past the copy's limit of 0, which only a scaled root meets
    // (FreeCadReadShape).
    private static bool FreeCadScaledRoot(global::Kerf.Diagnostic e) =>
        e.Code.Value == FreeCadLimitExceeded && e.TryGetValue("limit", out var limit) && limit == 0;

    // Whether Kerf refused a placement as one it can't hold rigidly: one that isn't rigid (a shear, a scale that differs
    // along its axes, given with how far it departs from a turn), or one below the root with a scale (given with the
    // scale). Each is malformed data to Kerf, told apart by the value it carries, never its words.
    private static bool FreeCadNotRigid(global::Kerf.Diagnostic e) =>
        e.Code.Value == FreeCadMalformed && (e.TryGetValue("departure", out _) || e.TryGetValue("scale", out _));

    // Shapes alike where they are one stored shape (Kerf's TShape) at one transformation, whatever chain of placements made it
    // and whichever way it faces: the solids a shape holds, each kept at one placement holding its transformation.
    private sealed class FreeCadSamePlace : System.Collections.Generic.IEqualityComparer<global::Kerf.Topology.Shape>
    {
        public static readonly FreeCadSamePlace Instance = new();

        public bool Equals(global::Kerf.Topology.Shape x, global::Kerf.Topology.Shape y) =>
            x.IsPartner(y) && x.Placement.Transformation == y.Placement.Transformation;

        public int GetHashCode(global::Kerf.Topology.Shape s) =>
            System.HashCode.Combine(s.Located(new global::Kerf.Topology.Placement()).GetHashCode(), s.Placement.Transformation.GetHashCode());
    }

    // What Kerf said of a shape it refused, as a detail: its code and the figures it gave, never its words (D17).
    private static string FreeCadKerfSaid(global::Kerf.Diagnostic e) =>
        e.Values.IsDefaultOrEmpty
            ? $"Kerf: {e.Code.Value}"
            : $"Kerf: {e.Code.Value} ({string.Join(", ", System.Linq.Enumerable.Select(e.Values, v => v.Name + " " + v.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)))})";

    private static readonly string[] FreeCadPlacingExtensions = ["App::GeoFeatureGroupExtension", "App::GeoFeatureGroupExtensionPython", "App::OriginGroupExtension", "App::OriginGroupExtensionPython"];
    private static readonly string[] FreeCadGroupExtensions = ["App::GroupExtension", "App::GroupExtensionPython"];
    private static readonly string[] FreeCadPlacingTypes = ["App::Part", "Assembly::AssemblyObject"];
    private static readonly string[] FreeCadPlainTypes = ["App::DocumentObjectGroup", "App::DocumentObjectGroupPython"];
    private static readonly string[] FreeCadStructure = ["App::Origin", "App::Line", "App::Plane", "App::Point"];

    // Kinds whose shape is never a solid (sketches, datums): hidden, they are left out with the intermediate shapes, not each
    // warned of; shown, each is said as not a solid.
    private static bool FreeCadNeverSolid(string type) =>
        type.StartsWith("Sketcher::", System.StringComparison.Ordinal) || type.StartsWith("Part::Part2DObject", System.StringComparison.Ordinal) ||
        type.StartsWith("PartDesign::Plane", System.StringComparison.Ordinal) || type.StartsWith("PartDesign::Line", System.StringComparison.Ordinal) ||
        type.StartsWith("PartDesign::Point", System.StringComparison.Ordinal) || type.StartsWith("PartDesign::CoordinateSystem", System.StringComparison.Ordinal) ||
        type.StartsWith("Part::Datum", System.StringComparison.Ordinal);

    private static bool FreeCadIsLink(string type) => type.StartsWith("App::Link", System.StringComparison.Ordinal);

    // How an object holds what it lists: decided by the extensions Document.xml writes for it (every one, C++ and Python
    // alike), and by its type where none is written (a hand-made or older file).
    private static FreeCadHolding FreeCadHolds(FreeCadObject o)
    {
        bool Has(string[] names) => o.Extensions.Any(e => System.Array.IndexOf(names, e) >= 0);
        if (o.Type.StartsWith("PartDesign::Body", System.StringComparison.Ordinal))
        {
            return FreeCadHolding.Body;
        }

        if (o.Type.StartsWith("App::Origin", System.StringComparison.Ordinal))
        {
            return FreeCadHolding.Origin;
        }

        if (o.Type.StartsWith("App::LinkGroup", System.StringComparison.Ordinal))
        {
            return FreeCadHolding.LinkGroup;
        }

        if (Has(FreeCadPlacingExtensions) || System.Array.IndexOf(FreeCadPlacingTypes, o.Type) >= 0)
        {
            return FreeCadHolding.Placing;
        }

        if (Has(FreeCadGroupExtensions) || System.Array.IndexOf(FreeCadPlainTypes, o.Type) >= 0)
        {
            return FreeCadHolding.Plain;
        }

        return o.Group.Count > 0 ? FreeCadHolding.Unknown : FreeCadHolding.None;
    }

    // A label, a type or a file's name as a message says it: cut, never splitting a character in two.
    private static string FreeCadCut(string text, int most)
    {
        if (text.Length <= most)
        {
            return text;
        }

        var at = most > 0 && char.IsHighSurrogate(text[most - 1]) ? most - 1 : most;
        return text[..at] + "…";
    }

    // What an expression names: each object by its name or its label (<<label>>), each word kept as a name is (key), and kept
    // once for its object however often it is written (review 4, N1: 25 million copies of "a" are one word). A property's name
    // after a dot, a unit after a number and a word in a string are names too, often: an object of that name found by one is
    // a dependency too many, which can only add a warning, never lose one. Cancel is heard every 64K characters.
    private static void FreeCadExpressionNames(string expression, FreeCadObject o, System.Func<string, string> key, int most, System.Threading.CancellationToken token)
    {
        var once = o.NamedOnce ??= new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        var known = once.GetAlternateLookup<System.ReadOnlySpan<char>>();
        void Name(System.ReadOnlySpan<char> word)
        {
            // A word kept whole is its own key, so one seen before is found without being made a string again.
            if (word.Length <= most && known.Contains(word))
            {
                return;
            }

            var named = key(word.ToString());
            if (once.Add(named))
            {
                o.Named.Add(named);
            }
        }

        var heard = 0;
        for (var i = 0; i < expression.Length;)
        {
            if (i >= heard)
            {
                token.ThrowIfCancellationRequested();
                heard = i + 65_536;
            }

            var c = expression[i];
            if (c == '<' && i + 1 < expression.Length && expression[i + 1] == '<')
            {
                var end = expression.IndexOf(">>", i + 2, System.StringComparison.Ordinal);
                if (end < 0)
                {
                    return;
                }

                Name(expression.AsSpan(i + 2, end - i - 2));
                i = end + 2;
            }
            else if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < expression.Length && (char.IsLetterOrDigit(expression[i]) || expression[i] == '_'))
                {
                    i++;
                }

                Name(expression.AsSpan(start, i - start));
            }
            else if (char.IsDigit(c))
            {
                while (i < expression.Length && (char.IsLetterOrDigit(expression[i]) || expression[i] == '.'))
                {
                    i++;
                }
            }
            else
            {
                i++;
            }
        }
    }

    private static FreeCadRead FreeCadReadAll(byte[] bytes, string fileName, FreeCadLimits limits, string[] where, System.Threading.CancellationToken token)
    {
        switch (ZipEntryCount(bytes))
        {
            case null:
                throw new Refused("swarf.import-freecad-unreadable", $"{fileName} isn't a FreeCAD document Swarf can read: it isn't a zip archive, as every .FCStd is.",
                    "Check it is a FreeCAD document, saved again from FreeCAD.");
            case var n when n > limits.MaxEntries:
                throw new Refused("swarf.import-too-large", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{fileName} holds {n:N0} files in its archive, more than the {limits.MaxEntries:N0} Swarf reads in a FreeCAD document."));
        }

        using var zip = new System.IO.Compression.ZipArchive(new System.IO.MemoryStream(bytes, writable: false), System.IO.Compression.ZipArchiveMode.Read);
        if (zip.Entries.Count > limits.MaxEntries)
        {
            throw new Refused("swarf.import-too-large", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{fileName} holds {zip.Entries.Count:N0} files in its archive, more than the {limits.MaxEntries:N0} Swarf reads in a FreeCAD document."));
        }

        // Every name judged before any entry is read: one that could leave the archive refuses the file, and two of one name
        // can't be told apart, so neither is taken.
        var entries = new System.Collections.Generic.Dictionary<string, System.IO.Compression.ZipArchiveEntry>(System.StringComparer.Ordinal);
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (!ZipNameStaysInside(entry.FullName.TrimEnd('/')))
            {
                throw new Refused("swarf.import-freecad-unsafe-path", $"{fileName} holds a file named so that it would lie outside the archive, which FreeCAD never writes, so it isn't read.",
                    "Open it in FreeCAD and save it again.");
            }

            if (!entry.FullName.EndsWith('/') && !entries.TryAdd(entry.FullName, entry))
            {
                throw new Refused("swarf.import-freecad-unreadable", $"{fileName} holds two files of the same name, so which is meant can't be told.");
            }
        }

        long total = 0;
        byte[] Bytes(System.IO.Compression.ZipArchiveEntry entry, long bound)
        {
            // Counted as it decompresses: the size the zip claims is never trusted, so a zip bomb stops at the bound.
            using var opened = entry.Open();
            using var kept = new System.IO.MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = opened.Read(buffer, 0, buffer.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                total += n;
                if (kept.Length + n > bound || total > limits.MaxTotalBytes)
                {
                    var over = kept.Length + n > bound ? bound : limits.MaxTotalBytes;
                    throw new Refused("swarf.import-too-large",
                        $"{fileName} decompresses to more than {over / (1024 * 1024)} MB{(over == bound ? $" in {Cut(entry.FullName)}" : "")}, more than Swarf reads in a FreeCAD document.",
                        "It may be a file made to fill memory (a zip bomb); if it is a real document, open it in FreeCAD and save it again.");
                }

                kept.Write(buffer, 0, n);
            }

            return kept.ToArray();
        }

        System.Xml.Linq.XDocument Xml(System.IO.Compression.ZipArchiveEntry entry)
        {
            var data = Bytes(entry, limits.MaxXmlBytes);
            var settings = new System.Xml.XmlReaderSettings
            {
                DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 0,
                MaxCharactersInDocument = limits.MaxXmlBytes,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            };
            try
            {
                // Its depth judged in a first pass that builds nothing, then read whole; both stop when asked (review 3: 64 MB
                // of XML takes a second or two to read, and a cancel waited for it).
                using (var reader = System.Xml.XmlReader.Create(new System.IO.MemoryStream(data, writable: false), settings))
                {
                    for (var n = 0; reader.Read(); n++)
                    {
                        if (reader.Depth > limits.MaxDepth)
                        {
                            throw new Refused("swarf.import-too-large", $"{fileName}'s {Cut(entry.FullName)} nests deeper than {limits.MaxDepth}, far deeper than FreeCAD writes, so it isn't read.");
                        }

                        if (n % 4096 == 0)
                        {
                            token.ThrowIfCancellationRequested();
                        }
                    }
                }

                // Read whole by the loader that stops when asked; from bytes in memory, so it never waits and completes as it
                // is called.
                settings.Async = true;
                using var again = System.Xml.XmlReader.Create(new System.IO.MemoryStream(data, writable: false), settings);
                return System.Xml.Linq.XDocument.LoadAsync(again, System.Xml.Linq.LoadOptions.None, token).GetAwaiter().GetResult();
            }
            catch (System.Xml.XmlException)
            {
                throw new Refused("swarf.import-freecad-unreadable", $"{fileName} isn't a FreeCAD document Swarf can read: its {Cut(entry.FullName)} isn't well-formed XML, or uses a DTD, which FreeCAD never writes.",
                    "Open it in FreeCAD and save it again.");
            }
        }

        if (!entries.TryGetValue("Document.xml", out var documentEntry))
        {
            throw new Refused("swarf.import-freecad-unreadable", $"{fileName} isn't a FreeCAD document Swarf can read: it holds no Document.xml, as every .FCStd does.",
                "Check it is a FreeCAD document, saved again from FreeCAD.");
        }

        where[0] = "its Document.xml";
        var document = Xml(documentEntry);
        var root = document.Root;
        if (root is null || root.Name.LocalName != "Document")
        {
            throw new Refused("swarf.import-freecad-unreadable", $"{fileName} isn't a FreeCAD document Swarf can read: its Document.xml isn't a FreeCAD document's.");
        }

        string Cut(string text) => FreeCadCut(text, limits.MaxSaid);

        // A name, a label or an expression's word, as the reading keeps it: whole up to MaxSaid characters, else its first
        // characters (Cut) and a number, given in the order the long texts are first read, from a dictionary of the whole texts
        // (review 4, S1): so two long texts that differ anywhere are two keys, exactly, and the same text is always the same
        // key. No text from the file is longer than a few hundred characters past the point it is read, a long name still finds
        // its object, and what is said of it (Cut) is its first characters. A short name can't be taken for a long one's key:
        // the key is longer than any name kept whole. The number depends only on the file, and is never said.
        var interned = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);
        string Key(string text)
        {
            if (text.Length <= limits.MaxSaid)
            {
                return text;
            }

            if (!interned.TryGetValue(text, out var key))
            {
                interned[text] = key = Cut(text) + "#" + (interned.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return key;
        }

        // A second definition of one name, which FreeCAD never writes: two objects merged into one would lose one silently.
        void Once(System.Collections.Generic.HashSet<string> defined, string key, string name, string where)
        {
            if (!defined.Add(key))
            {
                throw new Refused("swarf.import-freecad-unreadable", $"{fileName} holds two objects named \"{Cut(name)}\" in its {where}, which FreeCAD never writes, so which is meant can't be told.",
                    "Open it in FreeCAD and save it again.");
            }
        }
        var notes = new System.Collections.Generic.List<FreeCadNote>();

        // A version is a whole number: digits alone, which a number too large for an int is too (so it is newer, not
        // unknown); anything else ("4.0", "-1", nothing at all) is a version Swarf can't place, said as that.
        static long? Whole(string? text) =>
            text is { Length: > 0 } && text.All(char.IsAsciiDigit)
                ? (text.TrimStart('0').Length > 18 ? long.MaxValue : long.Parse(text, System.Globalization.CultureInfo.InvariantCulture))
                : null;
        var program = ((string?)root.Attribute("ProgramVersion"))?.Trim() is { Length: > 0 } given ? Cut(given) : null;
        var savedBy = program is null ? "" : $" ({program})";
        var schemaText = ((string?)root.Attribute("SchemaVersion"))?.Trim();
        var schema = Whole(schemaText);
        if (schema is > KnownSchema)
        {
            throw new Refused("swarf.import-freecad-newer",
                $"{fileName} was saved by a newer FreeCAD{savedBy}, in a document format (schema {Cut(schemaText!)}) Swarf doesn't know, so it isn't read rather than read wrongly.",
                "Export the solids from FreeCAD as STEP and import that, or look for a newer Swarf.");
        }

        var unknownVersions = new System.Collections.Generic.List<string>();
        if (schema is null)
        {
            unknownVersions.Add(schemaText is null ? "gives no document schema" : $"gives its document schema as \"{Cut(schemaText)}\"");
        }
        else if (schema < KnownSchema)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-older",
                $"{fileName} was saved by an older FreeCAD{savedBy} than Swarf has been checked against (document schema {schema.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}).",
                "Check the solids against the document in FreeCAD; saving it again in a current FreeCAD makes it one Swarf knows."));
        }

        // FreeCAD before 0.19 wrote no file version: none is the oldest, never unknown.
        var fileVersionText = ((string?)root.Attribute("FileVersion"))?.Trim();
        var fileVersion = Whole(fileVersionText);
        if (fileVersion is > KnownFileVersion)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-newer",
                $"{fileName} was saved by a newer FreeCAD{savedBy} as file version {Cut(fileVersionText!)}; Swarf knows version {KnownFileVersion}, so what changed since may be read wrongly.",
                "Check the solids against the document in FreeCAD, or export them from FreeCAD as STEP and import that."));
        }
        else if (fileVersion is null && fileVersionText is not null)
        {
            unknownVersions.Add($"gives its file version as \"{Cut(fileVersionText)}\"");
        }

        if (unknownVersions.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-unknown-version",
                $"{fileName}{savedBy} {string.Join(" and ", unknownVersions)}, which isn't a version FreeCAD writes, so Swarf can't tell which FreeCAD saved it and may read it wrongly.",
                "Check the solids against the document in FreeCAD, or open it in FreeCAD and save it again."));
        }

        // The objects: their kinds and states from <Objects>, their properties from <ObjectData>.
        var objects = new System.Collections.Generic.Dictionary<string, FreeCadObject>(System.StringComparer.Ordinal);
        var order = new System.Collections.Generic.List<FreeCadObject>();
        FreeCadObject Object(string name)
        {
            if (!objects.TryGetValue(name, out var o))
            {
                if (objects.Count >= limits.MaxObjects)
                {
                    throw new Refused("swarf.import-too-large", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"{fileName} holds more than {limits.MaxObjects:N0} objects, more than Swarf reads in a FreeCAD document."));
                }

                objects[name] = o = new FreeCadObject { Name = name };
                order.Add(o);
            }

            return o;
        }

        static bool Flag(System.Xml.Linq.XElement e, string name) => (string?)e.Attribute(name) is "1" or "true" or "True";
        void Extended(FreeCadObject o, System.Xml.Linq.XElement e)
        {
            foreach (var extension in System.Xml.Linq.Extensions.Elements(e.Elements("Extensions"), "Extension"))
            {
                if ((string?)extension.Attribute("type") is { Length: > 0 } type)
                {
                    o.Extensions.Add(Cut(type));
                }
            }
        }

        var listed = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        foreach (var e in System.Xml.Linq.Extensions.Elements(root.Elements("Objects"), "Object"))
        {
            token.ThrowIfCancellationRequested();
            if ((string?)e.Attribute("name") is not { Length: > 0 } name)
            {
                continue;
            }

            Once(listed, Key(name), name, "Document.xml's list of objects");
            var o = Object(Key(name));
            o.Type = Cut((string?)e.Attribute("type") ?? "");
            o.Touched |= Flag(e, "Touched");
            o.Error ??= (string?)e.Attribute("Error") is { Length: > 0 } error ? FreeCadCut(error, 10 * limits.MaxSaid) : null;
            // FreeCAD writes an error only with Invalid; one written alone is a failure all the same.
            o.Invalid |= Flag(e, "Invalid") || o.Error is not null;
            Extended(o, e);
        }

        static bool? Bool(System.Xml.Linq.XElement property) => (string?)property.Element("Bool")?.Attribute("value") switch
        {
            "true" or "True" or "1" => true,
            "false" or "False" or "0" => false,
            _ => null,
        };

        // A placement as FreeCAD's PropertyPlacement reads it: its position, then its rotation by angle and axis (A, Ox, Oy,
        // Oz) where A is written, else by its quaternion (Q0 to Q3: x, y, z, w). FreeCAD writes both, alike; a file that
        // makes them differ is read as FreeCAD reads it. [NaN] where a figure isn't a finite number.
        static double[]? Placed(System.Xml.Linq.XElement property)
        {
            if (property.Element("PropertyPlacement") is not { } p)
            {
                return null;
            }

            double Figure(string key) =>
                double.TryParse((string?)p.Attribute(key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
                    ? v
                    : double.NaN;

            var (x, y, z) = (Figure("Px"), Figure("Py"), Figure("Pz"));
            double[] values;
            if (p.Attribute("A") is not null)
            {
                var (angle, ox, oy, oz) = (Figure("A"), Figure("Ox"), Figure("Oy"), Figure("Oz"));
                var length = System.Math.Sqrt((ox * ox) + (oy * oy) + (oz * oz));
                if (!(length > 1e-12))
                {
                    // An axis of no length turns nothing, so only an angle of none is a placement; NaN stays NaN.
                    values = System.Math.Abs(angle) <= 1e-12 ? [x, y, z, 0, 0, 0, 1] : [double.NaN];
                }
                else
                {
                    var s = System.Math.Sin(angle / 2) / length;
                    values = [x, y, z, ox * s, oy * s, oz * s, System.Math.Cos(angle / 2)];
                }
            }
            else
            {
                values = [x, y, z, Figure("Q0"), Figure("Q1"), Figure("Q2"), Figure("Q3")];
            }

            return values.All(double.IsFinite) ? values : [double.NaN];
        }

        var described = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        foreach (var e in System.Xml.Linq.Extensions.Elements(root.Elements("ObjectData"), "Object"))
        {
            token.ThrowIfCancellationRequested();
            if ((string?)e.Attribute("name") is not { Length: > 0 } name)
            {
                continue;
            }

            Once(described, Key(name), name, "Document.xml's properties of objects");
            var o = Object(Key(name));
            o.Touched |= Flag(e, "Touched");
            o.Invalid |= Flag(e, "Invalid");
            Extended(o, e);
            foreach (var property in System.Xml.Linq.Extensions.Elements(e.Elements("Properties"), "Property"))
            {
                token.ThrowIfCancellationRequested();
                var pname = (string?)property.Attribute("name") ?? "";
                var ptype = (string?)property.Attribute("type") ?? "";
                switch (pname)
                {
                    case "Label":
                        // The whole label is read here once: cut as it is said, kept by its key for a <<label>> to find, and
                        // its body's name made from the whole of it by ImportNames (which keeps at most 80 characters).
                        var label = (string?)property.Element("String")?.Attribute("value") ?? "";
                        o.Label = Cut(label);
                        o.LabelKey = label.Length == 0 ? null : Key(label);
                        var stemChanged = false;
                        o.Stem = label.Length == 0 ? "" : ImportNames.Body(label, out stemChanged);
                        o.StemChanged = stemChanged;
                        break;
                    case "Visibility":
                        o.Visible = Bool(property);
                        break;
                    case "Placement" when ptype == "App::PropertyPlacement":
                        o.Placement = Placed(property);
                        break;
                    case "Shape" when ptype == "Part::PropertyPartShape":
                        o.HasShape = true;
                        var part = property.Element("Part");
                        o.ShapeFile = (string?)part?.Attribute("file") is { Length: > 0 } file ? (file.Length <= FreeCadLongestEntry ? file : Cut(file)) : null;
                        // FreeCAD's forced-XML mode writes the shape inside Document.xml (brep="1" as text, binary="1"
                        // as base64), never a file.
                        o.ShapeInline = o.ShapeFile is null && part is not null &&
                                        (part.Attribute("brep") is not null || part.Attribute("binary") is not null || !string.IsNullOrWhiteSpace(part.Value));
                        break;
                    case "ExpressionEngine":
                        foreach (var expression in property.Descendants("Expression"))
                        {
                            token.ThrowIfCancellationRequested();
                            FreeCadExpressionNames((string?)expression.Attribute("expression") ?? "", o, Key, limits.MaxSaid, token);
                        }

                        break;
                    case "Proxy" when property.Element("Python") is { } python:
                        // Draft's Layer: a Python object of that class, by the module FreeCAD 0.19 on keeps it in (0.18's too).
                        // Where a class is written, it decides (review 4, S2).
                        if ((string?)python.Attribute("class") is { Length: > 0 } pythonClass)
                        {
                            o.LayerClass = o.LayerClass is true ||
                                           (pythonClass == "Layer" && (string?)python.Attribute("module") is "draftobjects.layer" or "DraftLayer" or "Draft");
                        }

                        break;
                }

                // A spreadsheet's cells: those that are formulas name what they depend on, as an expression does.
                if (ptype.StartsWith("Spreadsheet::PropertySheet", System.StringComparison.Ordinal))
                {
                    foreach (var cell in property.Descendants("Cell"))
                    {
                        token.ThrowIfCancellationRequested();
                        if ((string?)cell.Attribute("content") is { } content && content.StartsWith('='))
                        {
                            FreeCadExpressionNames(content, o, Key, limits.MaxSaid, token);
                        }
                    }
                }

                // What it refers to: a group's members (holding, not using), every other link (using), and any other file. A
                // link of FreeCAD's hidden scope (App::PropertyLinkHidden and its kin, such as a PartDesign feature's _Body
                // back to its Body) is no dependency in FreeCAD, made so that it closes no loop: it is neither a use nor a
                // dependency here either (review 2, S1), so a hidden Body is still named.
                var hiddenScope = ptype.EndsWith("Hidden", System.StringComparison.Ordinal) || pname == "_Body";
                // A Draft Layer holds its objects by a Group of the hidden scope, in an App::FeaturePython: one written without
                // its Python class is known by that, and only then (review 4, S2).
                o.HiddenGroup |= pname == "Group" && hiddenScope;
                foreach (var link in property.Descendants())
                {
                    token.ThrowIfCancellationRequested();
                    var local = link.Name.LocalName;
                    var named = local switch
                    {
                        "Link" => (string?)link.Attribute("value") ?? (string?)link.Attribute("obj"),
                        "LinkSub" => (string?)link.Attribute("value"),
                        "XLink" or "XLinkSub" => (string?)link.Attribute("name"),
                        _ => null,
                    };
                    var target = string.IsNullOrEmpty(named) ? null : Key(named);
                    var file = local is "XLink" or "XLinkSub" ? (string?)link.Attribute("file") : null;
                    var otherFile = string.IsNullOrEmpty(file) ? null : Cut(file);
                    if (otherFile is not null && !o.OtherFiles.Contains(otherFile, System.StringComparer.Ordinal))
                    {
                        // Kept as the missing targets are: distinct, ten at most, each cut as it is read (review 3, M1).
                        if (o.OtherFiles.Count < 10)
                        {
                            o.OtherFiles.Add(otherFile);
                        }
                        else
                        {
                            o.MoreOtherFiles = true;
                        }
                    }

                    if (pname == "LinkedObject")
                    {
                        o.LinkedTo ??= target;
                        o.LinkedFile ??= otherFile;
                    }

                    if (target is null || hiddenScope)
                    {
                        continue;
                    }

                    if (pname is "Group" or "Origin" or "OriginFeatures" or "Tip")
                    {
                        if (pname == "Group")
                        {
                            o.Group.Add(target);
                        }
                        else if (pname == "Tip")
                        {
                            o.Tip ??= target;
                        }
                    }
                    else if (string.IsNullOrEmpty(otherFile))
                    {
                        o.Uses.Add(target);
                        if (pname == "ElementList")
                        {
                            o.Elements.Add(target);
                        }
                    }
                }
            }
        }

        // How each is shown, from GuiDocument.xml where the document has one (one saved without FreeCAD's window has none).
        if (entries.TryGetValue("GuiDocument.xml", out var guiEntry))
        {
            where[0] = "its GuiDocument.xml";
            var gui = Xml(guiEntry).Root;
            var viewed = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
            foreach (var view in gui is null ? [] : System.Xml.Linq.Extensions.Elements(gui.Elements("ViewProviderData"), "ViewProvider"))
            {
                token.ThrowIfCancellationRequested();
                if ((string?)view.Attribute("name") is not { } name || !objects.TryGetValue(Key(name), out var o))
                {
                    continue;
                }

                Once(viewed, o.Name, name, "GuiDocument.xml");

                foreach (var property in System.Xml.Linq.Extensions.Elements(view.Elements("Properties"), "Property"))
                {
                    token.ThrowIfCancellationRequested();
                    switch ((string?)property.Attribute("name"))
                    {
                        case "Visibility":
                            o.ShownInGui = Bool(property);
                            break;
                        case "ShapeColor" when uint.TryParse((string?)property.Element("PropertyColor")?.Attribute("value"), System.Globalization.NumberStyles.Integer,
                                                             System.Globalization.CultureInfo.InvariantCulture, out var packed):
                            o.Colour = packed;
                            break;
                    }
                }
            }
        }

        where[0] = "what it holds";
        var byLabel = new System.Collections.Generic.Dictionary<string, FreeCadObject>(System.StringComparer.Ordinal);
        foreach (var o in order)
        {
            token.ThrowIfCancellationRequested();
            o.Holds = FreeCadHolds(o);
            o.Said = o.LabelKey is null || o.LabelKey == o.Name ? $"\"{Cut(o.Name)}\"" : $"\"{o.Label}\" ({Cut(o.Name)})";
            if (o.LabelKey is { } labelKey)
            {
                byLabel.TryAdd(labelKey, o);
            }
            else
            {
                o.Stem = ImportNames.Body(o.Name, out var stemChanged);
                o.StemChanged = stemChanged;
            }
        }

        // The object's own Visibility wins where it is written (FreeCAD 0.19 on copies it into the view on loading), then
        // GuiDocument.xml's, then shown.
        static bool Shown(FreeCadObject o) => (o.Visible ?? o.ShownInGui) != false;

        // Who holds each object: of two that list it, one that places it (or is a Body, a link group or unknown) before a
        // plain group, which an object may be in as well.
        var holder = new System.Collections.Generic.Dictionary<string, FreeCadObject>(System.StringComparer.Ordinal);
        foreach (var h in order)
        {
            token.ThrowIfCancellationRequested();
            foreach (var member in h.Holds == FreeCadHolding.LinkGroup ? h.Group.Concat(h.Elements) : h.Group)
            {
                token.ThrowIfCancellationRequested();
                if (member != h.Name && objects.ContainsKey(member) &&
                    (!holder.TryGetValue(member, out var was) || (was.Holds == FreeCadHolding.Plain && h.Holds != FreeCadHolding.Plain)))
                {
                    holder[member] = h;
                }
            }
        }

        // The frame each holder gives what it holds, worked out once for each holder from the one above it (so nesting of
        // any depth costs one step a holder), and a loop of holders, which FreeCAD never writes, said rather than followed.
        var top = new FreeCadFrame(false, false, null, null, null, null, false);
        var inside = new System.Collections.Generic.Dictionary<string, FreeCadFrame>(System.StringComparer.Ordinal);
        var reach = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{limits.MaxReach / 1e6:0.###} km");
        static bool Identity(double[] p) => p.Length == 7 && p[0] == 0 && p[1] == 0 && p[2] == 0 && p[3] == 0 && p[4] == 0 && p[5] == 0 && System.Math.Abs(p[6]) == 1;
        FreeCadFrame Inside(FreeCadObject h, FreeCadFrame outer, bool loop)
        {
            var unplaced = loop ? "its containers hold each other in a loop" : outer.Unplaced;
            var far = !loop && outer.Far;
            var place = outer.Place;
            if (unplaced is null && h.Holds == FreeCadHolding.Placing && h.Placement is { } p)
            {
                if (FreeCadPlacement(p) is not { } transform)
                {
                    unplaced = $"the placement of {h.Said}, which holds it, can't be read";
                }
                else if (!(System.Math.Abs(p[0]) <= limits.MaxReach && System.Math.Abs(p[1]) <= limits.MaxReach && System.Math.Abs(p[2]) <= limits.MaxReach))
                {
                    unplaced = $"placed there by {h.Said}, which holds it";
                    far = true;
                }
                else
                {
                    place = place is { } outerPlace ? outerPlace.Multiplied(transform) : transform;
                }
            }

            return new FreeCadFrame(
                outer.InBody || h.Holds is FreeCadHolding.Body or FreeCadHolding.Origin,
                outer.Hidden || (h.Holds == FreeCadHolding.Placing && !Shown(h)),
                outer.LinkGroup ?? (h.Holds == FreeCadHolding.LinkGroup ? h : null),
                outer.Unknown ?? (h.Holds == FreeCadHolding.Unknown && h.Placement is { } q && !Identity(q) ? h : null),
                place,
                unplaced,
                far);
        }

        FreeCadFrame Where(FreeCadObject o)
        {
            if (!holder.TryGetValue(o.Name, out var first))
            {
                return top;
            }

            if (inside.TryGetValue(first.Name, out var known))
            {
                return known;
            }

            var path = new System.Collections.Generic.List<FreeCadObject>();
            var onPath = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal) { o.Name };
            var from = top;
            var loop = false;
            for (var at = first; ;)
            {
                if (inside.TryGetValue(at.Name, out var done))
                {
                    from = done;
                    break;
                }

                if (!onPath.Add(at.Name))
                {
                    loop = true;
                    break;
                }

                path.Add(at);
                if (!holder.TryGetValue(at.Name, out var up))
                {
                    break;
                }

                at = up;
            }

            for (var i = path.Count - 1; i >= 0; i--)
            {
                from = Inside(path[i], from, loop);
                inside[path[i].Name] = from;
            }

            return from;
        }

        // What each object depends on: what it links to, what its expressions name, a Body's features, and the container
        // whose placement places it. A shape stored may be stale where anything it depends on, however far, may be: FreeCAD
        // marks only the object itself (FreeCadStale).
        FreeCadObject? Named(string name) => objects.TryGetValue(name, out var x) ? x : byLabel.TryGetValue(name, out var y) ? y : null;
        var dependsOn = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<FreeCadObject>>(System.StringComparer.Ordinal);
        var dependents = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<FreeCadObject>>(System.StringComparer.Ordinal);
        foreach (var o in order)
        {
            token.ThrowIfCancellationRequested();
            // In the document's order, each once, so what is said is the same on every run.
            var on = new System.Collections.Generic.List<FreeCadObject>();
            var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal) { o.Name };
            void On(FreeCadObject? x)
            {
                if (x is not null && seen.Add(x.Name))
                {
                    on.Add(x);
                }
            }

            // A link to an object the document doesn't hold (FreeCAD never saves one; a file edited by hand or damaged may):
            // its own cause of "may be stale". A few are kept to say, never all.
            void Missed(string name)
            {
                if (!o.Missing.Contains(name, System.StringComparer.Ordinal))
                {
                    if (o.Missing.Count < 10)
                    {
                        o.Missing.Add(name);
                    }
                    else
                    {
                        o.MoreMissing = true;
                    }
                }
            }

            foreach (var use in o.Uses)
            {
                token.ThrowIfCancellationRequested();
                if (objects.TryGetValue(use, out var x))
                {
                    On(x);
                }
                else
                {
                    Missed(use);
                }
            }

            foreach (var name in o.Named)
            {
                token.ThrowIfCancellationRequested();
                On(Named(name));
            }

            if (o.Holds == FreeCadHolding.Body)
            {
                // A Body's Group and Tip are links too: one naming an object the document doesn't hold is the same cause
                // (review 3, N3), though neither is a use.
                foreach (var feature in o.Group)
                {
                    token.ThrowIfCancellationRequested();
                    if (objects.TryGetValue(feature, out var x))
                    {
                        On(x);
                    }
                    else
                    {
                        Missed(feature);
                    }
                }

                if (o.Tip is { } tip && !objects.ContainsKey(tip))
                {
                    Missed(tip);
                }
            }

            if (holder.TryGetValue(o.Name, out var h) && h.Holds is FreeCadHolding.Placing or FreeCadHolding.Unknown)
            {
                On(h);
            }

            dependsOn[o.Name] = on;
            foreach (var x in on)
            {
                token.ThrowIfCancellationRequested();
                if (!dependents.TryGetValue(x.Name, out var list))
                {
                    dependents[x.Name] = list = [];
                }

                list.Add(o);
            }
        }

        // For each cause, and each object, one object it depends on that has that cause itself (the object itself where it
        // does): one spread from every object with the cause to everything that depends on it, each object once, so linear.
        var staleBy = new System.Collections.Generic.Dictionary<string, FreeCadObject>[FreeCadStaleCauses.Length];
        foreach (var cause in FreeCadStaleCauses)
        {
            var by = staleBy[(int)cause] = new System.Collections.Generic.Dictionary<string, FreeCadObject>(System.StringComparer.Ordinal);
            var queue = new System.Collections.Generic.Queue<FreeCadObject>();
            foreach (var o in order)
            {
                token.ThrowIfCancellationRequested();
                if (FreeCadStaleOwn(cause, o))
                {
                    by[o.Name] = o;
                    queue.Enqueue(o);
                }
            }

            while (queue.TryDequeue(out var o))
            {
                token.ThrowIfCancellationRequested();
                foreach (var d in dependents.TryGetValue(o.Name, out var list) ? list : [])
                {
                    token.ThrowIfCancellationRequested();
                    if (by.TryAdd(d.Name, by[o.Name]))
                    {
                        queue.Enqueue(d);
                    }
                }
            }
        }

        // What a cause's own object is said with (another document's files, or the objects it names that aren't there): made
        // once for the object, never again for each shape that reaches it (review 3, M1), from at most ten texts, each cut.
        foreach (var o in order)
        {
            token.ThrowIfCancellationRequested();
            if (o.OtherFiles.Count > 0)
            {
                o.FromWords = $" (from {string.Join(", ", o.OtherFiles)}{(o.MoreOtherFiles ? " and others" : "")})";
            }

            if (o.Missing.Count > 0)
            {
                o.MissingWords = $" (naming {string.Join(", ", o.Missing.Select(m => $"\"{Cut(m)}\""))}{(o.MoreMissing ? " and others" : "")}, which the document doesn't hold)";
            }
        }

        static string Owning(FreeCadStale cause, FreeCadObject by) => cause switch
        {
            FreeCadStale.OtherDocument => by.FromWords,
            FreeCadStale.Missing => by.MissingWords,
            _ => "",
        };

        // Used by another as a shape (a tool, a profile, a reference), by a link: hidden, it is an intermediate shape.
        var used = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        foreach (var o in order)
        {
            token.ThrowIfCancellationRequested();
            foreach (var u in o.Uses)
            {
                token.ThrowIfCancellationRequested();
                if (u != o.Name)
                {
                    used.Add(u);
                }
            }
        }

        var bodies = new System.Collections.Generic.List<FreeCadBody>();
        var taken = new System.Collections.Generic.List<FreeCadObject>();
        var hidden = new System.Collections.Generic.List<string>();
        var notSolid = new System.Collections.Generic.List<string>();
        var loose = new System.Collections.Generic.List<string>();
        var noShape = new System.Collections.Generic.List<string>();
        var inline = new System.Collections.Generic.List<string>();
        var unreadable = new System.Collections.Generic.List<(string Said, string? Detail)>();
        // For each cause, each shape taken that may be stale by it, and the object with the cause.
        var stale = new System.Collections.Generic.List<(FreeCadObject Taken, FreeCadObject By)>[FreeCadStaleCauses.Length];
        foreach (var cause in FreeCadStaleCauses)
        {
            stale[(int)cause] = [];
        }

        var external = new System.Collections.Generic.List<(string Said, string File)>();
        var internalLinks = new System.Collections.Generic.List<(string Said, string? To)>();
        // Links said as links, with their file or target: the backstop doesn't say that of them again.
        var saidAsLinks = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        // Each link group once, in the document's order, found by a dictionary: never a walk of every group for each object
        // one holds (groups times what they hold).
        var linkGroups = new System.Collections.Generic.List<(FreeCadObject Group, System.Collections.Generic.List<string> Held)>();
        var heldBy = new System.Collections.Generic.Dictionary<FreeCadObject, System.Collections.Generic.List<string>>();
        System.Collections.Generic.List<string> HeldBy(FreeCadObject g)
        {
            if (!heldBy.TryGetValue(g, out var held))
            {
                heldBy[g] = held = [];
                linkGroups.Add((g, held));
            }

            return held;
        }

        // A Body's own features left shown, not its Tip: what FreeCAD shows of them isn't imported (review 3, N5).
        var notTip = new System.Collections.Generic.List<string>();
        var invalidSolids = new System.Collections.Generic.List<string>();
        var unbounded = new System.Collections.Generic.List<string>();
        var mirrored = new System.Collections.Generic.List<string>();
        var coloured = new System.Collections.Generic.List<string>();
        var leftOut = new System.Collections.Generic.List<string>();
        var badPlacement = new System.Collections.Generic.List<string>();
        var tooFar = new System.Collections.Generic.List<string>();
        var unknownHeld = new System.Collections.Generic.List<string>();
        // A label a body's name can't hold, changed by Swarf's one rule for names from a file and said in its words, so the
        // node and the exported program say it alike; each label once, found in a set, so many solids cost no more each.
        var renamed = new System.Collections.Generic.List<(string From, string To)>();
        var renamedFrom = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        var renamedObjects = new System.Collections.Generic.HashSet<FreeCadObject>();
        var intermediate = 0;
        // Each stored shape read once, for the first object naming it; a second object naming it, said. And what the shapes
        // read hold together, against the document's bounds.
        var readFor = new System.Collections.Generic.Dictionary<string, FreeCadObject>(System.StringComparer.Ordinal);
        var sameShape = new System.Collections.Generic.List<string>();
        long solidsHeld = 0, partsHeld = 0, placeItems = 0;
        // Each solid kept, named once every one is known: its object, its number in that object's shape, and whether that
        // shape holds several.
        var kept = new System.Collections.Generic.List<(FreeCadObject Of, global::Kerf.Topology.Shape Solid, int Index, bool Several)>();

        foreach (var o in order)
        {
            token.ThrowIfCancellationRequested();
            var frame = Where(o);
            if (frame.InBody || o.Holds == FreeCadHolding.Origin)
            {
                // A Body's features are its history, and an origin's axes and planes are FreeCAD's, not the document's. But a
                // feature left shown that isn't its Body's Tip is a shape FreeCAD shows and Swarf doesn't import: named. Its
                // Body shown, and nothing above hiding it, or FreeCAD shows nothing of it either.
                if (o.HasShape && Shown(o) && !frame.Hidden && frame.LinkGroup is null &&
                    holder.TryGetValue(o.Name, out var body) && body.Holds == FreeCadHolding.Body && body.Tip != o.Name && Shown(body))
                {
                    // A datum or a sketch left shown isn't a step of the solid: said as what it is, not a solid (review 4, N4).
                    (FreeCadNeverSolid(o.Type) ? notSolid : notTip).Add($"{o.Said} in {body.Said}");
                }

                continue;
            }

            if (o.Holds == FreeCadHolding.LinkGroup && frame.LinkGroup is null)
            {
                HeldBy(o);
                continue;
            }

            var link = FreeCadIsLink(o.Type);
            if (frame.LinkGroup is { } group)
            {
                // Held by a link group: how FreeCAD places and shows what a link group holds isn't established, so it is left
                // out, named, never put where it may not stand.
                if (o.HasShape || link)
                {
                    HeldBy(group).Add(o.Said);
                }

                continue;
            }

            if (!o.HasShape && !link)
            {
                if (o.Holds is FreeCadHolding.None or FreeCadHolding.Unknown && System.Array.IndexOf(FreeCadStructure, o.Type) < 0)
                {
                    leftOut.Add($"{o.Said} ({o.Type})");
                }

                continue;
            }

            // Shown only where it and every container above it that places it are shown (a plain group's eye sets its
            // members' own).
            if (!Shown(o) || frame.Hidden)
            {
                if (used.Contains(o.Name) || FreeCadNeverSolid(o.Type))
                {
                    intermediate++;
                }
                else
                {
                    hidden.Add(o.Said);
                }

                continue;
            }

            if (link)
            {
                if (o.LinkedFile is { } other)
                {
                    external.Add((o.Said, other));
                }
                else
                {
                    internalLinks.Add((o.Said, o.LinkedTo is { } to && objects.TryGetValue(to, out var target) ? target.Said : o.LinkedTo is null ? null : Cut(o.LinkedTo)));
                }

                saidAsLinks.Add(o.Name);
                continue;
            }

            taken.Add(o);
            foreach (var cause in FreeCadStaleCauses)
            {
                if (staleBy[(int)cause].TryGetValue(o.Name, out var by))
                {
                    stale[(int)cause].Add((o, by));
                }
            }

            if (o.ShapeInline)
            {
                inline.Add(o.Said);
                continue;
            }

            if (o.ShapeFile is not { } shapeFile)
            {
                noShape.Add(o.Said);
                continue;
            }

            if (frame.Unplaced is { } why)
            {
                (frame.Far ? tooFar : badPlacement).Add($"{o.Said} ({why})");
                continue;
            }

            if (!ZipNameStaysInside(shapeFile) || !entries.TryGetValue(shapeFile, out var shapeEntry))
            {
                unreadable.Add((o.Said, $"Its shape, {Cut(shapeFile)}, isn't in the file."));
                continue;
            }

            // One read for each stored shape (review 4, M1): FreeCAD gives every object its own file, so a second object naming
            // one already read is someone else's data, and reading it again for each would multiply the work by their number.
            if (!readFor.TryAdd(shapeFile, o))
            {
                sameShape.Add($"{o.Said} ({Cut(shapeFile)}, as {readFor[shapeFile].Said})");
                continue;
            }

            where[0] = $"the shape of {o.Said}, {Cut(shapeFile)}";
            var brep = Bytes(shapeEntry, limits.MaxShapeBytes);

            // What it holds and what its table names, counted from its table before Kerf reads it (FreeCadCount): what can't be
            // followed as OCCT writes it is said unreadable, never handed to Kerf.
            var counted = FreeCadCount(brep, token);
            if (counted.Why is { } cannot)
            {
                unreadable.Add((o.Said, cannot));
                continue;
            }

            // Every sub-shape its table names, which Kerf builds as it reads the table whether the root uses it or not, and bounds
            // only by the bytes (review 8, M1): a name is a part at a place, so past what is left of the parts' bound it is
            // refused before Kerf reads it.
            if (counted.Names > limits.MaxShapeParts - partsHeld)
            {
                throw new Refused("swarf.import-too-large", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"The shape of {o.Said} in {fileName} names {counted.Names:N0} sub-shapes in its table of shapes, more than the {(partsHeld == 0 ? "" : $"{System.Math.Max(0, limits.MaxShapeParts - partsHeld):N0} left of the ")}{limits.MaxShapeParts:N0} faces, edges and other parts Swarf reads in a FreeCAD document, so it isn't read."),
                    "Split the document in FreeCAD, or copy the parts you need into a document of their own, and import each; a pattern of many copies is better imported once and repeated in Swarf.");
            }

            // What it holds, with every shape's before it, past the document's bounds (review 4, M1): refused before Kerf reads it.
            if (counted.Held is { } before)
            {
                FreeCadTooMany(System.Math.Min(solidsHeld + before.Solids, 1L << 61), System.Math.Min(partsHeld + before.Parts, 1L << 61), o.Said);
            }

            // Read by Kerf within its limits and what is left of the document's placements (FreeCadReadShape), which keeps what
            // Kerf warns of.
            var (read, charged) = FreeCadReadShape(brep, limits, limits.MaxPlacementItems - placeItems, token);
            placeItems += charged;

            // A fault of Kerf's reader's own (engine.fault, its decision 5104) is a bug in Kerf, never the file alone: it ends
            // the reading, said as Kerf's, with Report a problem… offered (C10).
            KerfFaults.Check(read.Diagnostics, $"reading the shape of {o.Said} in {fileName}", asked: true);
            if (read.Error is { } failed)
            {
                // Its placements, with every shape's before it, make more items than the document's bound (review 6, M1): the
                // document is refused as too large, before anything more is read.
                if (FreeCadPastPlacements(read, charged))
                {
                    throw new Refused("swarf.import-too-large", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                            $"The shape of {o.Said} in {fileName} holds more placements than Swarf reads: Kerf's reading of its table of placements, with every shape's before it, makes more than the {limits.MaxPlacementItems:N0} items Swarf reads in a FreeCAD document (as several hundred thousand holes or other features patterned into one part would; 20,000 placed copies make about 130,000)."),
                        "Split the document in FreeCAD, or copy the parts you need into a document of their own, and import each; a pattern of many features or copies is better imported once and repeated in Swarf. A document that holds few shapes may be damaged: open it in FreeCAD, recompute it (Ctrl+R) and save it again.")
                    {
                        Detail = FreeCadKerfSaid(failed),
                    };
                }

                // Placed with a scale as a whole (review 5, S1), or holding a placement that isn't rigid, a shear or an uneven
                // scale, or a scale below its root (review 6, S1): Kerf refuses each rather than build it at a size or turn the
                // file doesn't give, and the shape is left out, said.
                if (FreeCadScaledRoot(failed) || FreeCadNotRigid(failed))
                {
                    mirrored.Add(o.Said);
                    continue;
                }

                // Past Kerf's own limits on its walks (each sub-shape at every place it is used, each curve of an edge, each
                // version-1 face's edges; or its guards on a shape, compounds nested past 64): a shape listed many times over
                // is refused as too large, as a document of too many parts is.
                if (failed.Code.Value == FreeCadLimitExceeded)
                {
                    throw new Refused("swarf.import-too-large", $"The shape of {o.Said} in {fileName} lists its parts, or its edges' curves, so many times over that Kerf would take too long to read it, so the document isn't read.",
                        "Split the document in FreeCAD, or copy the parts you need into a document of their own, and import each; a pattern of many copies is better imported once and repeated in Swarf.")
                    {
                        Detail = FreeCadKerfSaid(failed),
                    };
                }

                unreadable.Add((o.Said, FreeCadKerfSaid(failed)));
                continue;
            }

            var shape = read.Value;

            // What it holds, counted as soon as Kerf has read it (review 4, M1): finding its solids and checking each cost
            // what it holds, which a few bytes can make millions, so the document is refused past its bounds before that.
            if (counted.Held is null)
            {
                // Kerf found a table where none was counted: what wasn't counted is never walked.
                unreadable.Add((o.Said, "Its table of shapes can't be followed as OCCT writes one."));
                continue;
            }

            var holds = FreeCadCountHeld(shape, token);
            solidsHeld = System.Math.Min(solidsHeld + holds.Solids, 1L << 61);
            partsHeld = System.Math.Min(partsHeld + holds.Parts, 1L << 61);
            FreeCadTooMany(solidsHeld, partsHeld, o.Said);

            if (frame.Unknown is { } unknown)
            {
                unknownHeld.Add($"{o.Said}, in {unknown.Said} ({Cut(unknown.Type)})");
            }

            // Its solids, found by a walk that hears Cancel, each kept once: a stored solid at a place of its own, told by its
            // transformation. Each is kept at one placement holding that transformation, the same figures: a solid found
            // composes the placements above it (the container's, the shape's, each compound's), copying its own chain of up
            // to 1,024 items each time, so 20,000 solids under long chains, each kept with its copy, would hold gigabytes from a
            // file of kilobytes. Two solids alike but for chains that compose to the same transformation are one, as they lie
            // in one place.
            var placed = frame.Place is { } moved ? shape.Moved(new global::Kerf.Topology.Placement(moved)) : shape;
            var solids = new System.Collections.Generic.List<global::Kerf.Topology.Shape>();
            var distinct = new System.Collections.Generic.HashSet<global::Kerf.Topology.Shape>(FreeCadSamePlace.Instance);
            var walked = 0;
            foreach (var found in placed.Explore<global::Kerf.Topology.Solid>())
            {
                if (++walked % 1024 == 0)
                {
                    token.ThrowIfCancellationRequested();
                }

                var solid = found.AsShape();
                var flat = solid.Placement.IsIdentity ? solid : solid.Located(new global::Kerf.Topology.Placement(solid.Placement.Transformation));
                if (distinct.Add(flat))
                {
                    solids.Add(flat);
                }
            }

            // What isn't a solid, from the count: a shape with no face, edge or vertex held outside a solid is empty.
            if (solids.Count == 0)
            {
                (holds.Loose == 0 ? noShape : notSolid).Add(o.Said);
                continue;
            }

            // Faces, wires or points beside its solids (a compound of a solid and a loose face) are left out: said.
            if (holds.Loose > 0)
            {
                loose.Add(o.Said);
            }

            for (var i = 0; i < solids.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var solid = solids[i];
                var said = solids.Count == 1 ? o.Said : $"{o.Said}, solid {i + 1}";

                // A solid stored mirrored or scaled (a location FreeCAD never writes, as it sets the shape's place from its
                // rigid Placement) is inside out or the wrong size: left out, never shown as right. One scaled as a whole, or
                // anywhere below, Kerf refused above; a mirror, which Kerf reads, is found by the volume or by its faces'
                // placements, walked hearing Cancel.
                var inverted = !(solid.Volume > 0);
                var faces = 0;
                foreach (var face in solid.Explore<global::Kerf.Topology.Face>())
                {
                    if (inverted)
                    {
                        break;
                    }

                    if (++faces % 1024 == 0)
                    {
                        token.ThrowIfCancellationRequested();
                    }

                    var t = ((global::Kerf.Topology.Shape)face).Placement.Transformation;
                    inverted = t.IsNegative || System.Math.Abs(System.Math.Abs(t.ScaleFactor) - 1) > 1e-9;
                }

                if (inverted)
                {
                    mirrored.Add(said);
                    continue;
                }

                // Where it reaches, read through Swarf's box seam (C32): a box that holds it, perhaps larger, is enough to tell it
                // lies within reach. One Kerf can't bound at all (no finite box holds it) comes in, said: where it lies isn't
                // known, never taken as a figure.
                if (Boxes.Enclosure(solid).TryGet(out var bounds))
                {
                    if (!(System.Math.Abs(bounds.Min.X) <= limits.MaxReach && System.Math.Abs(bounds.Max.X) <= limits.MaxReach &&
                          System.Math.Abs(bounds.Min.Y) <= limits.MaxReach && System.Math.Abs(bounds.Max.Y) <= limits.MaxReach &&
                          System.Math.Abs(bounds.Min.Z) <= limits.MaxReach && System.Math.Abs(bounds.Max.Z) <= limits.MaxReach))
                    {
                        tooFar.Add(said);
                        continue;
                    }
                }
                else
                {
                    unbounded.Add(said);
                }

                kept.Add((o, solid, i + 1, solids.Count > 1));
                if (!solid.IsValid)
                {
                    invalidSolids.Add(said);
                }
            }

            // FreeCAD's default grey (0.8, 0.8, 0.8), with any transparency byte: any other colour is the maker's.
            if (o.Colour is { } colour && (colour >> 8) != 0xCCCCCC)
            {
                coloured.Add(o.Said);
            }
        }

        // The document's bounds on what its shapes hold, every shape's counted with those before it: past either, refused.
        void FreeCadTooMany(long solids, long parts, string said)
        {
            if (solids > limits.MaxSolids || parts > limits.MaxShapeParts)
            {
                var (what, count, most) = solids > limits.MaxSolids
                    ? ("solids", solids, limits.MaxSolids)
                    : ("faces, edges and other parts (each counted every place it is used)", parts, limits.MaxShapeParts);
                throw new Refused("swarf.import-too-large", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"{fileName}'s shapes hold at least {count:N0} {what}, more than the {most:N0} Swarf reads in a FreeCAD document (counted as far as {said})."),
                    "Split the document in FreeCAD, or copy the parts you need into a document of their own, and import each; a pattern of many copies is better imported once and repeated in Swarf.");
            }
        }

        // Names (review 2, M2; review 3, N5). Each body is its object's label, its name made once from the whole label by
        // ImportNames (at most 80 characters) as the label was read, so a label of a million characters on hundreds of solids
        // costs each solid a few hundred characters. A number goes after it, kept within the 80 however long the label, where
        // its shape holds several solids (the solid's number in that shape, as the notes count them, so "Plate 2" is the
        // second solid where the first was left out) or where other objects share its name. No two bodies then share a name
        // (review 3, N5): a name with no number is its object's alone and keeps it, and the bodies of a name shared by several
        // objects, or one whose numbers clash with another's name (a label "Plate 1" beside "Plate" of two solids), are
        // numbered in turn in the document's order, from 1, passing over a name taken ("Plate 2", "Plate 3"). Numbers in turn
        // are counted by the name's first 72 characters, which a number never cuts, so names that differ only past them share
        // one count, and each number is found free in a step or two however many bodies there are, never by trying every
        // name before it. Every object's own name is kept from the numbers first (review 4, N3), a shape of several solids'
        // and a shared one's too, so no body is numbered into another object's label ("Plate" numbered past "Plate 2", which
        // another object is labelled).
        static string Numbered(string stem, int number)
        {
            if (number == 0)
            {
                return stem;
            }

            var after = " " + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (stem.Length + after.Length <= ImportNames.MaxLength)
            {
                return stem + after;
            }

            var at = ImportNames.MaxLength - after.Length;
            at = at > 0 && char.IsHighSurrogate(stem[at - 1]) ? at - 1 : at;
            return stem[..at].TrimEnd() + after;
        }

        var ownerOf = new System.Collections.Generic.Dictionary<string, FreeCadObject>(System.StringComparer.Ordinal);
        var shared = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        foreach (var k in kept)
        {
            token.ThrowIfCancellationRequested();
            if (!ownerOf.TryAdd(k.Of.Stem, k.Of) && ownerOf[k.Of.Stem] != k.Of)
            {
                shared.Add(k.Of.Stem);
            }
        }

        static string Counted(string stem) => stem.Length <= ImportNames.MaxLength - 8 ? stem : stem[..(ImportNames.MaxLength - 8)];
        var names = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        foreach (var k in kept)
        {
            token.ThrowIfCancellationRequested();
            names.Add(k.Of.Stem);
        }

        var inTurn = new System.Collections.Generic.HashSet<string>(shared, System.StringComparer.Ordinal);
        foreach (var k in kept)
        {
            token.ThrowIfCancellationRequested();
            if (k.Several && names.Contains(Numbered(k.Of.Stem, k.Index)))
            {
                inTurn.Add(k.Of.Stem);
            }
        }

        var next = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
        int Free(string stem)
        {
            var counted = Counted(stem);
            var n = next.TryGetValue(counted, out var from) ? from : 1;
            while (!names.Add(Numbered(stem, n)))
            {
                n++;
            }

            next[counted] = n + 1;
            return n;
        }

        foreach (var (of, solid, index, several) in kept)
        {
            token.ThrowIfCancellationRequested();
            var n = inTurn.Contains(of.Stem) ? Free(of.Stem) : !several ? 0 : names.Add(Numbered(of.Stem, index)) ? index : Free(of.Stem);
            var name = Numbered(of.Stem, n);

            var number = n == 0 ? "" : " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var label = of.LabelKey is null ? Cut(of.Name) : of.Label;
            var bodyLabel = label + number;
            bodies.Add(new FreeCadBody(bodyLabel, name, solid, of.Name));
            // Said as what changed (review 4, N3): a number cutting the name, with the number; else the label's own change,
            // once for its object, without the number, which the rule for names didn't make.
            if (name.Length != of.Stem.Length + number.Length)
            {
                if (renamedFrom.Add(bodyLabel))
                {
                    renamed.Add((bodyLabel, name));
                }
            }
            else if (of.StemChanged && renamedObjects.Add(of))
            {
                renamed.Add((label, of.Stem));
            }
        }

        // The backstop: whatever may be stale, by any cause, and reaches nothing taken by link, expression or container, is
        // said too, as something taken may still depend on it in a way Swarf doesn't follow (a warning too many, never a
        // stale solid shown as current). Not a kind that never drives a solid (FreeCadNeverDrives), nor what a link's own
        // note already says of it (its file, or the target it names).
        var reached = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        var toVisit = new System.Collections.Generic.Stack<FreeCadObject>(taken);
        while (toVisit.TryPop(out var o))
        {
            token.ThrowIfCancellationRequested();
            if (reached.Add(o.Name))
            {
                foreach (var d in dependsOn[o.Name])
                {
                    token.ThrowIfCancellationRequested();
                    toVisit.Push(d);
                }
            }
        }

        // Not said here either: a plain group, an origin and its axes and planes, and a Draft Layer (review 3, N1). They hold
        // without placing and make no shape, so their change can't have changed a solid; FreeCAD leaves a group touched
        // after its objects are moved between folders and the file saved without a recompute.
        bool Holding(FreeCadObject o) =>
            !o.HasShape && (o.Holds is FreeCadHolding.Plain or FreeCadHolding.Origin ||
                            (holder.TryGetValue(o.Name, out var h) && h.Holds == FreeCadHolding.Origin) ||
                            ((o.LayerClass ?? o.HiddenGroup) && o.Type.StartsWith("App::FeaturePython", System.StringComparison.Ordinal)));

        var staleElsewhere = new System.Collections.Generic.List<(FreeCadObject Of, FreeCadStale Cause)>();
        foreach (var o in order)
        {
            token.ThrowIfCancellationRequested();
            if (reached.Contains(o.Name) || Holding(o) || FreeCadNeverDrives.Any(k => o.Type.StartsWith(k, System.StringComparison.Ordinal)))
            {
                continue;
            }

            foreach (var cause in FreeCadStaleCauses)
            {
                if (FreeCadStaleOwn(cause, o) && !(cause is FreeCadStale.OtherDocument or FreeCadStale.Missing && saidAsLinks.Contains(o.Name)))
                {
                    staleElsewhere.Add((o, cause));
                }
            }
        }

        // A list said: ten, then how many more, so a document of thousands says a line, not thousands. Only the ten are
        // worked out into words; the rest are counted (review 3, M1).
        string ListedOf<T>(System.Collections.Generic.IReadOnlyList<T> items, System.Func<T, string> say, string between = ", ")
        {
            var first = new System.Collections.Generic.List<string>();
            for (var i = 0; i < items.Count && i < 10; i++)
            {
                token.ThrowIfCancellationRequested();
                first.Add(say(items[i]));
            }

            return string.Join(between, first) + (items.Count > 10 ? $" and {items.Count - 10} more" : "");
        }

        string Listed(System.Collections.Generic.IReadOnlyList<string> items) => ListedOf(items, s => s);

        // A note's detail: the distinct texts (each cut as it was read), ten of them and how many more, never every one whole.
        // Each object's text is looked at once, however many shapes reach it.
        string Details(System.Collections.Generic.IEnumerable<(FreeCadObject? Of, string? Text)> texts)
        {
            var objectsSeen = new System.Collections.Generic.HashSet<FreeCadObject>();
            var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
            var distinct = new System.Collections.Generic.List<string>();
            foreach (var (of, text) in texts)
            {
                token.ThrowIfCancellationRequested();
                if ((of is null || objectsSeen.Add(of)) && !string.IsNullOrEmpty(text) && seen.Add(text))
                {
                    distinct.Add(text);
                }
            }

            return ListedOf(distinct, t => t, " ");
        }

        // A shape taken that may be stale, said with its cause: "“Plate” (Body), through “Binder” (from other.FCStd)". The
        // cause's own words were made once for its object.
        static string Through(FreeCadStale cause, (FreeCadObject Taken, FreeCadObject By) s) =>
            s.By == s.Taken ? $"{s.Taken.Said}{Owning(cause, s.By)}" : $"{s.Taken.Said}, through {s.By.Said}{Owning(cause, s.By)}";

        if (external.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-external-link",
                $"{fileName} links to other FreeCAD documents, which Swarf doesn't read: {ListedOf(external, x => $"{x.Said} to {x.File}")}; left out.",
                "Open the document in FreeCAD and export its solids as STEP (which places what links bring in), or import each linked document too."));
        }

        if (internalLinks.Count > 0 || linkGroups.Count > 0)
        {
            var links = new System.Collections.Generic.List<(string Said, string? To, System.Collections.Generic.List<string>? Held)>();
            links.AddRange(internalLinks.Select(x => (x.Said, x.To, (System.Collections.Generic.List<string>?)null)));
            links.AddRange(linkGroups.Select(g => (g.Group.Said, (string?)null, (System.Collections.Generic.List<string>?)g.Held)));
            notes.Add(new FreeCadNote("swarf.import-freecad-link",
                $"{fileName} holds links, which Swarf doesn't place yet: {ListedOf(links, x => x.Held is { } held ? (held.Count == 0 ? $"{x.Said}, a link group" : $"{x.Said}, a link group holding {Listed(held)}") : x.To is null ? x.Said : $"{x.Said}, a link to {x.To}")}; left out.",
                "In FreeCAD, make a simple copy of each linked solid where it is placed (Part, Create a copy, Create simple copy), save, and import again; or export the solids as STEP."));
        }

        if (unreadable.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-shape-unreadable",
                $"Kerf couldn't read the shape of {ListedOf(unreadable, x => x.Said)} in {fileName}; left out.",
                "Open the document in FreeCAD, recompute it (Ctrl+R) and save it again.", Details(unreadable.Select(x => ((FreeCadObject?)null, x.Detail)))));
        }

        if (sameShape.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-same-shape",
                $"{Listed(sameShape)} in {fileName} {(sameShape.Count == 1 ? "names a stored shape another object names" : "name stored shapes other objects name")}, which FreeCAD never writes (each object stores its own), so {(sameShape.Count == 1 ? "it is" : "they are")} left out; the first object naming each is read.",
                "Open the document in FreeCAD, recompute it (Ctrl+R) and save it again."));
        }

        if (inline.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-inline-shape",
                $"{fileName} keeps the shape of {Listed(inline)} inside its Document.xml (FreeCAD's setting to save shapes as XML), which Swarf doesn't read; left out.",
                "In FreeCAD, turn off saving shapes in the document's XML (Preferences, General, Document), save again, and take the new file; or export the solids as STEP."));
        }

        if (noShape.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-no-shape",
                $"{fileName} stores no shape for {Listed(noShape)}: FreeCAD never worked {(noShape.Count == 1 ? "it" : "them")} out, or {(noShape.Count == 1 ? "it is" : "they are")} empty; left out.",
                "Open the document in FreeCAD, recompute it (Ctrl+R) and save it again."));
        }

        // What is taken and may be stale, a note for each cause, every cause said.
        foreach (var cause in FreeCadStaleCauses)
        {
            var list = stale[(int)cause];
            if (list.Count == 0)
            {
                continue;
            }

            token.ThrowIfCancellationRequested();
            var one = list.Count == 1;
            var items = ListedOf(list, s => Through(cause, s));
            notes.Add(cause switch
            {
                FreeCadStale.Failed => new FreeCadNote("swarf.import-freecad-failed",
                    $"FreeCAD's last recompute of {items} in {fileName} failed, so the shape imported is the one it last stored, which may be out of date.",
                    "Fix the error in FreeCAD, recompute and save, and take the new file.", Details(list.Select(s => ((FreeCadObject?)s.By, s.By.Error)))),
                FreeCadStale.NotRecomputed => new FreeCadNote("swarf.import-freecad-not-recomputed",
                    $"{items} in {fileName} changed in FreeCAD (or what {(one ? "it depends" : "they depend")} on did) and {(one ? "wasn't" : "weren't")} recomputed before it was saved, so the shape imported may be out of date.",
                    "Open the document in FreeCAD, recompute it (Ctrl+R), save, and take the new file."),
                FreeCadStale.OtherDocument => new FreeCadNote("swarf.import-freecad-other-document",
                    $"{items} in {fileName} depend{(one ? "s" : "")} on another FreeCAD document; the shape imported is the one last saved here, not read from that document, so it may be out of date.",
                    "If the other document has changed, open this one in FreeCAD, recompute and save, and take the new file."),
                _ => new FreeCadNote("swarf.import-freecad-missing-dependency",
                    $"{items} in {fileName} depend{(one ? "s" : "")} on an object the document doesn't hold, which FreeCAD never saves; the shape imported is the one last stored, which may be out of date.",
                    "Open the document in FreeCAD, recompute it (Ctrl+R), fix what it reports, save, and take the new file."),
            });
        }

        if (staleElsewhere.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-stale-elsewhere",
                $"{fileName} also holds {ListedOf(staleElsewhere, s => s.Cause switch
                {
                    FreeCadStale.Failed => $"{s.Of.Said}, whose last recompute failed",
                    FreeCadStale.NotRecomputed => $"{s.Of.Said}, changed and not recomputed",
                    _ => $"{s.Of.Said}{Owning(s.Cause, s.Of)}",
                }, "; ")}; so what depends on {(staleElsewhere.Count == 1 ? "it" : "them")} may be out of date. No solid imported is known to depend on {(staleElsewhere.Count == 1 ? "it" : "them")}, but one may, in a way Swarf doesn't follow.",
                "Open the document in FreeCAD, recompute it (Ctrl+R), save, and take the new file."));
        }

        if (badPlacement.Count > 0 || tooFar.Count > 0)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (badPlacement.Count > 0)
            {
                parts.Add($"Where {Listed(badPlacement)} in {fileName} stand{(badPlacement.Count == 1 ? "s" : "")} can't be read, so {(badPlacement.Count == 1 ? "it is" : "they are")} left out rather than put in the wrong place");
            }

            if (tooFar.Count > 0)
            {
                parts.Add($"{Listed(tooFar)} in {fileName} {(tooFar.Count == 1 ? "lies" : "lie")} more than {reach} from the origin, farther than Swarf imports, so {(tooFar.Count == 1 ? "it is" : "they are")} left out");
            }

            notes.Add(new FreeCadNote("swarf.import-freecad-placement",
                string.Join("; ", parts) + ".",
                "Open the document in FreeCAD, check the placements, and save it again; a part placed at a site's coordinates is better moved near the origin first."));
        }

        if (unknownHeld.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-unknown-container",
                $"{Listed(unknownHeld)} in {fileName} {(unknownHeld.Count == 1 ? "is" : "are")} held by a container of a kind Swarf doesn't know, which is placed; whether its placement moves what it holds isn't known, so {(unknownHeld.Count == 1 ? "it was" : "they were")} imported where {(unknownHeld.Count == 1 ? "its own shape puts it" : "their own shapes put them")}, which may be wrong.",
                "Check where each stands against the document in FreeCAD, or export the solids as STEP and import that."));
        }

        if (mirrored.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-mirrored",
                $"{Listed(mirrored)} in {fileName} {(mirrored.Count == 1 ? "is" : "are")} stored mirrored or scaled, or placed sheared or scaled unevenly (inside out, the wrong size, or at a turn the file doesn't give), which FreeCAD never writes, so {(mirrored.Count == 1 ? "it is" : "they are")} left out.",
                "Open the document in FreeCAD, recompute it (Ctrl+R) and save it again; if it stays, export the solids as STEP and import that."));
        }

        if (hidden.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-hidden",
                $"{Listed(hidden)} {(hidden.Count == 1 ? "is" : "are")} hidden in {fileName}, and nothing uses {(hidden.Count == 1 ? "it" : "them")}, so {(hidden.Count == 1 ? "it is" : "they are")} left out: Swarf imports what FreeCAD shows.",
                "To bring one in, show it in FreeCAD (Space), save, and take the new file."));
        }

        if (notTip.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-not-tip",
                $"{Listed(notTip)} in {fileName} {(notTip.Count == 1 ? "is" : "are")} shown in FreeCAD but {(notTip.Count == 1 ? "isn't its Body's Tip" : "aren't their Bodies' Tips")}, so {(notTip.Count == 1 ? "it is" : "they are")} left out: Swarf imports a Body as its Tip's shape, its result.",
                "To leave one out without a word, hide it in FreeCAD; to bring that step's shape in as well, make a simple copy of it in FreeCAD (Part, Create a copy, Create simple copy), save, and take the new file."));
        }

        if (notSolid.Count > 0 || loose.Count > 0)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (notSolid.Count > 0)
            {
                parts.Add($"{Listed(notSolid)} in {fileName} {(notSolid.Count == 1 ? "isn't a solid" : "aren't solids")} (a sketch, a surface or a wire), so {(notSolid.Count == 1 ? "it is" : "they are")} left out");
            }

            if (loose.Count > 0)
            {
                parts.Add($"{(notSolid.Count > 0 ? "and" : "")} the faces, wires or points of {Listed(loose)} in {fileName} that aren't part of a solid are left out, {(loose.Count == 1 ? "its" : "their")} solids taken".TrimStart());
            }

            notes.Add(new FreeCadNote("swarf.import-freecad-not-solid",
                string.Join("; ", parts) + ": Swarf imports solids.",
                "If one should be a solid, make it one in FreeCAD (Part, Convert to solid, or a Pad of a sketch) and save; to leave a sketch out without a word, hide it in FreeCAD."));
        }

        if (leftOut.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-left-out",
                $"{fileName} holds what isn't a shape, left out: {Listed(leftOut)}.",
                "Spreadsheets, drawings, meshes and the rest aren't brought in; a mesh is better exported from FreeCAD as STL or 3MF and imported."));
        }

        if (invalidSolids.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-invalid-solid",
                $"{Listed(invalidSolids)} in {fileName} {(invalidSolids.Count == 1 ? "isn't a valid solid" : "aren't valid solids")} as read: a cut, a fillet or a hole on {(invalidSolids.Count == 1 ? "it" : "them")} may fail, and {(invalidSolids.Count == 1 ? "its" : "their")} volume may be wrong.",
                "Check it in FreeCAD (Part, Check geometry), repair it, and save again."));
        }

        if (unbounded.Count > 0)
        {
            notes.Add(new FreeCadNote(Boxes.Code,
                $"{Listed(unbounded)} in {fileName} {(unbounded.Count == 1 ? "comes" : "come")} in, but Kerf can't bound {(unbounded.Count == 1 ? "it" : "them")} (no finite box is known to hold {(unbounded.Count == 1 ? "it" : "them")}), so {(unbounded.Count == 1 ? "its size and where it lies aren't" : "their sizes and where they lie aren't")} known.",
                Boxes.TryThis));
        }

        if (coloured.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-colours",
                $"The colours of {Listed(coloured)} in {fileName} are left out: Swarf colours bodies by its own palette."));
        }

        if (bodies.Count == 0)
        {
            var why = notes.Count == 0 ? "" : " " + string.Join(" ", notes.Select(n => n.Words));
            throw new Refused("swarf.import-freecad-no-solid", $"{fileName} shows no solid Swarf can import.{why}",
                notes.FirstOrDefault()?.Try is { Length: > 0 } first ? first : "Open it in FreeCAD, show the solids you want (Space), recompute (Ctrl+R) and save.");
        }

        if (renamed.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-name-changed", ImportNames.SaidWords(fileName, renamed)));
        }

        var summary = $"{fileName}{(program is null ? "" : $", saved by FreeCAD {program}")}, in millimetres: {bodies.Count} {(bodies.Count == 1 ? "solid" : "solids")}";
        if (intermediate > 0)
        {
            summary += $"; {intermediate} hidden {(intermediate == 1 ? "shape" : "shapes")} that others use (a tool, a profile, a step or a reference) left out";
        }

        return new FreeCadRead(bodies, notes, summary);
    }

    /// <summary>A FreeCAD placement (Px, Py, Pz, then its rotation as a quaternion x, y, z, w) as Kerf's transformation;
    /// null where it isn't one (not numbers, or a rotation of no length).</summary>
    public static global::Kerf.Geometry.Transform3D? FreeCadPlacement(double[] p)
    {
        if (p.Length != 7 || !p.All(double.IsFinite))
        {
            return null;
        }

        var (x, y, z, w) = (p[3], p[4], p[5], p[6]);
        var length = System.Math.Sqrt((x * x) + (y * y) + (z * z) + (w * w));
        if (!(length > 1e-12))
        {
            return null;
        }

        (x, y, z, w) = (x / length, y / length, z / length, w / length);
        return global::Kerf.Geometry.Transform3D.Values(
            1 - (2 * ((y * y) + (z * z))), 2 * ((x * y) - (z * w)), 2 * ((x * z) + (y * w)), p[0],
            2 * ((x * y) + (z * w)), 1 - (2 * ((x * x) + (z * z))), 2 * ((y * z) - (x * w)), p[1],
            2 * ((x * z) - (y * w)), 2 * ((y * z) + (x * w)), 1 - (2 * ((x * x) + (y * y))), p[2]);
    }
    // </exported>
}
