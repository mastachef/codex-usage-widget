# AI Usage Widget — Codex, Claude & Antigravity Quota Monitor for Windows

[![Latest release](https://img.shields.io/github/v/release/mastachef/codex-usage-widget?display_name=tag&sort=semver)](https://github.com/mastachef/codex-usage-widget/releases/latest)
[![Windows build](https://github.com/mastachef/codex-usage-widget/actions/workflows/build.yml/badge.svg)](https://github.com/mastachef/codex-usage-widget/actions/workflows/build.yml)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)

**AI Usage Widget** (`CodexUsageWidget.exe`) is a compact, borderless Windows desktop widget that tracks remaining **5-hour (`5h`) and weekly (`7d`) subscription quotas, reset countdowns, and credit balances** across **OpenAI Codex**, **Anthropic Claude**, and **Google Antigravity** side by side.

> Independent community project. Not affiliated with or endorsed by OpenAI, Anthropic, or Google.

<p align="center">
  <img src="docs/preview-compact.png" width="320" alt="AI Usage Widget compact view showing Codex, Claude, and Antigravity remaining 5h and 7d quotas" />
</p>

## Download for Windows

**[⬇ Download the latest CodexUsageWidget.exe](https://github.com/mastachef/codex-usage-widget/releases/latest/download/CodexUsageWidget.exe)**

The Windows release is a self-contained single-file `win-x64` executable (the .NET 8 desktop runtime and WebView2 loader are bundled — no separate runtime install needed).

1. Download `CodexUsageWidget.exe` to a writable folder.
2. Launch `CodexUsageWidget.exe`.
3. Sign in to your Codex and/or Claude accounts, or keep Antigravity open for automatic local quota detection.

Every GitHub Release includes `SHA256SUMS.txt`. Verify your download in PowerShell:

```powershell
Get-FileHash .\CodexUsageWidget.exe -Algorithm SHA256
```

## Supported Providers

### OpenAI Codex (Multi-Account)
- **Requirements:** Codex Desktop installed (`codex.exe` in `%LOCALAPPDATA%\OpenAI\Codex\bin` or `PATH`).
- **Unlimited accounts:** Click **Sign in** on the initial card, then click **`+`** in the bottom-left corner to add as many ChatGPT/Codex accounts as you want.
- **Browser profile control:** **Copy sign-in link** generates an official OAuth link without opening a browser (or copies the pending link) so you can paste it into a specific browser profile.
- **Expandable details:** Compact rows show remaining `5h` and `7d` quota, reset countdowns, plan tier, refresh timestamp, and available reset credits. Click any connected Codex card to expand/collapse all rate-limit buckets, exact local reset timestamps, credit balances, reset-credit count, **Reconnect**, and **Remove**.
- **Credential isolation:** Each profile runs an idle `codex app-server --stdio` process with its own `CODEX_HOME` under `%LOCALAPPDATA%\CodexUsageWidget\profiles\<id>` using Codex's Windows `keyring` store. The widget never collects plaintext passwords or tokens and starts zero model turns.

### Anthropic Claude (Multi-Account)
- **Automatic account discovery:** Creates one card per organization found in Claude Desktop's `%APPDATA%\Claude\plan-usage-history.json`, plus any account already signed in through the widget. Until connected, cards display Claude Desktop's last saved `5h` and `7d` percentages (`Reset n/a`).
- **Zero-quota live polling via Claude Code:** Click **Connect** on a card to authenticate in your default browser via Claude Code (`claude auth login --claudeai`) using a dedicated per-account config folder (`%LOCALAPPDATA%\CodexUsageWidget\ClaudeCode-<org>`). Once connected, the widget queries Claude Code's `get_usage` control request every 5 minutes — running no model and using zero quota — for `5h`, `7d`, model-scoped (`Sonnet` / `Opus`), and extra-usage budgets with reset timers.
- **Web session compatibility:** Accounts previously connected through the hidden `claude.ai/settings/usage` WebView2 profile (`%LOCALAPPDATA%\CodexUsageWidget\ClaudeWeb-<org>`) continue using that session, which also reads promotional/Duet credit balances and limit-reset counts.

### Google Antigravity
- **Automatic local detection:** Reads the running local Antigravity language server (`~/.gemini/antigravity/daemon/hub_*.json`), verifies the `language_server.exe` process, and queries `RetrieveUserQuotaSummary` and `GetUserStatus`.
- **Shared Gemini limits & credits:** Displays shared Gemini `5h` and `7d` remaining quota, reset countdowns, active tier (such as `Google AI Pro`), prompt credits, and flow credits. On startup, the widget queries twice so Antigravity refreshes any cached summary. When Antigravity is closed or signed out, the card displays `Offline`.

## Compact UI & Controls

- **Frameless auto-fit design:** Flat dark rows with hairline dividers, provider icons, no title bar, and a window height that automatically fits all active cards.
- **Remaining-quota color thresholds:** Progress bars show **remaining** quota — **green** at 40% and above, **yellow** below 40%, and **red** below 15%. Missing backend values stay unavailable, and elapsed timers show `Reset due · awaiting refresh` instead of guessing restored quota.
- **Drag & resize:** Drag any empty area to move the widget. Drag the **left or right window edge** to change width (wider layouts expand reset timers to show full day and local clock time). Position and width are saved in `%LOCALAPPDATA%\CodexUsageWidget\settings.json`.
- **Footer controls:**
  - **`+`** — Add another OpenAI Codex account.
  - **`⚙`** — Open **Appearance & Colors** (also available by right-clicking anywhere on the widget or its tray icon).
  - **`● On top` / `○ On top`** — Toggle always-on-top mode (glows with your accent color when enabled).
  - **`↻`** — Refresh all cards immediately (automatic refresh runs every 60 seconds with no overlapping cycles; Claude refreshes every 5 minutes).
  - **`✕`** — Hide to the system tray (double-click the tray icon to restore).
- **Context & system tray menu** (right-click anywhere on the widget or tray icon): **Show widget**, **Refresh all**, **Appearance…**, **Always on top**, **Start with Windows**, **Hide to tray**, and **Quit**.

## Appearance, Colors & Transparency

Click **`⚙`** in the footer (or right-click → **Appearance…**) to customize the widget in real time:

- **8 built-in color presets:** **Midnight** (default), **OLED Black**, **Graphite**, **Catppuccin**, **Tokyo Night**, **Nord**, **Emerald**, and **Daylight** (with automatic icon contrast adaptation on light backgrounds).
- **Custom color pickers:** Click any of the 7 color chips (**Background**, **Text**, **Muted**, **Accent**, **Good ≥40%**, **Warn <40%**, **Low <15%**) to pick exact custom colors; hover, track, divider, and border shades adapt automatically.
- **Window transparency:** Smooth **Opacity** slider from **35% to 100%** applied live to the desktop widget.
- **Layout & bar styling:**
  - **Bar color modes:** *Thresholds* (Green / Yellow / Red), *Accent + Low* (accent color above 15%, red alert under 15%), or *Pure Accent*.
  - **Bar height:** Thin `2px`, default `3px`, `5px`, or thick `7px`.
  - **Size scale:** `90%`, `100%`, `110%`, or `120%`.
  - **Window corners:** `Sharp`, `Small round`, or `Rounded` (via Windows 11 DWM corner preferences).
  - **Toggles:** Show/hide outer **Window border**, **Row dividers**, and **Mask emails** (`ac•••@example.com` for privacy when sharing screenshots or streaming).

<p align="center">
  <img src="docs/preview-themes.png" width="640" alt="AI Usage Widget shown in Midnight, Catppuccin, OLED Black, and Daylight color themes" />
</p>

<details>
<summary>Expanded Codex card preview</summary>

<p align="center">
  <img src="docs/preview-expanded.png" width="320" alt="AI Usage Widget with an expanded Codex card showing full bucket details, reset timestamps, and account controls" />
</p>

</details>

## Notes & Limitations

- Displays **subscription rate limits** reported by each provider, not ordinary ChatGPT per-model web message caps or API pay-as-you-go billing.
- Each connected Codex account maintains one idle `codex app-server` background process; connecting many Codex accounts increases idle memory usage proportionally.

## Build & Verify from Source

Requires the **.NET 8 SDK** on Windows (and Codex Desktop installed for live Codex RPC tests):

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

Verification modes:

```powershell
# UI layout, card expansion, edge resize, always-on-top, and synthetic preview generation
Start-Process -FilePath .\publish\CodexUsageWidget.exe -ArgumentList '--ui-test' -Wait

# Antigravity snapshot + Claude Desktop fallback + Claude usage/page parser math checks
Start-Process -FilePath .\publish\CodexUsageWidget.exe -ArgumentList '--provider-test' -Wait

# Full test suite including isolated CODEX_HOME profiles and live OAuth start/cancel (requires Codex Desktop)
Start-Process -FilePath .\publish\CodexUsageWidget.exe -ArgumentList '--self-test' -Wait
```

## Official Codex Protocol References

- https://learn.chatgpt.com/docs/app-server
- https://learn.chatgpt.com/docs/auth
