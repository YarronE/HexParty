using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HexParty;

// The native reader only works on small, bounded regions. It has no file or
// network access. Coordinates use pixel centres in the supplied crop.
internal sealed class Pixels
{
    public readonly int Width, Height;
    private readonly int[] data;
    public Pixels(Bitmap image)
    {
        Width = image.Width;
        Height = image.Height;
        data = new int[Width * Height];
        var bits = image.LockBits(new(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < Height; y++)
                Marshal.Copy(bits.Scan0 + y * bits.Stride, data, y * Width, Width);
        }
        finally { image.UnlockBits(bits); }
    }
    internal static int Red(int pixel) => (pixel >> 16) & 255;
    internal static int Green(int pixel) => (pixel >> 8) & 255;
    internal static int Blue(int pixel) => pixel & 255;
    internal static int Light(int pixel) => (Red(pixel) * 3 + Green(pixel) * 6 + Blue(pixel)) / 10;
    internal int At(int x, int y) => (uint)x >= Width || (uint)y >= Height ? 0 : data[y * Width + x];
    internal int Bright(int x, int y) => Light(At(x, y));

    internal float Value(float x, float y)
    {
        int col = (int)x, row = (int)y;
        float u = x - col, v = y - row;
        return (Bright(col, row) * (1 - u) + Bright(col + 1, row) * u) * (1 - v)
             + (Bright(col, row + 1) * (1 - u) + Bright(col + 1, row + 1) * u) * v;
    }
}

internal static class Symbols
{
    internal static readonly Pixels Sheet;
    internal static readonly int Columns;
    static Symbols()
    {
        using var stream = Assets.Open("symbols.png");
        using var bitmap = new Bitmap(stream);
        Sheet = new(bitmap);
        Columns = Sheet.Width / 64;
    }
    internal static Rectangle Tile(int index) => new(index % Columns * 64, index / Columns * 64, 64, 64);

    internal static bool Normalize(Span<float> f)
    {
        float sum = 0;
        foreach (var x in f) sum += x;
        float mean = sum / f.Length;
        for (int i = 0; i < f.Length; i++) f[i] -= mean;
        float n = MathF.Sqrt(Dot(f, f));
        if (n < .001f) return false;
        for (int i = 0; i < f.Length; i++) f[i] /= n;
        return true;
    }
    internal static float Dot(ReadOnlySpan<float> one, ReadOnlySpan<float> two)
    {
        int i = 0;
        var sum = Vector<float>.Zero;
        for (; i <= one.Length - Vector<float>.Count; i += Vector<float>.Count)
            sum += new Vector<float>(one[i..]) * new Vector<float>(two[i..]);
        float scalar = Vector.Sum(sum);
        for (; i < one.Length; i++) scalar += one[i] * two[i];
        return scalar;
    }
}

internal sealed record BoardMark(int Row, int Slot, string[] Candidates);

// The scoreboard exposes a small tint-dependent pictogram, not the entire
// card artwork. Keep ambiguity visible: a matching image is not a unique ID.
internal static class BoardReader
{
    private const int Grid = 16;
    private sealed record Template(string Id, string Tier, float[] Pixels, float[] Details);
    private static readonly Template[] CatalogMarks = Catalog.Marks.Select(entry =>
    {
        var tile = Symbols.Tile(entry.Value.Tile);
        var f = new float[Grid * Grid];
        Shape(Symbols.Sheet, tile.X + 31.5f, tile.Y + 31.5f, 64, f);
        var details = new float[Grid * Grid];
        Detail(Symbols.Sheet, tile.X + 31.5f, tile.Y + 31.5f, 64, details);
        return new Template(entry.Key, entry.Value.Tier, f, details);
    }).ToArray();

    private static bool Shape(Pixels p, float cx, float cy, float size, Span<float> feature)
    {
        float scale = size / Grid;
        float peak = 0;
        for (int y = 0; y < Grid; y++)
        for (int x = 0; x < Grid; x++)
        {
            float x0 = cx + (x - (Grid - 1) * .5f) * scale, y0 = cy + (y - (Grid - 1) * .5f) * scale;
            float d = scale * .24f;
            var light = (p.Value(x0 - d, y0 - d) + p.Value(x0 + d, y0 - d) +
                         p.Value(x0 - d, y0 + d) + p.Value(x0 + d, y0 + d)) * .25f;
            feature[y * Grid + x] = light;
            peak = Math.Max(peak, light);
        }
        if (peak < 75) return false;
        for (int i = 0; i < feature.Length; i++)
            feature[i] = Math.Clamp(feature[i] / peak - .43f, 0, .5f);
        return Symbols.Normalize(feature);
    }

    // Faint decoration inside the tile sometimes distinguishes two cards
    // with identical centre strokes. Exclude the scoreboard border itself.
    private static void Detail(Pixels p, float cx, float cy, float width, Span<float> result)
    {
        var step = width * .76f / Grid;
        for (int y = 0; y < Grid; y++)
        for (int x = 0; x < Grid; x++)
        {
            float a = cx + (x - 7.5f) * step, b = cy + (y - 7.5f) * step, d = step * .25f;
            var light = (p.Value(a - d, b - d) + p.Value(a + d, b - d) +
                         p.Value(a - d, b + d) + p.Value(a + d, b + d)) * .25f;
            result[y * Grid + x] = MathF.Sqrt(Math.Clamp(light - 16, 0, 105));
        }
        Symbols.Normalize(result);
    }

    private static string Tier(Pixels p, int cx, int cy)
    {
        int red = 0, blue = 0, bright = 0, black = 0, violet = 0, n = 0;
        for (int y = -13; y <= 13; y++)
        for (int x = -13; x <= 13; x++)
        {
            var rgb = p.At(cx + x, cy + y);
            int b = Pixels.Blue(rgb), r = Pixels.Red(rgb), g = Pixels.Green(rgb);
            if (Math.Max(Math.Abs(x), Math.Abs(y)) >= 11)
            {
                if (b - g >= 15 && r >= g - 4) violet++;
                continue;
            }
            n++;
            if (Pixels.Light(rgb) < 65) black++;
            if (g < 112) continue;
            bright++;
            red += r;
            blue += b;
        }
        if (bright < 9 || black < n * .52 || bright > .39 * n) return "";
        // The centre can be yellow even on a prismatic card. A violet rim
        // covering at least 40% of the 288 perimeter pixels is decisive.
        // With partial evidence never fall through to the gold/silver bank.
        if (violet >= 116) return "prismatic";
        if (violet > 41) return blue - red > -bright * 6 ? "prismatic" : "";
        if (blue - red > 9 * bright) return "silver";
        if (red - blue > 7 * bright) return "gold";
        return "";
    }

    private static (string[] Ids, float Score, float Lead) Identify(Pixels p, int x, int y, string tier)
    {
        Span<float> feature = stackalloc float[Grid * Grid];
        Span<float> best = stackalloc float[CatalogMarks.Length];
        best.Clear();
        var nearest = -1;
        float top = 0;
        // Allow subpixel rounding, mild blur and a UI scaled by a few percent.
        foreach (float side in new[] { 21.5f, 20f, 23f })
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (!Shape(p, x + dx, y + dy, side, feature)) continue;
            for (int i = 0; i < CatalogMarks.Length; i++)
            {
                if (CatalogMarks[i].Tier != tier) continue;
                var similarity = Symbols.Dot(feature, CatalogMarks[i].Pixels);
                best[i] = Math.Max(best[i], similarity);
                if (similarity > top) { nearest = i; top = similarity; }
            }
        }
        if (nearest < 0) return ([], 0, 0);
        Span<float> details = stackalloc float[CatalogMarks.Length];
        details.Clear();
        foreach (float side in new[] { 25.5f, 27f, 28f })
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            Detail(p, x + dx * .7f, y + dy * .7f, side, feature);
            for (int i = 0; i < CatalogMarks.Length; i++)
            {
                if (CatalogMarks[i].Tier != tier || best[i] < top - .22f) continue;
                details[i] = Math.Max(details[i], Symbols.Dot(feature, CatalogMarks[i].Details));
            }
        }
        var high = 0f;
        for (int i = 0; i < best.Length; i++)
        {
            float combined = details[i] * .76f + best[i] * .24f;
            if (combined > high) { high = combined; nearest = i; }
        }
        var group = new List<string>();
        float second = 0;
        for (int i = 0; i < CatalogMarks.Length; i++)
        {
            if (CatalogMarks[i].Tier != tier) continue;
            var similar = Symbols.Dot(CatalogMarks[i].Pixels, CatalogMarks[nearest].Pixels) > .90f;
            if (similar && (Symbols.Dot(CatalogMarks[i].Details, CatalogMarks[nearest].Details) > .97f ||
                details[nearest] - details[i] < .074f))
                group.Add(CatalogMarks[i].Id);
            else second = Math.Max(second, details[i] * .76f + best[i] * .24f);
        }
        return (group.ToArray(), high, high - second);
    }

    // Only consider the enemy half. The standard view puts blue on the
    // left, red on the right. A repositioned board may not be detectable.
    internal static IEnumerable<Rectangle> Areas(Size screen, int team)
    {
        if (team is not (100 or 200)) yield break;
        float k = screen.Height / 1080f;
        foreach (var offset in team == 100 ? new[] { 410, 555 } : new[] { -850, -705 })
        {
            var box = new Rectangle((int)Math.Round(screen.Width * .5 + offset * k), (int)Math.Round(340 * k),
                (int)Math.Round(150 * k), (int)Math.Round(420 * k));
            if (new Rectangle(Point.Empty, screen).Contains(box)) yield return box;
        }
    }

    // The canonical crop is the five 3-by-2 augment grids, no player names.
    // Test fixtures from Counterbuild are optional, never bundled in the product.
    internal static BoardMark[] Read(Pixels panel, Action<string>? trace = null)
    {
        if (panel.Width != 150 || panel.Height != 420) return [];
        var marks = new List<BoardMark>();
        for (int row = 0; row < 5; row++)
        for (int cell = 0; cell < 6; cell++)
        {
            int x = 43 + 29 * (cell % 3), y = 41 + row * 76 + 31 * (cell / 3);
            string tier = Tier(panel, x, y);
            if (tier.Length == 0) continue;
            var (ids, score, lead) = Identify(panel, x, y, tier);
            trace?.Invoke($"{row + 1}/{cell + 1} {tier[..1]} {score:F2} {lead:F2} {string.Join("/", ids.Select(id => Catalog.Cards[id]))}");
            if (score >= .852f && lead >= .058f) marks.Add(new(row, cell, ids));
        }
        return marks.Select(m => m.Row).Distinct().Count() < 2 ? [] : marks.ToArray();
    }
}
