using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GHelper.UI
{
    public static class ShieldIconFactory
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateForState(
            int baseMode,
            bool pdProtected,
            bool lowBatteryAlert,
            bool bootProbeActive,
            bool bw,
            bool isDarkTaskbar)
        {
            Color fill;
            Color rim;
            Color bolt;

            if (bw)
            {
                fill = isDarkTaskbar ? Color.FromArgb(245, 245, 247) : Color.FromArgb(35, 38, 44);
                rim = isDarkTaskbar ? Color.FromArgb(180, 185, 195) : Color.FromArgb(18, 20, 24);
                if (lowBatteryAlert)
                    bolt = Color.FromArgb(220, 38, 38);
                else if (pdProtected)
                    bolt = Color.FromArgb(217, 119, 6);
                else
                    bolt = isDarkTaskbar ? Color.FromArgb(28, 31, 36) : Color.White;
            }
            else
            {
                if (lowBatteryAlert)
                {
                    fill = Color.FromArgb(220, 38, 38);   // Crimson Red: bateria <= 20%
                }
                else if (pdProtected)
                {
                    fill = Color.FromArgb(245, 158, 11);  // Amber / Gold: passthrough PD ativo
                }
                else if (bootProbeActive)
                {
                    fill = Color.FromArgb(14, 165, 233);  // Sky Blue: probe inicializacao / pos-suspensao
                }
                else
                {
                    fill = baseMode switch
                    {
                        AsusACPI.PerformanceSilent => Color.FromArgb(34, 197, 94),                          // Emerald Green: Silencioso
                        AsusACPI.PerformanceTurbo or AsusACPI.PerformanceFullSpeed => Color.FromArgb(239, 68, 68), // Red-Orange: Turbo
                        AsusACPI.PerformanceBalanced => Color.FromArgb(59, 130, 246),                       // Blue: Equilibrado
                        _ => Color.FromArgb(139, 92, 246),                                                  // Violet: Modo customizado
                    };
                }

                rim = Color.FromArgb(26, 29, 34);
                bolt = Color.White;
            }

            return CreateShieldIcon(fill, rim, bolt);
        }

        public static Icon CreateShieldIcon(Color fill, Color rim, Color bolt)
        {
            const int size = 32;
            using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using var shieldPath = new GraphicsPath();
                shieldPath.StartFigure();
                shieldPath.AddLine(new PointF(16f, 2.2f), new PointF(27.5f, 5.8f));
                shieldPath.AddBezier(
                    new PointF(27.5f, 5.8f),
                    new PointF(27.6f, 16.2f),
                    new PointF(24.0f, 24.4f),
                    new PointF(16.0f, 29.8f));
                shieldPath.AddBezier(
                    new PointF(16.0f, 29.8f),
                    new PointF(8.0f, 24.4f),
                    new PointF(4.4f, 16.2f),
                    new PointF(4.5f, 5.8f));
                shieldPath.CloseFigure();

                using (var fillBrush = new SolidBrush(fill))
                    g.FillPath(fillBrush, shieldPath);

                using (var rimPen = new Pen(rim, 2.0f) { LineJoin = LineJoin.Round })
                    g.DrawPath(rimPen, shieldPath);

                var boltPts = new[]
                {
                    new PointF(17.8f, 6.8f),
                    new PointF(10.8f, 17.2f),
                    new PointF(15.6f, 17.2f),
                    new PointF(13.8f, 25.2f),
                    new PointF(21.4f, 14.4f),
                    new PointF(16.4f, 14.4f),
                };

                using var boltPath = new GraphicsPath();
                boltPath.AddPolygon(boltPts);

                using (var boltBrush = new SolidBrush(bolt))
                    g.FillPath(boltBrush, boltPath);
            }

            IntPtr hIcon = bmp.GetHicon();
            try
            {
                using var tmp = Icon.FromHandle(hIcon);
                return (Icon)tmp.Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
    }
}
