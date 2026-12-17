using GHelper.Helpers;
using Microsoft.Win32;
using System.Diagnostics;

namespace GHelper.Battery
{
    public static class BatteryControl
    {

        private static System.Timers.Timer? _fullChargeTimer;
        private static long _fullChargeEnteredMs;
        private static int _fullSettledCount;
        private static int _checkingFull;

        static bool _chargeFull = AppConfig.Is("charge_full");
        public static bool chargeFull
        {
            get
            {
                return _chargeFull;
            }
            set
            {
                AppConfig.Set("charge_full", value ? 1 : 0);
                _chargeFull = value;
            }
        }

        private static void EnsureFullChargeMonitor(bool enable)
        {
            if (enable)
            {
                if (_fullChargeTimer == null)
                {
                    _fullChargeTimer = new System.Timers.Timer(5000) { AutoReset = true };
                    _fullChargeTimer.Elapsed += (_, _) => CheckFullChargeComplete();
                }
                _fullChargeTimer.Start();
            }
            else
            {
                _fullChargeTimer?.Stop();
                _fullSettledCount = 0;
            }
        }

        public static void ToggleBatteryLimitFull()
        {
            if (chargeFull) SetBatteryChargeLimit();
            else SetBatteryLimitFull();
        }

        public static void SetBatteryLimitFull()
        {
            if (PdAdapterGuard.IsProtected && PdAdapterGuard.IsOnBarrel())
            {
                PdAdapterGuard.NotifyFullChargeBlocked();
                Program.settingsForm?.VisualiseBatteryFull();
                return;
            }

            chargeFull = true;
            _fullChargeEnteredMs = Environment.TickCount64;
            _fullSettledCount = 0;

            SetAsusChargeLimit(100);
            Program.acpi.DeviceSet(AsusACPI.BatteryLimit, 100, "BatteryLimit");
            EnsureFullChargeMonitor(true);
            Program.settingsForm?.VisualiseBatteryFull();
        }

        public static void CheckFullChargeComplete(decimal? measuredCapacity = null)
        {
            if (!chargeFull)
            {
                EnsureFullChargeMonitor(false);
                return;
            }

            if (Interlocked.Exchange(ref _checkingFull, 1) == 1) return;
            try
            {
                if ((Environment.TickCount64 - _fullChargeEnteredMs) < 15000)
                {
                    _fullSettledCount = 0;
                    return;
                }

                var ps = SystemInformation.PowerStatus;
                bool online = ps.PowerLineStatus == PowerLineStatus.Online;
                bool charging = (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0;
                int pct = (int)Math.Clamp(Math.Round(ps.BatteryLifePercent * 100f), 0, 100);

                bool settled = online && !charging && (pct >= 100 || (measuredCapacity.HasValue && measuredCapacity.Value >= 99.8m));
                if (settled)
                {
                    _fullSettledCount++;
                    if (_fullSettledCount >= 2)
                    {
                        UnSetBatteryLimitFull();
                    }
                }
                else
                {
                    _fullSettledCount = 0;
                }
            }
            finally
            {
                Interlocked.Exchange(ref _checkingFull, 0);
            }
        }

        public static void UnSetBatteryLimitFull()
        {
            EnsureFullChargeMonitor(false);
            chargeFull = false;
            Logger.WriteLine("Battery fully charged");
            if (Program.settingsForm is { IsDisposed: false, IsHandleCreated: true, InvokeRequired: true })
            {
                Program.settingsForm.BeginInvoke(() => SetBatteryChargeLimit());
            }
            else
            {
                SetBatteryChargeLimit();
            }
        }

        public static void AutoBattery(bool init = false)
        {
            if (PdAdapterGuard.IsProtected)
            {
                EnsureFullChargeMonitor(false);
                SetBatteryChargeLimit(PdAdapterGuard.AppliedLimit);
                return;
            }
            if (chargeFull && !init) SetBatteryLimitFull();
            else SetBatteryChargeLimit();
        }

        public static void SetAsusChargeLimit(int value)
        {
            if (!ProcessHelper.IsUserAdministrator()) return;
            const string keyPath = @"SOFTWARE\ASUS\ASUS System Control Interface\AsusOptimization\ASUS Keyboard Hotkeys";
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(keyPath, writable: true);
                key?.SetValue("ChargingRate", value, RegistryValueKind.DWord);
            }
            catch (Exception ex)
            {
                Logger.WriteLine($"Failed to set ChargingRate: {ex.Message}");
            }
        }

        public static void SetBatteryChargeLimit(int setLimit = -1)
        {
            int limit = setLimit;
            if (limit < 0) limit = AppConfig.Get("charge_limit");
            if (limit < 40 || limit > 100) return;

            if (AppConfig.IsChargeLimit6080())
            {
                if (limit > 85) limit = 100;
                else if (limit >= 80) limit = 80;
                else if (limit < 60) limit = 60;
            }

            EnsureFullChargeMonitor(false);
            SetAsusChargeLimit(limit);

            Program.acpi.DeviceSet(AsusACPI.BatteryLimit, limit, "BatteryLimit");

            AppConfig.Set("charge_limit", limit);
            chargeFull = false;

            Program.settingsForm.VisualiseBattery(limit);
        }

        public static void BatteryReport()
        {
            var reportDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            try
            {
                var cmd = new Process();
                cmd.StartInfo.WorkingDirectory = reportDir;
                cmd.StartInfo.UseShellExecute = false;
                cmd.StartInfo.CreateNoWindow = true;
                cmd.StartInfo.FileName = "powershell";
                cmd.StartInfo.Arguments = "powercfg /batteryreport; explorer battery-report.html";
                cmd.Start();
            }
            catch (Exception ex)
            {
                Logger.WriteLine(ex.Message);
            }
        }

    }
}
