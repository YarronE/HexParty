using Microsoft.ML.OnnxRuntime;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace HexParty;

internal readonly record struct Title(string Text, float Confidence)
{
    private static string Key(string value) =>
        new(value.Normalize(NormalizationForm.FormKC).ToUpperInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c == '!').ToArray());

    public string? Match()
    {
        var text = Key(Text);
        if (text.Length < 2 || Confidence < .71f) return null;
        var exact = Catalog.Cards.Where(x => Key(x.Value) == text).ToArray();
        if (exact.Length == 1) return exact[0].Key;
        // Only accept a single substituted character in longer names. Removing an
        // adjective or a punctuation suffix can identify a different augment.
        if (text.Length < 4 || Confidence < .81f) return null;
        string? candidate = null;
        foreach (var (id, name) in Catalog.Cards)
        {
            var value = Key(name);
            if (value.Length != text.Length || value.EndsWith('!') != text.EndsWith('!')) continue;
            var different = 0;
            for (var i = 0; i < text.Length; i++) if (value[i] != text[i]) different++;
            if (different != 1) continue;
            if (candidate != null) return null;
            candidate = id;
        }
        return candidate;
    }
}

internal sealed class StableCards
{
    private string[] last = [];
    public string[] Check(string[] next)
    {
        if (next.Length is not (3 or 4) || next.Any(id => !Catalog.Cards.ContainsKey(id)) || next.Distinct().Count() != next.Length)
            next = [];
        var stable = last.SequenceEqual(next);
        last = next;
        return stable ? next : [];
    }
}

internal sealed class CardReader : IDisposable
{
    private readonly InferenceSession session;
    private readonly string input;
    private readonly RunOptions options = new();
    private readonly string[] alphabet;
    private const int Width = 320, Height = 48;
    static CardReader() => OrtEnv.Instance().DisableTelemetryEvents();

    internal int Inferences { get; private set; }
    public CardReader()
    {
        using var config = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1 };
        config.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        config.AddSessionConfigEntry("session.inter_op.allow_spinning", "0");
        session = new InferenceSession(Assets.Bytes("rec.onnx"), config);
        input = session.InputMetadata.Keys.Single();
        alphabet = ["", .. Assets.Text("ppocr_keys_v1.txt").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries), " "];
    }

    public static Rectangle Region(Size screen, int slot, int count = 3)
    {
        var h = screen.Height;
        var x = screen.Width / 2 + (int)Math.Round(h * (.006 + CardLayout.Offset(slot, count)));
        var half = (int)Math.Round(.113 * h);
        return new(x - half, (int)Math.Round(h * .385), half * 2, (int)Math.Round(h * .052));
    }

    // Only title crops enter this method. A sparse light-on-dark line near the
    // center of every slot must exist before running neural inference.
    private readonly record struct Strip(bool Scene, int Median, int InkPerThousand);

    private static Rectangle? Bounds(Bitmap source, out int fingerprint, out Strip strip)
    {
        var width = source.Width;
        var height = source.Height;
        var data = source.LockBits(new(Point.Empty, source.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var pixels = new byte[data.Stride * height];
        try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
        finally { source.UnlockBits(data); }
        var hash = new HashCode();
        hash.Add(width);
        hash.AddBytes(pixels);
        fingerprint = hash.ToHashCode();
        int[] rows = new int[height], cols = new int[width];
        Span<int> levels = stackalloc int[64];
        levels.Clear();
        int ink = 0, dark = 0, lit = 0, lowest = 766, highest = -1;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var i = y * data.Stride + x * 4;
                int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                int light = b + g + r;
                levels[light / 12]++;
                if (light > 42) lit++;
                lowest = Math.Min(light, lowest);
                highest = Math.Max(light, highest);
                if ((r + g + b) < 325) dark++;
                if (r < 118 || g < 110 || b < 76 || r + g + b < 341 || r - g > 80) continue;
                ink++;
                rows[y]++;
            }
        int half = width * height / 2, level = 0;
        while (level < 63 && (half -= levels[level]) > 0) level++;
        strip = new(lit > width * height / 6 && highest - lowest >= 36,
            level * 4 + 2, ink * 1000 / (width * height));
        if (dark < width * height * .52 || ink < width * height * .006 || ink > width * height * .315) return null;
        var minRow = Math.Max(2, height / 16);
        int top = -1, bottom = -1;
        // Secondary tags sit below the name in some UI versions. Take the first
        // substantial line and discard short edge noise before trimming columns.
        for (var y = 0; y < height; y++)
        {
            if (rows[y] < minRow) continue;
            if (bottom >= 0 && y - bottom > Math.Max(2, height / 17))
            {
                if (bottom - top >= height * .21) break;
                top = -1;
            }
            if (top < 0) top = y;
            bottom = y;
        }
        if (top < 0) return null;
        for (int y = top; y <= bottom; y++)
            for (int x = 0; x < width; x++)
            {
                var i = y * data.Stride + x * 4;
                int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                if (r >= 118 && g >= 110 && b >= 76 && r + g + b >= 341 && r - g <= 80) cols[x]++;
            }
        // A horizontal stroke such as 一 can be only one pixel high at 720p.
        var minInk = height < 48 ? 1 : 2;
        int left = Array.FindIndex(cols, n => n >= minInk), right = Array.FindLastIndex(cols, n => n >= minInk);
        if (top == -1 || (bottom - top) < height * .23 || (bottom - top) > height * .88 ||
            (right - left) < height * .32 || Math.Abs((left + right) - width) > width * .36) return null;
        int pad = Math.Max(3, (bottom - top) / 5);
        return Rectangle.Intersect(new(Point.Empty, source.Size),
            Rectangle.FromLTRB(left - pad, top - pad, right + pad + 1, bottom + pad + 1));
    }

    internal Title Predict(Bitmap crop, Rectangle rect, bool invert)
    {
        var width = Math.Clamp((int)Math.Round(rect.Width * (double)Height / rect.Height), 1, Width);
        using var scaled = new Bitmap(width, Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(scaled))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.DrawImage(crop, new Rectangle(Point.Empty, scaled.Size), rect, GraphicsUnit.Pixel);
        }
        var data = scaled.LockBits(new(Point.Empty, scaled.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var pixels = new byte[data.Stride * Height];
        try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
        finally { scaled.UnlockBits(data); }
        var values = new float[Width * Height * 3];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < width; x++)
                for (var c = 0; c < 3; c++)
                {
                    var v = pixels[y * data.Stride + x * 4 + c] / 127.5f - 1;
                    values[(c * Height + y) * Width + x] = invert ? -v : v;
                }
        using var tensor = OrtValue.CreateTensorValueFromMemory(values, [1, 3, Height, Width]);
        Inferences++;
        using var result = session.Run(options, [input], [tensor], session.OutputNames);
        var output = result[0].GetTensorDataAsSpan<float>();
        var classes = alphabet.Length;
        if (output.Length % classes != 0) throw new InvalidDataException("Unexpected OCR vocabulary");
        var text = new StringBuilder();
        int previous = -1, count = 0;
        float confidence = 0;
        for (int pos = 0; pos < output.Length; pos += classes)
        {
            int best = 0;
            for (int i = 1; i < classes; i++) if (output[pos + i] > output[pos + best]) best = i;
            if (best != 0 && best != previous)
            {
                text.Append(alphabet[best]);
                confidence += output[pos + best];
                count++;
            }
            previous = best;
        }
        return new(text.ToString(), count == 0 ? 0 : confidence / count);
    }

    // At small sizes the light antialiased strokes of two glyphs can disappear during
    // scaling. Try higher contrast only after ordinary recognition has failed. Both
    // polarities must agree on an exact, high-confidence catalog entry.
    private string? ReadSmallTitle(Bitmap slot, Rectangle bounds)
    {
        var crop = Rectangle.Inflate(bounds, -2, -2);
        using var enhanced = new Bitmap(crop.Width, crop.Height, PixelFormat.Format32bppArgb);
        for (int x = 0; x < crop.Width; x++)
        for (int y = 0; y < crop.Height; y++)
        {
            int value = Math.Clamp(128 + (slot.GetPixel(x + crop.X, y + crop.Y).G - 65) * 4, 0, 255);
            enhanced.SetPixel(x, y, Color.FromArgb(value, value, value));
        }
        var region = new Rectangle(Point.Empty, enhanced.Size);
        var positive = Predict(enhanced, region, false);
        var key = positive.Match();
        if (key == null || positive.Text.Length != 2 || Catalog.Cards[key] != positive.Text || positive.Confidence < .90f)
            return null;
        var negative = Predict(enhanced, region, true);
        return negative.Text == positive.Text && negative.Confidence >= .90f ? key : null;
    }

    private sealed record Seen(int Pixels, string Id, int Times, long ReadAt);
    private readonly Seen?[][] cache = [new Seen?[3], new Seen?[4]];
    internal void ClearCache() { foreach (var group in cache) Array.Clear(group); }

    internal string[] Identify(Bitmap[] slots) => Identify(slots, out _, out _, out _, out _);
    private string[] Identify(Bitmap[] slots, out bool disappeared, out int flash, out bool scene, out int dimmed)
    {
        dimmed = 0;
        disappeared = scene = false;
        flash = -1;
        int count = slots.Length;
        if (count is not (3 or 4)) return [];
        var recent = cache[count - 3];
        var regions = new Rectangle?[count];
        var prints = new int[count];
        var strips = new Strip[count];
        int lines = 0, scenes = 0;
        for (int i = 0; i < count; i++)
        {
            regions[i] = Bounds(slots[i], out prints[i], out strips[i]);
            if (regions[i] != null) lines++;
            if (strips[i].Scene) scenes++;
        }
        if (lines != count)
        {
            // OCR misses, black frames and one-card rerolls are not a panel exit.
            disappeared = lines == 0 && scenes == count;
            // The first instant of a choice can light one strip while the other
            // titles fade to dark. A single flash alone never proves a pick.
            // One moving object underneath the fading panel can briefly look
            // like a text line. This cannot START an exit, only continue one.
            scene = lines <= 1 && scenes == count;
            if (scene)
            {
                for (int i = 0; i < count; i++)
                    if (strips[i].Median < 70) dimmed |= 1 << i;
                var hot = Array.FindIndex(strips, s => s.Median >= 90);
                if (hot >= 0 && strips.Any(s => s.Median is >= 10 and <= 52 && s.InkPerThousand <= 12) &&
                    strips.Where((_, i) => i != hot).All(s =>
                        s.Median <= 86 && strips[hot].Median - s.Median >= 48))
                    flash = hot;
            }
            Array.Clear(recent);
            return [];
        }
        // Store only fingerprints, never images. A reroll invalidates the replaced slot
        // immediately. Every title needs two real reads before reuse, then a read each second.
        string[] ids = new string[count];
        for (var i = 0; i < count; i++)
        {
            var old = recent[i];
            if (old?.Pixels != prints[i]) old = null;
            if (old is { Times: >= 2 } && Environment.TickCount64 - old.ReadAt < 1000)
            {
                ids[i] = old.Id;
                continue;
            }
            var rect = regions[i]!.Value;
            var title = Predict(slots[i], rect, false);
            var id = title.Match();
            if (id == null)
            {
                var second = Predict(slots[i], rect, true);
                id = second.Match();
                // Retry with different margins, keeping the same dictionary and confidence rules.
                if (id == null)
                {
                    var pad = rect.Height < 23 ? 3 : -2;
                    var adjusted = Rectangle.Intersect(new(Point.Empty, slots[i].Size), Rectangle.Inflate(rect, pad, pad));
                    id = Predict(slots[i], adjusted, false).Match() ?? Predict(slots[i], adjusted, true).Match();
                }
            }
            if (id == null && slots[i].Height < 46 && rect.Width <= rect.Height * 2.25)
                id = ReadSmallTitle(slots[i], rect);
            ids[i] = id ?? "";
            recent[i] = new(prints[i], ids[i], old?.Id == ids[i] ? 2 : 1, Environment.TickCount64);
        }
        return ids;
    }

    // Probe the first narrow title strip before copying the rest of a possible layout.
    // During confirmation only the layout actually clicked can prove that the offer closed.
    internal HandReading FromWindow(Size size, int activeSlots, Func<Rectangle, Bitmap?> copy)
    {
        HandReading TryLayout(int count)
        {
            var parts = new List<Bitmap>(count);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var region = Region(size, i, count);
                    if (!new Rectangle(Point.Empty, size).Contains(region)) return HandReading.Unclear;
                    var image = copy(region);
                    if (image == null) return HandReading.Unclear;
                    parts.Add(image);
                    if (i == 0 && count != activeSlots && Bounds(image, out _, out _) == null)
                    {
                        Array.Clear(cache[count - 3]);
                        return HandReading.Unclear;
                    }
                }
                return Read(parts.ToArray());
            }
            finally { foreach (var part in parts) part.Dispose(); }
        }
        int first = activeSlots == 4 ? 4 : 3;
        var primary = TryLayout(first);
        if (primary.Cards.Length > 0) return primary;
        var other = TryLayout(7 - first);
        return other.Cards.Length > 0 ? other : primary;
    }

    public HandReading Read(Bitmap[] slots)
    {
        var ids = Identify(slots, out bool gone, out int flash, out bool scene, out int dimmed);
        return new(ids.All(id => id != "") && ids.Distinct().Count() == slots.Length ? ids : [], gone, flash, scene, dimmed);
    }
    public string[] Scan(Bitmap[] slots) => Read(slots).Cards;

    public void Dispose()
    {
        session.Dispose();
        options.Dispose();
    }
}
