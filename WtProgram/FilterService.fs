namespace Bemo
open System

type FilterService() as this =
    let os = OS()
    let blackListedExeNames = 
        let names = Set2(List2(["taskmgr.exe"]))
        if System.Diagnostics.Debugger.IsAttached then names.add("devenv.exe") else names
    // read and written on the main thread only
    let regexCache = System.Collections.Concurrent.ConcurrentDictionary<string, Text.RegularExpressions.Regex>()
    let mutable manuallyGrouped = Set2<IntPtr>()

    member this.includedPaths 
        with get() = Services.settings.getValue("includedPaths").cast<Set2<string>>()
        and set(value) = Services.settings.setValue("includedPaths", box(value))

     member this.excludedPaths 
        with get() = Services.settings.getValue("excludedPaths").cast<Set2<string>>()
        and set(value) = Services.settings.setValue("excludedPaths", box(value))
           
    member this.isTabbingEnabledForAllProcessesByDefault 
        with get() = Services.settings.getValue("enableTabbingByDefault").cast<bool>()
        and set(value) = 
            Services.settings.setValue("enableTabbingByDefault", box(value))
            Services.program.refresh().ignore

    member this.isBanned (window:Window) =
        blackListedExeNames.contains(window.pid.exeName)

    member this.isAppWindowStyle (window:Window) = 
        let style = IntPtr( 
            WindowsStyles.WS_OVERLAPPEDWINDOW &&&
            ~~~WindowsStyles.WS_CAPTION &&&
            ~~~WindowsStyles.WS_THICKFRAME &&&
            ~~~WindowsStyles.WS_SYSMENU
        )
        Win32Helper.IntPtrAnd(window.styleEx, IntPtr(WindowsExtendedStyles.WS_EX_TOOLWINDOW)) = IntPtr.Zero &&
        Win32Helper.IntPtrAnd(window.style, style) = style
    
    member this.isAppWindow (window:Window) =
        let tests = List2([
            fun() -> window.pid.canQueryProcess
            fun() -> this.isAppWindowStyle(window)
            fun() -> window.pid.isCurrentProcess.not
            fun() -> window.isWindow
            fun() -> window.isVisible
            fun() -> window.isTopMost.not
            fun() -> this.isValidOwner(window)
            //Win32 Dialogue class
            fun() -> window.className <> "#32770"
            fun() -> (window.className <> "ApplicationFrameWindow") || not(String.IsNullOrEmpty window.text)
            fun() -> this.isBanned(window).not
            fun() -> this.isOnScreenOrMinimized(window)
            ])
        tests.all(fun pred -> pred()) 

    member this.isValidOwner (window:Window) =
        let owner = window.parent
        if owner.hwnd = IntPtr.Zero then true
        // Delphi and MFC have owner windows w/ zero size.
        else owner.bounds.width = 0

    member this.screenRegion = os.screenRegion

    member this.isOnScreenOrMinimized(window:Window) =
        window.isMinimized || this.screenRegion.containsRect(window.bounds)
    
    member this.getIsTabbingEnabledForProcess(processPath) =
        if this.isTabbingEnabledForAllProcessesByDefault then
            this.excludedPaths.contains(processPath).not
        else
            this.includedPaths.contains(processPath)

    member this.excludedTitlePatterns
        with get() = Services.settings.getValue("excludedTitlePatterns").cast<Set2<string>>()
        and set(value) = Services.settings.setValue("excludedTitlePatterns", box(value))

    member this.excludedClasses
        with get() = Services.settings.getValue("excludedClasses").cast<Set2<string>>()
        and set(value) = Services.settings.setValue("excludedClasses", box(value))

    member this.isExcludedByTitleOrClass(window:Window) =
        let patterns = this.excludedTitlePatterns.items
        let classes = this.excludedClasses
        (classes.items.length > 0 && classes.contains(window.className)) ||
        (patterns.length > 0 &&
            let title = window.text
            patterns.any(fun pattern ->
                // an invalid regex or a timeout simply never matches
                try
                    regexCache.GetOrAdd(pattern, fun p ->
                        Text.RegularExpressions.Regex(p, Text.RegularExpressions.RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(50.0))).IsMatch(title)
                with _ -> false))

    member this.isTabbableWindow(window:Window) =
        (manuallyGrouped.contains(window.hwnd) ||
            (this.getIsTabbingEnabledForProcess(window.pid.processPath) && this.isExcludedByTitleOrClass(window).not)) &&
        this.isAppWindow(window)

    interface IFilterService with
        
        member x.isAppWindow(hwnd) =
            let window = os.windowFromHwnd(hwnd)
            this.isAppWindow(window)

        member x.isAppWindowStyle(hwnd) =
            let window = os.windowFromHwnd(hwnd)
            this.isAppWindowStyle(window)

        member x.isTabbableWindow(hwnd) =
            let window = os.windowFromHwnd(hwnd)
            this.isTabbableWindow(window)

        member x.isTabbingEnabledForAllProcessesByDefault
            with get() = this.isTabbingEnabledForAllProcessesByDefault
            and set(value) = this.isTabbingEnabledForAllProcessesByDefault <- value

        member x.setIsTabbingEnabledForProcess processPath enabled = 
            if this.isTabbingEnabledForAllProcessesByDefault then
                this.excludedPaths <-
                    if enabled then
                        this.excludedPaths.remove processPath
                    else
                        this.excludedPaths.add processPath
            else
                this.includedPaths <-
                    if enabled then
                        this.includedPaths.add processPath
                    else
                        this.includedPaths.remove processPath
                
            Services.program.refresh().ignore

        member x.getIsTabbingEnabledForProcess(processPath) = 
            this.getIsTabbingEnabledForProcess(processPath)

        member x.excludeTitlePattern pattern =
            this.excludedTitlePatterns <- this.excludedTitlePatterns.add pattern
            Services.program.refresh().ignore

        member x.excludeClass className =
            this.excludedClasses <- this.excludedClasses.add className
            Services.program.refresh().ignore

        member x.isManuallyGrouped(hwnd) = manuallyGrouped.contains(hwnd)

        member x.setManuallyGrouped hwnd grouped =
            manuallyGrouped <- if grouped then manuallyGrouped.add hwnd else manuallyGrouped.remove hwnd

