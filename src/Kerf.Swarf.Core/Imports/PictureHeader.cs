using System.Buffers.Binary;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// What a picture to draw over is (a PNG or a JPEG, the roadmap's "a reference image"), read from its header alone, before
/// anything decodes it: its kind and its size in pixels, checked against Swarf's bounds, so a picture that would take more
/// memory than a maker's machine can spare to decode is refused in a moment, never decoded. Nothing else of the file is read
/// here: the head that shows it decodes it (Avalonia's decoder, in the desktop and in the browser alike).
/// </summary>
public static class PictureHeader
{
    /// <summary>The largest picture file: 64 MB, past any photograph or scan a maker draws over.</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    /// <summary>The widest or tallest picture, in pixels.</summary>
    public const int MaxSide = 16_384;

    /// <summary>The most pixels: 64 million (a 256 MB picture decoded), past a 50-megapixel phone's photograph.</summary>
    public const long MaxPixels = 64_000_000;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>A picture's kind and size, or why it can't be shown (<see cref="ImportException"/>).</summary>
    public static (string Kind, int Width, int Height) Read(ReadOnlySpan<byte> bytes, string name)
    {
        if (bytes.Length > MaxBytes)
        {
            throw new ImportException("swarf.import-too-large", $"{name} is {Values.FileValue.Bytes(bytes.Length)}, larger than the {Values.FileValue.Bytes(MaxBytes)} Swarf draws over.",
                "Save it smaller (a picture to draw over needs a few thousand pixels at most).");
        }

        var (kind, width, height) = bytes.StartsWith(PngSignature) ? Png(bytes, name)
            : bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF ? Jpeg(bytes, name)
            : throw new ImportException("swarf.import-image-unreadable", $"{name} isn't a PNG or a JPEG picture Swarf can read.", "Save it as PNG or JPEG.");
        if (width <= 0 || height <= 0)
        {
            throw new ImportException("swarf.import-image-unreadable", $"{name} says it is a picture of no size.", "Save it again from the program that made it.");
        }

        if (width > MaxSide || height > MaxSide || (long)width * height > MaxPixels)
        {
            throw new ImportException("swarf.import-too-large",
                Invariant($"{name} is {width:N0} × {height:N0} pixels, more than Swarf draws over (at most {MaxSide:N0} a side and {MaxPixels / 1_000_000:N0} million pixels)."),
                "Save it smaller (a picture to draw over needs a few thousand pixels at most).");
        }

        return (kind, width, height);
    }

    // A PNG's size is in its first chunk, which must be its header.
    private static (string, int, int) Png(ReadOnlySpan<byte> bytes, string name)
    {
        if (bytes.Length < 24 || !bytes[12..16].SequenceEqual("IHDR"u8))
        {
            throw new ImportException("swarf.import-image-unreadable", $"{name} isn't a PNG Swarf can read: its header is missing.", "Save it again from the program that made it.");
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]);
        return ("png", (int)Math.Min(width, int.MaxValue), (int)Math.Min(height, int.MaxValue));
    }

    // A JPEG's size is in its frame's header (a SOF marker), after any number of other segments, each of which says its
    // length: walked segment by segment, every length checked before it is used, so the walk ends with the file.
    private static (string, int, int) Jpeg(ReadOnlySpan<byte> bytes, string name)
    {
        var at = 2;
        while (at + 4 <= bytes.Length)
        {
            if (bytes[at] != 0xFF)
            {
                break;
            }

            var marker = bytes[at + 1];
            if (marker == 0xFF)
            {
                at++; // fill before a marker
                continue;
            }

            if (marker is 0xD8 or 0x01 or >= 0xD0 and <= 0xD7)
            {
                at += 2; // a marker with no length
                continue;
            }

            if (marker is 0xD9 or 0xDA)
            {
                break; // the image's end, or its data, before any frame: no size
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 2)..]);
            if (length < 2 || at + 2 + length > bytes.Length)
            {
                break;
            }

            // Every start of frame but the arithmetic-coding table's (C8 is reserved, CC defines conditioning).
            if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
            {
                if (length < 7)
                {
                    break;
                }

                var height = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 5)..]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 7)..]);
                return ("jpeg", width, height);
            }

            at += 2 + length;
        }

        throw new ImportException("swarf.import-image-unreadable", $"{name} isn't a JPEG Swarf can read: its size isn't in it.", "Save it again from the program that made it.");
    }
}
