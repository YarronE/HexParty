using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace HexParty;

// Two observations of the same set are required. A changing or partly
// obscured board never adds facts to a previously stable snapshot.
internal sealed class StableBoard
{
    private string candidate = "", published = "";
    private int blanks;
    private long refreshed;
    internal const int Lifetime = 75000;

    // Releasing Tab gives no new evidence. A fully visible but repeatedly
    // unreadable board or a long interval without a scan retires stale data.
    internal void Hide() { candidate = ""; blanks = 0; }
    internal BoardMark[]? Expire(long now)
    {
        if (published == "" || now - refreshed < Lifetime) return null;
        Reset();
        return [];
    }
    internal BoardMark[]? Observe(BoardMark[] marks, long now = 0)
    {
        if (marks.Length == 0)
        {
            candidate = "";
            if (++blanks < 3 || published == "") return null;
            Reset();
            return [];
        }
        blanks = 0;
        var key = string.Join("|", marks.Select(x => $"{x.Row}:{x.Slot}:{string.Join(',', x.Candidates)}"));
        if (key != candidate) { candidate = key; return null; }
        refreshed = now;
        if (key == published) return null;
        published = key;
        return marks;
    }
    internal void Reset()
    {
        Hide();
        published = "";
        refreshed = 0;
    }
}

internal interface IBoardSource
{
    GameWindow? Foreground();
    bool Visible(GameWindow window);
    BoardMark[] Read(GameWindow window, int team, Func<bool> current);
}

internal sealed class ScoreboardScreen : IBoardSource
{
    public GameWindow? Foreground() => WindowLocator.Foreground();
    public bool Visible(GameWindow window) => WindowLocator.Scoreboard(window);
    internal static Pixels Canonical(Bitmap raw)
    {
        if (raw.Size == new Size(150, 420)) return new(raw);
        using var resized = new Bitmap(150, 420, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(resized))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(raw, new Rectangle(0, 0, 150, 420), new Rectangle(Point.Empty, raw.Size), GraphicsUnit.Pixel);
        }
        return new(resized);
    }
    public BoardMark[] Read(GameWindow window, int team, Func<bool> current)
    {
        foreach (var region in BoardReader.Areas(window.Area.Size, team))
        {
            using var crop = WindowLocator.Crop(window, region, current);
            if (crop == null || !current()) return [];
            var marks = BoardReader.Read(Canonical(crop));
            if (marks.Length > 0) return marks;
        }
        return [];
    }
}

internal sealed class BoardVision(Action<Update> send, Func<bool> active, IBoardSource? source = null)
{
    private sealed record Context(long Round, int Team);
    private readonly IBoardSource screen = source ?? new ScoreboardScreen();
    private volatile Context? context;
    private volatile bool enabled = true;
    private long revision;
    internal bool Enabled => enabled;
    internal long Revision => Interlocked.Read(ref revision);
    internal void Enable(bool on)
    {
        if (enabled == on) return;
        enabled = on;
        Interlocked.Increment(ref revision);
    }

    // Do not retain the live roster, including its order. Only the player's
    // side is needed to select the opposing half of the scoreboard.
    internal void Bind(long round, int team)
    {
        if (team is not (100 or 200))
        {
            if (context == null) return;
            context = null;
        }
        else
        {
            if (context is { } last && last.Round == round && last.Team == team) return;
            context = new(round, team);
        }
        Interlocked.Increment(ref revision);
    }

    public async Task Run(CancellationToken token)
    {
        var stable = new StableBoard();
        long previous = -1;
        GameWindow? seen = null;
        while (!token.IsCancellationRequested)
        {
            var lease = Revision;
            var match = context;
            if (lease != previous) { stable.Reset(); seen = null; previous = lease; }
            int wait = 240;
            try
            {
                if (enabled && match != null && active())
                {
                    wait = 85;
                    if (stable.Expire(Environment.TickCount64) != null && enabled && lease == Revision)
                        send(new("board", Board: [], Round: match.Round, Lease: lease, Visual: true));
                    var window = screen.Foreground();
                    if (window != seen) { stable.Hide(); seen = window; }
                    if (window is { } game)
                    {
                        bool Current() => !token.IsCancellationRequested && enabled && lease == Revision &&
                            match == context && active() && screen.Visible(game) && screen.Foreground() == game;
                        if (Current())
                        {
                            var marks = screen.Read(game, match.Team, Current);
                            if (Current())
                            {
                                var ready = stable.Observe(marks, Environment.TickCount64);
                                if (ready != null)
                                    send(new("board", Board: ready, Round: match.Round, Lease: lease, Visual: true));
                                wait = ready != null ? 370 : 115;
                            }
                            else stable.Hide();
                        }
                        else stable.Hide();
                    }
                }
                else stable.Hide();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Screen capture is optional. A failure must not stop item
                // polling, the hand recognizer or end-of-game processing.
                stable.Hide();
                wait = 1500;
            }
            await Task.Delay(wait, token);
        }
    }
}
