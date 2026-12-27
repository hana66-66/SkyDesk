using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace SkyDesk
{
    // All rectangles are physical pixels on the virtual desktop. The caller
    // must use the same DPI awareness for monitor bounds and the pet window.
    internal static class Ledges
    {
        const int Style = -16, ExtendedStyle = -20;
        const int Caption = 0x00C00000, Child = 0x40000000;
        const int ToolWindow = 0x80, NoActivate = 0x08000000;
        const int Layered = 0x80000, Transparent = 0x20;
        const int FrameBounds = 9, Cloaked = 14;
        static readonly uint ownPid = GetCurrentProcessId();

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }
        delegate bool EnumProc(IntPtr window, IntPtr parameter);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr w);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out Rect frame);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr w, StringBuilder name, int count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowLong(IntPtr w, int index);
        [DllImport("user32.dll")]
        static extern bool GetLayeredWindowAttributes(IntPtr w, out uint key, out byte alpha, out uint flags);
        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr w, int attribute, out Rect frame, int size);
        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr w, int attribute, out int value, int size);

        static bool ReadFrame(IntPtr w, out Rectangle box, out int ex)
        {
            box = Rectangle.Empty;
            ex = 0;
            uint pid;
            if (w == IntPtr.Zero || !IsWindowVisible(w) || IsIconic(w) ||
                GetWindowThreadProcessId(w, out pid) == 0 || pid == ownPid ||
                (GetWindowLong(w, Style) & Child) != 0) return false;
            int cloaked;
            if (DwmGetWindowAttribute(w, Cloaked, out cloaked, 4) == 0 && cloaked != 0)
                return false;
            ex = GetWindowLong(w, ExtendedStyle);
            if ((ex & Layered) != 0)
            {
                uint key, flags;
                byte alpha;
                if ((ex & Transparent) != 0 ||
                    (GetLayeredWindowAttributes(w, out key, out alpha, out flags) &&
                     (flags & 2) != 0 && alpha == 0)) return false;
            }
            // Only the window class is inspected. Never read titles or contents.
            var name = new StringBuilder(128);
            if (GetClassName(w, name, name.Capacity) == 0) return false;
            switch (name.ToString())
            {
                case "Progman": case "WorkerW": case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd": case "SysShadow": case "tooltips_class32":
                case "DV2ControlHost": case "TaskListThumbnailWnd": case "#32768":
                    return false;
            }
            Rect r;
            // The ordinary resize border can be several pixels outside the visible edge.
            if (DwmGetWindowAttribute(w, FrameBounds, out r, 16) != 0 ||
                r.Right <= r.Left || r.Bottom <= r.Top)
                if (!GetWindowRect(w, out r)) return false;
            box = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return box.Width > 0 && box.Height > 0;
        }

        public static bool FullScreen(Rectangle monitorBounds)
        {
            IntPtr w = GetForegroundWindow();
            Rectangle box;
            int ex;
            if (!ReadFrame(w, out box, out ex) || (ex & (ToolWindow | NoActivate)) != 0)
                return false;
            if (IsZoomed(w) && (GetWindowLong(w, Style) & Caption) == Caption)
                return false;
            return box.Contains(monitorBounds);
        }

        public static List<Rectangle> Find(Rectangle work, int actorHeight)
        {
            var lines = new List<Rectangle>();
            if (work.Width <= 0 || work.Height <= 0) return lines;
            var blockers = new List<Rectangle>();
            EnumWindows(delegate(IntPtr w, IntPtr parameter)
            {
                Rectangle box;
                int ex;
                if (!ReadFrame(w, out box, out ex) || !work.IntersectsWith(box))
                    return true;
                bool solid = (ex & (ToolWindow | NoActivate | Transparent)) == 0 && !IsZoomed(w);
                return AddWindow(work, actorHeight, box, solid, blockers, lines);
            }, IntPtr.Zero);
            return lines;
        }

        // Z order is front to back. Even non-landable surfaces (e.g. a maximized
        // application) can hide ledges belonging to lower windows.
        internal static bool AddWindow(Rectangle work, int actorHeight, Rectangle box,
            bool solid, List<Rectangle> blockers, List<Rectangle> lines)
        {
            Rectangle visible = Rectangle.Intersect(work, box);
            if (visible.Width <= 0 || visible.Height <= 0) return true;
            if (solid && box.Top >= work.Top + Math.Max(1, actorHeight) &&
                box.Width >= 48 && box.Height >= 24)
            {
                int first = lines.Count;
                lines.Add(new Rectangle(visible.Left, box.Top, visible.Width, 1));
                foreach (Rectangle cover in blockers)
                {
                    if (cover.Top > box.Top || cover.Bottom <= box.Top) continue;
                    for (int i = lines.Count - 1; i >= first; --i)
                    {
                        Rectangle line = lines[i];
                        if (cover.Left >= line.Right || cover.Right <= line.Left) continue;
                        lines.RemoveAt(i);
                        if (line.Left < cover.Left)
                            lines.Add(new Rectangle(line.Left, box.Top, cover.Left - line.Left, 1));
                        if (line.Right > cover.Right)
                            lines.Add(new Rectangle(cover.Right, box.Top, line.Right - cover.Right, 1));
                    }
                    if (lines.Count == first) break;
                }
            }
            blockers.Add(visible);
            return visible != work;
        }
    }
}
