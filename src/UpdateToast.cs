using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GControl
{
    static class Rounded
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        // Esquinas redondeadas: nativas en Windows 11, recorte en versiones viejas.
        public static void Apply(Form f, int radius)
        {
            int pref = 2; // DWMWCP_ROUND
            bool native = Environment.OSVersion.Version.Build >= 22000 &&
                          DwmSetWindowAttribute(f.Handle, 33, ref pref, sizeof(int)) == 0;
            if (native) return;
            using (var p = Art.Round(new RectangleF(0, 0, f.Width, f.Height), radius))
                f.Region = new Region(p);
        }
    }
}
