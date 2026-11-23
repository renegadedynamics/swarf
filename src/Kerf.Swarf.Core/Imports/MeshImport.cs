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

        // Every number, in either form, read before Kerf is given it: one that isn't a finite number is refused here, in
        // Swarf's words, naming where it is, never left for Kerf to fail on.
        if (BadNumber(bytes.Span, isText) is { } bad)
        {
            return new ErrorValue("swarf.import-stl-not-finite", $"{file.Name} has {bad}, which isn't a finite number, so it can't be imported.")
            {
                Try = "Export it again from the program that made it.",
            };
        }

        var limits = new ImportLimits(MaxBytes: ImportFiles.MaxBytes, MaxTriangles: MaxTriangles);
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        var read = Importers.ImportStl(stream, u.Unit, limits, cancellationToken);
        // Kerf 0.9.0 reads no triangles from some sound binary STLs (of 10,800, 196,608 or 199,692 triangles, where 11,532
        // and 202,800 read: docs/kerf-requests.md 39). Such a file is given to it again as the same triangles in text,
        // each number written so it reads back to the very float, so what is imported is exactly the file's.
        if (!read.IsSuccess && Binary(bytes.Span) is > 0 and var claimedCount && 84 + (50 * claimedCount) == bytes.Length)
        {
            using var text = new MemoryStream(AsText(bytes.Span, (int)claimedCount, cancellationToken), writable: false);
            var again = Importers.ImportStl(text, u.Unit, limits, cancellationToken);
            if (again.IsSuccess)
            {
                read = again;
            }
        }

        if (!read.TryGetValue(out var face))
        {
            // A binary STL whose length is just what its count says is sound as far as can be told: that Kerf read no
            // triangles from it is Kerf's failing (seen with 10,800 triangles, docs/kerf-requests.md 39), said as such.
            if (Binary(bytes.Span) is > 0 and var count && 84 + (50 * count) == bytes.Length)
            {
                return new ErrorValue("swarf.import-stl-kerf-refused",
                    Invariant($"{file.Name} looks like a sound binary STL of {count:N0} triangles, but Kerf read none from it."))
                {
                    Try = "Save it again from the program that made it (as ASCII STL, or binary again); this is a fault in Kerf, reported.",
                };
            }

            return new ErrorValue("swarf.import-stl-unreadable", $"{file.Name} isn't an STL file Swarf can read, or holds no triangles.")
            {
                Try = "Check it is an STL file (binary, or text beginning \"solid\"), saved again from the program that made it.",
            };
        }

        var mesh = Of(face);
        if (mesh.Positions.Any(x => !double.IsFinite(x) || Math.Abs(x) >= 1e6))
        {
            return new ErrorValue("swarf.import-stl-not-finite",
                $"{file.Name} has corners that aren't numbers (NaN or infinity), or are more than a kilometre away, so it can't be shown or measured.");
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
        foreach (var (name, triangles) in model.Bodies)
        {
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

    /// <summary>
    /// Kerf's face of a mesh's triangles, to show: given to Kerf's STL reader as a binary STL of them (Kerf makes a face of
    /// triangles no other way), and again as text where 0.9.0 reads nothing from the binary (request 39). Null where Kerf
    /// makes nothing of either.
    /// </summary>
    public static Face? FaceOf(Triangles mesh, CancellationToken cancellationToken)
    {
        var stl = new byte[84 + (50L * mesh.TriangleCount)];
        BitConverter.TryWriteBytes(stl.AsSpan(80), (uint)mesh.TriangleCount);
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

        var limits = new ImportLimits(MaxBytes: long.MaxValue, MaxTriangles: MaxTriangles);
        using (var stream = new MemoryStream(stl, writable: false))
        {
            if (Importers.ImportStl(stream, Unit.Millimeter, limits, cancellationToken).TryGetValue(out var face))
            {
                return face;
            }
        }

        using var text = new MemoryStream(AsText(stl, mesh.TriangleCount, cancellationToken), writable: false);
        return Importers.ImportStl(text, Unit.Millimeter, limits, cancellationToken).TryGetValue(out var again) ? again : null;
    }

    // Where an STL's numbers hold one that isn't finite (or, in text, isn't a number): its line, or its triangle; null for none.
    private static string? BadNumber(ReadOnlySpan<byte> bytes, bool text)
    {
        if (!text)
        {
            if (bytes.Length < 84)
            {
                return null;
            }

            var count = (int)Math.Min(BitConverter.ToUInt32(bytes.Slice(80, 4)), (bytes.Length - 84) / 50);
            for (var t = 0; t < count; t++)
            {
                for (var k = 0; k < 12; k++)
                {
                    var x = System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(bytes.Slice(84 + (50 * t) + (4 * k), 4));
                    if (!float.IsFinite(x))
                    {
                        return Invariant($"a {(k < 3 ? "normal" : "corner")} in triangle {t + 1:N0}");
                    }
                }
            }

            return null;
        }

        var lines = System.Text.Encoding.ASCII.GetString(bytes).ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var words = lines[i].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var from = words is ["vertex", ..] ? 1 : words is ["facet", "normal", ..] ? 2 : -1;
            if (from < 0)
            {
                continue;
            }

            foreach (var word in words.Skip(from))
            {
                if (!double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.IsFinite(x))
                {
                    return Invariant($"a number on line {i + 1:N0}");
                }
            }
        }

        return null;
    }

    // A binary STL's triangles as text STL, every number written to read back as the same float.
    private static byte[] AsText(ReadOnlySpan<byte> bytes, int count, CancellationToken cancellationToken)
    {
        var text = new System.Text.StringBuilder("solid binary\n", count * 160);
        for (var t = 0; t < count; t++)
        {
            if ((t & 0xFFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var at = 84 + (50 * t) + 12;
            text.Append("facet normal 0 0 0\nouter loop\n");
            for (var c = 0; c < 3; c++)
            {
                text.Append("vertex");
                for (var k = 0; k < 3; k++)
                {
                    var x = System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(bytes.Slice(at + (12 * c) + (4 * k), 4));
                    text.Append(' ').Append(x.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                }

                text.Append('\n');
            }

            text.Append("endloop\nendfacet\n");
        }

        return System.Text.Encoding.ASCII.GetBytes(text.Append("endsolid binary\n").ToString());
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

    /// <summary>Kerf's face of triangles as Swarf's mesh: its nodes in millimetres, as doubles, and its triangles.</summary>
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

        return new Triangles(positions, corners);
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

    // A solid of one sound mesh's triangles, each a flat face, sewn; null where what Kerf makes isn't valid or doesn't
    // enclose the mesh's volume.
    private static Shape? Sewn(Triangles t, MeshHealth health, CancellationToken cancellationToken)
    {
        var faces = new List<Face>(t.TriangleCount);
        for (var i = 0; i < t.TriangleCount; i++)
        {
            if ((i & 0x3FF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var wire = Wire.MakePolygon([t.Node(t.Corners[3 * i]), t.Node(t.Corners[(3 * i) + 1]), t.Node(t.Corners[(3 * i) + 2])]);
            faces.Add(Face.Make(wire));
        }

        var shell = Shell.Make(faces);
        var solid = Solid.Make(shell).Clean();
        var volume = ((Shape)solid).Volume;
        var expected = health.Volume ?? 0;
        return !((Shape)solid).IsValid || Math.Abs(volume - expected) > 1e-6 * Math.Max(1, expected) ? null : (Shape)solid;
    }
}
