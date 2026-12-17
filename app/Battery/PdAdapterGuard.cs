using GHelper.Helpers;
using GHelper.Mode;
using GHelper.Pawn;
using System.Media;

namespace GHelper.Battery
{
    public enum PdGuardMode
    {
        Off = 0,
        Auto = 1,
        Manual = 2
    }

    public static class PdAdapterGuard
    {
        private static readonly int[] DefaultStepWatts = [40, 35, 30, 25, 20, 15, 10, 8, 5];
        private static readonly List<long> FlapTimesMs = new();

        private static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);
        private static readonly Color AccentRed = Color.FromArgb(220, 38, 38);
        private static readonly Color AccentGreen = Color.FromArgb(34, 197, 94);
        private static readonly Color AccentBlue = Color.FromArgb(59, 130, 246);

        private static System.Windows.Forms.Timer? _pollTimer;

        private static bool _initialized;
        private static long _lastFlapMs;
        private static long _lastStepMs;
        private static long _lastLimitAdjustMs;
        private static long _disconnectSinceMs;
        private static long _probeUntilMs;
        private static long _barrelCheckAtMs;
        private static long _verifyAtMs;
        private static long _lastLowBatAlertMs;
        private static long _lastMinWattsWarnMs;

        private static bool _sawBarrelInProbe;
        private static bool _sawOfflineInProbe;
        private static bool _pendingBarrelCheck;
        private static bool _verifyPending;
        private static bool _disabledGpuByGuard;
        private static bool _floor40Warned;
        private static bool _lastOnline;
        private static int _lastChargerSrc;
        private static int _stepIndex;

        public static PdGuardMode Mode
        {
            get
            {
                int raw = AppConfig.Get("pd_guard_mode", -1);
                if (raw >= 0 && raw <= 2) return (PdGuardMode)raw;
                return AppConfig.Get("pd_guard", 1) != 0 ? PdGuardMode.Auto : PdGuardMode.Off;
            }
        }

        public static bool IsEnabled
        {
            get => Mode != PdGuardMode.Off;
            set => SetMode(value ? PdGuardMode.Auto : PdGuardMode.Off);
        }

        public static int DefaultLimit => Math.Clamp(AppConfig.Get("pd_default_limit", 80), 40, 90);
        public static int MinLimit => Math.Clamp(AppConfig.Get("pd_min_limit", 40), 40, 80);
        public static int MarginPercent => Math.Clamp(AppConfig.Get("pd_margin_percent", 5), 1, 15);
        public static int LowBatteryAlertPercent => Math.Clamp(AppConfig.Get("pd_low_bat_pct", 20), 5, 50);
        public static int LowBatteryRepeatMinutes => Math.Clamp(AppConfig.Get("pd_low_bat_repeat_min", 5), 1, 60);
        public static int StartupProbeSeconds => Math.Clamp(AppConfig.Get("pd_startup_probe_sec", 30), 0, 120);
        public static int WindowSeconds => Math.Clamp(AppConfig.Get("pd_window_sec", 10), 2, 60);
        public static int FlapThreshold => Math.Clamp(AppConfig.Get("pd_flap_threshold", 2), 1, 10);
        public static int DebounceMs => Math.Clamp(AppConfig.Get("pd_debounce_ms", 800), 100, 5000);
        public static int DisconnectRestoreSeconds => Math.Clamp(AppConfig.Get("pd_disconnect_restore_sec", 6), 2, 60);
        public static bool DisableDgpuOnCut => AppConfig.Get("pd_disable_dgpu", 1) != 0;
        public static bool RestoreGpuOnExit => AppConfig.Get("pd_restore_gpu", 0) != 0;
        public static int CpuLimitWatts => Math.Clamp(AppConfig.Get("pd_cpu_limit_watts", 20), 5, 80);
        public static int MinPowerWatts => Math.Clamp(AppConfig.Get("pd_min_watts", AsusACPI.MinTotal), AsusACPI.MinTotal, 40);
        public static int StepCooldownMs => Math.Clamp(AppConfig.Get("pd_step_cooldown_ms", 4000), 1500, 30000);

        public static bool IsProtected { get; private set; }
        public static bool IsPowerCapped => IsProtected;
        public static int ActivePowerCapWatts => CurrentStepWatts;
        public static int ActiveCpuCapWatts => Math.Min(CpuLimitWatts, CurrentStepWatts);
        public static bool IsLowBatteryAlert { get; private set; }
        public static bool IsBootProbeActive { get; private set; }
        public static int AppliedLimit { get; private set; } = 80;
        public static int CurrentStepWatts { get; private set; } = GetStepWatts(0);

        public static bool IsOnBarrel() => IsBarrelSource(ReadChargerSource());

        public static void NotifyFullChargeBlocked()
        {
            ShowAlert(
                warn: true,
                "100% Charge Blocked",
                "PD Guard active on Power Jack",
                AccentRed,
                "100% charge blocked while PD Guard passthrough is active on Power Jack. Connect native USB-C or original charger.");
        }

        private static int GetStepWatts(int stepIdx) =>
            stepIdx <= 0
                ? Math.Clamp(AppConfig.Get("limit_total_2", 40), AsusACPI.MinTotal, 150)
                : Math.Max(MinPowerWatts, DefaultStepWatts[Math.Clamp(stepIdx, 0, DefaultStepWatts.Length - 1)]);

        public static void SetMode(PdGuardMode mode)
        {
            RunOnUi(() =>
            {
                if (mode != PdGuardMode.Off && !PawnIOInstaller.IsReady())
                {
                    ShowAlert(
                        warn: true,
                        "PawnIO Driver Required",
                        "Install PawnIO to enable PD Guard",
                        AccentRed,
                        "PD Guard blocked mode change because the PawnIO driver is not installed.");
                    RefreshUi();
                    _ = PawnIOInstaller.PromptAndInstallAsync().ContinueWith(t =>
                    {
                        if (t.Status == TaskStatus.RanToCompletion && t.Result)
                            SetMode(mode);
                    });
                    return;
                }

                PdGuardMode prev = Mode;
                AppConfig.Set("pd_guard_mode", (int)mode);
                AppConfig.Set("pd_guard", mode == PdGuardMode.Off ? 0 : 1);
                Logger.WriteLine($"PD Guard mode: {prev} -> {mode}");

                if (mode == PdGuardMode.Off)
                {
                    bool wasProtected = IsProtected;
                    // Switch to Balanced mode while preserving the user's current GPU state
                    IsBootProbeActive = false;
                    IsProtected = false;
                    IsLowBatteryAlert = false;
                    _disabledGpuByGuard = false;
                    _floor40Warned = false;
                    _stepIndex = 0;
                    CurrentStepWatts = GetStepWatts(0);
                    _verifyPending = false;
                    _pendingBarrelCheck = false;
                    _disconnectSinceMs = 0;
                    _lastLowBatAlertMs = 0;
                    _lastMinWattsWarnMs = 0;
                    FlapTimesMs.Clear();
                    if (Modes.GetCurrent() != AsusACPI.PerformanceBalanced)
                        Program.modeControl.SetPerformanceMode(AsusACPI.PerformanceBalanced);
                    if (wasProtected)
                        _ = Task.Run(() =>
                        {
                            Program.modeControl.WaitForApply();
                            Program.modeControl.ClearPdGuardSmu();
                            Program.modeControl.AutoPower();
                        });
                    RefreshUi();
                    SyncTimerInterval();
                    if (prev != PdGuardMode.Off)
                        ShowAlert(
                            warn: false,
                            "PD Guard Disabled",
                            "Balanced mode · GPU state preserved",
                            AccentBlue,
                            "PD Guard disabled; Balanced mode active with GPU state preserved.");
                    return;
                }

                if (mode == PdGuardMode.Manual)
                {
                    IsBootProbeActive = false;
                    _lastMinWattsWarnMs = 0;
                    ActivateProtectionStep(0, Environment.TickCount64, PdGuardMode.Manual);
                    CheckLowBatteryAlert();
                    SyncTimerInterval();
                    return;
                }

                // PdGuardMode.Auto
                if (prev == PdGuardMode.Off)
                {
                    var ps = SystemInformation.PowerStatus;
                    _lastOnline = ps.PowerLineStatus == PowerLineStatus.Online;
                    _lastChargerSrc = ReadChargerSource();
                    FlapTimesMs.Clear();
                }

                CheckLowBatteryAlert();
                RefreshUi();
                SyncTimerInterval();
                if (prev == PdGuardMode.Off)
                    ShowAlert(
                        warn: false,
                        "PD Guard Auto",
                        "Monitoring Power Jack",
                        AccentGreen,
                        "PD Guard Auto enabled; monitoring Power Jack cutouts.");
            });
        }

        public static void Init()
        {
            if (_initialized) return;
            _initialized = true;

            int cfgLim = AppConfig.Get("charge_limit", 80);
            AppliedLimit = (cfgLim >= 40 && cfgLim <= 100) ? cfgLim : DefaultLimit;

            if (AppConfig.Get("pd_default_limit", -1) < 0 && cfgLim >= 60 && cfgLim <= 90)
                AppConfig.Set("pd_default_limit", cfgLim);

            var ps = SystemInformation.PowerStatus;
            _lastOnline = ps.PowerLineStatus == PowerLineStatus.Online;
            _lastChargerSrc = ReadChargerSource();

            _pollTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _pollTimer.Tick += (_, _) => OnTick();

            PdGuardMode mode = Mode;
            if (mode == PdGuardMode.Manual)
            {
                ActivateProtectionStep(0, Environment.TickCount64, PdGuardMode.Manual, silentAlert: true);
                CheckLowBatteryAlert();
            }
            else if (mode == PdGuardMode.Auto && StartupProbeSeconds > 0)
            {
                StartProbe("startup");
            }
            else if (mode == PdGuardMode.Auto)
            {
                CheckLowBatteryAlert();
            }

            _pollTimer.Start();
            SyncTimerInterval();
            RefreshUi();

            Logger.WriteLine(
                $"PdAdapterGuard initialized (mode={mode}, probe={StartupProbeSeconds}s, " +
                $"src={_lastChargerSrc}, bat={GetBatteryPercent(ps)}%, limit={AppliedLimit}%)");
        }

        public static void Dispose()
        {
            try
            {
                if (_pollTimer is not null)
                {
                    _pollTimer.Stop();
                    _pollTimer.Dispose();
                    _pollTimer = null;
                }
            }
            catch { }
        }

        public static void OnPowerChange()
        {
            RunOnUi(() =>
            {
                if (!IsEnabled) return;

                long now = Environment.TickCount64;
                var ps = SystemInformation.PowerStatus;
                bool online = ps.PowerLineStatus == PowerLineStatus.Online;
                if (_lastOnline && !online)
                {
                    AddFlap(now);
                }
                _lastOnline = online;

                int src = ReadChargerSource();
                if (src != _lastChargerSrc)
                {
                    _lastChargerSrc = src;
                }

                if (Mode == PdGuardMode.Auto || IsProtected)
                {
                    if (Mode == PdGuardMode.Auto) CheckStartupDropCycle(now);

                    PruneFlaps(now);
                    if (FlapTimesMs.Count >= FlapThreshold)
                    {
                        HandleThresholdReached(now);
                    }
                }

                CheckLowBatteryAlert(now);
                SyncTimerInterval();
            });
        }

        public static void OnResume()
        {
            RunOnUi(() =>
            {
                FlapTimesMs.Clear();
                _disconnectSinceMs = 0;
                _pendingBarrelCheck = false;

                var ps = SystemInformation.PowerStatus;
                _lastOnline = ps.PowerLineStatus == PowerLineStatus.Online;
                _lastChargerSrc = ReadChargerSource();

                if (Mode == PdGuardMode.Auto && StartupProbeSeconds > 0)
                {
                    StartProbe("resume");
                }
                else if (IsEnabled)
                {
                    CheckLowBatteryAlert();
                }

                SyncTimerInterval();
            });
        }

        public static void ForceProtect()
        {
            SetMode(PdGuardMode.Manual);
        }

        public static void OnUserBatterySliderChanged(int newLimit)
        {
            if (IsProtected) return;
            if (newLimit >= 60 && newLimit <= 90)
            {
                AppConfig.Set("pd_default_limit", newLimit);
            }
            AppliedLimit = newLimit;
        }

        private static void OnTick()
        {
            PdGuardMode mode = Mode;
            if (mode == PdGuardMode.Off)
            {
                SyncTimerInterval();
                return;
            }

            long now = Environment.TickCount64;
            if (mode == PdGuardMode.Auto || IsProtected)
            {
                if (mode == PdGuardMode.Auto) CheckStartupDropCycle(now);
                PruneFlaps(now);

                if (FlapTimesMs.Count >= FlapThreshold)
                {
                    HandleThresholdReached(now);
                }
                else if (_pendingBarrelCheck && now >= _barrelCheckAtMs)
                {
                    _pendingBarrelCheck = false;
                    HandleThresholdReached(now);
                }
            }

            CheckLowBatteryAlert(now);

            if (!IsProtected)
            {
                SyncTimerInterval();
                return;
            }

            var ps = SystemInformation.PowerStatus;
            int pct = GetBatteryPercent(ps);
            bool charging = (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0;
            int src = ReadChargerSource();

            if (_verifyPending && now >= _verifyAtMs)
            {
                _verifyPending = false;
                if (charging && pct > MinLimit)
                {
                    Logger.WriteLine("PD Guard: reapplying passthrough limit after external change.");
                    int limit = ComputePassthroughLimit(pct);
                    ApplyChargeLimitAndStepWatts(limit, GetStepWatts(_stepIndex));
                }
            }

            // Continuous passthrough maintenance while on Barrel adapter (both Auto & Manual modes)
            if (IsBarrelSource(src))
            {
                if (pct <= MinLimit)
                {
                    if (!_floor40Warned)
                    {
                        _floor40Warned = true;
                        ShowAlert(
                            warn: true,
                            $"Battery Floor ({pct}%)",
                            "Use native USB-C or original charger",
                            AccentRed,
                            $"Battery at {pct}% (ASUS {MinLimit}% firmware floor). Charge via native USB-C or original Power Jack adapter.");
                    }
                }
                else
                {
                    _floor40Warned = false;
                    int desired = ComputePassthroughLimit(pct);
                    bool cooldownOk = (_lastLimitAdjustMs == 0) || ((now - _lastLimitAdjustMs) >= 5000);
                    if (desired < AppliedLimit || (charging && cooldownOk && AppliedLimit > MinLimit))
                    {
                        int target = (desired < AppliedLimit) ? desired : Math.Max(MinLimit, AppliedLimit - 10);
                        if (target < AppliedLimit)
                        {
                            _lastLimitAdjustMs = now;
                            ApplyChargeLimitAndStepWatts(target, CurrentStepWatts);
                            ShowAlert(
                                warn: false,
                                $"Passthrough · {target}%",
                                $"Battery at {pct}%",
                                AccentAmber,
                                $"Passthrough limit lowered to {target}% (battery at {pct}%).");
                        }
                    }
                }
            }

            // Auto-restore only runs in Auto mode (Manual mode keeps passthrough + GPU Eco until disabled)
            if (mode == PdGuardMode.Auto)
            {
                if (IsUsbCSource(src))
                {
                    RestoreDefaults("Native USB-C PD detected");
                }
                else if (src == 0)
                {
                    if (_disconnectSinceMs == 0)
                        _disconnectSinceMs = now;
                    else if ((now - _disconnectSinceMs) >= DisconnectRestoreSeconds * 1000L)
                        RestoreDefaults($"Unplugged on battery for {DisconnectRestoreSeconds}s");
                }
                else
                {
                    _disconnectSinceMs = 0;
                }
            }

            SyncTimerInterval();
        }

        private static void StartProbe(string reason)
        {
            long now = Environment.TickCount64;
            var ps = SystemInformation.PowerStatus;
            bool online = ps.PowerLineStatus == PowerLineStatus.Online;
            int src = ReadChargerSource();

            IsBootProbeActive = true;
            _probeUntilMs = now + StartupProbeSeconds * 1000L;
            _sawBarrelInProbe = IsBarrelSource(src) && online;
            _sawOfflineInProbe = !online || src <= 0;

            Logger.WriteLine(
                $"PD Guard probe ({reason}) active for {StartupProbeSeconds}s " +
                $"(src={src}, bat={GetBatteryPercent(ps)}%, online={online}).");
            RefreshUi();
        }

        private static void CheckStartupDropCycle(long now)
        {
            if (!IsBootProbeActive) return;

            if (now >= _probeUntilMs)
            {
                IsBootProbeActive = false;
                Logger.WriteLine($"PD Guard startup probe ({StartupProbeSeconds}s) completed cleanly.");
                RefreshUi();
                return;
            }

            var ps = SystemInformation.PowerStatus;
            bool online = ps.PowerLineStatus == PowerLineStatus.Online;
            int src = ReadChargerSource();

            if (_lastOnline && !online)
            {
                AddFlap(now);
            }
            _lastOnline = online;
            _lastChargerSrc = src;

            if (IsBarrelSource(src) && online)
                _sawBarrelInProbe = true;
            if (!online || src <= 0)
                _sawOfflineInProbe = true;

            if (!IsProtected && _sawBarrelInProbe && _sawOfflineInProbe && IsBarrelSource(src) && online)
            {
                IsBootProbeActive = false;
                Logger.WriteLine($"PD Guard WARN: startup drop cycle detected on Power Jack (src={src}, bat={GetBatteryPercent(ps)}%).");
                ActivateProtectionStep(0, now, PdGuardMode.Auto);
            }
        }

        private static void HandleThresholdReached(long now)
        {
            int src = ReadChargerSource();
            if (src == 0)
            {
                if (!_pendingBarrelCheck)
                {
                    _pendingBarrelCheck = true;
                    _barrelCheckAtMs = now + 1500;
                }
                return;
            }

            _pendingBarrelCheck = false;

            if (IsUsbCSource(src))
            {
                Logger.WriteLine($"PD Guard: cutouts ignored because active power source is native USB-C PD (src={src}).");
                FlapTimesMs.Clear();
                RefreshUi();
                return;
            }

            if (!IsBarrelSource(src))
            {
                FlapTimesMs.Clear();
                RefreshUi();
                return;
            }

            if (!IsProtected)
            {
                Logger.WriteLine($"PD Guard: {FlapTimesMs.Count} cutouts in {WindowSeconds}s on Power Jack (src={src}). Activating protection.");
                IsBootProbeActive = false;
                ActivateProtectionStep(0, now, PdGuardMode.Auto);
            }
            else if ((now - _lastStepMs) >= StepCooldownMs)
            {
                int nextStep = _stepIndex + 1;
                while (nextStep < DefaultStepWatts.Length && GetStepWatts(nextStep) >= CurrentStepWatts)
                {
                    nextStep++;
                }

                if (CurrentStepWatts <= MinPowerWatts || nextStep >= DefaultStepWatts.Length)
                {
                    _lastStepMs = now;
                    FlapTimesMs.Clear();
                    ApplyStepWattsOnly(CurrentStepWatts);
                    if (_lastMinWattsWarnMs == 0 || (now - _lastMinWattsWarnMs) >= 60_000L)
                    {
                        _lastMinWattsWarnMs = now;
                        ShowAlert(
                            warn: true,
                            $"PD Guard · Min ({CurrentStepWatts}W)",
                            "Use native USB-C or stronger charger",
                            AccentRed,
                            $"PD Guard at minimum APU power ({CurrentStepWatts}W) and cutouts persist! Use native USB-C PD or a stronger charger.");
                    }
                    return;
                }

                ActivateProtectionStep(nextStep, now, Mode);
            }
        }

        private static bool EnsureDgpuDisabled(bool forceDisable)
        {
            if (!forceDisable && !DisableDgpuOnCut) return false;

            int ecoNow = Program.acpi?.DeviceGet(AsusACPI.GPUEco) ?? -1;
            int cfgGpu = AppConfig.Get("gpu_mode");
            bool gpuAuto = AppConfig.Is("gpu_auto");

            if (ecoNow == 0 || (forceDisable && cfgGpu != AsusACPI.GPUModeEco))
            {
                AppConfig.Set("gpu_auto", 0);
                AppConfig.Set("gpu_mode", AsusACPI.GPUModeEco);
                Program.gpuControl?.SetGPUEco(1);
                _disabledGpuByGuard = true;
                Logger.WriteLine($"PD Guard: dGPU disabled (GPUEco: {ecoNow} -> 1 | force={forceDisable}).");
                return true;
            }

            if (cfgGpu != AsusACPI.GPUModeEco || gpuAuto)
            {
                AppConfig.Set("gpu_auto", 0);
                AppConfig.Set("gpu_mode", AsusACPI.GPUModeEco);
                Program.settingsForm?.VisualiseGPUMode(AsusACPI.GPUModeEco);
            }

            return false;
        }

        private static void ActivateProtectionStep(int stepIdx, long now, PdGuardMode triggerMode, bool silentAlert = false)
        {
            _stepIndex = Math.Clamp(stepIdx, 0, DefaultStepWatts.Length - 1);
            int platW = GetStepWatts(_stepIndex);
            int pct = GetBatteryPercent(SystemInformation.PowerStatus);
            int limit = ComputePassthroughLimit(pct);

            IsProtected = true;
            AppliedLimit = limit;
            CurrentStepWatts = platW;
            _lastStepMs = now;
            _verifyPending = true;
            _verifyAtMs = now + 3500;
            _disconnectSinceMs = 0;
            _pendingBarrelCheck = false;
            FlapTimesMs.Clear();

            BatteryControl.SetBatteryChargeLimit(limit);

            if (Modes.GetCurrent() != AsusACPI.PerformanceSilent)
            {
                Program.modeControl.SetPerformanceMode(AsusACPI.PerformanceSilent);
            }

            // Disable dGPU when cutouts/PD condition happen in Auto or Manual
            bool dgpuWasDisabled = EnsureDgpuDisabled(forceDisable: triggerMode == PdGuardMode.Manual);

            // Apply EC + PawnIO anti-spike SMU limits for all steps (step 0 and step-downs) after ModeControl finishes
            _ = Task.Run(async () =>
            {
                Program.modeControl.WaitForApply();
                await Task.Delay(200);
                ApplyStepWattsOnly(platW);
            });

            RefreshUi();

            if (silentAlert)
            {
                Logger.WriteLine($"PD Guard Manual init lock active: passthrough {limit}% ({platW}W, dgpuDisabled={dgpuWasDisabled}).");
                return;
            }

            if (triggerMode == PdGuardMode.Manual)
            {
                ShowAlert(
                    warn: dgpuWasDisabled,
                    dgpuWasDisabled ? "Dedicated GPU Disabled" : $"PD Guard Manual · {platW}W",
                    dgpuWasDisabled
                        ? $"Manual PD Guard · {platW}W · Passthrough {limit}%"
                        : $"Passthrough {limit}% · GPU Eco",
                    dgpuWasDisabled ? AccentRed : AccentAmber,
                    dgpuWasDisabled
                        ? $"Manual PD Guard: Dedicated GPU disabled (Eco) and passthrough set to {limit}% ({platW}W)."
                        : $"Manual PD Guard: GPU Eco active and passthrough set to {limit}% ({platW}W).");
            }
            else if (dgpuWasDisabled)
            {
                ShowAlert(
                    warn: true,
                    "Dedicated GPU Disabled",
                    $"PD Guard · {platW}W · Passthrough {limit}%",
                    AccentRed,
                    $"Dedicated GPU disabled (Eco mode) due to USB-C PD charger cutout. Passthrough set to {limit}% ({platW}W).");
            }
            else
            {
                ShowAlert(
                    warn: false,
                    $"PD Guard · {platW}W",
                    $"Passthrough {limit}% · GPU Eco",
                    AccentAmber,
                    $"PD Guard activated (step {_stepIndex + 1}/{DefaultStepWatts.Length}): {platW}W, battery limit {limit}% (passthrough).");
            }
        }

        private static void ApplyChargeLimitAndStepWatts(int limit, int platW)
        {
            AppliedLimit = limit;
            BatteryControl.SetBatteryChargeLimit(limit);
            ApplyStepWattsOnly(platW);
            RefreshUi();
        }

        private static void ApplyStepWattsOnly(int platW)
        {
            try
            {
                int cpuW = Math.Min(CpuLimitWatts, platW);
                Program.modeControl.ApplyPdGuardLimits(platW, cpuW);
            }
            catch (Exception ex)
            {
                Logger.WriteLine("PD Guard step watts error: " + ex.Message);
            }
        }

        private static void RestoreDefaults(string reason)
        {
            int defLimit = DefaultLimit;
            bool reEnableGpu = _disabledGpuByGuard && RestoreGpuOnExit;
            bool wasProtected = IsProtected;

            IsProtected = false;
            _disabledGpuByGuard = false;
            _floor40Warned = false;
            _stepIndex = 0;
            CurrentStepWatts = GetStepWatts(0);
            _verifyPending = false;
            _disconnectSinceMs = 0;
            _pendingBarrelCheck = false;
            _lastMinWattsWarnMs = 0;
            FlapTimesMs.Clear();
            AppliedLimit = defLimit;

            BatteryControl.SetBatteryChargeLimit(defLimit);

            if (wasProtected)
            {
                _ = Task.Run(() =>
                {
                    Program.modeControl.ClearPdGuardSmu();
                    Program.modeControl.AutoPower();
                });
            }

            if (reEnableGpu)
            {
                AppConfig.Set("gpu_mode", AsusACPI.GPUModeStandard);
                Program.gpuControl?.SetGPUEco(0);
            }

            Logger.WriteLine($"PD Guard restored ({reason}): BatteryLimit={defLimit}%, RestoreGPU={reEnableGpu}.");
            RefreshUi();
            ShowAlert(
                warn: false,
                "PD Guard Restored",
                $"Default {defLimit}% charge limit active",
                AccentGreen,
                $"{reason}: default {defLimit}% battery limit restored.");
        }

        private static void CheckLowBatteryAlert(long now = 0)
        {
            if (now == 0) now = Environment.TickCount64;

            var ps = SystemInformation.PowerStatus;
            int pct = GetBatteryPercent(ps);
            bool charging = (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0;
            int src = ReadChargerSource();

            if (pct >= LowBatteryAlertPercent + 5 || (IsUsbCSource(src) && charging))
            {
                if (IsLowBatteryAlert)
                {
                    IsLowBatteryAlert = false;
                    _lastLowBatAlertMs = 0;
                    RefreshUi();
                }
                return;
            }

            if (pct <= LowBatteryAlertPercent && !IsUsbCSource(src))
            {
                long repeatMs = LowBatteryRepeatMinutes * 60_000L;
                bool firstTrigger = !IsLowBatteryAlert;
                bool repeatDue = (_lastLowBatAlertMs == 0) || ((now - _lastLowBatAlertMs) >= repeatMs);

                if (firstTrigger || (repeatDue && (!charging || IsProtected || src == 0)))
                {
                    IsLowBatteryAlert = true;
                    _lastLowBatAlertMs = now;
                    RefreshUi();

                    ShowAlert(
                        warn: true,
                        $"Low Battery ({pct}%)",
                        "Charge via native USB-C or original brick",
                        AccentRed,
                        $"Battery at {pct}%! Charge via the native USB-C port or connect the original Power Jack adapter.");
                }
            }
        }

        private static bool IsBarrelSource(int src) => src > 0 && (src & AsusACPI.ChargerBarrel) != 0;

        private static bool IsUsbCSource(int src) => src > 0 && (src & AsusACPI.ChargerBarrel) == 0;

        private static int ComputePassthroughLimit(int batteryPct)
        {
            int decade = (Math.Clamp(batteryPct, 0, 100) / 10) * 10;
            int raw = decade - 10;
            return Math.Clamp(raw, MinLimit, 90);
        }

        private static int ReadChargerSource()
        {
            try
            {
                return Program.acpi?.DeviceGet(AsusACPI.ChargerMode) ?? -1;
            }
            catch
            {
                return -1;
            }
        }

        private static int GetBatteryPercent(PowerStatus ps)
        {
            int pct = (int)Math.Round(ps.BatteryLifePercent * 100f);
            return Math.Clamp(pct, 0, 100);
        }

        private static void AddFlap(long now)
        {
            if (_lastFlapMs != 0 && (now - _lastFlapMs) < DebounceMs) return;
            _lastFlapMs = now;
            FlapTimesMs.Add(now);
            if (FlapTimesMs.Count > 32)
                FlapTimesMs.RemoveAt(0);
        }

        private static void PruneFlaps(long now)
        {
            long winMs = WindowSeconds * 1000L;
            FlapTimesMs.RemoveAll(t => now < t || (now - t) > winMs);
        }

        private static void SyncTimerInterval()
        {
            if (_pollTimer is null) return;
            int desired = (Mode == PdGuardMode.Off) ? 5000
                        : (IsBootProbeActive || _pendingBarrelCheck) ? 500
                        : (IsProtected || FlapTimesMs.Count > 0 || _disconnectSinceMs != 0 || IsLowBatteryAlert) ? 1000
                        : 5000;
            if (_pollTimer.Interval != desired)
                _pollTimer.Interval = desired;
        }

        private static void RefreshUi()
        {
            RunOnUi(() =>
            {
                Program.settingsForm?.VisualiseIcon();
                Program.settingsForm?.VisualiseBatteryTitle(AppConfig.Get("charge_limit", AppliedLimit));
                Program.settingsForm?.VisualisePdGuard();
            });
        }

        private static void ShowAlert(bool warn, string osdTitle, string osdSubtitle, Color accent, string logMessage)
        {
            Logger.WriteLine((warn ? "PD Guard WARN: " : "PD Guard INFO: ") + logMessage);

            RunOnUi(() =>
            {
                if (warn)
                {
                    try { SystemSounds.Exclamation.Play(); } catch { }

                    if (Program.trayIcon is not null)
                    {
                        Program.trayIcon.ShowBalloonTip(
                            6000,
                            osdTitle,
                            osdSubtitle,
                            ToolTipIcon.Warning);
                    }
                }

                try
                {
                    if (Program.settingsForm is not null && Program.settingsForm.IsHandleCreated)
                    {
                        Program.toast?.RunPdToast(osdTitle, osdSubtitle, accent, warn ? 4000 : 2600);
                    }
                }
                catch { }
            });
        }

        private static void RunOnUi(Action action)
        {
            try
            {
                if (Program.settingsForm is not null && !Program.settingsForm.IsDisposed)
                {
                    if (Program.settingsForm.IsHandleCreated && Program.settingsForm.InvokeRequired)
                    {
                        Program.settingsForm.BeginInvoke(action);
                        return;
                    }
                }
                action();
            }
            catch { }
        }
    }
}
