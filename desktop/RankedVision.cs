namespace HexParty;

// The two edge portraits and the top ban icons are the only ranked regions.
// No OCR, summoner labels, queue guesses, opponent intents or image files.
internal static class RankedVision
{
    private const int RightEdge = 1180;
    internal static Rectangle BanStrip(bool red) => new(red ? 750 : 330, 26, 200, 38);
    // Queue unknown: a failed red-roster check is never evidence for ARAM.
    // The six outer bench slots overlap the two public ban strips. Require
    // repeated 50 px neutral borders on both sides before any larger ARAM
    // crop, including the text of the player's two or three cards.
    internal static bool HasBench(Func<Rectangle, Bitmap?> capture)
    {
        static int Frames(Pixels p, int offset, int first)
        {
            bool edge(int x, int y)
            {
                int c = p.At(x, y);
                int r = Pixels.Red(c), g = Pixels.Green(c), b = Pixels.Blue(c);
                return r is >= 28 and <= 85 && Math.Abs(r - g) < 12 && b >= r - 5 && b <= r + 22;
            }
            bool vertical(int x)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int hits = 0;
                    for (int y = 4; y < 27; y++)
                    {
                        var px = x + dx;
                        if (edge(px, y) && p.Bright(px, y) - Math.Min(p.Bright(px - 3,y), p.Bright(px + 3,y)) >= 8)
                            hits++;
                    }
                    if (hits >= 15) return true;
                }
                return false;
            }
            int count = 0;
            for (int i = first; i < first + 3; i++)
            {
                bool found = false;
                for (int delta = -4; delta <= 4 && !found; delta++)
                {
                    int center = DraftReader.Tile(i) - offset + delta;
                    if (!vertical(center - 25) || !vertical(center + 24)) continue;
                    for (int y = 31; y <= 36; y++)
                    {
                        int hits = 0;
                        for (int x = center - 20; x <= center + 20; x++)
                            if (edge(x,y) && p.Bright(x,y) - Math.Min(p.Bright(x,y-3),p.Bright(x,y+2)) >= 8)
                                hits++;
                        if (hits >= 24) { found = true; break; }
                    }
                }
                if (found) count++;
            }
            return count;
        }
        var a = BanStrip(false);
        var b = BanStrip(true);
        using var left = capture(a);
        if (left == null) return false;
        var blue = Frames(new Pixels(left),a.Left,0);
        if (blue == 0) return false;
        using var right = capture(b);
        if (right == null) return false;
        var red = Frames(new Pixels(right),b.Left,7);
        return red > 0 && red + blue >= 3;
    }

    private static bool Warm(int color)
    {
        int r = Pixels.Red(color), b = Pixels.Blue(color), g = Pixels.Green(color);
        return r >= 70 && r > b + 17 && r > g + 18 && g < r * .86;
    }

    // Find the common centre from the tops and bottoms of several red portrait rims.
    // An ARAM bench may contain the same heroes as a ban strip, but has no red roster.
    private static int RightCentre(Func<Rectangle, Bitmap?> capture)
    {
        var scores = new int[100];
        var hits = new int[100];
        for (int i = 0; i < 5; i++)
        {
            var cy = DraftReader.Row(i);
            using var top = capture(new(RightEdge, cy - 34, 100, 11));
            using var bottom = capture(new(RightEdge, cy + 24, 100, 11));
            if (top == null || bottom == null) return 0;
            Pixels upper = new(top), lower = new(bottom);
            for (int cx = 20; cx <= 70; cx++)
            {
                int above = 0, below = 0, edges = 0;
                for (int x = -16; x <= 16; x += 2)
                {
                    var height = (int)Math.Round(Math.Sqrt(30 * 30 - x * x));
                    bool up = false, down = false;
                    for (int dy = -3; dy <= 3; dy++)
                    {
                        up |= Warm(upper.At(cx + x, 34 - height + dy));
                        down |= Warm(lower.At(cx + x, height - 24 + dy));
                    }
                    if (up) above++;
                    if (down) below++;
                    if (Warm(upper.At(cx + x, 0))) edges++;
                }
                if (above < 8 || below < 8 || edges >= 15) continue;
                scores[cx] += above + below;
                hits[cx]++;
            }
        }
        int best = Array.IndexOf(scores, scores.Max());
        return hits[best] >= 3 ? RightEdge + best : 0;
    }

    private static string[] Icons(Pixels strip, int size, int cy, bool mini)
    {
        return Enumerable.Range(0, 5).Select(i =>
            Portraits.Match(strip, mini ? 20 + i * 40 : size / 2,
                mini ? cy : cy + 80 * i, mini ? 2 : 6, false, mini))
            .Where(id => id != "").Distinct().ToArray();
    }

    internal static RankDraft? Read(Func<Rectangle, Bitmap?> capture, long queue)
    {
        bool known = queue is 420 or 440;
        if ((!known && queue != 0) || !DraftReader.IsSelection(capture)) return null;
        int cx = RightCentre(capture);
        if (cx == 0 && !known) return null;
        using var left = capture(DraftReader.Team);
        if (left == null) return null;
        var strip = new Pixels(left);
        var self = DraftReader.PlayerRow(strip);
        if (self < 0) return null;
        var ids = Enumerable.Range(0, 5).Select(i => Portraits.Match(strip, i == self ? 85 : 77,
            DraftReader.Row(i) - DraftReader.Team.Y, 9, false)).ToArray();
        var intent = ids[self];
        var allies = ids.Where((id, i) => i != self && id != "" && id != intent).Distinct().ToArray();
        string[] enemies = [];
        if (cx != 0)
        {
            using var right = capture(new(cx - 30, DraftReader.Row(0) - 32, 60, 384));
            if (right == null) return null;
            enemies = Icons(new Pixels(right), right.Width, 32, false);
        }
        using var blueBans = capture(BanStrip(false));
        using var redBans = capture(BanStrip(true));
        if (blueBans == null || redBans == null) return null;
        var bans = Icons(new Pixels(blueBans), blueBans.Width, 19, true)
            .Union(Icons(new Pixels(redBans), redBans.Width, 19, true)).ToArray();
        // A visible ban still blocks a simultaneous hover. Ambiguous teams are not a valid frame.
        if (allies.Intersect(enemies).Except(bans).Any()) return null;
        return new(queue, "", "pick", "", bans.Contains(intent) || enemies.Contains(intent) ? "" : intent,
            allies.Except(bans).ToArray(), [], enemies.Except(bans).ToArray(), bans, Visual: true);
    }

    internal static RankDraft? Agree(RankDraft? a, RankDraft? b)
    {
        if (a == null || b == null || a.Queue != b.Queue || !a.Visual || !b.Visual) return null;
        return b with
        {
            Intent = a.Intent == b.Intent ? b.Intent : "",
            Allies = b.Allies.Intersect(a.Allies).ToArray(),
            Enemies = b.Enemies.Intersect(a.Enemies).ToArray(),
            Bans = b.Bans.Intersect(a.Bans).ToArray()
        };
    }

    internal static async Task<RankDraft?> Observe(GameWindow window, Func<bool> enabled,
        long queue, CancellationToken token)
    {
        bool Valid() => !token.IsCancellationRequested && enabled() && WindowLocator.Client() == window;
        Bitmap? Capture(Rectangle box) => Valid() ? DraftReader.ScaledCrop(window.Area.Size, box,
            area => WindowLocator.Crop(window, area, Valid)) : null;
        try
        {
            var first = Read(Capture, queue);
            if (first == null || !Valid()) return null;
            await Task.Delay(95, token);
            var second = Read(Capture, queue);
            return Valid() ? Agree(first, second) : null;
        }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }
}
