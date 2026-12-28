using System.Drawing.Drawing2D;

namespace CodexUsageWidget;

sealed class AppearanceForm : Form
{
    readonly Widget owner;
    readonly Settings settings;
    readonly List<SoftButton> presetButtons = new();
    readonly List<SwatchChip> swatches = new();
    readonly List<(SoftButton Btn, string Value)> barModeButtons = new();
    readonly List<(SoftButton Btn, int Value)> barHeightButtons = new();
    readonly List<(SoftButton Btn, int Value)> scaleButtons = new();
    readonly List<(SoftButton Btn, string Value)> cornerButtons = new();
    readonly TrackBar opacitySlider;
    readonly Label opacityValue;
    readonly CheckBox borderCheck, dividerCheck, maskCheck;
    readonly List<Label> sectionHeaders = new();
    readonly List<Label> fieldLabels = new();
    readonly SoftButton resetBtn, doneBtn;
    bool syncing;

    public AppearanceForm(Widget widget, Settings current)
    {
        owner = widget;
        settings = current;
        Text = "Appearance & Colors";
        Icon = widget.Icon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(376, 488);
        Font = new Font("Segoe UI", 8.5f);
        DoubleBuffered = true;

        var screen = Screen.FromControl(widget).WorkingArea;
        int x = widget.Left - Width - 10;
        if (x < screen.Left) x = Math.Min(screen.Right - Width, widget.Right + 10);
        int y = Math.Clamp(widget.Top, screen.Top, Math.Max(screen.Top, screen.Bottom - Height));
        Location = new Point(x, y);

        int top = 12;
        AddSection("COLOR PRESET", ref top);

        int px = 14, py = top;
        foreach (var preset in Theme.Presets)
        {
            var btn = new SoftButton { Text = preset.Name, Location = new Point(px, py), Size = new Size(84, 24), Tag = preset.Name };
            btn.Click += (_, _) =>
            {
                Theme.ApplyPresetToSettings(settings, preset.Name);
                ApplyAndRefresh();
            };
            Controls.Add(btn);
            presetButtons.Add(btn);
            px += 88;
            if (px + 84 > ClientSize.Width - 10) { px = 14; py += 28; }
        }
        top = (px == 14 ? py : py + 28) + 8;

        AddSection("CUSTOM COLORS  (CLICK TO PICK)", ref top);
        (string Label, Func<string> Get, Action<string> Set)[] colorDefs =
        [
            ("Background", () => settings.BackgroundColor, v => settings.BackgroundColor = v),
            ("Text",       () => settings.TextColor,       v => settings.TextColor = v),
            ("Muted",      () => settings.MutedColor,      v => settings.MutedColor = v),
            ("Accent",     () => settings.AccentColor,     v => settings.AccentColor = v),
            ("Good ≥40%",  () => settings.GoodColor,       v => settings.GoodColor = v),
            ("Warn <40%",  () => settings.WarnColor,       v => settings.WarnColor = v),
            ("Low <15%",   () => settings.LowColor,        v => settings.LowColor = v),
        ];
        int cx = 14, cy = top;
        foreach (var def in colorDefs)
        {
            var chip = new SwatchChip(def.Label, () => Theme.ParseHex(def.Get(), Color.Gray)) { Location = new Point(cx, cy), Size = new Size(84, 26) };
            chip.Click += (_, _) =>
            {
                using var dlg = new ColorDialog { Color = Theme.ParseHex(def.Get(), Color.Gray), FullOpen = true, AnyColor = true };
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                def.Set(Theme.ToHex(dlg.Color));
                settings.ThemePreset = "Custom";
                ApplyAndRefresh();
            };
            Controls.Add(chip);
            swatches.Add(chip);
            cx += 88;
            if (cx + 84 > ClientSize.Width - 10) { cx = 14; cy += 30; }
        }
        top = (cx == 14 ? cy : cy + 30) + 10;

        AddSection("WINDOW TRANSPARENCY", ref top);
        var opLabel = AddFieldLabel("Opacity", 14, top + 4, 62);
        opacityValue = new Label { Location = new Point(ClientSize.Width - 56, top + 4), Size = new Size(42, 18), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
        opacitySlider = new TrackBar { Location = new Point(76, top - 2), Size = new Size(ClientSize.Width - 136, 32), Minimum = 35, Maximum = 100, TickFrequency = 5, SmallChange = 5, LargeChange = 10, AutoSize = false };
        opacitySlider.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            settings.OpacityPercent = opacitySlider.Value;
            opacityValue.Text = $"{settings.OpacityPercent}%";
            owner.ApplyAppearance();
        };
        Controls.AddRange([opLabel, opacitySlider, opacityValue]);
        top += 34;

        AddSection("APPEARANCE & LAYOUT", ref top);

        AddFieldLabel("Bar colors", 14, top + 3, 72);
        AddOptionRow(barModeButtons, [("Thresholds", "TrafficLight", 84), ("Accent + Low", "Accent", 92), ("Pure Accent", "PureAccent", 88)],
            90, top, v => { settings.BarMode = v; ApplyAndRefresh(); });
        top += 30;

        AddFieldLabel("Bar height", 14, top + 3, 72);
        AddOptionRow(barHeightButtons, [("Thin 2px", 2, 64), ("3px", 3, 52), ("5px", 5, 52), ("Thick 7px", 7, 72)],
            90, top, v => { settings.BarHeight = v; ApplyAndRefresh(); });
        top += 30;

        AddFieldLabel("Size scale", 14, top + 3, 72);
        AddOptionRow(scaleButtons, [("90%", 90, 58), ("100%", 100, 62), ("110%", 110, 62), ("120%", 120, 62)],
            90, top, v => { settings.ScalePercent = v; ApplyAndRefresh(); });
        top += 30;

        AddFieldLabel("Corners", 14, top + 3, 72);
        AddOptionRow(cornerButtons, [("Sharp", "Sharp", 72), ("Small round", "SmallRound", 94), ("Rounded", "Rounded", 84)],
            90, top, v => { settings.CornerStyle = v; ApplyAndRefresh(); });
        top += 34;

        borderCheck = new CheckBox { Text = "Window border", Location = new Point(16, top), AutoSize = true };
        dividerCheck = new CheckBox { Text = "Row dividers", Location = new Point(136, top), AutoSize = true };
        maskCheck = new CheckBox { Text = "Mask emails", Location = new Point(248, top), AutoSize = true };
        borderCheck.CheckedChanged += (_, _) => { if (!syncing) { settings.ShowBorder = borderCheck.Checked; ApplyAndRefresh(); } };
        dividerCheck.CheckedChanged += (_, _) => { if (!syncing) { settings.ShowDividers = dividerCheck.Checked; ApplyAndRefresh(); } };
        maskCheck.CheckedChanged += (_, _) => { if (!syncing) { settings.MaskEmails = maskCheck.Checked; ApplyAndRefresh(); } };
        Controls.AddRange([borderCheck, dividerCheck, maskCheck]);
        top += 32;

        resetBtn = new SoftButton { Text = "Reset defaults", Location = new Point(14, top), Size = new Size(106, 28) };
        resetBtn.Click += (_, _) =>
        {
            Theme.ApplyPresetToSettings(settings, "Midnight");
            settings.OpacityPercent = 100;
            settings.BarMode = "TrafficLight";
            settings.BarHeight = 3;
            settings.ScalePercent = 100;
            settings.CornerStyle = "Sharp";
            settings.ShowBorder = true;
            settings.ShowDividers = true;
            settings.MaskEmails = false;
            ApplyAndRefresh();
        };
        doneBtn = new SoftButton { Text = "Done", Location = new Point(ClientSize.Width - 94, top), Size = new Size(80, 28), Selected = true };
        doneBtn.Click += (_, _) => Close();
        Controls.AddRange([resetBtn, doneBtn]);

        ClientSize = new Size(376, top + 40);
        FormClosing += (_, _) => owner.SaveSettings();
        SyncControls();
    }

    void AddSection(string title, ref int top)
    {
        var lbl = new Label { Text = title, Location = new Point(14, top), Size = new Size(ClientSize.Width - 28, 16), Font = new Font("Segoe UI", 7.25f, FontStyle.Bold) };
        Controls.Add(lbl);
        sectionHeaders.Add(lbl);
        top += 19;
    }

    Label AddFieldLabel(string text, int x, int y, int width)
    {
        var lbl = new Label { Text = text, Location = new Point(x, y), Size = new Size(width, 18), Font = new Font("Segoe UI", 8.25f) };
        Controls.Add(lbl);
        fieldLabels.Add(lbl);
        return lbl;
    }

    void AddOptionRow<T>(List<(SoftButton Btn, T Value)> target, (string Text, T Value, int Width)[] items, int startX, int y, Action<T> onPick)
    {
        int x = startX;
        foreach (var item in items)
        {
            var btn = new SoftButton { Text = item.Text, Location = new Point(x, y), Size = new Size(item.Width, 24) };
            var val = item.Value;
            btn.Click += (_, _) => onPick(val);
            Controls.Add(btn);
            target.Add((btn, val));
            x += item.Width + 5;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateDwm();
    }

    void UpdateDwm()
    {
        if (!IsHandleCreated) return;
        int dark = Theme.IsLight ? 0 : 1;
        Native.DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
    }

    void ApplyAndRefresh()
    {
        owner.ApplyAppearance();
        owner.SaveSettings();
        SyncControls();
    }

    public void SyncControls()
    {
        syncing = true;
        try
        {
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            UpdateDwm();

            foreach (var h in sectionHeaders) h.ForeColor = Theme.Muted;
            foreach (var f in fieldLabels) f.ForeColor = Theme.Text;

            foreach (var btn in presetButtons)
            {
                bool active = string.Equals(btn.Tag?.ToString(), settings.ThemePreset, StringComparison.OrdinalIgnoreCase);
                btn.Selected = active;
                btn.ForeColor = active ? Theme.Mint : Theme.Text;
                btn.Invalidate();
            }

            foreach (var chip in swatches) chip.Invalidate();

            opacitySlider.BackColor = Theme.Background;
            opacitySlider.Value = Math.Clamp(settings.OpacityPercent, 35, 100);
            opacityValue.Text = $"{opacitySlider.Value}%";
            opacityValue.ForeColor = Theme.Mint;

            foreach (var (btn, val) in barModeButtons)
            {
                bool active = string.Equals(val, Theme.BarMode, StringComparison.OrdinalIgnoreCase);
                btn.Selected = active; btn.ForeColor = active ? Theme.Mint : Theme.Text; btn.Invalidate();
            }
            foreach (var (btn, val) in barHeightButtons)
            {
                bool active = val == Theme.BarHeight;
                btn.Selected = active; btn.ForeColor = active ? Theme.Mint : Theme.Text; btn.Invalidate();
            }
            int curScale = Math.Clamp(settings.ScalePercent <= 0 ? 100 : settings.ScalePercent, 85, 130);
            foreach (var (btn, val) in scaleButtons)
            {
                bool active = val == curScale;
                btn.Selected = active; btn.ForeColor = active ? Theme.Mint : Theme.Text; btn.Invalidate();
            }
            foreach (var (btn, val) in cornerButtons)
            {
                bool active = string.Equals(val, Theme.CornerStyle, StringComparison.OrdinalIgnoreCase);
                btn.Selected = active; btn.ForeColor = active ? Theme.Mint : Theme.Text; btn.Invalidate();
            }

            borderCheck.Checked = settings.ShowBorder; borderCheck.ForeColor = Theme.Text;
            dividerCheck.Checked = settings.ShowDividers; dividerCheck.ForeColor = Theme.Text;
            maskCheck.Checked = settings.MaskEmails; maskCheck.ForeColor = Theme.Text;

            resetBtn.ForeColor = Theme.Muted; resetBtn.Invalidate();
            doneBtn.ForeColor = Theme.Mint; doneBtn.Invalidate();
            Invalidate(true);
        }
        finally { syncing = false; }
    }
}

sealed class SwatchChip : Control
{
    readonly Func<Color> colorGetter;
    bool hovered;

    public SwatchChip(string label, Func<Color> getter)
    {
        Text = label;
        colorGetter = getter;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Background);
        using var bgPath = Theme.Round(new RectangleF(.5f, .5f, Width - 1, Height - 1), 6);
        using var bgBrush = new SolidBrush(hovered ? Theme.ButtonHover : Theme.CardHover);
        g.FillPath(bgBrush, bgPath);
        using var borderPen = new Pen(hovered ? Theme.Mint : Theme.Divider);
        g.DrawPath(borderPen, bgPath);

        var swatchRect = new RectangleF(6, (Height - 14) / 2f, 14, 14);
        using var swPath = Theme.Round(swatchRect, 4);
        using var swBrush = new SolidBrush(colorGetter());
        g.FillPath(swBrush, swPath);
        using var swPen = new Pen(Theme.Border);
        g.DrawPath(swPen, swPath);

        using var font = new Font("Segoe UI", 7.5f);
        TextRenderer.DrawText(g, Text, font, new Rectangle(24, 0, Width - 26, Height), Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }
}
