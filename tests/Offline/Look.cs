// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.IO.Compression;

namespace RefinedBodies.Offline;

/// <summary>Writes pictures to the repository's look/ folder, for a person to judge.</summary>
internal static class Look
{
    public static string Folder { get; } = Find();

    public static void Save(string name, int width, int height, ReadOnlySpan<byte> rgba)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            for (var y = 0; y < height; y++)
            {
                zlib.WriteByte(0);
                zlib.Write(rgba.Slice(y * width * 4, width * 4));
            }
        using var file = File.Create(Path.Combine(Folder, name));
        Png(file, width, height, colourType: 6, [packed.ToArray()]);
    }

    /// <param name="packed">The lines, packed; one or more pieces of them.</param>
    public static void Png(Stream file, int width, int height, byte colourType, IEnumerable<byte[]> packed)
    {
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = colourType;
        Chunk(file, "IHDR", header);
        foreach (var piece in packed) Chunk(file, "IDAT", piece);
        Chunk(file, "IEND", []);
    }

    private static void Chunk(Stream to, string type, byte[] body)
    {
        Span<byte> number = stackalloc byte[4];
        byte[] all = [.. System.Text.Encoding.ASCII.GetBytes(type), .. body];
        BinaryPrimitives.WriteInt32BigEndian(number, body.Length);
        to.Write(number);
        to.Write(all);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(all));
        to.Write(number);
    }

    private static uint Crc(byte[] bytes)
    {
        var crc = uint.MaxValue;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    private static string Find()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (at is not null && !File.Exists(Path.Combine(at.FullName, "RefinedBodies.csproj"))) at = at.Parent;
        var folder = Path.Combine(at?.FullName ?? AppContext.BaseDirectory, "look");
        Directory.CreateDirectory(folder);
        return folder;
    }
}
