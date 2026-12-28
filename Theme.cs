using System.Drawing.Drawing2D;

namespace CodexUsageWidget;

static class Theme
{
    public static readonly Color Background = Color.FromArgb(10, 20, 30);
    public static readonly Color Text = Color.FromArgb(239, 240, 245);
    public static readonly Color Muted = Color.FromArgb(143, 173, 194);
    public static readonly Color Mint = Color.FromArgb(29, 210, 230);
    // Green while there is plenty left, yellow under 40%, red under 15%.
    public static Color Level(double? left) => left < 15 ? Color.FromArgb(240, 84, 84) : left < 40 ? Color.FromArgb(240, 196, 64) : Color.FromArgb(52, 199, 123);
    public static readonly Image CodexLogo = Logo("codex"), ClaudeLogo = Logo("claude"), AntigravityLogo = Logo("antigravity");
    static Image Logo(string name) => Image.FromStream(typeof(Theme).Assembly.GetManifestResourceStream($"CodexUsageWidget.Assets.{name}.png")!);
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) return path;
        path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure();
        return path;
    }
    public static void Label(Graphics g, string text, Rectangle rect, float size, Color color, bool bold = false, bool right = false, bool center = false)
    {
        using var font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(g, text, font, rect, color, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | (center ? TextFormatFlags.HorizontalCenter : right ? TextFormatFlags.Right : TextFormatFlags.Left));
    }
    public static void Bar(Graphics g, RectangleF rect, double? value, Color accent)
    {
        using var shape = Round(rect, rect.Height / 2);
        using var track = new SolidBrush(Color.FromArgb(30, 44, 57)); g.FillPath(track, shape);
        if (value is not > 0) return;
        using var fillShape = Round(rect with { Width = Math.Max(rect.Height, (float)(rect.Width * value / 100)) }, rect.Height / 2);
        using var fill = new SolidBrush(accent); g.FillPath(fill, fillShape);
    }
    // Every account is a flat row: name and details on one line, two limits below, a hairline under it.
    public const int CardHeight = 52, Edge = 8, Gap = 16;
    public static void Card(Graphics g, Size size, bool hovered)
    {
        if (hovered) { using var shape = Round(new RectangleF(0, 0, size.Width, size.Height - 2), 8); using var fill = new SolidBrush(Color.FromArgb(16, 29, 41)); g.FillPath(fill, shape); }
        using var line = new Pen(Color.FromArgb(27, 40, 52)); g.DrawLine(line, Edge, size.Height - 1, size.Width - Edge, size.Height - 1);
    }
    public static void Header(Graphics g, int width, Image logo, string name, string info, Color infoColor)
    {
        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(logo, new Rectangle(Edge, 5, 16, 16));
        g.PixelOffsetMode = PixelOffsetMode.Default;
        using var font = new Font("Segoe UI", 7);
        int infoWidth = Math.Min(TextRenderer.MeasureText(info, font).Width, (width - 30) * 3 / 5);
        Label(g, name, new Rectangle(30, 4, width - infoWidth - 30 - Edge - 6, 18), 8.5f, Text, true);
        Label(g, info, new Rectangle(width - infoWidth - Edge, 4, infoWidth, 18), 7, infoColor, right: true);
    }
    public static void Metric(Graphics g, int x, int width, string name, double? left, string reset)
    {
        Label(g, name == "5-hour" ? "5h" : name == "Weekly" ? "7d" : name, new Rectangle(x, 25, 20, 16), 7.5f, Muted);
        Label(g, left is { } n ? $"{n:0}%" : "—", new Rectangle(x + 20, 24, 42, 17), 9.5f, left < 15 ? Level(left) : Text, true);
        Label(g, width >= 260 ? reset : reset.Split(" · ")[0].Replace("Resets in ", "↻ "), new Rectangle(x + 62, 25, width - 62, 16), 7.25f, Muted, right: true);
        Bar(g, new RectangleF(x, 43, width, 3), left, Level(left));
    }
}

sealed class BufferedPanel : Panel
{
    public BufferedPanel() { DoubleBuffered = true; ResizeRedraw = true; }
}

sealed class BufferedFlowPanel : FlowLayoutPanel
{
    public BufferedFlowPanel() { DoubleBuffered = true; ResizeRedraw = true; }
}

sealed class SoftButton : Button
{
    bool hovered, pressed;
    public bool Selected { get; set; }
    public SoftButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; BackColor = Color.Transparent; ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 8.25f); Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);
        using var path = Theme.Round(new RectangleF(.5f, .5f, Width - 1, Height - 1), 8);
        if (hovered || pressed) { using var fill = new SolidBrush(pressed ? Color.FromArgb(27, 43, 57) : Color.FromArgb(21, 35, 48)); g.FillPath(fill, path); }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? ForeColor : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues) { using var pen = new Pen(Theme.Muted); g.DrawPath(pen, path); }
    }
}
