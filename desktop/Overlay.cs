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
    private const int GearWidth = 568, GearHeight = 92, SummaryHeight = 155;
    private static readonly Lazy<Bitmap> GearIcons = new(() =>
    {
        using var stream = Assets.Open("gear.png");
        using var atlas = new Bitmap(stream);
        return new Bitmap(atlas);
    });
    internal static bool CanShow(Size size, int panel, int count, int gear = 2)
    {
        if (panel == GearPanel) return count == 0 && gear > 0;
        if (panel > 0) return panel <= count;
        if (count == 0) return true;
        // Narrow displays keep the advice row clear. The side panel returns after selection.
        return Place(size, 0).Right + 6 < Place(size, 1, count).Left;
    }

    internal static Rectangle Place(Size size, int panel, int count = 3)
    {
        var scale = Math.Clamp(size.Height / 1080f, .76f, 2.5f);
        var h = size.Height;
        if (panel == GearPanel)
        {
            int width = (int)Math.Min(GearWidth * scale, size.Width - 8);
            return new((size.Width - width) / 2, (int)(h * .035), width, (int)(GearHeight * scale));
        }
        if (panel == 0)
        {
            var summary = new Rectangle((int)(15 * scale), (int)(85 * scale), (int)(342 * scale), (int)(SummaryHeight * scale));
            var strip = Place(size, GearPanel, count);
            if (count == 0 && summary.Right + 6 >= strip.Left) summary.Y = strip.Bottom + 8;
            return summary;
        }
        int w = (int)Math.Min(h * .316, size.Width - h * .342 * (count - 1) - 4);
        var center = size.Width / 2 + (int)(h * CardLayout.Offset(panel - 1, count));
        return new(center - w / 2, (int)(h * .035), w, (int)(h * .122));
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
    internal static Rectangle DraftArea(Size size)
    {
        var scale = Math.Clamp(size.Height / 860f, .78f, 2.45f);
        int w = (int)(356 * scale), h = (int)(122 * scale);
        return new(size.Width - w - 12, (int)(size.Height * .79) - h, w, h);
    }

    private static void DrawDraft(Graphics g, Hud model)
    {
        using var bg = new LinearGradientBrush(new Rectangle(0, 0, 356, 122),
            Color.FromArgb(15, 51, 62), Color.FromArgb(4, 13, 23), 18);
        using var edge = new Pen(Color.FromArgb(168, Mint), 1.5f);
        g.FillRectangle(bg, 0, 0, 356, 122);
        g.DrawRectangle(edge, 1, 1, 354, 120);
        var tips = model.Draft!;
        var caption = model.Hero.Length == 0 ? "初选建议" : tips[0].Id == model.Hero ? "可保留" : "换人建议";
        Line(g, caption, 12, 4, 94, 28, 16, Gold, FontStyle.Bold);
        Line(g, "Ctrl + Shift + H", 196, 5, 147, 25, 13, Muted, alignment: StringAlignment.Far);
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
        using var bg = new LinearGradientBrush(new Rectangle(0, 0, GearWidth, GearHeight),
            Color.FromArgb(24, 48, 60), Color.FromArgb(4, 13, 23), 15);
        g.FillRectangle(bg, 0, 0, GearWidth, GearHeight);
        using var edge = new Pen(Color.FromArgb(183, Gold), 1.5f);
        g.DrawRectangle(edge, 1, 1, GearWidth - 2, GearHeight - 2);
        using var mark = new SolidBrush(Gold);
        g.FillRectangle(mark, 0, 0, 4, GearHeight);
        if (hud.Gear is not { Length: > 0 } ids)
        {
            Line(g, hud.Build, 16, 0, GearWidth - 32, GearHeight, 20, Ink, FontStyle.Bold, StringAlignment.Center);
            return;
        }
        var first = Catalog.Gear[ids[0]];
        if (hud.Sell.Length > 0)
        {
            var old = Catalog.Gear[hud.Sell];
            Icon(g, old.Tile, 16, 15, 42, Muted);
            Line(g, "可换下", 68, 4, 124, 25, 14, Muted);
            Line(g, old.Name, 68, 27, 172, 31, 17, Ink, FontStyle.Bold);
            Line(g, "→", 237, 10, 46, 47, 26, Gold, FontStyle.Bold);
            Icon(g, first.Tile, 289, 11, 48, Gold);
            Line(g, $"可换入  ·  总价 {first.Price}", 347, 3, 212, 25, 14, Gold, FontStyle.Bold);
            Line(g, first.Name, 346, 26, 210, 32, 20, Ink, FontStyle.Bold);
            Line(g, hud.Why, 13, 60, 310, 26, 15, Mint);
            Line(g, hud.Keep.Length > 0 ? hud.Keep : "先看差价，也可保留现装", 327, 60, 226, 26,
                14, Muted, alignment: StringAlignment.Far);
            return;
        }
        Icon(g, first.Tile, 17, 17, 58, Gold);
        Line(g, "下一件", 87, 6, 72, 23, 16, Gold, FontStyle.Bold);
        Line(g, $"总价 {first.Price} 金币", 157, 6, 147, 23, 14, Muted);
        Line(g, first.Name, 86, 28, 216, 33, 22, Ink, FontStyle.Bold);
        Line(g, hud.Why, 87, 60, 216, 25, hud.Why.Length > 13 ? 13.5f : 15, Mint);
        using var divider = new Pen(Color.FromArgb(76, Muted));
        g.DrawLine(divider, 313, 16, 313, 76);
        if (ids.Length == 2)
        {
            var second = Catalog.Gear[ids[1]];
            Icon(g, second.Tile, 333, 25, 42, Muted);
            Line(g, "再考虑", 386, 15, 160, 26, 15, Muted);
            Line(g, second.Name, 386, 40, 174, 33, second.Name.Length > 8 ? 17 : 18, Ink, FontStyle.Bold);
        }
        else
        {
            Line(g, "买入后自动更新", 332, 20, 213, 52, 16, Muted, alignment: StringAlignment.Center);
        }
    }

    public static void Panel(Graphics g, Size size, Hud hud, int panel)
    {
        var state = g.Save();
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (panel == GearPanel && hud.Draft != null)
        {
            g.ScaleTransform(size.Width / 356f, size.Height / 122f);
            DrawDraft(g, hud);
            g.Restore(state);
            return;
        }
        if (panel == GearPanel)
        {
            g.ScaleTransform((float)size.Width / GearWidth, (float)size.Height / GearHeight);
            DrawGear(g, hud);
            g.Restore(state);
            return;
        }
        int height = panel == 0 ? SummaryHeight : 129;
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
            Line(g, hud.Hero, 42, 7, 191, 34, 20, Ink, FontStyle.Bold);
            Line(g, "Ctrl + Shift + H", 203, 10, 124, 27, 13.5f, Muted, alignment: StringAlignment.Far);
            g.DrawLine(separator, 16, 44, 326, 44);
            Line(g, "我方", 13, 48, 54, 24, 15, Mint, FontStyle.Bold);
            Line(g, "对方", 13, 72, 54, 24, 15, Gold, FontStyle.Bold);
            Line(g, "已选", 13, 96, 54, 24, 15, Mint, FontStyle.Bold);
            Line(g, hud.Ally, 67, 48, 261, 24, 15.5f, Ink);
            Line(g, hud.Enemy, 67, 72, 261, 24, 15.5f, Ink);
            Line(g, hud.Picks.Length > 0 ? hud.Picks : "等你选牌 · 自动记录", 67, 96, 261, 24, 15, Mint);
            Line(g, "应对", 13, 121, 54, 24, 15, Gold, FontStyle.Bold);
            var answer = hud.Counter.Length > 0 ? hud.Counter : hud.Keep.Length > 0 ? hud.Keep : "暂未看到明确威胁";
            Line(g, answer, 67, 121, 266, 24, answer.Length > 16 ? 12.5f : 14, Gold);
        }
        else
        {
            var card = hud.Cards[panel - 1];
            Line(g, panel.ToString("00"), 13, 8, 39, 31, 17, accent, FontStyle.Bold);
            Line(g, card.Title, 51, 7, 271, 33, 20, Ink, FontStyle.Bold);
            Line(g, (hot ? "更契合  ·  " : "") + card.Tag, 13, 40, 312, 26, 16, hot ? Mint : Gold, FontStyle.Bold);
            g.DrawLine(separator, 16, 69, 326, 69);
            Line(g, card.Reason, 13, 71, 314, 52, 16, Ink, wrap: true);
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
        var caption = hud.Cards.Length == 0 && hud.Gear is not { Length: > 0 } ?
            "模拟对局    /    " + hud.Build + "，暂时收起出装栏" :
            hud.Cards.Length == 0 ? "模拟对局    /    选牌结束后显示下一件，买完自动更新" :
            "模拟对局    /    选牌后自动记录，重掷后重新比较";
        Line(g, caption, 280, 734, 1040, 72, 24, Gold, FontStyle.Bold, StringAlignment.Center);
        for (int i = 0; i < PanelCount; i++)
        {
            if (!CanShow(image.Size, i, hud.Cards.Length, hud.Gear?.Length ?? 0)) continue;
            var region = Place(image.Size, i, hud.Cards.Length);
            if (i > 0 && i != GearPanel)
            {
                var center = region.X + region.Width / 2;
                using var shape = new SolidBrush(Color.FromArgb(148, 3, 12, 22));
                using var pen = new Pen(Color.FromArgb(142, 127, 157, 177), 2);
                g.FillRectangle(shape, region.Left + 14, 192, region.Width - 28, 401);
                g.DrawRectangle(pen, region.Left + 14, 192, region.Width - 28, 401);
                g.DrawPolygon(pen, new Point[] {new(center, 237),new(center+40,261),new(center+40,307),
                    new(center,331),new(center-40,307),new(center-40,261)});
                Line(g, i.ToString(), center - 32, 251, 64, 63, 32, Gold, FontStyle.Bold, StringAlignment.Center);
                Line(g, hud.Cards[i - 1].Title, region.Left + 22, 346, region.Width - 44, 63, 22, Ink, FontStyle.Bold, StringAlignment.Center);
                Line(g, "候选强化", region.Left + 22, 416, region.Width - 44, 36, 18, Muted, alignment: StringAlignment.Center);
                Line(g, "游戏内点选后自动记下", region.Left + 22, 517, region.Width - 44, 38, 18, Mint, alignment: StringAlignment.Center);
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
        var pos = hud.Draft != null ? OverlayArt.DraftArea(area.Size) : OverlayArt.Place(area.Size, panel, hud.Cards.Length);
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
