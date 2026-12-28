using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;

namespace CodexUsageWidget;

record Meter(string Name, double? Left = null, DateTimeOffset? Reset = null, string? Note = null);
record Snapshot(string Caption, List<Meter> Rows);

static class Sources
{
    static readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
    static double? Number(JsonNode? n) => double.TryParse(n?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
    static DateTimeOffset? Time(JsonNode? n) => DateTimeOffset.TryParse(n?.ToString(), out var t) ? t : null;

    static bool googleWarm;
    public static async Task<Snapshot> Google()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini","antigravity","daemon");
        if (Directory.Exists(dir))
        foreach (var file in new DirectoryInfo(dir).GetFiles("hub_*.json").OrderByDescending(f=>f.LastWriteTimeUtc))
        {
            try
            {
                var hub = JsonNode.Parse(await File.ReadAllTextAsync(file.FullName))!;
                using var process = Process.GetProcessById(hub["pid"]!.GetValue<int>());
                if (process.ProcessName != "language_server" || !string.Equals(process.MainModule?.FileName, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Antigravity","resources","bin","language_server.exe"), StringComparison.OrdinalIgnoreCase)) continue;
                var port = hub["httpPort"]!.GetValue<int>();
                async Task<JsonNode> Call(string method)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/exa.language_server_pb.LanguageServerService/{method}");
                    request.Headers.Add("x-codeium-csrf-token",hub["csrfToken"]!.ToString());
                    request.Content = new StringContent("{}",System.Text.Encoding.UTF8,"application/json");
                    using var result = await client.SendAsync(request);
                    result.EnsureSuccessStatusCode();
                    return JsonNode.Parse(await result.Content.ReadAsStringAsync())!;
                }
                var user = (await Call("GetUserStatus"))["userStatus"]!;
                if(!googleWarm)
                {
                    // The first reply can be an hours-old cached copy; asking makes Antigravity refresh it.
                    await Call("RetrieveUserQuotaSummary");
                    await Task.Delay(2000);
                }
                var quota = (await Call("RetrieveUserQuotaSummary"))["response"]!;
                googleWarm = true;
                return GoogleData(user, quota);
            }
            catch (Exception) { continue; }
        }
        googleWarm = false;
        return new("Offline", [new("Open Antigravity and sign in, then refresh")]);
    }

    public static Snapshot GoogleData(JsonNode u, JsonNode quota)
    {
        var rows = new List<Meter>();
        // Every Gemini model shares one 5-hour and one weekly limit.
        var buckets = quota["groups"]?.AsArray().SelectMany(g => g!["buckets"]!.AsArray()).ToList() ?? new();
        foreach (var (id, name) in new[] { ("gemini-5h", "5-hour"), ("gemini-weekly", "Weekly") })
            if (buckets.FirstOrDefault(b => b?["bucketId"]?.ToString() == id) is { } b)
                rows.Add(new(name, Number(b["remainingFraction"]) * 100, Time(b["resetTime"])));
        if (rows.Count == 0) rows.Add(new("No quota reported"));
        var p = u["planStatus"];
        rows.Add(new($"{p?["availablePromptCredits"] ?? "—"} credits  ·  {p?["availableFlowCredits"] ?? "—"} flow"));
        return new($"{u["userTier"]?["name"]?.ToString() ?? "Google"} · {DateTime.Now:h:mm tt}", rows);
    }

    // claude.ai's usage reply: { five_hour, seven_day, seven_day_sonnet, seven_day_opus,
    // model_scoped[], extra_usage }, each window { utilization, resets_at }.
    public static Snapshot Claude(JsonNode data)
    {
        var limits = (data["rate_limits"] ?? data).AsObject();
        var rows = new List<Meter>();
        void Window(string label, JsonNode? w)
        {
            if (w is not JsonObject || Number(w["utilization"]) is not double used) return;
            rows.Add(new(label, Math.Clamp(100 - used, 0, 100), Time(w["resets_at"])));
        }
        if (limits["seven_day"] is not JsonObject) throw new InvalidDataException();
        if (limits["five_hour"] is JsonObject) Window("5-hour", limits["five_hour"]);
        else rows.Add(new("5-hour", 100));   // no session running
        Window("Weekly", limits["seven_day"]);
        Window("Weekly · Sonnet", limits["seven_day_sonnet"]);
        Window("Weekly · Opus", limits["seven_day_opus"]);
        foreach (var m in limits["model_scoped"]?.AsArray() ?? new())
        {
            var label = m?["display_name"]?.ToString().Trim();
            Window(string.IsNullOrEmpty(label) ? "Weekly" : $"Weekly · {label}", m);
        }
        if (limits["extra_usage"] is JsonObject extra && extra["is_enabled"]?.GetValue<bool>() != false)
        {
            var left = (Number(extra["monthly_limit"]) - Number(extra["used_credits"])) / 100;
            var unit = extra["currency"]?.ToString() is string c && c.Length > 0 && c != "USD" ? c + " " : "$";
            rows.Add(new(left is double n ? $"Extra usage    {unit}{n:0.00} budget left" : "Extra usage on",
                Number(extra["utilization"]) is double u ? Math.Clamp(100 - u, 0, 100) : null));
        }
        return new($"Updated {DateTime.Now:t}", rows);
    }

    // Reads the numbers straight off claude.ai/settings/usage.
    public static Snapshot? ClaudePage(string text)
    {
        var rows = new List<Meter>();
        string plan = Regex.Match(text, @"Your usage\s+(\w+)").Groups[1].Value;
        foreach (var (section, name) in new[] { (@"Current session[\s\S]*?(?=\nThis week|$)", "5-hour"), (@"\nThis week[\s\S]*?(?=\nUsage we|\nLimit resets|$)", "Weekly") })
        {
            var part = Regex.Match(text, section).Value;
            var used = Regex.Match(part, @"(?m)^\s*(\d+(?:\.\d+)?)%");
            if (!used.Success) continue;
            var reset = Regex.Match(part, @"Resets\s+([^\n]+)");
            rows.Add(new(name, 100 - double.Parse(used.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), reset.Success ? ParseReset(reset.Groups[1].Value) : null));
        }
        if (rows.Count == 0) return null;
        foreach (Match c in Regex.Matches(text, @"(?m)^(?<n>[^\n]{1,40}credit)[ \t›>]*\r?$[\s\S]{0,200}?\$(?<u>[\d,.]+)\s*/\s*\$(?<t>[\d,.]+)\s*used"))
        {
            double u = double.Parse(c.Groups["u"].Value.Replace(",", ""), System.Globalization.CultureInfo.InvariantCulture);
            double t = double.Parse(c.Groups["t"].Value.Replace(",", ""), System.Globalization.CultureInfo.InvariantCulture);
            rows.Add(new($"{c.Groups["n"].Value.Trim()} ${t - u:0.##} left"));
        }
        string resets = "";
        if (Regex.IsMatch(text, @"Limit resets[\s\S]{0,80}?No resets")) resets = "  ·  0 resets";
        else if (Regex.Match(text, @"Limit resets[\s\S]{0,160}?(\d+)\s+(?:limit\s+)?resets?") is { Success: true } lr) resets = $"  ·  {lr.Groups[1].Value} resets";
        return new((plan.Length > 0 ? $"{plan} · {DateTime.Now:h:mm tt}" : $"Updated {DateTime.Now:t}") + resets, rows);
    }
    static DateTimeOffset? ParseReset(string s)
    {
        s = s.Trim().Replace("at ", "");
        var inMatch = Regex.Match(s, @"in\s+(?:(\d+)\s*d\w*)?\s*(?:(\d+)\s*h\w*)?\s*(?:(\d+)\s*m\w*)?");
        if (inMatch.Success && inMatch.Value.Trim().Length > 2)
        {
            int G(int i) => inMatch.Groups[i].Success ? int.Parse(inMatch.Groups[i].Value) : 0;
            return DateTimeOffset.Now + new TimeSpan(G(1), G(2), G(3), 0);
        }
        // "Wednesday 9:00 PM": .NET only parses a day name when it is today's, so work out the date here.
        var day = Regex.Match(s, @"^(sun|mon|tue|wed|thu|fri|sat)[a-z]*,?\s+(\d.*)$", RegexOptions.IgnoreCase);
        if (day.Success && DateTime.TryParse(day.Groups[2].Value, System.Globalization.CultureInfo.GetCultureInfo("en-US"), System.Globalization.DateTimeStyles.None, out var clock))
        {
            var target = (int)Enum.GetValues<DayOfWeek>().First(x => x.ToString().StartsWith(day.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
            var when = DateTime.Today.AddDays((target - (int)DateTime.Today.DayOfWeek + 7) % 7) + clock.TimeOfDay;
            return new DateTimeOffset(when < DateTime.Now ? when.AddDays(7) : when);
        }
        var culture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        if (DateTime.TryParseExact(s, new[] { "MMM d, h:mm tt", "MMMM d, h:mm tt", "MMM d h:mm tt", "h:mm tt", "h tt" }, culture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out var d))
        {
            if (!Regex.IsMatch(s, @"[A-Za-z]{3}\s+\d") && d < DateTime.Now) d = d.AddDays(1);   // bare time = next occurrence
            if (d < DateTime.Now.AddDays(-1)) d = d.AddYears(1);
            return new DateTimeOffset(d);
        }
        return null;
    }

    static IEnumerable<JsonNode> Samples()
    {
        try
        {
            var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Claude","plan-usage-history.json");
            return JsonNode.Parse(File.ReadAllText(file))!["samples"]!.AsArray().Select(s=>s!).Reverse().ToList();
        }
        catch { return []; }
    }
    public static List<string> ClaudeAccounts() =>
        Samples().Select(s=>s["org"]?.ToString() ?? "")
        .Concat(Directory.GetDirectories(Widget.DataRoot,"Claude*-*").Select(d=>Path.GetFileName(d).Split('-',2)[1]))
        .Where(o=>Guid.TryParseExact(o,"D",out _)).Distinct().ToList();
    // Claude Desktop's last saved percentages for an account, used until that account is connected.
    public static Snapshot Desktop(string org)
    {
        if(Samples().FirstOrDefault(s=>s["org"]?.ToString()==org) is not { } sample) return new("Not connected",[new("Connect to see usage")]);
        var t = DateTimeOffset.FromUnixTimeMilliseconds(sample["t"]!.GetValue<long>()).LocalDateTime;
        var rows = new List<Meter>();
        if(Number(sample["u"]?["fh"]) is double h) rows.Add(new("5-hour",100-h,Note:"Reset n/a"));
        if(Number(sample["u"]?["sd"]) is double w) rows.Add(new("Weekly",100-w,Note:"Reset n/a"));
        return new(t.Date==DateTime.Today ? $"{t:h:mm tt}" : $"{t:MMM d, h:mm tt}",rows);
    }
}

sealed class ProviderCard : Panel
{
    readonly bool claude;
    Snapshot snapshot = new("Checking…",[]);
    readonly Button? connect;
    Form? window;
    WebView2? browser;
    DateTime checkedAt, received;
    // Null for Antigravity. Each Claude account keeps its own sign-in.
    public readonly string? Org;
    string name;
    // A browser sign-in is held by Claude Code (its own config folder per account). An account signed in
    // earlier through the hidden claude.ai page keeps using that, which also shows credits and resets.
    string Profile => Path.Combine(Widget.DataRoot,"ClaudeWeb-"+Org);
    string Connected => Path.Combine(Profile,"connected");   // holds the account's email
    string CliProfile => Path.Combine(Widget.DataRoot,"ClaudeCode-"+Org);
    string CliConnected => Path.Combine(CliProfile,"connected");
    Process? login;
    DateTime loginAt;
    bool cancelled;
    const string UsagePage = "https://claude.ai/settings/usage";
    public ProviderCard(bool claude,string? org=null)
    {
        this.claude=claude; Org=org;
        name=claude ? "Claude" : "Antigravity";
        try { if(claude && File.ReadAllText(File.Exists(CliConnected) ? CliConnected : Connected) is var saved && saved.Contains('@')) name=saved; } catch { }
        Margin=Padding.Empty;
        BackColor=Theme.Background;
        Height=Theme.CardHeight;
        DoubleBuffered=ResizeRedraw=true;
        if(claude)
        {
            connect=Widget.Button("Connect",0,4,56,18);
            connect.ForeColor=Theme.Mint;
            Controls.Add(connect);
            SizeChanged+=(_,_)=>connect.Left=Width-60;
            connect.Click+=async (_,_)=>await Connect();
        }
    }
    public void ApplyTheme()
    {
        BackColor=Theme.Background;
        if(connect!=null){ connect.ForeColor=Theme.Mint; connect.Invalidate(); }
        Height=Theme.CardHeight+(Extra(snapshot).Length>0 ? Theme.S(14) : 0);
        Invalidate();
    }
    internal void Set(Snapshot value, bool connected=true)
    {
        if(IsDisposed) return;
        snapshot=value;
        if(connect!=null) connect.Visible=!connected;
        Height=Theme.CardHeight+(Extra(value).Length>0 ? Theme.S(14) : 0);
        Invalidate();
    }
    public async Task RefreshData(bool manual)
    {
        if(!claude){ Set(await Sources.Google()); return; }
        if(login!=null) return;
        if(DateTime.UtcNow-received>TimeSpan.FromMinutes(7)) Set(Sources.Desktop(Org!),false);
        if(File.Exists(CliConnected))
        {
            if(manual || DateTime.UtcNow-checkedAt>TimeSpan.FromMinutes(5)) await ReadCli();
        }
        else if(browser==null){ if(File.Exists(Connected)) await Open(); }
        else if(browser.CoreWebView2!=null &&
            (manual || DateTime.UtcNow-checkedAt>TimeSpan.FromMinutes(5)))
        {
            checkedAt=DateTime.UtcNow;
            browser.CoreWebView2.Navigate(UsagePage);
        }
        Invalidate();
    }
    Process Cli(params string[] args)
    {
        Directory.CreateDirectory(CliProfile);
        var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".local","bin","claude.exe");
        var start=new ProcessStartInfo(File.Exists(exe) ? exe : "claude",args) { UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=CliProfile,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8 };
        // Only this account's own sign-in may answer, never a key or token set elsewhere on the PC.
        foreach(var key in start.Environment.Keys.Where(k=>k.StartsWith("CLAUDE",StringComparison.OrdinalIgnoreCase) || k.StartsWith("ANTHROPIC",StringComparison.OrdinalIgnoreCase)).ToList()) start.Environment.Remove(key);
        start.Environment["CLAUDE_CONFIG_DIR"]=CliProfile;
        start.Environment["ANTHROPIC_CONFIG_DIR"]=Path.Combine(CliProfile,"anthropic");   // else it borrows the ant tool's login
        var process=Process.Start(start)!;
        process.ErrorDataReceived+=(_,_)=>{}; process.BeginErrorReadLine();
        return process;
    }
    // Opens the Claude sign-in page in the default browser and waits for it to finish.
    async Task Connect()
    {
        if(login!=null)
        {
            // The button reads Cancel by now; a double click must not stop the sign-in it just started.
            if(DateTime.UtcNow-loginAt>TimeSpan.FromSeconds(10)){ cancelled=true; try { login.Kill(true); } catch { } }
            return;
        }
        string problem="Sign-in not finished"; loginAt=DateTime.UtcNow; cancelled=false;
        try
        {
            login=Cli("auth","login","--claudeai");
            connect!.Text="Cancel"; Set(snapshot with {Caption="Finish in your browser"},false);
            using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(5));
            string error=""; login.ErrorDataReceived+=(_,e)=>{ if(!string.IsNullOrWhiteSpace(e.Data)) error=e.Data.Trim(); };
            _=login.StandardOutput.ReadToEndAsync();
            try { await login.WaitForExitAsync(limit.Token); } catch(OperationCanceledException) { login.Kill(true); }
            if(cancelled) problem="Cancelled"; else if(error.Length>0) problem=error;
            using var check=Cli("auth","status");
            var status=JsonNode.Parse(await check.StandardOutput.ReadToEndAsync())!;
            if(status["orgId"]?.ToString()==Org)
            {
                name=status["email"]?.ToString() ?? name;
                File.WriteAllText(CliConnected,name);
                problem="";
            }
            else if(status["email"]?.ToString() is {Length:>0} other)
            {
                problem=$"Not this account: {other}";
                using var bye=Cli("auth","logout"); await bye.WaitForExitAsync();
            }
        }
        catch(System.ComponentModel.Win32Exception) { problem="Claude Code not installed"; }
        catch { }
        login=null;
        if(IsDisposed) return;
        connect!.Text="Connect";
        if(problem.Length>0) Set(snapshot with {Caption=problem},false); else await ReadCli();
    }
    // Asks Claude Code for the account's plan limits. This runs no model and uses no quota.
    async Task ReadCli()
    {
        checkedAt=DateTime.UtcNow;
        try
        {
            using var cli=Cli("-p","--input-format","stream-json","--output-format","stream-json","--verbose","--strict-mcp-config","--setting-sources","","--no-session-persistence");
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                await cli.StandardInput.WriteLineAsync("""{"type":"control_request","request_id":"usage","request":{"subtype":"get_usage","skip_behaviors":true}}""");
                await cli.StandardInput.FlushAsync();
                while(await cli.StandardOutput.ReadLineAsync(limit.Token) is { } line)
                {
                    if(!line.Contains("\"control_response\"")) continue;
                    var usage=JsonNode.Parse(line)!["response"]!["response"]!;
                    var data=Sources.Claude(usage);
                    var plan=usage["subscription_type"]?.ToString() ?? "";
                    received=DateTime.UtcNow;
                    Set(data with {Caption=(plan.Length>0 ? char.ToUpperInvariant(plan[0])+plan[1..]+" · " : "")+$"{DateTime.Now:h:mm tt}"});
                    break;
                }
            }
            finally { try { cli.Kill(true); } catch { } }
        }
        catch { /* Keep the last reading; it falls back to Desktop's figures after 7 minutes. */ }
    }
    async Task Open()
    {
        if(window!=null) return;
        try
        {
            var form=window=new Form();   // never shown
            var web=browser=new WebView2 {Dock=DockStyle.Fill};
            form.Controls.Add(web);
            _=web.Handle;
            await web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null,Profile));
            web.CoreWebView2.NavigationCompleted+=(_,e)=>
            {
                var src=web.CoreWebView2.Source;
                if(e.IsSuccess && (!src.StartsWith("https://claude.ai/") || src.Contains("/login"))) BeginInvoke(SignedOut);
                else if(src.Contains("/settings/usage")) _=Read(web);
            };
            checkedAt=DateTime.UtcNow;
            web.CoreWebView2.Navigate(UsagePage);
        }
        catch
        {
            window?.Dispose(); window=null; browser=null;
            Set(new("Connection failed",[new("Check Microsoft Edge WebView2 and retry")]),false);
        }
    }
    void SignedOut()
    {
        File.Delete(Connected); received=default;
        window?.Dispose(); window=null; browser=null;
        Set(Sources.Desktop(Org!),false);
    }
    // Exact percentages and reset times come from claude.ai's usage data; plan and credits from the page's text.
    async Task Read(WebView2 web)
    {
        try
        {
            const string script="""(async()=>{const get=async p=>{const r=await fetch(p);return r.ok?await r.json():null};const orgs=await get('/api/organizations')||[];const id=orgs.some(o=>o.uuid==='ACCOUNT')&&'ACCOUNT';return JSON.stringify({email:((await get('/api/account'))||{}).email_address,known:orgs.length>0,match:!!id,usage:id?await get('/api/organizations/'+id+'/usage'):null})})()""";
            var ask=new JsonObject{["expression"]=script.Replace("ACCOUNT",Org),["awaitPromise"]=true,["returnByValue"]=true};
            var reply=JsonNode.Parse(await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate",ask.ToJsonString()));
            var info=JsonNode.Parse(reply?["result"]?["value"]?.ToString() ?? "{}")!;
            if(browser!=web) return;
            if(info["known"]?.GetValue<bool>()==true && info["match"]?.GetValue<bool>()==false)
            {
                SignedOut();
                return;
            }
            Snapshot? exact=null;
            try { if(info["usage"] is JsonNode usage) exact=Sources.Claude(usage); } catch { }
            Snapshot? page=null;
            for(int i=0;i<12 && page==null;i++)
            {
                await Task.Delay(1500);
                var json=await web.CoreWebView2.ExecuteScriptAsync("document.body.innerText");
                page=Sources.ClaudePage(System.Text.Json.JsonSerializer.Deserialize<string>(json) ?? "");
            }
            if(browser!=web || IsDisposed) return;
            var data=exact==null ? page : page==null ? exact : new Snapshot(page.Caption,[..exact.Rows,..page.Rows.Where(r=>r.Left==null)]);
            if(data==null) return;
            received=DateTime.UtcNow;
            if(info["email"]?.ToString() is {Length:>0} email) name=email;
            File.WriteAllText(Connected,name);
            Set(data);
        }
        catch { /* Keep the last reading; it falls back to Desktop's figures after 7 minutes. */ }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){ window?.Dispose(); try { login?.Kill(true); } catch { } }
        base.Dispose(disposing);
    }
    static string Extra(Snapshot v) => string.Join("  ·  ", v.Rows.Where((r,i) => r.Left==null || i>1).Select(r =>
        r.Left is double n ? $"{r.Name} {n:0.#}%" : r.Name));
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); var g=e.Graphics; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Theme.Card(g,Size,false);
        Theme.Header(g,Width-(connect?.Visible==true?54:0),claude?Theme.ClaudeLogo:Theme.AntigravityLogo,Theme.DisplayName(name),snapshot.Caption,Theme.Muted);
        int column=(Width-2*Theme.Edge-Theme.Gap)/2, i=0;
        foreach(var r in snapshot.Rows.Where(r=>r.Left!=null).Take(2))
            Theme.Metric(g,Theme.Edge+i++*(column+Theme.Gap),column,r.Name,r.Left,r.Note ?? ResetText(r));
        if(i==0) Theme.Label(g,"No usage yet",new Rectangle(Theme.Edge,Theme.S(25),Width-16,Theme.S(16)),Theme.SF(7.5f),Theme.Muted);
        int extraY=Theme.S(43)+Theme.BarHeight+2;
        Theme.Label(g,Extra(snapshot),new Rectangle(Theme.Edge,extraY,Width-16,Theme.S(14)),Theme.SF(7),Theme.Muted);
    }
    static string ResetText(Meter m)
    {
        if(m.Reset is not DateTimeOffset t) return m.Left>=100 ? "Not started" : "Reset n/a";
        var date=t.ToLocalTime(); var left=date-DateTimeOffset.Now;
        if(left.TotalSeconds<=0) return "Reset due · awaiting refresh";
        var time=left.TotalDays>=1?$"{(int)left.TotalDays}d {left.Hours}h":left.TotalHours>=1?$"{(int)left.TotalHours}h {left.Minutes}m":$"{Math.Max(1,(int)Math.Ceiling(left.TotalMinutes))}m";
        return $"Resets in {time} · {date:ddd h:mm tt}";
    }
}
