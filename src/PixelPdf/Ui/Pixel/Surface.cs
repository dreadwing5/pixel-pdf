namespace PixelPdf.Ui.Pixel;

/// <summary>A tiny software canvas. The scenes, the cat and the backdrop are drawn with its whole pixels. A colour of 0 is clear.</summary>
public sealed class Surface(int width, int height)
{
    // NOTE: ordered dithering, so a sky made of five colours still reads as a soft evening.
    static readonly int[] Bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

    public int Width => width;
    public int Height => height;
    public uint[] Pixels { get; } = new uint[width * height];

    static int Threshold(int x, int y) => Bayer[(y & 3) * 4 + (x & 3)];

    public static uint Rgb(string hex) => 0xFF000000 | Convert.ToUInt32(hex[1..], 16);

    public static uint Blend(uint from, uint to, double share)
    {
        uint Part(int shift) => (uint)Math.Round((from >> shift & 255) * (1 - share) + (to >> shift & 255) * share) << shift;
        return 0xFF000000 | Part(16) | Part(8) | Part(0);
    }

    public void Dot(double x, double y, uint colour)
    {
        var (column, row) = ((int)x, (int)y);
        if (colour != 0 && x > -1 && y > -1 && column < width && row < height)
            Pixels[row * width + column] = colour;
    }

    public void Rect(double x, double y, int wide, int tall, uint colour)
    {
        for (var row = 0; row < tall; row++)
        for (var column = 0; column < wide; column++)
            Dot(x + column, y + row, colour);
    }

    /// <summary>Puts a second colour on a share (0 to 1) of the pixels.</summary>
    public void Dither(int x, int y, int wide, int tall, uint colour, double share)
    {
        for (var row = 0; row < tall; row++)
        for (var column = 0; column < wide; column++)
            if (Threshold(x + column, y + row) < share * 16)
                Dot(x + column, y + row, colour);
    }

    /// <summary>Bands of flat colour from top to bottom, each blending into the next over a few dithered rows.</summary>
    public void Bands(int top, int bottom, uint[] colours, int blend)
    {
        var size = (double)(bottom - top) / colours.Length;
        var half = blend >> 1;
        for (var i = 0; i < colours.Length; i++)
        {
            var from = Round(top + i * size);
            Rect(0, from, width, Round(top + (i + 1) * size) - from, colours[i]);
            for (var row = -half; i > 0 && row < half; row++)
            {
                var share = (row + half + 0.5) / blend;
                Dither(0, from + row, width, 1, row < 0 ? colours[i] : colours[i - 1], row < 0 ? share : 1 - share);
            }
        }
    }

    public void Disc(int cx, int cy, int radius, uint colour)
    {
        for (var y = -radius; y <= radius; y++)
        for (var x = -radius; x <= radius; x++)
            if (x * x + y * y <= radius * radius + radius * 0.6)
                Dot(cx + x, cy + y, colour);
    }

    /// <summary>Rows of characters, one for each pixel. A letter that is not in the palette stays clear.</summary>
    public void Art(double x, double y, string[] rows, IReadOnlyDictionary<char, uint> palette)
    {
        for (var dy = 0; dy < rows.Length; dy++)
        for (var dx = 0; dx < rows[dy].Length; dx++)
            Dot(x + dx, y + dy, palette.GetValueOrDefault(rows[dy][dx]));
    }

    public void Lay(int x, int y, Surface from)
    {
        for (var i = 0; i < from.Pixels.Length; i++)
            Dot(x + i % from.Width, y + i / from.Width, from.Pixels[i]);
    }

    public void Copy(Surface from) => Array.Copy(from.Pixels, Pixels, Pixels.Length);

    /// <summary>Enlarged by a whole number, so every pixel stays a square. Clear pixels stay clear.</summary>
    public Gdk.MemoryTexture Texture(int scale)
    {
        var bytes = new byte[width * scale * height * scale * 4];
        var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bytes.AsSpan());
        for (var y = 0; y < height * scale; y++)
        for (var x = 0; x < width * scale; x++)
            pixels[y * width * scale + x] = Pixels[y / scale * width + x / scale];
        return Parts.Texture(bytes, width * scale, height * scale);
    }

    // NOTE: rounds halves up, as the original art's JavaScript did, so every pixel lands where it was drawn.
    public static int Round(double value) => (int)Math.Floor(value + 0.5);
}

/// <summary>A repeatable random, so a scene looks the same every time.</summary>
sealed class Dice(uint seed)
{
    uint state = seed == 0 ? 1 : seed;

    public double Next()
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state / 4294967296.0;
    }

    public int Below(int most) => (int)(Next() * most);
}
