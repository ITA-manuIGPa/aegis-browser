# Aegis Browser

A lightweight, Brave-inspired desktop web browser built natively in C# (WinForms) on top of the OS-bundled **Microsoft Edge WebView2** engine — so it does **not** bundle a heavy second Chromium runtime and keeps RAM usage dramatically lower than Electron or standard browsers.

## Features

### 🛡 Aegis Shields (Ad, Tracker & Cryptominer Blocker)
- **Network-level request blocking** via `data/blocklist.txt` (ads, trackers, social pixels, session replay, telemetry, consent nags, cryptominers) + your own custom blocked domains.
- **Per-site Shields toggle** from the live `🛡` Shields popup in the toolbar.
- **Cosmetic filtering** hides leftover ad containers (`adsbygoogle`, Taboola/Outbrain widgets, cookie consent banners).
- **Tracking URL parameter stripping** automatically removes `utm_*`, `fbclid`, `gclid`, `msclkid`, `mc_eid`, `yclid`, `igshid`, and similar tracking parameters.

### 🔒 Privacy & Security
- **Automatic HTTPS upgrade** for `http://` sites (excluding `localhost` and local IPs).
- **Anti-fingerprinting & Global Privacy Control**: sets `navigator.globalPrivacyControl = true`, `navigator.doNotTrack = '1'`, normalizes `hardwareConcurrency`/`deviceMemory`, blocks tracking `navigator.sendBeacon` pings, and adds subtle per-session canvas noise.
- **Popup blocking** & automatic denial of intrusive notifications/geolocation permission prompts.
- **Private / Incognito windows** (`🕶 Private` or `Ctrl+Shift+N`) using an isolated temp profile that is deleted on close.
- **One-click Clear All Data** (cookies, cache, storage, history).

### ⚡ Ultra-Low RAM Mode ("Pochissima RAM")
- **No bundled Chromium binary**: reuses the Windows system Edge WebView2 runtime.
- **Low-memory engine flags**: `--process-per-site`, `--disable-extensions`, `--disable-background-networking`, `--disable-sync`, `--disable-component-update`, `--enable-features=HighEfficiencyModeAvailable,MemorySaverModeAvailable`, and `--js-flags=--max-old-space-size=256`.
- **Automatic Tab Sleeping**: inactive tabs (default: 2 minutes) completely dispose their WebView2 renderer so sleeping tabs use **~0 MB RAM**. Clicking a sleeping tab (`💤`) wakes and reloads it.
- **Live RAM pill & manual trim**: click the green `RAM XX MB` button (or press `Ctrl+Shift+S`) anytime to sleep all inactive tabs and trim the working set.

## How to Run
Double-click **`AegisBrowser.exe`** inside this folder.

To launch directly in Private Mode:
```powershell
.\AegisBrowser.exe --incognito
```

## Keyboard Shortcuts
| Shortcut | Action |
|---|---|
| `Ctrl+T` | New Tab |
| `Ctrl+W` | Close Tab |
| `Ctrl+Shift+T` | Reopen Last Closed Tab |
| `Ctrl+L` | Focus Address Bar |
| `Ctrl+R` / `F5` | Reload |
| `Ctrl+D` | Bookmark Current Page |
| `Ctrl+Shift+S` | Sleep All Inactive Tabs & Trim RAM |
| `Ctrl+Shift+N` | Open Private Window |

## How to Rebuild
Run `build.bat` (uses the built-in Windows `.NET Framework 4.x` `csc.exe` compiler — no Visual Studio or SDK install needed).
