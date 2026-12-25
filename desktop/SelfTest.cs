using System.Diagnostics;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace HexParty;

internal static partial class SelfTest
{
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidDataException(name);
    }

    internal static Bitmap[] DrawTitles(Size size, string[] names, double center = .410)
    {
        var crops = new Bitmap[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            var rect = CardReader.Region(size, i, names.Length);
            var image = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
            crops[i] = image;
            using var g = Graphics.FromImage(image);
            g.Clear(Color.FromArgb(5, 22, 27));
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var brush = new SolidBrush(Color.FromArgb(243, 232, 207));
            using var f = new Font("Microsoft YaHei", size.Height * .019f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var align = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(names[i], f, brush, rect.Width * .5f - (float)size.Height * .006f,
                (float)(size.Height * center) - rect.Y, align);
        }
        return crops;
    }

    internal static string[] Recognize(CardReader reader, Bitmap[] slots)
    {
        try { return reader.Scan(slots); }
        finally { foreach (var slot in slots) slot.Dispose(); }
    }

    // Optional developer fixture. Print only known titles, never pixels or arbitrary text.
    private static void TestFrame(CardReader reader, string file)
    {
        using var image = new Bitmap(file);
        foreach (var h in new[] { image.Height, 1080, 900, 720 }.Distinct())
        {
            var size = new Size(image.Width * h / image.Height, h);
            Bitmap? Copy(Rectangle rect)
            {
                if (h == image.Height) return image.Clone(rect, PixelFormat.Format32bppArgb);
                foreach (int count in new[] { 3, 4 })
                for (int i = 0; i < count; i++)
                {
                    if (CardReader.Region(size, i, count) != rect) continue;
                    var origin = CardReader.Region(image.Size, i, count);
                    var sample = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
                    using var g = Graphics.FromImage(sample);
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image, new Rectangle(Point.Empty, sample.Size), origin, GraphicsUnit.Pixel);
                    return sample;
                }
                return null;
            }
            var ids = reader.FromWindow(size, 0, Copy).Cards;
            Console.WriteLine($"{h}p " + (ids.Length > 0 ? string.Join(" / ", ids.Select(id => Catalog.Cards[id])) : "unconfirmed"));
        }
    }

    // Compose the requested strip from a synthetic scene at the actual screen offsets.
    // The reader must discover the layout itself, including after a layout switch.
    private static HandReading SyntheticFrame(CardReader reader, Size size, string[] names, int active, bool gone = false)
    {
        var slots = DrawTitles(size, names);
        try
        {
            Bitmap Copy(Rectangle rect)
            {
                var crop = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
                using var g = Graphics.FromImage(crop);
                g.Clear(Color.FromArgb(45, 60, 67));
                if (gone)
                    g.FillEllipse(Brushes.DarkSlateBlue, 50, -20, 130, 90);
                else
                    for (int i = 0; i < slots.Length; i++)
                    {
                        var origin = CardReader.Region(size, i, slots.Length);
                        g.DrawImageUnscaled(slots[i], origin.X - rect.X, origin.Y - rect.Y);
                    }
                return crop;
            }
            return reader.FromWindow(size, active, Copy);
        }
        finally { foreach (var img in slots) img.Dispose(); }
    }

    private static void Audit(CardReader reader)
    {
        var table = Catalog.Cards.ToArray();
        foreach (var size in new[] { new Size(1280, 720), new Size(1920, 1080), new Size(2560, 1440) })
        {
            int ok = 0, wrong = 0;
            var missed = new List<string>();
            for (int i = 0; i < table.Length; i += 3)
            {
                var names = Enumerable.Range(0, 3).Select(j => table[(i + j) % table.Length].Value).ToArray();
                var slots = DrawTitles(size, names);
                try
                {
                    var ids = reader.Identify(slots);
                    for (int j = 0; j < 3 && i + j < table.Length; j++)
                    {
                        if (ids.Length == 3 && ids[j] == table[i + j].Key) ok++;
                        else if (ids.Length == 3 && ids[j] != "")
                        {
                            wrong++;
                            Console.WriteLine($"MISMATCH {names[j]} => {Catalog.Cards[ids[j]]}");
                        }
                        else missed.Add(names[j]);
                    }
                }
                finally { foreach (var slot in slots) slot.Dispose(); }
            }
            Console.WriteLine($"{size.Height}p generated {ok}/{table.Length} correct, {wrong} incorrect, {missed.Count} unconfirmed. " +
                string.Join(" ", missed.Take(20)));
            Check(wrong == 0, "generated title substituted at " + size);
        }
    }

    public static int Run(string[] args)
    {
        try
        {
            if (args is ["--self-test", "--verify-feed"] or ["--self-test", "--feed-fixture", _])
            {
                VerifyFeed(args.Length == 3 ? args[2] : null).GetAwaiter().GetResult();
                return 0;
            }
            TestFeed();
            TestAnalysis();
            if (args is ["--self-test", "--detect-codex"] or ["--self-test", "--codex-example"])
                return CheckSubscription(args[1] == "--codex-example").GetAwaiter().GetResult();
            if (args.Length == 4 && args[1] == "--board-pair")
            {
                PublicBoardPair(args[2..]);
                return 0;
            }
            if (args.Contains("--all-symbols"))
            {
                AuditRankedPortraits();
                AuditSymbols();
                if (args.Length == 2) return 0;
            }
            TestRanked();
            TestLobby();
            Task.Run(TestBoard).GetAwaiter().GetResult();
            if (args.Contains("--scouting")) return 0;
            RunParserTests();
            RunWindowTests();
            RunHandTests();
            Task.Run(ReplayVision).GetAwaiter().GetResult();
            var watch = Stopwatch.StartNew();
            using var ocr = new CardReader();
            TestVisibility(ocr);
            var names = new[] { "灵巧", "大力", "万用瞄准镜" };
            var expected = names.Select(n => Catalog.Cards.Single(a => a.Value == n).Key).ToArray();
            foreach (var file in args.Skip(1).Where(x => !x.StartsWith("--", StringComparison.Ordinal)))
                TestFrame(ocr, file);
            foreach (var size in new[] { new Size(1920, 1080), new Size(2560, 1440), new Size(1280, 720),
                new Size(3440, 1440), new Size(1600, 900) })
            {
                var elapsed = watch.ElapsedMilliseconds;
                var four = Sample.Deck(2, false);
                var fourNames = four.Select(id => Catalog.Cards[id]).ToArray();
                Check(SyntheticFrame(ocr, size, names, 0).Cards.SequenceEqual(expected), "3-card OCR " + size);
                Check(SyntheticFrame(ocr, size, fourNames, 3).Cards.SequenceEqual(four), "3 to 4 OCR " + size);
                Check(SyntheticFrame(ocr, size, names, 4).Cards.SequenceEqual(expected), "4 to 3 OCR " + size);
                Check(SyntheticFrame(ocr, size, fourNames, 0).Cards.SequenceEqual(four), "4-card OCR " + size);
                fourNames[3] = "";
                Check(SyntheticFrame(ocr, size, fourNames, 4) is { Gone: false, Cards.Length: 0 }, "one missing title");
                Console.WriteLine($"PASS {size} detect 3/4, change layouts, reject partial hand in {watch.ElapsedMilliseconds - elapsed} ms");
            }
            ocr.ClearCache();
            int before = ocr.Inferences;
            var clock = Stopwatch.StartNew();
            var identical = DrawTitles(new(1920, 1080), names);
            try
            {
                for (int i = 0; i < 8; i++) Check(ocr.Scan(identical).SequenceEqual(expected), "unchanged hand");
                var count = ocr.Inferences - before;
                if (clock.ElapsedMilliseconds < 900) Check(count == 6, "two independent passes, then cache");
                Console.WriteLine($"PASS unchanged titles in 8 frames used {count} title inferences");
                int cached = ocr.Inferences;
                var changed = DrawTitles(new(1920, 1080), [names[0], "关键暴击", names[2]]);
                try
                {
                    var partial = new[] { expected[0], "1047", expected[2] };
                    for (int i = 0; i < 2; i++) Check(ocr.Scan(changed).SequenceEqual(partial), "one title rerolled");
                    var extra = ocr.Inferences - cached;
                    if (clock.ElapsedMilliseconds < 900) Check(extra == 2, "reuse verified side slots");
                    Console.WriteLine($"PASS one-card reroll used {extra} title inferences");
                }
                finally { foreach (var slot in changed) slot.Dispose(); }
            }
            finally { foreach (var slot in identical) slot.Dispose(); }
            var rerolled = Sample.Cards(true);
            Check(Recognize(ocr, DrawTitles(new(1920, 1080), rerolled.Select(id => Catalog.Cards[id]).ToArray()))
                .SequenceEqual(rerolled), "recognize changed titles immediately");
            var filter = new StableCards();
            Check(filter.Check(expected).Length == 0 && filter.Check(expected).SequenceEqual(expected), "two-frame confirmation");
            Check(filter.Check(Sample.Cards(true)).Length == 0, "stale reroll");
            Check(filter.Check([]).Length == 0 && filter.Check(expected).Length == 0, "hidden hand");
            Check(filter.Check([expected[0], expected[0], expected[1]]).Length == 0, "duplicates");
            var repeated = new[] { expected[0], expected[1], expected[2], expected[0] };
            Check(filter.Check(repeated).Length == 0 && filter.Check(repeated).Length == 0, "fourth repeats first");
            Check(new Title("灵巧", .3f).Match() == null && new Title("心灵净化", 1).Match() == null, "low confidence or retired");
            Check(new Title("罪恶快感", 1).Match() != new Title("罪恶快感！", 1).Match(), "punctuation collision");
            Check(Recognize(ocr, DrawTitles(new(1920, 1080), ["", "", ""])).Length == 0, "no titles");
            Check(Recognize(ocr, DrawTitles(new(1920, 1080), ["灵巧", "测试用文字", "大力"])).Length == 0, "unknown title");
            Console.WriteLine("PASS stabilization, reroll, blank/unknown frames, distinct similar names");
            if (args.Contains("--all-titles")) Audit(ocr);

            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
