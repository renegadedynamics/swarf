using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// STL and 3MF written from bodies' meshes. Swarf writes them itself (they are small formats) so that each body of a
/// model is its own named object in a 3MF, which Kerf 0.9.0's writer makes one object of, and so that a file is the same
/// byte for byte wherever and whenever it is written: no time, no machine's name, and every number written with a point
/// whatever the machine's language.
/// </summary>
public static class MeshFiles
{
    /// <summary>The 3MF core model's namespace (3MF Core Specification 1.3).</summary>
    /// <summary>A binary STL's header as Swarf writes it, its mark in it.</summary>
    public const string StlHeader = "Binary STL in millimetres. " + ShapeExport.Mark;

    public const string CoreNamespace = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02";

    // A zip entry's time, fixed so the file is the same each time it is written: the earliest a zip can hold.
    private static readonly DateTimeOffset EntryTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Binary STL: every body's triangles in one list, as STL has no bodies, in millimetres (STL has no units; slicers
    /// take millimetres). The header names Swarf and never begins "solid", which would make some readers take it for text.
    /// </summary>
    public static byte[] Stl(IReadOnlyList<BodyMesh> bodies)
    {
        var count = bodies.Sum(b => b.TriangleCount);
        var data = new byte[84 + 50 * count];
        var header = Encoding.ASCII.GetBytes(StlHeader);
        header.CopyTo(data, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(80), (uint)count);
        var at = 84;
        foreach (var body in bodies)
        {
            var p = body.Positions;
            var t = body.Triangles;
            for (var i = 0; i < t.Length; i += 3)
            {
                int a = 3 * t[i], b = 3 * t[i + 1], c = 3 * t[i + 2];
                // The facet's normal from its corners' order, counter-clockwise seen from outside, as readers expect.
                double ux = p[b] - p[a], uy = p[b + 1] - p[a + 1], uz = p[b + 2] - p[a + 2];
                double vx = p[c] - p[a], vy = p[c + 1] - p[a + 1], vz = p[c + 2] - p[a + 2];
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                var length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (length > 0)
                {
                    (nx, ny, nz) = (nx / length, ny / length, nz / length);
                }

                var span = data.AsSpan(at, 50);
                Put(span, 0, (float)nx);
                Put(span, 4, (float)ny);
                Put(span, 8, (float)nz);
                for (var k = 0; k < 3; k++)
                {
                    var corner = 3 * t[i + k];
                    Put(span, 12 + 12 * k, p[corner]);
                    Put(span, 16 + 12 * k, p[corner + 1]);
                    Put(span, 20 + 12 * k, p[corner + 2]);
                }

                at += 50; // the last two bytes, the attribute count, stay 0
            }
        }

        return data;
    }

    private static void Put(Span<byte> span, int at, float value) => BinaryPrimitives.WriteSingleLittleEndian(span[at..], value);

    /// <summary>
    /// 3MF (3MF Core Specification 1.3): an object for each body, named where it has a name, and a build item for each, so
    /// a slicer lists them as separate objects, each of which can be given its own filament or plate. The points are where
    /// they are in the model, in millimetres (<c>unit="millimeter"</c>), so each build item stands where the model has it
    /// with no transform (the specification's default, the identity).
    /// </summary>
    public static byte[] ThreeMf(IReadOnlyList<BodyMesh> bodies)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Entry(zip, "[Content_Types].xml", Xml(w =>
            {
                w.WriteStartElement("Types", "http://schemas.openxmlformats.org/package/2006/content-types");
                w.WriteStartElement("Default");
                w.WriteAttributeString("Extension", "rels");
                w.WriteAttributeString("ContentType", "application/vnd.openxmlformats-package.relationships+xml");
                w.WriteEndElement();
                w.WriteStartElement("Default");
                w.WriteAttributeString("Extension", "model");
                w.WriteAttributeString("ContentType", "application/vnd.ms-package.3dmanufacturing-3dmodel+xml");
                w.WriteEndElement();
                w.WriteEndElement();
            }));
            Entry(zip, "_rels/.rels", Xml(w =>
            {
                w.WriteStartElement("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships");
                w.WriteStartElement("Relationship");
                w.WriteAttributeString("Target", "/3D/3dmodel.model");
                w.WriteAttributeString("Id", "rel0");
                w.WriteAttributeString("Type", "http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel");
                w.WriteEndElement();
                w.WriteEndElement();
            }));
            Entry(zip, "3D/3dmodel.model", Xml(w =>
            {
                w.WriteStartElement("model", CoreNamespace);
                w.WriteAttributeString("unit", "millimeter");
                w.WriteAttributeString("xml", "lang", null, "en-GB");
                w.WriteStartElement("metadata");
                w.WriteAttributeString("name", "Application");
                w.WriteString(ShapeExport.Mark);
                w.WriteEndElement();
                w.WriteStartElement("resources");
                for (var i = 0; i < bodies.Count; i++)
                {
                    var body = bodies[i];
                    w.WriteStartElement("object");
                    w.WriteAttributeString("id", Number(i + 1));
                    w.WriteAttributeString("type", "model");
                    if (body.Name is { } name && !string.IsNullOrWhiteSpace(name))
                    {
                        w.WriteAttributeString("name", name);
                    }

                    w.WriteStartElement("mesh");
                    w.WriteStartElement("vertices");
                    var p = body.Positions;
                    for (var v = 0; v < p.Length; v += 3)
                    {
                        w.WriteStartElement("vertex");
                        w.WriteAttributeString("x", Number(p[v]));
                        w.WriteAttributeString("y", Number(p[v + 1]));
                        w.WriteAttributeString("z", Number(p[v + 2]));
                        w.WriteEndElement();
                    }

                    w.WriteEndElement();
                    w.WriteStartElement("triangles");
                    var t = body.Triangles;
                    for (var k = 0; k < t.Length; k += 3)
                    {
                        w.WriteStartElement("triangle");
                        w.WriteAttributeString("v1", Number(t[k]));
                        w.WriteAttributeString("v2", Number(t[k + 1]));
                        w.WriteAttributeString("v3", Number(t[k + 2]));
                        w.WriteEndElement();
                    }

                    w.WriteEndElement();
                    w.WriteEndElement();
                    w.WriteEndElement();
                }

                w.WriteEndElement();
                w.WriteStartElement("build");
                for (var i = 0; i < bodies.Count; i++)
                {
                    w.WriteStartElement("item");
                    w.WriteAttributeString("objectid", Number(i + 1));
                    w.WriteEndElement();
                }

                w.WriteEndElement();
                w.WriteEndElement();
            }));
        }

        return output.ToArray();
    }

    /// <summary>
    /// The nearest to nothing a coordinate is written as itself: a millionth of a millimetre, a thousandth of the finest
    /// tolerance Swarf takes. Nearer is a rounding error of the mesher's (−5.999039E-32 where a face lies on a plane) and
    /// is written 0.
    /// </summary>
    public const float Nothing = 1e-6f;

    /// <summary>A number as a file holds it: the shortest that reads back to the same, with a point, in any culture, never
    /// with an exponent (some readers take none), and 0 where it is within <see cref="Nothing"/> of it.</summary>
    public static string Number(float value)
    {
        if (MathF.Abs(value) < Nothing)
        {
            return "0";
        }

        var shortest = value.ToString("R", CultureInfo.InvariantCulture);
        // Large or small enough for "R" to use an exponent: written out in full, to as many places as it has.
        return shortest.Contains('E', StringComparison.Ordinal) ? Written(shortest) : shortest;
    }

    // The shortest digits with the exponent written out as the point moved: "1.5E-05" is "0.000015", "1.2345679E+08"
    // "123456790" (the same digits, so the same number read back).
    private static string Written(string exponential)
    {
        var at = exponential.IndexOf('E', StringComparison.Ordinal);
        var mantissa = exponential[..at];
        var exponent = int.Parse(exponential[(at + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var negative = mantissa.StartsWith('-');
        var digits = mantissa.TrimStart('-');
        var point = digits.IndexOf('.', StringComparison.Ordinal);
        var whole = point < 0 ? digits.Length : point;
        digits = digits.Replace(".", "", StringComparison.Ordinal);
        var moved = whole + exponent;
        var text = moved <= 0 ? "0." + new string('0', -moved) + digits
            : moved >= digits.Length ? digits + new string('0', moved - digits.Length)
            : digits[..moved] + "." + digits[moved..];
        return (negative ? "-" : "") + text;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static byte[] Xml(Action<XmlWriter> write)
    {
        using var stream = new MemoryStream();
        // Line ends written as "\n" on every machine, so the file is the same everywhere.
        using (var w = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false, NewLineChars = "\n" }))
        {
            w.WriteStartDocument();
            write(w);
            w.WriteEndDocument();
        }

        return stream.ToArray();
    }

    private static void Entry(ZipArchive zip, string name, byte[] data)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = EntryTime;
        using var stream = entry.Open();
        stream.Write(data);
    }
}
