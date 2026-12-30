//namespace Bemo
open Bemo
open System
open System.Collections.Generic
open System.Drawing
open System.Diagnostics
open System.IO
open System.Text
open System.Reflection
open System.Runtime.InteropServices
open System.Threading
open System.Windows.Forms
open Microsoft.FSharp.Reflection
open Bemo.Win32
//open Bemo.Licensing
open Newtonsoft.Json
open Newtonsoft.Json.Linq
open Microsoft.Win32

type Program() as this =
    // set by installer\release.ps1 (Version in WtProgram.fsproj)
    let version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3)
    let isStandAlone = System.Diagnostics.Debugger.IsAttached 

    let Cell = CellScope()
    let os = OS()
    let invoker = InvokerService.invoker
    let taskSwitchCell = Cell.create(None)
    let isTabMonitoringSuspendedCell = Cell.create(false)

    // case 727 outlook calendar items appear behind outlook main window
    let delayTabExeNames = Set2(List2(["outlook.exe"]))

    let settingsManager = Settings(isStandAlone)
    // UI language: "auto" keeps the Windows display language; resources are looked up per thread.
    do
        match Services.settings.getValue("language").cast<string>() with
        | "auto" | null | "" -> ()
        | code ->
            try
                let culture = System.Globalization.CultureInfo(code)
                System.Globalization.CultureInfo.DefaultThreadCurrentUICulture <- culture
                System.Threading.Thread.CurrentThread.CurrentUICulture <- culture
            with _ -> ()

    let inShutdown = Cell.create(false)
    let isSubscribed = Cell.create(Map2<IntPtr,IDisposable>())
    let isDroppedAndAwaitingGrouping = Cell.create(Set2())
    let hiddenSince = Dictionary<IntPtr, DateTime>()
    // KiCad hides its other windows for over a second while it opens a footprint or symbol editor
    let hiddenGraceMs = 2000
    let windowNameOverride = Cell.create(Map2())
    let windowTabColor = Cell.create(Map2())
    let launcher = Launcher()
   
    // Also writes the settings file on the first run: some defaults differ once there is one.
    do settingsManager.update <| fun s -> { s with version = version }

    let registerShellHooks =
        os.registerShellHooks <| fun (_, shellEvent) ->
            match shellEvent with
            | ShellEvent.HSHELL_WINDOWCREATED
            | ShellEvent.HSHELL_WINDOWDESTROYED -> this.updateAppWindows()
            | _ -> ()


    let hotKeyInfo = Map2(List2([
        ("prevTab", (3621, fun (g:IGroup) -> g.switchWindow(false, false)))
        ("nextTab", (3623, fun g -> g.switchWindow(true, false)))
        ]))
        
    let hotKeyManager = HotKeyManager()

    do
        Desktop(this :> IDesktopNotification).ignore
        this.registerHotKeys()
        this.updateTaskSwitcher(Services.settings.getValue("replaceAltTab"))
        (Services.settings.notifyValue "replaceAltTab" this.updateTaskSwitcher).ignore
        Services.desktop.groupExited.Add <| fun _ -> invoker.asyncInvoke(fun() -> this.updateAppWindows())
        Services.desktop.groupRemoved.Add <| fun _ -> invoker.asyncInvoke(fun() -> this.updateAppWindows())
    
    member this.desktop = Services.desktop
    member this.isTabMonitoringSuspended
        with get() = isTabMonitoringSuspendedCell.value
        and set(value) = isTabMonitoringSuspendedCell.set(value)

    member this.isAppWindow(window:Window) =
        Services.filter.isAppWindow(window.hwnd)

    member this.isTabbableWindow(window:Window) = 
        Services.filter.isTabbableWindow(window.hwnd)

    member this.isAppWindowStyle(window:Window) =
        Services.filter.isAppWindowStyle(window.hwnd)

    member this.tryDropped(window:Window) =
        if isDroppedAndAwaitingGrouping.value.contains(window.hwnd) then Some(None) else None

    member this.tryAutoGroup(window:Window) =
        if (this :> IProgram).getAutoGroupingEnabled(window.pid.processPath) then
            let hwndZorders = this.hwndZorders()
            let groups = this.desktop.groups
            let groups = groups.where(fun g-> g.windows.count > 0).sortBy(fun g -> g.windows.map(fun hwnd -> hwndZorders.tryFind(hwnd).def(Int32.MaxValue)).minBy(id))
            let group = groups.tryFind(fun g -> g.windows.map(fun hwnd -> os.windowFromHwnd(hwnd).pid.processPath).contains((=) window.pid.processPath))
            Some(group)
        else None

    member this.updateAppWindows() =
        if this.desktop.isDragging.not then
            if inShutdown.value.not then
                this.forgetClosedWindows()
                os.windowsInZorder.iter <| fun window ->
                    this.ensureWindowIsSubscribed(window)
                    if this.isTabMonitoringSuspended.not then
                        this.ensureWindowIsGrouped(window)
                if this.isTabMonitoringSuspended.not then
                    this.releaseLoneManualWindows()
                this.destroyEmptyGroups()
                this.removeUntabableWindows()
            else
                this.destroyEmptyGroups()
                this.removeUntabableWindows()

        this.exitIfNeeded()

    /// Drops what is kept for windows that no longer exist: it would pile up, and Windows may give
    /// the same handle to a new window, which would take over the closed one's tab name.
    member this.forgetClosedWindows() =
        let isClosed hwnd = WinUserApi.IsWindow(hwnd).not
        isSubscribed.value.items.iter <| fun (hwnd, hooks) ->
            if isClosed hwnd then
                hooks.Dispose()
                isSubscribed.map(fun s -> s.remove hwnd)
        windowNameOverride.value.items.iter <| fun (hwnd, _) ->
            if isClosed hwnd then windowNameOverride.map(fun names -> names.remove hwnd)
        windowTabColor.value.items.iter <| fun (hwnd, _) ->
            if isClosed hwnd then windowTabColor.map(fun colors -> colors.remove hwnd)

    member this.ensureWindowIsSubscribed(window:Window) =
        let hwnd = window.hwnd
        if  isSubscribed.value.contains(hwnd).not &&
            window.pid.isCurrentProcess.not &&
            this.isAppWindowStyle(window)
            then
            let registerEvent evt =
                window.setWinEventHook evt (fun() -> this.updateAppWindows())
            let hooks = List2([WinEvent.EVENT_OBJECT_SHOW;WinEvent.EVENT_OBJECT_HIDE]).map(registerEvent)
            let dispose = {
                new IDisposable with
                    member this.Dispose() =
                        hooks.iter(fun h -> h.Dispose())
                }
            isSubscribed.map(fun s -> s.add hwnd dispose)

    member this.ensureWindowIsGrouped(window) =
        if this.isTabbableWindow(window) && this.isInGroup(window.hwnd).not then
            this.addWindowToGroup(window)

    /// A window grouped by hand goes back to having no tabs once it is the only one left in its group.
    member this.releaseLoneManualWindows() =
        this.desktop.groups.iter <| fun gi ->
            if gi.windows.count = 1 && Services.filter.isManuallyGrouped(gi.windows.head) then
                Services.filter.setManuallyGrouped (gi.windows.head) false

    member this.destroyEmptyGroups() =
        this.desktop.groups.iter <| fun gi ->
        if gi.windows.isEmpty && launcher.isLaunching(gi).not then
            gi.destroy()

    /// A window only hidden keeps its tab for a moment: apps show it again right away (KiCad,
    /// closing an editor, hides it, shows it and destroys it), and taking the tab away and back
    /// moves and redraws the group twice
    member this.removeUntabableWindows() =
        // windows destroyed after being hidden left their groups another way
        hiddenSince.Keys |> Seq.filter (WinUserApi.IsWindow >> not) |> Seq.toList |> List.iter (hiddenSince.Remove >> ignore)
        this.desktop.groups.iter <| fun gi ->
            gi.windows.iter <| fun hwnd ->
                if this.isTabbableWindow(os.windowFromHwnd(hwnd)) then hiddenSince.Remove(hwnd) |> ignore
                elif WinUserApi.IsWindow(hwnd) && hiddenSince.ContainsKey(hwnd).not then
                    hiddenSince.[hwnd] <- DateTime.Now
                    ThreadHelper.cancelablePostBack hiddenGraceMs (fun() -> this.refresh()) |> ignore
                elif WinUserApi.IsWindow(hwnd).not || (DateTime.Now - hiddenSince.[hwnd]).TotalMilliseconds >= float hiddenGraceMs then
                    hiddenSince.Remove(hwnd) |> ignore
                    if WinUserApi.IsWindow(hwnd).not then Services.filter.setManuallyGrouped hwnd false
                    gi.removeWindow hwnd

    member this.findGroupForWindow(window:Window) =
        let handlers = List2([
            this.tryDropped
            launcher.findGroup
            this.tryAutoGroup
            ])
        handlers.tryPick(fun f -> f(window)).def(None)

    member this.addWindowToGroup(window:Window) =
        let hwnd = window.hwnd
        let group,isNewGroup = 
            match this.findGroupForWindow(window) with
            | Some(group) -> (group, false)
            | None -> (Services.desktop.createGroup(Services.settings.getValue("combineIconsInTaskbar").cast<bool>()), true)
        let isDropped = isDroppedAndAwaitingGrouping.value.contains(hwnd)
        //need to add this now so we don't end up creating another group for it while waiting for the WgnWindowAdded notification
        isDroppedAndAwaitingGrouping.map(fun s -> s.remove hwnd)
        let withDelay = not isDropped && isNewGroup && delayTabExeNames.contains(window.pid.exeName)
        group.addWindow(hwnd, withDelay)

    member this.exitIfNeeded() =
        if inShutdown.value then
            if this.desktop.isEmpty then Application.ExitThread()

    member this.saveSettingsAndUpdateAppWindows(f) =
        settingsManager.update f
        this.updateAppWindows()

    member this.updateTaskSwitcher(value) =
        let replaceAltTab = value.cast<bool>()
        if replaceAltTab then
            if taskSwitchCell.value.IsNone then
                let tsDesktop = {
                    new ITaskSwitchDesktop with
                        member x.groups = this.desktop.groups.map <| fun(gi) ->
                            { new ITaskSwitchGroup with
                                member y.hwnd = gi.hwnd
                                member y.windows = Set2(gi.windows)
                            }
                }
                taskSwitchCell.set(Some(TaskSwitcher(settingsManager, tsDesktop)))
        else
            taskSwitchCell.value.iter <| fun s -> (s :> IDisposable).Dispose()
            taskSwitchCell.set(None)
        

    member this.foregroundGroup = this.desktop.foregroundGroup

    member this.registerHotKeys() =
        hotKeyInfo.items.iter <| fun(key,(_,f)) ->
            let f() =
                this.foregroundGroup.iter <| fun group -> 
                    f(group)
            let shortcut = this.cast<IProgram>().getHotKey(key)
            let shortcut = HotKeyShortcut(HotKeyControlCode=int16(shortcut))
            hotKeyManager.register key (shortcut.RegisterHotKeyModifierFlags, shortcut.RegisterHotKeyVirtualKeyCode) f |> ignore

   
    member this.hwndZorders() : Map2<IntPtr, int>= Map2(os.windowsInZorder.enumerate.map(fun(i,w) -> w.hwnd,i))
    
    member this.isInGroup hwnd : bool =
        this.desktop.groups.any(fun group -> group.windows.contains((=)hwnd))

    
    member this.refresh() = this.updateAppWindows()

    interface IProgram with
        member x.version = version
        member x.refresh() = this.refresh()
        member x.suspendTabMonitoring() = 
            this.isTabMonitoringSuspended <- true

        member x.resumeTabMonitoring() = 
            this.isTabMonitoringSuspended <- false
            this.refresh()

        member x.shutdown() =
            inShutdown.set(true)
            this.desktop.groups.iter <| fun gi ->
                gi.windows.iter <| fun window ->
                    gi.removeWindow window
            this.updateAppWindows()
                   
        member x.setWindowNameOverride((hwnd, name)) = 
            windowNameOverride.set(windowNameOverride.value.add hwnd name)

        member x.getWindowNameOverride(hwnd) =
            windowNameOverride.value.tryFind(hwnd).bind(id)

        member x.setWindowTabColor((hwnd, color)) =
            windowTabColor.set(windowTabColor.value.add hwnd color)

        member x.getWindowTabColor(hwnd) =
            windowTabColor.value.tryFind(hwnd).bind(id)

        member x.appWindows = 
            os.windowsInZorder.where(this.isAppWindow).map(fun w -> w.hwnd)

        member x.getAutoGroupingEnabled procPath =
            settingsManager.settings.autoGroupingPaths.contains(procPath)

        member x.setAutoGroupingEnabled procPath enabled =
            if enabled then 
                this.saveSettingsAndUpdateAppWindows <| fun s -> { s with autoGroupingPaths = s.autoGroupingPaths.add procPath }                        
               //toggle tabbing for the process to force regrouping
                Services.filter.setIsTabbingEnabledForProcess procPath false
                this.refresh()
                Services.filter.setIsTabbingEnabledForProcess procPath true
                this.refresh()
            else
                this.saveSettingsAndUpdateAppWindows <| fun s -> { s with autoGroupingPaths = s.autoGroupingPaths.remove procPath }
  
        member x.launchInGroup(groupHwnd, processPath) =
            this.desktop.groups.tryFind(fun g -> g.hwnd = groupHwnd).iter <| fun group ->
                launcher.launch(group, List2([(processPath, None)]))

        member x.tabAppearanceInfo =
            settingsManager.settings.tabAppearance

        member x.defaultTabAppearanceInfo = settingsManager.defaultTabAppearance

        member x.darkModeTabAppearanceInfo = 
            settingsManager.darkModeTabAppearance

        member x.darkModeBlueTabAppearanceInfo = 
            settingsManager.darkModeBlueTabAppearance
            
        member x.getHotKey key = 
            let hotKeys = settingsManager.settingsJson.getObject("hotKeys").def(JObject())
            match hotKeys.getInt32(key) with
            | Some(value) -> value
            | None -> 
                let shortcut, _ = hotKeyInfo.find(key)
                int(shortcut)

        member x.setHotKey key value = 
            let settings = settingsManager.settingsJson
            let hotKeys = settings.getObject("hotKeys").def(JObject())
            hotKeys.setInt32(key, value)
            settings.setObject("hotKeys", hotKeys)
            settingsManager.settingsJson <- settings
            this.registerHotKeys()

    interface IDesktopNotification with
        member x.dragDrop(hwnd) =
            isDroppedAndAwaitingGrouping.map <| fun s -> s.add hwnd

        member x.dragEnd() = 
            this.updateAppWindows()
            

    member this.run(plugins:List2<IPlugin>) =  
        Application.EnableVisualStyles()
        Services.register(this :> IProgram)
        Services.register(FilterService() :> IFilterService)
        Services.register(ManagerViewService() :> IManagerView)
        WindowFrameChanges.restoreLeftovers()
        Services.program.refresh()

        plugins.iter <| fun p -> p.init()

        Application.Run()

        WindowFrameChanges.restoreAllAndWait()
        plugins.iter <| fun p ->
            match p with
            | :? IDisposable as d -> d.Dispose()
            | _ -> ()

// Without this Windows renders the tabs at 96 DPI and stretches them, which looks blurry
// on scaled displays. Sizes are scaled explicitly through the Dpi module instead.
// (Same as the SetProcessDPIAware call this used on .NET Framework.)
Application.SetHighDpiMode(HighDpiMode.SystemAware) |> ignore
// .NET Core changed Control.DefaultFont to Segoe UI 9pt; keep the system GUI font the
// designer-made forms were laid out for
Application.SetDefaultFont(SystemFonts.DefaultFont)
Application.SetCompatibleTextRenderingDefault(false)
// Must come before Program(): its constructor installs shell hooks, and the message box pumps
// their messages while the services they use are not registered yet.
let mutex = new Mutex(false, "BemoSoftware.WindowTabs")
if System.Diagnostics.Debugger.IsAttached.not then
    let acquired =
        // the previous instance was killed while this one was waiting: the mutex is ours
        try mutex.WaitOne(TimeSpan.FromSeconds(0.5), false) with :? AbandonedMutexException -> true
    if acquired.not then
        MessageBox.Show("Another instance of WindowTabs is running, please close it before running this instance.", "WindowTabs is already running.").ignore
        exit(0)
let program = Program()
program.run(List2<obj>([
    InputManagerPlugin(Set2(List2([WindowMessages.WM_MOUSEWHEEL])))
    NotifyIconPlugin()
    DragToGroupPlugin()
]).map(fun o -> o.cast<IPlugin>()))
GC.KeepAlive(mutex)
