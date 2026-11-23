using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Kerf.Swarf.Viewer.Drawing;

/// <summary>
/// A picture's pixels to draw (a reference image's), decoded by Avalonia's own decoder, which both heads have (Skia, in the
/// desktop and in the browser), so no package is added for it. Its header has been checked against Swarf's bounds before
/// it gets here (<c>PictureHeader</c>); it is decoded no wider or taller than <see cref="MaxSide"/>, which is as sharp as a
/// screen shows a picture and as large as every graphics card takes, so a large photograph costs a few tens of megabytes,
/// not hundreds.
/// </summary>
public static class AvaloniaPictures
{
    /// <summary>The widest or tallest a picture is decoded to.</summary>
    public const int MaxSide = 4096;

    /// <summary>A PNG's or JPEG's pixels, RGBA top row first, not premultiplied, turned upright by its EXIF orientation
    /// (1 to 8; <paramref name="width"/> and <paramref name="height"/> are its stored size); null where it can't be decoded
    /// (said by its caller, never as the decoder's own words).</summary>
    public static (byte[] Rgba, int Width, int Height)? Decode(ReadOnlyMemory<byte> bytes, int width, int height, int orientation = 1)
    {
        if (Decoded(bytes, width, height) is not { } stored)
        {
            return null;
        }

        return orientation is >= 2 and <= 8 ? Upright(stored, orientation) : stored;
    }

    /// <summary>
    /// Pixels turned upright by an EXIF orientation: each pixel of the upright picture from the stored one it shows (2 a
    /// mirror, 3 a half turn, 4 a flip, 5 a transpose, 6 a quarter turn clockwise, 7 a transverse, 8 a quarter turn the
    /// other way).
    /// </summary>
    public static (byte[] Rgba, int Width, int Height) Upright((byte[] Rgba, int Width, int Height) stored, int orientation)
    {
        var (w, h) = (stored.Width, stored.Height);
        var (uw, uh) = orientation >= 5 ? (h, w) : (w, h);
        var rgba = new byte[uw * uh * 4];
        for (var y = 0; y < uh; y++)
        {
            for (var x = 0; x < uw; x++)
            {
                var (sx, sy) = orientation switch
                {
                    2 => (w - 1 - x, y),
                    3 => (w - 1 - x, h - 1 - y),
                    4 => (x, h - 1 - y),
                    5 => (y, x),
                    6 => (y, h - 1 - x),
                    7 => (w - 1 - y, h - 1 - x),
                    8 => (w - 1 - y, x),
                    _ => (x, y),
                };
                Buffer.BlockCopy(stored.Rgba, ((sy * w) + sx) * 4, rgba, ((y * uw) + x) * 4, 4);
            }
        }

        return (rgba, uw, uh);
    }

    private static (byte[] Rgba, int Width, int Height)? Decoded(ReadOnlyMemory<byte> bytes, int width, int height)
    {
        try
        {
            using var stream = new MemoryStream(bytes.ToArray(), writable: false);
            // Decoded straight to the size it is drawn at, where it is larger, keeping its shape.
            using var decoded = width > MaxSide || height > MaxSide
                ? width >= height
                    ? Bitmap.DecodeToWidth(stream, MaxSide, BitmapInterpolationMode.HighQuality)
                    : Bitmap.DecodeToHeight(stream, MaxSide, BitmapInterpolationMode.HighQuality)
                : new Bitmap(stream);
            var size = decoded.PixelSize;
            using var target = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
            using (var buffer = target.Lock())
            {
                decoded.CopyPixels(buffer);
                var rgba = new byte[size.Width * size.Height * 4];
                for (var row = 0; row < size.Height; row++)
                {
                    Marshal.Copy(buffer.Address + (row * buffer.RowBytes), rgba, row * size.Width * 4, size.Width * 4);
                }

                return (rgba, size.Width, size.Height);
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or IOException or OutOfMemoryException)
        {
            return null;
        }
    }
}
