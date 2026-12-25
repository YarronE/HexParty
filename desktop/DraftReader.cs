using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

namespace HexParty;

// Compare the centre of a portrait. The player's ring, badges, spells and
// the corners of the public bench must not affect who is matched.
internal static class Portraits
{
    private const int Cells = 9;
    private const int Count = Cells * Cells * 2;
    private static readonly (string Id, float[] F)[] Bank = Catalog.HeroNames.Keys.Select((id, i) =>
    {
        var f = new float[Count];
        var tile = Symbols.Tile(i);
        if (!Sample(Symbols.Sheet, tile.X + 31.5f, tile.Y + 31.5f, 64, f)) Array.Clear(f);
        return (id, f);
    }).ToArray();

    private static bool Sample(Pixels p, float cx, float cy, float side, Span<float> f)
    {
        // Colour differences disambiguate similar silhouettes. Luminance
        // is centred independently so a dimmed tile can still match.
        int n = 0;
        // Cover the upper face and silhouette while keeping the samples inside the circular rim.
        float step = side * .75f / Cells;
        int min = 255, max = 0;
        float total = 0;
        for (int y = -Cells / 2; y <= Cells / 2; y++)
        for (int x = -Cells / 2; x <= Cells / 2; x++)
        {
            float a = cx + step * x, b = cy + step * y;
            float d = step * .27f;
            int l = 0, c = 0;
            for (int v = -1; v <= 1; v += 2)
            for (int u = -1; u <= 1; u += 2)
            {
                int color = p.At((int)MathF.Round(a + u * d), (int)MathF.Round(b + v * d));
                l += Pixels.Light(color);
                c += Pixels.Red(color) - Pixels.Blue(color);
            }
            l /= 4;
            min = Math.Min(min, l); max = Math.Max(max, l);
            total += l;
            f[n++] = l;
            f[n++] = c * .145f;
        }
        if (max - min < 42) return false;
        for (int i = 0; i < n; i += 2) f[i] -= total / (Cells * Cells);
        return Symbols.Normalize(f);
    }

    internal static string Match(Pixels p, int x, int y, int radius, bool bench, bool mini = false)
    {
        Span<float> scores = stackalloc float[Bank.Length];
        scores.Clear();
        Span<float> f = stackalloc float[Count];
        int best = -1;
        float high = 0;
        int step = mini ? 1 : 3, yRadius = mini ? 2 : 6;
        int low = mini ? 26 : bench ? 46 : 54, upper = mini ? 34 : bench ? 61 : 79;
        // The atlas is sampled at the half-pixel centre of an even-sized image.
        for (int dx = -radius; dx <= radius; dx += step)
        for (int dy = -yRadius; dy <= yRadius; dy += step)
        for (int side = low; side <= upper; side += mini ? 2 : bench ? 5 : 4)
        {
            if (!Sample(p, x + dx - .5f, y + dy - .5f, side, f)) continue;
            for (int i = 0; i < scores.Length; i++)
            {
                var sim = Symbols.Dot(f, Bank[i].F);
                scores[i] = Math.Max(scores[i], sim);
                if (sim > high) { high = sim; best = i; }
            }
        }
        if (best == -1 || high < (mini ? .855f : .818f)) return "";
        for (int i = 0; i < scores.Length; i++)
            if (i != best && scores[i] > high - .085f) return "";
        return Bank[best].Id;
    }
}

internal sealed class DraftReader : IDisposable
{
    private CardReader? ocr;
    internal static readonly Rectangle Team = new(0, 88, 112, 416);
    internal static readonly Rectangle Bench = new(330, 0, 620, 71);
    internal static int Row(int i) => 134 + 80 * i;
    internal static int Tile(int i) => (int)Math.Round(375 + 58.8 * i);
    internal static Rectangle Label(int pos, int count) =>
        new((int)(640 + (pos - (count - 1) * .5) * 216) - 88, 351, 176, 147);
    private static bool Gold(int color)
    {
        int r = Pixels.Red(color), g = Pixels.Green(color), b = Pixels.Blue(color);
        return r >= 124 && r > g + 8 && g > b + 23 && g >= 92;
    }

    // With no client feed, test only the upper-left arc of each decorative
    // portrait rim. No full rows, account labels or card text until these
    // colour checks agree. A non-client foreground is never sampled.
    internal static bool IsSelection(Func<Rectangle, Bitmap?> capture)
    {
        int marked = 0, rings = 0;
        for (int i = 0; i < 5; i++)
        {
            using var probe = capture(new Rectangle(48, Row(i) - 25, 28, 5));
            if (probe == null) return false;
            var arc = new Pixels(probe);
            int gold = 0, blue = 0;
            for (int y = 0; y < arc.Height; y++)
            for (int x = 0; x < arc.Width; x++)
            {
                int px = arc.At(x, y);
                if (Gold(px)) gold++;
                if (Pixels.Blue(px) > 96 && Pixels.Blue(px) > Pixels.Red(px) + 18 &&
                    Pixels.Green(px) > Pixels.Red(px) + 12) blue++;
            }
            if (gold >= 4 && gold > blue) marked++;
            if (blue + gold >= 6) rings++;
        }
        return rings >= 3 && marked >= 1;
    }

    // Require a gold self marker and multiple portrait rings before looking
    // for champion names. The crop ends to the left of the names column.
    internal static int PlayerRow(Pixels strip)
    {
        var selected = -1;
        int rings = 0;
        for (int i = 0; i < 5; i++)
        {
            int cy = Row(i) - Team.Y;
            int line = 0, blue = 0, gold = 0;
            for (int x = 0; x <= 9; x++)
            {
                int hits = 0;
                for (int y = cy - 26; y <= cy + 26; y++) if (Gold(strip.At(x, y))) hits++;
                line = Math.Max(line, hits);
            }
            for (int k = 0; k < 24; k++)
            {
                double a = Math.PI * k / 12;
                bool warm = false, cool = false;
                for (int r = 26; r <= 35; r++)
                foreach (int cx in new[] { 74, 78, 83, 87 })
                {
                    int rgb = strip.At(cx + (int)Math.Round(r * Math.Cos(a)), cy + (int)Math.Round(r * Math.Sin(a)));
                    warm |= Gold(rgb);
                    cool |= Pixels.Blue(rgb) >= 94 && Pixels.Blue(rgb) > Pixels.Red(rgb) + 18 &&
                        Pixels.Green(rgb) > Pixels.Red(rgb) + 12;
                }
                if (warm) gold++;
                if (cool) blue++;
            }
            if (gold + blue >= 9) rings++;
            if (line < 35 && !(gold >= 17 && blue < 6)) continue;
            if (selected >= 0) return -1;
            selected = i;
        }
        return rings >= 3 ? selected : -1;
    }

    // Only exact catalogue names or titles survive OCR. Do not return
    // arbitrary strings to the rest of the program, even on a failed read.
    private string ReadName(Bitmap crop)
    {
        var p = new Pixels(crop);
        static bool Ink(int color) => Pixels.Red(color) > 152 && Pixels.Green(color) > 139 &&
            Pixels.Blue(color) > 90 && Pixels.Red(color) - Pixels.Green(color) < 76;
        var spans = new List<Rectangle>();
        int top = -1, bottom = -1;
        for (int y = 0; y < p.Height + 3; y++)
        {
            int count = 0;
            for (int x = 6; x < p.Width - 6; x++) if (Ink(p.At(x, y))) count++;
            if (count >= 3)
            {
                if (top < 0) top = y;
                bottom = y;
            }
            if (top < 0 || y - bottom <= 2) continue;
            if (bottom - top is >= 9 and <= 34)
            {
                int left = p.Width, right = -1;
                for (int x = 5; x < p.Width - 5; x++)
                for (int t = top; t <= bottom; t++)
                {
                    if (!Ink(p.At(x, t))) continue;
                    left = Math.Min(x, left);
                    right = Math.Max(x, right);
                }
                if (right - left >= 13 && Math.Abs(left + right - p.Width) < 36)
                    spans.Add(Rectangle.Intersect(new(Point.Empty, crop.Size),
                        Rectangle.FromLTRB(left - 4, top - 4, right + 5, bottom + 5)));
            }
            top = bottom = -1;
        }
        foreach (var region in spans.OrderByDescending(r => r.Top).Take(3))
        {
            ocr ??= new CardReader();
            var text = ocr.Predict(crop, region, true);
            var id = Catalog.DraftHero(text);
            if (id != "") return id;
            id = Catalog.DraftHero(ocr.Predict(crop, region, false));
            if (id != "") return id;
        }
        return "";
    }
    private string[] Offers(Func<Rectangle, Bitmap?> capture, string[] allies)
    {
        foreach (int count in new[] { 2, 3 })
        {
            var choices = new List<string>();
            for (int i = 0; i < count; i++)
            {
                var box = Label(i, count);
                using var title = capture(box);
                if (title == null) return [];
                var id = ReadName(title);
                if (id == "")
                {
                    using var top = capture(new Rectangle(box.X, 166, box.Width, 77));
                    if (top == null) return [];
                    id = ReadName(top);
                }
                if (id == "" || allies.Contains(id) || choices.Contains(id)) break;
                choices.Add(id);
            }
            if (choices.Count == count) return choices.ToArray();
        }
        return [];
    }

    // All coordinates are relative to the standard 1280x720 lobby. Normal
    // ARAM can look identical to Mayhem without a working client connection.
    internal Draft? Read(Func<Rectangle, Bitmap?> capture, bool modeKnown)
    {
        if (!modeKnown && (!IsSelection(capture) || !RankedVision.HasBench(capture))) return null;
        using var faces = capture(Team);
        if (faces == null) return null;
        var people = new Pixels(faces);
        var self = PlayerRow(people);
        if (self < 0) return null;
        var ids = Enumerable.Range(0, 5).Select(i => Portraits.Match(people, i == self ? 85 : 77,
            Row(i) - Team.Y, 9, false)).ToArray();
        var current = ids[self];
        var allies = ids.Where((id, i) => i != self && id != "" && id != current).Distinct().ToArray();
        if (current == "")
        {
            var choices = Offers(capture, allies);
            return choices.Length == 0 ? null : new("", allies, [], choices);
        }
        using var bench = capture(Bench);
        if (bench == null) return null;
        var pool = new Pixels(bench);
        var options = Enumerable.Range(0, 10)
            .Select(i => Portraits.Match(pool, Tile(i) - Bench.X, 34, 6, true))
            .Where(id => id != "" && id != current && !allies.Contains(id)).Distinct().ToArray();
        if (!modeKnown && (options.Length == 0 || allies.Length < 1)) return null;
        return new(current, allies, options);
    }

    internal static Draft? Agree(Draft? a, Draft? b)
    {
        if (a == null || b == null || a.Hero != b.Hero ||
            !(a.Offers ?? []).SequenceEqual(b.Offers ?? [])) return null;
        var bench = b.Bench.Intersect(a.Bench).ToArray();
        if (a.Hero == "" && b.Offers is not { Length: 2 or 3 } || a.Hero != "" && b.Bench.Length > 0 && bench.Length == 0)
            return null;
        return new(b.Hero, b.Allies.Intersect(a.Allies).ToArray(), bench, b.Offers);
    }

    internal static Bitmap? ScaledCrop(Size size, Rectangle rect, Func<Rectangle, Bitmap?> read)
    {
        if (size.Height <= 0 || Math.Abs(size.Width / (double)size.Height - 16d / 9) > .06) return null;
        var area = new Rectangle((int)Math.Round(rect.Left * size.Width / 1280d),
            (int)Math.Round(rect.Top * size.Height / 720d),
            (int)Math.Round(rect.Width * size.Width / 1280d),
            (int)Math.Round(rect.Height * size.Height / 720d));
        using var raw = read(area);
        if (raw == null) return null;
        if (raw.Size == rect.Size) return (Bitmap)raw.Clone();
        var result = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(result);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(raw, new Rectangle(Point.Empty, rect.Size), new Rectangle(Point.Empty, raw.Size), GraphicsUnit.Pixel);
        return result;
    }

    internal async Task<Draft?> Observe(GameWindow window, Func<bool> enabled, bool modeKnown, CancellationToken token)
    {
        bool Valid() => !token.IsCancellationRequested && enabled() && WindowLocator.Client() == window;
        Bitmap? Capture(Rectangle box) => Valid() ? ScaledCrop(window.Area.Size, box,
            area => WindowLocator.Crop(window, area, Valid)) : null;
        try
        {
            var first = Read(Capture, modeKnown);
            if (first == null || !Valid()) return null;
            await Task.Delay(95, token);
            var second = Read(Capture, modeKnown);
            if (!Valid()) return null;
            return Agree(first, second);
        }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }

    public void Release()
    {
        ocr?.Dispose();
        ocr = null;
    }
    public void Dispose() => Release();
}
