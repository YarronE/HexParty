using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace HexParty;

internal readonly record struct GameWindow(nint Handle, Rectangle Area);

internal static class WindowLocator
{
    private const string GameExe = "League of Legends";
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, StringBuilder name, int length);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out Rectangle rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd, ref Point point);

    public static bool GameRunning()
    {
        var games = Process.GetProcessesByName(GameExe);
        foreach (var game in games) game.Dispose();
        return games.Length != 0;
    }

    public static GameWindow? Foreground()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == 0 || IsIconic(hwnd)) return null;
        var name = new StringBuilder(160);
        if (GetClassName(hwnd, name, name.Capacity) == 0 || name.ToString() != "RiotWindowClass") return null;
        GetWindowThreadProcessId(hwnd, out var pid);
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!string.Equals(process.ProcessName, GameExe, StringComparison.OrdinalIgnoreCase)) return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        { return null; }

        Point origin = Point.Empty;
        // Win32 client rectangle always starts at (0, 0), making right and bottom its dimensions.
        if (!GetClientRect(hwnd, out var client) || !ClientToScreen(hwnd, ref origin) ||
            client.Width is < 800 or > 12000 || client.Height is < 600 or > 4800 ||
            client.Width < client.Height || hwnd != GetForegroundWindow()) return null;
        var area = new Rectangle(origin, client.Size);
        return SystemInformation.VirtualScreen.Contains(area) ? new(hwnd, area) : null;
    }

    public static string[] ReadTitles(GameWindow window, CardReader reader)
    {
        var slots = new List<Bitmap>();
        try
        {
            for (int i = 0; i < 3; i++)
            {
                var box = CardReader.Region(window.Area.Size, i);
                box.Offset(window.Area.Location);
                if (!window.Area.Contains(box) || GetForegroundWindow() != window.Handle) return [];
                var slot = new Bitmap(box.Width, box.Height, PixelFormat.Format32bppArgb);
                slots.Add(slot);
                using var g = Graphics.FromImage(slot);
                g.CopyFromScreen(box.Location, Point.Empty, box.Size, CopyPixelOperation.SourceCopy);
            }
            return Foreground() == window ? reader.Scan(slots.ToArray()) : [];
        }
        finally { foreach (var slot in slots) slot.Dispose(); }
    }
}

// A vision lease expires if the client stalls, even when the game window remains visible.
internal sealed class Vision(Action<Update> send)
{
    private long deadline, generation, revision;
    public bool Active => Interlocked.Read(ref deadline) > Environment.TickCount64;
    public void ForgetHand() => Interlocked.Increment(ref revision);
    public void SetActive(bool active, long game)
    {
        if (Interlocked.Exchange(ref generation, game) != game || active != Active)
            Interlocked.Increment(ref revision);
        Interlocked.Exchange(ref deadline, active ? Environment.TickCount64 + 4600 : 0);
    }

    public async Task Run(CancellationToken token)
    {
        CardReader? reader = null;
        var filter = new StableCards();
        string[] shown = [];
        long before = -1;
        bool error = false;
        GameWindow? previous = null;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var game = Interlocked.Read(ref generation);
                var lease = Interlocked.Read(ref revision);
                var window = Active ? WindowLocator.Foreground() : null;
                if (window != previous || lease != before) filter.Check([]);
                var cards = Array.Empty<string>();
                try
                {
                    if (window is { } target)
                    {
                        reader ??= new CardReader();
                        if (!token.IsCancellationRequested && Active && WindowLocator.Foreground() == window)
                            cards = WindowLocator.ReadTitles(target, reader);
                        error = false;
                    }
                }
                catch (Exception)
                {
                    if (!error) send(new("vision", Status: "识别不可用 · 可手动比较"));
                    error = true;
                }
                token.ThrowIfCancellationRequested();
                previous = window;
                before = lease;
                if (lease != Interlocked.Read(ref revision) || !Active || window != WindowLocator.Foreground()) cards = [];
                var current = filter.Check(cards);
                if (!shown.SequenceEqual(current))
                {
                    shown = current;
                    send(new("cards", Cards: current, Round: game));
                }
                await Task.Delay(error ? 3000 : window == null ? 420 : cards.Length == 3 ? 190 : 320, token);
            }
        }
        finally { reader?.Dispose(); }
    }
}
