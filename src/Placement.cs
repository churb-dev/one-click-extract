using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace OneClickExtract
{
    /// <summary>Puts the app's windows over the folder window being extracted from, on that window's monitor.</summary>
    class Placement
    {
        readonly IntPtr window;
        readonly Point cursor = Cursor.Position;

        /// <summary>Create this before showing anything, while the folder window is still in front.</summary>
        public Placement(string folder)
        {
            IntPtr front = GetForegroundWindow();
            List<IntPtr> showing = WindowsShowing(folder);
            if (showing.Contains(front)) window = front;
            else if (showing.Count > 0) window = showing[0];
            // The desktop covers every monitor, so there the mouse says which one is in use.
            else if (!IsDesktop(front)) window = front;
        }

        public void Center(Form form)
        {
            Rect r;
            Rectangle over;
            Screen screen;
            if (window != IntPtr.Zero && IsWindowVisible(window) && !IsIconic(window) && GetWindowRect(window, out r))
            {
                over = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                screen = Screen.FromRectangle(over);
            }
            else
            {
                screen = Screen.FromPoint(cursor);
                over = screen.WorkingArea;
            }
            Rectangle area = screen.WorkingArea;
            form.Location = new Point(
                Math.Max(area.Left, Math.Min(over.Left + (over.Width - form.Width) / 2, area.Right - form.Width)),
                Math.Max(area.Top, Math.Min(over.Top + (over.Height - form.Height) / 2, area.Bottom - form.Height)));
        }

        /// <summary>Windows ignores a plain request for focus from an app that isn't in front, so this borrows the front app's turn.</summary>
        public static void BringToFront(Form form)
        {
            uint process;
            uint me = GetCurrentThreadId();
            uint front = GetWindowThreadProcessId(GetForegroundWindow(), out process);
            bool joined = front != 0 && front != me && AttachThreadInput(me, front, true);
            try
            {
                BringWindowToTop(form.Handle);
                SetForegroundWindow(form.Handle);
            }
            finally { if (joined) AttachThreadInput(me, front, false); }
            form.Activate();
        }

        /// <summary>Open, unminimized folder windows showing this folder, front one first.</summary>
        static List<IntPtr> WindowsShowing(string folder)
        {
            var found = new HashSet<IntPtr>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic item in shell.Windows())
                {
                    try
                    {
                        string path = item.Document.Folder.Self.Path;
                        if (string.Equals(path.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) found.Add(new IntPtr((long)item.HWND));
                    }
                    catch (Exception) { } // Not a folder window, or it just closed.
                }
            }
            catch (Exception) { } // Only decides where a window goes, so it's never worth failing over.

            var ordered = new List<IntPtr>();
            if (found.Count > 0)
                EnumWindows((h, l) => { if (found.Contains(h) && IsWindowVisible(h) && !IsIconic(h)) ordered.Add(h); return true; }, IntPtr.Zero);
            return ordered;
        }

        static bool IsDesktop(IntPtr h)
        {
            if (h == IntPtr.Zero) return true;
            var name = new StringBuilder(100);
            GetClassName(h, name, name.Capacity);
            string c = name.ToString();
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint process);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder name, int size);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    }
}
