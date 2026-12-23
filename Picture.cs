using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Xivglam;

internal sealed class Picture
{
    private const int Largest = 8192;

    public Picture(int width, int height, byte[] pixels)
    {
        if (width is < 1 or > Largest || height is < 1 or > Largest || pixels.Length < width * height * 4)
            throw new InvalidDataException($"No picture of {width} x {height} in {pixels.Length} bytes.");
        (Width, Height, Pixels) = (width, height, pixels);
    }

    public int Width { get; }

    public int Height { get; }

    public byte[] Pixels { get; }

    public Picture Under(params ReadOnlySpan<Picture?> layers)
    {
        var result = Pixels.AsSpan(0, Width * Height * 4).ToArray();
        foreach (var layer in layers)
        {
            if (layer == null) continue;
            var top = layer.Resize(Width, Height).Pixels;
            for (var i = 0; i < result.Length; i += 4)
            {
                int alpha = top[i + 3];
                if (alpha == 0) continue;
                for (var c = i; c < i + 3; c++) result[c] = (byte)((top[c] * alpha + result[c] * (255 - alpha) + 127) / 255);
                result[i + 3] = (byte)(alpha + result[i + 3] * (255 - alpha) / 255);
            }
        }

        return new Picture(Width, Height, result);
    }

    public Picture Resize(int width, int height)
    {
        if (width == Width && height == Height) return this;
        var across = Shares(Width, width);
        var down = Shares(Height, height);

        var rows = new float[width * Height * 4];
        for (int y = 0, to = 0; y < Height; y++)
        {
            for (var x = 0; x < width; x++, to += 4)
            {
                var (first, shares) = across[x];
                float blue = 0, green = 0, red = 0, alpha = 0;
                for (int k = 0, from = (y * Width + first) * 4; k < shares.Length; k++, from += 4)
                {
                    var share = shares[k] * Pixels[from + 3];
                    blue += share * Pixels[from];
                    green += share * Pixels[from + 1];
                    red += share * Pixels[from + 2];
                    alpha += share;
                }

                (rows[to], rows[to + 1], rows[to + 2], rows[to + 3]) = (blue, green, red, alpha);
            }
        }

        var result = new byte[width * height * 4];
        for (int y = 0, to = 0; y < height; y++)
        {
            var (first, shares) = down[y];
            for (var x = 0; x < width; x++, to += 4)
            {
                float blue = 0, green = 0, red = 0, alpha = 0;
                for (int k = 0, from = (first * width + x) * 4; k < shares.Length; k++, from += width * 4)
                {
                    blue += shares[k] * rows[from];
                    green += shares[k] * rows[from + 1];
                    red += shares[k] * rows[from + 2];
                    alpha += shares[k] * rows[from + 3];
                }

                if (alpha < 0.5f) continue;
                result[to] = Level(blue / alpha);
                result[to + 1] = Level(green / alpha);
                result[to + 2] = Level(red / alpha);
                result[to + 3] = Level(alpha);
            }
        }

        return new Picture(width, height, result);
    }

    private static byte Level(float value) => (byte)Math.Clamp((int)(value + 0.5f), 0, 255);

    private static (int First, float[] Shares)[] Shares(int from, int to)
    {
        var step = (float)from / to;
        var reach = MathF.Max(1f, step);
        var result = new (int, float[])[to];
        for (var i = 0; i < to; i++)
        {
            var centre = (i + 0.5f) * step - 0.5f;
            var first = Math.Max(0, (int)MathF.Ceiling(centre - reach));
            var last = Math.Min(from - 1, (int)MathF.Floor(centre + reach));
            var shares = new float[last - first + 1];
            var sum = 0f;
            for (var k = 0; k < shares.Length; k++) sum += shares[k] = MathF.Max(0f, 1f - MathF.Abs(first + k - centre) / reach);
            for (var k = 0; k < shares.Length; k++) shares[k] /= sum;
            result[i] = (first, shares);
        }

        return result;
    }

    private static ReadOnlySpan<byte> Signature => [137, 80, 78, 71, 13, 10, 26, 10];

    public void SavePng(Stream file)
    {
        file.Write(Signature);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        (header[8], header[9]) = (8, 2);
        Chunk(file, "IHDR", header);

        using var packed = new MemoryStream();
        using (var deflate = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var length = Width * 3;
            var (above, row, line) = (new byte[length], new byte[length], new byte[length + 1]);
            line[0] = 4;
            for (var y = 0; y < Height; y++)
            {
                for (int x = 0, from = y * Width * 4; x < length; x += 3, from += 4)
                    (row[x], row[x + 1], row[x + 2]) = (Pixels[from + 2], Pixels[from + 1], Pixels[from]);
                for (var x = 0; x < length; x++)
                    line[x + 1] = (byte)(row[x] - Suggested(x >= 3 ? row[x - 3] : 0, above[x], x >= 3 ? above[x - 3] : 0));
                deflate.Write(line);
                (above, row) = (row, above);
            }
        }

        Chunk(file, "IDAT", packed.GetBuffer().AsSpan(0, (int)packed.Length));
        Chunk(file, "IEND", []);
    }

    public static Picture LoadPng(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith(Signature)) throw new InvalidDataException("Not a PNG file.");
        int width = 0, height = 0, channels = 0;
        using var packed = new MemoryStream();
        for (var at = Signature.Length; at + 12 <= file.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file[at..]);
            var name = Encoding.ASCII.GetString(file.Slice(at + 4, 4));
            if (length < 0 || length > file.Length - at - 12) throw new InvalidDataException("The PNG file is cut off.");
            var body = file.Slice(at + 8, length);
            at += length + 12;
            if (name == "IHDR" && length >= 13)
            {
                width = BinaryPrimitives.ReadInt32BigEndian(body);
                height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                channels = body[9] switch { 2 => 3, 6 => 4, _ => 0 };
                if (channels == 0 || body[8] != 8 || body[12] != 0) throw new InvalidDataException("A kind of PNG file that is not read here.");
            }
            else if (name == "IDAT") packed.Write(body);
            else if (name == "IEND") break;
        }

        if (width is < 1 or > Largest || height is < 1 or > Largest) throw new InvalidDataException("The PNG file has no size.");
        packed.Position = 0;
        using var inflate = new ZLibStream(packed, CompressionMode.Decompress);
        var pixels = new byte[width * height * 4];
        var bytes = width * channels;
        var (above, row, line) = (new byte[bytes], new byte[bytes], new byte[bytes + 1]);
        for (int y = 0, to = 0; y < height; y++)
        {
            inflate.ReadExactly(line);
            for (var x = 0; x < bytes; x++)
            {
                int left = x >= channels ? row[x - channels] : 0, up = above[x], corner = x >= channels ? above[x - channels] : 0;
                row[x] = (byte)(line[x + 1] + line[0] switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Suggested(left, up, corner),
                    _ => throw new InvalidDataException("The PNG file is damaged."),
                });
            }

            for (var x = 0; x < bytes; x += channels, to += 4)
                (pixels[to], pixels[to + 1], pixels[to + 2], pixels[to + 3]) = (row[x + 2], row[x + 1], row[x], channels == 4 ? row[x + 3] : (byte)255);
            (above, row) = (row, above);
        }

        return new Picture(width, height, pixels);
    }

    private static int Suggested(int left, int up, int corner)
    {
        var guess = left + up - corner;
        var (a, b, c) = (Math.Abs(guess - left), Math.Abs(guess - up), Math.Abs(guess - corner));
        return a <= b && a <= c ? left : b <= c ? up : corner;
    }

    private static void Chunk(Stream file, string name, ReadOnlySpan<byte> body)
    {
        Span<byte> number = stackalloc byte[4];
        Span<byte> letters = stackalloc byte[4];
        Encoding.ASCII.GetBytes(name, letters);
        BinaryPrimitives.WriteInt32BigEndian(number, body.Length);
        file.Write(number);
        file.Write(letters);
        file.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Check(body, Check(letters, uint.MaxValue)));
        file.Write(number);
    }

    private static uint Check(ReadOnlySpan<byte> bytes, uint sum)
    {
        foreach (var one in bytes)
        {
            sum ^= one;
            for (var bit = 0; bit < 8; bit++) sum = (sum & 1) != 0 ? sum >> 1 ^ 0xEDB88320 : sum >> 1;
        }

        return sum;
    }
}
