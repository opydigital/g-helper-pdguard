# G-Helper PD Guard (`g-helper-pdguard`)

Independent, minimalist fork of [**G-Helper**](https://github.com/seerge/g-helper) (`upstream-base`) built to keep **ASUS TUF / ROG** laptops stable when powered through **USB-C PD chargers connected to the standard DC Barrel Power Jack (`6.0×3.7mm`) via a `20V` PD trigger adapter**.

Tested and live-calibrated on an **ASUS TUF Gaming A16 Advantage Edition (`FA617NT`)** — AMD Ryzen 7 7735HS + Radeon 680M (iGPU) + Radeon RX 7700S (dGPU).

---

## Problem Statement

Using a `100W` USB-C PD charger with a `20V` Barrel adapter triggers repeated power cutouts (**`Offline ↔ Online` overcurrent protection loop**) under normal Windows usage, battery charging, CPU Turbo Boost spikes, or 3D dGPU workloads.

### Why this happens (Hardware & Firmware Root Causes)

1. **No Input Current DPM on the Barrel Jack (`ChargerMode = 1`):**
   - On the **native USB-C PD port (`ChargerMode = 2` / `0x12`)**, the Windows `UCM-UCSI` controller enforces Dynamic Power Management (DPM) directly in the charger IC — e.g., automatically throttling battery charging under CPU load (`29.6W → 16.0W`) without tripping the adapter.
   - On the **Barrel Power Jack (`ChargerMode = 1`)**, the ASUS Embedded Controller (EC) identifies a `240W` original DC brick and unlocks full fast-charge inrush current. Whenever the battery tries to charge on a `100W` PD adapter, total input draw exceeds `100W` (`~5A` @ `20V`) and immediately trips OCP.
2. **Locked Mobile VBIOS & Hard `99W / 68W` SmartShift Floor on Barrel:**
   - Direct AMD ADL2 probing (`ADL2_Overdrive_Caps`) returns **`rc = -8`** (unsupported/locked) on both the Radeon 680M and RX 7700S.
   - Live `ADL2_New_QueryPMLogData_Get` telemetry proves the EC/VBIOS enforces a hard floor of **`99W` total / `68W` dGPU** in Balanced/Silent (and `107W / 74W` in Turbo) on Barrel regardless of `\\.\ATKACPI` PPT commands (`0x00120075`, `A0/A3/B0/B1/C1`) or fan curves. Any sustained 3D load on the RX 7700S exceeds `100W` total system draw and disconnects the PD adapter.
3. **APU Turbo Boost Transient Spikes:**
   - Enabling CPU Turbo Boost (*Efficient Enabled*) at `45W` triggers power cutouts even in pure battery passthrough (`9` cuts in `12s` observed live). Disabling CPU Boost (`PERFBOOSTMODE = 0`) with a **`40W` platform / `20W` CPU** cap keeps **Radeon 680M iGPU** gaming/compute completely stable with **`0` cutouts** (up to `28.4W` RAPL PKG).

---

## Solution Integrated into This Fork

This fork preserves upstream G-Helper's fan/power/GPU/display/peripheral features while removing the **Donate** button and integrating native USB-C PD protection directly into the UI, tray icon, and ACPI control loop:

- **Minimalist `PD Guard` Panel (`Auto` | `Manual` | `Disable`):**
  - **Auto:** Monitors Barrel cutouts (`2` cutouts within `10s`, `800ms` debounce) plus an active **`30s` (`500ms`) startup/post-resume drop-cycle probe**. Automatically enforces decimal-10% battery **passthrough**, applies **Silent** mode plus **PawnIO AMD SMU anti-spike current limits**, adapts wattage dynamically down to **`5W`** (`40 → 35 → 30 → 25 → 20 → 15 → 10 → 8 → 5W`) only if cutouts persist, and disables the **dedicated GPU (`GPU Eco`)**.
  - **Manual:** Immediately locks decimal-10% battery **passthrough**, switches to **Silent** mode, applies **PawnIO AMD SMU anti-spike protection**, disables the **dedicated GPU (`GPU Eco`)**, and shares the same adaptive step-down ladder (`40 → 5W`) without auto-restoring on transient disconnects.
  - **Disable:** Only stops PD Guard monitoring, clears temporary SMU caps, and restores the active/Silent profile power limits — **without** switching performance mode to Balanced or altering the current GPU state (`Eco` or `Standard`), and without raising the active battery limit back to `80%` mid-session.
- **PawnIO AMD SMU Anti-Spike Protection (`app/Pawn/RyzenSmu.cs`):** Applies platform PPT caps alongside Ryzen MP1 SMU current ceilings (`VRM TDC`, `VRM EDC`, `SoC TDC`, `SoC EDC`) and `PowerSaving` boost damping (`0x12`), eliminating millisecond inrush spikes that trip USB-C PD OCP even at `40W`.
- **Reliable `100%` One-Time Charge & Limit Enforcement:** Syncs `ChargingRate` registry on `100%` full-charge (`SetBatteryLimitFull`), blocks unsafe `100%` fast-charge while PD Guard passthrough is active on Barrel, and monitors charge completion in the background even when the window is closed (`15s` grace + sustained `!Charging` at `100%`).
- **Visual Mode Persistence & Color Profile Fix:** Persists dismissal of the HDR/screen-off overlay (`force_visual`), flattens nested `.icm` extraction, recursively scans `.icm` profiles, and deduplicates install handlers so Visual Mode settings persist cleanly across launches.
- **Decimal-10% Battery Passthrough Tracking:** Programs `BatteryLimit` (`0x00120057`) strictly one `10%` decade below battery charge (`100% → 90%`, `91–99% → 80%`, `80–89% → 70%`, down to the ASUS `40%` firmware floor).
- **Auto-Restore on Safe Power Sources (in `Auto` mode):** Automatically restores default limits (`80%`) when switched to **native USB-C PD** (bitwise `ChargerMode > 0 && (ChargerMode & 1) == 0`, matching EC flags such as `2` or `18` / `0x12`) or after sustained battery operation (`>= 6s`).
- **Low-Battery Alert (`<= 20%`):** Fires a sound + warning balloon notification + crimson tray shield when battery reaches `<= 20%` away from native USB-C PD, advising the user to charge via the native USB-C port or original Power Jack brick.
- **Dynamic Mode-Colored Shield & Bolt Tray Icon (`app/UI/ShieldIconFactory.cs`):**
  - 🟢 **Emerald Green:** `Silent` mode
  - 🔵 **Blue:** `Balanced` mode
  - 🔴 **Red-Orange:** `Turbo` / `FullSpeed` mode
  - 🟣 **Violet:** Custom mode
  - 🩵 **Sky Blue:** `30s` startup / post-resume drop-cycle probe active
  - 🟠 **Amber:** `PD Guard` passthrough protection active
  - 🚨 **Crimson Red:** Low battery warning (`<= 20%`)
  - Fully compatible with G-Helper's monochrome tray icon toggle.
- **Display Refresh Rate Fix:** Runs `ScreenControl.AutoScreen()` when Barrel power settles in protected mode so automatic refresh-rate switching (`60Hz ↔ 165Hz`) recovers cleanly instead of staying stuck at `60Hz`.
- **Unified MyASUS-Style OSD & Slate-Obsidian Hardware Overlay (`app/Helpers/ToastForm.cs`, `app/Overlay/HardwareOverlay.cs`):** All `Fn`, performance-mode, GPU, brightness, keyboard-backlight, microphone, touchpad, Fn-Lock, and PD Guard alerts share a sleek slate-obsidian rounded card with `Segoe UI Variable Display` / `Text` typography, vertical accent pill, inner highlight border, tinted icon badge, category eyebrow, and live progress bars for screen brightness and keyboard backlight (`2.6s` quiet PD Guard alerts, `4.0s` + tray balloon for critical warnings). The in-game `HardwareOverlay` uses matching `#14161B` rounded surfaces and subtle borders while keeping monospace `Consolas` for crisp tabular alignment.
- **Required PawnIO Driver Auto-Installer (`app/Pawn/PawnIOInstaller.cs`):** Checks `IsPawnInstalled()` at startup on AMD laptops and offers automatic 1-click silent installation (`winget install --id namazso.PawnIO` with direct `PawnIO_setup.exe -install -silent` fallback), plus clickable `Install PawnIO` status in the PD Guard panel until installed.
- **Default Conflicting ASUS Service Suppression & Watchdog (`app/Helpers/AsusService.cs`):** Automatically stops and disables conflicting ASUS background services (`ASUSOptimization`, `AsusAppService`, etc., keeping `AsusPTPService` touchpad intact) on startup, resume, and via a `60s` watchdog so G-Helper natively handles all `Fn` hotkeys/OSDs and `BatteryLimit` / `ChargingRate` are never silently reset to `100%`. Controlled via a dedicated **`Auto-Stop: ON/OFF`** button inside **Extra** (keeping the main window clean).
- **PD Guard Typography & Color Palette (`app/UI/RForm.cs`, `app/UI/ControlHelper.cs`):** Refreshed slate-obsidian dark theme matching the PD Guard OSD with cached `Segoe UI Variable Display` / `Text` typography and color-coded section headers (Emerald, Sky Blue, Coral Red, Amber, Soft Violet).
- **Native Elevation (`requireAdministrator`):** Embedded UAC manifest integrated with G-Helper's `RunLevel=Highest` scheduled startup tasks.

---

## Documentation Index

- **[Technical Analysis & Hardware Telemetry](docs/TECHNICAL_ANALYSIS.md)** — Detailed root-cause investigation, `\\.\ATKACPI` endpoints, AMD ADL2 SmartShift floor measurements, and fork architecture.
- **[Configuration & Usage Guide](docs/CONFIGURATION_AND_USAGE.md)** — Calibrated Windows `Eco (Adapter)` power plan setup, `config.json` keys, UI workflow, and known hardware limitations.
- **[Calibrated Silent Preset](presets/ghelper-silent-preset.json)** — Ready-to-use G-Helper `mode 2` settings + `powercfg` commands for `FA617NT`.
- **[Changelog](CHANGELOG.md)** — Version history and changes from upstream `seerge/g-helper`.

---

## Quick Configuration (`%AppData%\GHelper\config.json`)

| Key | Default | Description |
| :--- | :---: | :--- |
| `pd_guard_mode` | `1` | `0` = Disabled, `1` = Auto, `2` = Manual |
| `pd_default_limit` | `80` | Charge limit restored when exiting protected mode |
| `pd_min_limit` | `40` | ASUS firmware minimum hardware charge limit |
| `pd_margin_percent` | `5` | Margin kept below current battery percentage for passthrough |
| `pd_flap_threshold` | `2` | Cutouts required within `pd_window_sec` to trigger Auto mode |
| `pd_window_sec` | `10` | Sliding window (seconds) for cutout detection |
| `pd_debounce_ms` | `800` | Minimum interval (ms) between counted cutout events |
| `pd_startup_probe_sec` | `30` | Active `500ms` polling window at startup and sleep resume |
| `pd_disconnect_restore_sec` | `6` | Seconds on battery before Auto mode restores defaults |
| `pd_low_bat_pct` | `20` | Low-battery warning threshold |
| `pd_low_bat_repeat_min` | `5` | Repeat interval (minutes) for low-battery warning |
| `pd_disable_dgpu` | `1` | Automatically disables dGPU (`GPU Eco`) on PD charger cutout |
| `pd_restore_gpu` | `0` | `1` = re-enable dGPU on restore; `0` = keep Eco until changed |
| `pd_cpu_limit_watts` | `20` | `PPT_CPUB0` CPU cap reserving headroom for the Radeon 680M iGPU |
| `pd_min_watts` | `5` | Minimum APU/platform wattage floor during adaptive step-down |
| `pd_step_cooldown_ms` | `4000` | Cooldown window (ms) between consecutive adaptive step-downs |

---

## Build & Publish

Requires **.NET 10 SDK** on Windows x64:

```powershell
dotnet build app\GHelper.csproj -c Release -p:Platform=x64
dotnet publish app\GHelper.csproj -c Release -r win-x64 --no-self-contained -p:Platform=x64 -p:PublishSingleFile=true -o dist
```

Output binaries are generated in `dist\GHelper.exe` and `dist\GHelper.zip`.
