using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace HexParty;

internal static partial class SelfTest
{
    private static Bitmap MockLobby(Bitmap sheet, string[] initial, bool withBench = true)
    {
        var image = new Bitmap(1280, 720, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(image);
        g.Clear(Color.FromArgb(6, 19, 28));
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var all = Catalog.HeroNames.Keys.ToList();
        var team = new[] { "222", "99", "111", "117", "45" };
        const int self = 2;
        for (int i = 0; i < team.Length; i++)
        {
            int cx = i == self ? 85 : 77, y = DraftReader.Row(i);
            var tile = Symbols.Tile(all.IndexOf(team[i]));
            var state = g.Save();
            using var oval = new GraphicsPath();
            oval.AddEllipse(cx - 30, y - 30, 60, 60);
            g.SetClip(oval);
            if (initial.Length == 0 || i != self)
                g.DrawImage(sheet, new Rectangle(cx - 30, y - 30, 60, 60), tile, GraphicsUnit.Pixel);
            g.Restore(state);
            using var ring = new Pen(i == self ? Color.Goldenrod : Color.DarkTurquoise, 3);
            g.DrawEllipse(ring, cx - 30, y - 30, 60, 60);
            if (i == self) g.FillRectangle(Brushes.Gold, 2, y - 34, 5, 68);
        }
        if (initial.Length > 0)
        {
            for (int i = 0; i < initial.Length; i++)
            {
                var label = DraftReader.Label(i, initial.Length);
                using var f = new Font("Microsoft YaHei UI", 22f, FontStyle.Bold, GraphicsUnit.Pixel);
                using var align = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(initial[i], f, Brushes.Cornsilk, label.X + 88, label.Y + 85, align);
            }
        }
        else if (withBench)
        {
            string[] pool = ["67", "54", "26", "117", "111"];
            for (int k = 0; k < pool.Length; k++)
            {
                int n = k == 2 ? 9 : k;
                var tile = Symbols.Tile(all.IndexOf(pool[k]));
                g.DrawImage(sheet, new Rectangle(DraftReader.Tile(n) - 25, 8, 51, 51), tile, GraphicsUnit.Pixel);
            }
        }
        if (withBench)
        {
            using var outline = new Pen(Color.FromArgb(60,60,65));
            for (int i = 0; i < 10; i++)
                g.DrawRectangle(outline, DraftReader.Tile(i) - 25, 10, 49, 49);
        }
        return image;
    }

    private static void TestLobby()
    {
        using var stream = Assets.Open("symbols.png");
        using var atlas = new Bitmap(stream);
        using var reader = new DraftReader();
        var time = Stopwatch.StartNew();
        using var empty = new Bitmap(1280, 720);
        Draft? Scan(Bitmap source, bool verified = false) =>
            reader.Read(rect => source.Clone(rect, PixelFormat.Format32bppArgb), verified);
        int probes = 0;
        var rejected = reader.Read(rect =>
        {
            probes++;
            Check(rect.Width * rect.Height <= 140, "no candidate text or portraits outside verified selection");
            return empty.Clone(rect, PixelFormat.Format32bppArgb);
        }, false);
        Check(rejected == null && probes == 5, "five small client trim checks without a draft");
        using var lobby = MockLobby(atlas, []);
        var locked = Scan(lobby);
        Check(locked is { Hero: "111", Allies: ["222", "99", "117", "45"], Bench: ["67", "54", "26"] },
            "portrait row, current hero and bench: " + System.Text.Json.JsonSerializer.Serialize(locked));
        using var normal = MockLobby(atlas, [], false);
        Check(Scan(normal) == null && Scan(normal, true)?.Hero == "111", "unknown lobby without visible ARAM candidates");
        using var three = MockLobby(atlas, ["诺提勒斯", "薇恩", "墨菲特"]);
        using var two = MockLobby(atlas, ["凯尔", "墨菲特"]);
        using var invalid = MockLobby(atlas, ["凯尔", "未翻开"]);
        var a = Scan(three);
        var b = Scan(two);
        Check(a is { Hero: "", Offers: ["111", "67", "54"] } && b is { Hero: "", Offers: ["10", "54"] },
            "two or three visible Chinese champion cards: " + System.Text.Json.JsonSerializer.Serialize(new[] { a, b }));
        Check(Scan(invalid) == null && DraftReader.Agree(a, b) == null && DraftReader.Agree(a, locked) == null &&
            DraftReader.Agree(locked, null) == null && DraftReader.Agree(locked, locked) is { Hero: "111" },
            "unknown names, changing bench, stale alternatives or lost focus");
        foreach (int height in new[] { 576, 900, 1080 })
        {
            Draft? ResizeAndScan(Bitmap source)
            {
                using var actual = new Bitmap(height * 16 / 9, height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(actual))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(source, new Rectangle(Point.Empty, actual.Size),
                        new Rectangle(Point.Empty, source.Size), GraphicsUnit.Pixel);
                }
                return reader.Read(rect => DraftReader.ScaledCrop(actual.Size, rect,
                    box => actual.Clone(box, PixelFormat.Format32bppArgb)), false);
            }
            var scaled = new[] { ResizeAndScan(lobby), ResizeAndScan(two), ResizeAndScan(three) };
            Check(scaled[0] is { Hero: "111", Allies: ["222", "99", "117", "45"], Bench: ["67", "54", "26"] } &&
                scaled[1] is { Offers: ["10", "54"] } && scaled[2] is { Offers: ["111", "67", "54"] },
                $"scaled draft {height}p " + System.Text.Json.JsonSerializer.Serialize(scaled));
        }
        Check(DraftReader.ScaledCrop(new(1024, 768), DraftReader.Team,
            _ => throw new InvalidOperationException("unsupported aspect ratio")) == null, "reject nonstandard client aspect");
        Console.WriteLine($"PASS generated lobby 576p, 720p, 900p, 1080p, 2/3 cards, current portrait, bench, unknowns and stale frames ({time.ElapsedMilliseconds} ms)");
    }

    private static Bitmap MockBoard(Bitmap sheet, string[]? cells = null)
    {
        // Five rows of six slots in the canonical crop. The default example
        // only fills column one. The full audit also exercises interior edges.
        var panel = new Bitmap(150, 420, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(panel);
        g.Clear(Color.FromArgb(5, 14, 22));
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        string[] ids = cells ?? ["1048", "1322", "1060", "2010", "1022"];
        for (int i = 0; i < ids.Length; i++)
        {
            var entry = Catalog.Marks[ids[i]];
            int slot = cells == null ? i * 6 : i;
            int x = 30 + (slot % 3) * 29;
            int y = 28 + (slot / 6) * 76 + (slot % 6 / 3) * 31;
            g.DrawImage(sheet, new Rectangle(x, y, 27, 27), Symbols.Tile(entry.Tile), GraphicsUnit.Pixel);
            if (entry.Tier == "prismatic")
            {
                using var pen = new Pen(Color.FromArgb(75, 50, 95), 2);
                g.DrawRectangle(pen, x, y, 26, 26);
            }
        }
        return panel;
    }

    private static BoardMark[] ResizedBoard(Bitmap source, int height)
    {
        using var raw = new Bitmap((int)Math.Round(150 * height / 1080d),
            (int)Math.Round(420 * height / 1080d), PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(raw))
        {
            g.Clear(Color.FromArgb(5, 14, 22));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, new Rectangle(Point.Empty, raw.Size), new Rectangle(Point.Empty, source.Size), GraphicsUnit.Pixel);
        }
        return BoardReader.Read(ScoreboardScreen.Canonical(raw));
    }

    // These are round trips of our own art, not a measure of live accuracy.
    // An abstention, an ambiguous set and a wrong ID are different outcomes.
    private static void AuditSymbols()
    {
        using var stream = Assets.Open("symbols.png");
        using var sheet = new Bitmap(stream);
        var heroes = Catalog.HeroNames.Keys.ToArray();
        foreach (int height in new[] { 576, 720, 1080 })
        {
            int matched = 0;
            for (int i = 0; i < heroes.Length; i++)
            {
                using var tile = new Bitmap(88, 84, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(tile))
                {
                    g.Clear(Color.FromArgb(5, 14, 22));
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(sheet, new Rectangle(19, 17, 51, 51), Symbols.Tile(i), GraphicsUnit.Pixel);
                }
                using var small = new Bitmap(tile, new Size((int)Math.Round(88 * height / 720d),
                    (int)Math.Round(84 * height / 720d)));
                using var restored = new Bitmap(small, tile.Size);
                var id = Portraits.Match(new Pixels(restored), 44, 42, 6, true);
                Check(id == heroes[i] || id == "", $"wrong portrait {height}p {heroes[i]} => {id}");
                if (id != "") matched++;
            }
            Check(matched >= heroes.Length * .98, $"portrait coverage {height}p");
            Console.WriteLine($"PASS synthetic bench {height}p {matched}/{heroes.Length}, no substitutions");
        }
        var ids = Catalog.Marks.Keys.ToArray();
        foreach (int height in new[] { 720, 768, 900, 1024, 1080, 1200, 1440, 1600, 2160 })
        {
            int single = 0, shared = 0;
            foreach (var cells in ids.Chunk(30))
            {
                using var panel = MockBoard(sheet, cells);
                foreach (var mark in ResizedBoard(panel, height))
                {
                    var i = mark.Row * 6 + mark.Slot;
                    Check(i < cells.Length, $"empty cell {height}p");
                    Check(mark.Candidates.Contains(cells[i]), $"wrong glyph {height}p {cells[i]} => {string.Join(',', mark.Candidates)}");
                    if (mark.Candidates.Length == 1) single++;
                    else shared++;
                }
            }
            Check(single >= ids.Length * .4 && single + shared >= ids.Length * .8, $"glyph coverage {height}p");
            Console.WriteLine($"PASS synthetic board {height}p {single} single, {shared} include expected, {ids.Length - single - shared} abstained, no substitutions");
        }
    }

    private sealed class TestBoardSource : IBoardSource
    {
        public bool Front = true;
        public bool Tab;
        public int Reads;
        public bool LoseFocus;
        public GameWindow? Foreground() => Front ? new(1, new(0, 0, 1920, 1080)) : null;
        public bool Visible(GameWindow window) => Front && Tab;
        public BoardMark[] Read(GameWindow window, int team, Func<bool> current)
        {
            Check(team == 100 && current(), "read only verified foreground");
            Reads++;
            if (LoseFocus) Front = false;
            return [new(0, 0, ["1048"]), new(2, 1, ["1322", "1328"])];
        }
    }

    private static async Task TestBoard()
    {
        using var stream = Assets.Open("symbols.png");
        using var atlas = new Bitmap(stream);
        using var board = MockBoard(atlas);
        var marks = BoardReader.Read(new(board));
        Check(marks.Length >= 2 && marks.All(m => m.Slot == 0) &&
            marks.Any(m => m.Row == 0 && m.Candidates.Contains("1048")) &&
            marks.Any(m => m.Row == 1 && m.Candidates.Contains("1322") && m.Candidates.Contains("1328")),
            "board candidates and duplicate artwork: " + System.Text.Json.JsonSerializer.Serialize(marks));
        // Warm centres on these prismatic glyphs used to select a gold
        // lookalike. Test both rows of icons and a small scaled window.
        string[] mixed = ["1001", "1322", "1060", "1379", "1022", "2010", "1048", "1344"];
        using var warm = MockBoard(atlas, mixed);
        foreach (int height in new[] { 900, 1080 })
        {
            var visible = ResizedBoard(warm, height);
            Check(visible.Any(m => m.Candidates.Contains("1048")) && visible.All(m =>
                m.Row * 6 + m.Slot < mixed.Length && m.Candidates.Contains(mixed[m.Row * 6 + m.Slot])),
                $"avoid false gold matches {height}p");
        }
        using var blank = new Bitmap(150, 420);
        Check(BoardReader.Read(new(blank)).Length == 0, "reject blank board");
        Check(!BoardReader.Areas(new(2560, 1440), 0).Any() &&
            BoardReader.Areas(new(2560, 1440), 100).All(x => x.Left > 1280 && x.Right <= 2560) &&
            BoardReader.Areas(new(2560, 1440), 200).All(x => x.Right < 1280 && x.Left >= 0), "opposing side only");
        var stable = new StableBoard();
        Check(stable.Observe(marks) == null && stable.Observe([]) == null && stable.Observe(marks) == null &&
            stable.Observe(marks)?.Length == marks.Length && stable.Observe(marks) == null, "stable board once");
        stable.Hide();
        Check(stable.Expire(StableBoard.Lifetime - 1) == null && stable.Expire(StableBoard.Lifetime) is [],
            "holding an old inference indefinitely cannot trigger a late exchange");
        stable.Observe(marks);
        stable.Observe(marks);
        Check(stable.Observe([]) == null && stable.Observe([]) == null && stable.Observe([]) is [],
            "a visibly changed but unreadable board clears old guesses");
        var input = new TestBoardSource();
        var got = new System.Collections.Concurrent.ConcurrentQueue<Update>();
        var monitor = new BoardVision(got.Enqueue, () => true, input);
        using var cancel = new CancellationTokenSource(6500);
        var loop = monitor.Run(cancel.Token);
        async Task WaitFor(Func<bool> check)
        {
            while (!check() && !cancel.IsCancellationRequested) await Task.Delay(15);
            Check(check(), "synthetic scoreboard loop");
        }
        try
        {
            monitor.Bind(51, 100);
            await Task.Delay(340);
            Check(input.Reads == 0, "no reads without Tab");
            monitor.Enable(false);
            input.Tab = true;
            await Task.Delay(225);
            Check(input.Reads == 0, "no reads when disabled");
            input.LoseFocus = true;
            monitor.Enable(true);
            await WaitFor(() => input.Reads != 0);
            await Task.Delay(175);
            Check(got.IsEmpty, "reject focus loss during capture");
            input.LoseFocus = false; input.Front = true;
            await WaitFor(() => got.Count == 1);
            Check(got.TryPeek(out var first) && first is { Kind: "board", Board.Length: 2, Round: 51 } &&
                first.Lease == monitor.Revision, "scoped visual marks");
            monitor.Bind(52, 100);
            await WaitFor(() => got.Count == 2);
            Check(got.Last().Round == 52 && got.Last().Lease != first!.Lease, "no marks cross a round boundary");
            monitor.Bind(52, 0);
            var stop = input.Reads;
            await Task.Delay(420);
            Check(input.Reads == stop, "release after match");
        }
        finally
        {
            cancel.Cancel();
            try { await loop; } catch (OperationCanceledException) { }
        }
        Console.WriteLine("PASS Tab board, shared icons, no reads in background, opt-out, expired lease and next game");
    }

    private static void PublicBoardPair(string[] files)
    {
        foreach (var file in files)
        {
            using var picture = new Bitmap(file);
            var marks = BoardReader.Read(new(picture));
            Check(marks.Length >= 8 && marks.All(m => m.Slot < 4), "public panel layout / empty cells");
            if (file == files[1])
                Check(new[] { 2, 3 }.All(index => marks.Any(m => m.Row == index && m.Slot == 3 && m.Candidates is ["1048"])),
                    "two known Jeweled Gauntlet slots");
            Console.WriteLine($"PASS public panel, {marks.Length} matching slots, {marks.Count(x => x.Candidates.Length == 1)} single candidates, no empty-slot hits");
        }
    }
}
