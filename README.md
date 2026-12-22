<div align="center">
  <img src="src/NirSync.App/Assets/nirsync.png" alt="NirSync Icon" width="112" height="112" />

  <h1>NirSync</h1>
  <p><strong>Play one Windows laptop's audio on two wireless earpieces — locked in sync.</strong></p>

  <p>
    <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%2010%2F11%20(x64)-0078D4?style=flat-square" />
    <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square" />
    <img alt="Version" src="https://img.shields.io/badge/release-v0.5.4-34D399?style=flat-square" />
    <img alt="Tests" src="https://img.shields.io/badge/tests-48%20passing-10B981?style=flat-square" />
    <img alt="License" src="https://img.shields.io/badge/license-all%20rights%20reserved-5BA4FF?style=flat-square" />
  </p>

  <p>
    <a href="#features">Features</a> •
    <a href="#quick-start">Quick Start</a> •
    <a href="USER_MANUAL.md">User Manual</a> •
    <a href="#architecture">Architecture</a> •
    <a href="#hardware-compatibility">Compatibility</a> •
    <a href="#contributing">Contributing</a>
  </p>
</div>

---

## Why NirSync?

Windows normally sends audio to **one** output device at a time. Its built-in Shared Audio requires newer **Bluetooth LE Audio** hardware — leaving ordinary Bluetooth earbuds out.

**NirSync** captures a single Windows audio stream, splits it into two independent real-time branches, and lets you compensate for Bluetooth latency differences **down to the millisecond** — manually or automatically via your laptop's microphone.

> **Verified live on Windows 11** with Intel® Wireless Bluetooth® streaming simultaneously to **realme Buds Q2 Neo** and **OnePlus Nord Buds 2r** at `48 kHz` stereo!

---

## Features

- **Dual WASAPI Engine** — Streams one audio source to two outputs simultaneously (`Bluetooth + Bluetooth`, `Bluetooth + Wired/USB`, or two USB DACs) with independent **volume**, **mute**, **L/R balance**, and live gradient VU meters.
- **Zero-Alloc Real-Time DSP** — Lock-free ring buffer with pre-buffering, smooth crossfade delay line (`-500 ms` to `+500 ms`, click-free live dragging), automatic sample-rate resampling (`44.1 kHz` ↔ `48 kHz`), `tanh` soft limiter, and Windows MMCSS `Pro Audio` thread priority.
- **Automatic HFP Guard** — Detects hidden `16 kHz / 1ch` Bluetooth Hands-Free endpoints (even when Windows gives them the same name as stereo endpoints) and warns before opening a Bluetooth mic.
- **Mirror Mode Feedback Guard** — Prevents screeching echo automatically if your capture source matches one of your target outputs.
- **Log-Chirp Auto-Sync Wizard** — Plays Hann-windowed log-swept chirps (`250 Hz–5.5 kHz`) one earpiece at a time, correlates via radix-2 FFT with parabolic sub-sample precision, and rejects room-noise outliers with MAD median filtering.
- **Saved Pair Profiles** — Save delays, volumes, and mute states for each pair of earpieces and reload them in one click.
- **Clock Drift Tracking & Diagnostics** — Estimates clock skew (`ppm` / `ms per min`) across repeated syncs and exports a one-click markdown report for GitHub Issues.
- **Glass UI + System Tray** — Translucent Windows 11 window that follows your light or dark setting, a timing dial you can drag, flick or nudge to a tenth of a millisecond, built-in **test chimes**, a guide, and background tray mode.

---

## Quick Start

### Option 1 — Install (Recommended)
1. Download and run **`NirSync-Setup-0.5.4.exe`** (from Releases, or build it locally with [`build_release.ps1`](build_release.ps1)).
2. Check **Create a desktop shortcut** and launch **NirSync**.

> **Windows warns you about the installer?** It is not code-signed yet, so SmartScreen may show "Windows protected your PC". If you downloaded it from the [NirSync Releases page](https://github.com/Nirlepb/NirSync/releases), click **More info → Run anyway**. If the message names a virus or threat, do not run the file; [open an issue](https://github.com/Nirlepb/NirSync/issues) instead.

### Option 2 — Portable Zip
Unzip **`NirSync-Portable-0.5.4.zip`** and double-click `app\NirSync.exe`.

### Option 3 — Build from Source
Requires Windows 10/11 and the **.NET 8 SDK**.

```powershell
# Restore & build
dotnet build NirSync.sln -c Release

# Run unit tests (DSP, persistence and device-picking tests)
dotnet test NirSync.sln -c Release

# Run the hardware dual-output probe CLI
dotnet run --project src/NirSync.Probe

# Launch the NirSync desktop app
dotnet run --project src/NirSync.App
```

For complete step-by-step setup, silent **VB-Cable** routing, auto-sync tips, and troubleshooting, read the full **[User Manual →](USER_MANUAL.md)**.

---

## How It Works

```text
Movie / Music / YouTube
          │
          ▼
 Silent Virtual Output (VB-Cable)   ── or Speakers loopback (low volume)
          │
          ▼
  WASAPI Loopback Capture
          │
          ▼
  ┌───────┴───────┐
  ▼               ▼
Ring Buffer     Ring Buffer         (lock-free, pre-buffered)
  │               │
Delay A         Delay B             (smooth crossfade, 0–1500 ms)
  │               │
Vol/Mute/Bal    Vol/Mute/Bal        (tanh soft limiter)
  │               │
Earpiece A      Earpiece B          (WASAPI shared + MMCSS Pro Audio)
```

---

## Architecture

| Project | Target | Purpose |
|---|---|---|
| [`src/NirSync.Core`](src/NirSync.Core) | `net8.0` | Shared models, interfaces, JSON profile store, diagnostic report builder |
| [`src/NirSync.Sync`](src/NirSync.Sync) | `net8.0` | Pure DSP math: log-chirp generator, radix-2 FFT cross-correlation, MAD calibration, ppm drift tracker |
| [`src/NirSync.Audio`](src/NirSync.Audio) | `net8.0-windows` | WASAPI capture/playback, lock-free ring buffer, smooth delay line, soft limiter, MMCSS helper, HFP detector, auto-sync runner |
| [`src/NirSync.Probe`](src/NirSync.Probe) | `net8.0-windows` | CLI tool to list audio endpoints and test simultaneous dual playback |
| [`src/NirSync.App`](src/NirSync.App) | `net8.0-windows` | Glass-style desktop UI (`WPF` + `CommunityToolkit.Mvvm` + system tray + Auto-Sync Wizard + Quick Guide) |
| [`tests/NirSync.Tests`](tests/NirSync.Tests) | `net8.0-windows` | xUnit tests covering chirp recovery (`±0.5 ms`), noise survival, outlier rejection, drift math, ring buffer safety, and persistence |

---

## Hardware Compatibility

| Laptop / Adapter | Earpiece A | Earpiece B | Dual Output? | Notes |
|---|---|---|---|---|
| Intel® Wireless Bluetooth® (Windows 11) | realme Buds Q2 Neo (`48 kHz 2ch`) | OnePlus Nord Buds 2r (`48 kHz 2ch`) | **Yes** | Verified live with YouTube via Speakers loopback |

Have you tested another laptop + earpiece combo? Click **Settings → Copy diagnostic report** inside NirSync and open a **[Hardware Compatibility Report](.github/ISSUE_TEMPLATE/hardware_report.md)**!

---

## Known Limitations (v0.5.4)

- **Windows only** — macOS, Linux, and Android are out of scope for v1.
- **Adapter support varies** — Some older Bluetooth adapters cannot stream A2DP stereo to two classic Bluetooth earpieces simultaneously. Run `NirSync.Probe` first (Bluetooth + Wired/USB works on any PC).
- **Silent laptop speakers** — Windows mutes WASAPI loopback if you mute the physical speakers. Use free **[VB-Cable](https://vb-audio.com/Cable/)** (`CABLE Input`) for 100% silent speaker routing.
- **Clock drift** — Two independent Bluetooth crystal clocks can slowly drift over 15–45 minutes; re-run **Auto-Sync** or nudge with `-1 / +1 ms`.

---

## Contributing

**All suggestions are welcome!** Found a bug, have an idea, or want to tell us how your earbuds worked? [Open an issue](https://github.com/Nirlepb/NirSync/issues/new/choose). You don't need to know how to code.

Want to change the code?

1. Check [`MASTER_PLAN.md`](MASTER_PLAN.md) for the roadmap and design notes.
2. One issue per task, one branch per task, open a Pull Request.
3. Run `dotnet test NirSync.sln -c Release` before submitting.
4. GitHub Actions ([`.github/workflows/build.yml`](.github/workflows/build.yml)) builds, tests, and uploads Windows artifacts automatically on every push and PR.

---

## Copyright

Copyright (c) 2026 Boddupally Nirlep. All rights reserved. NirSync is free to download and use. See [`LICENSE`](LICENSE).
