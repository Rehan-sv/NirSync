# NirSync User Manual (v0.5.4)

Welcome to **NirSync**! This manual walks you through installing, setting up, syncing two wireless earpieces, saving profiles, and fixing common issues.

---

## Table of Contents

1. [System Requirements](#1-system-requirements)
2. [How to Install & Open NirSync](#2-how-to-install--open-nirsync)
3. [First-Time Setup (Step by Step)](#3-first-time-setup-step-by-step)
4. [Silent Laptop Speakers Setup (VB-Cable — Recommended)](#4-silent-laptop-speakers-setup-vb-cable--recommended)
5. [Manual Sync vs Auto-Sync Wizard](#5-manual-sync-vs-auto-sync-wizard)
6. [Using Controls & Studio Features](#6-using-controls--studio-features)
7. [Saving & Loading Pair Profiles](#7-saving--loading-pair-profiles)
8. [System Tray & Background Mode](#8-system-tray--background-mode)
9. [Using the Hardware Probe CLI](#9-using-the-hardware-probe-cli)
10. [Troubleshooting](#10-troubleshooting)

---

## 1. System Requirements

- **OS:** Windows 10 or Windows 11 (64-bit)
- **Runtime:** [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) *(already included if you installed the .NET 8 SDK)*
- **Hardware:** Two audio output devices:
  - Bluetooth + Bluetooth *(depends on your laptop's Bluetooth adapter)*
  - Bluetooth + Wired / 3.5 mm / USB headset
  - Two USB audio / DAC outputs
- **Microphone (optional):** Your laptop's **built-in microphone** (only needed for the Auto-Sync Wizard)

---

## 2. How to Install & Open NirSync

### A. Installer (Recommended)
1. Double-click **`NirSync-Setup-0.5.4.exe`**.
2. Leave **Create a desktop shortcut** checked and click **Next → Install**.
3. Open **NirSync** anytime from:
   - Your **Desktop shortcut**, or
   - **Start Menu → NirSync** *(also includes **NirSync Hardware Probe**)*.

**If Windows shows "Windows protected your PC":** the installer is not code-signed yet, so SmartScreen does not recognise it. If you downloaded it from the [NirSync Releases page](https://github.com/Nirlepb/NirSync/releases), click **More info**, then **Run anyway**. If your browser holds the download back, choose **Keep** in its downloads list. If the message names a virus or threat, do not run the file; [open an issue](https://github.com/Nirlepb/NirSync/issues) instead.

### B. Portable (No Install)
1. Extract **`NirSync-Portable-0.5.4.zip`** anywhere on your PC.
2. Double-click **`app\NirSync.exe`**.

### C. Developer Build (From Source)
```powershell
dotnet build NirSync.sln -c Release
dotnet run --project src/NirSync.App
```

---

## 3. First-Time Setup (Step by Step)

1. **Connect both earpieces**
   - Open **Windows Settings → Bluetooth & devices** (`Win + I`).
   - Connect **Earpiece A** and **Earpiece B** so both show **Connected**.
   - In **NirSync**, click the refresh icon in the top bar.

2. **Pick your Windows Audio Output**
   - In NirSync, open **`Settings`** and click **`Open Windows sound settings`**.
   - Under **Output**, pick:
     - **`Speakers (Realtek(R) Audio)`** *(quick test mode — turn laptop speaker volume down low, **do NOT mute**)*, **OR**
     - **`CABLE Input (VB-Audio Virtual Cable)`** *(best mode — see [Section 4](#4-silent-laptop-speakers-setup-vb-cable--recommended))*.
   - **Important:** Do **NOT** leave Windows output set to one of your earbuds — otherwise that earbud gets direct Windows audio and NirSync cannot delay it!

3. **Choose your devices in NirSync**
   - **Play audio from:** Same device you selected in Windows Sound Settings (`Speakers` or `CABLE Input`).
   - **Earpiece A (You):** Your first earpiece — pick the **48 kHz stereo** entry.
   - **Earpiece B (Friend):** Your second earpiece — pick the **48 kHz stereo** entry.
   - ⚠️ **Always skip** any device marked **Call mode, low quality**. That is low-quality mono call audio.

4. **Verify with the test chimes**
   - Click the music note icon in the top bar.
   - You should hear a soft **440 Hz** tone in **Earpiece A**, followed by a **554 Hz** tone in **Earpiece B**.

5. **Start Live Sync**
   - Click the blue **`Start Sync`** button.
   - A green dot appears beside the status text at the bottom.
   - Play YouTube, Spotify, VLC, or any app — both level bars should bounce together!

---

## 4. Silent Laptop Speakers Setup (VB-Cable — Recommended)

Windows stops loopback capture if you mute physical speakers. Using **VB-Cable** lets NirSync delay **both** earpieces while keeping your laptop speakers **100% silent**.

1. Download the free official **VB-Cable** driver from [https://vb-audio.com/Cable/](https://vb-audio.com/Cable/).
2. Extract the zip, right-click **`VBCABLE_Setup_x64.exe`**, and choose **Run as administrator**.
3. Click **Install Driver** and reboot Windows once.
4. In Windows **Sound Settings**, set **Output** to **`CABLE Input (VB-Audio Virtual Cable)`**.
5. In **NirSync**, click the refresh icon and set **Play audio from** to **`CABLE Input (VB-Audio Virtual Cable)`**.
6. Click **`Start Sync`** — enjoy completely silent laptop speakers and full delay control on both earpieces!

---

## 5. Manual Sync vs Auto-Sync Wizard

### Manual Sync (Fastest — 10 Seconds)
Drag or flick the timing dial, scroll over it, or use the buttons beside the number (`−10`, `−1`, `+1`, `+10`). With the dial selected, the arrow keys move it by 1 ms, or 0.1 ms with `Shift` held:

| What you hear | What to do |
|---|---|
| **Earpiece A** plays first, **B** lags behind | Drag the dial **left** or tap **`+10` / `+1`** to delay A so B catches up |
| **Earpiece B** plays first, **A** lags behind | Drag the dial **right** or tap **`−10` / `−1`** to delay B so A catches up |
| Almost synced, tiny echo left | Tap **`+1`** or **`−1`** until both hit as one crisp sound |
| Start over | Click **`Reset`** |

### Auto-Sync Wizard (Automatic via Laptop Mic)
1. Click **`Auto-Sync`** beside the timing dial.
2. In the **Microphone** dropdown, pick your laptop's **built-in mic** (e.g. `Microphone Array (Intel® Smart Sound Technology...)`).
   - ⚠️ **Never pick a Bluetooth headset mic** — opening it forces headphones into muffled `16 kHz` mono call mode!
3. Click **`Start`**.
4. Keep the room quiet while NirSync checks the noise floor.
5. Hold **Earpiece A** close to your laptop mic while it plays 4 short sweeps.
6. When prompted, hold **Earpiece B** close to your laptop mic for 4 short sweeps.
7. NirSync computes the median arrival difference (ignoring outlier noises), applies the exact delay automatically, and displays SNR quality.

---

## 6. Using Controls & Studio Features

- **Volume (`0%–150%`):** Adjust each friend's loudness independently.
- **Mute:** Click the speaker icon to silence one earpiece without stopping the other (it turns red when muted).
- **Balance:** Shift audio left or right independently per earpiece (handy if sharing one earbud!). Double-click to centre it.
- **Buffer (`20–200 ms`, under Settings):** Lower = less lip-sync delay for movies; higher = smoother on busy CPUs or weak Bluetooth connections. Stop & start sync to apply a buffer change.
- **Total delay readout:** Total extra latency (`Buffer + |Offset|`), shown at the bottom right.
- **Diagnostics:** **Settings** shows clock drift and buffer health. **`Copy diagnostic report`** there copies the full report: OS, runtime, selected devices, sample-rate mismatches, SNR, buffer fill, underruns, and clock drift (`ppm` / `ms per min`).
- **`?` Button:** Opens the built-in guide inside the app anytime.
- **Light and dark:** NirSync follows your Windows setting.

- **Opening animation:** the icon grows into the window when NirSync starts. Turn it off under **Settings**.

---

## 7. Saving & Loading Pair Profiles

1. Once your two earpieces sound perfectly locked, open **`Saved pairs`** in the top bar.
2. Type a name if you like (for example: `Movie Night` or `realme + OnePlus`).
3. Click **`Save`**.
4. Next time: open **`Saved pairs`**, click the pair, then click **`Start Sync`**.
5. Profiles are saved locally at:
   `%LocalAppData%\NirSync\profiles.json`

*(Your last-used devices, delays, and volumes are also auto-saved in `%LocalAppData%\NirSync\settings.json`.)*

---

## 8. System Tray & Background Mode

- When NirSync is **`● LIVE`**, clicking the window's **X (Close)** button minimizes it cleanly to the **Windows system tray** so your music/movie keeps playing uninterrupted.
- **Double-click** the tray icon to reopen NirSync.
- **Right-click** the tray icon to **Start / Stop Sync** or **Exit** completely.

---

## 9. Using the Hardware Probe CLI

If you want to quickly test whether a laptop supports two simultaneous Bluetooth outputs:

```powershell
# List all active output/input devices with format & HFP tags
NirSync.Probe.exe --list

# Run the interactive simultaneous dual-tone chord test
NirSync.Probe.exe
```

---

## 10. Troubleshooting

| Problem | Fix |
|---|---|
| **Only one earpiece plays audio** | Make sure **NirSync** is open and showing the green dot at the bottom. If Windows output is set directly to one earpiece, switch Windows output to **`Speakers`** (or **`CABLE Input`**) and click **Stop Sync → Start Sync**. |
| **Audio sounds muffled / mono / robotic** | You selected a device marked **Call mode** or opened a Bluetooth mic. Switch to the **48 kHz stereo** entry and use your laptop's built-in mic for Auto-Sync. |
| **One earpiece still lags even after dragging the dial** | If **Play audio from** equals one of your earpieces, **Mirror Mode** prevents echo by bypassing NirSync for that earpiece — so NirSync can only delay the *other* one. Set Windows output and **Play audio from** to **`Speakers`** or **`CABLE Input`**. |
| **Crackling or audio dropouts** | Open **Settings** and raise **Buffer** from `60 ms` to `80–120 ms`, then click **Stop Sync → Start Sync**. |
| **No sound when Speakers are muted** | Windows mutes WASAPI loopback when the speaker endpoint is muted. Keep speaker volume low (e.g. `2%`) or switch to **VB-Cable** (`CABLE Input`). |
| **Auto-Sync fails to detect chirps** | Turn both earpieces' volume up slightly, move them closer to the laptop mic (2–5 cm), reduce room noise, and ensure the **built-in laptop mic** is selected. |
| **Sync slowly drifts apart after 20–40 min** | Two Bluetooth earbuds have slightly different internal clocks (typical `5–50 ppm`). Nudge by `±1 ms` or re-run **Auto-Sync**. |
| **App fails to start / unexpected error** | Check the automatic crash log at `%LocalAppData%\NirSync\crash.log` and attach it to a GitHub Issue along with **Settings → Copy diagnostic report**. |
