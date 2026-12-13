namespace Bemo
open System
open System.Drawing
open System.Windows.Forms
open System.Diagnostics
open Bemo.Win32.Forms

/// Applies the caption/title bar changes of windows entering or leaving a group off the UI thread
/// (they wait for the window to repaint its frame). Only the latest wish per window counts and
/// the changes run one at a time, so a window that leaves and joins a group again ends up right.
module private WindowFrameChanges =
    let private wanted = System.Collections.Concurrent.ConcurrentDictionary<IntPtr, bool>()
    let private gate = obj()
    let apply (hwnd:IntPtr) (inGroup:bool) =
        wanted.[hwnd] <- inGroup
        ThreadHelper.queueBackground <| fun() ->
            lock gate <| fun() ->
                match wanted.TryGetValue(hwnd) with
                | true, inGroup ->
                    Win32Helper.SetCaptionHidden(hwnd, inGroup)
                    if not inGroup then Win32Helper.SetMaximizedTitleBarExtended(hwnd, false)
                | _ -> ()

type TabStripDecorator(group:WindowGroup) as this =
    let os = OS()
    let Cell = CellScope(false, true)
    let isDraggingCell = Cell.create(false)
    let dragInfoCell = Cell.create(None)
    let dragPtCell = Cell.create(Pt.empty)
    let mutable lastCaptionColor : Color option = None
    let mutable lastCaptionRead : (IntPtr * Rectangle * bool * bool) option = None
    let mutable captionColorRetry : IDisposable option = None
    let mutable placementRetry : IDisposable option = None
    let mutable placementPending = false
    let dropTarget = Cell.create(None)
    let mouseEvent = Event<_>()
    let _ts = TabStrip(this :> ITabStripMonitor)

    do this.init()

    member this.ts = _ts
    member private this.mouse = mouseEvent.Publish
    member private this.init() =
        Services.registerLocal(_ts)
        group.init(this.ts)

        Services.dragDrop.registerTarget(this.ts.hwnd, this:>IDragDropTarget)
    
        dropTarget.set(Some(OleDropTarget(this.ts)))
        
        this.initAutoHide()

        let capturedHwnd = ref None

        this.mouse.Add <| fun(hwnd, btn, action, pt) ->
            match action, btn with
            | MouseDblClick, MouseLeft ->
                group.isIconOnly <- false
                this.beginRename(hwnd)
            | MouseUp, MouseRight ->
                let ptScreen = os.windowFromHwnd(group.hwnd).ptToScreen(pt)
                group.bb.write("contextMenuVisible", true)
                Win32Menu.show group.hwnd ptScreen (this.contextMenu(hwnd))
                group.bb.write("contextMenuVisible", false)
            | MouseDown, _ ->
                capturedHwnd := Some(hwnd)
            | MouseUp, MouseMiddle -> 
                capturedHwnd.Value.iter <| fun capturedHwnd ->
                    if hwnd = capturedHwnd then
                        this.onCloseWindow hwnd
            | _ -> ()
        
        group.bounds.changed.Add <| fun() ->
            this.updateTsPlacementSoon()

        // the title bar placement depends on which window is on top
        group.zorder.changed.Add <| fun() ->
            this.updateTsPlacementSoon()

        group.added.Add <| fun hwnd ->
            // this waits for the window to repaint its frame, which a window that is still starting
            // up may take a while to do; don't hold up the group (and the tab strip) meanwhile
            if this.tabsInTitleBar then
                WindowFrameChanges.apply hwnd true

        group.removed.Add <| fun hwnd ->
            // like in added: waiting for the window to repaint its frame must not block the group
            WindowFrameChanges.apply hwnd false

        // Windows puts a maximized window back in its standard place when its frame changes (as
        // when the app redraws its menu bar); move it again before anything else
        group.topMoving.Add <| fun() ->
            group.zorder.value.tryHead.iter this.extendMaximizedTitleBar

        group.topMoved.Add <| fun() ->
            this.updateTsPlacementSoon()

        this.ts.showNewTabButton <- Services.settings.getValue("showNewTabButton").cast<bool>()
        Services.settings.notifyValue "showNewTabButton" <| fun value ->
            this.invokeAsync <| fun() -> this.ts.showNewTabButton <- value.cast<bool>()

        Services.settings.notifyValue "tabsInTitleBar" <| fun _ ->
            this.invokeAsync <| fun() ->
                this.updateHiddenCaptions()
                if this.tabsInTitleBar.not then
                    group.windows.items.iter <| fun hwnd -> Win32Helper.SetMaximizedTitleBarExtended(hwnd, false)
                this.updateTsPlacement()

        group.exited.Add <| fun() ->
            group.windows.items.iter <| fun hwnd ->
                Win32Helper.SetCaptionHidden(hwnd, false)
                Win32Helper.SetMaximizedTitleBarExtended(hwnd, false)
            Services.dragDrop.unregisterTarget(this.ts.hwnd)

    member private this.tabSlide =
        dragInfoCell.value.map <| fun dragInfo ->
                dragInfo.tab, dragPtCell.value.sub(dragInfo.tabOffset).x

    member private this.updateTsSlide() =
        this.ts.slide <- this.tabSlide

    /// Gives the maximized windows of the group a title bar as high as when they are not
    /// maximized (Windows hides its top above the screen), so the tabs keep their height.
    /// Only windows with a standard title bar, which is where the tabs go.
    member private this.extendMaximizedTitleBars() =
        // the visible top window first
        let top = group.zorder.value.tryHead
        top.iter this.extendMaximizedTitleBar
        group.windows.items.where(fun hwnd -> Some(hwnd) <> top).iter this.extendMaximizedTitleBar

    member private this.extendMaximizedTitleBar hwnd =
        // a window the maximized-full-title-bar mod looks after is left alone anyway (see
        // SetMaximizedTitleBarExtended): skip asking DWM about its title bar
        if this.tabsInTitleBar && WinUserApi.IsZoomed(hwnd) && WinUserApi.GetProp(hwnd, "MaximizedFullTitleBar") = IntPtr.Zero then
            let mutable bounds = Rectangle.Empty
            if Win32Helper.TryGetTitleBarBounds(hwnd, &bounds) then
                Win32Helper.SetMaximizedTitleBarExtended(hwnd, true)

    /// The bounds, the order of the windows and the top window's position change together (one
    /// move changes all three): place the tab strip once for all of them, as soon as they are done
    member private this.updateTsPlacementSoon() =
        if not placementPending then
            placementPending <- true
            this.invokeAsync <| fun() ->
                placementPending <- false
                this.updateTsPlacement()

    member private this.updateTsPlacement() =
        let sw = System.Diagnostics.Stopwatch.StartNew()
        this.extendMaximizedTitleBars()
        let tExtend = sw.ElapsedMilliseconds
        this.updateTsPlacementNow()
        if sw.ElapsedMilliseconds > 15L then
            DbgLog.write(System.DateTime.Now.ToString("HH:mm:ss.fff") + sprintf " tsPlacement total=%d extend=%d\n" sw.ElapsedMilliseconds tExtend)

    member private this.updateTsPlacementNow() =
        if group.bounds.value.IsNone then
            this.ts.visible <- false
        // the KiCad title bar mod takes the maximized state away for a moment while the app redraws
        // its menu bar: the title bar then has the height of a window that is not maximized, and the
        // tabs would take it until the next move; keep them where they are and look again shortly
        elif group.zorder.value.tryHead.exists(fun hwnd -> WinUserApi.GetProp(hwnd, "MaximizedFullTitleBar_Changing") <> IntPtr.Zero) then
            if placementRetry.IsNone then
                placementRetry <- Some(ThreadHelper.cancelablePostBack 20 <| fun() ->
                    placementRetry <- None
                    this.invokeAsync <| fun() -> this.updateTsPlacement())
        // a top window that is hidden (being closed) has no title bar to measure, and the tabs would
        // jump to the window's edge until the next window comes on top
        elif this.tabsInTitleBar && group.zorder.value.tryHead.exists(fun hwnd -> WinUserApi.IsWindowVisible(hwnd).not) then
            ()
        else
            this.ts.setPlacement(this.placement)
            this.ts.visible <- true

    member private this.invokeAsync f = group.invokeAsync f
    member private this.invokeSync f = group.invokeSync f

    member private this.tabsInTitleBar = Services.settings.getValue("tabsInTitleBar").cast<bool>()

    /// The color of the window's title bar, read from the screen just left of its caption
    /// buttons (the tabs leave that spot uncovered). While another window covers that spot,
    /// it is the last color read, or the default title bar color, and it is read again once the
    /// spot shows. Reading the screen waits for DWM (tens of ms): the color is read again only
    /// once the window, its title bar or its active state changes.
    member private this.captionColor (hwnd:IntPtr) (titleBar:Rectangle) =
        let pt = Point(titleBar.Right - Dpi.px 2, titleBar.Y + titleBar.Height / 2)
        let read = Some(hwnd, titleBar, WinUserApi.GetForegroundWindow() = hwnd, FluentTheme.IsSystemLightTheme())
        if read = lastCaptionRead && lastCaptionColor.IsSome then lastCaptionColor.Value
        elif Win32Helper.GetTopLevelWindowFromPoint(pt) = hwnd then
            let color = Win32Helper.GetScreenPixel(pt)
            lastCaptionColor <- Some(color)
            lastCaptionRead <- read
            color
        else
            let rec retryWhenShown() =
                captionColorRetry <- Some(ThreadHelper.cancelablePostBack 1000 <| fun() ->
                    this.invokeAsync <| fun() ->
                        // only place the tabs again (and read the color) once the spot shows
                        if Win32Helper.GetTopLevelWindowFromPoint(pt) = hwnd || group.zorder.value.tryHead <> Some(hwnd) then
                            captionColorRetry <- None
                            this.updateTsPlacement()
                        else retryWhenShown())
            if captionColorRetry.IsNone then retryWhenShown()
            match lastCaptionColor with
            | Some(color) -> color
            | None -> if FluentTheme.IsSystemLightTheme() then Color.FromArgb(0xF3, 0xF3, 0xF3) else Color.FromArgb(0x20, 0x20, 0x20)

    // The part of the top window's title bar left of its caption buttons, for windows
    // that have a standard (DWM-drawn) title bar, with the space to leave left of the tabs.
    member private this.titleBarBounds =
        if this.tabsInTitleBar && group.bounds.value.IsSome then
            group.zorder.value.tryHead.bind <| fun hwnd ->
                let mutable bounds = Rectangle.Empty
                if Win32Helper.TryGetTitleBarBounds(hwnd, &bounds) then
                    let margin, top, right = Dpi.px 3, Dpi.px 2, Dpi.px 4
                    // The window's own icon is drawn even when asked not to, so the tabs must cover it.
                    // A bordered window's icon starts past the margin; a maximized one has no border and
                    // its icon starts at the screen edge, so there the margin is painted over instead.
                    // A maximized window's title bar starts at the screen edge, so the tabs keep some
                    // padding from the screen's left edge.
                    let left, leading, top =
                        // the padding from the screen's left edge matches the one from its top
                        if WinUserApi.IsZoomed(hwnd) then 0, Some(Dpi.px 3, this.captionColor hwnd bounds), top
                        else margin, None, top
                    let rect = Rect(Pt(bounds.X + left, bounds.Y + top), Sz(bounds.Width - left - right, bounds.Height - top))
                    if rect.size.width > 0 && rect.size.height > 0 then Some(rect, leading) else None
                else None
        else None

    member private this.updateHiddenCaptions() =
        let hide = this.tabsInTitleBar
        group.windows.items.iter <| fun hwnd -> Win32Helper.SetCaptionHidden(hwnd, hide)

    member this.placement =
        match this.titleBarBounds with
        | Some(bounds, leading) ->
            {
                showInside = false
                inTitleBar = true
                bounds = bounds
                leading = leading |> Option.map fst |> Option.defaultValue 0
                leadingColor = leading |> Option.map snd |> Option.defaultValue Color.Transparent
            }
        | None -> this.windowEdgePlacement

    member private this.windowEdgePlacement =
        let decorator =  {
            windowBounds = group.bounds.value.def(Rect())
            monitorBounds = Mon.all.map(fun m -> m.workRect)
            decoratorHeight = group.tabAppearance.tabHeight
            decoratorHeightOffset = group.tabAppearance.tabHeightOffset
            decoratorIndentFlipped = group.tabAppearance.tabIndentFlipped
            decoratorIndentNormal = group.tabAppearance.tabIndentNormal
        }
        {
            showInside = decorator.shouldShowInside
            inTitleBar = false
            bounds = decorator.bounds
            leading = 0
            leadingColor = Color.Transparent
        }

    member this.beginRename(hwnd) =
        let tab = Tab(hwnd)
        let textBounds = 
            this.ts.sprite.children.pick <| fun (tabOffset, tabSprite) ->
                let tabSprite = tabSprite :?> TabSprite<Tab>
                if tabSprite.id = tab then 
                    Some(Rect(tabSprite.textLocation.add(tabOffset), tabSprite.textSize))
                else None
        let verticalMargin = 2
        let form = new FloatingTextBox()
        form.textBox.Font <- SystemFonts.MenuFont
        form.Location <- textBounds.location.add(this.placement.bounds.location).add(Pt(0, verticalMargin)).Point
        form.SetSize(textBounds.size.add(Sz(0, -2 * verticalMargin)).Size)
        form.textBox.KeyPress.Add <| fun e ->
            if e.KeyChar = char(Keys.Enter) then
                let newName = form.textBox.Text
                group.setTabName(hwnd, if newName.Length = 0 then None else Some(newName))
                form.Close()
            elif e.KeyChar = char(Keys.Escape) then
                form.Close()
        let tabText = this.ts.tabInfo(Tab(hwnd)).text
        form.textBox.Text <- tabText
        form.textBox.SelectionStart <- 0
        form.textBox.SelectionLength <- tabText.Length
        form.textBox.LostFocus.Add <| fun _ ->
            form.Close()
        group.bb.write("renamingTab", true)
        form.FormClosed.Add <| fun _ ->
            group.bb.write("renamingTab", false)
        form.Show()

    member private this.onCloseWindow hwnd =
        os.windowFromHwnd(hwnd).close()

    member private this.onCloseOtherWindows hwnd =
        group.windows.items.where((<>)hwnd).iter this.onCloseWindow

    member private this.onCloseAllExeWindows exeName =
        let matchesExe hwnd = os.windowFromHwnd(hwnd).pid.exeName = exeName
        group.windows.items.where(matchesExe).iter this.onCloseWindow

    member private this.onCloseAllWindows() =
        group.windows.items.iter this.onCloseWindow

    member private this.contextMenu(hwnd) =
        let checked(isChecked) = if isChecked then List2([MenuFlags.MF_CHECKED]) else List2()
        let grayed(isGrayed) = if isGrayed then List2([MenuFlags.MF_GRAYED]) else List2()
        let iconOnlyItem = CmiRegular({
            text = FluentUI.text (if group.isIconOnly then "MenuExpandTabs" else "MenuShrinkTabs")
            image = None
            click = fun() -> group.isIconOnly <- group.isIconOnly.not
            flags = List2()
        })
        let window = os.windowFromHwnd(hwnd)
        let pid = window.pid
        let exeName = pid.exeName
        let processPath = pid.processPath

        let alignmentItem =
            let currentAlignment = this.ts.getAlignment(this.ts.direction)
            let setAlignment newAlignment = fun() -> 
                this.ts.setAlignment(this.ts.direction, newAlignment)

            let alignmentMenuItem(text,alignment) = CmiRegular({
                text = text
                image = None
                flags = checked(currentAlignment = alignment)
                click = setAlignment alignment
            })
            CmiPopUp({
                text = FluentUI.text "alignment"
                image = None
                items = List2([
                    (FluentUI.text "AlignLeft", TabLeft)
                    (FluentUI.text "AlignCenter", TabCenter)
                    (FluentUI.text "AlignRight", TabRight)
                ]).map(alignmentMenuItem)
            })

        let autoHideItem =
            let isAutoHideEnabledDef = Services.settings.getValue("autoHide").cast<bool>()
            let isEnabled = group.bb.read("autoHide", isAutoHideEnabledDef)
            CmiRegular({
                text = FluentUI.text "MenuAutoHide"
                flags = checked(isEnabled)
                image = None
                click = fun() ->
                    group.bb.write("autoHide", isEnabled.not)
            })

        let newWindowItem = 
            CmiRegular({
                text = FluentUI.text "MenuNewWindow"
                flags = List2()
                image = None
                click = fun() -> Process.Start(ProcessStartInfo(processPath, UseShellExecute = true)) |> ignore
            })

        let combineIconsInTaskbar =
            CmiRegular({
                text = FluentUI.text "MenuCombineIcons"
                image = None
                click = fun() -> Services.desktop.restartGroup(group.hwnd, group.isSuperBarEnabled.not)
                flags = checked(group.isSuperBarEnabled)
            })
        
        let renameTabItem =
            CmiRegular({
                text = FluentUI.text "MenuRenameTab"
                image = None
                flags = List2()
                click = fun() ->
                    this.beginRename(hwnd)
            })
        let restoreTabNameItem =
            CmiRegular({
                text = FluentUI.text "MenuRestoreTabName"
                image = None
                click = fun() -> group.setTabName(hwnd, None)
                flags = List2()
            })

        let removeTabsItem =
            CmiRegular({
                text = String.Format(FluentUI.text "MenuRemoveTabs", exeName)
                image = None
                click = fun() -> Services.filter.setIsTabbingEnabledForProcess processPath false
                flags = List2()
            })

        let isGrouped = Services.program.getAutoGroupingEnabled processPath
        let groupTabsItem =
            CmiRegular({
                text = String.Format(FluentUI.text "MenuGroupTabs", exeName)
                image = None
                click = fun() -> Services.program.setAutoGroupingEnabled processPath isGrouped.not
                flags = checked(isGrouped)
            })
                 
        // exclusions win over manual grouping, so release the window first
        let excludeTitleItem =
            CmiRegular({
                text = FluentUI.text "MenuExcludeTitle"
                image = None
                click = fun() ->
                    Services.filter.setManuallyGrouped hwnd false
                    Services.filter.excludeTitlePattern ("^" + System.Text.RegularExpressions.Regex.Escape(window.text).Replace("\\ ", " ") + "$")
                flags = List2()
            })

        let excludeClassItem =
            CmiRegular({
                text = String.Format(FluentUI.text "MenuExcludeClass", window.className)
                image = None
                click = fun() ->
                    Services.filter.setManuallyGrouped hwnd false
                    Services.filter.excludeClass window.className
                flags = List2()
            })

        let closeTabItem =
            CmiRegular({
                text = FluentUI.text "MenuClose"
                image = None
                click = fun() -> this.onCloseWindow hwnd
                flags = List2()
            })

        let closeOtherTabsItem =
            CmiRegular({
                text = FluentUI.text "MenuCloseOthers"
                image = None
                click = fun() -> this.onCloseOtherWindows hwnd
                flags = List2()
            })

        let closeAllExeTabsItem =
            CmiRegular({
                text = String.Format(FluentUI.text "MenuCloseAllExe", exeName)
                image = None
                click = fun() -> this.onCloseAllExeWindows exeName
                flags = List2()
            })

        let closeAllTabsItem =
            CmiRegular({
                text = FluentUI.text "MenuCloseAll"
                image = None
                click = fun() -> this.onCloseAllWindows()
                flags = List2()
            })

        let managerItem =
            CmiRegular({
                text = FluentUI.text "Settings"
                image = None
                click = fun() -> Services.managerView.show()
                flags = List2()
            })

        List2([
            Some(newWindowItem)
            Some(CmiSeparator)
            Some(iconOnlyItem)
            Some(alignmentItem)
            Some(autoHideItem)
            Some(combineIconsInTaskbar)
            Some(renameTabItem)
            (if group.isRenamed(hwnd) then Some(restoreTabNameItem) else None)
            Some(CmiSeparator)
            Some(closeTabItem)
            Some(closeOtherTabsItem)
            Some(closeAllExeTabsItem)
            Some(closeAllTabsItem)
            Some(CmiSeparator)
            Some(removeTabsItem)
            Some(groupTabsItem)
            Some(excludeTitleItem)
            Some(excludeClassItem)
            Some(CmiSeparator)
            Some(managerItem)
        ]).choose(id)

    member private this.initAutoHide() =
        let callbackRef = ref None
        let isMaximized = Cell.import(group.isMaximized)
        let isMouseOver = Cell.import(group.isMouseOver)
        let propCell(key,def) =
            let cell = Cell.create(group.bb.read(key, def))
            let update() = cell.value <- group.bb.read(key, def)
            group.bb.subscribe key update
            cell

        let isAutoHideEnabledDef = Services.settings.getValue("autoHide").cast<bool>()
        let autoHideCell = propCell("autoHide", isAutoHideEnabledDef)
        let contextMenuVisibleCell = propCell("contextMenuVisible", false)
        let renamingTabCell = propCell("renamingTab", false)
        let isRecentlyChangedZorderCell =
            let cell = Cell.create(false)
            let cbRef = ref None
            group.zorder.changed.Add <| fun() ->
                cell.value <- true
                cbRef.Value.iter <| fun(d:IDisposable) -> d.Dispose()
                cbRef := Some(ThreadHelper.cancelablePostBack 1000 <| fun() ->
                    cell.value <- false
                )
            cell
        Cell.listen <| fun() ->
            let shrink = 
                isMaximized.value && 
                isMouseOver.value.not && 
                isDraggingCell.value.not &&
                autoHideCell.value &&
                contextMenuVisibleCell.value.not &&
                renamingTabCell.value.not &&
                isRecentlyChangedZorderCell.value.not
            callbackRef.Value.iter <| fun(d:IDisposable) -> d.Dispose()
            callbackRef := None
            if shrink then
                callbackRef := Some(ThreadHelper.cancelablePostBack 100 <| fun() ->
                    this.ts.isShrunk <- true
                )
            else
                this.ts.isShrunk <- false

    interface ITabStripMonitor with
        member x.tabClick((btn, tab, part, action, pt)) = 
            let (Tab(hwnd)) = tab
            mouseEvent.Trigger(hwnd, btn, action, pt)
            let ptScreen = os.windowFromHwnd(this.ts.hwnd).ptToScreen(pt)
            match action with
            | MouseDown ->
                group.flashTab(tab, false)
                match btn with
                | MouseRight ->
                    os.windowFromHwnd(group.topWindow).setForeground(false)
                | MouseLeft ->
                    group.tabActivate(tab, false)
                    if part <> TabClose then
                        let dragOffset = pt.sub(this.ts.tabLocation tab)
                        let dragImage = fun() -> this.ts.dragImage(tab)
                        let dragInfo = box({ tab = tab; tabOffset = dragOffset; tabInfo = this.ts.tabInfo(tab)})
                        Services.dragDrop.beginDrag(this.ts.hwnd, dragImage, dragOffset, ptScreen, dragInfo)
                | MouseMiddle ->
                    group.tabActivate(tab, false)
            | _ -> ()
    
        member x.tabActivate((tab)) = 
            group.tabActivate(tab, false)
            
        member x.tabMoved(Tab(hwnd), index) =
            group.onTabMoved(hwnd, index)

        member x.tabClose(Tab(hwnd)) =
            os.windowFromHwnd(hwnd).close()

        // like Groupy: a new window of the active tab's program, opened as a tab of this group
        member x.newTab() =
            if group.windows.count > 0 then
                let processPath = os.windowFromHwnd(group.topWindow).pid.processPath
                Services.program.launchInGroup(group.hwnd, processPath)

        member x.windowMsg(msg) = 
            ()
            
    interface IDragDropTarget with
        member this.dragBegin() =
            this.invokeAsync <| fun() -> 
                isDraggingCell.value <- true
                this.ts.transparent <- false
                
        member this.dragEnter dragInfo pt =
            this.invokeSync <| fun() -> 
                let dragInfo = dragInfo :?> TabDragInfo
                let (Tab(hwnd)) = dragInfo.tab
                let result = 
                    if this.ts.tabs.contains(dragInfo.tab) &&
                        this.ts.tabs.count = 1 then
                        dragPtCell.set(pt)
                        dragInfoCell.set(Some(dragInfo))
                        false
                    else 
                        dragPtCell.set(pt)
                        dragInfoCell.set(Some(dragInfo))
                        this.ts.addTabSlide dragInfo.tab this.tabSlide
                        this.ts.setTabInfo(dragInfo.tab, dragInfo.tabInfo)
                        group.addWindow(hwnd, false)
                        true
                this.updateTsSlide()
                result

        member this.dragMove(pt) =
            this.invokeSync <| fun() ->
                dragPtCell.set(pt)
                this.updateTsSlide()

        member this.dragExit() =
            this.invokeSync <| fun() ->
                match dragInfoCell.value with
                | Some(dragInfo) ->
                    let tab = dragInfo.tab
                    if this.ts.tabs.contains(tab) then
                        this.ts.removeTab(tab)
                        dragInfoCell.set(None)       
                        let (Tab(hwnd)) = tab
                        let window = os.windowFromHwnd(hwnd)
                        group.removeWindow(hwnd)
                        window.hideOffScreen(None)
                | None -> ()
                this.updateTsSlide()

        member this.dragEnd() =
            this.invokeAsync <| fun() ->
                isDraggingCell.value <- false
                this.ts.transparent <- true
                match this.ts.movedTab with
                | Some(tab, index) ->
                    this.ts.moveTab(tab, index)
                | None -> ()
                dragInfoCell.set(None)
                this.updateTsSlide()
