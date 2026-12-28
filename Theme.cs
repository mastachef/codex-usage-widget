using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace CodexUsageWidget;

sealed record ThemePalette(string Name, string Bg, string Text, string Muted, string Accent, string Good, string Warn, string Low);

static class Theme
{
    public static readonly ThemePalette[] Presets =
    [
        new("Midnight",    "#0A141E", "#EFF0F5", "#8FADC2", "#1DD2E6", "#34C77B", "#F0C440", "#F05454"),
        new("OLED Black",  "#000000", "#F3F5F8", "#8A95A5", "#38BDF8", "#22C55E", "#FACC15", "#EF4444"),
        new("Graphite",    "#16181D", "#ECEEF3", "#98A0B3", "#A78BFA", "#34D399", "#FBBF24", "#F87171"),
        new("Catppuccin",  "#1E1E2E", "#CDD6F4", "#A6ADC8", "#CBA6F7", "#A6E3A1", "#F9E2AF", "#F38BA8"),
        new("Tokyo Night", "#1A1B26", "#C0CAF5", "#7982A9", "#7DCFFF", "#9ECE6A", "#E0AF68", "#F7768E"),
        new("Nord",        "#242933", "#ECEFF4", "#9AA8BC", "#88C0D0", "#A3BE8C", "#EBCB8B", "#BF616A"),
        new("Emerald",     "#091713", "#E9F5F0", "#84ADA0", "#34D399", "#34D399", "#FBBF24", "#F87171"),
        new("Daylight",    "#F6F8FA", "#1F2328", "#59636E", "#0969DA", "#1A7F37", "#BF8700", "#CF222E"),
    ];

    public static Color Background { get; private set; } = Color.FromArgb(10, 20, 30);
    public static Color Text { get; private set; } = Color.FromArgb(239, 240, 245);
    public static Color Muted { get; private set; } = Color.FromArgb(143, 173, 194);
    public static Color Mint { get; private set; } = Color.FromArgb(29, 210, 230);
    public static Color Good { get; private set; } = Color.FromArgb(52, 199, 123);
    public static Color Warn { get; private set; } = Color.FromArgb(240, 196, 64);
    public static Color Low { get; private set; } = Color.FromArgb(240, 84, 84);

    public static Color CardHover { get; private set; } = Color.FromArgb(16, 29, 41);
    public static Color ButtonHover { get; private set; } = Color.FromArgb(21, 35, 48);
    public static Color ButtonPressed { get; private set; } = Color.FromArgb(27, 43, 57);
    public static Color Track { get; private set; } = Color.FromArgb(30, 44, 57);
    public static Color Divider { get; private set; } = Color.FromArgb(27, 40, 52);
    public static Color Border { get; private set; } = Color.FromArgb(42, 64, 82);

    public static bool IsLight { get; private set; }
    public static int BarHeight { get; private set; } = 3;
    public static string BarMode { get; private set; } = "TrafficLight";
    public static float Scale { get; private set; } = 1f;
    public static bool ShowBorder { get; private set; } = true;
    public static bool ShowDividers { get; private set; } = true;
    public static string CornerStyle { get; private set; } = "Sharp";
    public static bool MaskEmails { get; private set; }

    public static int S(int px) => (int)Math.Round(px * Scale);
    public static float SF(float pt) => pt * Scale;

    public static int CardHeight => S(52) + Math.Max(0, BarHeight - 3);
    public const int Edge = 8, Gap = 16;

    public static Color ParseHex(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var s = hex.Trim().TrimStart('#');
        if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        return fallback;
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        int C(int x, int y) => Math.Clamp((int)Math.Round(x + (y - x) * t), 0, 255);
        return Color.FromArgb(C(a.R, b.R), C(a.G, b.G), C(a.B, b.B));
    }

    public static void ApplyPresetToSettings(Settings s, string presetName)
    {
        var p = Presets.FirstOrDefault(x => string.Equals(x.Name, presetName, StringComparison.OrdinalIgnoreCase)) ?? Presets[0];
        s.ThemePreset = p.Name;
        s.BackgroundColor = p.Bg;
        s.TextColor = p.Text;
        s.MutedColor = p.Muted;
        s.AccentColor = p.Accent;
        s.GoodColor = p.Good;
        s.WarnColor = p.Warn;
        s.LowColor = p.Low;
    }

    public static void Apply(Settings s)
    {
        if (!string.Equals(s.ThemePreset, "Custom", StringComparison.OrdinalIgnoreCase))
        {
            var p = Presets.FirstOrDefault(x => string.Equals(x.Name, s.ThemePreset, StringComparison.OrdinalIgnoreCase)) ?? Presets[0];
            s.ThemePreset = p.Name;
            if (string.IsNullOrWhiteSpace(s.BackgroundColor)) s.BackgroundColor = p.Bg;
            Background = ParseHex(p.Bg, Color.FromArgb(10, 20, 30));
            Text = ParseHex(p.Text, Color.FromArgb(239, 240, 245));
            Muted = ParseHex(p.Muted, Color.FromArgb(143, 173, 194));
            Mint = ParseHex(p.Accent, Color.FromArgb(29, 210, 230));
            Good = ParseHex(p.Good, Color.FromArgb(52, 199, 123));
            Warn = ParseHex(p.Warn, Color.FromArgb(240, 196, 64));
            Low = ParseHex(p.Low, Color.FromArgb(240, 84, 84));
            s.BackgroundColor = ToHex(Background);
            s.TextColor = ToHex(Text);
            s.MutedColor = ToHex(Muted);
            s.AccentColor = ToHex(Mint);
            s.GoodColor = ToHex(Good);
            s.WarnColor = ToHex(Warn);
            s.LowColor = ToHex(Low);
        }
        else
        {
            var def = Presets[0];
            Background = ParseHex(s.BackgroundColor, ParseHex(def.Bg, Color.FromArgb(10, 20, 30)));
            Text = ParseHex(s.TextColor, ParseHex(def.Text, Color.FromArgb(239, 240, 245)));
            Muted = ParseHex(s.MutedColor, ParseHex(def.Muted, Color.FromArgb(143, 173, 194)));
            Mint = ParseHex(s.AccentColor, ParseHex(def.Accent, Color.FromArgb(29, 210, 230)));
            Good = ParseHex(s.GoodColor, ParseHex(def.Good, Color.FromArgb(52, 199, 123)));
            Warn = ParseHex(s.WarnColor, ParseHex(def.Warn, Color.FromArgb(240, 196, 64)));
            Low = ParseHex(s.LowColor, ParseHex(def.Low, Color.FromArgb(240, 84, 84)));
        }

        double lum = (0.299 * Background.R + 0.587 * Background.G + 0.114 * Background.B) / 255.0;
        IsLight = lum > 0.55;
        CardHover = Mix(Background, Text, IsLight ? 0.05 : 0.06);
        ButtonHover = Mix(Background, Text, IsLight ? 0.08 : 0.09);
        ButtonPressed = Mix(Background, Text, IsLight ? 0.14 : 0.15);
        Track = Mix(Background, Text, IsLight ? 0.12 : 0.11);
        Divider = Mix(Background, Muted, IsLight ? 0.25 : 0.16);
        Border = Mix(Background, Muted, IsLight ? 0.42 : 0.28);

        BarHeight = Math.Clamp(s.BarHeight <= 0 ? 3 : s.BarHeight, 2, 8);
        BarMode = s.BarMode is "Accent" or "PureAccent" ? s.BarMode : "TrafficLight";
        Scale = Math.Clamp(s.ScalePercent <= 0 ? 100 : s.ScalePercent, 85, 130) / 100f;
        ShowBorder = s.ShowBorder;
        ShowDividers = s.ShowDividers;
        CornerStyle = s.CornerStyle is "SmallRound" or "Rounded" ? s.CornerStyle : "Sharp";
        MaskEmails = s.MaskEmails;
    }

    public static Color Level(double? left)
    {
        if (BarMode == "PureAccent") return Mint;
        if (BarMode == "Accent") return left < 15 ? Low : Mint;
        return left < 15 ? Low : left < 40 ? Warn : Good;
    }

    public static string DisplayName(string name)
    {
        if (!MaskEmails || string.IsNullOrEmpty(name)) return name;
        int at = name.IndexOf('@');
        if (at <= 0) return name;
        var prefix = name[..Math.Min(2, at)];
        return $"{prefix}•••{name[at..]}";
    }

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
        using var track = new SolidBrush(Track); g.FillPath(track, shape);
        if (value is not > 0) return;
        using var fillShape = Round(rect with { Width = Math.Max(rect.Height, (float)(rect.Width * value / 100)) }, rect.Height / 2);
        using var fill = new SolidBrush(accent); g.FillPath(fill, fillShape);
    }

    // Every account is a flat row: name and details on one line, two limits below, an optional hairline under it.
    public static void Card(Graphics g, Size size, bool hovered)
    {
        if (hovered) { using var shape = Round(new RectangleF(0, 0, size.Width, size.Height - 2), 8); using var fill = new SolidBrush(CardHover); g.FillPath(fill, shape); }
        if (ShowDividers) { using var line = new Pen(Divider); g.DrawLine(line, Edge, size.Height - 1, size.Width - Edge, size.Height - 1); }
    }

    public static void Header(Graphics g, int width, Image logo, string name, string info, Color infoColor)
    {
        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        int iconSize = S(16), iconY = S(5);
        var dest = new Rectangle(Edge, iconY, iconSize, iconSize);
        if (ReferenceEquals(logo, CodexLogo))
        {
            using var attrs = new ImageAttributes();
            attrs.SetColorMatrix(new ColorMatrix(
            [
                [Text.R / 255f, 0, 0, 0, 0],
                [0, Text.G / 255f, 0, 0, 0],
                [0, 0, Text.B / 255f, 0, 0],
                [0, 0, 0, 1f, 0],
                [0, 0, 0, 0, 1f]
            ]));
            g.DrawImage(logo, dest, 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, attrs);
        }
        else g.DrawImage(logo, dest);
        g.PixelOffsetMode = PixelOffsetMode.Default;

        int nameX = Edge + iconSize + 6;
        using var font = new Font("Segoe UI", SF(7));
        int infoWidth = Math.Min(TextRenderer.MeasureText(info, font).Width, (width - nameX) * 3 / 5);
        Label(g, name, new Rectangle(nameX, S(4), Math.Max(20, width - infoWidth - nameX - Edge - 6), S(18)), SF(8.5f), Text, true);
        Label(g, info, new Rectangle(width - infoWidth - Edge, S(4), infoWidth, S(18)), SF(7), infoColor, right: true);
    }

    public static void Metric(Graphics g, int x, int width, string name, double? left, string reset)
    {
        int tagW = S(22), pctW = S(44), rowY = S(25);
        Label(g, name == "5-hour" ? "5h" : name == "Weekly" ? "7d" : name, new Rectangle(x, rowY, tagW, S(16)), SF(7.5f), Muted);
        var pctColor = BarMode == "PureAccent" ? Text : left < 15 ? Low : Text;
        Label(g, left is { } n ? $"{n:0}%" : "—", new Rectangle(x + tagW - 2, S(24), pctW, S(17)), SF(9.5f), pctColor, true);
        int resetX = x + tagW + pctW - 4;
        Label(g, width >= S(260) ? reset : reset.Split(" · ")[0].Replace("Resets in ", "↻ "), new Rectangle(resetX, rowY, Math.Max(10, width - (tagW + pctW - 4)), S(16)), SF(7.25f), Muted, right: true);
        Bar(g, new RectangleF(x, S(43), width, BarHeight), left, Level(left));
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
        g.Clear(Parent?.BackColor ?? Theme.Background);
        using var path = Theme.Round(new RectangleF(.5f, .5f, Width - 1, Height - 1), 6);
        if (hovered || pressed || Selected)
        {
            var fillCol = pressed ? Theme.ButtonPressed : hovered ? Theme.ButtonHover : Theme.Mix(Theme.Background, Theme.Mint, Theme.IsLight ? 0.14 : 0.18);
            using var fill = new SolidBrush(fillCol);
            g.FillPath(fill, path);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? ForeColor : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues) { using var pen = new Pen(Theme.Muted); g.DrawPath(pen, path); }
    }
}
