using GHelper.Mode;
using GHelper.UI;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace GHelper.Helpers
{

    static class Drawing
    {

        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            Size size = new Size(diameter, diameter);
            Rectangle arc = new Rectangle(bounds.Location, size);
            GraphicsPath path = new GraphicsPath();

            if (radius == 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundedRectangle(this Graphics graphics, Brush brush, Rectangle bounds, int cornerRadius)
        {
            using (GraphicsPath path = RoundedRect(bounds, cornerRadius))
            {
                graphics.FillPath(brush, path);
            }
        }
    }

    public enum ToastIcon
    {
        BrightnessUp,
        BrightnessDown,
        BacklightUp,
        BacklightDown,
        Touchpad,
        Microphone,
        MicrophoneMute,
        FnLock,
        Battery,
        Charger,
        Controller
    }

    public class ToastForm : OSDNativeForm
    {

        protected static string toastText = "Balanced";
        protected static string toastCategory = "G-HELPER";
        protected static Color toastAccent = RForm.colorStandard;
        protected static float? toastProgress = null;
        protected static ToastIcon? toastIcon = null;

        protected static bool pdCardMode = false;
        protected static string pdTitle = "";
        protected static string pdSubtitle = "";
        protected static Color pdAccent = RForm.colorCustom;

        protected static System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

        public ToastForm()
        {
            timer.Tick += timer_Tick;
            timer.Enabled = false;
            timer.Interval = 2000;
        }

        private static readonly SolidBrush _cardBgBrush = new SolidBrush(Color.FromArgb(234, 20, 22, 27));
        private static readonly Pen _innerHighlightPen = new Pen(Color.FromArgb(22, 255, 255, 255), 1f);
        private static readonly SolidBrush _toastTextBrush = new SolidBrush(Color.FromArgb(244, 246, 250));
        private static readonly SolidBrush _pdSubtitleBrush = new SolidBrush(Color.FromArgb(182, 192, 208));
        private static readonly SolidBrush _barTrackBrush = new SolidBrush(Color.FromArgb(46, 255, 255, 255));

        private static readonly Font _osdCategoryFont = new Font(ControlHelper.TextFontFamily, 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        private static readonly Font _osdValueFont = new Font(ControlHelper.DisplayFontFamily, 21f, FontStyle.Bold, GraphicsUnit.Pixel);
        private static readonly Font _pdTitleFont = new Font(ControlHelper.DisplayFontFamily, 19f, FontStyle.Bold, GraphicsUnit.Pixel);
        private static readonly Font _pdSubtitleFont = new Font(ControlHelper.TextFontFamily, 13.5f, FontStyle.Regular, GraphicsUnit.Pixel);

        private static readonly StringFormat _leftFormat = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };

        private static (string category, Color accent, float? progress) ResolveOsdMeta(string text, ToastIcon? icon)
        {
            switch (icon)
            {
                case ToastIcon.Charger:
                case ToastIcon.Battery:
                {
                    Color modeAccent = Modes.GetCurrentBase() switch
                    {
                        AsusACPI.PerformanceSilent => RForm.colorEco,
                        AsusACPI.PerformanceBalanced => RForm.colorStandard,
                        AsusACPI.PerformanceTurbo => RForm.colorTurbo,
                        _ => RForm.colorCustom
                    };
                    string category = icon == ToastIcon.Charger ? "PERFORMANCE · AC" : "PERFORMANCE · BATTERY";
                    return (category, modeAccent, null);
                }
                case ToastIcon.BrightnessUp:
                case ToastIcon.BrightnessDown:
                {
                    float? progress = null;
                    string trimmed = text.Trim();
                    if (trimmed.EndsWith("%") && int.TryParse(trimmed.TrimEnd('%'), out int pct))
                        progress = Math.Clamp(pct / 100f, 0f, 1f);
                    return ("DISPLAY BRIGHTNESS", RForm.colorCustom, progress);
                }
                case ToastIcon.BacklightUp:
                case ToastIcon.BacklightDown:
                {
                    float? progress = null;
                    if (string.Equals(text, Properties.Strings.BacklightOff, StringComparison.OrdinalIgnoreCase)) progress = 0f;
                    else if (string.Equals(text, Properties.Strings.BacklightLow, StringComparison.OrdinalIgnoreCase)) progress = 1f / 3f;
                    else if (string.Equals(text, Properties.Strings.BacklightMid, StringComparison.OrdinalIgnoreCase)) progress = 2f / 3f;
                    else if (string.Equals(text, Properties.Strings.BacklightMax, StringComparison.OrdinalIgnoreCase)) progress = 1f;
                    return ("KEYBOARD BACKLIGHT", RForm.colorViolet, progress);
                }
                case ToastIcon.Microphone:
                    return ("MICROPHONE", RForm.colorEco, null);
                case ToastIcon.MicrophoneMute:
                    return ("MICROPHONE", RForm.colorTurbo, null);
                case ToastIcon.Touchpad:
                    return ("TOUCHPAD", RForm.colorStandard, null);
                case ToastIcon.FnLock:
                    return ("FN-LOCK", RForm.colorStandard, null);
                case ToastIcon.Controller:
                    return ("CONTROLLER", RForm.colorViolet, null);
                default:
                    if (string.Equals(text, Properties.Strings.EcoMode, StringComparison.OrdinalIgnoreCase))
                        return ("GPU MODE", RForm.colorEco, null);
                    if (string.Equals(text, Properties.Strings.StandardMode, StringComparison.OrdinalIgnoreCase))
                        return ("GPU MODE", RForm.colorStandard, null);
                    return ("G-HELPER", RForm.colorStandard, null);
            }
        }

        private static void DrawCardChrome(Graphics g, Rectangle bound, Color accent)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            Rectangle bgRect = new Rectangle(1, 1, bound.Width - 2, bound.Height - 2);
            g.FillRoundedRectangle(_cardBgBrush, bgRect, 14);

            Rectangle innerRect = Rectangle.Inflate(bgRect, -1, -1);
            using (GraphicsPath innerPath = Drawing.RoundedRect(innerRect, 13))
            {
                g.DrawPath(_innerHighlightPen, innerPath);
            }

            using (GraphicsPath borderPath = Drawing.RoundedRect(bgRect, 14))
            using (Pen borderPen = new Pen(Color.FromArgb(165, accent), 1.5f))
            {
                g.DrawPath(borderPen, borderPath);
            }

            Rectangle accentPill = new Rectangle(10, 14, 4, Math.Max(6, bound.Height - 28));
            using (SolidBrush pillBrush = new SolidBrush(accent))
            {
                g.FillRoundedRectangle(pillBrush, accentPill, 2);
            }
        }

        protected override void PerformPaint(PaintEventArgs e)
        {
            if (pdCardMode)
            {
                DrawCardChrome(e.Graphics, Bound, pdAccent);

                using (Bitmap shield = ShieldIconFactory.CreateShieldBitmap(pdAccent, Color.FromArgb(24, 27, 33), Color.White, 46))
                {
                    e.Graphics.DrawImage(shield, 22, (Bound.Height - 46) / 2, 46, 46);
                }

                if (string.IsNullOrWhiteSpace(pdSubtitle))
                {
                    e.Graphics.DrawString(pdTitle, _pdTitleFont, _toastTextBrush,
                        new RectangleF(80, 12, Bound.Width - 98, Bound.Height - 24), _leftFormat);
                }
                else
                {
                    e.Graphics.DrawString(pdTitle, _pdTitleFont, _toastTextBrush,
                        new RectangleF(80, 16, Bound.Width - 98, 28), _leftFormat);
                    e.Graphics.DrawString(pdSubtitle, _pdSubtitleFont, _pdSubtitleBrush,
                        new RectangleF(80, 46, Bound.Width - 98, 22), _leftFormat);
                }
                return;
            }

            DrawCardChrome(e.Graphics, Bound, toastAccent);

            using Bitmap? icon = toastIcon switch
            {
                ToastIcon.BrightnessUp   => Properties.Resources.brightness_up,
                ToastIcon.BrightnessDown => Properties.Resources.brightness_down,
                ToastIcon.BacklightUp    => Properties.Resources.backlight_up,
                ToastIcon.BacklightDown  => Properties.Resources.backlight_down,
                ToastIcon.Microphone     => Properties.Resources.icons8_microphone_96,
                ToastIcon.MicrophoneMute => Properties.Resources.icons8_mute_unmute_96,
                ToastIcon.Touchpad       => Properties.Resources.icons8_touchpad_96,
                ToastIcon.FnLock         => Properties.Resources.icons8_function,
                ToastIcon.Battery        => Properties.Resources.icons8_charged_battery_96,
                ToastIcon.Charger        => Properties.Resources.icons8_charging_battery_96,
                ToastIcon.Controller     => Properties.Resources.icons8_controller_96,
                _                        => null
            };

            int textX = 26;
            if (icon is not null)
            {
                Rectangle badge = new Rectangle(24, (Bound.Height - 48) / 2, 48, 48);
                using (SolidBrush badgeFill = new SolidBrush(Color.FromArgb(38, toastAccent)))
                {
                    e.Graphics.FillRoundedRectangle(badgeFill, badge, 11);
                }
                using (GraphicsPath badgePath = Drawing.RoundedRect(badge, 11))
                using (Pen badgePen = new Pen(Color.FromArgb(80, toastAccent), 1f))
                {
                    e.Graphics.DrawPath(badgePen, badgePath);
                }
                e.Graphics.DrawImage(icon, badge.X + 9, badge.Y + 9, 30, 30);
                textX = 84;
            }

            int contentW = Math.Max(40, Bound.Width - textX - 20);
            using SolidBrush catBrush = new SolidBrush(Color.FromArgb(220, toastAccent));

            if (toastProgress.HasValue)
            {
                e.Graphics.DrawString(toastCategory, _osdCategoryFont, catBrush,
                    new RectangleF(textX, 13, contentW, 16), _leftFormat);
                e.Graphics.DrawString(toastText, _osdValueFont, _toastTextBrush,
                    new RectangleF(textX, 30, contentW, 28), _leftFormat);

                Rectangle track = new Rectangle(textX, 66, contentW, 6);
                e.Graphics.FillRoundedRectangle(_barTrackBrush, track, 3);

                int fillW = (int)Math.Round(contentW * toastProgress.Value);
                if (fillW > 0)
                {
                    using SolidBrush fillBrush = new SolidBrush(toastAccent);
                    e.Graphics.FillRoundedRectangle(fillBrush, new Rectangle(textX, 66, Math.Max(6, fillW), 6), 3);
                }
            }
            else
            {
                e.Graphics.DrawString(toastCategory, _osdCategoryFont, catBrush,
                    new RectangleF(textX, 16, contentW, 16), _leftFormat);
                e.Graphics.DrawString(toastText, _osdValueFont, _toastTextBrush,
                    new RectangleF(textX, 34, contentW, 30), _leftFormat);
            }
        }

        public static void ReadText(string text)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = "PowerShell.exe";
            startInfo.Arguments = $"-Command \"Add-Type -AssemblyName System.Speech; (New-Object System.Speech.Synthesis.SpeechSynthesizer).Speak('{text}')\"";
            startInfo.CreateNoWindow = true;
            Process.Start(startInfo);
        }


        public void RunToast(string text, ToastIcon? icon = null)
        {

            if (AppConfig.Is("disable_osd")) return;

            Program.settingsForm.Invoke(delegate
            {
                //Hide();
                timer.Stop();
                timer.Interval = 2000;

                pdCardMode = false;
                toastText = text;
                toastIcon = icon;
                (toastCategory, toastAccent, toastProgress) = ResolveOsdMeta(text, icon);

                nint dpiContext = User32.SetThreadDpiAwarenessContext(User32.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
                try
                {
                    Screen screen1 = Screen.FromHandle(Handle);

                    int measuredW = 130;
                    using (var bmp = new Bitmap(1, 1))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        float valW = g.MeasureString(toastText, _osdValueFont).Width;
                        float catW = g.MeasureString(toastCategory, _osdCategoryFont).Width;
                        measuredW = (int)Math.Ceiling(Math.Max(valW, catW));
                    }

                    int textStartX = icon is not null ? 84 : 26;
                    int minContentW = toastProgress.HasValue ? 185 : 130;
                    int maxW = Math.Max(300, Math.Min(520, screen1.WorkingArea.Width - 40));
                    int newW = Math.Clamp(textStartX + Math.Max(minContentW, measuredW) + 24, 260, maxW);
                    int newH = toastProgress.HasValue ? 86 : 78;
                    int newX = screen1.WorkingArea.Left + (screen1.WorkingArea.Width - newW) / 2;
                    int newY = screen1.WorkingArea.Bottom - 110 - newH;

                    Width = newW;
                    Height = newH;
                    X = newX;
                    Y = newY;

                    Show();
                    Invalidate();
                    timer.Start();
                }
                finally
                {
                    User32.SetThreadDpiAwarenessContext(dpiContext);
                }

                //if (AppConfig.Is("narrator")) ReadText(text);

                Program.settingsForm.AccessibilityObject.RaiseAutomationNotification(
                    System.Windows.Forms.Automation.AutomationNotificationKind.ActionCompleted,
                    System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent,
                    text);

            });

        }

        public void RunPdToast(string title, string subtitle, Color accent, int durationMs = 2600)
        {
            if (AppConfig.Is("disable_osd")) return;

            Program.settingsForm.Invoke(delegate
            {
                timer.Stop();

                pdCardMode = true;
                pdTitle = title;
                pdSubtitle = subtitle;
                pdAccent = accent;

                nint dpiContext = User32.SetThreadDpiAwarenessContext(User32.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
                try
                {
                    Screen screen1 = Screen.FromHandle(Handle);

                    int textW = 200;
                    using (var bmp = new Bitmap(1, 1))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        float titleW = g.MeasureString(pdTitle, _pdTitleFont).Width;
                        float subW = string.IsNullOrWhiteSpace(pdSubtitle) ? 0f : g.MeasureString(pdSubtitle, _pdSubtitleFont).Width;
                        textW = (int)Math.Ceiling(Math.Max(titleW, subW));
                    }

                    int maxW = Math.Max(310, Math.Min(560, screen1.WorkingArea.Width - 40));
                    Width = Math.Clamp(80 + textW + 24, 310, maxW);
                    Height = 84;
                    X = screen1.WorkingArea.Left + (screen1.WorkingArea.Width - Width) / 2;
                    Y = screen1.WorkingArea.Bottom - 110 - Height;

                    timer.Interval = Math.Clamp(durationMs, 1500, 6000);
                    Show();
                    Invalidate();
                    timer.Start();
                }
                finally
                {
                    User32.SetThreadDpiAwarenessContext(dpiContext);
                }

                string announce = string.IsNullOrWhiteSpace(pdSubtitle) ? pdTitle : $"{pdTitle} — {pdSubtitle}";
                Program.settingsForm.AccessibilityObject.RaiseAutomationNotification(
                    System.Windows.Forms.Automation.AutomationNotificationKind.ActionCompleted,
                    System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent,
                    announce);
            });
        }

        private void timer_Tick(object? sender, EventArgs e)
        {
            //Debug.WriteLine("Toast end");
            Hide();
            timer.Stop();
        }
    }
}
