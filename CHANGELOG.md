# Changelog

All notable changes in **G-Helper PD Guard** (`opydigital/g-helper-pdguard`), forked from [`seerge/g-helper`](https://github.com/seerge/g-helper) (`upstream-base`).

## [0.10a] � 2026-12-19

### Fixed
- **Display Brightness Preserved on Mode Change (pp/Mode/PowerNative.cs):** Each Windows power plan carries its own display brightness (e.g. Balanced = 100%). Switching performance mode now captures the current brightness before activating the plan and re-applies it right after (400ms and 1.5s), so brightness never jumps.

## [0.09a] — 2026-12-19

### Changed
- **OSD Polish:** Removed the colored vertical accent bar from all OSD cards and enlarged OSD typography (category, value, PD Guard title/subtitle).
- **Unified MyASUS-Style OSD Overlays (`app/Helpers/ToastForm.cs`, `app/UI/ControlHelper.cs`, `app/Overlay/HardwareOverlay.cs`):** Redesigned all system/Fn OSD notifications (`RunToast`) to match the PD Guard card aesthetic and MyASUS visual polish using shared `Segoe UI Variable Display` / `Text` fonts, slate-obsidian `#14161B` rounded cards with inner highlight, vertical left accent pill, tinted icon badge, color-coded category eyebrow, dynamic width/position measurement, immediate repaint on rapid keypresses, and rounded live progress bars for display brightness and keyboard backlight. Harmonized `HardwareOverlay` with rounded (`6px`) slate-obsidian surfaces and a subtle border while keeping monospace `Consolas` for tabular alignment.

## [0.08a] — 2026-12-19

### Changed
- **PD Guard `Disable` Preserves Active / Silent Profile (`app/Battery/PdAdapterGuard.cs`, `app/Settings.cs`):** Clicking **`Disable`** now only stops PD Guard monitoring, clears temporary PawnIO SMU caps, and restores the active/Silent profile power limits — **without** switching performance mode back to `Balanced` or altering the current GPU state (`Eco` or `Standard`). Updated the button tooltip and OSD alert text accordingly.

## [0.07a] — 2026-12-19

### Added
- **ASUS Services `Auto-Stop` Toggle in Extra (`app/Extra.Designer.cs`, `app/Extra.cs`):** Added a dedicated **`Auto-Stop: ON/OFF`** button inside the **Extra** window (keeping the main window uncluttered) to control the background watchdog that keeps conflicting ASUS services stopped by default.

### Changed
- **Stylish Colorful UI Typography & Palette (`app/UI/RForm.cs`, `app/UI/ControlHelper.cs`, `app/Settings.cs`, `app/Extra.cs`):** Updated dark theme surfaces to slate-obsidian (`#14161B`) matching the PD Guard OSD, introduced cached `Segoe UI Variable Display` / `Text` font upgrades (no GDI handle leaks), and color-coded section headers and status titles dynamically (Emerald, Sky Blue, Coral Red, Amber Gold, Soft Violet).

## [0.06a] — 2026-12-19

### Changed
- **ASUS Background Service Suppression by Default (`app/Helpers/AsusService.cs`, `app/Program.cs`):** Stops and disables conflicting ASUS services (`ASUSOptimization`, etc., preserving `AsusPTPService` touchpad) by default (`services_disabled = 1`) on startup, sleep resume, and via a `60s` watchdog, terminates lingering `AsusOptimizationStartupTask`/`AsusOSD` processes, re-initializes G-Helper's native `Fn` hotkey/OSD `InputDispatcher`, and re-applies `BatteryControl.AutoBattery()` so `ChargingRate` is never reset to `100%`. Users can still re-enable ASUS services via **Extra → Start** (`services_disabled = 0`) or set `services_skip = 1`.

## [0.05a] — 2026-12-17

### Added
- **PawnIO Driver Enforcement & 1-Click Auto-Installer (`app/Pawn/PawnIOInstaller.cs`):** Checks for the PawnIO driver at startup on AMD APUs, prompts for 1-click silent installation via `winget` (`namazso.PawnIO`) with official `PawnIO_setup.exe -install -silent` fallback, requires PawnIO before switching to `Auto`/`Manual`, and displays a clickable `Install PawnIO` link in the `PD Guard` header whenever missing.

## [0.04a] — 2026-12-17

### Changed
- **User-Friendly Two-Line PD Guard OSD (`app/Helpers/ToastForm.cs`, `app/Battery/PdAdapterGuard.cs`):** Replaced long truncated single-line `ToastForm` banners with a compact rounded card (`RunPdToast`) featuring a color-coded vector shield+bolt icon (`Amber`/`Red`/`Green`/`Blue`), crisp two-line title + subtitle (`2.6s` for routine steps, `4.0s` + tray balloon/sound only for critical warnings), eliminating redundant Windows notifications on routine steps.

## [0.03a] — 2026-12-16

### Added
- **PawnIO AMD SMU Anti-Spike Protection (`app/Pawn/RyzenSmu.cs`, `app/Mode/ModeControl.cs`):** Added MP1 mailbox opcodes `SetVrmCurrent` (`0x1A`), `SetVrmSocCurrent` (`0x1B`), `SetVrmMaxCurrent` (`0x1C`), `SetVrmSocMaxCurrent` (`0x1D`), `SetPowerSaving` (`0x12`), and `SetMaxPerformance` (`0x11`). Verified on Ryzen 7 7735HS (`SMU v1093.63.0`) with all statuses returning `OK`.
- **Adaptive Wattage Scaling Down to `5W`:** Expanded PD Guard step-down ladder to `[40, 35, 30, 25, 20, 15, 10, 8, 5]W` (`pd_min_watts = 5`) across both `Auto` and `Manual` modes, locking on the lowest stable wattage without oscillating upward and synchronizing `ModeControl.WaitForApply()` so `AutoPower()` / Ryzen SMU never overwrite active caps.

### Changed
- **Decimal-10% Battery Passthrough Rule:** Updated `ComputePassthroughLimit()` to keep `BatteryLimit` strictly one `10%` decade below current charge (`100% → 90%`, `91–99% → 80%`, `80–89% → 70%`, down to the `40%` firmware floor).
- **Unified `Manual` & `Auto` Power Control:** Consolidated `Manual` boot initialization (`Init()`) and `Auto` triggers onto `ActivateProtectionStep()` so both modes apply identical EC + PawnIO anti-spike protection from Step 0.

### Fixed
- **One-Time `100%` Charge Button (`BatteryControl.cs`, `HardwareControl.cs`, `Settings.cs`):** Synced `ChargingRate` registry on activation, blocked unsafe `100%` charging while PD Guard passthrough is active on Barrel, replaced premature `> 99%` cancellation with a background `5s` completion monitor (`15s` grace + two consecutive `!Charging` readings at `100%`), and added `100% (1x -> limit%)` title feedback.

## [0.02a] — 2026-12-13

### Changed
- **Simplified `PD Guard` Panel (`Auto` | `Manual` | `Disable`):** Removed the redundant **Restore** button from the settings panel and tray submenu (`Disable` now stops protection and switches performance mode to **Balanced** while preserving the current GPU Eco/Standard state).
- **Silent Default Power Profile:** Initial `Auto` / `Manual` PD Guard activation uses **Silent** mode's standard configured power limits instead of applying an extra step-0 platform cap; secondary wattage step-down (`35 → 25 → 20W`) only runs if cutouts persist.

### Fixed
- **Battery Charge Limit Persistence (`90% → 100%` overrun):** Re-applies `SetBatteryChargeLimit()` when exiting `chargeFull` (`UnSetBatteryLimitFull`), syncs Windows `ChargingRate` registry on every limit update, initializes `sliderBattery.Value` from `charge_limit` before wiring events, and prevents `100%` slider drags from overwriting `pd_default_limit`.
- **Visual Mode Persistence & Color Profiles:** Persisted `force_visual` across launches so dismissed HDR/internal-screen-off overlays stay dismissed after sensor updates, added recursive `.icm` scanning + flat extraction in `ColorProfileHelper`, fixed `tableVisual` column count when only 1 gamut exists, deduplicated install click handlers, and fixed enum unboxing in `ComboGamut_SelectedValueChanged`.

## [0.01a] — 2026-12-11

### Added
- **Native `PdAdapterGuard` Engine (`app/Battery/PdAdapterGuard.cs`):**
  - Automatic detection of Barrel Power Jack cutouts (`2` cutouts within `10s`, `800ms` debounce) using bitwise `ChargerMode` decoding matching EC flags.
  - `30s` (`500ms`) active startup and post-resume drop-cycle probe to catch boot-time cutouts.
  - Automatic battery **passthrough** (`BatteryLimit` `5%` below current charge, dynamically tracking downward drift down to the `40%` ASUS firmware floor).
  - Adaptive Silent step-down limits (`40 → 35 → 25 → 20W` platform, `20W` CPU `PPT_CPUB0`).
  - Automatic **dGPU deactivation (`GPU Eco`)** with user alert when PD cutouts trigger `Auto` mode or when enabling/starting in `Manual` mode.
  - Low-battery warning (`<= 20%`, configurable repeat interval) with sound, tray balloon, and red UI indicator advising native USB-C or original brick charging.
  - Auto-restore on native USB-C PD or sustained battery disconnect (`>= 6s`) in `Auto` mode.
- **Minimalist UI & Tray Controls (`SettingsForm`, `ShieldIconFactory.cs`):**
  - New `PD Guard` control row (`Auto`, `Manual`, `Disable`, `Restore`) and synchronized tray context submenu.
  - Removed **Donate** button and balanced footer layout (`Updates` | `Quit`).
  - Window title updated to `G-Helper PD Guard — <Model>` and fixed battery title label clipping (`AutoSize = true`).
  - Custom anti-aliased **shield + lightning bolt** tray icon reflecting active G-Helper performance mode and PD Guard state.
- **Documentation & Preset:**
  - Added full English technical analysis (`docs/TECHNICAL_ANALYSIS.md`), configuration guide (`docs/CONFIGURATION_AND_USAGE.md`), and calibrated `Silent` preset (`presets/ghelper-silent-preset.json`).

### Changed / Fixed
- Embedded `requireAdministrator` execution level in `app/app.manifest`.
- Suppressed upstream `seerge/g-helper` update nags unless `allow_upstream_updates = 1`.
- Moved `PdAdapterGuard.Init()` after `settingsForm.Handle` creation in `app/Program.cs` so startup `Manual` mode can safely invoke `SetGPUEco(1)`.
- Restored display refresh-rate handling by calling `ScreenControl.AutoScreen()` when Barrel stabilizes in `OnPowerSettled`.
