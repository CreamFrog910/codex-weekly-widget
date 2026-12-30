using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace CodexWeeklyWidget
{
    internal static class Native
    {
        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr handle);
        internal static int Dpi(IntPtr handle)
        {
            try
            {
                int dpi=(int)GetDpiForWindow(handle);
                if (dpi>0) return dpi;
            }
            catch(EntryPointNotFoundException) { }
            using(var screen=Graphics.FromHwnd(handle)) return (int)Math.Round(screen.DpiX);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct Blend
        {
            public byte Operation;
            public byte Flags;
            public byte Opacity;
            public byte Format;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Point position, ref Size size,
            IntPtr source, ref Point sourcePosition, int key, ref Blend blend, uint options);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] internal static extern bool EndMenu();
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string title);
        [DllImport("user32.dll")]
        static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr owner, IntPtr args);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int id, IntPtr w, IntPtr l);

        // Color.Transparent is 00FFFFFF. GDI+ would add a white matte even where
        // alpha is 0. A zero ARGB background preserves the premultiplied channels.
        internal static IntPtr CreateLayerBitmap(Bitmap surface)
        {
            return surface.GetHbitmap(Color.FromArgb(0, 0, 0, 0));
        }

        internal static void Present(IntPtr handle, Point location, Bitmap surface)
        {
            var origin = Point.Empty;
            var size = surface.Size;
            var blend = new Blend { Opacity = 255, Format = 1 };
            var dc = CreateCompatibleDC(IntPtr.Zero);
            var hbm = IntPtr.Zero;
            var old = IntPtr.Zero;
            try
            {
                hbm = CreateLayerBitmap(surface);
                old = SelectObject(dc, hbm);
                if (!UpdateLayeredWindow(handle, IntPtr.Zero, ref location, ref size,
                    dc, ref origin, 0, ref blend, 2))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(dc, old);
                if (hbm != IntPtr.Zero) DeleteObject(hbm);
                if (dc != IntPtr.Zero) DeleteDC(dc);
            }
        }

        internal const uint RefreshId = 1, HomeId = 2, ExitId = 3, FoldId = 4;

        internal static uint Popup(IntPtr owner, Point cursor, Widget widget, bool busy, bool folded, WidgetText ui)
        {
            var menu = CreatePopupMenu();
            if (menu == IntPtr.Zero) return 0;
            try
            {
                for(int i=0;i<widget.Options.Bars.Count;i++)AppendMenu(menu,1,UIntPtr.Zero,widget.MenuItem(i));
                AppendMenu(menu, 0x800, UIntPtr.Zero, null);
                AppendMenu(menu, 0, (UIntPtr)FoldId, folded ? ui.Pick("펼치기", "Expand") : ui.Pick("접기", "Fold"));
                AppendMenu(menu, busy ? 1U : 0U, (UIntPtr)RefreshId, busy ? ui.Pick("조회 중…", "Checking…") : ui.Pick("새로고침", "Refresh"));
                AppendMenu(menu, 0, (UIntPtr)HomeId, ui.Pick("기본 위치로 이동", "Restore default position"));
                AppendMenu(menu, 0x800, UIntPtr.Zero, null);
                AppendMenu(menu, 0, (UIntPtr)ExitId, ui.Pick("종료", "Quit"));
                SetForegroundWindow(owner);
                uint choice = TrackPopupMenuEx(menu, 0x100 | 0x2, cursor.X, cursor.Y, owner, IntPtr.Zero);
                PostMessage(owner, 0, IntPtr.Zero, IntPtr.Zero);
                return choice;
            }
            finally { DestroyMenu(menu); }
        }
    }
}




