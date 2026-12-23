using System.Buffers.Binary;
using System.IO.Compression;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Pictures for the tests, made here byte by byte as the PNG specification lays them out (a header, the rows filtered by
/// none and compressed, the end), so the same bytes come out on every machine and nothing is fetched or kept as a file.
/// </summary>
internal static class TestPictures
{
    /// <summary>
    /// A PNG of RGBA pixels, each from a function of its place (x across, y down); with an EXIF orientation (an eXIf chunk),
    /// stored interlaced (Adam7's seven passes), or animated (an APNG of two frames, its first the ordinary image).
    /// </summary>
    public static byte[] Png(int width, int height, Func<int, int, (byte R, byte G, byte B, byte A)> pixel, int? orientation = null, bool interlaced = false, bool animated = false)
    {
        // The rows of each pass, each filtered by none: one pass of every row, or Adam7's seven.
        (int X, int Y, int Dx, int Dy)[] passes = interlaced
            ? [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)]
            : [(0, 0, 1, 1)];
        using var raw = new MemoryStream();
        foreach (var (px, py, dx, dy) in passes)
        {
            if (px >= width)
            {
                continue;
            }

            for (var y = py; y < height; y += dy)
            {
                raw.WriteByte(0); // no filter
                for (var x = px; x < width; x += dx)
                {
                    var (r, g, b, a) = pixel(x, y);
                    raw.Write([r, g, b, a]);
                }
            }
        }

        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(raw.ToArray());
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9], header[10], header[11], header[12]) = (8, 6, 0, 0, (byte)(interlaced ? 1 : 0)); // 8 bits, RGBA, deflate, no filter
        Chunk(png, "IHDR", header);
        if (orientation is { } o)
        {
            Chunk(png, "eXIf", Tiff(o));
        }

        if (animated)
        {
            var control = new byte[8];
            BinaryPrimitives.WriteInt32BigEndian(control, 2); // two frames
            Chunk(png, "acTL", control);
            Chunk(png, "fcTL", Frame(0, width, height));
        }

        Chunk(png, "IDAT", compressed.ToArray());
        if (animated)
        {
            // The second frame: the same pixels again, as a frame's data (its sequence number, then the compressed rows).
            Chunk(png, "fcTL", Frame(1, width, height));
            var data = new byte[4 + compressed.Length];
            BinaryPrimitives.WriteInt32BigEndian(data, 2);
            compressed.ToArray().CopyTo(data, 4);
            Chunk(png, "fdAT", data);
        }

        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    // An APNG frame's control: its number, its size, at its place, shown a tenth of a second.
    private static byte[] Frame(int sequence, int width, int height)
    {
        var f = new byte[26];
        BinaryPrimitives.WriteInt32BigEndian(f, sequence);
        BinaryPrimitives.WriteInt32BigEndian(f.AsSpan(4), width);
        BinaryPrimitives.WriteInt32BigEndian(f.AsSpan(8), height);
        BinaryPrimitives.WriteUInt16BigEndian(f.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16BigEndian(f.AsSpan(22), 10);
        return f;
    }

    /// <summary>EXIF's TIFF data holding an orientation alone, big-endian, as cameras write it.</summary>
    public static byte[] Tiff(int orientation) =>
        [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, 0, 0, 0, 0];

    /// <summary>A JPEG, 40 × 20, its left half red and its right half blue (written by an image program, kept here as it was).</summary>
    public static byte[] HalvesJpeg { get; } = Convert.FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAIBAQEBAQIBAQECAgICAgQDAgICAgUEBAMEBgUGBgYFBgYGBwkIBgcJBwYGCAsICQoKCgoKBggLDAsKDAkKCgr/2wBDAQICAgICAgUDAwUKBwYHCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgr/wAARCAAUACgDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD4vooor+Uz/fw8h/aq/wCYD/29f+0a8hr179qr/mA/9vX/ALRryGv9/voS/wDKMWQf9zX/AKm4k/xD+l9/ykTnf/ct/wComHCiiiv6qP5rPryiiiv+Vc/6UDyH9qr/AJgP/b1/7RryGiiv9/voS/8AKMWQf9zX/qbiT/EP6X3/ACkTnf8A3Lf+omHCiiiv6qP5rP/Z");

    /// <summary>A JPEG with an EXIF orientation: an APP1 segment of EXIF put after its start.</summary>
    public static byte[] WithOrientation(byte[] jpeg, int orientation)
    {
        var tiff = Tiff(orientation);
        var segment = new byte[4 + 6 + tiff.Length];
        (segment[0], segment[1]) = (0xFF, 0xE1);
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(segment.Length - 2));
        "Exif\0\0"u8.CopyTo(segment.AsSpan(4));
        tiff.CopyTo(segment, 10);
        return [.. jpeg[..2], .. segment, .. jpeg[2..]];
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
