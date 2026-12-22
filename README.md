# ClaudeUsage

![Windows 11](https://img.shields.io/badge/Windows-11%2B-0078D4)
![PowerToys](https://img.shields.io/badge/PowerToys-0.9%2B-blue)
![MIT](https://img.shields.io/badge/License-MIT-green)

**See how much Claude Code you have left — right in your Windows dock.**

A PowerToys Command Palette extension that pins your Claude Code subscription limits to the CmdPal dock as a live percentage band. Click it for the full picture:

![Claude usage stats page showing session, weekly and per-model progress bars](docs/ClaudeUsage.png)

## Features

- **⚡ Dock band**: live indicator of your 5-hour session and weekly limit (% left, side by side), plus the weekly Fable limit on plans that have one; hover any value for its reset time
- **📊 Stats flyout**: your plan, session, weekly, and per-model limits with progress bars or rings, reset times and a one-click refresh, styled after the Windows 11 widgets
- **📈 Pace charts**: the default layout draws a burn-down chart for every limit: how your usage developed in the current window, the even pace as a guide line, and a projection to the reset. A verdict next to it says whether you are on track or when the limit will run out at the current rate
- **💵 API value**: what today's and this month's Claude Code usage would have cost at API list prices, in the flyout header, as an optional dock item and on a cost page with a per-day chart and a per-model split
- **🎛️ Five layouts**: choose Pace (default), Rows, Tiles, Rings or Focus under *Settings → Extensions → ClaudeUsage*; the dock icons can be switched between New and Classic there too
- **🎨 Smart color alerts**: icons follow your light/dark theme, and a limit with less than 20% left, or one projected to run out before its reset, turns the brand color in the dock and gets a warning mark in the flyout
- **🔒 Zero telemetry**: talks only to Anthropic's official usage endpoint with the token Claude Code already stores locally; nothing else leaves your machine. The cost figures are computed on your PC from token counts in Claude Code's own transcript files

## Requirements

- Windows 11 (22H2 or later)
- PowerToys Command Palette (v0.9+)
- Claude Code signed in with a valid OAuth token

## Installation

The easiest way to install ClaudeUsage is using our pre-built releases:

1. Download the latest `ClaudeUsage-Release.zip` from the [Releases](../../releases) page.
2. Extract the ZIP file to a folder.
3. Right-click `install.ps1` and select **Run with PowerShell**.
4. Allow the UAC prompt. This will safely install the package and its certificate.
5. Open Command Palette (Win+Alt+Space).
6. Enable "Claude usage" in Dock settings to see the live band.

### Building from source

If you want to build it yourself:

1. Clone/download this repo
2. Run `build-and-install.ps1` from a normal PowerShell prompt
3. On first install, UAC prompts once to trust the dev certificate; updates install without elevation
4. Open Command Palette (Win+Alt+Space)
5. Enable "Claude usage" in Dock settings to see the live band

If you get a "script disabled" error running either script: `Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser`

## How it Works

ClaudeUsage reads your Claude Code OAuth token from `%USERPROFILE%\.claude\.credentials.json` and fetches live usage data from `https://api.anthropic.com/api/oauth/usage` at most every 3 minutes, and once more right after a limit was reset. The dock band redraws every 30 seconds from that cache; after a failed request it waits with exponential backoff (1 to 30 minutes, or longer if the API asks for it).

No token is logged or displayed. The endpoint is internal/undocumented (the same one Claude Code's own UI uses to show its rate limits), so it can change without notice.

### Pace charts

Every successful request is also stored as a reading per limit, so the flyout can draw how the current window developed. The readings are kept in `history.jsonl` next to the extension's settings and survive a restart; the previous window is kept as a faint comparison line, which *Previous window in charts* in the settings turns off. Stretches without readings (PC off, expired login) are bridged by a straight line. Charts, bars and rings use the Windows accent color in the shade for the current light or dark theme.

The projection extends your recent rate to the reset: the last 45 minutes for the 5-hour session, the last 24 hours for the weekly limits. The verdict is one of:

| Verdict | Meaning |
|---|---|
| `On track` | At the current rate less than 90% is used by the reset |
| `Tight` | The projection ends between 90% and 100% |
| `Runs out {time}` | The limit is projected to hit 0% left at `{time}`, before the reset |
| `Idle` | Nothing was used recently |
| *(none)* | Too early in the window, or no reset time known |

A weekly limit only reports `Runs out` when the average since the start of the week overshoots as well; a single busy day is not extrapolated over nights and the weekend: when only the last 24 hours overshoot, it reports `Tight` instead. A verdict changes only after two readings in a row agree, so it does not flicker.

### API value

The cost figures answer "what would this usage have cost on the API?". ClaudeUsage reads the token counts Claude Code writes into its transcripts under `%USERPROFILE%\.claude\projects` (including subagent and workflow transcripts) and multiplies them with Anthropic's API list prices: input, output, 5-minute and 1-hour cache writes, cache reads and web searches, each at the rate of the model that was used. Only token counts, model names, message ids and timestamps are read, never the conversation, and nothing is sent anywhere.

Good to know:

- **Claude Code on this PC only.** Usage on claude.ai, in the desktop app or on another machine is not in these files and not in the totals.
- **Totals are kept separately.** Claude Code deletes old transcripts after a while. ClaudeUsage keeps its own daily totals in `cost-ledger.json`, so the month stays correct. Usage from before the first run that is already deleted cannot be recovered.
- **List prices, not your bill.** A subscription is not billed per token; the figure is a comparison value. Models missing from the built-in price table are priced from the table Claude Code caches in `%USERPROFILE%\.claude.json`, which is read again as soon as a model without a price turns up; if a model has no price at all, the totals are marked with `≥`.
- Days and months follow your local time zone.

## Troubleshooting

The dock band reports its state instead of numbers when something is wrong:

| Band subtitle | Meaning |
|---|---|
| `sign in to Claude Code` | `%USERPROFILE%\.claude\.credentials.json` not found — sign in to Claude Code |
| `open Claude Code to refresh login` | The stored login token has expired; Claude Code renews it the next time it runs |
| `rate limited · retry {time}` | The API asked to slow down; the next request is sent at the shown time |
| `API error {status}` | The usage endpoint returned an error |
| `offline` | Network unreachable or request timed out |
| `parse error` | Response could not be parsed |
| `stale {time} · …` | The last request failed; the band keeps showing the values fetched at `{time}` |

For a full trace, create an empty file `%TEMP%\claudeusage-debug.on` and check `%TEMP%\claudeusage-debug.log` — it records the request/response flow but never the token. Delete the flag file to stop logging.

## Development

- Edit source files in `ClaudeUsage/` (C#, .NET 9.0-windows)
- Run the unit tests with `dotnet test ClaudeUsage.Tests`; they cover the pace projection, the history file, the transcript parser and the cost totals
- Bump the version in `Package.appxmanifest`, then run `build-and-install.ps1`
- Check PowerShell output for build errors

### Releases

A push to `main` publishes a release when the version in `Package.appxmanifest` has none yet. The release workflow builds the package, creates the tag `v0.1.20` for version `0.1.20.0` on the pushed commit, and publishes the release with the zip and generated notes. Pushes with an already-released version end after the version check.

So a version bump only reaches `main` together with the release it belongs to. Bumps for local test installs stay unpushed. Pushing a tag does not start a release. To retry a failed release, re-run the workflow or start it by hand (*Actions → Release → Run workflow*).

### Release signing

MSIX packages must be signed with a certificate whose subject equals the `Publisher` in `Package.appxmanifest`. The release workflow uses the repository secrets `SIGNING_PFX_BASE64` (base64-encoded PFX) and `SIGNING_PFX_PASSWORD` if they are set, so every release is signed with the same certificate and users only trust it once. Without them, each release is signed with a fresh throwaway certificate.

## License

MIT — see [LICENSE](LICENSE).
