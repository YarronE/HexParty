using System.Collections.Concurrent;
using System.Diagnostics;

namespace HexParty;

internal static partial class SelfTest
{
    // Exercise the production timing loop. The only replaced boundary is the Win32
    // foreground window, pixels, and primary mouse state. No cursor/keyboard synthesis.
    private sealed class ReplayScreen : IHandSource
    {
        internal readonly GameWindow Window = new(713, new Rectangle(-1920, -120, 1920, 1080));
        public volatile bool Focus = true;
        public volatile int Scene, Button = -1, Observed = -9;
        public int Reads, Polls, Checks, FadeFrames;
        public volatile bool Delaying;

        public GameWindow? Foreground() => Focus ? Window : null;
        public bool Current(GameWindow window) => Focus && Window == window;

        public HandReading Read(GameWindow window, CardReader reader, int activeSlots)
        {
            int phase = Scene;
            if (phase == 6)
            {
                // A synthetic exit animation: initially dark, briefly lit on the right,
                // then sustained disappearance. No simulated button is pressed.
                var frame = Interlocked.Increment(ref FadeFrames);
                var size = window.Area.Size;
                return reader.FromWindow(size, activeSlots, box =>
                {
                    var image = new Bitmap(box.Width, box.Height);
                    using var g = Graphics.FromImage(image);
                    var selected = box == CardReader.Region(size, 2, 3);
                    int tone = selected && frame is 2 or 3 or 4 ? 117 : 29;
                    g.Clear(Color.FromArgb(tone, tone, tone));
                    using var brush = new SolidBrush(Color.FromArgb(tone + 18, tone + 18, tone + 18));
                    g.FillRectangle(brush, 0, 0, box.Width / 4, box.Height);
                    return image;
                });
            }
            int stage = phase switch { 2 => 1, 4 or 5 => 2, _ => 0 };
            var names = phase == 3 ? Array.Empty<string>() :
                Sample.Deck(stage, phase is 1 or 5).Select(x => Catalog.Cards[x]).ToArray();
            var result = SyntheticFrame(reader, window.Area.Size, names, activeSlots, phase == 3);
            if (Interlocked.Increment(ref Reads) == 2)
            {
                Delaying = true;
                Thread.Sleep(350); // Stale result from the previous offer must never arm it.
            }
            return result;
        }

        public Hit ExitSlot(GameWindow window, int count)
        {
            Interlocked.Increment(ref Checks);
            return Current(window) && Scene == 6 && count == 3 ? Hit.Right : Hit.Outside;
        }

        public Update? Poll(GameWindow window, HandTracker hand)
        {
            var button = Button;
            var area = window.Area;
            int slot = Math.Abs(button) - 1;
            var offset = CardLayout.Offset(slot == 4 ? 1 : slot, hand.Slots);
            var point = new Point(area.X + area.Width / 2 + (int)(offset * area.Height),
                area.Y + (int)(area.Height * (slot == 4 ? .705 : .41)));
            var hit = CardLayout.At(area, point, hand.Slots);
            var update = hand.Button(button > 0, hit, Environment.TickCount64);
            Observed = button;
            Interlocked.Increment(ref Polls);
            return update;
        }
    }

    private static async Task ReplayVision()
    {
        var feed = new ReplayScreen();
        var events = new ConcurrentQueue<Update>();
        var vision = new Vision(events.Enqueue, feed);
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(28));
        var run = Task.Run(() => vision.Run(end.Token));
        long round = 45;
        async Task WaitFor(Func<bool> ready, string name)
        {
            var clock = Stopwatch.StartNew();
            while (!ready())
            {
                if (run.IsFaulted) await run;
                Check(clock.ElapsedMilliseconds < 5500 && !end.IsCancellationRequested, "vision replay " + name);
                vision.SetActive(true, round);
                await Task.Delay(9);
            }
        }
        bool Matches(int stage, bool reroll) => events.Any(e => e.Round == round && e.Kind == "cards" &&
            e.Cards!.SequenceEqual(Sample.Deck(stage, reroll)));
        async Task Button(int value)
        {
            feed.Button = value;
            await WaitFor(() => feed.Observed == value, "button " + value);
        }
        try
        {
            vision.SetRecording(false);
            vision.SetActive(true, round);
            await WaitFor(() => feed.Delaying, "second observation started");
            feed.Scene = 1;
            await WaitFor(() => Matches(0, true), "fresh offer replaces stalled frame");
            Check(!Matches(0, false), "old OCR completion after 350 ms cannot arm the old offer");
            feed.Scene = 0;
            await WaitFor(() => Matches(0, false), "recognize with auto-record disabled");
            Check(feed.Polls == 0, "no primary-button access when disabled");
            vision.SetRecording(true);
            await WaitFor(() => feed.Observed == -1, "two confirmations and released baseline");
            var watch = Stopwatch.StartNew();
            var beforeRoll = events.Last().Offer;
            await Button(5);
            await WaitFor(() => events.Last().Cards?.Length == 0, "immediate reroll withdrawal");
            feed.Button = -2;
            feed.Scene = 1;
            await WaitFor(() => events.Last().Offer > beforeRoll && events.Last().Cards?.SequenceEqual(Sample.Deck(0, true)) == true &&
                feed.Observed == -2, "read one replacement");
            long delay = watch.ElapsedMilliseconds;
            await Button(2);
            await Button(-2);
            feed.Scene = 3;
            await WaitFor(() => events.Any(x => x.Kind == "chosen"), "selection after sustained exit");
            var selection = events.Single(x => x.Kind == "chosen");
            Check(selection.Round == round && selection.Slot == 1 && selection.Cards![selection.Slot] == "1336",
                "real OCR plus reroll plus mid-slot click");
            feed.Scene = 2;
            await WaitFor(() => Matches(1, false), "follow-up hand");
            await Button(1);
            await Button(-1);
            feed.Focus = false;
            await WaitFor(() => events.Last().Cards?.Length == 0, "switch away mid-confirmation");
            int polls = feed.Polls;
            feed.Scene = 3;
            await Task.Delay(320);
            Check(feed.Polls == polls, "no mouse monitoring outside foreground");
            feed.Focus = true;
            var count = feed.Reads;
            await WaitFor(() => feed.Reads >= count + 5, "focus returns to a missing hand");
            Check(events.Count(x => x.Kind == "chosen") == 1, "lost focus cancels pending choice");
            round++;
            feed.Scene = 0;
            vision.SetActive(true, round);
            await WaitFor(() => Matches(0, false), "new game");
            Check(events.Last().Round == round, "reset generation");
            feed.Scene = 4;
            feed.Button = -4;
            await WaitFor(() => Matches(2, false) && feed.Observed == -4, "four-card layout");
            await Button(5);
            feed.Button = -3;
            feed.Scene = 5;
            await WaitFor(() => Matches(2, true) && feed.Observed == -3, "reroll first of four");
            await Button(4);
            await Button(-4);
            feed.Scene = 3;
            await WaitFor(() => events.Any(x => x.Kind == "chosen" && x.Round == round), "fourth selection");
            var fourth = events.Single(x => x.Kind == "chosen" && x.Round == round);
            Check(fourth.Slot == 3 && fourth.Cards!.SequenceEqual(Sample.Deck(2, true)), "correct four-card offer");
            Check(events.Count(e => e.Kind == "chosen") == 2, "one selection per clicked hand");
            Check(feed.Checks == 0, "ordinary clicks never read exit position");
            round++;
            feed.Scene = 0;
            feed.Button = -1;
            await WaitFor(() => Matches(0, false) && feed.Observed == -1, "released baseline for visual hand");
            feed.Scene = 1;
            feed.Button = -3;
            await WaitFor(() => Matches(0, true) && feed.Observed == -3, "reroll with no button transition");
            feed.Scene = 6;
            await WaitFor(() => events.Any(x => x.Kind == "chosen" && x.Round == round), "visual confirmation through real title crops");
            var visual = events.Single(x => x.Kind == "chosen" && x.Round == round);
            Check(visual.Visual && visual.Slot == 2 && feed.Checks == 1 &&
                visual.Cards!.SequenceEqual(Sample.Deck(0, true)), "one visual choice from the new hand");
            feed.Scene = 2;
            await WaitFor(() => Matches(1, false), "new offer after visual confirmation");
            vision.SetRecording(false);
            Interlocked.Exchange(ref feed.FadeFrames, 0);
            feed.Scene = 6;
            await WaitFor(() => feed.FadeFrames >= 5, "opted-out close animation");
            Check(feed.Checks == 1 && events.Count(x => x.Kind == "chosen") == 3, "disabled exit observation");
            Console.WriteLine("PASS visual reroll, delayed exit flash, one slot check, next hand and opt-out through vision loop");
            Console.WriteLine($"PASS vision loop, 3/4 cards, first and middle rerolls, stalled OCR, foreground loss, opt-out, new game; simulated reroll {delay} ms");
        }
        finally
        {
            end.Cancel();
            try { await run; } catch (OperationCanceledException) when (end.IsCancellationRequested) { }
        }
    }
}
