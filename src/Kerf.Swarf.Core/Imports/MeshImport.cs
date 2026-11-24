using System.Globalization;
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

    /// <summary>A mesh of an STL file's triangles, in a unit by key, or the file's error.</summary>
    public static Value Read(FileValue file, ReadOnlyMemory<byte> bytes, string unit, CancellationToken cancellationToken = default)
    {
        if (file.Name.EndsWith(".3mf", StringComparison.OrdinalIgnoreCase))
        {
            return ReadThreeMf(file, bytes, unit, cancellationToken);
        }

        var u = Units.First(x => x.Key == unit);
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
        else if (isText && !System.Text.Encoding.ASCII.GetString(bytes.Span[Math.Max(0, bytes.Length - 512)..]).Contains("endsolid", StringComparison.Ordinal))
        {
            notes.Add(new Notice("swarf.import-stl-truncated",
                $"{file.Name} ends before its closing \"endsolid\": it may be cut short, and its last triangles missing.")
            {
                Try = "Download or export it again if its shape is incomplete.",
            });
        }

        // A text STL's every number read before Kerf is given it, until Kerf fails on a vertex line it can't read: Kerf
        // 0.10.0's text reader stops at such a line (a word, "1,5"), keeps the triangles before it and says nothing, so a
        // file came in part or with a wrong corner. Refused here, naming the line. This goes when Kerf refuses the line
        // itself; a binary STL's numbers are Kerf's to check (exchange.not-finite).
        if (isText && TextNumber(bytes.Span) is { } bad)
        {
            return new ErrorValue("swarf.import-stl-not-finite", $"{file.Name} has {bad}, which isn't a finite number, so it can't be imported.")
            {
                Try = "Export it again from the program that made it.",
            };
        }

        var limits = new ImportLimits(MaxBytes: ImportFiles.MaxBytes, MaxTriangles: MaxTriangles);
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        var read = Importers.ImportStl(stream, u.Unit, limits, cancellationToken);
        if (!read.TryGetValue(out var face))
        {
            return Refused(file.Name, u.Name.ToLowerInvariant(), u.Millimetres, read.Diagnostics);
        }

        var mesh = Of(face);
        if (mesh.Positions.Any(x => !double.IsFinite(x) || Math.Abs(x) >= 1e6))
        {
            return new ErrorValue("swarf.import-stl-not-finite",
                $"{file.Name} has corners that aren't numbers (NaN or infinity), or are more than a kilometre away, so it can't be shown or measured.")
            {
                Try = "Check the Unit chosen (a file in millimetres read as metres is a thousand times too large), or export it again from the program that made it, nearer the origin.",
            };
        }

        var said = u.Key == "mm" ? "millimetres, as STL says no unit (assumed)" : $"{u.Name.ToLowerInvariant()}, as chosen";
        var health = MeshHealth.Of(mesh, said, cancellationToken);
        return new MeshValue(mesh, face, health) { Warnings = [.. notes, .. Warnings(file.Name, health, unitAssumed: u.Key == "mm")] };
    }

    /// <summary>
    /// A 3MF file's mesh (<see cref="ThreeMfReader"/>): each body its build places, named as the file names it, in the unit
    /// the file states, converted to millimetres and said, as a STEP's is; the health of each worked out on its own, and
    /// said by the body's name where there are several. The Unit chosen isn't used, as the file says its own, and that is said
    /// where one other than millimetres is chosen.
    /// </summary>
    public static Value ReadThreeMf(FileValue file, ReadOnlyMemory<byte> bytes, string unit, CancellationToken cancellationToken = default, ThreeMfLimits? limits = null)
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
        if (unit != "mm")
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

    // Where a text STL's vertex or normal line holds a word that isn't a finite number ("abc", "1,5", "1e999"): "a number
    // on line 32"; null for none. Read invariantly, so a comma is never a decimal point.
    private static string? TextNumber(ReadOnlySpan<byte> bytes)
    {
        var lines = System.Text.Encoding.ASCII.GetString(bytes).ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var words = lines[i].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var from = words is ["vertex", ..] ? 1 : words is ["facet", "normal", ..] ? 2 : -1;
            if (from >= 0 && words.Skip(from).Any(w => !double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.IsFinite(x)))
            {
                return Invariant($"a number on line {i + 1:N0}");
            }
        }

        return null;
    }

    // Kerf's refusal of an STL in Swarf's words, by Kerf's codes (Kerf 0.10.0, its decision 4705): a corner that isn't a
    // finite number, or one further from the origin than Kerf reads (Stl.MaxCoordinate in the file's unit, said in that
    // unit and in kilometres), names the first such triangle; anything else Kerf can't read is said as unreadable. Kerf's
    // words are the detail.
    private static ErrorValue Refused(string name, string unit, double millimetres, IReadOnlyList<Diagnostic> diagnostics)
    {
        var error = diagnostics.FirstOrDefault(d => d.IsError);
        var triangle = error?.Values.Where(v => v.Name == "triangle").Select(v => (double?)v.Value).FirstOrDefault();
        var where = triangle is { } t ? Invariant($" in triangle {t:N0}") : "";
        return error?.Code switch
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
    }

    /// <summary>
    /// Kerf's face of a mesh's triangles, to show: given to Kerf's STL reader as a binary STL of them (<see cref="Stl"/>),
    /// as Kerf makes a face of triangles no other way until it takes them as they are (request 48). Null where Kerf makes
    /// nothing of them.
    /// </summary>
    public static Face? FaceOf(Triangles mesh, CancellationToken cancellationToken)
    {
        var limits = new ImportLimits(MaxBytes: long.MaxValue, MaxTriangles: MaxTriangles);
        using var stream = new MemoryStream(Stl(mesh), writable: false);
        return Importers.ImportStl(stream, Unit.Millimeter, limits, cancellationToken).TryGetValue(out var face) ? face : null;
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
            warnings.Add(new Notice("swarf.mesh-unit-assumed",
                Invariant($"STL says no unit, so {name} is read as millimetres: {health.Size.X:0.###} × {health.Size.Y:0.###} × {health.Size.Z:0.###} mm."))
            {
                Try = "If that is 25.4 times too small, it was made in inches: choose Inches as its Unit in the inspector.",
            });
        }

        return warnings;
    }

    /// <summary>Kerf's face of triangles as Swarf's mesh: its nodes in millimetres, as doubles, and its triangles, its
    /// points at exactly one place made one by the one rule (MeshCheck.Weld; Kerf's reader merges an STL's alike, so for
    /// an STL this changes nothing, and the program does the same to the face it reads).</summary>
    public static Triangles Of(Face face)
    {
        var shown = face.Triangulate();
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
