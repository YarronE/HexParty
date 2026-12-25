using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace HexParty;

internal static class OverlayArt
{
    private static readonly Color Ink = Color.FromArgb(241, 247, 250);
    private static readonly Color Muted = Color.FromArgb(188, 207, 221);
    private static readonly Color Mint = Color.FromArgb(107, 243, 221);
    private static readonly Color Gold = Color.FromArgb(248, 213, 151);
    internal const int GearPanel = 5;
    internal const int PanelCount = GearPanel + 1;
    private const int GearWidth = 568, GearHeight = 92;
    private static int StripWidth(Hud hud) => hud.Sell.Length == 0 && hud.Gear is { Length: 1 } ? 336 : GearWidth;
    private static string Answer(Hud hud) => hud.Counter.Length > 0 ? hud.Counter : hud.Sell.Length > 0 ? "" : hud.Keep;
    private static int SummaryHeight(Hud hud) => 105 + (hud.Picks.Length > 0 ? 24 : 0) + (Answer(hud).Length > 0 ? 24 : 0);
    private static int DraftHeight(int rows) => 38 + rows * 28;
    private static int CardHeight(Hud hud) => hud.Cards.Any(c => c.Reason.Length > 36 || c.Title.Length > 10 && c.Tag.Length > 6) ? 126 : 104;
    private static readonly Lazy<Bitmap> GearIcons = new(() => Atlas("gear.png"));
    private static readonly Lazy<Bitmap> PreviewSymbols = new(() => Atlas("symbols.png"));
    private static Bitmap Atlas(string file)
    {
        using var stream = Assets.Open(file);
        using var atlas = new Bitmap(stream);
        return new Bitmap(atlas);
    }
    internal static bool CanShow(Size size, int panel, int count, int gear = 2)
    {
        if (panel == GearPanel) return count == 0 && gear > 0;
        if (panel > 0) return panel <= count;
        if (count == 0) return true;
        // Narrow displays keep the advice row clear. The side panel returns after selection.
        return Place(size, 0).Right + 6 < Place(size, 1, count).Left;
    }

    // The preview, test surfaces and live windows all use the same content-dependent bounds.
    internal static Rectangle BoundsFor(Size size, int panel, Hud hud)
    {
        if (hud.Draft != null) return DraftArea(size, hud.Draft.Length, hud.DraftTitle.Length > 0);
        return Place(size, panel, hud.Cards.Length, StripWidth(hud), SummaryHeight(hud), CardHeight(hud));
    }

    private static Rectangle Place(Size size, int panel, int count = 3, int stripWidth = GearWidth,
        int summaryHeight = 153, int cardHeight = 126)
    {
        var scale = Math.Clamp(size.Height / 1080f, .76f, 2.5f);
        var h = size.Height;
        if (panel == GearPanel)
        {
            int width = (int)Math.Min(stripWidth * scale, size.Width - 8);
            return new((size.Width - width) / 2, (int)(h * .035), width, (int)(GearHeight * scale));
        }
        if (panel == 0)
        {
            var summary = new Rectangle((int)(15 * scale), (int)(85 * scale), (int)(342 * scale), (int)(summaryHeight * scale));
            var strip = Place(size, GearPanel, count, stripWidth);
            if (count == 0 && summary.Right + 6 >= strip.Left) summary.Y = strip.Bottom + 8;
            return summary;
        }
        int w = (int)Math.Min(h * .316, size.Width - h * .342 * (count - 1) - 4);
        var center = size.Width / 2 + (int)(h * CardLayout.Offset(panel - 1, count));
        return new(center - w / 2, (int)(h * .035), w, (int)(h * cardHeight / 1080f));
    }

    private static void Line(Graphics g, string text, float x, float y, float width, float height, float px,
        Color color, FontStyle style = FontStyle.Regular, StringAlignment alignment = StringAlignment.Near, bool wrap = false)
    {
        using var f = new Font("Microsoft YaHei UI", px, style, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat
        {
            Trimming = StringTrimming.EllipsisCharacter,
            Alignment = alignment,
            LineAlignment = StringAlignment.Center,
            FormatFlags = wrap ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap
        };
        g.DrawString(text, f, brush, new RectangleF(x, y, width, height), format);
    }

    private static void Icon(Graphics g, int tile, int x, int y, int side, Color color)
    {
        var atlas = GearIcons.Value;
        var columns = atlas.Width / 64;
        var src = new Rectangle(tile % columns * 64, tile / columns * 64, 64, 64);
        g.DrawImage(atlas, new Rectangle(x, y, side, side), src, GraphicsUnit.Pixel);
        using var pen = new Pen(color, 1.5f);
        g.DrawRectangle(pen, x - 1, y - 1, side + 1, side + 1);
    }

    // Keep the center (champion cards), top (bench) and bottom controls clear.
    // Use one narrow strip on the right, independent of the in-game card panels.
    private static Rectangle DraftArea(Size size, int rows, bool ranked)
    {
        var scale = Math.Clamp(size.Height / 860f, .78f, 2.45f);
        int w = (int)(356 * scale), h = (int)(DraftHeight(rows) * scale);
        // Leave the visible portrait strips and ban icons unobstructed.
        int top = ranked ? Math.Max((int)Math.Ceiling(size.Height * 496d / 720) + 1, (int)(size.Height * .89) - h)
            : (int)(size.Height * .79) - h;
        return new(size.Width - w - 12, top, w, h);
    }

    private static void DrawDraft(Graphics g, Hud model)
    {
        int height = DraftHeight(model.Draft!.Length);
        using var bg = new LinearGradientBrush(new Rectangle(0, 0, 356, height),
            Color.FromArgb(15, 51, 62), Color.FromArgb(4, 13, 23), 18);
        using var edge = new Pen(Color.FromArgb(168, Mint), 1.5f);
        g.FillRectangle(bg, 0, 0, 356, height);
        g.DrawRectangle(edge, 1, 1, 354, height - 2);
        var tips = model.Draft!;
        var caption = model.DraftTitle.Length > 0 ? model.DraftTitle : model.Hero.Length == 0 ? "初选建议" : tips[0].Id == model.Hero ? "可保留" : "换人建议";
        Line(g, caption, 12, 4, 330, 28, 16, Gold, FontStyle.Bold);
        for (int n = 0; n < tips.Length; n++)
        {
            var tip = tips[n];
            var y = 32 + n * 28;
            var color = n == 0 ? Mint : Ink;
            var name = Catalog.HeroNames[tip.Id];
            Line(g, name, 12, y, 122, 27, name.Length > 6 ? 14 : n == 0 ? 17 : 15, color, FontStyle.Bold);
            Line(g, tip.Reason, 138, y, 209, 27, tip.Reason.Length > 12 ? 13 : 14, n == 0 ? color : Muted);
        }
    }

    private static void DrawGear(Graphics g, Hud hud)
    {
        var width = StripWidth(hud);
        using var bg = new LinearGradientBrush(new Rectangle(0, 0, width, GearHeight),
            Color.FromArgb(24, 48, 60), Color.FromArgb(4, 13, 23), 15);
        g.FillRectangle(bg, 0, 0, width, GearHeight);
        using var edge = new Pen(Color.FromArgb(183, Gold), 1.5f);
        g.DrawRectangle(edge, 1, 1, width - 2, GearHeight - 2);
        using var mark = new SolidBrush(Gold);
        g.FillRectangle(mark, 0, 0, 4, GearHeight);
        if (hud.Gear is not { Length: > 0 } ids)
        {
            Line(g, hud.Build, 16, 0, width - 32, GearHeight, 20, Ink, FontStyle.Bold, StringAlignment.Center);
            return;
        }
        var first = Catalog.Gear[ids[0]];
        if (hud.Sell.Length > 0)
        {
            var old = Catalog.Gear[hud.Sell];
            Icon(g, old.Tile, 18, 15, 38, Muted);
            Line(g, old.Name, 66, 10, 172, 47, old.Name.Length > 9 ? 15 : 17, Muted, FontStyle.Bold);
            Line(g, "→", 235, 8, 46, 47, 26, Gold, FontStyle.Bold);
            Icon(g, first.Tile, 286, 10, 48, Gold);
            Line(g, first.Name, 345, 4, 212, 32, first.Name.Length > 9 ? 17 : 20, Ink, FontStyle.Bold);
            var cost = hud.TradeCost is int net ? net > 0 ? $"补 {net} 金币" : $"余 {-net} 金币" : $"总价 {first.Price} 金币";
            Line(g, cost, 346, 35, 212, 23, 14, Gold);
            var warn = hud.Keep.Length > 0;
            Line(g, hud.Why, 14, 60, warn ? 302 : 538, 26, warn && hud.Why.Length > 18 ? 13 : 15, Mint);
            if (warn) Line(g, hud.Keep, 319, 60, 234, 26, hud.Keep.Length > 15 ? 12.5f : 14, Gold, alignment: StringAlignment.Far);
            return;
        }
        var reason = hud.Why.Length > 0 && hud.Why != "常用路线";
        Icon(g, first.Tile, 17, 17, 58, Gold);
        Line(g, "下一件", 87, reason ? 6 : 16, 72, 23, 16, Gold, FontStyle.Bold);
        Line(g, $"总价 {first.Price} 金币", 157, reason ? 6 : 16, 147, 23, 14, Muted);
        Line(g, first.Name, 86, reason ? 28 : 39, 226, 33, first.Name.Length > 9 ? 18 : 22, Ink, FontStyle.Bold);
        if (reason) Line(g, hud.Why, 87, 60, ids.Length == 2 ? 224 : 240, 25, hud.Why.Length > 13 ? 13.5f : 15, Mint);
        if (ids.Length == 1) return;
        using var divider = new Pen(Color.FromArgb(76, Muted));
        g.DrawLine(divider, 315, 16, 315, 76);
        var second = Catalog.Gear[ids[1]];
        Icon(g, second.Tile, 333, 25, 42, Muted);
        Line(g, "备选", 386, 15, 160, 26, 15, Muted);
        Line(g, second.Name, 386, 40, 174, 33, second.Name.Length > 8 ? 15 : 18, Ink, FontStyle.Bold);
    }

    public static void Panel(Graphics g, Size size, Hud hud, int panel)
    {
        var state = g.Save();
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (panel == GearPanel && hud.Draft != null)
        {
            g.ScaleTransform(size.Width / 356f, (float)size.Height / DraftHeight(hud.Draft.Length));
            DrawDraft(g, hud);
            g.Restore(state);
            return;
        }
        if (panel == GearPanel)
        {
            g.ScaleTransform((float)size.Width / StripWidth(hud), (float)size.Height / GearHeight);
            DrawGear(g, hud);
            g.Restore(state);
            return;
        }
        int height = panel == 0 ? SummaryHeight(hud) : CardHeight(hud);
        g.ScaleTransform(size.Width / 342f, (float)size.Height / height);
        var summary = panel == 0;
        var hot = !summary && hud.Cards[panel - 1].Highlight;
        var accent = summary ? Gold : hot ? Mint : Color.FromArgb(126, 165, 182);
        using var bg = new LinearGradientBrush(new Rectangle(0, 0, 342, height), hot ? Color.FromArgb(13, 60, 66) :
            Color.FromArgb(13, 35, 51), Color.FromArgb(4, 13, 23), 30);
        g.FillRectangle(bg, 0, 0, 342, height);
        using var edge = new Pen(Color.FromArgb(hot ? 240 : 140, accent), hot ? 2.5f : 1.5f);
        using var mark = new SolidBrush(accent);
        g.DrawRectangle(edge, 1, 1, 340, height - 2);
        g.FillRectangle(mark, 0, 0, hot ? 342 : 62, 3);
        using var separator = new Pen(Color.FromArgb(58, 182, 211, 227));
        if (summary)
        {
            g.FillPolygon(mark, new PointF[] {new(23, 12), new(27, 21), new(36, 25), new(27, 29),
                new(23, 38), new(19, 29), new(10, 25), new(19, 21)});
            Line(g, hud.Hero, 42, 7, 284, 34, 20, Ink, FontStyle.Bold);
            g.DrawLine(separator, 16, 44, 326, 44);
            Line(g, "我方", 13, 48, 54, 24, 15, Mint, FontStyle.Bold);
            Line(g, "对方", 13, 72, 54, 24, 15, Gold, FontStyle.Bold);
            Line(g, hud.Ally, 67, 48, 261, 24, 15.5f, Ink);
            Line(g, hud.Enemy, 67, 72, 261, 24, 15.5f, Ink);
            if (hud.Picks.Length > 0)
                Line(g, hud.Picks, 13, 96, 319, 24, hud.Picks.Length > 18 ? 13 : 15, Mint);
            if (Answer(hud) is { Length: > 0 } answer)
            {
                Line(g, "应对", 13, height - 33, 54, 24, 15, Gold, FontStyle.Bold);
                Line(g, answer, 67, height - 33, 266, 24, answer.Length > 16 ? 12.5f : 14, Gold);
            }
        }
        else
        {
            var card = hud.Cards[panel - 1];
            if (hot) g.FillPolygon(mark, new Point[] {new(20, 16),new(26, 22),new(20, 28),new(14, 22)});
            int left = hot ? 32 : 13;
            int badge = card.Tag.Length == 0 ? 0 : card.Tag.Length * 14 + 12;
            bool separate = badge > 0 && 329 - left - badge < card.Title.Length * 16 + 10;
            var room = 329 - left - (separate ? 0 : badge);
            Line(g, card.Title, left, 6, room, 33, room < card.Title.Length * 20 + 12 ? 16 : 20, Ink, FontStyle.Bold);
            if (badge > 0) Line(g, card.Tag, separate ? 13 : 329 - badge, separate ? 36 : 7, badge, separate ? 21 : 31,
                14, card.Tag.Contains("冲突") || card.Tag.Contains("样本") ? Gold : Mint, FontStyle.Bold,
                separate ? StringAlignment.Near : StringAlignment.Far);
            int top = separate ? 58 : 39;
            Line(g, card.Reason, 13, top, 316, height - top - 6, card.Reason.Length > 37 ? 15 : 16, Ink, wrap: true);
        }
        g.Restore(state);
    }

    // The demo uses the exact same placement and drawing code, with a generated empty background.
    internal static Bitmap Preview(Hud hud)
    {
        var image = new Bitmap(1600, 900, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(image);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.FromArgb(6, 15, 25));
        using var glow = new GraphicsPath();
        glow.AddEllipse(-200, -320, 2000, 1620);
        using var halo = new PathGradientBrush(glow)
        {
            CenterColor = Color.FromArgb(24, 62, 79),
            SurroundColors = [Color.FromArgb(6, 15, 25)]
        };
        g.FillPath(halo, glow);
        if (hud.Cards.Length == 0 && hud.Gear is not { Length: > 0 })
            Line(g, hud.Build, 280, 385, 1040, 72, 24, Gold, FontStyle.Bold, StringAlignment.Center);
        for (int i = 0; i < PanelCount; i++)
        {
            if (!CanShow(image.Size, i, hud.Cards.Length, hud.Gear?.Length ?? 0)) continue;
            var region = BoundsFor(image.Size, i, hud);
            if (i > 0 && i != GearPanel)
            {
                var center = region.X + region.Width / 2;
                using var shape = new SolidBrush(Color.FromArgb(148, 3, 12, 22));
                using var pen = new Pen(Color.FromArgb(142, 127, 157, 177), 2);
                g.FillRectangle(shape, region.Left + 14, 192, region.Width - 28, 401);
                g.DrawRectangle(pen, region.Left + 14, 192, region.Width - 28, 401);
                var title = hud.Cards[i - 1].Title;
                var id = Catalog.Cards.FirstOrDefault(item => item.Value == title).Key;
                if (id != null && Catalog.Marks.TryGetValue(id, out var symbol))
                    g.DrawImage(PreviewSymbols.Value, new Rectangle(center - 44, 286, 88, 88), Symbols.Tile(symbol.Tile), GraphicsUnit.Pixel);
                Line(g, title, region.Left + 16, 384, region.Width - 32, 80, 22, Ink, FontStyle.Bold, StringAlignment.Center, wrap: true);
            }
            var state = g.Save();
            g.TranslateTransform(region.Left, region.Top);
            Panel(g, region.Size, hud, i);
            g.Restore(state);
        }
        return image;
    }
}

internal sealed class GlassPanel(int panel) : Form
{
    private Hud? current;
    private const uint NoActivate = 0x0010, NoOwnerOrder = 0x0200, ShowPanel = 0x0040,
        HidePanel = 0x0080, NoMove = 0x0002, NoSize = 0x0001, NoOrder = 0x0004;
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint handle, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint handle);
    internal bool Presented => IsHandleCreated && IsWindowVisible(Handle);

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.Style |= 0x08000000; // WS_DISABLED: never take keyboard input.
            // NOACTIVATE | LAYERED | TRANSPARENT | TOOLWINDOW
            p.ExStyle |= 0x08000000 | 0x00080000 | 0x20 | 0x80;
            return p;
        }
    }

    public void Init()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        // Form.TopMost would re-apply the property during handle creation and
        // may activate the new window. Use HWND_TOPMOST with SWP_NOACTIVATE only.
        Enabled = false; // This is a drawing surface, never an input target.
        SetStyle(ControlStyles.Selectable, false);
        DoubleBuffered = true;
        Opacity = .962;
        BackColor = Color.FromArgb(6, 16, 28);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084) { m.Result = new IntPtr(-1); return; } // HTTRANSPARENT
        if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }

    public void Present(Rectangle area, Hud hud)
    {
        var pos = OverlayArt.BoundsFor(area.Size, panel, hud);
        pos.Offset(area.Location);
        if (current != hud) { current = hud; Invalidate(); }
        // Avoid Form.Show's managed focus path, even on first presentation.
        // HWND_TOPMOST is applied only on show or relocation, never in a focus loop.
        if (!Presented || pos != Bounds)
        {
            SetWindowPos(Handle, -1, pos.X, pos.Y, pos.Width, pos.Height, ShowPanel | NoActivate | NoOwnerOrder);
            Invalidate();
        }
    }

    internal void Withdraw()
    {
        if (Presented)
            SetWindowPos(Handle, 0, 0, 0, 0, 0, HidePanel | NoActivate | NoOwnerOrder | NoMove | NoSize | NoOrder);
        current = null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (current != null) OverlayArt.Panel(e.Graphics, ClientSize, current, panel);
    }
}
