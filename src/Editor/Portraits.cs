// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Editor;

/// <summary>The pictures of the figures: data/portrait-SEX-FIGURE.png, made by tools/portraits.py. data/portraits.json says how far down the top of the head
/// and the waistband are in each.</summary>
internal static class Portraits
{
    /// <summary>The strip Kiln writes a tile's name on, over the lower edge of the picture, in units.</summary>
    public const float NameStrip = 30;

    // in pixels of the pictures: their middle, which an upright tile shows, how much of the trousers is to be seen above the name, and what stays free over the head
    private const int Middle = 512, Trousers = 10, OverHead = 8;

    // The background is an even, dark one at the sides, and nobody reaches into the outer 76 pixels: that much more can be shown on each side, as its mirror image.
    private const float Widest = 1.22f;

    private static readonly Dictionary<string, Dictionary<string, int[]>> Marks =
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int[]>>>(OwnFiles.Text("portraits.json"))!;

    /// <summary>One for each figure of the book in a tile's form, two pixels for a unit: all a screen 2160 high can show.</summary>
    public static IReadOnlyList<EditorImage> Of(FigureBook book, BodyType body, (float Width, float Height) tile) =>
    [
        .. book.Picks.Select(pick =>
        {
            var sex = body == BodyType.Male ? "male" : "female";
            var picture = ReadPng(OwnFiles.Bytes($"portrait-{sex}-{pick.Id}.png"));
            var (left, top, wide) = Cut(Marks[sex], pick.Id, picture.Width, picture.Height, tile);
            return Scaled(picture.Rgba, picture.Width, picture.Height, left, top, wide / (2 * tile.Width), (int)MathF.Round(2 * tile.Width), (int)MathF.Round(2 * tile.Height));
        }),
    ];

    /// <summary>Which part of a picture a tile shows, in the picture's pixels; its height follows from the tile's form. The head always stays, and the name covers
    /// nobody's waistband. A higher tile loses the sides, a lower one the lower edge. In one so low that this isn't enough, all six lose some of what is empty over
    /// the head, at most all of it but a quarter of the difference in height: a short figure is still the shorter one. A tile about as wide as it is high shows
    /// more background to the sides, at the barber some more than the picture has: its edge is mirrored there ("Left" is below 0 then).</summary>
    internal static (float Left, float Top, float Width) Cut(IReadOnlyDictionary<string, int[]> marks, string id, int width, int height, (float Width, float Height) tile)
    {
        var (highest, lowest) = (marks.Values.Min(m => m[0]), marks.Values.Max(m => m[0]));
        var needed = marks.Values.Max(m => m[1] - m[0]) + OverHead + Trousers + (lowest - highest) / 4f;
        var free = tile.Height - NameStrip;
        var wide = MathF.Min(Middle, height * tile.Width / tile.Height);
        wide = MathF.Min(Widest * width, MathF.Max(wide, needed * tile.Width / free));
        var seen = wide * free / tile.Width;
        var share = Math.Clamp(marks.Values.Max(m => (m[1] + Trousers - seen) / Empty(m[0])), 0, 1);
        var top = Math.Clamp(share * Empty(marks[id][0]), 0, MathF.Max(0, height - wide * tile.Height / tile.Width));
        return ((width - wide) / 2, top, wide);

        float Empty(int head) => MathF.Max(1, head - OverHead - (head - highest) / 4f);
    }

    // Each new pixel is mixed of the four around its middle. The step is close to 1, so none is left out.
    private static EditorImage Scaled(byte[] from, int width, int height, float left, float top, float step, int newWidth, int newHeight)
    {
        var to = new byte[newWidth * newHeight * 4];
        for (var y = 0; y < newHeight; y++)
        {
            var (above, down) = Place(top, y, height);
            for (var x = 0; x < newWidth; x++)
            {
                var (before, right) = Place(left, x, width);
                int a = (above * width + before) * 4, b = a + width * 4, at = (y * newWidth + x) * 4;
                for (var c = 0; c < 4; c++)
                    to[at + c] = (byte)((from[a + c] * (1 - right) + from[a + 4 + c] * right) * (1 - down) + (from[b + c] * (1 - right) + from[b + 4 + c] * right) * down + .5f);
            }
        }
        return EditorImage.FromRgba(newWidth, newHeight, to);

        (int First, float Share) Place(float start, int i, int size)
        {
            var at = MathF.Abs(start + (i + .5f) * step - .5f);
            at = Math.Clamp(MathF.Min(at, 2 * (size - 1) - at), 0, size - 1);
            var first = Math.Min((int)at, size - 2);
            return (first, at - first);
        }
    }

    /// <summary>Reads a PNG of 8 bit RGB that isn't interlaced. Kiln only takes the bytes of a picture.</summary>
    internal static (int Width, int Height, byte[] Rgba) ReadPng(ReadOnlySpan<byte> file)
    {
        int width = 0, height = 0;
        using var packed = new MemoryStream();
        for (var at = 8; at < file.Length;)
        {
            var body = file.Slice(at + 8, BinaryPrimitives.ReadInt32BigEndian(file[at..]));
            if (file.Slice(at + 4, 4).SequenceEqual("IHDR"u8))
            {
                width = BinaryPrimitives.ReadInt32BigEndian(body);
                height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                if (body[8] != 8 || body[9] != 2 || body[12] != 0) throw new InvalidDataException("only a PNG of 8 bit RGB, not interlaced, can be read");
            }
            else if (file.Slice(at + 4, 4).SequenceEqual("IDAT"u8)) packed.Write(body);
            at += body.Length + 12;
        }

        packed.Position = 0;
        using var bytes = new ZLibStream(packed, CompressionMode.Decompress);
        var rgba = new byte[width * height * 4];
        byte[] line = new byte[width * 3 + 1], above = new byte[line.Length];      // the first byte of a line says how it is packed
        for (var y = 0; y < height; y++)
        {
            bytes.ReadExactly(line);
            for (var i = 1; i < line.Length; i++)
            {
                int left = i > 3 ? line[i - 3] : 0, up = above[i], corner = i > 3 ? above[i - 3] : 0;
                line[i] += (byte)(line[0] switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, _ => Nearest(left, up, corner) });
            }
            for (var x = 0; x < width; x++)
            {
                var to = rgba.AsSpan((y * width + x) * 4, 4);
                line.AsSpan(x * 3 + 1, 3).CopyTo(to);
                to[3] = 255;
            }
            (line, above) = (above, line);
        }
        return (width, height, rgba);

        static int Nearest(int left, int up, int corner)
        {
            int guess = left + up - corner, toLeft = Math.Abs(guess - left), toUp = Math.Abs(guess - up), toCorner = Math.Abs(guess - corner);
            return toLeft <= toUp && toLeft <= toCorner ? left : toUp <= toCorner ? up : corner;
        }
    }
}
