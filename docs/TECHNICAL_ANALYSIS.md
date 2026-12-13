# Technical Analysis — USB-C PD on ASUS Barrel Power Jack

This document records the live electrical, ACPI, WMI, and AMD SmartShift findings gathered on an **ASUS TUF Gaming A16 Advantage Edition (`FA617NT`)** (Ryzen 7 7735HS + Radeon 680M iGPU + Radeon RX 7700S dGPU) that drove the architecture of **G-Helper PD Guard**.

---

## 1. Power Path Comparison: Native USB-C PD vs. Barrel Adapter

| Power Path | `ChargerMode` (`0x0012006C`) | EC Input Current Control | Live Behavior Under `100W` PD Load |
| :--- | :---: | :--- | :--- |
| **Native USB-C PD Port** | `2` / `18` (`0x12`, Barrel bit `0` clear) | `UCM-UCSI` programs exact `InputCurrentLimit` / DPM into charger IC | Under `21.6W` CPU load, the EC smoothly throttles battery charging from **`29.6W → 16.0W`** with zero dropouts |
| **Barrel Jack via `20V` PD Trigger** | `1` / `3` (`(src & 1) != 0`, Barrel bit `0` set) | EC assumes a `240W` original DC brick and unlocks full fast-charge inrush | Any simultaneous battery charge + CPU Boost spike + dGPU load exceeds `100W` (`~5A @ 20V`), tripping charger/adapter OCP in an `Offline ↔ Online` loop |

### Bitwise `ChargerMode` Decoding

Live captures on `FA617NT` showed that native USB-C PD negotiates additional high status bits (observed value **`18` = `0x12` = `0x10 | 0x02`**). Checking exact equality `src == 2` therefore fails on some USB-C PD states. Matching upstream G-Helper's `Program.ReadPowerSource()`:

- **Barrel active:** `src > 0 && (src & 0x01) != 0` (`ChargerBarrel = 1`)
- **Native USB-C PD active:** `src > 0 && (src & 0x01) == 0` (no Barrel bit set)
- **Battery:** `src <= 0`

---

## 2. Verified `\\.\ATKACPI` Control Endpoints (`0x0022240C`)

All endpoints below were verified directly via native `\\.\ATKACPI` `DeviceIoControl` (`IOCTL = 0x0022240C`, `DSTS = 0x53545344`, `DEVS = 0x53564544`):

| Device ID | Meaning | Values / Observed Behavior |
| :--- | :--- | :--- |
| `0x0012006C` | `ChargerMode` | Bitmask: `0` = Battery, `(v & 1) != 0` = Barrel, `v > 0 && (v & 1) == 0` = Native USB-C PD |
| `0x00120057` | `BatteryLimit` | Hardware charge stop threshold **`40`–`100`** (`40%` hard firmware floor) |
| `0x00120075` | `PerformanceMode` | `0` = Balanced, `1` = Turbo, `2` = Silent *(Note: WMI `AsusAtkWmi_WMNB` threw `"Generic failure"`, whereas direct `\\.\ATKACPI` succeeded reliably)* |
| `0x001200A0` | `PPT_APUA0` | Slow boost platform limit (`sPPT`, W) |
| `0x001200A3` | `PPT_APUA3` | Sustained platform limit (`SPL`, W) |
| `0x001200B0` | `PPT_CPUB0` | CPU package limit (`W`) |
| `0x001200B1` | `PPT_CPUB1` | Total platform SmartShift limit (`W`) |
| `0x001200C1` | `PPT_APUC1` | Fast boost platform limit (`fPPT`, W) |
| `0x00090020` | `GPUEcoROG` | `1` = GPU Eco (`dGPU` powered off, iGPU only), `0` = Standard (`dGPU` enabled) |

---

## 3. Why the RX 7700S Trips `100W` PD Chargers on the Barrel Jack

Direct queries against AMD's driver library (`atiadlxx.dll`) exposed the hardware constraint preventing safe dGPU 3D workloads over a `100W` Barrel adapter:

1. **Locked Mobile VBIOS Overdrive:** `ADL2_Overdrive_Caps` returns **`rc = -8`** on both the Radeon 680M and RX 7700S, blocking direct power-limit or clock reductions via AMD ADL.
2. **Immutable EC SmartShift Floor on Barrel:** Telemetry from `ADL2_New_QueryPMLogData_Get` sensors (`S[47] = SSTotal`, `S[48] = SSAPU`, `S[49] = SSdGPU`) established a hard floor whenever Barrel AC is present:

| Mode / ACPI Override on Barrel | `SSTotal` (`S[47]`) | `SSAPU` (`S[48]`) | `SSdGPU` (`S[49]`) |
| :--- | :---: | :---: | :---: |
| **Turbo (`0x00120075 = 1`)** | `107 W` | `33 W` | **`74 W`** |
| **Balanced / Silent (`0x00120075 = 0` or `2`)** | **`99 W`** | `30 W` | **`68 W`** |
| **Custom ACPI PPT (`A0/A3/B0/B1/C1`) + Fan Curves (`0x00110024/25`)** | **`99 W`** | `30 W` | **`68 W`** |

With **`68 W`** allocated to the RX 7700S on Barrel, any heavy 3D scene yields `68 W (dGPU) + ~20 W (CPU) + ~18 W (panel/board/VRM) >= 106 W`, exceeding the `100W` USB-C PD envelope and shutting down the adapter. Disabling the dGPU (`GPU Eco = 1`) upon PD cutout detection is therefore mandatory.

---

## 4. Calibrated Zero-Cutout APU Profile (`GPU Eco = 1`, Passthrough)

| Configuration Tested on Barrel (`GPU Eco = 1`, Passthrough) | Result |
| :--- | :--- |
| CPU Turbo Boost = *Efficient Enabled* (`4`), `45 W` platform | Failed — `9` cutouts in `12 s` from transient Boost current spikes |
| **`Boost = OFF` (`0`), `40 W` platform / `20 W` CPU, Windows Plan `Eco (Adapter)`** (`Graphics = Max Perf`, `AMD Power Slider = Better Perf`) | **Passed — `0` cutouts (`WMI event 87 = 0`) over `37+` min continuous + combined CPU/iGPU load (`28.4 W` RAPL PKG)** |

---

## 5. Fork Architecture

| Component | File | Responsibility |
| :--- | :--- | :--- |
| **PD Guard Engine** | [`app/Battery/PdAdapterGuard.cs`](../app/Battery/PdAdapterGuard.cs) | Tracks `Offline ↔ Online` cutouts (`2` in `10s`, `800ms` debounce), `30s` startup/resume probe, `Auto`/`Manual`/`Off` state machine, continuous passthrough step-down, `dGPU` Eco cutoff, `<= 20%` alerts, and `Auto` restore |
| **Dynamic Tray Icon** | [`app/UI/ShieldIconFactory.cs`](../app/UI/ShieldIconFactory.cs) | Renders anti-aliased `32×32` ARGB shield + lightning bolt `Icon` and UI title glyph with proper GDI handle cleanup (`DestroyIcon`) |
| **Startup & Power Settling** | [`app/Program.cs`](../app/Program.cs) | Initializes `PdAdapterGuard` after `settingsForm.Handle` creation; preserves passthrough in `OnPowerSettled` while calling `ScreenControl.AutoScreen()` to restore `165Hz` refresh rate |
| **Battery Coordination** | [`app/Battery/BatteryControl.cs`](../app/Battery/BatteryControl.cs) | Prevents `AutoBattery()` from overwriting passthrough limits while protected; re-applies `BatteryLimit` on `UnSetBatteryLimitFull()` and syncs `ChargingRate` |
| **Visual Mode Persistence** | [`app/Display/VisualControl.cs`](../app/Display/VisualControl.cs), [`app/Display/ColorProfileHelper.cs`](../app/Display/ColorProfileHelper.cs) | Persists `force_visual` overlay dismissal, scans `.icm` profiles recursively, and flattens nested archive extraction |
| **Minimalist UI & Menu** | [`app/Settings.Designer.cs`](../app/Settings.Designer.cs), [`app/Settings.cs`](../app/Settings.cs) | Removes Donate and Restore buttons, adds 3-button `PD Guard` panel (`Auto` / `Manual` / `Disable`) and tray submenu, switches to Balanced preserving GPU state on Disable, sets `G-Helper PD Guard` title |
| **Fork Isolation & Admin** | [`app/app.manifest`](../app/app.manifest), [`app/AutoUpdate/AutoUpdateControl.cs`](../app/AutoUpdate/AutoUpdateControl.cs) | Requests `requireAdministrator` and suppresses upstream `seerge/g-helper` update prompts by default |
