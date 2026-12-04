using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// An STL file as a mesh (the roadmap's "STL as a mesh to work against, with a report of its health"): read by Kerf, binary
/// or ASCII, within limits, its coincident corners merged, in the unit the maker says (STL has none), its health worked
/// out (<see cref="MeshHealth"/>). And the explicit step from a sound mesh to a solid (<see cref="ToSolid"/>).
/// </summary>
public static class MeshImport
{
    /// <summary>The most triangles imported: ten million, about 500 MB of binary STL, far past any part a maker prints.</summary>
    public const long MaxTriangles = 10_000_000;

    /// <summary>The most triangles made into a solid: each is a face of the solid, and past this Kerf takes too long to sew
    /// them and the solid is too heavy to work with (measured in the description of the pull request that added it).</summary>
    public const int MaxToSolid = 20_000;

    /// <summary>The units a mesh may be read in, by key, with their size in millimetres and Kerf's unit.</summary>
    public static IReadOnlyList<(string Key, string Name, double Millimetres, Unit Unit)> Units { get; } =
    [
        ("mm", "Millimetres", 1, Unit.Millimeter),
        ("cm", "Centimetres", 10, Unit.Centimeter),
        ("m", "Metres", 1000, Unit.Meter),
        ("in", "Inches", 25.4, Unit.Inch),
    ];

    /// <summary>The warning that an STL's unit wasn't given, so it was read as millimetres (C28).</summary>
    public const string UnitAssumed = "swarf.mesh-unit-assumed";

    /// <summary>The units every STL import asks between, in the order offered (the owner's ruling of 2 December 2026):
    /// metres stay the inspector's and the routes' alone, as no maker's printer takes a part made in them.</summary>
    public static IReadOnlyList<string> Asked { get; } = ["mm", "in", "cm"];

    /// <summary>The sizes a maker's part is likely to be, across its largest side, in millimetres: from a small part (3 mm)
    /// to a metre. Only the guess offered first reads them; nothing is ever read in a unit nobody chose.</summary>
    public const double LikelySmallest = 3, LikelyLargest = 1000;

    /// <summary>The unit an STL import offers first, and why, in words that end a sentence; the question gives the size
    /// in every unit before it (<see cref="SizesSaid"/>), so the reason doesn't say it again.</summary>
    public sealed record UnitGuess(string Key, string Why);

    /// <summary>
    /// The unit to offer first for an STL whose largest side, its numbers read as millimetres, is <paramref name="across"/>
    /// (C28): the last unit chosen, where the part is a likely size in it; else the first of the others it is a likely size
    /// in (millimetres, inches, centimetres); else the last chosen still, said as no unit making it a usual size. Only an
    /// offer: the maker answers.
    /// </summary>
    /// <param name="across">The largest side of its box with its numbers taken as millimetres.</param>
    /// <param name="last">The unit last chosen on this machine, by key; null (or one not asked) for millimetres.</param>
    public static UnitGuess Guess(double across, string? last)
    {
        var first = last is not null && Asked.Contains(last) ? last : "mm";
        double In(string key) => across * Units.First(u => u.Key == key).Millimetres;
        // Judged on the size as the question shows it, so a part shown as 3 mm is never called unlikely at 3 mm.
        static bool Likely(double mm) => Shown(mm) is >= LikelySmallest and <= LikelyLargest;
        if (Likely(In(first)))
        {
            return new UnitGuess(first, $"Likely {NameOf(first)}.");
        }

        foreach (var key in Asked.Where(k => k != first))
        {
            if (Likely(In(key)))
            {
                return new UnitGuess(key, $"Likely {NameOf(key)}.");
            }
        }

        return new UnitGuess(first, "No unit offered makes it a usual size (3 mm to a metre): check it.");
    }

    /// <summary>The part's largest side in each unit asked, so the maker sees every reading and not only the guess's:
    /// "30 mm in millimetres, 762 mm in inches or 300 mm in centimetres".</summary>
    public static string SizesSaid(double across)
    {
        var each = Asked.Select(k => $"{Across(across * Units.First(u => u.Key == k).Millimetres)} in {NameOf(k)}").ToList();
        return $"{string.Join(", ", each.Take(each.Count - 1))} or {each[^1]}";
    }

    /// <summary>A unit's name as a sentence has it: "inches".</summary>
    public static string NameOf(string key) => Units.First(u => u.Key == key).Name.ToLowerInvariant();

    /// <summary>A size as the question shows it, in millimetres: to a tenth of a metre from a metre, a millimetre from 10 mm,
    /// two places from 0.1 mm, three below. The guess is judged on this, so what is shown and what is judged agree.</summary>
    private static double Shown(double mm) => mm switch
    {
        >= 1000 => Math.Round(mm / 1000, 1, MidpointRounding.AwayFromZero) * 1000,
        >= 10 => Math.Round(mm, MidpointRounding.AwayFromZero),
        >= 0.1 => Math.Round(mm, 2, MidpointRounding.AwayFromZero),
        _ => Math.Round(mm, 3, MidpointRounding.AwayFromZero),
    };

    /// <summary>A size across, rounded as a maker says it (<see cref="Shown"/>): "2 mm", "51 mm", "7.6 m".</summary>
    private static string Across(double mm) => Shown(mm) switch
    {
        >= 1000 and var m => Invariant($"{m / 1000:0.#} m"),
        >= 0.0005 and var m => Invariant($"{m:0.###} mm"),
        _ => "less than 0.001 mm",
    };

    /// <summary>
    /// A unit as a caller gives it where no one can be asked (the command line's <c>--units</c>, the assistants'
    /// <c>units</c>, the exported code's <c>units</c>): its key or its name, in any case (<c>in</c>, <c>Inches</c>); null
    /// where it is neither, which the caller refuses, naming those there are.
    /// </summary>
    public static string? UnitKey(string text)
    {
        var given = text.Trim();
        return Units.FirstOrDefault(u => string.Equals(u.Key, given, StringComparison.OrdinalIgnoreCase) || string.Equals(u.Name, given, StringComparison.OrdinalIgnoreCase)).Key;
    }

    /// <summary>The units a caller may give, for a refusal: "mm, cm, m or in".</summary>
    public static string UnitKeysSaid => $"{string.Join(", ", Units.Take(Units.Count - 1).Select(u => u.Key))} or {Units[^1].Key}";

    /// <summary>
    /// A mesh of an STL file's triangles, in a unit by key, or the file's error. With no unit (null: none was given, as
    /// where no one could be asked), it is read in millimetres and warned
    /// of (<c>swarf.mesh-unit-assumed</c>), never guessed from its size, so the same file always reads the same way (C28).
    /// </summary>
    public static Value Read(FileValue file, ReadOnlyMemory<byte> bytes, string? unit, CancellationToken cancellationToken = default)
    {
        if (file.Name.EndsWith(".3mf", StringComparison.OrdinalIgnoreCase))
        {
            return ReadThreeMf(file, bytes, unit, cancellationToken);
        }

        var assumed = unit is null;
        var u = Units.First(x => x.Key == (unit ?? "mm"));
        var notes = new List<Notice>();
        // Text that starts with a byte-order mark or a space before "solid" is text all the same: given to Kerf from "solid".
        var start = 0;
        if (bytes.Span.StartsWith("\uFEFF"u8))
        {
            start = 3;
        }

        while (start < bytes.Length && bytes.Span[start] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
        {
            start++;
        }

        if (start > 0 && bytes.Span[start..].StartsWith("solid"u8) && Binary(bytes.Span[start..]) is null)
        {
            bytes = bytes[start..];
        }

        // A binary STL says how many triangles it holds: a count that its length can't hold is refused before anything is
        // read (a header claiming four billion triangles in a small file).
        if (Binary(bytes.Span) is { } claimed && claimed > MaxTriangles)
        {
            return new ErrorValue("swarf.import-too-large", Invariant($"{file.Name} says it holds {claimed:N0} triangles, more than the {MaxTriangles:N0} Swarf imports."));
        }

        var isText = bytes.Span.StartsWith("solid"u8) && Binary(bytes.Span) is null;
        if (!isText && bytes.Length >= 84)
        {
            var count = BitConverter.ToUInt32(bytes.Span.Slice(80, 4));
            var expected = 84 + (50L * count);
            if (bytes.Length < expected)
            {
                return new ErrorValue("swarf.import-stl-truncated",
                    Invariant($"{file.Name} says it holds {count:N0} triangles, but the file ends after {(bytes.Length - 84) / 50:N0} of them: it is cut short."))
                {
                    Try = "Download or export it again: part of it is missing.",
                };
            }

            if (bytes.Length > expected)
            {
                notes.Add(new Notice("swarf.import-stl-extra",
                    Invariant($"{file.Name} has {bytes.Length - expected:N0} bytes after the {count:N0} triangles it says it holds; they aren't read.")));
            }
        }
        // A text STL's lines are Kerf's to check (Kerf 0.10.0, its decision 4802): a vertex line that isn't "vertex" and
        // three numbers, a facet missing its lines, or text that ends inside a facet is refused naming its line
        // (exchange.malformed); a corner that isn't finite, naming its triangle (exchange.not-finite); text with no closing
        // "endsolid" is read with a warning (exchange.unterminated), said below.
        var options = new ImportOptions { Limits = new ImportLimits(MaxBytes: ImportFiles.MaxBytes, MaxTriangles: MaxTriangles) };
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        var read = Importers.ImportStl(stream, u.Unit, options, cancellationToken);
        if (!read.TryGetValue(out var model))
        {
            return Refused(file.Name, u.Name.ToLowerInvariant(), u.Millimetres, read.Diagnostics);
        }

        var face = model.SingleFace();
        notes.AddRange(KerfNotes(file.Name, read.Diagnostics, saidExtra: notes.Any(n => n.Code == "swarf.import-stl-extra")));
        var mesh = Of(face);
        if (mesh.Positions.Any(x => !double.IsFinite(x) || Math.Abs(x) >= 1e6))
        {
            return new ErrorValue("swarf.import-stl-not-finite",
                $"{file.Name} has corners that aren't numbers (NaN or infinity), or are more than a kilometre away, so it can't be shown or measured.")
            {
                Try = "Check the Unit chosen (a file in millimetres read as metres is a thousand times too large), or export it again from the program that made it, nearer the origin.",
            };
        }

        var said = assumed ? "millimetres, as STL says no unit and none was given (assumed)" : $"{u.Name.ToLowerInvariant()}, as chosen";
        var health = MeshHealth.Of(mesh, said, cancellationToken);
        return new MeshValue(mesh, face, health) { Warnings = [.. notes, .. Warnings(file.Name, health, unitAssumed: assumed)] };
    }

    /// <summary>
    /// A 3MF file's mesh (<see cref="ThreeMfReader"/>): each body its build places, named as the file names it, in the unit
    /// the file states, converted to millimetres and said, as a STEP's is; the health of each worked out on its own, and
    /// said by the body's name where there are several. The Unit chosen isn't used, as the file says its own, and that is said
    /// where one other than millimetres is chosen.
    /// </summary>
    public static Value ReadThreeMf(FileValue file, ReadOnlyMemory<byte> bytes, string? unit, CancellationToken cancellationToken = default, ThreeMfLimits? limits = null)
    {
        ThreeMfModel model;
        try
        {
            model = ThreeMfReader.Read(bytes, file.Name, cancellationToken, limits);
        }
        catch (ImportException e)
        {
            return new ErrorValue(e.Code, e.Words) { Try = e.Try };
        }

        var notes = new List<Notice>(model.Notes);
        if (unit is not (null or "mm"))
        {
            notes.Add(new Notice("swarf.import-3mf-unit-ignored",
                $"A 3MF says its own unit, so the Unit chosen ({Units.First(u => u.Key == unit).Name}) isn't used; {file.Name} was read in {model.Unit}.")
            {
                Try = "Choose Millimetres, or Scale the mesh.",
            });
        }

        var said = model.Unit == "millimetres" ? "millimetres, as the file says" : $"{model.Unit}, as the file says, converted to mm";
        var bodies = new List<MeshBody>();
        foreach (var (name, read) in model.Bodies)
        {
            // Its points at exactly one place made one, by the one rule (MeshCheck.Weld): a soup of triangles, each with
            // its own three points, is the mesh it describes, as the same triangles in an STL are.
            var (positions, corners) = MeshCheck.Weld(read.Positions, read.Corners);
            var triangles = new Triangles(positions, corners);
            bodies.Add(new MeshBody(name, triangles, MeshHealth.Of(triangles, said, cancellationToken)));
        }

        var all = Triangles.Joined([.. bodies.Select(b => b.Mesh)]);
        if (FaceOf(all, cancellationToken) is not { } face)
        {
            return new ErrorValue("swarf.import-3mf-kerf-refused", Invariant($"{file.Name}'s {all.TriangleCount:N0} triangles were read, but Kerf couldn't make a mesh of them to show."))
            {
                Try = "Export it again from the program that made it, or as STL.",
            };
        }

        var health = bodies.Count == 1 ? bodies[0].Health : MeshHealth.Together([.. bodies.Select(b => b.Health)], all, said);
        var warnings = bodies.Count == 1
            ? Warnings(file.Name, health, unitAssumed: false)
            : bodies.SelectMany(b => Warnings($"{file.Name}'s {b.Name}", b.Health, unitAssumed: false)).ToList();
        var imported = model.Unit == "millimetres" ? $"{file.Name}, in millimetres" : $"{file.Name}, in {model.Unit}, converted to mm";
        return new MeshValue(all, face, health) { Bodies = bodies, Imported = imported, Warnings = [.. notes, .. warnings] };
    }

    // Kerf's warnings on an STL it read, in Swarf's words (Kerf 0.10.0, its decisions 4802 to 4805; they travel on the
    // result alone). Text with no closing "endsolid" is read, and may be cut short; triangles with two corners at one point
    // are left out, as they have no area; bytes after a binary file's triangles are said once, by Swarf's own check where
    // it said them first. Any other is Kerf's, said by Explain's words for a warning it doesn't know.
    private static IEnumerable<Notice> KerfNotes(string name, IReadOnlyList<Diagnostic> diagnostics, bool saidExtra)
    {
        foreach (var d in diagnostics.Where(d => d.Severity == Severity.Warning))
        {
            double? Value(string key) => d.Values.Where(v => v.Name == key).Select(v => (double?)v.Value).FirstOrDefault();
            if (d.Code == Kerf.Exchange.Stl.Unterminated)
            {
                yield return new Notice("swarf.import-stl-truncated",
                    $"{name} ends before its closing \"endsolid\": it may be cut short, and its last triangles missing.")
                {
                    Try = "Download or export it again if its shape is incomplete.",
                    Detail = ErrorValue.Words(d.Message),
                };
            }
            else if (d.Code == Kerf.Exchange.Stl.TrianglesDropped)
            {
                var count = Value("count") ?? 1;
                var first = Value("triangle") is { } t ? Invariant($" (the first is triangle {t:N0})") : "";
                yield return new Notice(StlDropped,
                    count == 1
                        ? $"{name} has a triangle with two corners at one point{first}: it has no area, so it was left out."
                        : Invariant($"{name} has {count:N0} triangles with two corners at one point{first}: they have no area, so they were left out."))
                {
                    Try = "Nothing is lost from the surface. If the mesh isn't closed without them, repair it in a mesh program and import it again.",
                    Detail = ErrorValue.Words(d.Message),
                };
            }
            else if (d.Code == Kerf.Exchange.Stl.TrailingData)
            {
                if (!saidExtra)
                {
                    yield return new Notice("swarf.import-stl-extra",
                        Value("bytes") is { } bytes ? Invariant($"{name} has {bytes:N0} bytes after its triangles; they aren't read.") : $"{name} has bytes after its triangles; they aren't read.")
                    {
                        Detail = ErrorValue.Words(d.Message),
                    };
                }
            }
            else
            {
                yield return Notice.From(d);
            }
        }
    }

    /// <summary>The warning of an STL's triangles of no area (two corners at one point), which Kerf leaves out.</summary>
    public const string StlDropped = "swarf.import-stl-dropped";

    // Kerf's refusal of an STL in Swarf's words, by Kerf's codes (Kerf 0.10.0, its decisions 4705 and 4802): a corner
    // that isn't a finite number, or one further from the origin than Kerf reads (Stl.MaxCoordinate in the file's unit,
    // said in that unit and in kilometres), names the first such triangle; a text line that isn't what an STL holds there
    // names its line; data past the limits is too large; anything else Kerf can't read is said as unreadable. Kerf's words
    // are the detail.
    private static ErrorValue Refused(string name, string unit, double millimetres, IReadOnlyList<Diagnostic> diagnostics)
    {
        var error = diagnostics.FirstOrDefault(d => d.IsError);
        var triangle = error?.Values.Where(v => v.Name == "triangle").Select(v => (double?)v.Value).FirstOrDefault();
        var line = error?.Values.Where(v => v.Name == "line").Select(v => (double?)v.Value).FirstOrDefault();
        var where = triangle is { } t ? Invariant($" in triangle {t:N0}") : "";
        return error?.Code.Value switch
        {
            "exchange.malformed" when line is { } l => new ErrorValue(StlMalformed,
                Invariant($"{name} can't be read at line {l:N0}: it isn't what an STL holds there (each corner \"vertex\" and three numbers, each facet its \"outer loop\", \"endloop\" and \"endfacet\"), so it can't be imported."))
            {
                Try = "Export it again from the program that made it.",
                Detail = ErrorValue.Words(error!.Message),
            },
            "exchange.limit-exceeded" => new ErrorValue("swarf.import-too-large",
                Invariant($"{name} is larger than Swarf imports: at most {MaxTriangles:N0} triangles and {ImportFiles.MaxBytes / (1024 * 1024):N0} MB."))
            {
                Try = "Reduce it to fewer triangles in a mesh program (decimate), and import it again.",
                Detail = ErrorValue.Words(error!.Message),
            },
            _ => Unreadable(name, unit, millimetres, error, where),
        };
    }

    /// <summary>The error of a text STL with a line that isn't what an STL holds there, naming the line.</summary>
    public const string StlMalformed = "swarf.import-stl-malformed";

    private static ErrorValue Unreadable(string name, string unit, double millimetres, Diagnostic? error, string where) =>
        error?.Code switch
        {
            var c when c == Kerf.Exchange.Stl.NotFinite => new ErrorValue("swarf.import-stl-not-finite",
                $"{name} has a corner{where} that isn't a finite number (NaN, infinity, or too large to be a number), so it can't be imported.")
            {
                Try = "Export it again from the program that made it.",
                Detail = ErrorValue.Words(error!.Message),
            },
            var c when c == Kerf.Exchange.Stl.OutOfRange => new ErrorValue("swarf.import-stl-not-finite",
                Invariant($"{name} has a corner{where} more than {Kerf.Exchange.Stl.MaxCoordinate:N0} {unit} ({Kerf.Exchange.Stl.MaxCoordinate * millimetres / 1e6:N0} km) from the origin, so it can't be imported."))
            {
                Try = "Check its unit, and export it again from the program that made it.",
                Detail = ErrorValue.Words(error!.Message),
            },
            _ => new ErrorValue("swarf.import-stl-unreadable", $"{name} isn't an STL file Swarf can read, or holds no triangles.")
            {
                Try = "Check it is an STL file (binary, or text beginning \"solid\"), saved again from the program that made it.",
                Detail = ErrorValue.Words(error?.Message),
            },
        };

    /// <summary>
    /// Kerf's face of a mesh's triangles, to show: given to Kerf's STL reader as a binary STL of them (<see cref="Stl"/>),
    /// as the exported program does too, so both make the same face. Null where Kerf makes nothing of them. Kerf leaves
    /// out a triangle with two corners at one point and warns; the mesh's health counts such triangles itself, so the
    /// warning isn't said again here.
    /// </summary>
    public static Face? FaceOf(Triangles mesh, CancellationToken cancellationToken)
    {
        var options = new ImportOptions { Limits = new ImportLimits(MaxBytes: long.MaxValue, MaxTriangles: MaxTriangles) };
        using var stream = new MemoryStream(Stl(mesh), writable: false);
        return Importers.ImportStl(stream, Unit.Millimeter, options, cancellationToken).TryGetValue(out var model) ? model.SingleFace() : null;
    }

    /// <summary>
    /// A mesh's triangles as a binary STL for Kerf's reader, each corner in single precision as STL holds it, the header
    /// and the normals nought (Kerf works the normals out from the corners): what Kerf reads a face of triangles from, here
    /// and in an exported program (request 48 would let both give Kerf the triangles themselves).
    /// </summary>
    public static byte[] Stl(Triangles mesh)
    {
        var stl = new byte[84 + (50L * mesh.TriangleCount)];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(stl.AsSpan(80), (uint)mesh.TriangleCount);
        for (var t = 0; t < mesh.TriangleCount; t++)
        {
            var at = 84 + (50 * t) + 12;
            for (var c = 0; c < 3; c++)
            {
                var n = mesh.Node(mesh.Corners[(3 * t) + c]);
                System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(stl.AsSpan(at + (12 * c)), (float)n.X);
                System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(stl.AsSpan(at + (12 * c) + 4), (float)n.Y);
                System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(stl.AsSpan(at + (12 * c) + 8), (float)n.Z);
            }
        }

        return stl;
    }

    /// <summary>The count a binary STL's header gives, where the data is binary by its length (84 bytes and 50 a triangle);
    /// null for text, or data whose length isn't that.</summary>
    public static long? Binary(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 84)
        {
            return null;
        }

        var count = BitConverter.ToUInt32(bytes.Slice(80, 4)) switch { var c when BitConverter.IsLittleEndian => c, var c => System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(c) };
        var text = bytes[..5].SequenceEqual("solid"u8) && (84 + (50L * count)) != bytes.Length;
        return text ? null : count;
    }

    /// <summary>What a mesh's health says as warnings: each fault, with what to try; and the unit assumed, with its size, so a
    /// 25.4 times mistake is plain.</summary>
    public static IReadOnlyList<Notice> Warnings(string name, MeshHealth health, bool unitAssumed)
    {
        var warnings = new List<Notice>();
        if (health.OpenEdges > 0)
        {
            warnings.Add(new Notice("swarf.mesh-open", $"{name} isn't closed: it has {(health.Holes == 1 ? "a hole" : $"{health.Holes} holes")}, so it encloses no volume and can't be made a solid.")
            {
                Try = "Repair it in a mesh program (Meshmixer, PrusaSlicer's repair, Blender's 3D-Print toolbox) and import it again.",
            });
        }

        if (health.OverSharedEdges > 0)
        {
            warnings.Add(new Notice("swarf.mesh-not-manifold", $"{name} has {(health.OverSharedEdges == 1 ? "an edge" : $"{health.OverSharedEdges} edges")} shared by more than two triangles: it isn't one surface."));
        }

        if (health.FlippedEdges > 0)
        {
            warnings.Add(new Notice("swarf.mesh-flipped", $"Some triangles of {name} face the other way to their neighbours (along {health.FlippedEdges} {(health.FlippedEdges == 1 ? "edge" : "edges")})."));
        }

        if (health.InsideOut)
        {
            warnings.Add(new Notice("swarf.mesh-inside-out", $"{name} is inside out: every triangle faces in."));
        }

        if (health.Degenerate > 0)
        {
            warnings.Add(new Notice("swarf.mesh-degenerate", $"{name} has {(health.Degenerate == 1 ? "a triangle" : $"{health.Degenerate} triangles")} of no area."));
        }

        if (health.Crossings is > 0)
        {
            warnings.Add(new Notice("swarf.mesh-self-crossing", $"{name} crosses itself: {health.Crossings} {(health.Crossings == 1 ? "pair" : "pairs")} of triangles pass through each other."));
        }
        else if (health.Crossings is null)
        {
            warnings.Add(new Notice("swarf.mesh-crossing-unchecked",
                health.Triangles > MeshHealth.CrossingLimit
                    ? Invariant($"{name} has {health.Triangles:N0} triangles, too many to check whether it crosses itself (Swarf checks up to {MeshHealth.CrossingLimit:N0}).")
                    : $"{name}'s triangles crowd together so (many meeting at one place) that checking whether it crosses itself would take too long, so it isn't checked."));
        }

        if (unitAssumed)
        {
            // The owner's words (C28, 2 December 2026), with the size, so a part 25.4 or 10 times wrong is plain to see.
            warnings.Add(new Notice(UnitAssumed,
                Invariant($"STL has no unit; {name} is read as millimetres ({health.Size.X:0.###} × {health.Size.Y:0.###} × {health.Size.Z:0.###} mm). Give `units` to be sure."))
            {
                Try = "Choose its Unit in the inspector (Millimetres too, if that is right, to say so); or give units (mm, cm, m or in) where it is " +
                      "imported: swarf import … --units in, or the assistants' import tool's units.",
            });
        }

        return warnings;
    }

    /// <summary>Kerf's face of triangles as Swarf's mesh: its nodes in millimetres, as doubles, and its triangles, its
    /// points at exactly one place made one by the one rule (MeshCheck.Weld; Kerf's reader merges an STL's alike, so for
    /// an STL this changes nothing, and the program does the same to the face it reads).</summary>
    public static Triangles Of(Face face)
    {
        var shown = Kerf.Swarf.Core.Export.SolidMesh.Triangulated((Kerf.Topology.Shape)face);
        var count = shown.NodeCount;
        var positions = new double[count * 3];
        var corners = new int[shown.TriangleCount * 3];
        int p = 0, c = 0, first = 0;
        foreach (var f in shown.Faces)
        {
            foreach (var x in f.Positions.Span)
            {
                positions[p++] = x;
            }

            foreach (var i in f.Triangles.Span)
            {
                corners[c++] = first + i;
            }

            first += f.NodeCount;
        }

        var (p1, t1) = MeshCheck.Weld(positions, corners);
        return new Triangles(p1, t1);
    }

    /// <summary>
    /// A solid of a sound mesh (Mesh to solid): each triangle a flat face, sewn into a shell, the solid it closes, with
    /// faces that lie in one plane merged into one. Refused, saying which, for a mesh that isn't sound (closed, wound one way,
    /// facing out, no triangle of no area, none crossing) or has more than <see cref="MaxToSolid"/> triangles; and checked
    /// afterwards: a solid whose volume isn't the mesh's is refused, never shown as right.
    /// </summary>
    public static Value ToSolid(MeshValue mesh, CancellationToken cancellationToken = default)
    {
        if (mesh.Bodies.Count > 0)
        {
            return BodiesToSolid(mesh, cancellationToken);
        }

        var health = mesh.Health;
        if (!health.Sound)
        {
            return new ErrorValue("swarf.mesh-not-sound", $"The mesh can't be made a solid: it is {string.Join("; ", health.Faults)}.")
            {
                Try = health.Crossings is null
                    ? Invariant($"It has too many triangles to be checked; a mesh of at most {MaxToSolid:N0} triangles that is closed and facing out can be made a solid.")
                    : "Repair it in a mesh program (Meshmixer, PrusaSlicer's repair, Blender's 3D-Print toolbox) and import it again.",
            };
        }

        if (health.Triangles > MaxToSolid)
        {
            return new ErrorValue("swarf.mesh-too-large-for-solid", Invariant($"The mesh has {health.Triangles:N0} triangles, more than the {MaxToSolid:N0} Swarf makes a solid of."))
            {
                Try = $"Reduce it to fewer triangles in a mesh program (decimate), or use it as a mesh: shown, measured and placed.",
            };
        }

        return Sewn(mesh.Mesh, health, cancellationToken) is { } made ? new PartValue(new Part([made])) : Unsewn(health);
    }

    /// <summary>A mesh of bodies (a 3MF's) made a solid of each, every one sound, named as the file names it; refused,
    /// saying which body and why, where any isn't.</summary>
    private static Value BodiesToSolid(MeshValue mesh, CancellationToken cancellationToken)
    {
        string Which(MeshBody b) => mesh.Bodies.Count == 1 ? "The mesh" : $"Its body {b.Name}";
        foreach (var body in mesh.Bodies)
        {
            if (!body.Health.Sound)
            {
                return new ErrorValue("swarf.mesh-not-sound", $"{Which(body)} can't be made a solid: it is {string.Join("; ", body.Health.Faults)}.")
                {
                    Try = body.Health.Crossings is null
                        ? Invariant($"It has too many triangles to be checked; a mesh of at most {MaxToSolid:N0} triangles that is closed and facing out can be made a solid.")
                        : "Repair it in a mesh program (Meshmixer, PrusaSlicer's repair, Blender's 3D-Print toolbox) and import it again.",
                };
            }
        }

        if (mesh.Health.Triangles > MaxToSolid)
        {
            return new ErrorValue("swarf.mesh-too-large-for-solid", Invariant($"The mesh has {mesh.Health.Triangles:N0} triangles, more than the {MaxToSolid:N0} Swarf makes a solid of."))
            {
                Try = $"Reduce it to fewer triangles in a mesh program (decimate), or use it as a mesh: shown, measured and placed.",
            };
        }

        var solids = new List<Shape>();
        foreach (var body in mesh.Bodies)
        {
            if (Sewn(body.Mesh, body.Health, cancellationToken) is not { } made)
            {
                return Unsewn(body.Health) with { Message = $"Kerf couldn't make a sound solid of {Which(body).ToLowerInvariant().Replace("its body ", "the body ", StringComparison.Ordinal)}: what it made isn't valid, or doesn't enclose its volume." };
            }

            solids.Add(made);
        }

        return new PartValue(new Part(solids)) { BodyNames = [.. mesh.Bodies.Select(b => (string?)b.Name)] };
    }

    private static ErrorValue Unsewn(MeshHealth health) =>
        new("swarf.mesh-solid-wrong", "Kerf couldn't make a sound solid of the mesh: what it made isn't valid, or doesn't enclose the mesh's volume.")
        {
            Detail = Invariant($"The mesh encloses {health.Volume ?? 0:0.###} mm³."),
        };

    // A solid of one sound mesh's triangles, by the sewing the exported program does too (MeshCheck.Sewn).
    private static Shape? Sewn(Triangles t, MeshHealth health, CancellationToken cancellationToken) =>
        MeshCheck.Sewn(t.Positions, t.Corners, health.Volume ?? 0, cancellationToken);
}
