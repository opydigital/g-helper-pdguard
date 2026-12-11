# Changelog

All notable changes in **G-Helper PD Guard** (`opydigital/g-helper-pdguard`), forked from [`seerge/g-helper`](https://github.com/seerge/g-helper) (`upstream-base`).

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
