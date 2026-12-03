using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Kerf.Swarf.Scene;

/// <summary>One body a program shows (docs/vscode-extension.md): its name, and its mesh or why it has none.</summary>
public sealed record SceneBody(string Name, SceneItem? Item, string? Error)
{
    /// <summary>What the viewer says beside a body it shows, where it can't be trusted as drawn (a shape Kerf can't bound,
    /// C32); null where nothing.</summary>
    public string? Warning { get; init; }

    public static SceneBody Of(string name, SceneItem item) => new(name, item, null);

    /// <summary>A body that couldn't be meshed, shown as an error rather than left out.</summary>
    public static SceneBody Failed(string name, string error) => new(name, null, error);
}

/// <summary>A scene file that can't be read: not one, too new, or cut short.</summary>
public sealed class SceneFileException(string message) : Exception(message);

/// <summary>
/// Scenes as bytes (docs/vscode-extension.md), as <c>Kerf.Swarf.Show</c> sends them to the viewer: bodies already meshed,
/// so the reader needs no Kerf, keeping Kerf's numbering (C17). Little-endian: "SWSC", the format's version (a
/// ushort), the body count, then each body's name and either its arrays as <see cref="SceneItem"/> holds them (kind 0),
/// an error (1), or, from version 2, its arrays and a warning (2). A scene with no warning is written as version 1, so a
/// viewer that reads only version 1 still reads it. Arrays are copied as they lie in memory, which is little-endian on everything Swarf runs on (x64, Arm64,
/// WebAssembly). A reader refuses a newer version by saying so, never reading it wrongly.
/// </summary>
public static class SceneFile
{
    /// <summary>The newest version this code writes and reads: 2 where a body carries a warning, else 1.</summary>
    public const ushort Version = 2;

    private static ReadOnlySpan<byte> Magic => "SWSC"u8;

    public static byte[] Write(IReadOnlyList<SceneBody> bodies)
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Magic);
            w.Write(bodies.Any(b => b.Item is not null && b.Warning is not null) ? Version : (ushort)1);
            w.Write(bodies.Count);
            foreach (var body in bodies)
            {
                w.Write(body.Name);
                if (body.Item is { } item)
                {
                    w.Write(body.Warning is null ? (byte)0 : (byte)2);
                    Array(w, item.Vertices);
                    Array(w, item.Indices);
                    Array(w, item.FaceTriangles);
                    Array(w, item.EdgePoints);
                    Array(w, item.EdgeSegments);
                    Array(w, item.Points);
                    if (body.Warning is { } warning)
                    {
                        w.Write(warning);
                    }
                }
                else
                {
                    w.Write((byte)1);
                    w.Write(body.Error ?? "It couldn't be shown.");
                }
            }
        }

        return stream.ToArray();
    }

    /// <summary>Reads a scene, each body's item given its place as its id ("0", "1", ...), as names may repeat.</summary>
    public static IReadOnlyList<SceneBody> Read(ReadOnlySpan<byte> bytes)
    {
        var r = new Reader(bytes);
        if (bytes.Length < 6 || !bytes[..4].SequenceEqual(Magic))
        {
            throw new SceneFileException("This isn't a Swarf scene.");
        }

        r.Skip(4);
        var version = r.UShort();
        if (version > Version)
        {
            throw new SceneFileException(
                $"This scene is in format {version}, newer than this viewer reads ({Version}): update the Swarf extension, or use the Kerf.Swarf.Show that matches it.");
        }

        var count = r.Int();
        if (count < 0 || count > bytes.Length)
        {
            throw new SceneFileException("This scene is damaged: its body count is wrong.");
        }

        var bodies = new List<SceneBody>(count);
        for (var i = 0; i < count; i++)
        {
            var name = r.String();
            switch (r.Byte())
            {
                case var kind and (0 or 2) when kind == 0 || version >= 2:
                    var vertices = r.Array<float>();
                    var indices = r.Array<uint>();
                    var faceTriangles = r.Array<int>();
                    var edgePoints = r.Array<float>();
                    var edgeSegments = r.Array<int>();
                    var points = r.Array<Vector3>();
                    var warned = kind == 2 ? r.String() : null;
                    try
                    {
                        bodies.Add(SceneBody.Of(name, new SceneItem(i.ToString(System.Globalization.CultureInfo.InvariantCulture), vertices, indices,
                                                                    faceTriangles, edgePoints, edgeSegments, points)) with { Warning = warned });
                    }
                    catch (ArgumentException e)
                    {
                        throw new SceneFileException($"This scene is damaged: {name}: {e.Message}");
                    }

                    break;
                case 1:
                    bodies.Add(SceneBody.Failed(name, r.String()));
                    break;
                default:
                    throw new SceneFileException($"This scene is damaged: {name} is of no kind it knows.");
            }
        }

        if (!r.AtEnd)
        {
            throw new SceneFileException("This scene is damaged: there's more after its last body.");
        }

        return bodies;
    }

    private static void Array<T>(BinaryWriter w, T[] values) where T : unmanaged
    {
        w.Write(values.Length);
        w.Write(MemoryMarshal.AsBytes(values.AsSpan()));
    }

    /// <summary>Reads little-endian values, saying so if the bytes run out.</summary>
    private ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        private readonly ReadOnlySpan<byte> _bytes = bytes;
        private int _at;

        public readonly bool AtEnd => _at == _bytes.Length;

        private ReadOnlySpan<byte> Take(int count)
        {
            if (count < 0 || count > _bytes.Length - _at)
            {
                throw new SceneFileException("This scene is cut short.");
            }

            var span = _bytes.Slice(_at, count);
            _at += count;
            return span;
        }

        public void Skip(int count) => Take(count);
        public byte Byte() => Take(1)[0];
        public ushort UShort() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        public int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

        /// <summary>A string as BinaryWriter writes one: its UTF-8 length as a 7-bit encoded number, then the bytes.</summary>
        public string String()
        {
            var length = 0;
            for (var shift = 0; ; shift += 7)
            {
                if (shift > 28)
                {
                    throw new SceneFileException("This scene is damaged: a name's length is wrong.");
                }

                var b = Byte();
                length |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                {
                    break;
                }
            }

            return Encoding.UTF8.GetString(Take(length));
        }

        public T[] Array<T>() where T : unmanaged
        {
            var count = Int();
            var size = Marshal.SizeOf<T>();
            if (count < 0 || (long)count * size > _bytes.Length - _at)
            {
                throw new SceneFileException("This scene is cut short.");
            }

            return MemoryMarshal.Cast<byte, T>(Take(count * size)).ToArray();
        }
    }
}
