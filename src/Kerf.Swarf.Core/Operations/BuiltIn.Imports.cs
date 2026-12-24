using Kerf.Modeling;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Imports (the roadmap's phase 3 "Import"; D19 of docs/format-4.md): a STEP file's or a BREP's solids, an STL's, a 3MF's or a glTF's mesh, an SVG's or a
/// DXF's curves as a sketch, and a sound mesh made a solid. Each import is a source, as a Box is: it takes a file, by path
/// or in the document (<see cref="FileValue"/>), which the evaluator is given with its content, never reading a disk
/// itself, and the cache parses once per content. A file that is missing is the node's error; one that changed since it
/// was brought in is read, and warns, until the maker takes the new one.
/// </summary>
public static partial class BuiltIn
{
    public const string ImportStepId = "import.step";
    public const string ImportMeshId = "import.mesh";
    public const string ImportDrawingId = "import.drawing";
    public const string ImportFreeCadId = "import.freecad";
    public const string ImportBrepId = "import.brep";
    public const string MeshSolidId = "mesh.solid";

    private const string ImportCategory = "Import";

    private static IEnumerable<Operation> ImportOperations() => [ImportStep(), ImportFreeCad(), ImportBrep(), ImportMesh(), ImportDrawing(), MeshSolid(), ImportImage()];

    public const string ImportImageId = "import.image";

    /// <summary>How wide a reference image is shown before it is scaled: stated, and said with it, so the maker knows it is
    /// a size Swarf gave it and not the picture's own.</summary>
    public const double UnscaledWidth = 100;

    /// <summary>The keys of a reference image's Scale.</summary>
    public const string ScaleUnscaled = "unscaled", ScaleByPoints = "points", ScaleByWidth = "width";

    private static Parameter PicturePixel(string name, string display, double @default, string documentation) =>
        new(name, display, ValueKind.Number)
        {
            Dimension = Dimension.None, Default = new NumberValue(@default, Dimension.None), OnlyWhen = new UsedWhen("scale", [ScaleByPoints]),
            Documentation = documentation,
        };

    private static Operation ImportImage() => new()
    {
        Id = ImportImageId, DisplayName = "Reference image", Category = ImportCategory, Icon = "file-plus", NameStem = "picture",
        Documentation = "A picture (PNG or JPEG) laid on a plane to draw over: a photograph of a part, a scan of a drawing. Scale it by two points: " +
                        "pick two points on it whose true distance you know, and type the distance. It is never part of the model: not a solid, " +
                        "not exported, not printed, not picked; the view shows it, and under a sketch on its plane, so you can draw over it.",
        Parameters =
        [
            FileInput("a picture, PNG (.png) or JPEG (.jpg, .jpeg)"),
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane it lies on, as a Sketch's: XY, XZ or YZ, moved along its normal if need be, a plane node, or one flat face. " +
                                "Its top is along the plane's Y and its right along its X.",
                PassesWarnings = true,
            },
            SignedLength("x", "Centre X", 0) with { Documentation = "Where its middle is along its plane's X." },
            SignedLength("y", "Centre Y", 0) with { Documentation = "Where its middle is along its plane's Y." },
            new Parameter("turn", "Turn", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle), Minimum = -360, Maximum = 360,
                Documentation = "How far it is turned about its middle, anticlockwise seen from the plane's normal: to line a photograph up.",
            },
            ChoiceOf("scale", "Scale", [new(ScaleUnscaled, "Not yet scaled"), new(ScaleByPoints, "By two points"), new(ScaleByWidth, "By its width")], ScaleUnscaled) with
            {
                Documentation = $"How its size is known. Not yet scaled: shown {UnscaledWidth:0} mm wide, and said, until you scale it. By two points: two points " +
                                "on it (in its own pixels, from its top left) and the true distance between them. By its width: a width you type.",
            },
            PicturePixel("from-x", "First point X", 0, "The first point's place across the picture, in its pixels from its left edge."),
            PicturePixel("from-y", "First point Y", 0, "The first point's place down the picture, in its pixels from its top edge."),
            PicturePixel("to-x", "Second point X", 100, "The second point's place across the picture, in its pixels from its left edge."),
            PicturePixel("to-y", "Second point Y", 0, "The second point's place down the picture, in its pixels from its top edge."),
            Length("distance", "Distance", 100) with
            {
                // No default: a distance nobody typed is never a scale. Until it is given, the picture is not yet scaled.
                Default = null,
                Optional = true,
                OnlyWhen = new UsedWhen("scale", [ScaleByPoints]),
                Documentation = "The true distance between the two points: the picture is scaled so they lie that far apart. Until it is typed, the " +
                                "picture is shown at the size it would have unscaled, and says the distance is wanted.",
            },
            Length("width", "Width", UnscaledWidth) with
            {
                OnlyWhen = new UsedWhen("scale", [ScaleByWidth]),
                Documentation = "How wide the picture is on its plane.",
            },
            new Parameter("opacity", "Opacity", ValueKind.Number)
            {
                Dimension = Dimension.None, Default = new NumberValue(0.5, Dimension.None), Minimum = 0, Maximum = 1,
                Documentation = "How solid it is drawn: 1 solid, 0 not at all; a half lets the model and the sketch show through it.",
            },
        ],
        Output = ValueKind.Picture,
        HandsNothingOn = true,
        Chain = Chain.None,
        Evaluate = i => Imported(i, ImportImageId, (file, bytes) => Picture(i, file, bytes)),
        Export = _ => throw new Export.ExportException(Export.ExportException.Unwritten, "A reference image is never part of the model's code."),
    };

    /// <summary>A reference image's picture, laid on its plane at its size; or why it can't be.</summary>
    private static Value Picture(Inputs i, FileValue file, ReadOnlyMemory<byte> bytes)
    {
        int width, height, orientation;
        bool animated;
        try
        {
            (_, width, height) = PictureHeader.Read(bytes.Span, file.Name);
            (orientation, animated) = PictureHeader.Details(bytes.Span);
        }
        catch (ImportException e)
        {
            return new ErrorValue(e.Code, e.Carrying.Words) { Try = e.Carrying.Try };
        }

        // Its size, and its points, as it is shown upright (its EXIF orientation applied): what a paint program shows.
        (width, height) = PictureHeader.Upright(width, height, orientation);
        var plane = (PlaneValue)i["plane"];
        var warnings = new List<Notice>(plane.Warnings);
        if (animated)
        {
            warnings.Add(new Notice("swarf.image-animated", $"{file.Name} is an animated picture: only its first frame is drawn."));
        }
        double perPixel;
        var scale = i.Choice("scale");
        switch (scale)
        {
            case ScaleByPoints:
                var (a, b) = ((i.Number("from-x"), i.Number("from-y")), (i.Number("to-x"), i.Number("to-y")));
                foreach (var (x, y) in new[] { a, b })
                {
                    if (x < 0 || y < 0 || x > width || y > height)
                    {
                        return new ErrorValue("swarf.image-point-outside",
                            System.FormattableString.Invariant($"The point ({NumberValue.Format(x)}, {NumberValue.Format(y)}) isn't on {file.Name}, which is {width} × {height} pixels."))
                        {
                            Try = "Pick the two points on the picture again (Scale reference image by two points), or type points within it.",
                        };
                    }
                }

                var apart = Math.Sqrt(((b.Item1 - a.Item1) * (b.Item1 - a.Item1)) + ((b.Item2 - a.Item2) * (b.Item2 - a.Item2)));
                if (apart < 1)
                {
                    return new ErrorValue("swarf.image-points-same", $"The two points on {file.Name} are less than a pixel apart, so they can't scale it.")
                    {
                        Try = "Pick two points far apart whose true distance you know: the further apart, the truer the scale.",
                    };
                }

                if (!i.All.Any(kv => kv.Key == "distance"))
                {
                    // The points picked, the distance not yet given: not scaled, said, never a distance nobody typed.
                    perPixel = UnscaledWidth / width;
                    warnings.Add(new Notice("swarf.image-unscaled",
                        $"{file.Name} isn't scaled yet: its two points are picked, and the true distance between them is wanted. It is shown {InWords.Figure(UnscaledWidth, $"{UnscaledWidth:0}")} mm wide meanwhile, a size Swarf gave it.")
                    {
                        Try = "Type the true distance between the two points in Distance.",
                    });
                    return Placed(i, file, bytes, width, height, plane, perPixel, scaled: false, warnings);
                }

                perPixel = i.Number("distance") / apart;
                break;
            case ScaleByWidth:
                perPixel = i.Number("width") / width;
                break;
            default:
                perPixel = UnscaledWidth / width;
                warnings.Add(new Notice("swarf.image-unscaled",
                    $"{file.Name} isn't scaled yet: it is shown {InWords.Figure(UnscaledWidth, $"{UnscaledWidth:0}")} mm wide, a size Swarf gave it, not its own.")
                {
                    Try = "Scale it by two points (Scale reference image by two points, in the palette or the inspector): pick two points whose true distance you know, and type it. Or choose By its width and type that.",
                });
                break;
        }

        return Placed(i, file, bytes, width, height, plane, perPixel, scaled: scale != ScaleUnscaled, warnings);
    }

    private static PictureValue Placed(Inputs i, FileValue file, ReadOnlyMemory<byte> bytes, int width, int height, PlaneValue plane, double perPixel, bool scaled, List<Notice> warnings) =>
        new(file.Name, bytes, file.Hash, width, height, plane.Plane)
        {
            Centre = (i.Number("x"), i.Number("y")),
            Turn = i.Number("turn"),
            MillimetresPerPixel = perPixel,
            Opacity = i.Number("opacity"),
            Scaled = scaled,
            Orientation = PictureHeader.Details(bytes.Span).Orientation,
            Warnings = warnings,
        };

    private static Parameter FileInput(string kinds) => new("file", "File", ValueKind.File)
    {
        Documentation = $"The file: {kinds}. Kept by its path beside the document (with what it held when brought in, so a change to it is said), " +
                        "or in the document itself, which lets the document travel alone (the browser keeps every file so).",
        WhenMissing = "Import… in the palette or the File menu, or drop the file on the window",
    };

    private static Operation ImportStep() => new()
    {
        Id = ImportStepId, DisplayName = "Import STEP", Category = ImportCategory, Icon = "file-plus", NameStem = "imported",
        Documentation = "A STEP file's solids, as a solid like any other: moved, cut, joined, filleted, measured and exported. Several solids are " +
                        "bodies, named as the file names them. Its unit is the file's, converted to millimetres. Anything that isn't a solid " +
                        "(surfaces, curves) is left out and said; an assembly's parts come in where it places them.",
        Parameters = [FileInput("a STEP file (.step, .stp)")],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => Imported(i, ImportStepId, (file, bytes) => StepImport.Read(file, bytes, Kerf.Cancellation.Current)),
        Export = e => $"ImportedStep({e["file"]}, {Results.String((e.Literal("file") as FileValue)?.Name ?? "the STEP file")})",
    };

    private static Operation ImportFreeCad() => new()
    {
        Id = ImportFreeCadId, DisplayName = "Import FreeCAD", Category = ImportCategory, Icon = "file-plus", NameStem = "imported",
        Documentation = "A FreeCAD document's final shapes, as solids: each solid FreeCAD shows (a Body's result, a Part workbench shape) is a body, " +
                        "named by its label, with no history (no sketches, features or expressions). Hidden shapes, links, and what isn't a " +
                        "solid are left out and said by name, as is a shape FreeCAD never worked out or failed to. Its lengths are millimetres, " +
                        "as FreeCAD's always are; an App::Part's placement is applied.",
        Parameters = [FileInput("a FreeCAD document (.FCStd)")],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => Imported(i, ImportFreeCadId, (file, bytes) => FreeCadImport.Read(file, bytes, Kerf.Cancellation.Current)),
        Export = e => $"ImportedFreeCad({e["file"]}, {Results.String((e.Literal("file") as FileValue)?.Name ?? "the FreeCAD document")})",
    };

    private static Operation ImportBrep() => new()
    {
        Id = ImportBrepId, DisplayName = "Import BREP", Category = ImportCategory, Icon = "file-plus", NameStem = "imported",
        Documentation = "The solids of a BREP file, Open CASCADE's own text format (from FreeCAD, build123d or CadQuery), as a solid like any other. " +
                        "Several solids are bodies, without names, as the format holds none. It says no unit either, so its numbers are taken as " +
                        "millimetres and the size is said. Anything that isn't a solid (surfaces, curves) is left out and said. A STEP file says " +
                        "its unit and names, so is the better choice where the program writes both.",
        Parameters = [FileInput("a text BREP file (.brep, .brp)")],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => Imported(i, ImportBrepId, (file, bytes) => BrepImport.Read(file, bytes, Kerf.Cancellation.Current)),
        Export = e => $"ImportedBrep({e["file"]}, {Results.String((e.Literal("file") as FileValue)?.Name ?? "the BREP file")})",
    };

    private static Parameter MeshUnit() =>
        ChoiceOf("unit", "Unit", [.. MeshImport.Units.Select(u => new ChoiceOption(u.Key, u.Name))], "mm") with
        {
            // No default: an STL says no unit, so one not given is read as millimetres and warned of, and one given (Import…
            // asks every time, C28) is the maker's, Millimetres included, and not warned of. A file can tell the two apart.
            Default = null,
            Optional = true,
            NotGiven = "not given: millimetres, warned",
            Documentation = "The unit an STL's numbers are in. STL says none, so Import… asks every time; not given (an import where no one " +
                            "could be asked, without units), it is read as millimetres and warned of. A unit given is taken as the maker's " +
                            "and nothing warns of it, so whoever gives one asks the maker and never guesses it from the part's size. A 3MF " +
                            "says its own unit, which is used, and a glTF is always in metres.",
        };

    private static Operation ImportMesh() => new()
    {
        Id = ImportMeshId, DisplayName = "Import mesh", Category = ImportCategory, Icon = "file-plus", NameStem = "mesh",
        Documentation = "An STL, 3MF or glTF file's triangles, as a mesh: shown, measured and placed, with a report of its health (closed or with holes, " +
                        "inside out, crossing itself, its volume). A 3MF's meshes are its bodies, named as the file names them, placed by its build " +
                        "and in its own unit, converted to millimetres; its colours, materials and slicer settings are left out and said. A glTF's (.glb) are its scene's, named likewise, " +
                        "turned Z up and converted from metres. A closed mesh is cut, joined, drilled and patterned as the solid it bounds, " +
                        "and Mesh to solid makes that solid a node of its own.",
        Parameters = [FileInput("an STL file (.stl), binary or text, a 3MF file (.3mf), or a glTF (.glb, or a .gltf that holds its own data)"), MeshUnit()],
        Output = ValueKind.Mesh,
        Chain = Chain.None,
        Evaluate = i => Imported(i, ImportMeshId, (file, bytes) =>
            MeshImport.Read(file, bytes, i.All.Any(kv => kv.Key == "unit") ? i.Choice("unit") : null, Kerf.Cancellation.Current)),
        // The unit as the node has it: given, written in (a driven one is a literal in each of its cases); not given, left
        // out, so the program reads millimetres and keeps the same warning as it runs, as the node does.
        Export = e => e.Literal("file") is FileValue { Name: var name } file && MeshImport.HoldsBodies(name)
            ? BodiesCode(file)
            : e.Literal("unit") is ChoiceValue { Choice: var unit }
                ? $"ImportedStl({e["file"]}, units: {Results.String(unit)}, name: {Results.String((e.Literal("file") as FileValue)?.Name ?? "the STL")})"
                : $"ImportedStl({e["file"]}, name: {Results.String((e.Literal("file") as FileValue)?.Name ?? "the STL")})",
    };

    /// <summary>
    /// The C# of a 3MF's or a glTF's mesh: each body's own triangles as the file gave them, every transform applied and in millimetres
    /// (its points' positions as doubles, written as their very bits, and three point numbers a triangle), so the program
    /// makes its points one by the rule the node does (MeshCheck.Weld) and judges and sews the same arrays; and, only to
    /// show it, Kerf's face of the triangles, written in as a binary STL for Kerf's reader (Kerf reads no 3MF). The program
    /// needs no reader of Swarf's, and never reads the file's path.
    /// </summary>
    private static string BodiesCode(FileValue file)
    {
        if (file.Content is not { } bytes)
        {
            throw new Export.ExportException(Export.ExportException.Unwritten, $"The mesh {file.Name} can't be exported: its file couldn't be read, so its triangles aren't known.");
        }

        // Refused as the node refuses it, with its code, so the code and the graph agree on why.
        var made = MeshImport.Read(file, bytes, "mm", CancellationToken.None);
        if (made is not MeshValue mesh)
        {
            var refused = made as ErrorValue;
            throw new Export.ExportException(refused?.Code ?? Export.ExportException.Unwritten, $"The mesh {file.Name} can't be exported: {refused?.Carrying.Message ?? "its triangles aren't known."}");
        }

        // The bodies as read, before their points are made one: the program does that itself, by the same code.
        var read = MeshImport.BodiesOf(file, bytes);
        static byte[] Doubles(double[] xs)
        {
            var b = new byte[8 * xs.Length];
            for (var i = 0; i < xs.Length; i++)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(8 * i), xs[i]);
            }

            return b;
        }

        static byte[] Ints(int[] xs)
        {
            var b = new byte[4 * xs.Length];
            for (var i = 0; i < xs.Length; i++)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4 * i), xs[i]);
            }

            return b;
        }

        var stl = MeshImport.Stl(mesh.Mesh);
        return $"/* the triangles Swarf read from {Export.CodeText.Comment(file.Name)}: to show, as STL; each body's, as read */ SwarfMesh.Of(Warned.Kept(Importers.ImportStl(new System.IO.MemoryStream({Base64Code(stl)}), Kerf.Exchange.LengthUnit.Millimeter)).Value.SingleFace(),\n        " +
               $"new[] {{ {string.Join(", ", read.Select(b => Base64Code(Doubles(b.Mesh.Positions))))} }},\n        new[] {{ {string.Join(", ", read.Select(b => Base64Code(Ints(b.Mesh.Corners))))} }}, {Results.String(file.Name)},\n        new[] {{ {string.Join(", ", mesh.Bodies.Select(b => Results.String(b.Name)))} }})";
    }

    private static Operation ImportDrawing() => new()
    {
        Id = ImportDrawingId, DisplayName = "Import drawing", Category = ImportCategory, Icon = "file-text", NameStem = "drawing",
        Documentation = "An SVG or DXF file's curves as a sketch, at true size, on a plane: what an SVG fills is its faces, and a shape with no " +
                        "fill a construction line beside them; a file that fills nothing (a DXF, a laser's SVG) has its closed paths as faces, a " +
                        "path inside another a hole, as a laser cuts it. Open paths are open curves, each curve the kind it is (lines, arcs, " +
                        "ellipses, Béziers, splines). Extrude it like any sketch. It follows its file; text, images, hatches and the like are left " +
                        "out and said.",
        Parameters =
        [
            FileInput("an SVG (.svg) or DXF (.dxf) file"),
            ChoiceOf("unit", "Unit", [.. DxfReader.UnitChoices.Select(u => new ChoiceOption(u.Key, u.Name))], "file") with
            {
                Tucked = true,
                Documentation = "The unit a DXF's numbers are in, where it doesn't say ($INSUNITS) or says wrongly: as the file says, unless you choose. " +
                                "An SVG always says its own size.",
            },
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane it is drawn on, as a Sketch's: XY, XZ or YZ, moved along its normal if need be, a plane node, or one flat face.",
                PassesWarnings = true,
            },
            ChoiceOf("faces", "Faces from", [new(FacesAutomatic, "Automatic"), new(FacesFilled, "What is filled"), new(FacesOutlines, "Every closed path")], FacesAutomatic) with
            {
                Tucked = true,
                Documentation = "What its faces are made from. Automatic: what the file fills, where it fills anything (a shape with no fill is then a " +
                                "construction line, as a cut line round an engraving is), else its closed paths, nesting as a cutter reads them. What " +
                                "is filled: only that. Every closed path: each one, filled or not, nesting even-odd.",
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.None,
        Evaluate = i => Imported(i, ImportDrawingId, (file, bytes) =>
        {
            var (drawing, problem) = Drawn(file, bytes, i.Choice("unit"), Kerf.Cancellation.Current);
            if (problem is not null)
            {
                return problem;
            }

            var built = DrawingSketch.Build(drawing!, file.Name, Kerf.Cancellation.Current, FacesFromKey(i.Choice("faces")));
            return built is SketchValue sketch ? OnPlane(sketch, (PlaneValue)i["plane"]) : built;
        }),
        Export = e => OnPlane(e, DrawingCode(e.Literal("file") as FileValue, (e.Literal("unit") as ChoiceValue)?.Choice ?? "file",
                                             FacesFromKey((e.Literal("faces") as ChoiceValue)?.Choice ?? FacesAutomatic))),
    };

    private static Operation MeshSolid() => new()
    {
        Id = MeshSolidId, DisplayName = "Mesh to solid", Category = ImportCategory, Icon = "box", NameStem = "solid",
        Documentation = "The solid a closed mesh bounds, as a node of its own: each piece a solid, a piece facing in the cavity of the one round it, " +
                        "triangles in one plane made one face. Kerf checks the triangles exactly; a mesh with holes, crossing itself or " +
                        "otherwise bounding no solid is refused, saying why, and triangles facing the wrong way are turned round and said. A mesh " +
                        "is taken as its solid wherever it is cut, joined or copied anyway: this is for when you want the solid itself. The solid " +
                        "is exact to the mesh, so its curved surfaces stay facets.",
        Parameters =
        [
            new Parameter("mesh", "Mesh", ValueKind.Mesh) { Documentation = "The mesh: an Import mesh node.", Verb = "make a solid of" },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("mesh", carriesOn: null),
        Evaluate = i => MeshTaken.Of((MeshValue)i["mesh"], null, null),
        Export = e => $"MeshSolid({e["mesh"]})",
    };

    /// <summary>
    /// An Import drawing node's drawing, read from its file as the node reads it, with the Faces from it was made with
    /// (for Make editable, <see cref="EditableDrawing"/>); or why it can't be: not an Import drawing, its file not read, or
    /// not readable as its kind.
    /// </summary>
    internal static (DrawingData? Drawing, DrawingSketch.FacesFrom FacesFrom, ErrorValue? Problem) DrawingOf(Graphs.Node node, CancellationToken cancellationToken)
    {
        var facesFrom = FacesFromKey((node.Arguments.GetValueOrDefault("faces") as Graphs.Literal)?.Value is ChoiceValue c ? c.Choice : FacesAutomatic);
        if (node.Operation != ImportDrawingId || node.Arguments.GetValueOrDefault("file") is not Graphs.Literal { Value: FileValue file })
        {
            return (null, facesFrom, new ErrorValue("swarf.editable-not-a-drawing", "Only an imported drawing (an SVG or a DXF) is made editable."));
        }

        if (file.Content is not { } bytes)
        {
            return (null, facesFrom, new ErrorValue("swarf.import-file-not-read", $"{file.Name} hasn't been read ({file.Read?.Problem ?? "nothing has read it"}), so its curves aren't known."));
        }

        var unit = (node.Arguments.GetValueOrDefault("unit") as Graphs.Literal)?.Value is ChoiceValue u ? u.Choice : "file";
        var (drawing, problem) = Drawn(file, bytes, unit, cancellationToken);
        return (drawing, facesFrom, problem);
    }

    /// <summary>A drawing of an SVG or DXF file, by its name's extension; or why it can't be read.</summary>
    private static (DrawingData? DrawingData, ErrorValue? Problem) Drawn(FileValue file, ReadOnlyMemory<byte> bytes, string unit, CancellationToken cancellationToken)
    {
        try
        {
            if (file.Name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            {
                var drawing = SvgReader.Read(bytes, cancellationToken);
                if (unit != "file")
                {
                    drawing.Notes.Add(new Notice("swarf.import-svg-unit-ignored",
                        $"An SVG says its own size, so the Unit chosen ({DxfReader.UnitChoices.First(u => u.Key == unit).Name}) isn't used; it was read in {drawing.Unit}.")
                    {
                        Try = "Choose \"As the file says\", or Scale the drawing.",
                    });
                }

                return (drawing, null);
            }

            return (DxfReader.Read(bytes, unit, cancellationToken), null);
        }
        catch (ImportException e)
        {
            return (null, new ErrorValue(e.Code, $"{file.Name}: {e.Carrying.Words}") { Try = e.Carrying.Try });
        }
    }

    /// <summary>
    /// An import's work, given its file's content: or the file's own error (missing, not read, of the wrong kind), and the
    /// warning that it changed since it was brought in, on whatever the work gives.
    /// </summary>
    private static Value Imported(Inputs i, string operation, Func<FileValue, ReadOnlyMemory<byte>, Value> work)
    {
        var file = (FileValue)i["file"];
        if (ImportFiles.OperationFor(file.Name) is { } wanted && wanted != operation)
        {
            return new ErrorValue("swarf.import-wrong-kind", $"{file.Name} isn't a kind of file this node imports.")
            {
                Try = $"Use {Registry.Default.Find(wanted)?.DisplayName ?? wanted} for it: Import… chooses the right one by the file's kind.",
            };
        }

        if (file.Content is not { } bytes)
        {
            if (file.Read is { Outside: not null, Problem: { } outside })
            {
                // Not read only because it is outside the document's folder (C28): the maker's choice, offered.
                return new ErrorValue("swarf.import-file-outside", outside)
                {
                    Try = "If you chose this file, Read it (the button in the inspector): Swarf then reads it for this document on this computer from now on.",
                };
            }

            return file.Read is { Problem: { } problem }
                ? new ErrorValue("swarf.import-file-missing", $"{file.Name} can't be read: {problem}")
                {
                    Try = "Put the file back where it was, or choose it again in the inspector (Choose file…); keeping it in the document lets it travel with it.",
                }
                : new ErrorValue("swarf.import-file-not-read", $"{file.Name} is kept by its path ({file.Path}), and nothing has read it: opened this way, the document's files aren't.")
                {
                    Try = "Open the document in Swarf, or with swarf on the command line, which read its files from beside it.",
                };
        }

        var made = work(file, bytes);
        if (file.Changed && made is not ErrorValue)
        {
            var changed = new Notice("swarf.import-file-changed",
                $"{file.Name} has changed since it was brought in ({FileValue.Bytes(file.Size)} then, {FileValue.Bytes(bytes.Length)} now): what is shown is the file as it is now.")
            {
                Try = "Take the new file (the button in the inspector) to make it the one this document expects, or put the old file back.",
            };
            return made with { Warnings = [changed, .. made.Warnings] };
        }

        return made;
    }

    // ----- The C# export (C9): a file's content is read where the program runs, by its path, or written into it.

    /// <summary>A file's content as C#: an embedded file's bytes written in as base64; one kept by path read from it as it
    /// is kept, a relative path from the folder the program runs in (the document's, where it is exported beside it).</summary>
    public static string FileCode(FileValue file)
    {
        if (file.Embedded is { } bytes)
        {
            return Base64Code(bytes.Span);
        }

        // Only a file Swarf has read by its rule (C28) is named in the code: one it hasn't read is never written there.
        if (file.Read is not { Bytes: not null } || file.Path is not { } path)
        {
            throw new Export.ExportException(Export.ExportException.Unwritten, $"{file.Name} hasn't been read ({file.Read?.Problem ?? "nothing has read it"}), so the code can't name it. Read it, or keep it in the document, and export again.");
        }

        return $"System.IO.File.ReadAllBytes({Results.String(path)} /* a file on the machine this was exported from: {Export.CodeText.Comment(path)} */)";
    }

    /// <summary>Bytes written into the program as base64, in lines of 100 characters, so a 2 MB file isn't one line of 2.8
    /// million.</summary>
    private static string Base64Code(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return "Array.Empty<byte>()"; // an empty file, which the program refuses as the node does
        }

        var lines = new List<string>();
        var all = Convert.ToBase64String(bytes);
        for (var i = 0; i < all.Length; i += 100)
        {
            lines.Add(Results.String(all.Substring(i, Math.Min(100, all.Length - i))));
        }

        return $"Convert.FromBase64String(string.Concat(new[]\n        {{\n            {string.Join(",\n            ", lines)},\n        }}))";
    }

    /// <summary>What the C# of a graph reads from the machine it was exported on (its files kept by path), said with the
    /// export (C28), or null where it reads nothing.</summary>
    public static string? FilesNamed(Graphs.Graph graph)
    {
        // A 3MF's or a glTF's triangles and a reference image are written into the code, or left out of it: neither reads its path.
        var paths = Imports.ImportFiles.Files(graph).Where(f => f.File.Path is not null && !f.Node.Suppressed && ReadInCode(f.Node, f.File)).Select(f => f.File.Path!).Distinct(StringComparer.Ordinal).ToList();
        return paths.Count == 0 ? null
            : $"The code reads {(paths.Count == 1 ? "a file" : $"{paths.Count} files")} from this computer by {(paths.Count == 1 ? "its path" : "their paths")} " +
              $"({string.Join(", ", paths)}), relative to the folder the program runs in where {(paths.Count == 1 ? "it is" : "they are")} relative: run it there, or keep the file in the document to write it into the code.";
    }

    private static bool ReadInCode(Graphs.Node node, FileValue file) =>
        node.Operation != ImportImageId && !(node.Operation == ImportMeshId && MeshImport.HoldsBodies(file.Name));

    /// <summary>The C# a drawing makes: its curves as Kerf calls, read now from the file's content, so the program needs no
    /// reader of its own and builds the sketch the node gives.</summary>
    private const string FacesAutomatic = "automatic";
    private const string FacesFilled = "filled";
    private const string FacesOutlines = "paths";

    private static DrawingSketch.FacesFrom FacesFromKey(string key) => key switch
    {
        FacesFilled => DrawingSketch.FacesFrom.Filled,
        FacesOutlines => DrawingSketch.FacesFrom.Outlines,
        _ => DrawingSketch.FacesFrom.Automatic,
    };

    private static string DrawingCode(FileValue? file, string unit, DrawingSketch.FacesFrom facesFrom)
    {
        if (file?.Content is not { } bytes)
        {
            throw new Export.ExportException(Export.ExportException.Unwritten, $"The drawing {file?.Name} can't be exported: its file couldn't be read, so its curves aren't known.");
        }

        var (drawing, problem) = Drawn(file, bytes, unit, CancellationToken.None);
        return problem is not null ? throw new Export.ExportException(problem.Code, $"The drawing {file.Name} can't be exported: {problem.Carrying.Message}") : DrawingSketch.CSharp(drawing!, facesFrom);
    }

    /// <summary>
    /// A mesh as the exported C# holds it (D19): Kerf's face of its triangles, and how many triangles each body has, in
    /// order (null: one body, an STL's), so Mesh to solid makes each body from its own triangles, as the graph does, never
    /// finding bodies again from points that touch. Moved and turned as a shape is.
    /// </summary>
    public const string MeshExportedType = """

        /// <summary>A mesh: Kerf's face of its triangles, to show; and each body's own triangles (a 3MF's: its points'
        /// positions, and three point numbers a triangle, its points at one place made one as Swarf makes them), or null for
        /// an STL's one body, which is the face's own; and the name of its file, to say where it is taken as a solid.</summary>
        public sealed record SwarfMesh(Face Face, double[][]? Points, int[][]? Corners, string? File = null, string[]? Names = null)
        {
            /// <summary>A 3MF's mesh, from its bodies' numbers as Swarf read them (little-endian doubles and ints).</summary>
            public static SwarfMesh Of(Face face, byte[][] points, byte[][] corners, string? file = null, string[]? names = null)
            {
                var p = new double[points.Length][];
                var t = new int[corners.Length][];
                for (var b = 0; b < points.Length; b++)
                {
                    var xs = new double[points[b].Length / 8];
                    for (var i = 0; i < xs.Length; i++)
                    {
                        xs[i] = System.Buffers.Binary.BinaryPrimitives.ReadDoubleLittleEndian(points[b].AsSpan(8 * i));
                    }

                    var ns = new int[corners[b].Length / 4];
                    for (var i = 0; i < ns.Length; i++)
                    {
                        ns[i] = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(corners[b].AsSpan(4 * i));
                    }

                    (p[b], t[b]) = MeshCheck.Weld(xs, ns);
                }

                return new SwarfMesh(face, p, t, file, names);
            }

            // Moved as Swarf's Move moves a mesh, its bodies' points by the same sums (only a Move makes a Placement here).
            public static SwarfMesh operator *(Placement location, SwarfMesh mesh) =>
                mesh.Points is null ? new(location * mesh.Face, null, null, mesh.File)
                : location.Frame is var turned && (turned.XDirection.X != 1 || turned.ZDirection.Z != 1) ? throw new Refused("swarf.mesh-placing", "A mesh's bodies are only moved by a vector here, and this placing also turns them.")
                : new(location * mesh.Face, mesh.Points.Select(p => MeshCheck.Moved(p, location.Origin.X, location.Origin.Y, location.Origin.Z)).ToArray(), mesh.Corners, mesh.File, mesh.Names);

            public SwarfMesh Rotated(Axis3D axis, Angle angle) =>
                new(Face.Rotated(axis, angle), Points?.Select(p => MeshCheck.Turned(p, axis.Origin.X, axis.Origin.Y, axis.Origin.Z, axis.Direction.X, axis.Direction.Y, axis.Direction.Z, angle.Degrees)).ToArray(), Corners, File, Names);
        }

    """;

    /// <summary>The C# helpers an import's export calls, written only where it calls one.</summary>
    public const string ImportsExportedCode = """

            /// <summary>
            /// An STL file's triangles as a mesh (Swarf's Import mesh), in the unit given: mm, cm, m or in. STL says none, so
            /// without one it is read as millimetres, and Swarf's warning is kept in Swarf's words, with the file's name and
            /// its size as read. Kerf scales the numbers as it reads them, so the mesh's precision is worked out from the
            /// numbers in millimetres, as Swarf's are.
            /// </summary>
            private static SwarfMesh ImportedStl(byte[] file, string? units = null, string name = "the STL")
            {
                var unit = units switch
                {
                    null or "mm" => Kerf.Exchange.LengthUnit.Millimeter,
                    "cm" => Kerf.Exchange.LengthUnit.Centimeter,
                    "m" => Kerf.Exchange.LengthUnit.Meter,
                    "in" => Kerf.Exchange.LengthUnit.Inch,
                    _ => throw new Refused("swarf.mesh-unit-unknown", $"An STL's units are mm, cm, m or in, not \"{units}\"."),
                };
                var face = Warned.Kept(Importers.ImportStl(new System.IO.MemoryStream(file), unit)).Value.SingleFace();
                if (units is null)
                {
                    // Its size as Swarf says it: the extent of its triangles, each axis's (its own, whatever the tolerance: Kerf
                    // gives a face read as triangles back as them).
                    var shown = ((Kerf.Topology.Shape)face).Triangulate(0.1);
                    Warned.KeepOnce(shown.Warnings);
                    var (lo, hi) = (new[] { double.MaxValue, double.MaxValue, double.MaxValue }, new[] { double.MinValue, double.MinValue, double.MinValue });
                    foreach (var f in shown.Faces)
                    {
                        var p = f.NodePositions.ToArray();
                        for (var i = 0; i < p.Length; i++)
                        {
                            (lo[i % 3], hi[i % 3]) = (Math.Min(lo[i % 3], p[i]), Math.Max(hi[i % 3], p[i]));
                        }
                    }

                    Warned.Add("swarf.mesh-unit-assumed", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"STL has no unit; {name} is read as millimetres ({hi[0] - lo[0]:0.###} × {hi[1] - lo[1]:0.###} × {hi[2] - lo[2]:0.###} mm). Give `units` to be sure."));
                }

                return new SwarfMesh(face, null, null, name == "the STL" ? null : name);
            }

            /// <summary>A STEP file's solids, placed, as one part (Swarf's Import STEP): a file of none refused, and one stored
            /// inside out turned round, as the node does.</summary>
            private static Part ImportedStep(byte[] file, string name)
            {
                var read = (Shape)Warned.Kept(Importers.ImportStep(new System.IO.MemoryStream(file))).Value;
                var solids = read.Solids().Select(s => (Shape)s).ToList();
                return solids.Count > 0 ? ExactSolids.Taken(name, "swarf.import-step", "Import STEP", solids)
                    : throw new Refused("swarf.import-step-no-solid", $"{name} holds no solid{ExactSolids.Loose.Of(read).Said(" (only ", ")")}: Swarf imports a STEP file's solids.",
                        "Export it again as solids (a \"solid\" or \"body\" export, not surfaces; a surface alone, Swarf's own too, can't be read in yet, so thicken it first). A mesh is better imported as STL.");
            }

            /// <summary>A BREP file's solids as one part (Swarf's Import BREP), its numbers taken as millimetres, read by Swarf's
            /// own reader, so what the node refuses is refused here.</summary>
            private static Part ImportedBrep(byte[] file, string name) => BrepFile.Taken(file, name);

            /// <summary>A FreeCAD document's final solids as one part (Swarf's Import FreeCAD), read by Swarf's own reader, what it
            /// says kept as the node says it.</summary>
            private static Part ImportedFreeCad(byte[] file, string name)
            {
                var read = FreeCadDocument.OpenFreeCad(file, name, System.Threading.CancellationToken.None);
                foreach (var note in read.Notes)
                {
                    Warned.Add(note.Code, note.Words);
                }

                return new Part(read.Bodies.Select(b => b.Solid));
            }

            /// <summary>
            /// The solid a mesh bounds (Swarf's Mesh to solid), by Kerf, refused or warned of as the node does, by the same code
            /// and words (MeshSolids): a 3MF's bodies each its own, from its own triangles, an STL's Kerf's face.
            /// </summary>
            private static Part MeshSolid(SwarfMesh mesh) => MeshSolids.Solid(MeshShape(mesh, MeshWho(mesh, ""), null), MeshWho(mesh, ""), null);

            /// <summary>A mesh where a solid goes (a Cut's tool, a Result's target), as the solid it bounds, as the node
            /// takes it: <paramref name="node"/> names the mesh's node, <paramref name="op"/> what takes it.</summary>
            private static Part MeshAsSolid(SwarfMesh mesh, string node, string op) => MeshSolids.Solid(MeshShape(mesh, MeshWho(mesh, node), op), MeshWho(mesh, node), op);

            /// <summary>A list where solids go, each mesh in it taken as its solid, as the node takes it.</summary>
            private static ImmutableList<object> SolidsOf(ImmutableList<object> items, string node, string op) =>
                items.Select((item, n) => item is SwarfMesh mesh
                    ? (object)MeshAsSolid(mesh, node.Length == 0 ? $"item {n} (numbered from 0)" : $"item {n} of {node} (numbered from 0)", op)
                    : item).ToImmutableList();

            /// <summary>A value the program can't type before it runs (a function's input), where a solid goes: a mesh as its
            /// solid, a list with its meshes so, anything else as it is.</summary>
            private static object SolidIfMesh(object value, string node, string op) => value switch
            {
                SwarfMesh mesh => MeshAsSolid(mesh, node, op),
                ImmutableList<object> items => SolidsOf(items, node, op),
                _ => value,
            };

            // A mesh as Kerf takes it to make its solid: an STL's face, or a 3MF's bodies each a face of its own triangles.
            private static IShape MeshShape(SwarfMesh mesh, string who, string? op)
            {
                if (mesh.Points is not { } points)
                {
                    return mesh.Face;
                }

                var faces = new System.Collections.Generic.List<Shape>();
                for (var b = 0; b < points.Length; b++)
                {
                    // What Kerf says of a body's triangles is said as the node says it (MeshSolids.BodyWords).
                    var (triangles, said) = MeshSolids.Body(points[b], mesh.Corners![b]);
                    foreach (var f in MeshSolids.BodyWords(said, who, op, mesh.Names?[b] ?? $"{b + 1}"))
                    {
                        if (f.Error)
                        {
                            throw new Refused(f.Code, f.Words, f.Try ?? "") { Detail = f.Detail };
                        }

                        Warned.Add(f.Code, f.Words);
                    }

                    faces.Add(triangles!.ToFace());
                }

                return faces.Count == 1 ? faces[0] : Compound.Create(faces);
            }

            // How the node names a mesh it takes: "the mesh \"bracket\" (bracket.stl)".
            private static string MeshWho(SwarfMesh mesh, string node)
            {
                var file = mesh.File is { } f ? $" ({f})" : "";
                return node.Length == 0 ? $"the mesh{file}" : node.StartsWith("item ", StringComparison.Ordinal) ? $"{node}, the mesh{file}," : $"the mesh {node}{file}";
            }

            /// <summary>A face as Kerf made it, or mended where it isn't valid (Swarf's Import drawing).</summary>
            private static Shape Mended(Face face) => ((Shape)face).IsValid ? face : ((Shape)face).Fix();

            /// <summary>Kerf's regions of some curves, those at the places given (what a drawing paints, as Swarf worked it out).</summary>
            private static Shape DrawingRegions(Edge[] curves, int[] kept)
            {
                var faces = Warned.Kept(FindRegions(curves.Select(e => (IShape)e))).Value.Faces();
                return new Sketch(kept.Select(k => (Shape)faces[k])).Shape;
            }

            /// <summary>Faces united into one (shapes of a drawing that overlap or touch), in pairs, then pairs of those, so each
            /// union stays small; what Kerf warns of each union kept, as the node keeps it.</summary>
            private static Shape DrawingUnited(Shape[] faces)
            {
                var level = faces.Select(f => new Sketch(new[] { f })).ToList();
                while (level.Count > 1)
                {
                    level = Enumerable.Range(0, (level.Count + 1) / 2)
                        .Select(i => 2 * i + 1 < level.Count ? Warned.Kept(level[2 * i].Add(level[2 * i + 1])).Value : level[2 * i]).ToList();
                }

                return level[0].Shape;
            }

    """;
}
