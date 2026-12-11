# Configuration & Usage Guide

## 1. Prerequisites

- **OS:** Windows 10 / 11 (x64)
- **Runtime:** [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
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
| **Auto** | Default mode. Watches for startup/resume drop cycles (`30s` at `500ms`) and continuous `2`-in-`10s` cutouts. Enforces battery **passthrough**, steps platform wattage down (`40 → 35 → 25 → 20W`, CPU `20W`), disables **dGPU (`GPU Eco`)** with warning alert, tracks battery drift down to `40%`, and auto-restores (`80%`) on native USB-C PD or sustained battery (`>= 6s`). |
| **Manual** | Immediately enters **passthrough** mode, applies Silent mode (`40W / 20W`), disables the **dGPU (`GPU Eco`)**, and locks passthrough without auto-restoring on disconnect. Ideal when intentionally gaming/working long sessions on the Barrel PD adapter. |
| **Disable** | Stops PD Guard monitoring and notifications **without** raising `BatteryLimit` back to `80%`, preventing sudden fast-charge OCP trips while still plugged into a Barrel PD adapter. |
| **Restore** | Restores `pd_default_limit` (`80%`) and returns `Manual` mode to `Auto`. Use only when connected to the **native USB-C PD** port, the **original `240W` charger**, or on battery. |

---

## 4. `config.json` Options (`%AppData%\GHelper\config.json`)

All PD Guard settings live alongside standard G-Helper settings in `%AppData%\GHelper\config.json` (created with defaults automatically):

- `pd_guard_mode` (`1`): `0` = Disabled, `1` = Auto, `2` = Manual.
- `pd_default_limit` (`80`): Target charge limit restored on exit (`40`–`100`).
- `pd_min_limit` (`40`): ASUS hardware minimum charge limit (`40`–`80`).
- `pd_margin_percent` (`5`): Buffer below battery SOC for safe `5%`-aligned passthrough.
- `pd_flap_threshold` (`2`) / `pd_window_sec` (`10`) / `pd_debounce_ms` (`800`): Cutout trigger sensitivity.
- `pd_startup_probe_sec` (`30`): Fast polling window (`500ms`) at startup and after sleep resume.
- `pd_disconnect_restore_sec` (`6`): Unplugged battery delay before Auto restore.
- `pd_low_bat_pct` (`20`) / `pd_low_bat_repeat_min` (`5`): Warning threshold and repeat timer when not on native USB-C PD.
- `pd_disable_dgpu` (`1`) / `pd_restore_gpu` (`0`): Controls automatic `GPU Eco` deactivation and whether to re-enable dGPU automatically on restore.
- `pd_cpu_limit_watts` (`20`): CPU PPT cap preserving headroom for the iGPU.
- `allow_upstream_updates` (`0`): Set `1` only if you want update checks against upstream `seerge/g-helper`.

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
