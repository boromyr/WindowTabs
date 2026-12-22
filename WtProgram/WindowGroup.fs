namespace Bemo
open System
open System.Diagnostics
open System.Drawing
open System.Drawing.Imaging
open System.IO
open System.Reflection
open System.Threading
open System.Windows.Forms
open Bemo.Win32.Forms

type WindowGroup(enableSuperBar:bool, plugins:List2<IPlugin>) as this =
    let Cell = CellScope(true)
    let _bb = Blackboard()
    let invoker = InvokerService.invoker
    let _os = OS()
    let addedEvent = Event<_>()
    let movedEvent = Event<IntPtr*int>()
    let removedEvent = Event<_>()
    let exitedEvent = Event<_>()
    let mouseLLEvent = Event<Int32 * Pt * IntPtr>()
    let flashEvent = Event<_>()
    let keyboardLLEvent = Event<Int32 * KBDLLHOOKSTRUCT>()
    let foregroundEvent = Event<_>()
    let topMovedEvent = Event<unit>()
    let topMovingEvent = Event<unit>()
    // the top window's position last handled on a location change
    let mutable lastTopLocation = None
    let iconRetries = System.Collections.Generic.Dictionary<IntPtr, int>()

    let isDestroyed = Cell.create(false)
    let zorderCell = Cell.create(List2<IntPtr>())
    let prevTop = Cell.create(None)
    let placement = Cell.create(None:Option<Rect * OSWindowPlacement>)
    let windowsCell = Cell.create(Set2())
    let _ts = ref None 
    let inMoveSize = Cell.create(false)
    let foregroundCell = Cell.create(_os.foreground.hwnd)
    let prevForegroundCell = ref None
    let isMinimized hwnd = this.os.windowFromHwnd(hwnd).isMinimized
    let hookCleanup = Cell.create(Map2<IntPtr, IDisposable>())
    let shellHookWindow = Cell.create(None)
    let winEventHandler = Cell.create(None)
    let isDraggingCell = Cell.create(false)
    let isDraggingExport = Cell.export <| fun() -> isDraggingCell.value
    let zorderExport = Cell.export <| fun() -> zorderCell.value
    let isVisibleCell = Cell.create(false)

    let isMaximizedExport = Cell.export <| fun() ->
        zorderCell.value.tryHead.exists(fun hwnd -> this.os.windowFromHwnd(hwnd).isMaximized)
 
    let boundsExport = Cell.export <| fun() ->
        placement.value.bind <| fun(rect,placement) -> 
            if isVisibleCell.value then Some(rect) else None

    let isForegroundExport = Cell.export <| fun() ->
        zorderCell.value.any((=) foregroundCell.value)

    member this.isSuperBarEnabled = enableSuperBar

    member this.init(ts:TabStrip) =
        _ts := Some(ts)

        winEventHandler.set(Some(
            _os.setSingleWinEvent WinEvent.EVENT_SYSTEM_FOREGROUND <| fun(hwnd) -> 
                this.main(hwnd, WinEvent.EVENT_SYSTEM_FOREGROUND)))
            
        shellHookWindow.set(Some(_os.registerShellHooks this.shellEvents))
        
            
        isMaximizedExport.init()
        isDraggingExport.init()
        zorderExport.init()
        boundsExport.init()
        isForegroundExport.init()

        this.ts.setTabAppearance(this.tabAppearance)
        Services.settings.notifyValue "tabAppearance" <| fun(_) ->
            this.invokeAsync <| fun() ->
                this.ts.setTabAppearance(this.tabAppearance)

        Cell.listen <| fun() ->
            this.ts.zorder <- zorderCell.value.map(Tab)
            
        Cell.listen <| fun() ->
            this.ts.foreground <- this.foregroundTab
        
        Cell.listen <| fun() ->
            //this is important, we dont' want to leave the parent set to the previous hwnd
            //which was removed, this can cause issues when that window gets added to another
            //group on another thread during drag / drop
            this.setTsParent(if this.isEmpty.not then zorderCell.value.head else IntPtr.Zero)

        Cell.listen <| fun() ->
            this.ts.visible <- isVisibleCell.value

        Services.registerLocal(this)

        plugins.iter <| fun p -> p.init()

    member this.foreground
        with get() = foregroundCell.value
        and set(value) =
            let prev = foregroundCell.value
            if prev <> value then
                foregroundCell.set(value)
                foregroundEvent.Trigger()

    member this.foregroundTab =
        if this.windows.contains(this.foreground) then
            Some(Tab(this.foreground))
        else
            None

    member this.postMouseLL(msg, pt, data) = mouseLLEvent.Trigger(msg, pt, data)
    member this.postKeyboardLL(key, data) = keyboardLLEvent.Trigger(key, data)
    member this.mouseLL = mouseLLEvent.Publish
    member this.keyboardLL = keyboardLLEvent.Publish
    member this.bb = _bb
    member this.ts : TabStrip = _ts.Value.Value
    
    member this.isPointInTs (pt:Pt) =
        let hwnd = Win32Helper.GetTopLevelWindowFromPoint(pt.Point)
        this.ts.hwnd = hwnd

    member this.isPointInGroup (pt:Pt) =
        let hwnd = Win32Helper.GetTopLevelWindowFromPoint(pt.Point)
        this.ts.hwnd = hwnd || this.windows.contains(hwnd)
    
    member this.topWindow = zorderCell.value.head
   

    member this.windows : Set2<IntPtr> = windowsCell.value

    
    member this.tabAppearance = Services.settings.getValue("tabAppearance").cast<TabAppearanceInfo>().scaled

    member private this.withUpdate f =
        Cell.beginUpdate()
        let t0 = System.DateTime.Now
        // an exception in f must not leave the update open: the cells would never notify again
        let mutable t1 = t0
        let result = try f() finally (t1 <- System.DateTime.Now; Cell.endUpdate())
        let t2 = System.DateTime.Now
        if (t2 - t0).TotalMilliseconds > 30.0 then
            DbgLog.write(t2.ToString("HH:mm:ss.fff") + " withUpdate f=" + string (t1 - t0).TotalMilliseconds + " endUpdate=" + string (t2 - t1).TotalMilliseconds + "\n")
        result

    member this.invokeSync f =
        invoker.invoke (fun() -> this.withUpdate f)

    member this.invokeAsync f =
        invoker.asyncInvoke <| fun() -> this.withUpdate f

    member private this.updateIsVisible() =
        isVisibleCell.value <-
            this.isEmpty.not &&
            zorderCell.value.where(isMinimized >> not).tryHead.IsSome &&
            inMoveSize.value.not
            
    member private this.updatePlacements() =
        zorderCell.value.tail.iter(this.adjustWindowPlacement)

    member private this.adjustChildWindows = fun() ->
        this.updatePlacements()
        
    member private this.makeTopWindowForeground() =
        match zorderCell.value.where(isMinimized >> not).tryHead with
        | Some(top) -> 
            let window = this.os.windowFromHwnd(top)
            window.setForeground(false)
        | None -> ()

    member private this.hideChildWindows() =
        zorderCell.value.tail.where(isMinimized >> not).iter(fun window -> this.os.windowFromHwnd(window).hideOffScreen(None))

    member private this.inZorder(windows:List2<IntPtr>) = this.windows.items.sortBy(fun hwnd -> this.os.windowFromHwnd(hwnd).zorder)

    member private this.setZorder(newZorder:List2<_>) =
        if zorderCell.value.list <> newZorder.list then
            prevTop.set(zorderCell.value.tryHead)
            zorderCell.set(newZorder)

    member private this.saveZorder() =
        this.setZorder(this.inZorder(this.windows.items))

    member private this.setWindows(newWindows) =
        windowsCell.set(newWindows)
        this.saveZorder()
        this.updateIsVisible()

    member private this.isEmpty : bool = this.windows.items.isEmpty

    member private this.bringToTop hwnd =
        this.setZorder(zorderCell.value.moveToEnd((=)hwnd))

    member this.isRenamed hwnd = Services.program.getWindowNameOverride(hwnd).IsSome

    member private this.getLastName (text: string) = 
        let separators = [| '\\'; '/' |]
        let parts = text.Split(separators, System.StringSplitOptions.RemoveEmptyEntries)
        if parts.Length > 0 then parts.[parts.Length - 1] else text
    
    member private this.hwndText hwnd = 
        let window = this.os.windowFromHwnd(hwnd)
        let text = Services.program.getWindowNameOverride(hwnd).def(this.getLastName(window.text))
        if System.Diagnostics.Debugger.IsAttached then sprintf "%X - %s" hwnd text else text

    member private this.getTabInfo(hwnd) =
        let window = this.os.windowFromHwnd(hwnd)
        let sw = System.Diagnostics.Stopwatch.StartNew()
        let text = this.hwndText hwnd
        let t1 = sw.ElapsedMilliseconds
        let isRenamed = this.isRenamed hwnd
        let t2 = sw.ElapsedMilliseconds
        let iconSmall = window.iconSmall
        let iconBig = window.iconBig
        DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + sprintf " gti parts text=%d renamed=%d icons=%d\n" t1 (t2 - t1) (sw.ElapsedMilliseconds - t2))
        {
            text = text
            isRenamed = isRenamed
            iconSmall = iconSmall
            iconBig = iconBig
            preview = fun() ->
                try
                    if window.isMinimized then
                        let size = this.placementBounds.size
                        let icon = window.iconBig
                        let iconSize = icon.Size.Sz
                        let img = Img(size)
                        let g = img.graphics
                        g.FillRectangle(SolidBrush(Color.LightGray), Rect(Pt(), size).Rectangle)
                        g.DrawIcon(icon, ((size.width - iconSize.width).float / 2.0).Int32, ((size.height - iconSize.height).float / 2.0).Int32)
                        img
                    else
                        Img(Win32Helper.PrintWindow(hwnd))
                with ex -> Img(Sz(1, 1))
        }
    
    member private this.setTabInfo(hwnd) =
        DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " gti begin\n")
        let ti = this.getTabInfo(hwnd)
        DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " gti end\n")
        this.ts.setTabInfo(Tab(hwnd), ti)
        this.retryIconLater(hwnd, ti)

    /// A window that is busy (still loading) may not answer WM_GETICON in time, and leaves the default
    /// icon on its tab: read it again a few times, until the window gives a real one.
    member private this.retryIconLater(hwnd, ti:TabInfo) =
        if obj.ReferenceEquals(ti.iconSmall, System.Drawing.SystemIcons.Application) then
            let tries = match iconRetries.TryGetValue(hwnd) with | true, n -> n | _ -> 0
            if tries < 5 && this.windows.contains(hwnd) then
                iconRetries.[hwnd] <- tries + 1
                async {
                    do! Async.Sleep(500 <<< tries)
                    this.invokeAsync <| fun() -> if this.windows.contains(hwnd) then this.setTabInfo hwnd
                } |> Async.Start
        else iconRetries.Remove(hwnd) |> ignore

    member private this.setTsParent(parentHwnd) =
        this.os.windowFromHwnd(this.ts.hwnd).setParent(this.os.windowFromHwnd(parentHwnd))
        
    member this.isIconOnly 
        with get() = this.ts.isIconOnly
        and set(value) = this.ts.isIconOnly <- value

    member this.hwnd = this.ts.hwnd

    member private this.os : OS = _os
       
    member private this.windowCount = this.windows.count

    member this.placementBounds : Rect = placement.value.map(fst).def(Rect())

    member private this.isTop(hwnd) = zorderCell.value.where(isMinimized >> not).tryHead = Some(hwnd)

    /// false when the KiCad title bar mod was moving the window meanwhile: it does so from the
    /// app's own thread, taking the maximized state away for a moment, so what was read may show a
    /// restored window; nothing is saved then, and the mod reports a location change once done
    member private this.saveTopWindowPlacement() =
        let window = this.os.windowFromHwnd(zorderCell.value.head)
        let modChanging() = WinUserApi.GetProp(window.hwnd, "MaximizedFullTitleBar_Changing") <> IntPtr.Zero
        let modChanges() = WinUserApi.GetProp(window.hwnd, "MaximizedFullTitleBar_Changes")
        let changes = modChanges()
        if modChanging() then false
        elif window.isMinimized.not && this.os.isOnScreen(window.bounds) then
            let bounds = 
                if window.isMaximized then
                    //windows are placed slightly off screen when maximized, get the bounds of the monitor instead
                    match Mon.fromHwnd(window.hwnd) with
                    | Some(mon) -> mon.workRect.move(-1,-1)
                    | None -> window.bounds
                else window.bounds
            let wp = window.placement
            if modChanging() || modChanges() <> changes then false
            else
                placement.set(Some(bounds, wp))
                true
        else true
           
    member private this.adjustWindowPlacement(hwnd) =
        let window = this.os.windowFromHwnd(hwnd)
        if placement.value.IsSome then
            let bounds,wp = placement.value.Value
            DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " adjust child=" + string hwnd + " cmd=" + string window.placement.showCmd + " wp=" + string wp.showCmd + " b=" + string bounds + "\n")
            //if you remove this check, then when you drag a window into an Aero Snapp'ed window
            //the dragged in window will be placed at the restore location for the target, instead of
            //at its snapped location - this is because GetWindowPlacement rcNormal is the restore
            //location for snapped windows
            if  wp.showCmd = ShowWindowCommands.SW_SHOWNORMAL &&
                window.placement.showCmd = ShowWindowCommands.SW_SHOWNORMAL
                then
                window.move(bounds)
            else
                // posted to the window's own thread: a slow app (KiCad repaints for ~200ms) must not
                // hold up the group, which would leave the new window on screen without its tab strip
                let wp = {wp with flags = wp.flags ||| WindowPlacementFlags.WPF_ASYNCWINDOWPLACEMENT}
                if window.placement.showCmd = ShowWindowCommands.SW_SHOWMINIMIZED then
                    window.setPlacement({wp with showCmd = ShowWindowCommands.SW_SHOWMINIMIZED})
                else
                    let current = window.placement
                    // a window already maximized on the same monitor is left alone, whatever its restore
                    // position: placing it again puts it back at the standard maximized place, so it (and
                    // apps that adjust it, like the KiCad mod) moves and resizes visibly once more
                    // the KiCad title bar mod takes the maximized state away for a moment while
                    // it moves the window: read then, it looks restored, and maximizing it again
                    // makes Windows put it back where the mod moves it from
                    let modChanging = WinUserApi.GetProp(hwnd, "MaximizedFullTitleBar_Changing") <> IntPtr.Zero
                    let alreadyPlaced =
                        (current.showCmd = wp.showCmd || modChanging) &&
                        wp.showCmd = ShowWindowCommands.SW_SHOWMAXIMIZED &&
                        (Mon.fromHwnd(hwnd).map(fun m -> m.workRect.record) = Mon.fromHwnd(this.topWindow).map(fun m -> m.workRect.record))
                    if alreadyPlaced.not then
                        if current.showCmd = ShowWindowCommands.SW_SHOWMAXIMIZED &&
                            wp.showCmd = ShowWindowCommands.SW_SHOWMAXIMIZED then
                            //maximized windows won't move from one monitor to another by setting placement alone,
                            //need to first move to the new bounds, then set placement
                            window.move(bounds)
                        window.setPlacement(wp)
                     
    member this.setTabName(hwnd,name) =
        Services.program.setWindowNameOverride(hwnd, name)
        this.setTabInfo(hwnd)

    member this.isMaximized = isMaximizedExport :> ICellOutput<bool>

    member this.isMouseOver = this.ts.isMouseOver

    member this.isDragging = isDraggingExport :> ICellOutput<bool>

    member this.flashTab(tab, flash) =
        flashEvent.Trigger(tab, flash)
        this.ts.setTabBgColor(tab, if flash then Some(this.tabAppearance.tabFlashBgColor) else None)
        
    member this.shellEvents(hwnd, evt) = this.invokeAsync <| fun() ->
        Cell.beginUpdate()
        match evt with
        | ShellEvent.HSHELL_FLASH ->
            //don't flash if its only a single window in the group
            if this.windows.contains(hwnd) &&
               this.windows.count > 1 then
                this.flashTab(Tab(hwnd), true)
        | ShellEvent.HSHELL_REDRAW ->
            if this.windows.contains(hwnd) then
                this.flashTab(Tab(hwnd), false)
        | ShellEvent.HSHELL_WINDOWACTIVATED 
        | ShellEvent.HSHELL_RUDEAPPACTIVATED ->
            if this.windows.contains(hwnd) then
                this.saveZorder()
        | _ -> ()
        Cell.endUpdate()
        

    member this.onEnterMoveSize() =
        inMoveSize.set(true)
        this.hideChildWindows()
        this.updateIsVisible()

    member this.onExitMoveSize() =
        inMoveSize.set(false)
        this.saveTopWindowPlacement() |> ignore
        this.adjustChildWindows()
        this.makeTopWindowForeground()
        this.updateIsVisible()

    member this.main(hwnd, evt) = this.invokeAsync <| fun() ->
      let t0 = System.DateTime.Now
      this.withUpdate <| fun() ->
        this.mainBody(hwnd, evt)
      if (System.DateTime.Now - t0).TotalMilliseconds > 30.0 then
          DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " main " + string evt + " " + string (System.DateTime.Now - t0).TotalMilliseconds + "\n")

    member private this.mainBody(hwnd, evt) =
        match evt with
        | WinEvent.EVENT_SYSTEM_MINIMIZESTART -> 
            if this.windows.contains(hwnd) then
                let needsMinimized = zorderCell.value.any <| fun hwnd -> 
                    this.os.windowFromHwnd(hwnd).isMinimized.not
                if needsMinimized then  
                    this.minimizeAll()
                    this.os.setZorder(zorderCell.value.moveToEnd((=)hwnd))
                this.updateIsVisible()
        //this happens when a window is restored from minimize
        | WinEvent.EVENT_SYSTEM_MINIMIZEEND ->
            if this.windows.contains(hwnd) then
                let needsRestore = zorderCell.value.any <| fun hwnd -> 
                    this.os.windowFromHwnd(hwnd).isMinimized
                if needsRestore then  
                    this.restoreAll()
                    this.os.setZorder(zorderCell.value.moveToEnd((=)hwnd))
                this.updateIsVisible()      
                //foreground status may have changed
                this.foreground <- this.os.foreground.hwnd
        | WinEvent.EVENT_OBJECT_REORDER ->
            this.saveZorder()
        | WinEvent.EVENT_OBJECT_NAMECHANGE ->
            if  this.windows.contains(hwnd) &&
                //some windows (e.g. chrome on GoogleAnalitics page) fire namechange constantly as they are resized
                inMoveSize.value.not 
                then
                this.setTabInfo hwnd
        | WinEvent.EVENT_SYSTEM_MOVESIZESTART ->
            if this.isTop(hwnd) then
                this.onEnterMoveSize()

        | WinEvent.EVENT_SYSTEM_MOVESIZEEND ->
            if this.isTop(hwnd) then 
                this.onExitMoveSize()

        //this is here to detect transitions between maximized and
        //restored (both directions). MOVESIZE does not get triggered in this case
        //however, we need to be careful because some apps (Skype.exe) will trigger this
        //event when they loose focus, we don't want to automatically give them focus in this case
        //so make sure that the window HAD focus before reapplying it
        | WinEvent.EVENT_OBJECT_LOCATIONCHANGE ->
            if this.isTop(hwnd) && inMoveSize.value.not then
                //you can miss EVENT_SYSTEM_MOVESIZESTART events
                //when a window is created and is immediatly in move size, we subscribe
                //to the event too late (Chrome tab dragging is prime example)
                //could be solved by subscribing only once for MOVESIZESTART gobally for all hwnds
                //but instead, to keep it simple, we just check on all location changes if its in move size
                let window = this.os.windowFromHwnd(hwnd)
                // Lining the other windows up and activating the top one makes some apps (KiCad, with
                // its title bar mod) report a location change again without moving: reacting to those
                // keeps the windows moving in a loop, so only a real move or resize is handled
                let location = Some(hwnd, window.bounds.record, window.placement.showCmd)
                if window.isInMoveSize then
                    this.onEnterMoveSize()
                // the KiCad title bar mod takes the maximized state away for a moment while it moves or
                // redraws the window: read then, the window looks restored and the other windows would be
                // restored to match; the mod reports a location change again once the state is back
                elif WinUserApi.GetProp(hwnd, "MaximizedFullTitleBar_Changing") <> IntPtr.Zero then
                    DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " locchg changing top=" + string hwnd + "\n")
                elif location = lastTopLocation then
                    DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " locchg same top=" + string hwnd + "\n")
                else
                    lastTopLocation <- location
                    // before the slower work below, so a title bar put back by Windows is fixed quickly
                    DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " locchg top=" + string hwnd + " fg=" + string this.os.foreground.hwnd + " max=" + string window.isMaximized + " r=" + string window.bounds + "\n")
                    topMovingEvent.Trigger()
                    let isForeground = this.os.foreground.hwnd = hwnd
                    if this.saveTopWindowPlacement() then
                        this.adjustChildWindows()
                        DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " locchg adjusted\n")
                        if isForeground then
                            this.makeTopWindowForeground()
                        this.foreground <- this.os.foreground.hwnd
                        DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " locchg foreground\n")
                        isMaximizedExport.update()
                        DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " locchg export\n")
                        topMovedEvent.Trigger()
                        DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " locchg topMoved\n")
                    else
                        lastTopLocation <- None
                        DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " locchg torn top=" + string hwnd + "\n")
        | WinEvent.EVENT_SYSTEM_FOREGROUND ->
            this.foreground <- hwnd
            this.saveZorder()
        | _ -> ()
      
    member this.addWindow(hwnd:IntPtr, withDelay:bool) : unit =
      // a new window is given a moment to finish starting, without blocking the UI thread
      if withDelay then ThreadHelper.cancelablePostBack 250 (fun() -> this.addWindow(hwnd, false)) |> ignore
      else this.withUpdate <| fun() ->
       if this.windows.contains(hwnd).not then
            let conflateEvents = Set2(List2([WinEvent.EVENT_SYSTEM_MINIMIZESTART; WinEvent.EVENT_SYSTEM_MINIMIZEEND]))
            let window = this.os.windowFromHwnd(hwnd)
            this.setWindows(this.windows.add hwnd)
            // a window put back in the group (KiCad hides and shows an editor again while closing it)
            // may be where it was last seen on top: its next move must not be taken for that one
            lastTopLocation <- None
            if prevTop.value.IsNone then
                prevTop.set(Some(hwnd))
                this.saveTopWindowPlacement() |> ignore
            let registerEvent evt = 
                let handler = fun() -> this.main(hwnd, evt)
                let handler =
                    if conflateEvents.contains(evt) then Helper.conflate (TimeSpan(0,0,1)) handler
                    else handler
                window.setWinEventHook evt handler
            let hooks = 
                List2([
                    WinEvent.EVENT_OBJECT_NAMECHANGE
                    WinEvent.EVENT_OBJECT_LOCATIONCHANGE
                    WinEvent.EVENT_SYSTEM_MOVESIZESTART
                    WinEvent.EVENT_SYSTEM_MOVESIZEEND
                    WinEvent.EVENT_SYSTEM_MINIMIZESTART
                    WinEvent.EVENT_SYSTEM_MINIMIZEEND
                ]).map(registerEvent)
            let dispose = 
                {
                    new IDisposable with
                        member this.Dispose() = hooks.iter(fun h -> h.Dispose())
                }
            hookCleanup.map(fun hooks -> hooks.add hwnd dispose)
            DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " hooks done\n")
            // A window that is still starting up can take ~1s to answer for its icon. Show the tab at
            // once with its title and its class icon (both read without asking the app, so they never
            // wait), and fill in its own icon right after: the tab is never drawn empty first.
            let window = this.os.windowFromHwnd(hwnd)
            this.ts.setTabInfo(Tab(hwnd), { text = this.hwndText hwnd; isRenamed = this.isRenamed hwnd
                                            iconSmall = window.classIcon IconTypeCodes.ICON_SMALL
                                            iconBig = window.classIcon IconTypeCodes.ICON_BIG
                                            preview = fun() -> Img(Sz(1, 1)) })
            DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " setTabInfo done\n")
            for delay in [1; 1000] do
                ThreadHelper.cancelablePostBack delay (fun() ->
                    if this.windows.contains(hwnd) then this.setTabInfo hwnd) |> ignore

            // move the window into place before the tab strip shows, so it is resized only once
            this.adjustWindowPlacement(hwnd)
            (DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " " + "addTab begin" + "\n"))
            this.ts.addTab(Tab(hwnd))
            (DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " " + "addTab end" + "\n"))
            this.restoreTabOrderWhenTitled(hwnd, 0)
            (DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " " + "restore end" + "\n"))
            addedEvent.Trigger(hwnd)
            // A newly opened window is usually already in the foreground; give it the tab strip
            // now instead of waiting for the next z-order event, so it isn't seen without tabs.
            if this.os.foreground.hwnd = hwnd then
                DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " zorder begin\n")
                this.saveZorder()
                DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " setTsParent begin\n")
                this.setTsParent(hwnd)
                DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " setTsParent end\n")

    member this.removeWindow(hwnd) = this.withUpdate <| fun() ->
        if this.windows.contains(hwnd) then    
            //CASE 777 - chrome windows can close when you merge a single chrome tab
            //into another chrome group, need to exit the move/size and restore windows on screen in this case
            if inMoveSize.value then
                this.onExitMoveSize()
            let window = this.os.windowFromHwnd(hwnd)
            DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " removeWindow begin\n")
            this.ts.removeTab(Tab(hwnd))
            this.setWindows(this.windows.remove hwnd)
            lastTopLocation <- None
            DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " removeWindow setWindows done\n")
            hookCleanup.value.find(hwnd).Dispose()
            hookCleanup.map(fun hooks -> hooks.remove(hwnd))
            DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " removeWindow hooks disposed\n")
            removedEvent.Trigger(hwnd)
            DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + " removeWindow end\n")    
    member this.activateIndex(index, force) =
        let nextTab = this.ts.lorder.tryAt(index)
        nextTab.iter <| fun(nextTab) ->
            this.tabActivate(nextTab, force)

    member this.switchWindow(next,force) = 
        if this.windowCount > 1 then
            let lorder = this.ts.lorder
            let max = lorder.count - 1
            let top = zorderCell.value.tryHead
            top.iter <| fun top ->
                (lorder.tryFindIndex((=)(Tab(top)))).iter <| fun index ->
                    let targetIndex = if next then index + 1 else index - 1
                    let targetIndex = 
                        if targetIndex > max then 0
                        elif targetIndex < 0 then max
                        else targetIndex
                    this.activateIndex(targetIndex, force)
                        
    member this.destroy() =
        if isDestroyed.value.not then
            isDestroyed.set(true)
            this.ts.destroy()
            shellHookWindow.value.iter <| fun d -> d.Dispose()
            winEventHandler.value.iter <| fun d -> d.Dispose()
            exitedEvent.Trigger()
            (invoker :> IDisposable).Dispose()

   

    member private this.suppressAnimation f = fun() ->
        let hasAnimation = Win32Helper.GetMinMaxAnimation()
        if hasAnimation then
            Win32Helper.SetMinMaxAnimation(false)
        f()
        if hasAnimation then
            Win32Helper.SetMinMaxAnimation(true)

    member this.minimizeAll = this.suppressAnimation <| fun() ->
        zorderCell.value.reverse.iter <| fun hwnd ->
            let window = this.os.windowFromHwnd(hwnd)
            if window.isMinimized.not then
                window.showWindow(ShowWindowCommands.SW_SHOWMINNOACTIVE)
        
    member this.restoreAll = this.suppressAnimation <| fun() ->
        zorderCell.value.iter <| fun hwnd ->
            let window = this.os.windowFromHwnd(hwnd)
            if window.isMinimized then
                window.showWindow(ShowWindowCommands.SW_SHOWNOACTIVATE)
        
    member this.tabActivate(Tab(hwnd), force) =
        let window = this.os.windowFromHwnd(hwnd)
        // Hand the tab strip to the new window first: owned windows are raised with their owner,
        // otherwise the strip is briefly covered when it sits inside the window's title bar.
        this.setTsParent(hwnd)
        window.setForegroundOrRestore(force)
        window.bringToTop()

    member private this.tabPath(Tab(hwnd)) = this.os.windowFromHwnd(hwnd).pid.processPath

    /// Program path plus the part of the title after the last dash, so a program's windows (e.g. KiCad's editors) stay distinct.
    member private this.tabKey(Tab(hwnd) as tab) =
        let title = this.os.windowFromHwnd(hwnd).text
        let i = [" — "; " – "; " - "] |> List.map (fun d -> title.LastIndexOf(d: string)) |> List.max
        this.tabPath tab + "|" + (if i >= 0 then title.Substring(i + 3) else title)

    member private this.rememberedPaths = Services.settings.getValue("rememberOrderPaths").cast<Set2<string>>()

    /// Pairs each path with how many times it already appeared before it in the list.
    member private this.numbered(paths:string list) =
        paths |> List.mapi (fun i p -> (p, paths |> List.take i |> List.filter ((=) p) |> List.length))

    /// Saves this group's window order (one entry per window); saved entries of windows not open now go after it.
    member private this.saveTabOrder() =
        let remembered = this.rememberedPaths
        let current = this.ts.lorder.where(fun t -> remembered.contains(this.tabPath t)).map(this.tabKey).list
        if current.IsEmpty.not then
            let extras =
                (Services.settings.getValue("tabOrder").cast<List2<string>>()).list
                |> this.numbered
                |> List.filter (fun (p, n) -> n >= (current |> List.filter ((=) p) |> List.length))
                |> List.map fst
            Services.settings.setValue("tabOrder", box(List2(current @ extras)))

    /// A new tab goes after the tabs that came before it last time, so reopening windows rebuilds the old order.
    /// A window may be added before it has a title; wait (up to ~3s) so its key is meaningful.
    member private this.restoreTabOrderWhenTitled(hwnd, attempt) =
        let titled = String.IsNullOrWhiteSpace(this.os.windowFromHwnd(hwnd).text) |> not
        if titled || attempt >= 10 then this.restoreTabOrder(hwnd)
        else
            ThreadHelper.cancelablePostBack 300 (fun() ->
                if this.windows.contains(hwnd) then this.restoreTabOrderWhenTitled(hwnd, attempt + 1)) |> ignore

    member private this.restoreTabOrder(hwnd) =
        let tab = Tab(hwnd)
        let path = this.tabPath tab
        if this.rememberedPaths.contains(path) then
            let saved = (Services.settings.getValue("tabOrder").cast<List2<string>>()).list |> this.numbered
            let rankOf key = saved |> List.tryFindIndex ((=) key) |> Option.defaultValue Int32.MaxValue
            let others = this.ts.lorder.where((<>) tab).map(this.tabKey).list |> this.numbered
            let key = this.tabKey tab
            let mine = (key, others |> List.filter (fst >> (=) key) |> List.length)
            let rank = rankOf mine
            if rank = Int32.MaxValue then this.saveTabOrder()
            else
                let index = others |> List.filter (fun k -> rankOf k < rank) |> List.length
                if index < others.Length then this.ts.moveTab(tab, index)

    member this.onTabMoved(hwnd, index) =
        this.saveTabOrder()
        movedEvent.Trigger(hwnd, index)

    member x.exited = exitedEvent.Publish
    member this.bounds = boundsExport :> ICellOutput<_>
    member this.isForeground = isForegroundExport :> ICellOutput<_>
    member this.zorder = zorderExport :> ICellOutput<_>
    member this.added = addedEvent.Publish
    member this.moved = movedEvent.Publish
    member this.foregroundChanged = foregroundEvent.Publish
    /// The top window moved or changed size, other than by the user dragging it.
    member this.topMoved = topMovedEvent.Publish
    /// Like topMoved, but before the group lines its other windows up with the top one.
    member this.topMoving = topMovingEvent.Publish
    member this.flash = flashEvent.Publish
    member this.removed = removedEvent.Publish
    member this.lorder = this.ts.lorder.map(fun(Tab(hwnd)) -> hwnd)
