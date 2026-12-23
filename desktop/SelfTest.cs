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
        var crops = new Bitmap[3];
        for (var i = 0; i < 3; i++)
        {
            var rect = CardReader.Region(size, i);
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

    // Optional developer fixture. Only print the three recognized IDs, never pixels or arbitrary text.
    private static void TestFrame(CardReader reader, string file)
    {
        using var image = new Bitmap(file);
        foreach (var h in new[] { image.Height, 1080, 900, 720 }.Distinct())
        {
            var size = new Size(image.Width * h / image.Height, h);
            var slots = new Bitmap[3];
            for (int i = 0; i < 3; i++)
            {
                var origin = CardReader.Region(image.Size, i);
                var sample = CardReader.Region(size, i);
                if (h == image.Height) slots[i] = image.Clone(origin, PixelFormat.Format32bppArgb);
                else
                {
                    slots[i] = new Bitmap(sample.Width, sample.Height, PixelFormat.Format32bppArgb);
                    using var g = Graphics.FromImage(slots[i]);
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image, new Rectangle(Point.Empty, sample.Size), origin, GraphicsUnit.Pixel);
                }
            }
            var ids = Recognize(reader, slots);
            Console.WriteLine($"{h}p " + (ids.Length == 3 ? string.Join(" / ", ids.Select(id => Catalog.Cards[id])) : "unconfirmed"));
        }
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
        }
    }

    public static int Run(string[] args)
    {
        try
        {
            RunParserTests();
            RunWindowTests();
            var watch = Stopwatch.StartNew();
            using var ocr = new CardReader();
            var names = new[] { "灵巧", "大力", "万用瞄准镜" };
            var expected = names.Select(n => Catalog.Cards.Single(a => a.Value == n).Key).ToArray();
            foreach (var file in args.Skip(1).Where(x => !x.StartsWith("--", StringComparison.Ordinal)))
                TestFrame(ocr, file);
            foreach (var size in new[] { new Size(1920, 1080), new Size(2560, 1440), new Size(1280, 720),
                new Size(3440, 1440), new Size(1600, 900) })
            {
                var elapsed = watch.ElapsedMilliseconds;
                var ids = Recognize(ocr, DrawTitles(size, names));
                Check(ids.SequenceEqual(expected), "OCR " + size);
                Console.WriteLine($"{size} recognized {ids.SequenceEqual(expected)} in {watch.ElapsedMilliseconds - elapsed} ms");
            }
            int before = ocr.Inferences;
            var clock = Stopwatch.StartNew();
            var identical = DrawTitles(new(1920, 1080), names);
            try
            {
                for (int i = 0; i < 8; i++) Check(ocr.Scan(identical).SequenceEqual(expected), "unchanged hand");
                var count = ocr.Inferences - before;
                if (clock.ElapsedMilliseconds < 900) Check(count == 6, "two independent passes, then cache");
                Console.WriteLine($"PASS unchanged titles in 8 frames used {count} title inferences");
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
