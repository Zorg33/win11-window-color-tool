// DarkFrame — forces every standard Win11 window's title bar into dark mode.
//
// Windows' DWM (not the app) draws a standard window's title bar + border, so an
// external process can ask DWM to draw any window's frame dark. This works on
// apps like PuTTY that never opt into dark mode themselves. The attribute is not
// persistent (it resets when an app restarts/recreates its window), so this tool
// runs in the tray and re-applies on a short timer.
//
// Build (zero installs):  build.cmd   (uses the in-box csc.exe)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DarkFrame
{
    /// <summary>P/Invoke surface — the only place that talks to Win32/DWM.</summary>
    internal static class Native
    {
        // DwmSetWindowAttribute attribute ids
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20; // build 18985+
        public const int DWMWA_BORDER_COLOR = 34;            // build 22000+ (Win11)
        public const int DWMWA_CLOAKED = 14;

        // Dark color (0x00BBGGRR) for the thin outer window border. Neutral gray,
        // a touch lighter than the title bar so the active frame stays visible.
        public const int DarkBorderColor = 0x002B2B2B;

        // Window style bits
        public const int GWL_STYLE = -16;
        public const uint WS_CAPTION = 0x00C00000; // WS_BORDER | WS_DLGFRAME

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    }

    /// <summary>Yields the top-level windows a user actually sees a title bar on.</summary>
    internal static class WindowScanner
    {
        public static List<IntPtr> GetWindows()
        {
            var result = new List<IntPtr>();
            // Delegate is used synchronously inside EnumWindows, so it stays alive.
            Native.EnumWindows((hwnd, l) =>
            {
                if (IsTargetable(hwnd)) result.Add(hwnd);
                return true; // keep enumerating
            }, IntPtr.Zero);
            return result;
        }

        private static bool IsTargetable(IntPtr hwnd)
        {
            if (!Native.IsWindowVisible(hwnd)) return false;

            // Must have a real caption (title bar) to be worth recoloring.
            uint style = (uint)Native.GetWindowLong(hwnd, Native.GWL_STYLE);
            if ((style & Native.WS_CAPTION) != Native.WS_CAPTION) return false;

            // Skip cloaked windows (e.g. hidden UWP ghost windows). A failed call
            // means "no cloak info" — treat as not cloaked.
            int cloaked;
            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0
                && cloaked != 0)
                return false;

            return true;
        }
    }

    /// <summary>Applies the immersive-dark flag to a window, at most once per HWND.</summary>
    internal sealed class DarkApplier
    {
        private readonly HashSet<IntPtr> _done = new HashSet<IntPtr>();

        /// <summary>Re-arm so the next scan reapplies to every window.</summary>
        public void Reset() { _done.Clear(); }

        public void Apply(IntPtr hwnd)
        {
            if (_done.Contains(hwnd)) return;
            int on = 1;
            int hr = Native.DwmSetWindowAttribute(
                hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));

            // Also darken the thin outer border (the active window's accent edge).
            // Ignored on pre-Win11 builds; harmless there.
            int border = Native.DarkBorderColor;
            Native.DwmSetWindowAttribute(
                hwnd, Native.DWMWA_BORDER_COLOR, ref border, sizeof(int));

            // Only remember successes. Failures (dead/elevated windows) retry next
            // tick at negligible cost; a single DWM call is cheap.
            if (hr == 0) _done.Add(hwnd);
        }
    }

    /// <summary>Reads/writes the HKCU Run entry that starts DarkFrame at logon.</summary>
    internal static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "DarkFrame";

        public static bool IsEnabled()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue(ValueName) != null;
        }

        public static void Set(bool enabled)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)
                           ?? Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled)
                    k.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"");
                else if (k.GetValue(ValueName) != null)
                    k.DeleteValue(ValueName, false);
            }
        }
    }

    /// <summary>Tray host: a NotifyIcon menu plus a timer that drives scan -> apply.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        private readonly NotifyIcon _tray;
        private readonly Timer _timer;
        private readonly DarkApplier _applier = new DarkApplier();
        private readonly ToolStripMenuItem _enabledItem;
        private readonly ToolStripMenuItem _autoStartItem;
        private bool _enabled = true;

        public TrayApp()
        {
            var menu = new ContextMenuStrip();

            _enabledItem = new ToolStripMenuItem("Enabled", null, (s, e) => ToggleEnabled())
            { Checked = true, CheckOnClick = true };
            menu.Items.Add(_enabledItem);

            menu.Items.Add(new ToolStripMenuItem("Re-apply now", null, (s, e) => ReapplyAll()));

            _autoStartItem = new ToolStripMenuItem("Start with Windows", null, (s, e) => ToggleAutoStart())
            { Checked = AutoStart.IsEnabled(), CheckOnClick = true };
            menu.Items.Add(_autoStartItem);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Exit", null, (s, e) => ExitApp()));

            _tray = new NotifyIcon
            {
                Icon = BuildIcon(),
                Text = "DarkFrame — dark title bars",
                ContextMenuStrip = menu,
                Visible = true,
            };

            _timer = new Timer { Interval = 1500 };
            _timer.Tick += (s, e) => Scan();
            _timer.Start();

            Scan(); // apply immediately on launch
        }

        private void Scan()
        {
            if (!_enabled) return;
            foreach (var hwnd in WindowScanner.GetWindows())
                _applier.Apply(hwnd);
        }

        private void ToggleEnabled()
        {
            _enabled = _enabledItem.Checked;
            if (_enabled) Scan();
        }

        private void ReapplyAll()
        {
            _applier.Reset();
            _enabled = true;
            _enabledItem.Checked = true;
            Scan();
        }

        private void ToggleAutoStart()
        {
            AutoStart.Set(_autoStartItem.Checked);
            // Reflect the actual stored state in case the write failed.
            _autoStartItem.Checked = AutoStart.IsEnabled();
        }

        private void ExitApp()
        {
            _timer.Stop();
            _tray.Visible = false;
            _tray.Dispose();
            ExitThread();
        }

        /// <summary>A small dark square icon, drawn in-code so no .ico file is needed.</summary>
        private static Icon BuildIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                using (var fill = new SolidBrush(Color.FromArgb(32, 32, 36)))
                    g.FillRectangle(fill, 2, 2, 28, 28);
                using (var border = new Pen(Color.FromArgb(140, 140, 150), 2))
                    g.DrawRectangle(border, 3, 3, 25, 25);
                // a lighter title-bar stripe across the top
                using (var bar = new SolidBrush(Color.FromArgb(70, 70, 78)))
                    g.FillRectangle(bar, 4, 4, 24, 7);
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TrayApp());
        }
    }
}
