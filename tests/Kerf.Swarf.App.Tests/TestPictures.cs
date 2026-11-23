using System.Buffers.Binary;
using System.IO.Compression;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Pictures for the tests, made here byte by byte as the PNG specification lays them out (a header, the rows filtered by
/// none and compressed, the end), so the same bytes come out on every machine and nothing is fetched or kept as a file.
/// </summary>
internal static class TestPictures
{
    /// <summary>A PNG of RGBA pixels, each from a function of its place (x across, y down).</summary>
    public static byte[] Png(int width, int height, Func<int, int, (byte R, byte G, byte B, byte A)> pixel)
    {
        var raw = new byte[height * (1 + (width * 4))];
        for (var y = 0; y < height; y++)
        {
            var row = y * (1 + (width * 4));
            raw[row] = 0; // no filter
            for (var x = 0; x < width; x++)
            {
                var (r, g, b, a) = pixel(x, y);
                (raw[row + 1 + (x * 4)], raw[row + 2 + (x * 4)], raw[row + 3 + (x * 4)], raw[row + 4 + (x * 4)]) = (r, g, b, a);
            }
        }

        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(raw);
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9], header[10], header[11], header[12]) = (8, 6, 0, 0, 0); // 8 bits, RGBA, deflate, no filter, not interlaced
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>A plain picture of one colour.</summary>
    public static byte[] Png(int width, int height) => Png(width, height, (_, _) => (200, 120, 40, 255));

    private static void Chunk(Stream png, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        png.Write(length);
        var typed = new byte[4 + data.Length];
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(typed, 0);
        data.CopyTo(typed, 4);
        png.Write(typed);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc(typed));
        png.Write(crc);
    }

    // The CRC-32 PNG's chunks carry, worked bit by bit (a test's pictures are small).
    private static uint Crc(byte[] bytes)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            c ^= b;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
        }

        return c ^ 0xFFFFFFFFu;
    }
}
