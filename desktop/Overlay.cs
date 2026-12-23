using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace HexParty;

internal static class OverlayArt
{
    private static readonly Color Ink = Color.FromArgb(241, 247, 250);
    private static readonly Color Muted = Color.FromArgb(188, 207, 221);
    private static readonly Color Mint = Color.FromArgb(107, 243, 221);
    private static readonly Color Gold = Color.FromArgb(248, 213, 151);
    internal static bool CanShow(Size size, int panel, int count)
    {
        if (panel > 0) return panel <= count;
        if (count == 0) return true;
        // Narrow displays keep the advice row clear. The side panel returns after selection.
        return Place(size, 0).Right + 6 < Place(size, 1, count).Left;
    }

    internal static Rectangle Place(Size size, int panel, int count = 3)
    {
        var scale = Math.Clamp(size.Height / 1080f, .76f, 2.5f);
        if (panel == 0) return new((int)(15 * scale), (int)(85 * scale), (int)(342 * scale), (int)(174 * scale));
        var h = size.Height;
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

    public static void Panel(Graphics g, Size size, Hud hud, int panel)
    {
        var state = g.Save();
        int height = panel == 0 ? 174 : 129;
        g.ScaleTransform(size.Width / 342f, (float)size.Height / height);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.SmoothingMode = SmoothingMode.AntiAlias;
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
            Line(g, "出装", 13, 120, 54, 24, 15, Ink, FontStyle.Bold);
            Line(g, hud.Ally, 67, 48, 261, 24, 15.5f, Ink);
            Line(g, hud.Enemy, 67, 72, 261, 24, 15.5f, Ink);
            Line(g, hud.Picks.Length > 0 ? hud.Picks : "等你选牌 · 自动记录", 67, 96, 261, 24, 15, Mint);
            Line(g, hud.Build, 67, 120, 261, 24, hud.Build.Length > 16 ? 13.5f : 15f, Ink, FontStyle.Bold);
            Line(g, hud.Why, 67, 143, 261, 23, 13.5f, Gold);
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
        Line(g, "模拟对局    /    选牌后自动记录，重掷后重新比较", 280, 734, 1040, 72, 24, Gold, FontStyle.Bold, StringAlignment.Center);
        for (int i = 0; i <= hud.Cards.Length; i++)
        {
            if (!CanShow(image.Size, i, hud.Cards.Length)) continue;
            var region = Place(image.Size, i, hud.Cards.Length);
            if (i > 0)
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
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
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
        TopMost = true;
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
        var pos = OverlayArt.Place(area.Size, panel, hud.Cards.Length);
        pos.Offset(area.Location);
        if (pos != Bounds) Bounds = pos;
        if (current != hud) { current = hud; Invalidate(); }
        if (!Visible) Show();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (current != null) OverlayArt.Panel(e.Graphics, ClientSize, current, panel);
    }
}
