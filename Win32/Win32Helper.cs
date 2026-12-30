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
        public static bool GetMinMaxAnimation()
        {   ANIMATIONINFO info = new ANIMATIONINFO();
            info.cbSize = (uint) Marshal.SizeOf(typeof(ANIMATIONINFO));
            WinUserApi.SystemParametersInfo(SystemParametersInfoParameters.SPI_GETANIMATION, 0, ref info, 0);
            return info.iMinAnimate != 0;
        }
        // Not saved to the user profile: it is off only for a moment, and must not stay off if the program ends then
        public static void SetMinMaxAnimation(bool enabled)
        {
            ANIMATIONINFO info = new ANIMATIONINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(ANIMATIONINFO));
            info.iMinAnimate = enabled ? 1 : 0;
            WinUserApi.SystemParametersInfo(SystemParametersInfoParameters.SPI_SETANIMATION, 0, ref info, 0);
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
        // without it the place of the hidden icon still closes the window on a double click
        const uint WTNCA_NOSYSMENU = 0x4;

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

        // Left on the windows whose title bar was changed. It stays with the window when this program
        // is killed or crashes, so the next run finds the windows to put right.
        private const string TitleBarChangedProp = "WindowTabs_TitleBarChanged";
        // its values: the window was only moved, or its text and icon were hidden
        private static readonly IntPtr TitleBarMoved = new IntPtr(1), CaptionHidden = new IntPtr(2);

        /// <summary>
        /// Gives the window back the title bar Windows draws: text, icon and, if maximized, position.
        /// </summary>
        public static void RestoreTitleBar(IntPtr hwnd)
        {
            SetCaptionHidden(hwnd, false);
            SetMaximizedTitleBarExtended(hwnd, false);
            // whatever its value: both are set from different threads, and the last one stays
            if (WinUserApi.RemoveProp(hwnd, TitleBarChangedProp) != IntPtr.Zero) RefreshCaptionIcon(hwnd);
        }

        /// <summary>
        /// Windows decides whether to draw the title bar's icon only when the icon changes or the window
        /// is shown, not when it is hidden or allowed again, and redrawing does not help: change the icon
        /// for a moment. The window never stays without one, as others (our tabs too) may be reading it.
        /// </summary>
        private static void RefreshCaptionIcon(IntPtr hwnd)
        {
            IntPtr previous;
            foreach (int type in new[] { IconTypeCodes.ICON_SMALL, IconTypeCodes.ICON_BIG })
            {
                IntPtr icon;
                if (WinUserApi.SendMessageTimeout(hwnd, WindowMessages.WM_GETICON, (IntPtr)type, IntPtr.Zero,
                    SendMessageTimeoutFlags.SMTO_ABORTIFHUNG, 500, out icon) == IntPtr.Zero) return;
                if (icon == IntPtr.Zero) continue;
                IntPtr copy = WinUserApi.CopyIcon(icon);
                if (copy == IntPtr.Zero) return;
                bool changed = SendSetIcon(hwnd, type, copy, out previous);
                if (SendSetIcon(hwnd, type, icon, out previous)) WinUserApi.DestroyIcon(copy);
                // a slow window may still take the copy: put its own icon back after it
                else if (changed || !WinUserApi.IsHungAppWindow(hwnd)) WinUserApi.PostMessage(hwnd, WindowMessages.WM_SETICON, (IntPtr)type, icon);
                return;
            }

            // the icon comes from the window class: give it to the window for a moment. The small one that
            // Windows makes from the big one does not work from another program, so the big one goes first
            IntPtr classIcon = WinUserApi.GetClassLong(hwnd, ClassLongFieldOffset.GCL_HICON);
            if (classIcon == IntPtr.Zero) classIcon = WinUserApi.GetClassLong(hwnd, ClassLongFieldOffset.GCL_HICONSM);
            if (classIcon == IntPtr.Zero) return;
            SendSetIcon(hwnd, IconTypeCodes.ICON_SMALL, classIcon, out previous);
            if (!SendSetIcon(hwnd, IconTypeCodes.ICON_SMALL, IntPtr.Zero, out previous))
                WinUserApi.PostMessage(hwnd, WindowMessages.WM_SETICON, (IntPtr)IconTypeCodes.ICON_SMALL, IntPtr.Zero);
        }

        private static bool SendSetIcon(IntPtr hwnd, int type, IntPtr icon, out IntPtr previous)
        {
            return WinUserApi.SendMessageTimeout(hwnd, WindowMessages.WM_SETICON, (IntPtr)type, icon,
                SendMessageTimeoutFlags.SMTO_ABORTIFHUNG, 500, out previous) != IntPtr.Zero;
        }

        /// <summary>
        /// The windows whose title bar is still changed, by this run of the program or an earlier one.
        /// </summary>
        public static IntPtr[] GetWindowsWithChangedTitleBar()
        {
            return Array.FindAll(GetWindowsInZOrder(), hwnd => WinUserApi.GetProp(hwnd, TitleBarChangedProp) != IntPtr.Zero);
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
                // the window is always put back when it leaves its group
                if (extended && moves.Count >= 4) return;
                moves.Enqueue(now);
            }
            // Windows puts a maximized window back in place when it is moved, so take the
            // maximized state away for the move; that also overwrites the restore position.
            WINDOWPLACEMENT placement = WINDOWPLACEMENT.NewWindowPlacement();
            if (WinUserApi.GetWindowPlacement(hwnd, ref placement) == 0) return;
            if (extended && WinUserApi.GetProp(hwnd, TitleBarChangedProp) == IntPtr.Zero) WinUserApi.SetProp(hwnd, TitleBarChangedProp, TitleBarMoved);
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
            bool wasHidden = WinUserApi.GetProp(hwnd, TitleBarChangedProp) == CaptionHidden;
            if (hidden) WinUserApi.SetProp(hwnd, TitleBarChangedProp, CaptionHidden);
            try
            {
                WTA_OPTIONS options = new WTA_OPTIONS();
                options.Mask = WTNCA_NODRAWCAPTION | WTNCA_NODRAWICON | WTNCA_NOSYSMENU;
                options.Flags = hidden ? options.Mask : 0;
                SetWindowThemeAttribute(hwnd, WTA_NONCLIENT, ref options, Marshal.SizeOf(typeof(WTA_OPTIONS)));
                // showing it again is up to RestoreTitleBar
                if (hidden && !wasHidden) RefreshCaptionIcon(hwnd);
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
        public static void SetWindowAppId(IntPtr hwnd, string appId)
        {
            IPropertyStore propStore = InternalGetWindowPropertyStore(hwnd);

            PropVariant pv = new PropVariant();
            pv.SetValue(appId);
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

}
