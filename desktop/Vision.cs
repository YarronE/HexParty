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

    public static GameWindow? Foreground() => FindForeground(false);
    public static GameWindow? Client() => FindForeground(true);
    private static GameWindow? FindForeground(bool lobby)
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == 0 || IsIconic(hwnd)) return null;
        var name = new StringBuilder(160);
        if (GetClassName(hwnd, name, name.Capacity) == 0) return null;
        if (lobby ? name.ToString() is not ("RCLIENT" or "Chrome_WidgetWin_1") :
            name.ToString() != "RiotWindowClass") return null;
        GetWindowThreadProcessId(hwnd, out var pid);
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!string.Equals(process.ProcessName, lobby ? "LeagueClientUx" : GameExe, StringComparison.OrdinalIgnoreCase)) return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        { return null; }

        Point origin = Point.Empty;
        // Win32 client rectangle always starts at (0, 0), making right and bottom its dimensions.
        if (!GetClientRect(hwnd, out var client) || !ClientToScreen(hwnd, ref origin) ||
            !Supported(client.Size, lobby) || hwnd != GetForegroundWindow()) return null;
        var area = new Rectangle(origin, client.Size);
        return SystemInformation.VirtualScreen.Contains(area) ? new(hwnd, area) : null;
    }

    internal static bool Supported(Size size, bool lobby) =>
        size.Width is >= 800 and <= 12000 && size.Height <= 4800 &&
        size.Height >= (lobby ? 450 : 600) && size.Width >= size.Height;

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int button);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);

    internal static bool StillForeground(GameWindow game) => GetForegroundWindow() == game.Handle && !IsIconic(game.Handle);

    // This is a level check, not an input hook. Never poll Tab in a
    // background window, the lobby, a replay, or without a live-game lease.
    internal static bool Scoreboard(GameWindow game) => StillForeground(game) && GetAsyncKeyState(9) < 0;

    internal static Bitmap? Crop(GameWindow window, Rectangle area, Func<bool> current)
    {
        var size = area.Size;
        area.Offset(window.Area.Location);
        if (!window.Area.Contains(area) || !current() || !StillForeground(window)) return null;
        var crop = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(crop);
            g.CopyFromScreen(area.Location, Point.Empty, size, CopyPixelOperation.SourceCopy);
            if (StillForeground(window) && current()) return crop;
            crop.Dispose();
            return null;
        }
        catch { crop.Dispose(); throw; }
    }

    // Sample only the physical primary mouse button while this game's recognized offer is visible.
    // Do not hook input. Resolve a point only on an edge, immediately reducing it to a slot.
    internal static Update? PollButton(GameWindow game, HandTracker tracker)
    {
        if (!tracker.NeedsButton || !StillForeground(game)) return null;
        bool down = GetAsyncKeyState(GetSystemMetrics(23) != 0 ? 2 : 1) < 0; // SM_SWAPBUTTON, VK_RBUTTON/VK_LBUTTON
        Hit hit = Hit.Outside;
        if (tracker.NeedsPosition && tracker.WasDown is bool previous && previous != down && GetCursorPos(out var point) &&
            Foreground() == game) hit = CardLayout.At(game.Area, point, tracker.Slots);
        return tracker.Button(down, hit, Environment.TickCount64);
    }

    // One slot check on the first clear exit frame only. Never sample
    // pointer motion between frames, or inspect a non-game foreground window.
    internal static Hit ExitSlot(GameWindow game, int count)
    {
        if (count is not (3 or 4) || Foreground() != game || !GetCursorPos(out var point) ||
            !StillForeground(game)) return Hit.Outside;
        return CardLayout.At(game.Area, point, count);
    }

    public static HandReading ReadTitles(GameWindow window, CardReader reader, int activeSlots)
    {
        Bitmap? Copy(Rectangle box)
        {
            box.Offset(window.Area.Location);
            if (!window.Area.Contains(box) || GetForegroundWindow() != window.Handle) return null;
            var slot = new Bitmap(box.Width, box.Height, PixelFormat.Format32bppArgb);
            try
            {
                using var g = Graphics.FromImage(slot);
                g.CopyFromScreen(box.Location, Point.Empty, box.Size, CopyPixelOperation.SourceCopy);
                return slot;
            }
            catch { slot.Dispose(); throw; }
        }
        var result = reader.FromWindow(window.Area.Size, activeSlots, Copy);
        return Foreground() == window ? result : HandReading.Unclear;
    }
}

// The test feed supplies generated frames and synthetic button transitions without
// activating a window, moving the cursor, or touching a running client.
internal interface IHandSource
{
    GameWindow? Foreground();
    bool Current(GameWindow window);
    HandReading Read(GameWindow window, CardReader reader, int activeSlots);
    Update? Poll(GameWindow window, HandTracker hand);
    Hit ExitSlot(GameWindow window, int count) => Hit.Outside;
}

internal sealed class GameScreen : IHandSource
{
    public GameWindow? Foreground() => WindowLocator.Foreground();
    public bool Current(GameWindow window) => WindowLocator.StillForeground(window);
    public HandReading Read(GameWindow window, CardReader reader, int activeSlots) => WindowLocator.ReadTitles(window, reader, activeSlots);
    public Update? Poll(GameWindow window, HandTracker hand) => WindowLocator.PollButton(window, hand);
    public Hit ExitSlot(GameWindow window, int count) => WindowLocator.ExitSlot(window, count);
}

// A vision lease expires if the client stalls, even when the game window remains visible.
internal sealed class Vision(Action<Update> send, IHandSource? source = null)
{
    private readonly IHandSource screen = source ?? new GameScreen();
    private long deadline, generation, revision;
    private volatile bool autoRecord = true;
    public void SetRecording(bool enabled)
    {
        if (autoRecord == enabled) return;
        autoRecord = enabled;
        ForgetHand();
    }
    public bool Active => Interlocked.Read(ref deadline) > Environment.TickCount64;
    public long Revision => Interlocked.Read(ref revision);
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
        var hand = new HandTracker();
        long before = -1;
        bool error = false;
        GameWindow? previous = null;
        try
        {
            while (!token.IsCancellationRequested)
            {
                long lease = Revision, game = Interlocked.Read(ref generation);
                var window = Active ? screen.Foreground() : null;
                if (window != previous || lease != before)
                {
                    if (hand.Visible) send(new("cards", Cards: [], Round: game, Lease: lease, Offer: hand.Number));
                    hand.Reset();
                    reader?.ClearCache();
                    previous = window;
                    before = lease;
                }
                if (window is not { } target)
                {
                    await Task.Delay(260, token);
                    continue;
                }
                bool Current() => !token.IsCancellationRequested && lease == Revision &&
                    game == Interlocked.Read(ref generation) && Active && screen.Current(target);
                void Poll()
                {
                    if (autoRecord && hand.NeedsButton && Current()) Publish(screen.Poll(target, hand));
                }
                void Clear()
                {
                    if (hand.Visible) send(new("cards", Cards: [], Round: game, Lease: lease, Offer: hand.Number));
                    hand.Reset();
                    previous = null;
                }
                void Publish(Update? change)
                {
                    if (change != null && Current()) send(change with { Round = game, Lease = lease });
                }
                try
                {
                    reader ??= new CardReader();
                    if (!Current() || screen.Foreground() != target) { Clear(); continue; }
                    // Keep sampling short clicks even during CPU inference. The reader always has
                    // exactly one outstanding read and is never disposed before that read has finished.
                    var start = Environment.TickCount64;
                    int slots = hand.Slots;
                    hand.BeginRead(start);
                    var capture = Task.Run(() => Current() ? screen.Read(target, reader, slots) : HandReading.Unclear);
                    bool lost = false;
                    try
                    {
                        while (!capture.IsCompleted && hand.Watching)
                        {
                            await Task.WhenAny(capture, Task.Delay(12));
                            if (!Current()) { lost = true; break; }
                            Poll();
                        }
                    }
                    finally { await capture; }
                    if (lost || !Current() || screen.Foreground() != target)
                    {
                        Clear();
                        continue;
                    }
                    var reading = await capture;
                    Hit CheckSlot(int count) => autoRecord && Current() ? screen.ExitSlot(target, count) : Hit.Outside;
                    Publish(hand.Observe(reading, Environment.TickCount64, start, autoRecord ? CheckSlot : null));
                    if (error) send(new("vision", Status: "", Round: game, Lease: lease));
                    error = false;
                    int interval = hand.Fading ? 52 : hand.Watching ? 95 : reading.Cards.Length >= 3 ? 75 : 205;
                    long until = Math.Max(start + interval, Environment.TickCount64 + 8);
                    while (Current())
                    {
                        Poll();
                        var left = until - Environment.TickCount64;
                        if (left <= 0) break;
                        await Task.Delay((int)Math.Min(left, hand.Watching && autoRecord ? 12 : interval), token);
                    }
                    if (!Current()) Clear();
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
                catch (Exception)
                {
                    Clear();
                    if (!error) Publish(new("vision", Status: "识别不可用 · 可手动比较"));
                    error = true;
                    await Task.Delay(3000, token);
                }
            }
        }
        finally { reader?.Dispose(); }
    }
}
