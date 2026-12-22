using System.Buffers.Binary;
using System.Text;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A TrueType font of two letters, written by hand so that a document can hold one in well under a kilobyte: I, a bar 200
/// wide and 700 high, and A, a triangle 600 wide and 700 high, in an em of 1000.
/// </summary>
internal static class TinyFont
{
    public static byte[] Bytes()
    {
        static byte[] Words(params int[] words)
        {
            var bytes = new byte[words.Length * 2];
            for (var i = 0; i < words.Length; i++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2), unchecked((ushort)words[i]));
            }

            return bytes;
        }

        // One closed path of straight lines, clockwise: every point on the curve, its steps as words.
        static byte[] Glyph(params (int X, int Y)[] points)
        {
            var steps = points.Select((p, i) => i == 0 ? p : (X: p.X - points[i - 1].X, Y: p.Y - points[i - 1].Y)).ToList();
            byte[] glyph =
            [
                .. Words(1, points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y), points.Length - 1, 0),
                .. points.Select(_ => (byte)1), .. Words([.. steps.Select(s => s.X)]), .. Words([.. steps.Select(s => s.Y)]),
            ];
            return [.. glyph, .. new byte[(4 - (glyph.Length % 4)) % 4]];
        }

        byte[][] glyphs = [Glyph((100, 0), (100, 700), (300, 700), (300, 0)), Glyph((100, 0), (100, 700), (300, 700), (300, 0)), Glyph((0, 0), (300, 700), (600, 0))];
        var places = new List<int> { 0 };
        places.AddRange(glyphs.Select(g => g.Length));
        for (var i = 1; i < places.Count; i++)
        {
            places[i] += places[i - 1];
        }

        (int Id, string Text)[] names = [(1, "Swarf Tiny"), (2, "Regular"), (4, "Swarf Tiny Regular")];
        var said = names.Select(n => Encoding.BigEndianUnicode.GetBytes(n.Text)).ToList();
        var name = new List<int> { 0, names.Length, 6 + (12 * names.Length) };
        for (var i = 0; i < names.Length; i++)
        {
            name.AddRange([3, 1, 0x409, names[i].Id, said[i].Length, said.Take(i).Sum(b => b.Length)]);
        }

        // A map from characters to glyphs in segments: A to 2, I to 1, and the end every such map has.
        var map = Words(0, 1, 3, 1, 0, 12, 4, 40, 0, 6, 4, 1, 2, 'A', 'I', 0xFFFF, 0, 'A', 'I', 0xFFFF, 2 - 'A', 1 - 'I', 1, 0, 0, 0);
        (string Tag, byte[] Data)[] tables =
        [
            ("cmap", map),
            ("glyf", [.. glyphs.SelectMany(g => g)]),
            ("head", Words(1, 0, 1, 0, 0, 0, 0x5F0F, 0x3CF5, 0, 1000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 600, 700, 0, 8, 2, 0, 0)),
            ("hhea", Words(1, 0, 800, -200, 0, 600, 0, 0, 600, 1, 0, 0, 0, 0, 0, 0, 0, 3)),
            ("hmtx", Words(400, 100, 400, 100, 600, 0)),
            ("loca", Words([.. places.Select(p => p / 2)])),
            ("maxp", Words(1, 0, 3, 4, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0)),
            ("name", [.. Words([.. name]), .. said.SelectMany(b => b)]),
        ];

        var file = new List<byte>(Words(1, 0, tables.Length, 128, 3, 0));
        var at = 12 + (16 * tables.Length);
        foreach (var (tag, data) in tables)
        {
            var sum = 0u;
            for (var i = 0; i < data.Length; i++)
            {
                sum += (uint)data[i] << (24 - (8 * (i % 4)));
            }

            file.AddRange([.. Encoding.ASCII.GetBytes(tag), .. Words((int)(sum >> 16), (int)(sum & 0xFFFF), at >> 16, at & 0xFFFF, data.Length >> 16, data.Length & 0xFFFF)]);
            at += (data.Length + 3) & ~3;
        }

        foreach (var (_, data) in tables)
        {
            file.AddRange([.. data, .. new byte[(4 - (data.Length % 4)) % 4]]);
        }

        return [.. file];
    }
}
