using GHelper.Ally;
using GHelper.Battery;
using System.Diagnostics;
using System.Management;

namespace GHelper.Helpers
{
    public static class AsusService
    {

        static List<string> services = new() {
                "ArmouryCrateControlInterface",
                "ArmouryCrateProArtService",
                "AsHidService",
                "ASUSOptimization",
                "AsusAppService",
                "ASUSLinkNear",
                "ASUSLinkRemote",
                "ASUSSoftwareManager",
                "ASUSLiveUpdateAgent",
                "ASUSSwitch",
                "ASUSSystemAnalysis",
                "ASUSSystemDiagnosis",
                "ASUSXGMobileService",
                "AsusCertService"
        };

        //"AsusPTPService",

        static List<string> servicesAC = new() {
                "ArmouryCrateSEService",
                "ArmouryCrateService",
                "LightingService",
        };

        private static int _stopping;
        private static System.Timers.Timer? _watchdogTimer;

        private static bool IsRunning(string name)
        {
            var procs = Process.GetProcessesByName(name);
            try { return procs.Length > 0; }
            finally { foreach (var p in procs) p.Dispose(); }
        }

        private static void KillProcessIfRunning(string name)
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                try
                {
                    p.Kill();
                    Logger.WriteLine($"Terminated conflicting ASUS process: {name} (PID {p.Id})");
                }
                catch (Exception ex)
                {
                    Logger.WriteLine($"Failed to terminate {name}: {ex.Message}");
                }
                finally
                {
                    p.Dispose();
                }
            }
        }

        public static bool ShouldKeepStopped() =>
            !AppConfig.Is("services_skip") && AppConfig.Get("services_disabled", 1) != 0;

        public static bool IsAsusOptimizationRunning() => IsRunning("AsusOptimization");

        public static bool IsArmouryRunning()
        {
            var acService = IsRunning("ArmouryCrate.Service");
            var lightingService = IsRunning("LightingService");
            Logger.WriteLine($"AC Service: {acService}, Lighting Service: {lightingService}");
            return acService || lightingService;
        }

        public static void RunArmouryUninstaller()
        {
            Process.Start(new ProcessStartInfo("https://dlcdnets.asus.com/pub/ASUS/mb/14Utilities/Armoury_Crate_Uninstall_Tool.zip") { UseShellExecute = true });
        }

        public static bool IsOSDRunning() => IsRunning("AsusOSD");


        private static Dictionary<string, string> GetServiceStates()
        {
            var names = AppConfig.IsStopAC() ? services.Concat(servicesAC) : services;
            var states = new Dictionary<string, string>();
            try
            {
                string filter = string.Join(" OR ", names.Select(name => $"Name='{name}'"));
                using var searcher = new ManagementObjectSearcher($"SELECT Name, State FROM Win32_Service WHERE {filter}");
                foreach (ManagementObject mo in searcher.Get())
                    states[(string)mo["Name"]] = (string)mo["State"];
            }
            catch (Exception ex)
            {
                Logger.WriteLine(ex.Message);
            }
            return states;
        }

        private static List<string> GetRunningServices()
        {
            return GetServiceStates().Where(s => s.Value != "Stopped").Select(s => s.Key).ToList();
        }

        public static int GetRunningCount()
        {
            return GetRunningServices().Count;
        }


        public static void StopAsusServices()
        {
            foreach (string service in GetRunningServices())
            {
                ProcessHelper.StopDisableService(service, servicesAC.Contains(service) ? "Manual" : "Disabled");
            }

            KillProcessIfRunning("AsusOptimizationStartupTask");
            KillProcessIfRunning("AsusOSD");

            if (GetRunningCount() == 0) AppConfig.Set("services_disabled", 1);

            if (AppConfig.IsAlly()) AllyControl.ApplyMode((ControllerMode)AppConfig.Get("controller_mode", (int)ControllerMode.Auto), true);
        }

        public static void StartAsusServices()
        {
            AppConfig.Set("services_disabled", 0);
            foreach (string service in GetServiceStates().Keys)
            {
                ProcessHelper.StartEnableService(service);
            }
        }

        private static void EnsureWatchdog()
        {
            if (_watchdogTimer is not null) return;
            _watchdogTimer = new System.Timers.Timer(60_000) { AutoReset = true };
            _watchdogTimer.Elapsed += (_, _) =>
            {
                if (ShouldKeepStopped()) StopOnStartup();
            };
            _watchdogTimer.Start();
        }

        public static void StopOnStartup()
        {
            EnsureWatchdog();

            if (!ShouldKeepStopped() || !ProcessHelper.IsUserAdministrator()) return;

            bool hasActive = GetRunningCount() > 0 || IsAsusOptimizationRunning() || IsRunning("AsusOptimizationStartupTask") || IsOSDRunning();
            if (!hasActive)
            {
                if (AppConfig.Get("services_disabled", -1) < 0) AppConfig.Set("services_disabled", 1);
                return;
            }

            if (Interlocked.Exchange(ref _stopping, 1) == 1) return;

            Logger.WriteLine("ASUS services active/revived — stopping automatically (PD Guard fork default)");
            Task.Run(() =>
            {
                try
                {
                    StopAsusServices();
                    Program.inputDispatcher?.Init();
                    if (Program.settingsForm is { IsDisposed: false, IsHandleCreated: true })
                    {
                        Program.settingsForm.BeginInvoke(() => BatteryControl.AutoBattery());
                    }
                    else
                    {
                        BatteryControl.AutoBattery();
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _stopping, 0);
                }
            });
        }

    }

}