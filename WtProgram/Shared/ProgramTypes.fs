namespace Bemo
open System
open System.Windows.Forms
open Newtonsoft.Json
open Newtonsoft.Json.Linq

[<AttributeUsage(System.AttributeTargets.Method)>]
type ServiceMethodAttribute() =
    inherit Attribute()
    let mutable _async = false

    member this.async
        with get() = _async
        and set(value) = _async <- value

type IServiceAsyncResult =
    abstract member onCompleted : (obj -> unit) -> unit

type SettingsRec = {
    includedPaths: Set2<string>
    excludedPaths: Set2<string>
    autoGroupingPaths : Set2<string>
    /// Programs whose tabs reopen in the position they had last time.
    rememberOrderPaths : Set2<string>
    /// Last known tab order, as program paths.
    tabOrder : List2<string>
    /// Regex patterns matched against the window title; matching windows are never grouped.
    excludedTitlePatterns: Set2<string>
    /// Window class names that are never grouped.
    excludedClasses: Set2<string>
    version: string
    tabAppearance: TabAppearanceInfo
    hideInactiveTabs: bool
    enableTabbingByDefault: bool
    replaceAltTab: bool
    groupWindowsInSwitcher: bool
    enableCtrlNumberHotKey: bool
    combineIconsInTaskbar: bool
    enableHoverActivate: bool
    autoHide: bool
    enableShiftScroll: bool
    tabsInTitleBar: bool
    showNewTabButton: bool
    /// Always, Hover or Never.
    closeButton: string
    boldActiveTab: bool
    alignment: string
    language: string
    dragToGroupKey: string
    }

type ISettings =
    abstract member setValue: (string * obj) -> unit
    abstract member getValue: string -> obj
    /// Dispose the result to stop listening.
    abstract member notifyValue: string -> (obj -> unit) -> IDisposable
    abstract member root : JObject with get,set

type IFilterService =
    abstract member isAppWindow : IntPtr -> bool
    abstract member isAppWindowStyle : IntPtr -> bool
    abstract member isTabbableWindow : IntPtr -> bool
    abstract member isTabbingEnabledForAllProcessesByDefault : bool with get, set
    abstract member setIsTabbingEnabledForProcess : string -> bool -> unit
    abstract member getIsTabbingEnabledForProcess : string -> bool
    /// Adds a title regex / window class to the grouping exclusions.
    abstract member excludeTitlePattern : string -> unit
    abstract member excludeClass : string -> unit
    /// Windows the user grouped by hand get tabs even if tabbing is off for their program.
    abstract member isManuallyGrouped : IntPtr -> bool
    abstract member setManuallyGrouped : IntPtr -> bool -> unit

type SettingsViewType =
    | ProgramSettings
    | AppearanceSettings
    | DiagnosticsSettings
    | AboutSettings
    | LayoutSettings
    | HotKeySettings
    | ExclusionSettings

type ISettingsView =
    abstract key : SettingsViewType
    abstract title : string
    abstract control : Control

type IPropEditor =
    abstract member value : obj with get,set
    abstract member control : Control
    abstract member changed : IEvent<unit>

type IManagerView =
    abstract member show : unit -> unit
    abstract member show : SettingsViewType -> unit

type IProgram =
    abstract member version : string
    [<ServiceMethod(async=true)>]
    abstract member refresh : unit -> unit
    [<ServiceMethod(async=true)>]
    abstract member shutdown : unit -> unit
    abstract member setWindowNameOverride : (IntPtr * Option<string>) -> unit
    abstract member getWindowNameOverride : IntPtr -> Option<string>
    /// Color the user gave to a window's tab; kept until the window closes.
    abstract member setWindowTabColor : (IntPtr * Option<System.Drawing.Color>) -> unit
    abstract member getWindowTabColor : IntPtr -> Option<System.Drawing.Color>
    abstract member appWindows : List2<IntPtr>
    abstract member getAutoGroupingEnabled : string -> bool
    abstract member setAutoGroupingEnabled : string -> bool -> unit
    /// Starts the program and puts its new window in the group with this hwnd.
    abstract member launchInGroup : IntPtr * string -> unit
    abstract member tabAppearanceInfo : TabAppearanceInfo
    abstract member defaultTabAppearanceInfo : TabAppearanceInfo
    abstract member darkModeTabAppearanceInfo : TabAppearanceInfo
    abstract member darkModeBlueTabAppearanceInfo : TabAppearanceInfo
    abstract member setHotKey: string -> int -> unit
    abstract member getHotKey: string -> int
    [<ServiceMethod(async=true)>]
    abstract member suspendTabMonitoring : unit -> unit
    abstract member resumeTabMonitoring : unit -> unit

type IGroup =
    abstract member hwnd : IntPtr
    abstract member addWindow: IntPtr * bool -> unit
    abstract member removeWindow: IntPtr -> unit
    abstract member switchWindow: bool * bool -> unit
    abstract member windows: List2<IntPtr>
    abstract member destroy: unit -> unit

type IDesktop =
    abstract member isDragging : bool
    abstract member isEmpty : bool
    abstract member createGroup: bool -> IGroup
    abstract member restartGroup: IntPtr * bool -> unit
    abstract member groups : List2<IGroup>
    abstract member groupExited: IEvent<IGroup>
    abstract member groupRemoved: IEvent<IGroup>
    abstract member foregroundGroup: IGroup option
    /// The window of a tab when it starts being dragged, None when the drag ends.
    abstract member tabDragChanged: IEvent<IntPtr option>
    /// Called with the window of a tab dropped outside the tab strips; returns true if it
    /// took care of the window, which is otherwise placed where it was dropped.
    abstract member setTabDropHandler: (IntPtr -> bool) -> unit

type IPlugin =
    abstract member init: unit -> unit
