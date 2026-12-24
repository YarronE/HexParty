namespace HexParty;

internal static partial class SelfTest
{
    private static void RunHandTests()
    {
        foreach (var screen in new[] { new Rectangle(-2560, -310, 2560, 1440), new(0, 0, 1280, 720),
            new(100, 90, 1600, 900), new(100, -1440, 3440, 1440), new(0, 0, 1024, 768) })
        {
            Point PointAt(double x, double y) => new(screen.Left + screen.Width / 2 + (int)(x * screen.Height),
                screen.Top + (int)(y * screen.Height));
            foreach (int count in new[] { 3, 4 })
            for (int i = 0; i < count; i++)
            {
                var x = CardLayout.Offset(i, count);
                Check(CardLayout.At(screen, PointAt(x, .41), count) == (Hit)i, "title inside card " + i);
                Check(CardLayout.At(screen, PointAt(x, .704), count) == Hit.Reroll, "reroll button " + i);
                Check(CardLayout.At(screen, PointAt(x, .665), count) == Hit.Outside, "card bottom gap");
            }
            Check(CardLayout.At(screen, PointAt(.17, .39)) == Hit.Outside, "card gutter");
            Check(CardLayout.At(screen, PointAt(0, .793)) == Hit.Outside, "our panel is not a game card");
            Check(CardLayout.At(screen, new(screen.X - 1, screen.Top)) == Hit.Outside, "other screen");
        }
        var first = new HandReading(Sample.Cards(false), false);
        var reroll = new HandReading([first.Cards[0], Sample.Cards(true)[1], first.Cards[2]], false);
        var gone = new HandReading([], true);
        var unknown = HandReading.Unclear;
        var state = new HandTracker();
        long Ready(bool baseline = true)
        {
            state.Reset();
            Check(state.Observe(first, 0) == null, "one read never arms a click");
            var offer = state.Observe(first, 95);
            Check(offer is { Kind: "cards", Cards.Length: 3 }, "second read arms a click");
            if (baseline) state.Button(false, Hit.Outside, 97);
            return offer!.Offer;
        }
        void Click(Hit hit, long start = 120, Hit? release = null)
        {
            state.Button(true, hit, start);
            state.Button(false, release ?? hit, start + 50);
        }
        Update? Leave(long start = 220)
        {
            Check(state.Observe(gone, start)?.Kind != "chosen", "one frame cannot confirm");
            Check(state.Observe(gone, start + 180)?.Kind != "chosen", "short exit cannot confirm");
            return state.Observe(gone, start + 410);
        }
        foreach (var hit in new[] { Hit.Left, Hit.Middle, Hit.Right })
        {
            var offer = Ready();
            Click(hit);
            var result = Leave();
            Check(result is { Kind: "chosen" } && result.Slot == (int)hit && result.Offer == offer &&
                result.Cards!.SequenceEqual(first.Cards), "correct slot and hand " + hit);
            Check(Leave(800) == null && state.Observe(first, 1300) == null && state.Observe(first, 1400) == null,
                "no duplicate choice or stale animation");
        }
        var four = new HandReading(Sample.Deck(2, false), false);
        Ready(); Click(Hit.Left);
        Check(state.Observe(four, 200) is { Cards.Length: 0 } && state.Observe(four, 301) is { Cards.Length: 4 },
            "changing layout invalidates an older click");
        state.Button(false, Hit.Outside, 313);
        Click(Hit.Fourth, 322);
        Check(Leave(420) is { Slot: 3, Cards.Length: 4 }, "fourth slot");
        Ready(); Click(Hit.Fourth);
        Check(Leave() == null, "fourth slot absent");
        Ready(); Click(Hit.Left); Click(Hit.Right, 185);
        Check(Leave(265) == null, "ambiguous clicks before next frame");
        Ready(); Click(Hit.Left); Click(Hit.Left, 185);
        Check(Leave(265)?.Slot == 0, "same target double-click");
        Ready(); Click(Hit.Left);
        Check(Leave(1200) == null, "no late closure after stalled capture");
        Ready(); Click(Hit.Left);
        state.Observe(gone, 201);
        state.Observe(gone, 331);
        Check(Leave(940) == null, "stalled capture interrupts exit");
        Ready();
        Check(Leave() == null, "collapse without clicking");
        Ready(false); Click(Hit.Left);
        Check(Leave() == null, "held before offer was available");
        Ready(); Click(Hit.Outside);
        Check(Leave() == null, "unrelated click");
        Ready(); Click(Hit.Left, release: Hit.Right);
        Check(Leave() == null, "drag between cards");
        Ready(); Click(Hit.Right, 420);
        Check(Leave(530) == null, "too old to bind a click");
        Ready();
        Check(state.Observe(first, 456, 106) is { Cards.Length: 0 } && !state.NeedsButton, "discard delayed recognition");
        Ready(); state.Observe(first, 343, 105); Click(Hit.Right, 380);
        Check(Leave(470) == null, "click age is measured from capture, not inference completion");
        // Capture may run across the click at 1440p. The original 260 ms
        // freshness cutoff still applies to the individual input frame.
        Ready(); state.BeginRead(305); Click(Hit.Middle, 380);
        state.Observe(first, 458, 305);
        Check(Leave(515) is { Slot: 1 }, "in-flight frame confirms unchanged hand before the click");
        foreach (var invalid in new[] { reroll, four, unknown, gone })
        {
            Ready(); state.BeginRead(305); Click(Hit.Middle, 380);
            state.Observe(invalid, 458, 305);
            Check(Leave(515) == null, "unverified frame cannot bind stale click");
        }
        Ready(); state.BeginRead(305); Click(Hit.Middle, 380);
        state.Observe(first, 585, 305);
        Check(Leave(620) == null, "stalled frame cannot bind stale click");
        Ready(); state.BeginRead(305); Click(Hit.Middle, 380);
        state.Observe(first, 458, 391);
        Check(Leave(515) == null, "different capture cannot resolve stale input");
        Ready(); state.BeginRead(380); Click(Hit.Middle, 420);
        state.Observe(first, 490, 380);
        Check(Leave(515) == null, "unobserved gap cannot bridge stale hand");
        Ready(); Click(Hit.Left); state.Observe(gone, 200, 106);
        Check(Leave(301) == null, "exit captured before press cannot prove choice");
        Ready(); Click(Hit.Right); state.Reset();
        Check(Leave() == null, "lost foreground, pause or game switch");
        Ready(); Click(Hit.Middle);
        state.Observe(first, 805);
        Check(Leave(890) == null, "card remained visible after failed click");
        Ready(); Click(Hit.Right);
        foreach (long ms in new[] { 220, 450, 690, 980, 1300, 1650, 2000, 2300 })
            Check(state.Observe(unknown, ms)?.Kind != "chosen", "black frame or unreadable title");
        Check(Leave(2440) == null, "expired confirmation");
        Ready(); Click(Hit.Left);
        state.Observe(unknown, 220);
        state.Observe(first, 280);
        Click(Hit.Right, 310);
        Check(Leave(420) == null, "first reappearance invalidates failed left click before re-arming");
        Ready(); Click(Hit.Left);
        state.Observe(unknown, 220);
        Check(state.NeedsButton && !state.NeedsPosition, "ambiguous gap can only cancel, no coordinates");
        Click(Hit.Right, 310);
        Check(Leave(420) == null, "unknown gap and extra press cannot confirm old target");
        Ready(); Click(Hit.Left);
        state.Observe(unknown, 220);
        Check(Leave(320)?.Slot == 0, "brief fade with no new click then clear exit");
        Ready(); Click(Hit.Left);
        state.Observe(unknown, 220);
        state.Observe(first, 280);
        state.Observe(first, 390);
        state.Button(false, Hit.Outside, 400);
        Click(Hit.Right, 420);
        Check(Leave(530)?.Slot == 2, "reappearing hand must cancel earlier failed left click before right click");
        Ready(); Click(Hit.Left);
        Check(state.Observe(reroll, 180) is { Cards.Length: 0 }, "withdraw immediately on one changed card");
        Check(state.Observe(reroll, 270)?.Cards?.SequenceEqual(reroll.Cards) == true, "recompute on a partial reroll");
        Check(Leave(340) == null, "changed hand cancels the previous click");

        var firstOffer = Ready();
        Check(state.Button(true, Hit.Reroll, 111) is { Cards.Length: 0 }, "hide on reroll press before OCR");
        state.Button(false, Hit.Reroll, 160);
        Check(state.Observe(first, 220) == null && state.Observe(first, 320) == null, "old animation suppressed");
        Check(state.Observe(reroll, 410) == null, "new group needs two independent observations");
        var second = state.Observe(reroll, 505);
        Check(second?.Cards?.SequenceEqual(reroll.Cards) == true && second.Offer > firstOffer, "new ordered offer");
        state.Button(false, Hit.Outside, 535);
        Click(Hit.Middle, 550);
        var changed = Leave(660);
        Check(changed is { Slot: 1, Kind: "chosen" } && changed.Cards![1] == reroll.Cards[1], "pick after reroll");
        Ready(); Click(Hit.Reroll);
        Check(Leave() == null, "reroll never counts as a pick");

        Ready(); state.Button(true, Hit.Left, 126);
        state.Observe(gone, 165);
        state.Button(false, Hit.Left, 180);
        Check(Leave(240)?.Slot == 0, "panel closes on mouse-down");
        Console.WriteLine("PASS click, release, sustained exit, partial reroll, blocked stale frames, focus, geometry and ambiguity");

        int checks = 0;
        Hit Position(int count) { checks++; return count == 3 ? Hit.Middle : Hit.Fourth; }
        Update? Faded(int at, int slot, Func<int, Hit>? check = null) =>
            state.Observe(new([], true, slot, true, slot < 0 ? 15 : 0), at, at - 32, check ?? Position);
        Ready();
        Check(Faded(220, 1) is { Cards.Length: 0 } && !state.NeedsButton && state.Slots == 3,
            "first flash only hides recommendations");
        Check(Faded(365, 1) == null && Faded(631, -1) is { Kind: "chosen", Slot: 1, Visual: true } &&
            checks == 1, "matching first slot check and repeated single flash confirm without a button");
        Check(Faded(880, 1) == null && checks == 1 && !state.Watching, "no repeated cursor checks after exit");
        Ready(); Faded(220, -1); Faded(390, -1);
        Check(Faded(622, -1) is { Kind: "unconfirmed", Slot: -1 } && checks == 2,
            "a collapse checks at most one slot and never chooses by hover");
        Ready(); Faded(220, -1); Faded(325, 1);
        state.Observe(new([], false, 1, true), 427, 410, Position);
        Check(Faded(631, -1) is { Kind: "chosen", Slot: 1, Visual: true } && checks == 3,
            "dark close first, then two delayed flashes visible through moving background");
        Ready(); Faded(220, 1); Faded(365, 1);
        Check(Faded(631, 1) == null && Faded(962, 1)?.Kind == "unconfirmed",
            "persistent bright gameplay cannot be treated as an animation");
        Ready(); Faded(220, 1); Faded(365, 1);
        Check(state.Observe(new([], true, -1, true, 5), 631, 610, Position) == null &&
            state.Observe(new([], true, -1, true, 5), 940, 913, Position)?.Kind == "unconfirmed",
            "a changing background cannot replace an actual drop in the clicked strip");
        Ready(); Faded(220, -1); Faded(550, 1);
        Check(Faded(682, 1)?.Kind == "unconfirmed", "late combat flashes cannot identify a pick");
        Ready(); Faded(220, 0); Faded(390, 0);
        Check(Faded(622, 0)?.Kind == "unconfirmed", "pointer at a different card");
        Ready(); Faded(220, 1); Faded(390, 2);
        Check(Faded(622, 1)?.Kind == "unconfirmed", "flicker between two slots");
        Ready(); Faded(220, 1); Faded(390, -1);
        Check(Faded(622, -1)?.Kind == "unconfirmed", "one bright frame is not enough");
        Ready(); Faded(220, 1); state.Observe(unknown, 330, 300, Position);
        Check(Faded(415, 1) == null && Faded(788, 1) == null, "unclear frame cancels visual inference");
        Ready(); Faded(220, 1); Faded(390, 1);
        Check(Faded(850, 1) == null && !state.Watching, "long gap cancels visual inference");
        Ready(); Faded(220, 1); state.Observe(reroll, 310, 290, Position);
        Check(state.Observe(reroll, 410, 390, Position) is { Kind: "cards", Cards.Length: 3 },
            "rerolled offer cancels the fade");
        checks = 0;
        Ready(); Click(Hit.Outside); Faded(220, 1); Faded(390, 1);
        Check(Faded(622, 1) == null && checks == 0, "known outside press cannot become visual evidence");
        Ready(); Click(Hit.Reroll); Faded(220, 1); Faded(390, 1);
        Check(Faded(622, 1) == null && checks == 0, "no slot check on reroll");
        Ready(); Faded(440, 1); Faded(570, 1);
        Check(Faded(855, 1)?.Kind == "unconfirmed" && checks == 0, "stale visible hand cannot be inferred");
        Ready(); Faded(220, 1); state.Reset();
        Check(Faded(390, 1) == null && Faded(622, 1) == null, "focus loss cancels visual evidence");
        Ready(); Faded(220, 1); state.Observe(gone, 359);
        Check(Faded(430, 1) == null && Faded(670, 1) == null, "opt-out cancels visual evidence");
        state.Reset(); state.Observe(four, 0); state.Observe(four, 95); state.Button(false, Hit.Outside, 97);
        Faded(220, 3); Faded(390, 3);
        Check(Faded(630, -1) is { Slot: 3, Kind: "chosen", Visual: true }, "fourth slot flash");
        Console.WriteLine("PASS in-flight OCR, exit-only visual confirmation, unknowns, rerolls, opt-out and no duplicate reads");
    }

    private static void TestVisibility(CardReader reader)
    {
        var size = new Size(1920, 1080);
        var slots = DrawTitles(size, ["灵巧", "大力", "万用瞄准镜"]);
        try
        {
            Check(!reader.Read(slots).Gone, "recognized panel is present");
            for (int i = 0; i < 3; i++)
            {
                using (var g = Graphics.FromImage(slots[i]))
                {
                    g.Clear(Color.FromArgb(25, 32, 36));
                    g.FillEllipse(Brushes.DarkSlateGray, 15, 8, 160, 35);
                }
                Check(reader.Read(slots).Gone == (i == 2), "one or two missing titles cannot signal exit");
            }
            void Shade(int slot, int value)
            {
                using var paint = Graphics.FromImage(slots[slot]);
                paint.Clear(Color.FromArgb(value, value, value));
                using var glow = new SolidBrush(Color.FromArgb(value + 18, value + 18, value + 18));
                paint.FillRectangle(glow, 0, 0, slots[slot].Width / 4, slots[slot].Height);
            }
            Shade(0, 23); Shade(1, 96); Shade(2, 31);
            Check(reader.Read(slots) is { Gone: true, Flash: 1 }, "one bright strip and two dark fading strips");
            Shade(0, 12); Shade(1, 68); Shade(2, 181);
            Check(reader.Read(slots) is { Gone: true, Flash: 2 }, "a single bright flash over a medium and dark strip");
            Shade(1, 96); Shade(2, 31);
            Shade(0, 90);
            Check(reader.Read(slots) is { Gone: true, Flash: -1 }, "two bright strips do not identify a slot");
            Shade(0, 65);
            Check(reader.Read(slots).Flash < 0, "small contrast difference does not identify a slot");
            foreach (var img in slots) { using var g = Graphics.FromImage(img); g.Clear(Color.Black); }
            Check(!reader.Read(slots).Gone, "capture failure is ambiguous");
        }
        finally { foreach (var img in slots) img.Dispose(); }
        Console.WriteLine("PASS visual distinction between present, obscured, missing and black title strips");
    }
}
