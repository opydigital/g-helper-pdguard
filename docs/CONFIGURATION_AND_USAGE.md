# Configuration & Usage Guide

## 1. Prerequisites

- **OS:** Windows 10 / 11 (x64)
- **Runtime:** [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- **PawnIO Driver (Required on AMD):** Checked automatically at startup on AMD APUs (`PawnIOInstaller`); supports 1-click silent install via `winget install --id namazso.PawnIO --exact --silent --accept-source-agreements --accept-package-agreements` or `PawnIO_setup.exe -install -silent`.
- **Permissions:** Administrator privileges (`app.manifest` sets `requireAdministrator`; when "Run on Startup" is checked, G-Helper schedules a `Highest` privilege logon task automatically).

---

## 2. Recommended Windows Power Plan Calibration (`Eco (Adapter)`)

For silent, Boost-free operation with full Radeon 680M iGPU clocks when **G-Helper PD Guard** switches to mode `2` (**Silent**), create an isolated power plan cloned from Balanced without altering default Windows **Balanced** (`381b4222-f694-41f0-9685-ff5bb260df2e`):

```powershell
# 1. Duplicate Balanced plan (note the returned GUID as <NEW_GUID>)
powercfg /duplicatescheme 381b4222-f694-41f0-9685-ff5bb260df2e

# 2. Rename plan
powercfg /changename <NEW_GUID> "Eco (Adapter)" "Boost-free low-inrush profile with unlocked iGPU for USB-C PD Barrel adapter"

# 3. Disable CPU Turbo Boost on AC and keep dynamic CPU min/max (5%..100%)
powercfg /setacvalueindex <NEW_GUID> SUB_PROCESSOR PROCTHROTTLEMIN 5
powercfg /setacvalueindex <NEW_GUID> SUB_PROCESSOR PROCTHROTTLEMAX 100
powercfg /setacvalueindex <NEW_GUID> SUB_PROCESSOR be337238-0d82-4146-a960-4f3749d470c7 0

# 4. Unlock Radeon 680M iGPU graphics performance + AMD Power Slider (Better Performance)
powercfg /setacvalueindex <NEW_GUID> e276e160-7cb0-43c6-b20b-73f5dce39954 a1662ab2-9d34-4e53-ba8b-2639b9e20857 3
powercfg /setacvalueindex <NEW_GUID> c763b4ec-0e50-4b6b-9bed-2b92a6ee884e 7ec1751b-60ed-4588-afb5-9819d3d77d90 2
```

Then link `scheme_2` in `%AppData%\GHelper\config.json` (see [`presets/ghelper-silent-preset.json`](../presets/ghelper-silent-preset.json)). Only G-Helper slot `2` (`Silent`) is customized — slots `0` (`Balanced`) and `1` (`Turbo`) remain untouched for the original `240W` charger.

---

## 3. PD Guard Modes (UI Panel & Tray Menu)

| Action | Behavior |
| :--- | :--- |
| **Auto** | Default mode. Watches for startup/resume drop cycles (`30s` at `500ms`) and continuous `2`-in-`10s` cutouts. Enforces **decimal-10%** battery passthrough (`100%→90%`, `91–99%→80%`, down to `40%`), switches to **Silent**, applies **PawnIO AMD SMU anti-spike current limits** (`STAPM`/`FAST`/`SLOW`, `VRM/SoC TDC/EDC`, `PowerSaving`), steps wattage down dynamically (`40 → 35 → 30 → 25 → 20 → 15 → 10 → 8 → 5W`) only if cutouts persist, disables **dGPU (`GPU Eco`)**, and auto-restores (`80%`) on native USB-C PD or sustained battery (`>= 6s`). |
| **Manual** | Immediately enters **decimal-10% passthrough**, switches to **Silent**, applies the same **PawnIO AMD SMU anti-spike limits** and adaptive wattage step-down (`40 → 5W`), disables the **dGPU (`GPU Eco`)**, and locks protection without auto-restoring on transient disconnects. Ideal when working or gaming on weak USB-C PD Barrel adapters. |
| **Disable** | Only stops PD Guard monitoring, clears temporary PawnIO SMU caps, and restores the active/Silent profile power limits — **without** switching performance mode to `Balanced` or changing your current GPU state (`Eco` or `Standard`), and without abruptly raising `BatteryLimit` back to `80%` on a Barrel adapter. |

All system/Fn (`Fn+F5` mode, `Fn+F2/F3` keyboard backlight, `Fn+F7/F8` display brightness, mic, touchpad, Fn-Lock, GPU mode) and PD Guard events surface via a unified **MyASUS-style OSD card** matching the app's slate-obsidian palette and `Segoe UI Variable Display` / `Text` typography — complete with a vertical accent pill, tinted icon badge, category eyebrow, and rounded live progress bar for brightness and keyboard backlight (`2.6s` quiet OSD for routine PD Guard updates; `4.0s` OSD + Windows warning balloon/sound for critical alerts like `<= 20%` battery or dGPU shutdown; disabled if `disable_osd = 1`).

### One-Time `100%` Charge Button

Clicking **`100%`** temporarily raises the charge target (`ChargingRate` registry + `BatteryLimit = 100`) and monitors completion every `5s` in the background even when the G-Helper window is closed. After a `15s` grace period, once Windows reports `100%` with `!Charging` sustained for `~10s`, it automatically restores your configured `charge_limit`. While `PD Guard` passthrough is active on Barrel, clicking `100%` is safely blocked with an alert to prevent immediate PD overcurrent trips.

---

## 4. `config.json` Options (`%AppData%\GHelper\config.json`)

All PD Guard settings live alongside standard G-Helper settings in `%AppData%\GHelper\config.json` (created with defaults automatically):

- `pd_guard_mode` (`1`): `0` = Disabled, `1` = Auto, `2` = Manual.
- `pd_default_limit` (`80`): Target charge limit restored on Auto exit (`40`–`90`).
- `pd_min_limit` (`40`): ASUS hardware minimum charge limit (`40`–`80`).
- `pd_margin_percent` (`5`): Buffer below battery SOC for safe `5%`-aligned passthrough.
- `pd_flap_threshold` (`2`) / `pd_window_sec` (`10`) / `pd_debounce_ms` (`800`): Cutout trigger sensitivity.
- `pd_startup_probe_sec` (`30`): Fast polling window (`500ms`) at startup and after sleep resume.
- `pd_disconnect_restore_sec` (`6`): Unplugged battery delay before Auto restore.
- `pd_low_bat_pct` (`20`) / `pd_low_bat_repeat_min` (`5`): Warning threshold and repeat timer when not on native USB-C PD.
- `pd_disable_dgpu` (`1`) / `pd_restore_gpu` (`0`): Controls automatic `GPU Eco` deactivation and whether to re-enable dGPU automatically on restore.
- `pd_cpu_limit_watts` (`20`): CPU PPT cap preserving headroom for the iGPU.
- `pd_min_watts` (`5`): Minimum APU/platform wattage floor during adaptive step-down (`5`–`40`).
- `pd_step_cooldown_ms` (`4000`): Minimum interval (`ms`) between consecutive wattage step-downs.
- `allow_upstream_updates` (`0`): Set `1` only if you want update checks against upstream `seerge/g-helper`.
- `services_disabled` (`1`): Fork default stops/disables conflicting ASUS background services (`ASUSOptimization`, etc., keeping `AsusPTPService` touchpad active) so G-Helper owns `Fn` hotkeys, OSDs, and battery charge limits. Click **Extra → Start** to set `0` if you temporarily need MyASUS.
- `services_skip` (`0`): Controlled by the **`Auto-Stop: ON/OFF`** toggle button in **Extra** (set `1` to disable automatic ASUS service suppression and watchdog completely).

---

## 5. Known Hardware Limitations

1. **ASUS `40%` Firmware Floor:** `0x00120057` (`BatteryLimit`) cannot be set below `40%`. If battery SOC drops to `<= 40%` on a Barrel PD adapter, charging cannot be paused by software — connect via the **native USB-C PD port** or the **original `240W` brick** to recharge.
2. **Proprietary `100W` Chargers (e.g., Huawei `HW-200500E02`):** Chargers that require proprietary protocols (Huawei SCP) for `100W` fall back to standard USB-C PD (`~65W`) with generic Barrel adapters.
3. **RX 7700S dGPU Over Barrel:** Because of the `68W` dGPU SmartShift firmware floor on Barrel, intensive 3D workloads on the dGPU require the **native USB-C PD port** or an **original DC adapter (`>= 150W`)**.

---

## 6. Troubleshooting Logs

Runtime logs are written to:

```text
%AppData%\GHelper\log.txt
```

Check entries prefixed with `PD Guard`, `BatteryLimit`, `GPUEco`, `Mode`, and `Power source`.
