# G-Helper PD Guard

**Minimalist, independent fork of [G-Helper](https://github.com/seerge/g-helper) focused on USB-C PD stability over the DC Barrel Power Jack on ASUS TUF / ROG laptops.**

Everything from upstream G-Helper continues to work as expected. This README lists **only what this fork adds or changes** on top of standard G-Helper.

> Tested and live-calibrated on an **ASUS TUF Gaming A16 Advantage Edition (`FA617NT`)** — AMD Ryzen 7 7735HS + Radeon 680M (iGPU) + Radeon RX 7700S (dGPU).

---

## Why This Fork Exists

This fork is designed specifically for powering ASUS TUF / ROG laptops with **`65W` / `66W` / `100W` USB-C PD chargers** connected to the **DC Barrel Power Jack (`6.0×3.7mm`) via a `20V` USB-C PD trigger adapter**.

### Native USB-C PD vs. Barrel Jack Adapter (ASUS Design Limitation)

On many ASUS TUF / ROG laptops, the **native USB-C PD port does not provide true AC passthrough**: incoming power is routed **through the battery charging path** (so under sustained load the laptop can lose charge and cycle the battery even while plugged in).

The **DC Barrel Power Jack**, on the other hand, supports **true AC passthrough** — letting the laptop run directly off wall power without wearing down the battery. However, when a `65W` / `66W` / `100W` USB-C PD charger is plugged into the Barrel jack via a `20V` PD trigger adapter, the EC assumes a `240W` DC brick and bypasses USB-C DPM (`UCM-UCSI`). Battery charging inrush, CPU Turbo Boost spikes, or dGPU SmartShift floors (`99W` total / `68W` dGPU on Barrel) exceed the charger's limit and trigger repeated `Offline ↔ Online` overcurrent cutouts.

```mermaid
flowchart LR
    C["USB-C PD Charger\n(65W / 66W / 100W)"]
    A["USB-C to Barrel Adapter\n(20V PD Trigger, 6.0x3.7mm)"]
    U["Native USB-C PD Port\n(DPM via UCM-UCSI)"]
    B["DC Barrel Power Jack\n(True AC Passthrough)"]
    BAT["Battery Path\n(Can lose charge / cycle under load)"]
    EC["ASUS EC (Assumes 240W)\nNo Input DPM -> OCP Cutouts"]
    G["G-Helper PD Guard\nPassthrough + GPU Eco + SMU Caps\n(Adaptive 40W -> 5W)"]
    SYS["Stable System Operation\nZero Cutouts · Preserves Battery"]

    C -->|"Direct USB-C"| U --> BAT
    C -->|"Via 20V trigger"| A --> B --> EC --> G --> SYS
```

> **Note:** Proprietary fast-charge bricks (e.g., Huawei `HW-200500E02` `100W` SCP) only deliver `~65W` over standard USB-C PD trigger adapters. G-Helper PD Guard handles `65W`, `66W`, and `100W` adapters alike by stepping power down adaptively only if cutouts occur.

G-Helper PD Guard solves this natively inside G-Helper without external scripts.

---

## What's Added & Changed vs. Standard G-Helper

### 1. USB-C PD Adapter Protection (`PD Guard`)
- **Minimalist `PD Guard` Panel (`Auto` | `Manual` | `Disable`):** Integrated directly into the main window and tray menu (the upstream **Donate** and redundant **Restore** buttons were removed).
- **`Auto` Mode:** Monitors Barrel cutouts (`2` cutouts within `10s`, `800ms` debounce) plus a `30s` (`500ms`) startup/post-resume drop-cycle probe. Automatically enforces passthrough, switches to **Silent**, applies **PawnIO AMD SMU anti-spike caps**, steps power down adaptively if cutouts persist, and switches to **GPU Eco**. Auto-restores defaults when moving to native USB-C PD or sustained battery power (`>= 6s`).
- **`Manual` Mode:** Immediately locks the exact same passthrough, **Silent**, **PawnIO SMU anti-spike**, adaptive step-down, and **GPU Eco** protection without auto-restoring on transient disconnects.
- **`Disable` Button:** Only stops PD Guard monitoring, clears temporary SMU caps, and restores the active/Silent profile power limits — **without** switching back to **Balanced** or changing your current GPU state.
- **Decimal-10% Battery Passthrough:** Programs `BatteryLimit` (`0x00120057`) strictly one `10%` decade below current charge (`100% → 90%`, `91–99% → 80%`, `80–89% → 70%`, down to the `40%` ASUS firmware floor).
- **Adaptive Wattage Step-Down (`40W → 5W`):** Walks down `[40, 35, 30, 25, 20, 15, 10, 8, 5]W` (`pd_min_watts`, `pd_step_cooldown_ms`) only when cutouts persist, synchronized with `ModeControl.WaitForApply()`.
- **Low-Battery Warning (`<= 20%`):** Fires a chime, warning balloon, and crimson tray shield advising charging via native USB-C PD or the original DC brick.

### 2. PawnIO AMD SMU Anti-Spike Protection
- **MP1 SMU Current Caps (`app/Pawn/RyzenSmu.cs`):** Adds `SetVrmCurrent` (`0x1A`), `SetVrmSocCurrent` (`0x1B`), `SetVrmMaxCurrent` (`0x1C`), `SetVrmSocMaxCurrent` (`0x1D`), `SetPowerSaving` (`0x12`), and `SetMaxPerformance` (`0x11`) to suppress millisecond inrush spikes that trip USB-C PD OCP even at `40W`.
- **Automatic Driver Check & 1-Click Installer (`app/Pawn/PawnIOInstaller.cs`):** Checks PawnIO at startup on AMD APUs, blocks `Auto`/`Manual` activation until installed, and offers silent installation via `winget` (`namazso.PawnIO`) with `PawnIO_setup.exe -install -silent` fallback.

### 3. Battery Charge Limit, Display & Mode Reliability
- **Reliable `100%` One-Time Charge:** Syncs the Windows `ChargingRate` registry on activation, safely blocks `100%` charging while PD Guard passthrough is active on Barrel, and monitors completion in the background (`15s` grace + sustained `!Charging` at `100%`) so limits never get stuck at `100%`.
- **Preserve Display Brightness on Mode Switch:** Captures the current display brightness before changing Windows power plans and re-applies it right after (`400ms` / `1.5s`), preventing brightness jumps when switching between **Silent**, **Balanced**, and **Turbo**.
- **Display Refresh Rate Recovery:** Calls `ScreenControl.AutoScreen()` after Barrel power settles so high refresh rates (e.g. `165Hz`) restore instead of staying stuck at `60Hz`.
- **Visual Mode Persistence:** Persists overlay dismissal (`force_visual`), scans `.icm` profiles recursively, and flattens nested archive extraction.

### 4. Default ASUS Service Suppression (`Auto-Stop`)
- Stops and disables conflicting ASUS background services (`ASUSOptimization`, `AsusAppService`, etc., keeping `AsusPTPService` touchpad active) **by default** (`services_disabled = 1`) on startup, resume, and via a `60s` watchdog so G-Helper owns `Fn` hotkeys/OSDs and `ChargingRate` is never silently reset to `100%`.
- Controlled by a dedicated **`Auto-Stop: ON/OFF`** button inside **Extra** (keeping the main window clean).

### 5. UI, Tray Icon & Unified OSD Redesign
- **Dynamic Shield & Bolt Tray Icon (`app/UI/ShieldIconFactory.cs`):** Color-coded by state — **Emerald** (`Silent`), **Blue** (`Balanced`), **Red-Orange** (`Turbo`), **Violet** (`Custom`), **Sky Blue** (`Boot Probe`), **Amber** (`PD Protected`), and **Crimson** (`<= 20%`).
- **Slate-Obsidian Theme & Typography:** Updated dark surfaces (`#14161B`) with cached `Segoe UI Variable Display` / `Text` fonts and color-coded section headers.
- **Unified MyASUS-Style OSD (`app/Helpers/ToastForm.cs`):** Redesigned all `Fn`/system and PD Guard OSDs with rounded `#14161B` cards, subtle inner highlight, tinted icon badges, enlarged clean typography (no left accent bar), category eyebrows, and live progress bars for display brightness and keyboard backlight.
- **Hardware Overlay Harmonization (`app/Overlay/HardwareOverlay.cs`):** Matching rounded `#14161B` surface and subtle border while keeping monospace `Consolas` for crisp tabular alignment.

### 6. Security & Fork Isolation
- Embedded **`requireAdministrator`** UAC manifest integrated with highest-privilege scheduled startup tasks.
- Upstream `seerge/g-helper` update checks disabled by default (`allow_upstream_updates = 0`).

---

## Development & Code Audit

Some implementations in this fork were developed with the assistance of **Antigravity** and **Qwen Coder**. All code has been **fully audited and live-tested** on real hardware to prevent bugs, GDI leaks, race conditions, and unintended overrides.

---

## Requirements & Build

- **OS:** Windows 10 / 11 (x64)
- **Runtime:** [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- **Driver (AMD APUs):** [PawnIO](https://github.com/namazso/PawnIO) (auto-prompted at startup if missing)

```powershell
dotnet build app\GHelper.csproj -c Release -p:Platform=x64
dotnet publish app\GHelper.csproj -c Release -r win-x64 --no-self-contained -p:Platform=x64 -p:PublishSingleFile=true -o dist
```

---

## Quick Configuration (`%AppData%\GHelper\config.json`)

| Key | Default | Description |
| :--- | :---: | :--- |
| `pd_guard_mode` | `1` | `0` = Disabled, `1` = Auto, `2` = Manual |
| `pd_default_limit` | `80` | Charge limit restored when exiting protected mode |
| `pd_min_limit` | `40` | ASUS firmware minimum hardware charge limit |
| `pd_flap_threshold` | `2` | Cutouts required within `pd_window_sec` to trigger Auto mode |
| `pd_window_sec` | `10` | Sliding window (seconds) for cutout detection |
| `pd_startup_probe_sec` | `30` | Active `500ms` polling window at startup and sleep resume |
| `pd_disconnect_restore_sec` | `6` | Seconds on battery before Auto mode restores defaults |
| `pd_low_bat_pct` | `20` | Low-battery warning threshold |
| `pd_disable_dgpu` | `1` | Automatically disables dGPU (`GPU Eco`) on PD cutout |
| `pd_min_watts` | `5` | Minimum APU/platform wattage floor during adaptive step-down |
| `pd_step_cooldown_ms` | `4000` | Cooldown window (ms) between consecutive step-downs |
| `services_disabled` | `1` | Stops/disables conflicting ASUS background services by default |
| `services_skip` | `0` | Controlled by **Extra → Auto-Stop: ON/OFF** (`1` disables watchdog) |
| `allow_upstream_updates` | `0` | Set `1` to re-enable upstream `seerge/g-helper` update checks |

---

## Documentation

- **[Technical Analysis & Hardware Telemetry](docs/TECHNICAL_ANALYSIS.md)** — Root-cause investigation, `\\.\ATKACPI` endpoints, AMD ADL2 SmartShift floor, and fork architecture.
- **[Configuration & Usage Guide](docs/CONFIGURATION_AND_USAGE.md)** — Windows `Eco (Adapter)` power plan setup, UI workflow, and hardware limitations.
- **[Calibrated Silent Preset](presets/ghelper-silent-preset.json)** — Ready-to-use G-Helper `mode 2` settings for `FA617NT`.
- **[Changelog](CHANGELOG.md)** — Full version history (`0.01a` → `0.10a`).
