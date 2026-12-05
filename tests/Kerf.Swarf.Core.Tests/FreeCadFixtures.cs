using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// FreeCAD documents written by hand (C28): no FreeCAD-saved file is available to these tests and FreeCAD isn't installed
/// where they run, so each fixture is a zip laid out as FreeCAD's own documents are (Document.xml's <c>Objects</c> and
/// <c>ObjectData</c>, GuiDocument.xml's <c>ViewProviderData</c>, a shape per object as OCCT's text BREP, here written by
/// Kerf). They test Swarf's reading of that layout, not that the layout is FreeCAD's in every detail: the first real
/// document opened is the real test, and C28 says so.
/// </summary>
internal static class FreeCadFixtures
{
    /// <summary>An object of the document, as the fixture writes it.</summary>
    internal sealed record Fc(string Name, string Type)
    {
        public string? Label { get; init; }

        /// <summary>Its stored shape; null writes none (no Shape property, unless <see cref="ShapeFile"/> says otherwise).</summary>
        public Shape? Shape { get; init; }

        /// <summary>The shape's file name to write in Document.xml, where it differs from the entry written ("" for none).</summary>
        public string? ShapeFile { get; init; }

        /// <summary>The shape's bytes as stored, in place of Kerf's BREP of <see cref="Shape"/> (a damaged one).</summary>
        public byte[]? ShapeBytes { get; init; }

        /// <summary>Shown in GuiDocument.xml; null writes no Visibility there.</summary>
        public bool? Shown { get; init; } = true;

        /// <summary>The object's own Visibility in Document.xml (0.19 on); null writes none.</summary>
        public bool? Visible { get; init; }

        public string[] Group { get; init; } = [];

        /// <summary>The extensions FreeCAD writes for it (<c>App::OriginGroupExtension</c>, …); none writes no Extensions element,
        /// as a hand-made file may not.</summary>
        public string[] Extensions { get; init; } = [];

        /// <summary>Other properties' XML, written as they are.</summary>
        public string Extra { get; init; } = "";

        /// <summary>A placement (Px, Py, Pz, Q0..Q3) written as its Placement property.</summary>
        public double[]? Placement { get; init; }

        public bool Touched { get; init; }

        public bool Invalid { get; init; }

        public string? Error { get; init; }

        /// <summary>Its ShapeColor, packed as FreeCAD packs it (red, green, blue, then transparency or alpha).</summary>
        public uint? Colour { get; init; }
    }

    private static string X(string text) => SecurityElement.Escape(text);

    /// <summary>Kerf's text BREP of a shape, as FreeCAD stores each object's, or its binary BREP.</summary>
    internal static byte[] Brep(Shape shape, bool binary = false)
    {
        using var stream = new MemoryStream();
        Kerf.Exchange.Brep.Write(shape, stream, new Kerf.Exchange.BrepWriteOptions { Binary = binary });
        return stream.ToArray();
    }

    internal static string Document(IReadOnlyList<Fc> objects, string head = "SchemaVersion=\"4\" ProgramVersion=\"0.21.2R33771 (Git)\" FileVersion=\"1\"")
    {
        var s = new StringBuilder();
        s.Append("<?xml version='1.0' encoding='utf-8'?>\n<!--\n FreeCAD Document, see https://www.freecad.org for more information...\n-->\n");
        s.Append($"<Document {head}>\n");
        s.Append("    <Properties Count=\"1\" TransientCount=\"0\">\n        <Property name=\"Label\" type=\"App::PropertyString\" status=\"1\">\n            <String value=\"Unnamed\"/>\n        </Property>\n    </Properties>\n");
        s.Append($"    <Objects Count=\"{objects.Count}\" Dependencies=\"1\">\n");
        for (var i = 0; i < objects.Count; i++)
        {
            var o = objects[i];
            s.Append($"        <Object type=\"{X(o.Type)}\" name=\"{X(o.Name)}\" id=\"{i + 1000}\" ");
            if (o.Touched)
            {
                s.Append("Touched=\"1\" ");
            }

            if (o.Invalid)
            {
                s.Append("Invalid=\"1\" ");
                if (o.Error is { } error)
                {
                    s.Append($"Error=\"{X(error)}\" ");
                }
            }

            s.Append("/>\n");
        }

        s.Append("    </Objects>\n");
        s.Append($"    <ObjectData Count=\"{objects.Count}\">\n");

        // Every PartDesign feature in a Body links back to it by `_Body` (PartDesign::Feature's App::PropertyLinkHidden, in
        // PartDesign/App/Feature.h), as FreeCAD writes it; sketches, datums and binders aren't PartDesign::Features.
        var bodyOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var body in objects.Where(o => o.Type.StartsWith("PartDesign::Body", StringComparison.Ordinal)))
        {
            foreach (var member in body.Group)
            {
                bodyOf.TryAdd(member, body.Name);
            }
        }

        foreach (var o in objects)
        {
            s.Append($"        <Object name=\"{X(o.Name)}\"{(o.Extensions.Length > 0 ? " Extensions=\"True\"" : "")}>\n");
            if (o.Extensions.Length > 0)
            {
                s.Append($"            <Extensions Count=\"{o.Extensions.Length}\">\n");
                foreach (var extension in o.Extensions)
                {
                    s.Append($"                <Extension type=\"{X(extension)}\" name=\"{X(extension.Split("::")[^1])}\">\n                </Extension>\n");
                }

                s.Append("            </Extensions>\n");
            }

            s.Append("            <Properties Count=\"9\" TransientCount=\"0\">\n");
            s.Append($"                <Property name=\"Label\" type=\"App::PropertyString\">\n                    <String value=\"{X(o.Label ?? o.Name)}\"/>\n                </Property>\n");
            if (o.Group.Length > 0)
            {
                s.Append($"                <Property name=\"Group\" type=\"App::PropertyLinkList\">\n                    <LinkList count=\"{o.Group.Length}\">\n");
                foreach (var m in o.Group)
                {
                    s.Append($"                        <Link value=\"{X(m)}\"/>\n");
                }

                s.Append("                    </LinkList>\n                </Property>\n");
            }

            if (o.Placement is { } p)
            {
                s.Append(string.Create(CultureInfo.InvariantCulture,
                    $"                <Property name=\"Placement\" type=\"App::PropertyPlacement\">\n                    <PropertyPlacement Px=\"{p[0]:R}\" Py=\"{p[1]:R}\" Pz=\"{p[2]:R}\" Q0=\"{p[3]:R}\" Q1=\"{p[4]:R}\" Q2=\"{p[5]:R}\" Q3=\"{p[6]:R}\"{AngleAndAxis(p)}/>\n                </Property>\n"));
            }

            var file = o.ShapeFile ?? (o.Shape is not null || o.ShapeBytes is not null ? $"PartShape{o.Name}.brp" : null);
            if (file is not null)
            {
                s.Append($"                <Property name=\"Shape\" type=\"Part::PropertyPartShape\">\n                    <Part {(file.Length == 0 ? "" : $"file=\"{X(file)}\"")}/>\n                </Property>\n");
            }

            if (o.Visible is { } visible)
            {
                s.Append($"                <Property name=\"Visibility\" type=\"App::PropertyBool\" status=\"16\">\n                    <Bool value=\"{(visible ? "true" : "false")}\"/>\n                </Property>\n");
            }

            if (bodyOf.TryGetValue(o.Name, out var owner) && IsPartDesignFeature(o.Type) && !o.Extra.Contains("\"_Body\"", StringComparison.Ordinal))
            {
                s.Append($"                <Property name=\"_Body\" type=\"App::PropertyLinkHidden\">\n                    <Link value=\"{X(owner)}\"/>\n                </Property>\n");
            }

            s.Append(o.Extra);
            s.Append("            </Properties>\n        </Object>\n");
        }

        s.Append("    </ObjectData>\n</Document>\n");
        return s.ToString();
    }

    // A PartDesign::Feature (a Pad, a Pocket, a Fillet, a Boolean…), not a Body, a datum or a binder, which aren't.
    private static bool IsPartDesignFeature(string type) =>
        type.StartsWith("PartDesign::", StringComparison.Ordinal) &&
        !new[] { "PartDesign::Body", "PartDesign::Plane", "PartDesign::Line", "PartDesign::Point", "PartDesign::CoordinateSystem", "PartDesign::ShapeBinder", "PartDesign::SubShapeBinder" }
            .Any(k => type.StartsWith(k, StringComparison.Ordinal));

    // The same rotation by angle and axis, as FreeCAD writes it beside the quaternion (and reads first): none where the
    // quaternion has no length, which FreeCAD never writes, so that a test of one reads the quaternion.
    private static string AngleAndAxis(double[] p)
    {
        var length = Math.Sqrt((p[3] * p[3]) + (p[4] * p[4]) + (p[5] * p[5]) + (p[6] * p[6]));
        if (!(length > 1e-12))
        {
            return "";
        }

        var angle = 2 * Math.Acos(Math.Clamp(p[6] / length, -1, 1));
        var sine = Math.Sin(angle / 2);
        var (x, y, z) = Math.Abs(sine) < 1e-12 ? (0.0, 0.0, 1.0) : (p[3] / length / sine, p[4] / length / sine, p[5] / length / sine);
        return string.Create(CultureInfo.InvariantCulture, $" A=\"{angle:R}\" Ox=\"{x:R}\" Oy=\"{y:R}\" Oz=\"{z:R}\"");
    }

    internal static string Gui(IReadOnlyList<Fc> objects)
    {
        var s = new StringBuilder();
        s.Append("<?xml version='1.0' encoding='utf-8'?>\n<GuiDocument SchemaVersion=\"1\" HasExpansion=\"1\">\n");
        s.Append($"    <ViewProviderData Count=\"{objects.Count}\">\n");
        foreach (var o in objects)
        {
            s.Append($"        <ViewProvider name=\"{X(o.Name)}\" expanded=\"0\">\n            <Properties Count=\"3\" TransientCount=\"0\">\n");
            if (o.Shown is { } shown)
            {
                s.Append($"                <Property name=\"Visibility\" type=\"App::PropertyBool\">\n                    <Bool value=\"{(shown ? "true" : "false")}\"/>\n                </Property>\n");
            }

            s.Append(string.Create(CultureInfo.InvariantCulture,
                $"                <Property name=\"ShapeColor\" type=\"App::PropertyColor\">\n                    <PropertyColor value=\"{o.Colour ?? 3435973887u}\"/>\n                </Property>\n"));
            s.Append("            </Properties>\n        </ViewProvider>\n");
        }

        s.Append("    </ViewProviderData>\n    <Camera settings=\"\"/>\n</GuiDocument>\n");
        return s.ToString();
    }

    /// <summary>A zip of named entries, in the order given.</summary>
    internal static byte[] Zip(IEnumerable<(string Name, byte[] Bytes)> entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var w = entry.Open();
                w.Write(bytes);
            }
        }

        return stream.ToArray();
    }

    /// <summary>A FreeCAD document of these objects: Document.xml, GuiDocument.xml (unless left out) and each shape's BREP.</summary>
    internal static byte[] Fcstd(IReadOnlyList<Fc> objects, bool gui = true, string? head = null, params (string Name, byte[] Bytes)[] more)
    {
        var entries = new List<(string, byte[])> { ("Document.xml", Encoding.UTF8.GetBytes(head is null ? Document(objects) : Document(objects, head))) };
        if (gui)
        {
            entries.Add(("GuiDocument.xml", Encoding.UTF8.GetBytes(Gui(objects))));
        }

        foreach (var o in objects)
        {
            if (o.ShapeBytes is { } stored)
            {
                entries.Add(($"PartShape{o.Name}.brp", stored));
            }
            else if (o.Shape is { } shape)
            {
                entries.Add(($"PartShape{o.Name}.brp", Brep(shape)));
            }
        }

        entries.AddRange(more);
        return Zip(entries);
    }
}
