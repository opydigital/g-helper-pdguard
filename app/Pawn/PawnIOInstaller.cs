using GHelper.Battery;
using GHelper.Helpers;
using GHelper.Mode;
using PawnIO;
using System.Diagnostics;

namespace GHelper.Pawn
{
    public static class PawnIOInstaller
    {
        private const string SetupUrl = "https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe";
        private const string WebsiteUrl = "https://pawnio.eu/";

        public static bool IsRequired() => CpuInfo.IsAMD;

        public static bool IsReady() => !IsRequired() || ModeControl.IsPawnInstalled();

        public static bool IsInstalling { get; private set; }

        public static void OpenWebsite()
        {
            try
            {
                Process.Start(new ProcessStartInfo(WebsiteUrl) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.WriteLine($"Failed to open PawnIO website: {ex.Message}");
            }
        }

        public static Task<bool> InstallAsync()
        {
            if (IsReady()) return Task.FromResult(true);
            if (IsInstalling) return Task.FromResult(false);

            return Task.Run(async () =>
            {
                IsInstalling = true;
                try
                {
                    // 1. Try silent winget installation
                    if (await TryWingetInstallAsync().ConfigureAwait(false) && ModeControl.IsPawnInstalled())
                    {
                        Logger.WriteLine("PawnIO installed cleanly via winget.");
                        return true;
                    }

                    // 2. Fallback: download official PawnIO_setup.exe and install silently
                    if (await TryDirectSetupInstallAsync().ConfigureAwait(false) && ModeControl.IsPawnInstalled())
                    {
                        Logger.WriteLine("PawnIO installed cleanly via PawnIO_setup.exe.");
                        return true;
                    }

                    return ModeControl.IsPawnInstalled();
                }
                catch (Exception ex)
                {
                    Logger.WriteLine($"PawnIO auto-install error: {ex.Message}");
                    return false;
                }
                finally
                {
                    IsInstalling = false;
                }
            });
        }

        public static async Task<bool> PromptAndInstallAsync(bool isStartup = false)
        {
            if (IsReady()) return true;

            DialogResult choice = MessageBox.Show(
                "G-Helper PD Guard requires the PawnIO driver on AMD laptops to enforce SMU current and power anti-spike limits.\n\nInstall PawnIO automatically now?",
                "G-Helper PD Guard — PawnIO Driver Required",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (choice != DialogResult.Yes)
            {
                RefreshPdGuardUi(isStartup);
                return false;
            }

            if (!isStartup)
            {
                RefreshPdGuardUi(false);
                ShowOsd("Installing PawnIO...", "Setting up AMD SMU driver", Color.FromArgb(14, 165, 233), 5000);
            }

            bool ok = await InstallAsync().ConfigureAwait(false);

            if (ok)
            {
                ModeControl.IsPawnAvailable();
                RefreshPdGuardUi(isStartup);
                if (!isStartup)
                {
                    ShowOsd("PawnIO Installed", "AMD SMU anti-spike control active", Color.FromArgb(34, 197, 94), 3500);
                }
                return true;
            }

            RefreshPdGuardUi(isStartup);
            MessageBox.Show(
                "Automatic PawnIO installation could not complete (offline or blocked).\n\nThe official PawnIO download page will now open so you can install the driver manually.",
                "G-Helper PD Guard — PawnIO Installation",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            OpenWebsite();
            return false;
        }

        private static async Task<bool> TryWingetInstallAsync()
        {
            try
            {
                using var proc = new Process();
                proc.StartInfo = new ProcessStartInfo
                {
                    FileName = "winget",
                    Arguments = "install --id namazso.PawnIO --exact --silent --accept-source-agreements --accept-package-agreements",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                if (!proc.Start()) return false;

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
                await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                Logger.WriteLine($"PawnIO winget install exited with code {proc.ExitCode}.");
                return proc.ExitCode == 0;
            }
            catch (Exception ex)
            {
                Logger.WriteLine($"PawnIO winget attempt failed: {ex.Message}");
                return false;
            }
        }

        private static async Task<bool> TryDirectSetupInstallAsync()
        {
            string tempExe = Path.Combine(Path.GetTempPath(), "PawnIO_setup.exe");
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("GHelper-PD-Guard/1.0");

                byte[] bytes = await client.GetByteArrayAsync(SetupUrl).ConfigureAwait(false);
                await File.WriteAllBytesAsync(tempExe, bytes).ConfigureAwait(false);

                using var proc = new Process();
                proc.StartInfo = new ProcessStartInfo
                {
                    FileName = tempExe,
                    Arguments = "-install -silent",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                if (!proc.Start()) return false;

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
                await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                Logger.WriteLine($"PawnIO_setup.exe exited with code {proc.ExitCode}.");
                return proc.ExitCode == 0;
            }
            catch (Exception ex)
            {
                Logger.WriteLine($"PawnIO direct setup failed: {ex.Message}");
                return false;
            }
            finally
            {
                try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
            }
        }

        private static void RefreshPdGuardUi(bool isStartup)
        {
            if (isStartup) return;
            try
            {
                if (Program.settingsForm is { IsDisposed: false, IsHandleCreated: true })
                {
                    Program.settingsForm.BeginInvoke(Program.settingsForm.VisualisePdGuard);
                }
            }
            catch { }
        }

        private static void ShowOsd(string title, string subtitle, Color accent, int durationMs)
        {
            try
            {
                if (Program.settingsForm is { IsDisposed: false, IsHandleCreated: true })
                {
                    Program.toast?.RunPdToast(title, subtitle, accent, durationMs);
                }
            }
            catch { }
        }
    }
}
