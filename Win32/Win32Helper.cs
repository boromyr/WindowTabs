using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Reflection;

namespace Bemo
{
    public class Win32Helper
    {
        public static int GetCurrentVersion()
        {
            // Read from the attribute: Assembly.Location is empty in a single-file publish
            return Version.Parse(typeof(Win32Helper).Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>().Version).Build;
        }
        public static String FormatTitle(String title)
        {
            return String.Format("WindowTabs v{0} | {1}", GetCurrentVersion(), title);
        }
        public static void DisableVisualStyles(IntPtr handle)
        {
            UxThemeApi.SetWindowTheme(handle, " ", " ");
        }
        public static bool GetMinMaxAnimation()
        {   ANIMATIONINFO info = new ANIMATIONINFO();
            info.cbSize = (uint) Marshal.SizeOf(typeof(ANIMATIONINFO));
            WinUserApi.SystemParametersInfo(SystemParametersInfoParameters.SPI_GETANIMATION, 0, ref info, 0);
            return info.iMinAnimate != 0;
        }
        public static void SetMinMaxAnimation(bool enabled)
        {
            ANIMATIONINFO info = new ANIMATIONINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(ANIMATIONINFO));
            info.iMinAnimate = enabled ? 1 : 0;
            WinUserApi.SystemParametersInfo(SystemParametersInfoParameters.SPI_SETANIMATION, 0, ref info, SPIF.SPIF_UPDATEINIFILE);
        }
        public static IntPtr IntPtrAnd(IntPtr i1, IntPtr i2)
        {
            IntPtr result = new IntPtr();
            if (IntPtr.Size == 4)
            {
                result = new IntPtr(i1.ToInt32() & i2.ToInt32());
            }
            else
            {
                result = new IntPtr(i1.ToInt64() & i2.ToInt64());
            }
            return result;
        }
        public static IntPtr IntPtrOr(IntPtr i1, IntPtr i2)
        {
            IntPtr result = new IntPtr();
            if (IntPtr.Size == 4)
            {
                result = new IntPtr(i1.ToInt32() | i2.ToInt32());
            }
            else
            {
                result = new IntPtr(i1.ToInt64() | i2.ToInt64());
            }
            return result;
        }
        public static IntPtr IntPtrNot(IntPtr i)
        {
            IntPtr result = new IntPtr();
            if (IntPtr.Size == 4)
            {
                result = new IntPtr(~i.ToInt32());
            }
            else
            {
                result = new IntPtr(~i.ToInt64());
            }
            return result;
        }
        public static IntPtr IntPtrFromBool(bool b)
        {
            return b ? new IntPtr(1) : IntPtr.Zero;
        }
        public static bool IntPtrToBool(IntPtr p)
        {
            return p == IntPtr.Zero ? false : true;
        }
        public static Bitmap PrintWindow(IntPtr hwnd)
        {
            RECT windowRect;
            WinUserApi.GetWindowRect(hwnd, out windowRect);
            IntPtr hdc = WinUserApi.GetWindowDC(hwnd);
            Bitmap bmp = new Bitmap(windowRect.Width, windowRect.Height, PixelFormat.Format32bppArgb);
            Graphics gfxBmp = Graphics.FromImage(bmp);
            gfxBmp.FillRectangle(new SolidBrush(Color.FromArgb(0,0,0,0)), new Rectangle(Point.Empty, bmp.Size));
            IntPtr hdcBitmap = gfxBmp.GetHdc();
            bool succeeded = WinUserApi.PrintWindow(hwnd, hdcBitmap, 0);
            gfxBmp.ReleaseHdc(hdcBitmap);
            if (!succeeded)
            {
                gfxBmp.FillRectangle(new SolidBrush(Color.Gray), new Rectangle(Point.Empty, bmp.Size));
            }
            IntPtr hRgn = WinGdiApi.CreateRectRgn(0, 0, 0, 0);
            WinUserApi.GetWindowRgn(hwnd, hRgn);
            Region region = Region.FromHrgn(hRgn);
            if (!region.IsEmpty(gfxBmp))
            {
                gfxBmp.ExcludeClip(region);
                gfxBmp.Clear(Color.FromArgb(0, 0, 0, 0));
            }
            region.Dispose();
            WinGdiApi.DeleteObject(hRgn);
            gfxBmp.Dispose();
            WinUserApi.ReleaseDC(hwnd, hdc);
            return bmp;
        }
 
        public static void UpdateLayeredWindow(IntPtr hwnd, Point location, Bitmap bitmap, byte alpha)
        {
            try
            {
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = AlphaChannelFlags.AC_SRC_OVER;
                blend.BlendFlags = 0;
                blend.AlphaFormat = AlphaChannelFlags.AC_SRC_ALPHA;
                blend.SourceConstantAlpha = alpha;
                POINT srcLocation = new POINT();
                POINT dstLocation = POINT.FromPoint(location);
                SIZE dstSize = SIZE.FromSize(bitmap.Size);
                IntPtr hdc = WinUserApi.GetWindowDC(hwnd);
                IntPtr bmpDc = WinGdiApi.CreateCompatibleDC(hdc);
                IntPtr hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                IntPtr originalBitmap = WinGdiApi.SelectObject(bmpDc, hBitmap);
                WinUserApi.UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dstLocation, ref dstSize, bmpDc, ref srcLocation, 0, ref blend, UpdateLayeredWindowFlags.ULW_ALPHA);
                WinGdiApi.SelectObject(bmpDc, originalBitmap);
                WinGdiApi.DeleteObject(hBitmap);
                WinGdiApi.DeleteDC(bmpDc);
                WinUserApi.ReleaseDC(hwnd, hdc);
            }
            catch
            {
            }
        }
        public static void UpdateLayeredWindow(IntPtr hwnd, Point location)
        {
            POINT dstLocation = POINT.FromPoint(location);
            WinUserApi.UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dstLocation, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero, 0);
        }
        // A window that is still starting up may not answer for a while; don't block on it.
        const int GetIconTimeoutMs = 50;

        static IntPtr SendGetIcon(IntPtr handle, int iconType)
        {
            IntPtr icon;
            if (WinUserApi.SendMessageTimeout(handle, WindowMessages.WM_GETICON, (IntPtr)iconType, IntPtr.Zero,
                    // BLOCK: while waiting, this thread must not run the messages sent to it meanwhile
                    // (the app's own, sent to the tab strip it owns), or the wait goes far past the time limit
                    SendMessageTimeoutFlags.SMTO_ABORTIFHUNG | SendMessageTimeoutFlags.SMTO_BLOCK, GetIconTimeoutMs, out icon) == IntPtr.Zero)
                return IntPtr.Zero;
            return icon;
        }

        public static IntPtr GetWindowIcon(IntPtr handle, int iconType)
        {
            IntPtr icon = SendGetIcon(handle, iconType);
            if (icon == IntPtr.Zero && iconType == IconTypeCodes.ICON_SMALL)
                icon = SendGetIcon(handle, IconTypeCodes.ICON_SMALL2);
            if (icon == IntPtr.Zero)
                icon = GetClassIcon(handle, iconType);
            return icon;
        }
        /// The icon of the window's class: read without asking the app, so it never waits.
        public static IntPtr GetClassIcon(IntPtr handle, int iconType)
        {
            return WinUserApi.GetClassLong(handle, iconType == IconTypeCodes.ICON_SMALL ? ClassLongFieldOffset.GCL_HICONSM : ClassLongFieldOffset.GCL_HICON);
        }
        public static String GetWindowText(IntPtr handle)
        {
            StringBuilder windowText = new StringBuilder(256);
            // reads the title Windows keeps: GetWindowText sends the window WM_GETTEXT and waits,
            // without a time limit, for an app that is busy (KiCad loading a library: over a second)
            WinUserApi.InternalGetWindowText(handle, windowText, windowText.Capacity);
            return windowText.ToString();
        }
        public static String GetClassName(IntPtr handle)
        {
            StringBuilder className = new StringBuilder(256);
            WinUserApi.GetClassName(handle, className, className.Capacity);
            return className.ToString();
        }
        public static bool IsUiThread(IntPtr handle)
        {
            return WinBaseApi.GetCurrentThreadId() == GetWindowThreadId(handle);
        }
        public static IntPtr GetTopLevelWindowFromPoint(Point pt)
        {
            IntPtr hwnd = WinUserApi.WindowFromPoint(POINT.FromPoint(pt));
            return WinUserApi.GetAncestor(hwnd, GetAncestorConstants.GA_ROOT);
        }
        public static int GetWindowThreadId(IntPtr hwnd)
        {
            int pid;
            return WinUserApi.GetWindowThreadProcessId(hwnd, out pid);
        }
        public static int GetWindowProcessId(IntPtr hwnd)
        {
            int pid;
            WinUserApi.GetWindowThreadProcessId(hwnd, out pid);
            return pid;
        }
        public static WINDOWPLACEMENT GetWindowPlacement(IntPtr hwnd)
        {
            WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
            WinUserApi.GetWindowPlacement(hwnd, ref wp);
            return wp;
        }
        public static Rectangle GetWindowRectangle(IntPtr hwnd)
        {
            RECT rect;
            WinUserApi.GetWindowRect(hwnd, out rect);
            return rect.ToRectangle();
        }
        [DllImport("user32.dll")]
        static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);
        static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        [StructLayout(LayoutKind.Sequential)]
        struct WTA_OPTIONS { public uint Flags; public uint Mask; }
        [DllImport("uxtheme.dll")]
        static extern int SetWindowThemeAttribute(IntPtr hwnd, int eAttribute, ref WTA_OPTIONS pvAttribute, int cbAttribute);
        const int WTA_NONCLIENT = 1;
        const uint WTNCA_NODRAWCAPTION = 0x1;
        const uint WTNCA_NODRAWICON = 0x2;

        /// <summary>
        /// Gets the part of the window's title bar to the left of the caption buttons, in the
        /// caller's (possibly DPI-virtualized) coordinates. Returns false for windows that draw
        /// their own title bar (no DWM caption buttons).
        /// </summary>
        public static bool TryGetTitleBarBounds(IntPtr hwnd, out Rectangle bounds)
        {
            bounds = Rectangle.Empty;
            try
            {
                RECT logicalWindow;
                if (!WinUserApi.GetWindowRect(hwnd, out logicalWindow)) return false;

                // DWM always reports physical pixels, so read the window rect physically too
                // and map back to the caller's coordinate space.
                RECT physicalWindow;
                IntPtr oldContext = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
                try { WinUserApi.GetWindowRect(hwnd, out physicalWindow); }
                finally { SetThreadDpiAwarenessContext(oldContext); }

                RECT frame, buttons;
                if (DwmApi.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, out frame, Marshal.SizeOf(typeof(RECT))) != 0) return false;
                if (DwmApi.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CAPTION_BUTTON_BOUNDS, out buttons, Marshal.SizeOf(typeof(RECT))) != 0) return false;
                if (buttons.Right - buttons.Left <= 0 || buttons.Bottom - buttons.Top <= 0) return false;

                int physicalWidth = physicalWindow.Right - physicalWindow.Left;
                int logicalWidth = logicalWindow.Right - logicalWindow.Left;
                if (physicalWidth <= 0 || logicalWidth <= 0) return false;
                double scale = (double)physicalWidth / logicalWidth;

                // caption button bounds are relative to the window rect
                int left = frame.Left;
                int top = frame.Top;
                int windowTop = physicalWindow.Top;
                if (WinUserApi.IsZoomed(hwnd))
                {
                    // A maximized window starts above the screen, and DWM reports its frame from where
                    // a standard maximized window becomes visible, also once it has been moved down
                    // (see SetMaximizedTitleBarExtended): the title bar shows from the screen top.
                    MONITORINFO monitor;
                    oldContext = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
                    try { monitor = GetMonitorInfo(WinUserApi.MonitorFromWindow(hwnd, MonitorFlags.MONITOR_DEFAULTTONEAREST)); }
                    finally { SetThreadDpiAwarenessContext(oldContext); }
                    top = Math.Max(physicalWindow.Top, monitor.rcWork.Top);
                    // measured as moved down already: Windows puts the window back in the standard
                    // place for a moment at times (when it is shown, or its frame changes) before it
                    // is moved down again, and the tabs must not shrink and grow back meanwhile
                    windowTop = Math.Max(physicalWindow.Top, monitor.rcWork.Top - 1);
                }
                int right = physicalWindow.Left + buttons.Left;
                int bottom = windowTop + buttons.Bottom;
                if (right <= left || bottom <= top) return false;

                Func<int, int> toLogicalX = x => logicalWindow.Left + (int)Math.Round((x - physicalWindow.Left) / scale);
                Func<int, int> toLogicalY = y => logicalWindow.Top + (int)Math.Round((y - physicalWindow.Top) / scale);
                bounds = Rectangle.FromLTRB(toLogicalX(left), toLogicalY(top), toLogicalX(right), toLogicalY(bottom));
                return true;
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }

        private static readonly System.Collections.Generic.Dictionary<IntPtr, System.Collections.Generic.Queue<long>> recentMoves =
            new System.Collections.Generic.Dictionary<IntPtr, System.Collections.Generic.Queue<long>>();
        private static void TraceMove(IntPtr hwnd, int top, int to, bool extended, string what)
        {
            try { System.IO.File.AppendAllText(@"C:\temp\wt.log", DateTime.Now.ToString("HH:mm:ss.fff") + " titlebar " + what + " " + hwnd + " top=" + top + " to=" + to + " ext=" + extended + "\n"); }
            catch (Exception) { }
        }
        /// <summary>
        /// Windows keeps the top of a maximized window's title bar (its resize border) above the
        /// screen, so the title bar is lower than when the window is not maximized. Extending moves
        /// the window down by that border, keeping it maximized and its restore position; not
        /// extending moves it back. Does nothing to windows that are not in either position.
        /// </summary>
        public static void SetMaximizedTitleBarExtended(IntPtr hwnd, bool extended)
        {
            if (!WinUserApi.IsZoomed(hwnd) || WinUserApi.IsHungAppWindow(hwnd)) return;
            // the maximized-full-title-bar Windhawk mod already does this from inside the app, and
            // two of us moving the same window keep moving and resizing it in turn
            if (WinUserApi.GetProp(hwnd, "MaximizedFullTitleBar") != IntPtr.Zero) return;
            RECT window;
            if (!WinUserApi.GetWindowRect(hwnd, out window)) return;
            RECT work = GetMonitorInfo(WinUserApi.MonitorFromWindow(hwnd, MonitorFlags.MONITOR_DEFAULTTONEAREST)).rcWork;
            int border = work.Left - window.Left;
            if (border <= 0) return;
            int standardTop = work.Top - border;
            // DWM draws a 1 px frame line at the window's top that is left unpainted; keep it off screen
            int extendedTop = work.Top - 1;
            int to = extended ? extendedTop : standardTop;
            // only a window sitting at one of the two maximized positions is ours to move
            if (window.Top == to || window.Top < standardTop || window.Top > work.Top) return;
            // a window already at the top of the work area was put there by the app (or a mod such as
            // maximized-full-title-bar) which moves it back when we do: leave it alone
            if (window.Top == work.Top) return;

            // some apps put their window back right after it is moved, which would make the two of us
            // fight forever: after a few moves in a short time leave the window alone
            long now = Environment.TickCount64;
            lock (recentMoves)
            {
                System.Collections.Generic.Queue<long> moves;
                if (!recentMoves.TryGetValue(hwnd, out moves)) recentMoves[hwnd] = moves = new System.Collections.Generic.Queue<long>();
                while (moves.Count > 0 && now - moves.Peek() > 3000) moves.Dequeue();
                if (moves.Count >= 4) { TraceMove(hwnd, window.Top, to, extended, "SKIPPED"); return; }
                moves.Enqueue(now);
            }
            TraceMove(hwnd, window.Top, to, extended, "move");
            // Windows puts a maximized window back in place when it is moved, so take the
            // maximized state away for the move; that also overwrites the restore position.
            WINDOWPLACEMENT placement = WINDOWPLACEMENT.NewWindowPlacement();
            if (WinUserApi.GetWindowPlacement(hwnd, ref placement) == 0) return;
            IntPtr style = WinUserApi.GetWindowLong(hwnd, WindowLongFieldOffset.GWL_STYLE);
            WinUserApi.SetWindowLong(hwnd, WindowLongFieldOffset.GWL_STYLE, new IntPtr(style.ToInt64() & ~(long)WindowsStyles.WS_MAXIMIZE));
            WinUserApi.SetWindowPos(hwnd, IntPtr.Zero, window.Left, to, window.Right - window.Left, window.Bottom - to,
                SetWindowPosFlags.SWP_NOZORDER | SetWindowPosFlags.SWP_NOACTIVATE);
            WinUserApi.SetWindowLong(hwnd, WindowLongFieldOffset.GWL_STYLE, style);
            WinUserApi.SetWindowPlacement(hwnd, ref placement);
        }

        /// <summary>
        /// Gets the visible part of the window, without the invisible resize borders, in the
        /// caller's (possibly DPI-virtualized) coordinates.
        /// </summary>
        public static Rectangle GetVisibleBounds(IntPtr hwnd)
        {
            RECT logicalWindow;
            WinUserApi.GetWindowRect(hwnd, out logicalWindow);
            Rectangle fallback = logicalWindow.ToRectangle();
            try
            {
                RECT physicalWindow;
                IntPtr oldContext = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
                try { WinUserApi.GetWindowRect(hwnd, out physicalWindow); }
                finally { SetThreadDpiAwarenessContext(oldContext); }

                RECT frame;
                if (DwmApi.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, out frame, Marshal.SizeOf(typeof(RECT))) != 0) return fallback;

                int physicalWidth = physicalWindow.Right - physicalWindow.Left;
                int logicalWidth = logicalWindow.Right - logicalWindow.Left;
                if (physicalWidth <= 0 || logicalWidth <= 0) return fallback;
                double scale = (double)physicalWidth / logicalWidth;

                Func<int, int> toLogicalX = x => logicalWindow.Left + (int)Math.Round((x - physicalWindow.Left) / scale);
                Func<int, int> toLogicalY = y => logicalWindow.Top + (int)Math.Round((y - physicalWindow.Top) / scale);
                Rectangle bounds = Rectangle.FromLTRB(toLogicalX(frame.Left), toLogicalY(frame.Top), toLogicalX(frame.Right), toLogicalY(frame.Bottom));
                return bounds.Width > 0 && bounds.Height > 0 ? bounds : fallback;
            }
            catch (EntryPointNotFoundException)
            {
                return fallback;
            }
        }

        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")]
        static extern uint GetPixel(IntPtr hdc, int x, int y);

        /// <summary>
        /// The color shown on the screen at the point.
        /// </summary>
        public static Color GetScreenPixel(Point pt)
        {
            IntPtr hdc = GetDC(IntPtr.Zero);
            try
            {
                uint colorRef = GetPixel(hdc, pt.X, pt.Y);
                return Color.FromArgb((int)(colorRef & 0xFF), (int)((colorRef >> 8) & 0xFF), (int)((colorRef >> 16) & 0xFF));
            }
            finally { ReleaseDC(IntPtr.Zero, hdc); }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
        const int DWMWA_CLOAKED = 14;

        /// <summary>
        /// True for windows DWM keeps off screen although they are visible, such as windows on
        /// another virtual desktop or suspended Store apps.
        /// </summary>
        public static bool IsCloaked(IntPtr hwnd)
        {
            try
            {
                int cloaked;
                return DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0;
            }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
        }

        /// <summary>
        /// Hides or restores the title text and icon the system draws in the window's caption.
        /// </summary>
        public static void SetCaptionHidden(IntPtr hwnd, bool hidden)
        {
            try
            {
                WTA_OPTIONS options = new WTA_OPTIONS();
                options.Mask = WTNCA_NODRAWCAPTION | WTNCA_NODRAWICON;
                options.Flags = hidden ? options.Mask : 0;
                SetWindowThemeAttribute(hwnd, WTA_NONCLIENT, ref options, Marshal.SizeOf(typeof(WTA_OPTIONS)));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        public static Rectangle GetRgnBox(IntPtr hRegion)
        {
            RECT rect;
            WinGdiApi.GetRgnBox(hRegion, out rect);
            return rect.ToRectangle();
        }
        public static unsafe RECT[] RectsFromRegion(IntPtr hRgn)
        {
            RECT[] rects = new RECT[0];

            // First we call GetRegionData() with a null buffer.
            // The return from this call should be the size of buffer
            // we need to allocate in order to receive the data. 
            int dataSize = WinGdiApi.GetRegionData(hRgn, 0, IntPtr.Zero);

            if(dataSize != 0)
            {
                IntPtr bytes = IntPtr.Zero;

                // Allocate as much space as the GetRegionData call 
                // said was needed
                bytes = Marshal.AllocCoTaskMem(dataSize);

                // Now, make the call again to actually get the data
                int retValue = WinGdiApi.GetRegionData(hRgn, dataSize, bytes);

                // From here on out, we have the data in a buffer, and we 
                // just need to convert it into a form that is more useful
                // Since pointers are used, this whole routine is 'unsafe'
                // It's a small sacrifice to make in order to get this to work.
                // [RBS] Added missing second pointer identifier
                RGNDATAHEADER* header = (RGNDATAHEADER*)bytes;

                if (header->iType == 1)
                {
                    rects = new RECT[header->nCount];

                    // The rectangle data follows the header, so we offset the specified
                    // header size and start reading rectangles.
                    int rectOffset = header->dwSize;
                    for (int i = 0; i < header->nCount; i++)
                    {
                        // simple assignment from the buffer to our array of rectangles
                        // will give us what we want.
                        rects[i] = *((RECT*)((byte*)bytes + rectOffset + (Marshal.SizeOf(typeof(RECT)) * i)));
                    }
                }

            }

            // Return the rectangles
            return rects;
        }
        public static void SetWindowRectangle(IntPtr hwnd, Rectangle rect)
        {
            WinUserApi.MoveWindow(hwnd, rect.X, rect.Y, rect.Width, rect.Height, true);
        }
        public static void SetOwner(IntPtr hwnd, IntPtr hwndOwner)
        {
            WinUserApi.SetWindowLong(hwnd, WindowLongFieldOffset.GWL_HWNDPARENT, hwndOwner);
        }
        public static bool IsKeyPressed(int vkCode)
        {
            if (WinUserApi.GetSystemMetrics(SystemMetrics.SM_SWAPBUTTON) != 0)
            {
                if (vkCode == VirtualKeyCodes.VK_LBUTTON)
                {
                    vkCode = VirtualKeyCodes.VK_RBUTTON;
                }
                else if (vkCode == VirtualKeyCodes.VK_RBUTTON)
                {
                    vkCode = VirtualKeyCodes.VK_LBUTTON;
                }
            }
            return (WinUserApi.GetAsyncKeyState(vkCode) & 0x8000) != 0;
        }
        public static POINT ClientToScreen(IntPtr hwnd, POINT pt)
        {
            WinUserApi.ClientToScreen(hwnd, ref pt);
            return pt;
        }
        public static POINT ScreenToClient(IntPtr hwnd, POINT pt)
        {
            WinUserApi.ScreenToClient(hwnd, ref pt);
            return pt;
        }
        public static Point WorkspaceToScreen(Point pt)
        {
            Screen screen = Screen.FromPoint(pt);
            Point workspaceOffset = new Point();
            workspaceOffset.X = screen.WorkingArea.X - screen.Bounds.X;
            workspaceOffset.Y = screen.WorkingArea.Y - screen.Bounds.Y;
            pt.X += workspaceOffset.X;
            pt.Y += workspaceOffset.Y;
            return pt;
        }
        public static Point ScreenToWorkspace(Point pt)
        {
            Screen screen = Screen.FromPoint(pt);
            Point workspaceOffset = new Point();
            workspaceOffset.X = screen.WorkingArea.X - screen.Bounds.X;
            workspaceOffset.Y = screen.WorkingArea.Y - screen.Bounds.Y;
            pt.X -= workspaceOffset.X;
            pt.Y -= workspaceOffset.Y;
            return pt;
        }
        public static bool IsClass(IntPtr hwnd, String className)
        {
            StringBuilder sb = new StringBuilder(256);
            WinUserApi.GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString() == className;
        }
        public static Bitmap ScaleImage(Bitmap bmp, double xScale, double yScale)
        {
            Bitmap bmpScaled = new Bitmap((int)((double)bmp.Width / xScale), (int)((double)bmp.Height / yScale), PixelFormat.Format32bppArgb);
            Graphics graphics = Graphics.FromImage(bmpScaled);
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(bmp, new Rectangle(Point.Empty, bmpScaled.Size));
            graphics.Dispose();
            return bmpScaled;
        }
        public static POINT GetCursorLocation()
        {
            POINT pt;
            WinUserApi.GetCursorPos(out pt);
            return pt;
        }
        public static POINT GetCursorLocation2()
        {
            POINT pt;
            WinUserApi.GetCursorPos(out pt);
            return pt;
        }

        delegate bool IsWow64ProcessDelegate(IntPtr hProcess, out bool isWow64Process);
        public static bool IsWow64()
        {
            bool isWow64 = false;
            IntPtr functionPtr = WinBaseApi.GetProcAddress(WinBaseApi.GetModuleHandle("kernel32"), "IsWow64Process");
            if (functionPtr != IntPtr.Zero)
            {
                IsWow64ProcessDelegate del = (IsWow64ProcessDelegate)Marshal.GetDelegateForFunctionPointer(functionPtr, typeof(IsWow64ProcessDelegate));
                del(WinBaseApi.GetCurrentProcess(), out isWow64);
            }
            return isWow64;
        }
        public static GUITHREADINFO GetGUIThreadInfo(int tid)
        {
            GUITHREADINFO info = new GUITHREADINFO();
            info.cbSize = Marshal.SizeOf(info);
            WinUserApi.GetGUIThreadInfo(tid, out info);
            return info;
        }
        public static IntPtr[] GetWindowsInZOrder()
        {
            GetWindowsInZOrderCommand cmd = new GetWindowsInZOrderCommand();
            return cmd.Execute();
        }
        private class GetWindowsInZOrderCommand
        {
            public IntPtr[] Execute()
            {
                WinUserApi.EnumWindows(new WNDENUMPROC(GetWindowsInZOrderProc), IntPtr.Zero);
                return Hwnds.ToArray();
            }
            bool GetWindowsInZOrderProc(IntPtr hwnd, IntPtr lParam)
            {
                Hwnds.Add(hwnd);
                return true;
            }
            List<IntPtr> Hwnds = new List<IntPtr>();
        }
        public static MONITORINFO GetMonitorInfo(IntPtr hMonitor)
        {
            MONITORINFO info = new MONITORINFO();
            info.cbSize = Marshal.SizeOf(info);
            WinUserApi.GetMonitorInfo(hMonitor, ref info);
            return info;
        }
        private class GetMonitorHandlesHelper
        {
            public IntPtr[] Execute()
            {
                WinUserApi.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, new MONITORENUMPROC(MonitorEnumProc), IntPtr.Zero);
                return Monitors.ToArray();
            }
            bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData)
            {
                Monitors.Add(hMonitor);
                return true;
            }
            List<IntPtr> Monitors = new List<IntPtr>();
        }
        public static IntPtr[] GetMonitorHandles()
        {
            GetMonitorHandlesHelper cmd = new GetMonitorHandlesHelper();
            return cmd.Execute();
        }
        public static string GetWindowAppId(IntPtr hwnd)
        {
            IPropertyStore propStore = InternalGetWindowPropertyStore(hwnd);

            PropVariant pv;
            propStore.GetValue(ref PropertyKey.PKEY_AppUserModel_ID, out pv);

            var appId = pv.GetValue();
            
            Marshal.ReleaseComObject(propStore);

            return appId;
        }
        public static void SetWindowAppId(IntPtr hwnd, string appId)
        {
            IPropertyStore propStore = InternalGetWindowPropertyStore(hwnd);

            PropVariant pv = new PropVariant();
            pv.SetValue(appId);
            propStore.SetValue(ref PropertyKey.PKEY_AppUserModel_ID, ref pv);

            Marshal.ReleaseComObject(propStore);
        }
        public static void ClearWindowAppId(IntPtr hwnd)
        {
            IPropertyStore propStore = InternalGetWindowPropertyStore(hwnd);

            PropVariant pv = new PropVariant();
            pv.Clear();
            propStore.SetValue(ref PropertyKey.PKEY_AppUserModel_ID, ref pv);

            Marshal.ReleaseComObject(propStore);
        }
        private static IPropertyStore InternalGetWindowPropertyStore(IntPtr hwnd)
        {
            Guid guid = new Guid(ShellApi.IID_IPropertyStore);
            IPropertyStore propStore;
            int rc = ShellApi.SHGetPropertyStoreForWindow(
                hwnd,
                ref guid,
                out propStore);
            if (rc != 0)
                throw Marshal.GetExceptionForHR(rc);
            return propStore;
        }
        public static IntPtr GetFileIcon(string fName)
        {
            IntPtr hImgSmall; //the handle to the system image list
            SHFILEINFO shinfo = new SHFILEINFO();
            hImgSmall = ShellApi.SHGetFileInfo(fName, 0, ref shinfo, (uint)Marshal.SizeOf(shinfo), ShellApi.SHGFI_ICON | ShellApi.SHGFI_SMALLICON);
            return shinfo.hIcon;
        }
        public static void FlashWindow(IntPtr hwnd, uint flags, int count)
        {
            FLASHWINFO fInfo = new FLASHWINFO();

            fInfo.cbSize = Convert.ToUInt32(Marshal.SizeOf(fInfo));
            fInfo.hwnd = hwnd;
            fInfo.dwFlags = flags;
            fInfo.uCount = (uint) count;
            fInfo.dwTimeout = 0;
            WinUserApi.FlashWindowEx(ref fInfo);
        }
    }
    public static class ResourceExtractor
    {
        public static void ExtractResourceToFile(string resourceName, string filename)
        {
            if (!System.IO.File.Exists(filename))
                using (System.IO.Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                using (System.IO.FileStream fs = new System.IO.FileStream(filename, System.IO.FileMode.Create))
                    s.CopyTo(fs);
        }
    }
    /// <summary>
    /// This class adds on to the functionality provided in System.Windows.Forms.ToolStrip.
    /// </summary>
    public class ToolStripEx
        : ToolStrip
    {
        private bool clickThrough = false;

        /// <summary>
        /// Gets or sets whether the ToolStripEx honors item clicks when its containing form does
        /// not have input focus.
        /// </summary>
        /// <remarks>
        /// Default value is false, which is the same behavior provided by the base ToolStrip class.
        /// </remarks>
        public bool ClickThrough
        {
            get
            {
                return this.clickThrough;
            }

            set
            {
                this.clickThrough = value;
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);

            if (this.clickThrough &&
                m.Msg == NativeConstants.WM_MOUSEACTIVATE &&
                m.Result == (IntPtr)NativeConstants.MA_ACTIVATEANDEAT)
            {
                m.Result = (IntPtr)NativeConstants.MA_ACTIVATE;
            }
        }
    }

    internal sealed class NativeConstants
    {
        private NativeConstants()
        {
        }

        internal const uint WM_MOUSEACTIVATE = 0x21;
        internal const uint MA_ACTIVATE = 1;
        internal const uint MA_ACTIVATEANDEAT = 2;
        internal const uint MA_NOACTIVATE = 3;
        internal const uint MA_NOACTIVATEANDEAT = 4;
    }
}
