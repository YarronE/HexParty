namespace HexParty;

// [] + false means unreadable or still animating. Only [] + true is evidence of an exit.
internal readonly record struct HandReading(string[] Cards, bool Gone, int Flash = -1, bool Scene = false, int Dimmed = 0)
{
    public static HandReading Unclear => new([], false);
}

internal enum Hit { Outside = -1, Left, Middle, Right, Fourth, Reroll }

// Measured relative to the client height. The gutters, bottom edge and reroll controls
// never count as a selection. Coordinates and button samples do not leave this layer.
internal static class CardLayout
{
    internal static double Offset(int slot, int count) => .342 * (slot - (count - 1) / 2d);
    internal static Hit At(Rectangle area, Point screen, int count = 3)
    {
        if (count is not (3 or 4) || !area.Contains(screen)) return Hit.Outside;
        double x = (screen.X - area.Left - area.Width / 2d) / area.Height;
        double y = (screen.Y - area.Top) / (double)area.Height;
        for (int i = 0; i < count; i++)
        {
            double dx = Math.Abs(x - Offset(i, count));
            if (y is >= .195 and <= .65 && dx <= .137) return (Hit)i;
            if (y is >= .677 and <= .735 && dx <= .046) return Hit.Reroll;
        }
        return Hit.Outside;
    }
}

// Single-owner state machine. Tests and the demo feed the exact same observations as the game.
// A press is tied to one stable ordered hand. Never substitute the highest-ranked card.
internal sealed class HandTracker
{
    private const int MaxSampleAge = 260;
    private sealed record Press(long Number, string[] Hand, Hit Target, long Down, long? VerifyFrame);
    private long? readingStarted;
    private sealed record Fade(long Number, string[] Hand, long First, long Last, int Slot, int Seen, int Flashes);
    private Fade? fade;
    private bool inputSeen;
    private readonly StableCards stable = new();
    private string[] shown = [], blocked = [];
    private long serial, fresh, unblockAt, released, firstGone, lastGone;
    private int exits;
    private Press? tracking;
    private bool? wasDown;
    internal bool Visible => shown.Length is 3 or 4;
    internal int Slots => Visible ? shown.Length : tracking?.Hand.Length ?? fade?.Hand.Length ?? 0;
    internal bool Fading => fade != null;
    internal bool Watching => Visible || tracking != null || fade != null;
    internal bool NeedsButton => Visible || tracking != null && (released < 0 || exits == 0);
    internal bool NeedsPosition => Visible || tracking != null && released < 0;
    internal bool? WasDown => wasDown;
    internal long Number => serial;
    internal void Reset()
    {
        shown = blocked = [];
        fade = null;
        inputSeen = false;
        stable.Check([]);
        tracking = null;
        readingStarted = null;
        wasDown = null;
        exits = 0;
    }

    // A slow OCR pass can still be reading a recent frame when the user clicks.
    // It may bridge the gap only if this exact frame later verifies the same hand.
    internal void BeginRead(long at) =>
        readingStarted = Visible && at - fresh is >= 0 and <= MaxSampleAge ? at : null;

    private Update? Hide()
    {
        if (!Visible) return null;
        shown = [];
        if (!NeedsButton) wasDown = null;
        return new("cards", Cards: [], Offer: serial);
    }

    // Establish a released baseline first. Holding a button while the offer appears is not a click.
    internal Update? Button(bool down, Hit hit, long now)
    {
        if (!NeedsButton) { wasDown = null; return null; }
        if (!NeedsPosition)
        {
            // Between an ambiguous crop and a real exit, another press invalidates
            // the earlier evidence. No pointer coordinates are needed in this state.
            if (down) { tracking = null; wasDown = null; }
            return null;
        }
        var old = wasDown;
        wasDown = down;
        if (down || old == true) inputSeen = true;
        if (old == null || old == down) return null;
        if (!down)
        {
            if (tracking != null && released < 0)
            {
                if (hit != tracking.Target || now - tracking.Down > 900) tracking = null;
                else released = now;
            }
            return null;
        }
        if (hit == Hit.Reroll)
        {
            tracking = null;
            blocked = shown;
            unblockAt = now + 950;
            stable.Check([]);
            return Hide();
        }
        var late = now - fresh > MaxSampleAge;
        if (!Visible || (int)hit < 0 || (int)hit >= shown.Length ||
            late && (readingStarted is not long started || now - started is < 0 or > MaxSampleAge))
        {
            tracking = null;
            return null;
        }
        // Two different clicks without a fresh view of the hand cannot resolve a target.
        if (tracking != null && released >= 0 && fresh <= released)
        {
            if (tracking.Target != hit) tracking = null;
            return null;
        }
        tracking = new(serial, shown, hit, now, late ? readingStarted : null);
        released = -1;
        exits = 0;
        return null;
    }

    // Some foreground windows never expose a mouse-button transition. Do not
    // treat a hover or a collapsed offer as a click. A visual inference needs
    // one slot check at the first clear exit and two unique flashes at that
    // slot early in the fade, then a sustained exit. Otherwise retain the
    // candidates for optional correction without counting them as held.
    private Update? CheckFade(HandReading reading, long now, long captured, Func<int, Hit>? resolve)
    {
        if (resolve == null || reading.Cards.Length != 0 || !reading.Gone && !(fade != null && reading.Scene))
        {
            fade = null;
            return null;
        }
        if (fade is { } pending)
        {
            fade = null;
            if (now - pending.Last > 400 || now - pending.First > 1100) return null;
            var slot = pending.Slot;
            bool early = now - pending.First <= 310;
            if (reading.Flash >= 0 && reading.Flash != slot) slot = -1;
            int flashes = pending.Flashes + (early && slot >= 0 && reading.Flash == slot ? 1 : 0);
            // Repeated samples of one static bright region are not an animation.
            // The very same strip must actually darken after its peak.
            bool faded = slot >= 0 && reading.Flash < 0 && (reading.Dimmed & (1 << slot)) != 0;
            if (pending.Seen >= 2 && now - pending.First >= 380 &&
                (slot < 0 || flashes < 2 || faded || now - pending.First >= 700))
            {
                if (slot < 0 || flashes < 2 || !faded)
                    return new("unconfirmed", Cards: pending.Hand, Offer: pending.Number);
                blocked = pending.Hand;
                unblockAt = now + 1800;
                return new("chosen", Cards: pending.Hand, Slot: slot, Offer: pending.Number, Visual: true);
            }
            fade = pending with { Last = now, Seen = pending.Seen + 1, Flashes = flashes, Slot = slot };
        }
        else if (Visible && tracking == null && !inputSeen && wasDown == false)
        {
            int slot = captured - fresh is >= 0 and <= MaxSampleAge && now - captured is >= 0 and <= 150
                ? (int)resolve(shown.Length) : -1;
            if (slot < 0 || slot >= shown.Length || reading.Flash >= 0 && reading.Flash != slot) slot = -1;
            fade = new(serial, shown, now, now, slot, 1, slot >= 0 && slot == reading.Flash ? 1 : 0);
        }
        return null;
    }

    internal Update? Observe(HandReading reading, long now, long? captureStarted = null,
        Func<int, Hit>? resolveExit = null)
    {
        // Recognition latency must not refresh a stale hand. A delayed image is
        // neither another stable frame nor evidence that a click took effect.
        long captured = captureStarted ?? now;
        readingStarted = null;
        if (now - captured > MaxSampleAge)
        {
            var removal = Hide();
            Reset();
            return removal;
        }
        if (CheckFade(reading, now, captured, resolveExit) is { } alternative) return alternative;
        var ids = reading.Cards;
        if (tracking is { VerifyFrame: long required } waiting)
        {
            tracking = captured == required && !reading.Gone && ids.SequenceEqual(waiting.Hand)
                ? waiting with { VerifyFrame = null } : null;
        }
        if (tracking is { } p)
        {
            // Changed cards, long presses, stalled captures and a failed click all cancel the evidence.
            if ((reading.Gone && captured < p.Down) || now - p.Down > 2100 || (released < 0 && now - p.Down > 900) ||
                (released >= 0 && (exits == 0 ? now - released > 850 : now - lastGone > 400)) ||
                ids.Length > 0 && (!Visible || !ids.SequenceEqual(p.Hand) || released >= 0 && now - released > 540))
                tracking = null;
            else if (reading.Gone && ids.Length == 0 && released >= 0)
            {
                lastGone = now;
                if (exits++ == 0) firstGone = now;
                if (exits >= 3 && now - firstGone >= 380)
                {
                    tracking = null;
                    blocked = p.Hand;
                    unblockAt = now + 1800;
                    wasDown = null;
                    stable.Check([]);
                    return new("chosen", Cards: p.Hand, Slot: (int)p.Target, Offer: p.Number);
                }
            }
            else exits = 0;
        }

        if (blocked.Length > 0 && now >= unblockAt) blocked = [];
        if (blocked.Length > 0 && blocked.SequenceEqual(ids)) ids = [];
        var verified = stable.Check(ids);
        if (verified.Length is not (3 or 4)) return Hide();
        fresh = captured;
        if (shown.SequenceEqual(verified)) return null;
        // One reappearance invalidates the old click above. Only two matching
        // observations re-arm the offer.
        tracking = null;
        shown = verified;
        inputSeen = false;
        wasDown = null;
        return new("cards", Cards: shown, Offer: ++serial);
    }
}
