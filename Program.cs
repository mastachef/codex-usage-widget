using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CodexUsageWidget;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if(args.Contains("--provider-test"))
        {
            Directory.CreateDirectory(Widget.DataRoot);
            var google=Sources.Google().GetAwaiter().GetResult();
            void Check(bool ok,string what){ if(!ok) throw new Exception(what); }
            var page=Sources.ClaudePage("Settings\nUsage\nYour usage\nPro\nHeads up. You\u2019ll run out before Wednesday\u2019s reset.\nCurrent session\n2x\nStarts with your first message\n2x usage until Jan 3\n0%\nThis week\n2x\n\nResets Wednesday 9:00 PM\n2x usage until Jan 3\nNow: day 4 of 7\n76%\nUsage we\u2019re covering for you\nClaude Duet credit\n\nResets Wed 9:00 PM\n$27.32 / $500 used\nLimit resets\n\n\nNo resets right now\n");
            Check(page!=null && page.Rows.Count==3,"page rows");
            Check(page!.Rows[0].Left==100 && page.Rows[0].Reset==null,"idle session must not borrow the weekly numbers");
            Check(page.Rows[1].Left==24 && page.Rows[1].Reset is {} w && w.DayOfWeek==DayOfWeek.Wednesday && w.Hour==21 && w>DateTimeOffset.Now && w<DateTimeOffset.Now.AddDays(7.1),"weekday reset");
            Check(page.Rows[2].Name.Contains("$472.68 left") && page.Caption.Contains("0 resets"),"credit and resets");
            var active=Sources.ClaudePage("Your usage\nPro\nCurrent session\nResets at 5:00 AM\nNow: 2 hr 8 min of 5 hr\n89%\nThis week\nResets Dec 23, 9:00 PM\nNow: day 1 of 7\n12%\nLimit resets\n");
            Check(active!.Rows[0].Left==11 && active.Rows[0].Reset?.Hour==5 && active.Rows[1].Left==88 && active.Rows[1].Reset is {Month:12,Day:23,Hour:21},"active session page");
            var example=Sources.Claude(JsonNode.Parse("""{"five_hour":{"utilization":34,"resets_at":"2030-01-01T00:00:00Z"},"seven_day":{"utilization":100,"resets_at":null},"seven_day_opus":{"utilization":10,"resets_at":"2030-01-02T00:00:00Z"},"extra_usage":{"monthly_limit":500,"used_credits":125,"utilization":25,"currency":"USD"}}""")!);
            Check(example.Rows.Count==4 && example.Rows[0].Left==66 && example.Rows[0].Reset!=null && example.Rows[1].Left==0 && example.Rows[2].Left==90 && example.Rows[3].Name.Contains("$3.75"),"usage data");
            Check(Sources.Claude(JsonNode.Parse("""{"five_hour":null,"seven_day":{"utilization":5,"resets_at":null},"extra_usage":{"is_enabled":false,"monthly_limit":20000,"used_credits":0,"utilization":0}}""")!).Rows.Count==2,"disabled extra usage hidden");
            Check(Sources.Claude(JsonNode.Parse("""{"five_hour":null,"seven_day":{"utilization":5,"resets_at":"2030-01-02T00:00:00Z"}}""")!).Rows[0] is {Name:"5-hour",Left:100},"idle session data");
            File.WriteAllText("providers.json",JsonSerializer.Serialize(Sources.ClaudeAccounts().Select(Sources.Desktop).Append(google).Append(page).Append(example)));
            return;
        }
        if (args.Contains("--self-test") || args.Contains("--ui-test")) { Tests.Run(args.Contains("--ui-test")).GetAwaiter().GetResult(); return; }
        using var mutex = new Mutex(true, "Local\\CodexUsageWidget", out var first);
        if (!first) { Native.PostMessage((IntPtr)0xffff, Native.ShowMessage, IntPtr.Zero, IntPtr.Zero); return; }
        Application.Run(new Widget());
    }
}
static class Native
{
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr handle, string theme, string? classes);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
    public static readonly int ShowMessage = RegisterWindowMessage("CodexUsageWidget.ShowExisting");
}
sealed class Settings
{
    public List<string> Profiles { get; set; } = new();
    public bool Pinned { get; set; } = true;
    public int X { get; set; } = -1;
    public int Y { get; set; } = -1;
    public int Width { get; set; } = 410;
    public int Height { get; set; } = 510;
    public int DesignVersion { get; set; }

    // Appearance, color & transparency customization
    public string ThemePreset { get; set; } = "Midnight";
    public string BackgroundColor { get; set; } = "#0A141E";
    public string TextColor { get; set; } = "#EFF0F5";
    public string MutedColor { get; set; } = "#8FADC2";
    public string AccentColor { get; set; } = "#1DD2E6";
    public string GoodColor { get; set; } = "#34C77B";
    public string WarnColor { get; set; } = "#F0C440";
    public string LowColor { get; set; } = "#F05454";
    public int OpacityPercent { get; set; } = 100;
    public string BarMode { get; set; } = "TrafficLight";
    public int BarHeight { get; set; } = 3;
    public int ScalePercent { get; set; } = 100;
    public string CornerStyle { get; set; } = "Sharp";
    public bool ShowBorder { get; set; } = true;
    public bool ShowDividers { get; set; } = true;
    public bool MaskEmails { get; set; }
}
sealed class Widget : Form
{
    public static readonly string DataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexUsageWidget");
    readonly string settingsFile = Path.Combine(DataRoot, "settings.json");
    readonly Settings settings;
    internal Settings CurrentSettings => settings;
    readonly FlowLayoutPanel list = new BufferedFlowPanel() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(6, 0, 6, 0) };
    readonly BufferedPanel footer = new() { Dock = DockStyle.Bottom, Height = 24 };
    readonly SoftButton pin, add, appearanceBtn, refresh, hide;
    readonly ToolStripMenuItem pinMenu;
    readonly ContextMenuStrip menu = new();
    readonly ToolTip tips = new() { AutoPopDelay = 8000, InitialDelay = 400, ReshowDelay = 150 };
    readonly NotifyIcon tray;
    readonly List<AccountCard> accounts = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 60000 };
    readonly bool isPreview;
    AppearanceForm? appearanceDialog;
    bool refreshing;
    public bool SigningIn { get; set; }
    public Widget(bool preview = false)
    {
        isPreview = preview;
        Directory.CreateDirectory(DataRoot);
        try { settings = preview ? new Settings() : JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsFile)) ?? new(); } catch { settings = new(); }
        if (settings.DesignVersion < 1) { settings.Width = 410; settings.Height = 510; settings.DesignVersion = 1; }
        if (settings.DesignVersion < 2) { settings.Width = 300; settings.DesignVersion = 2; }
        if (settings.OpacityPercent <= 0) settings.OpacityPercent = 100;
        if (settings.BarHeight <= 0) settings.BarHeight = 3;
        if (settings.ScalePercent <= 0) settings.ScalePercent = 100;
        Theme.Apply(settings);

        Text = "AI Usage"; BackColor = Theme.Background; ForeColor = Theme.Text;
        using (var icon = typeof(Widget).Assembly.GetManifestResourceStream("CodexUsageWidget.Assets.CodexUsage.ico"))
            if (icon != null) { using var loaded = new Icon(icon); Icon = (Icon)loaded.Clone(); }
        Font = new Font("Segoe UI", 9); MinimumSize = new Size(280, 60);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
        Opacity = Math.Clamp(settings.OpacityPercent, 35, 100) / 100.0;
        ClientSize = new Size(Math.Clamp(settings.Width, 280, 1600), Math.Clamp(settings.Height, 280, 1600));
        Padding = new Padding(5, 3, 5, 2);
        TopMost = settings.Pinned; DoubleBuffered = true; ResizeRedraw = true;
        StartPosition = FormStartPosition.Manual;
        var area = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(area.Right - Width - 24, area.Top + 70);
        if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(settings.X, settings.Y, Width, Height)))) Location = new Point(settings.X, settings.Y);

        pin = (SoftButton)Button("", 186, 2, 60, 20); pin.Name = "AlwaysOnTop";
        pinMenu = new ToolStripMenuItem("Always on top") { Checked = TopMost };
        void TogglePin() { TopMost = settings.Pinned = !TopMost; UpdatePin(); if (!preview) Save(); }
        UpdatePin(); pin.Click += (_, _) => TogglePin(); pinMenu.Click += (_, _) => TogglePin();

        add = (SoftButton)Button("+", 2, 2, 24, 20); add.Font = new Font("Segoe UI", 10); add.ForeColor = Theme.Muted; tips.SetToolTip(add, "Add Codex account");
        add.Click += async (_, _) => { if (SigningIn) { MessageBox.Show(this, "Finish or cancel the current sign-in first."); return; } var card = AddProfile(Guid.NewGuid().ToString("N")); Save(); list.ScrollControlIntoView(card); await card.SignIn(); };

        appearanceBtn = (SoftButton)Button("⚙", 26, 2, 24, 20); appearanceBtn.Font = new Font("Segoe UI", 9.25f); appearanceBtn.ForeColor = Theme.Muted; tips.SetToolTip(appearanceBtn, "Appearance, colors & transparency");
        appearanceBtn.Click += (_, _) => OpenAppearance();

        refresh = (SoftButton)Button("↻", 276, 2, 24, 20); refresh.Font = new Font("Segoe UI", 10); refresh.ForeColor = Theme.Muted; refresh.Click += async (_, _) => await RefreshAll(true); tips.SetToolTip(refresh, "Refresh all · automatic every minute (Claude every 5 minutes)");
        hide = (SoftButton)Button("✕", 300, 2, 24, 20); hide.ForeColor = Theme.Muted; hide.Click += (_, _) => Hide(); tips.SetToolTip(hide, "Hide to tray · right-click the tray icon to quit");
        footer.Controls.AddRange(new Control[] { add, appearanceBtn, refresh, pin, hide });
        footer.SizeChanged += (_, _) => LayoutFooter();

        menu.Items.Add("Show widget", null, (_, _) => Reveal());
        menu.Items.Add("Refresh all", null, async (_, _) => await RefreshAll(true));
        menu.Items.Add("Appearance…", null, (_, _) => OpenAppearance());
        menu.Items.Add(pinMenu);
        menu.Items.Add("Start with Windows", null, (_, _) => ToggleStartup());
        menu.Items.Add("Hide to tray", null, (_, _) => Hide());
        menu.Items.Add("Quit", null, (_, _) => Close());
        ContextMenuStrip = footer.ContextMenuStrip = list.ContextMenuStrip = menu;

        list.Padding = Padding.Empty; Draggable(this); Draggable(footer); Draggable(list);
        list.ControlAdded += (_, e) => { Draggable(e.Control!); e.Control!.ContextMenuStrip = menu; };
        list.Layout += (_, _) => FitCards(); Controls.Add(list); Controls.Add(footer);
        list.HandleCreated += (_, _) => Native.SetWindowTheme(list.Handle, Theme.IsLight ? "Explorer" : "DarkMode_Explorer", null);
        list.SizeChanged += (_, _) => FitCards();

        tray = new NotifyIcon { Icon = Icon, Text = "AI Usage", Visible = !preview, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => Reveal();
        foreach (var id in settings.Profiles.ToArray().Where(id => Guid.TryParseExact(id, "N", out _)).Distinct()) AddProfile(id);
        if (accounts.Count == 0) AddProfile(Guid.NewGuid().ToString("N"));
        if (!preview)
        {
            list.Controls.AddRange(new Control[] { new ProviderCard(false) });
            FitCards();
            Save();
        }
        if (!preview) Shown += async (_, _) => await RefreshAll();
        timer.Tick += async (_, _) => await RefreshAll(); if (!preview) timer.Start();
        FormClosing += (_, _) => { timer.Stop(); appearanceDialog?.Close(); settings.X = Left; settings.Y = Top; settings.Width = ClientSize.Width; settings.Height = ClientSize.Height; if (!preview) Save(); tray.Dispose(); foreach (var card in accounts) card.Shutdown(); };
    }
    void UpdatePin()
    {
        pin.Text = TopMost ? "● On top" : "○ On top";
        pin.Selected = TopMost;
        pin.ForeColor = TopMost ? Theme.Mint : Theme.Muted;
        pinMenu.Checked = TopMost;
        tips.SetToolTip(pin, "Always on top: " + (TopMost ? "On" : "Off"));
        pin.Invalidate();
    }
    void LayoutFooter()
    {
        int h = Theme.S(24), btnH = Theme.S(20), btnW = Theme.S(24), pinW = Theme.S(64), y = (h - btnH) / 2;
        footer.Height = h;
        add.SetBounds(2, y, btnW, btnH);
        appearanceBtn.SetBounds(2 + btnW, y, btnW, btnH);
        hide.SetBounds(footer.Width - btnW - 2, y, btnW, btnH);
        refresh.SetBounds(hide.Left - btnW, y, btnW, btnH);
        pin.SetBounds(refresh.Left - pinW, y, pinW, btnH);
    }
    public void OpenAppearance()
    {
        Reveal();
        if (appearanceDialog != null && !appearanceDialog.IsDisposed) { appearanceDialog.Activate(); return; }
        appearanceDialog = new AppearanceForm(this, settings);
        appearanceDialog.FormClosed += (_, _) => appearanceDialog = null;
        appearanceDialog.Show(this);
    }
    public void ApplyAppearance()
    {
        Theme.Apply(settings);
        Opacity = Math.Clamp(settings.OpacityPercent, 35, 100) / 100.0;
        BackColor = footer.BackColor = list.BackColor = Theme.Background;
        ForeColor = Theme.Text;
        ApplyDwmAttributes();
        if (list.IsHandleCreated) Native.SetWindowTheme(list.Handle, Theme.IsLight ? "Explorer" : "DarkMode_Explorer", null);
        add.ForeColor = appearanceBtn.ForeColor = refresh.ForeColor = hide.ForeColor = Theme.Muted;
        UpdatePin();
        LayoutFooter();
        foreach (var card in list.Controls.OfType<AccountCard>()) card.ApplyTheme();
        foreach (var card in list.Controls.OfType<ProviderCard>()) card.ApplyTheme();
        FitCards();
        Invalidate(true);
        Update();
    }
    public void SaveSettings() { if (!isPreview) Save(); }
    public static Button Button(string text, int x, int y, int width, int height = 27) => new SoftButton { Text = text, Location = new Point(x, y), Size = new Size(width, height), TabStop = true };
    AccountCard AddProfile(string id)
    {
        if (!settings.Profiles.Contains(id)) settings.Profiles.Add(id);
        var card = new AccountCard(this, id); accounts.Add(card); list.Controls.Add(card); FitCards(); return card;
    }
    bool fitting;
    // Cards fill the width; the window is exactly as tall as its cards.
    void FitCards()
    {
        if (fitting) return;
        fitting = true;
        try
        {
            var area = Screen.FromControl(this).WorkingArea;
            int height = list.Controls.Cast<Control>().Sum(c => c.Height) + footer.Height + Padding.Vertical;
            Height = Math.Min(height, area.Height);
            if (Visible && Bottom > area.Bottom && Top > area.Top) Top = Math.Max(area.Top, area.Bottom - Height);
            foreach (var card in list.Controls.OfType<Panel>()) card.Width = list.ClientSize.Width;
        }
        finally { fitting = false; }
    }
    // No title bar: drag any empty spot to move. A click without movement still reaches the card.
    void Draggable(Control c)
    {
        Point start = default;
        c.MouseDown += (_, e) => start = e.Location;
        c.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || Math.Abs(e.X - start.X) + Math.Abs(e.Y - start.Y) < 5) return;
            Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        };
    }
    public async Task Remove(AccountCard card)
    {
        if (MessageBox.Show(this, "Sign out and remove this account from the widget?", "Remove account", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        try { await card.Logout(); } catch { MessageBox.Show(this, "Could not sign out. Refresh the account and retry."); return; }
        card.Shutdown(); accounts.Remove(card); settings.Profiles.Remove(card.ProfileId); list.Controls.Remove(card); card.Dispose(); Save();
    }
    void Save() { try { File.WriteAllText(settingsFile + ".tmp", JsonSerializer.Serialize(settings)); File.Move(settingsFile + ".tmp", settingsFile, true); } catch { } }
    async Task RefreshAll(bool manual=false)
    {
        if (refreshing) return;
        refreshing = true;
        try
        {
            SyncClaude();
            var providers = list.Controls.OfType<ProviderCard>().Select(c=>c.RefreshData(manual)).ToArray();
            foreach (var card in accounts.ToArray()) if (!card.IsDisposed) await card.RefreshUsage();
            await Task.WhenAll(providers);
        }
        finally { refreshing = false; }
    }
    // One card per Claude account that Claude Desktop has used or the widget is signed in to.
    void SyncClaude()
    {
        foreach (var org in Sources.ClaudeAccounts())
        {
            if (list.Controls.OfType<ProviderCard>().Any(c => c.Org == org)) continue;
            list.Controls.Add(new ProviderCard(true, org));
            list.Controls.SetChildIndex(list.Controls[^1], list.Controls.IndexOf(list.Controls.OfType<ProviderCard>().First(c => c.Org == null)));
        }
    }
    void Reveal() { Show(); WindowState = FormWindowState.Normal; Activate(); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.ShowMessage) Reveal();
        base.WndProc(ref m);
        if (m.Msg != 0x84) return;
        int x = (short)(m.LParam.ToInt64() & 0xffff) - Left;   // left and right edges resize
        if (x < 5) m.Result = (IntPtr)10; else if (x >= Width - 5) m.Result = (IntPtr)11;
    }
    void ApplyDwmAttributes()
    {
        if (!IsHandleCreated) return;
        int dark = Theme.IsLight ? 0 : 1;
        Native.DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        int corner = Theme.CornerStyle switch { "Rounded" => 2, "SmallRound" => 3, _ => 1 };
        Native.DwmSetWindowAttribute(Handle, 33, ref corner, sizeof(int));
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDwmAttributes();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!Theme.ShowBorder) return;
        using var edge = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
    }
    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        FitCards(); Invalidate(true); Update();
    }
    void ToggleStartup()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (key.GetValue("CodexUsageWidget") != null) { key.DeleteValue("CodexUsageWidget"); MessageBox.Show(this, "Start with Windows disabled."); }
        else { key.SetValue("CodexUsageWidget", "\"" + Application.ExecutablePath + "\""); MessageBox.Show(this, "Start with Windows enabled."); }
    }
}

sealed class AccountCard : Panel
{
    public static Color Teal => Theme.Mint;
    readonly Widget owner;
    public string ProfileId { get; }
    Rpc? rpc;
    bool busy, loggingIn, stopped, expanded, hovered;
    string? loginId, signInUrl;
    string email = "Connect an account", plan = "", status = "Sign in with your ChatGPT account";
    JsonNode? data;
    DateTime? updated;
    readonly Button login, copyLink, remove;
    readonly System.Windows.Forms.Timer clock = new() { Interval = 15000 };
    public AccountCard(Widget parent, string id)
    {
        owner = parent; ProfileId = id; Size = new Size(300, Theme.S(110)); Margin = Padding.Empty; DoubleBuffered = true; ResizeRedraw = true; BackColor = Theme.Background;
        login = Widget.Button("Sign in", 14, 106, 90); login.Click += async (_, _) => await SignIn();
        copyLink = Widget.Button("Copy sign-in link", 110, 106, 166);
        copyLink.Click += async (_, _) =>
        {
            if (busy || stopped) return;
            if (!loggingIn) await SignIn(openBrowser: false);
            if (signInUrl == null) return;
            try { Clipboard.SetText(signInUrl); status = "Link copied · paste into your preferred browser"; }
            catch (ExternalException) { status = "Clipboard busy · click Copy sign-in link again"; }
            Invalidate();
        };
        remove = Widget.Button("Remove", 282, 106, 64); remove.ForeColor = Theme.Muted; remove.Click += async (_, _) => await owner.Remove(this);
        Controls.AddRange(new Control[] { login, copyLink, remove }); clock.Tick += (_, _) => Invalidate(); clock.Start();
        SizeChanged += (_, _) => { remove.Left = Width - 78; copyLink.Width = Math.Max(80, Width - 194); Invalidate(); };
        MouseEnter += (_, _) => { hovered = true; Invalidate(); };
        MouseLeave += (_, _) => { hovered = false; Invalidate(); };
        Cursor = Cursors.Hand;
        MouseClick += (_, e) => { if (e.Button == MouseButtons.Left && data != null) { expanded = !expanded; LayoutCard(); Invalidate(); } };
    }
    public void ApplyTheme()
    {
        BackColor = Theme.Background;
        login.ForeColor = copyLink.ForeColor = Theme.Text;
        remove.ForeColor = Theme.Muted;
        LayoutCard();
        Invalidate(true);
    }
    async Task<Rpc> Connect()
    {
        if (rpc != null) return rpc;
        var connected = await Rpc.Start(Path.Combine(Widget.DataRoot, "profiles", ProfileId));
        if (stopped) { connected.Dispose(); throw new ObjectDisposedException(nameof(AccountCard)); }
        rpc = connected;
        rpc.Notification += (method, p) =>
        {
            if (method == "account/login/completed" && !stopped && IsHandleCreated)
                BeginInvoke(new Action(async () => { loggingIn = false; loginId = null; signInUrl = null; owner.SigningIn = false; login.Text = "Sign in"; if (p?["success"]?.GetValue<bool>() == true) await RefreshUsage(); else { status = "Sign-in cancelled or failed. Try again."; Invalidate(); } }));
        };
        return rpc;
    }
    public async Task SignIn(bool openBrowser = true)
    {
        if (busy || stopped) return;
        if (loggingIn)
        {
            try { await (await Connect()).Call("account/login/cancel", new { loginId }); } catch { rpc?.Dispose(); rpc = null; }
            loggingIn = false; owner.SigningIn = false; loginId = null; signInUrl = null; login.Text = "Sign in"; status = "Sign-in cancelled"; Invalidate(); return;
        }
        if (owner.SigningIn) { MessageBox.Show(owner, "Finish or cancel the current sign-in first."); return; }
        owner.SigningIn = true; busy = true; signInUrl = null; status = "Preparing secure sign-in…"; Invalidate();
        try
        {
            var result = await (await Connect()).Call("account/login/start", new { type = "chatgpt" });
            loginId = result["loginId"]?.ToString();
            var url = new Uri(result["authUrl"]!.ToString());
            if (url.Scheme != "https" || !(url.Host == "auth.openai.com" || url.Host == "chatgpt.com" || url.Host.EndsWith(".openai.com"))) throw new Exception("Unexpected sign-in URL.");
            signInUrl = url.AbsoluteUri;
            loggingIn = true; login.Text = "Cancel"; status = "Choose the intended account in your browser";
            if (openBrowser)
            {
                try { Process.Start(new ProcessStartInfo(signInUrl) { UseShellExecute = true }); }
                catch { status = "Browser unavailable · use Copy sign-in link"; }
            }
        }
        catch { status = "Sign-in failed. Refresh and try again."; owner.SigningIn = false; loggingIn = false; signInUrl = null; rpc?.Dispose(); rpc = null; }
        finally { busy = false; Invalidate(); }
    }
    public async Task RefreshUsage()
    {
        if (busy || loggingIn || stopped) return; busy = true;
        try
        {
            var server = await Connect();
            var account = (await server.Call("account/read", new { refreshToken = false }))["account"];
            if (account == null) { email = "Connect an account"; plan = ""; data = null; updated = null; status = "Sign in with your ChatGPT account"; login.Text = "Sign in"; return; }
            email = account["email"]?.ToString() ?? "ChatGPT account"; plan = account["planType"]?.ToString() ?? ""; login.Text = "Reconnect";
            data = await server.Call("account/rateLimits/read"); updated = DateTime.Now; status = "";
        }
        catch { status = "Unavailable · Refresh or reconnect"; rpc?.Dispose(); rpc = null; }
        finally { busy = false; if (!stopped) { LayoutCard(); Invalidate(); } }
    }
    public async Task Logout() { if (loggingIn && loginId != null) await (await Connect()).Call("account/login/cancel", new { loginId }); await (await Connect()).Call("account/logout"); }
    public void Shutdown() { stopped = true; clock.Dispose(); rpc?.Dispose(); if (loggingIn) owner.SigningIn = false; }
    void LayoutCard()
    {
        int rows = data == null ? 0 : Usage.Buckets(data).Count();
        Height = data == null ? Theme.S(110) : expanded ? Theme.S(90) + rows * (Theme.S(148) + Math.Max(0, Theme.BarHeight - 3) * 2) + (data["rateLimitResetCredits"] != null ? Theme.S(22) : 0) : Theme.CardHeight;
        login.Visible = copyLink.Visible = remove.Visible = data == null || expanded;
        login.Top = copyLink.Top = remove.Top = Height - 41;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.Card(g, Size, hovered);
        var info = plan.Length > 0 ? char.ToUpperInvariant(plan[0]) + plan[1..] : "";
        if (data != null && status.Length > 0) info += " · " + status;
        else if (updated is { } time) info += $" · {time:h:mm tt}";
        if (data != null && !expanded && data["rateLimitResetCredits"]?["availableCount"] is { } resets) info += $" · {resets} reset{(resets.ToString() == "1" ? "" : "s")}";
        Theme.Header(g, Width, Theme.CodexLogo, Theme.DisplayName(email), info, status.StartsWith("Unavailable") ? Theme.Low : Theme.Muted);
        if (data != null && !expanded)
        {
            var bucket = data["rateLimitsByLimitId"]?["codex"] ?? Usage.Buckets(data).FirstOrDefault().Item2;
            int column = (Width - 2 * Theme.Edge - Theme.Gap) / 2;
            Theme.Metric(g, Theme.Edge, column, WindowName(bucket?["primary"], "5-hour"), Usage.Remaining(bucket?["primary"]), Usage.Reset(bucket?["primary"]));
            Theme.Metric(g, Theme.Edge + Theme.Gap + column, column, WindowName(bucket?["secondary"], "Weekly"), Usage.Remaining(bucket?["secondary"]), Usage.Reset(bucket?["secondary"]));
            return;
        }
        var updateText = status.Length > 0 ? status : updated is { } t ? $"Updated {t:h:mm:ss tt} · local reset times" : "No usage data yet";
        Theme.Label(g, updateText, new Rectangle(14, Theme.S(25), Width - 28, Theme.S(18)), Theme.SF(7.5f), status.StartsWith("Unavailable") ? Theme.Low : Theme.Muted);
        int detailY = Theme.S(50);
        if (data != null)
        {
            foreach (var (name, bucket) in Usage.Buckets(data))
            {
                Theme.Label(g, name.ToUpperInvariant(), new Rectangle(14, detailY, Width - 28, Theme.S(16)), Theme.SF(7.5f), Theme.Muted, true); detailY += Theme.S(18);
                Window(g, bucket["primary"], "5-hour", detailY); detailY += Theme.S(54) + Math.Max(0, Theme.BarHeight - 3);
                Window(g, bucket["secondary"], "Weekly", detailY); detailY += Theme.S(54) + Math.Max(0, Theme.BarHeight - 3);
                var credits = bucket["credits"];
                if (credits != null) Theme.Label(g, credits["unlimited"]?.GetValue<bool>() == true ? "Credits  ·  Unlimited" : "Credits  ·  " + (credits["balance"]?.ToString() ?? "Unavailable"), new Rectangle(14, detailY, Width - 28, Theme.S(18)), Theme.SF(8), Theme.Muted);
                detailY += Theme.S(22);
            }
            if (data["rateLimitResetCredits"] is { } reset) Theme.Label(g, $"Reset credits  ·  {reset["availableCount"]}", new Rectangle(14, detailY, Width - 28, Theme.S(18)), Theme.SF(8), Theme.Muted);
        }
        else Theme.Label(g, loggingIn ? "Finish signing in to see your limits." : "Your limits, together in one place.", new Rectangle(14, Theme.S(44), Width - 28, Theme.S(18)), Theme.SF(8), Theme.Muted);
    }
    static string WindowName(JsonNode? w, string fallback)
    {
        var mins = w?["windowDurationMins"]?.GetValue<int?>();
        return mins == 10080 ? "Weekly" : mins == 300 ? "5-hour" : mins is > 0 ? mins % 60 == 0 ? $"{mins / 60}h window" : $"{mins}m window" : fallback;
    }
    void Window(Graphics g, JsonNode? w, string name, int y)
    {
        var value = Usage.Remaining(w); var color = Theme.Level(value);
        Theme.Label(g, WindowName(w, name), new Rectangle(14, y, Theme.S(130), Theme.S(20)), Theme.SF(8.5f), Theme.Text);
        Theme.Label(g, value is { } n ? $"{n:0.#}% left" : "Unavailable", new Rectangle(Width - Theme.S(134), y, Theme.S(120), Theme.S(20)), Theme.SF(9), color, true, true);
        Theme.Bar(g, new RectangleF(14, y + Theme.S(24), Width - 28, Theme.BarHeight), value, color);
        Theme.Label(g, Usage.Reset(w), new Rectangle(14, y + Theme.S(29) + Theme.BarHeight, Width - 28, Theme.S(16)), Theme.SF(7.5f), Theme.Muted);
    }

}

static class Tests
{
    public static async Task Run(bool uiOnly = false)
    {
        var results = new List<string>();
        void Check(bool pass, string label) { if (!pass) throw new Exception(label); results.Add("PASS " + label); }
        using (var widget = new Widget(true))
        {
            var panel = widget.Controls.OfType<FlowLayoutPanel>().Single();
            panel.Controls.Clear();
            var previews = new List<AccountCard>();
            for (var i = 0; i < 3; i++)
            {
                var card = new AccountCard(widget, "preview-" + i);
                void Set(string name, object value) => typeof(AccountCard).GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(card, value);
                Set("email", $"account{i + 1}@example.com"); Set("plan", "plus"); Set("status", ""); Set("updated", DateTime.Now);
                Set("data", JsonSerializer.SerializeToNode(new { rateLimits = new { limitId = "codex", primary = new { usedPercent = 24 + i * 29, windowDurationMins = 300, resetsAt = DateTimeOffset.Now.AddHours(3).ToUnixTimeSeconds() }, secondary = new { usedPercent = 15 + i * 23, windowDurationMins = 10080, resetsAt = DateTimeOffset.Now.AddDays(4).ToUnixTimeSeconds() }, credits = new { balance = "0", unlimited = false } }, rateLimitResetCredits = new { availableCount = 1 } })!);
                typeof(AccountCard).GetMethod("LayoutCard", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(card, null);
                previews.Add(card); panel.Controls.Add(card);
            }
            var claude = new ProviderCard(true, "preview"); var google = new ProviderCard(false); panel.Controls.AddRange(new Control[] { claude, google });
            claude.Set(new("Pro · 1:24 PM · 0 resets", [new("5-hour", 36, DateTimeOffset.Now.AddHours(3.5)), new("Weekly", 72, DateTimeOffset.Now.AddDays(5.3)), new("Claude Duet credit $472.68 left")]));
            google.Set(new("Google AI Pro · 1:24 PM", [new("5-hour", 95.5, DateTimeOffset.Now.AddHours(1.7)), new("Weekly", 84.5, DateTimeOffset.Now.AddDays(6.2)), new("500 credits  ·  100 flow")]));
            widget.Location = new Point(-10000, -10000); widget.Show(); Application.DoEvents(); typeof(Widget).GetMethod("FitCards", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(widget, null); panel.PerformLayout();
            using var bitmap = new Bitmap(widget.Width, widget.Height); widget.DrawToBitmap(bitmap, new Rectangle(Point.Empty, widget.Size)); bitmap.Save(Path.Combine(AppContext.BaseDirectory, "preview-compact.png"));

            // Generate 2x2 theme showcase image before modifying card expansion
            string[] showcasePresets = ["Midnight", "Catppuccin", "OLED Black", "Daylight"];
            var shots = new List<Bitmap>();
            foreach (var presetName in showcasePresets)
            {
                Theme.ApplyPresetToSettings(widget.CurrentSettings, presetName);
                widget.ApplyAppearance();
                Application.DoEvents();
                var shot = new Bitmap(widget.Width, widget.Height);
                widget.DrawToBitmap(shot, new Rectangle(Point.Empty, widget.Size));
                shots.Add(shot);
            }
            int gap = 12, cellW = shots[0].Width, cellH = shots[0].Height;
            using (var grid = new Bitmap(cellW * 2 + gap * 3, cellH * 2 + gap * 3))
            {
                using var gg = Graphics.FromImage(grid);
                gg.Clear(Color.FromArgb(13, 17, 23));
                for (int idx = 0; idx < shots.Count; idx++)
                    gg.DrawImage(shots[idx], gap + (idx % 2) * (cellW + gap), gap + (idx / 2) * (cellH + gap));
                grid.Save(Path.Combine(AppContext.BaseDirectory, "preview-themes.png"));
            }
            foreach (var s in shots) s.Dispose();
            Check(Theme.IsLight, "Daylight theme switches Theme.IsLight on");
            Theme.ApplyPresetToSettings(widget.CurrentSettings, "Midnight");
            widget.ApplyAppearance();
            Check(!Theme.IsLight, "Midnight theme switches Theme.IsLight off");

            typeof(AccountCard).GetField("expanded", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(previews[0], true);
            typeof(AccountCard).GetMethod("LayoutCard", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(previews[0], null);
            panel.PerformLayout(); using (var expandedBitmap = new Bitmap(widget.Width, widget.Height)) { widget.DrawToBitmap(expandedBitmap, new Rectangle(Point.Empty, widget.Size)); expandedBitmap.Save(Path.Combine(AppContext.BaseDirectory, "preview-expanded.png")); }
            Check(previews[0].Height > previews[1].Height, "Click expansion reveals additional detail space");
            widget.ClientSize = new Size(680, 820); Application.DoEvents();
            Check(previews.All(card => card.Width > 550), "Account cards expand with the window");
            var corner = new Point(widget.Right - 2, widget.Top + widget.Height / 2);
            var hit = Native.SendMessage(widget.Handle, 0x84, IntPtr.Zero, (IntPtr)((corner.Y << 16) | (corner.X & 0xffff)));
            Check(hit == (IntPtr)11, "Right edge resizes the window");
            Check(widget.FormBorderStyle == FormBorderStyle.None && widget.Height == panel.Controls.Cast<Control>().Sum(c => c.Height) + Theme.S(24) + widget.Padding.Vertical, "No title bar and height fits the cards");
            for (int step = 0; step < 24; step++)
            {
                widget.ClientSize = new Size(360 + step * 13, 300 + step * 17);
                Application.DoEvents();
                Check(widget.Visible && widget.Region == null && panel.Visible, $"Resize step {step + 1} keeps content visible");
            }
            widget.ClientSize = new Size(680, 820); Application.DoEvents();
            var pin = widget.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<Button>()).Single(button => button.Name == "AlwaysOnTop");
            pin.PerformClick(); Check(!widget.TopMost && !((SoftButton)pin).Selected, "Always-on-top control turns off");
            pin.PerformClick(); Check(widget.TopMost && ((SoftButton)pin).Selected, "Always-on-top control turns on");
            using (var resized = new Bitmap(widget.Width, widget.Height)) { widget.DrawToBitmap(resized, new Rectangle(Point.Empty, widget.Size)); resized.Save(Path.Combine(AppContext.BaseDirectory, "preview-resized.png")); }

            // Verify appearance customization controls (custom colors, opacity, bar modes, scaling, masking)
            widget.CurrentSettings.ThemePreset = "Custom";
            widget.CurrentSettings.BackgroundColor = "#12131A";
            widget.CurrentSettings.AccentColor = "#FF66AA";
            widget.CurrentSettings.OpacityPercent = 80;
            widget.CurrentSettings.BarMode = "PureAccent";
            widget.CurrentSettings.BarHeight = 5;
            widget.CurrentSettings.ScalePercent = 110;
            widget.CurrentSettings.MaskEmails = true;
            widget.ApplyAppearance();
            Check(Math.Abs(widget.Opacity - 0.80) < 0.01, "Opacity customization applies to window");
            Check(Theme.Level(25) == Theme.Mint && Theme.Mint == Color.FromArgb(0xFF, 0x66, 0xAA), "Custom accent and PureAccent bar mode apply");
            Check(Theme.BarHeight == 5 && Math.Abs(Theme.Scale - 1.1f) < 0.01f, "Bar thickness and size scale apply");
            Check(Theme.DisplayName("account1@example.com") == "ac•••@example.com", "Email masking obscures local part");
            using (var dlg = new AppearanceForm(widget, widget.CurrentSettings))
            {
                dlg.SyncControls();
                Check(dlg.Controls.Count > 15, "Appearance dialog initializes controls");
            }
            Theme.ApplyPresetToSettings(widget.CurrentSettings, "Midnight");
            widget.CurrentSettings.OpacityPercent = 100;
            widget.CurrentSettings.BarMode = "TrafficLight";
            widget.CurrentSettings.BarHeight = 3;
            widget.CurrentSettings.ScalePercent = 100;
            widget.CurrentSettings.MaskEmails = false;
            widget.ApplyAppearance();

            foreach (var card in previews) card.Shutdown();
            widget.Close();
        }
        SynchronizationContext.SetSynchronizationContext(null);
        if (uiOnly) { File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "ui-test-results.txt"), results); return; }
        Check(Usage.Remaining(null) == null, "Unknown usage is not zero");
        Check(Usage.Remaining(JsonNode.Parse("{\"usedPercent\":27}")) == 73, "Used percentage converts to remaining");
        Check(Usage.Remaining(JsonNode.Parse("{\"usedPercent\":120}")) == 0, "Remaining clamps to zero");
        Check(Usage.Reset(JsonNode.Parse("{\"resetsAt\":1}")).StartsWith("Reset due"), "Elapsed reset never claims restored quota");
        Check(Usage.Buckets(JsonNode.Parse("{\"rateLimits\":{},\"rateLimitsByLimitId\":{\"a\":{},\"b\":{}}}")!).Count() == 2, "All usage buckets retained");
        var homes = new[] { Path.Combine(Widget.DataRoot, "test-" + Guid.NewGuid().ToString("N")), Path.Combine(Widget.DataRoot, "test-" + Guid.NewGuid().ToString("N")) };
        foreach (var home in homes)
        {
            using var rpc = await Rpc.Start(home);
            Check((await rpc.Call("account/read", new { refreshToken = false }))["account"] == null, "Isolated profile starts logged out");
            Check(!File.Exists(Path.Combine(home, "auth.json")), "No plaintext credentials created");
            var login = await rpc.Call("account/login/start", new { type = "chatgpt" });
            Check(login["authUrl"]?.ToString().StartsWith("https://") == true, "Real browser OAuth flow starts");
            await rpc.Call("account/login/cancel", new { loginId = login["loginId"]!.ToString() });
            Check((await rpc.Call("account/read", new { refreshToken = false }))["account"] == null, "Cancelled sign-in leaves isolated profile logged out");
        }
        File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "test-results.txt"), results);
    }
}
