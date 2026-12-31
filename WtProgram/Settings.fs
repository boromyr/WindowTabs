namespace Bemo
open System
open System.Drawing
open System.Collections.Generic
open System.IO
open System.Windows.Forms
open Microsoft.FSharp.Reflection
open Newtonsoft.Json
open Newtonsoft.Json.Linq
 
/// "Run at startup" is what the registry says: the installer, and uninstalling, change it too.
module RunAtStartup =
    let private keyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"
    let private valueName = "WindowTabs"

    /// Whether Windows starts this program (another copy of it doesn't count).
    let isOn() =
        use key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(keyPath)
        match (if isNull key then null else key.GetValue(valueName)) with
        | :? string as command -> String.Equals(command.Trim('"'), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
        | _ -> false

    let set on =
        use key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(keyPath)
        if on then key.SetValue(valueName, sprintf "\"%s\"" Environment.ProcessPath)
        else key.DeleteValue(valueName, false)

/// How the user is told about a settings problem; the tests replace it, so that no box shows up.
module SettingsAlert =
    let mutable show = fun (title:string) (message:string) ->
        MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning) |> ignore

type Settings(isStandAlone) as this =
    let mutable cachedSettingsString = None
    let mutable cachedSettingsRec = None
    let mutable hasExistingSettings = false
    let settingChangedEvent = Event<string* obj>()
    let valueCache = Dictionary<string, obj>()
    let sync = obj()
    let fileName = "WindowTabsSettings.txt"

    do
        hasExistingSettings <- this.fileExists
        Services.register(this :> ISettings)

    member this.clearCaches() =
        cachedSettingsString <- None
        cachedSettingsRec <- None
        valueCache.Clear()

    // Portable mode: a portable.txt (or an existing settings file) next to the exe keeps settings there.
    member this.useRelativePath =
        isStandAlone
        || File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.txt"))
        || File.Exists(Path.Combine(AppContext.BaseDirectory, fileName))

    member this.path =
        let path = 
            if this.useRelativePath then AppContext.BaseDirectory
            else Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindowTabs")
        Path.Combine(path, fileName)

    member this.fileExists : bool = File.Exists(this.path) 

    member this.settingsString
        with get() = 
            lock sync <| fun() ->
                if cachedSettingsString.IsNone then 
                    cachedSettingsString <- (if this.fileExists then Some(File.ReadAllText(this.path)) else None)
                cachedSettingsString

        and set(newSettings : string option) =
            let settingsDir = Path.GetDirectoryName(this.path)
            if Directory.Exists(settingsDir).not then
                Directory.CreateDirectory(settingsDir).ignore
            lock sync <| fun() ->
                // write beside the file, then swap: a crash can never leave a truncated settings file
                let tempPath = this.path + ".tmp"
                File.WriteAllText(tempPath, newSettings.Value)
                File.Move(tempPath, this.path, true)
                this.clearCaches()
            
    /// Keeps a settings file that cannot be read under another name, and goes on with the defaults.
    member private this.setAsideBrokenFile(ex:exn) =
        let brokenPath = this.path + ".bad"
        lock sync <| fun() ->
            File.Move(this.path, brokenPath, true)
            this.clearCaches()
        hasExistingSettings <- false
        let message = "The settings file could not be read, so the default settings are used.\n\nThe old file was kept as " + brokenPath + ".\n\nDetails: " + ex.Message
        SettingsAlert.show "Settings Error" message

    member this.settingsJson
        with get() =
            let text = this.settingsString
            try text.map(JObject.Parse).def(JObject())
            with :? JsonException as ex ->
                this.setAsideBrokenFile ex
                JObject()
        and set(settingsJson:JObject) = this.settingsString <- Some(settingsJson.ToString())

    member this.defaultTabAppearance =
        {
            tabHeight = 25
            tabMaxWidth = 200
            tabOverlap = 20
            tabTextColor = Color.FromRGB(0x000000)
            tabNormalBgColor = Color.FromRGB(0x9FC4F0)
            tabHighlightBgColor = Color.FromRGB(0xBDD5F4)
            tabActiveBgColor = Color.FromRGB(0xFAFCFE)
            tabBorderColor = Color.FromRGB(0x3A70B1)
            tabFlashBgColor = Color.FromRGB(0xFFBBBB)
            tabHeightOffset = 1
            tabIndentFlipped = 80
            tabIndentNormal = 0
            tabBorderWidth = 1
            tabCornerRadius = 6
            tabGap = 3
            tabPadding = 8
            tabEdgeMargin = 3
        }
 
    member this.darkModeTabAppearance =
        {
            tabTextColor = Color.FromRGB(0xFFFFFF)         
            tabNormalBgColor = Color.FromRGB(0x0D0D0D)     
            tabHighlightBgColor = Color.FromRGB(0x1E1E1E)  
            tabActiveBgColor = Color.FromRGB(0x2D2D2D)     
            tabBorderColor = Color.FromRGB(0x333333)       
            tabFlashBgColor = Color.FromRGB(0x772222)      

            tabHeight = -1
            tabMaxWidth = -1
            tabOverlap = -1
            tabHeightOffset = -1
            tabIndentFlipped = -1
            tabIndentNormal = -1
            tabBorderWidth = -1
            tabCornerRadius = -1
            tabGap = -1
            tabPadding = -1
            tabEdgeMargin = -1
        }

    member this.darkModeBlueTabAppearance =
        {
            tabTextColor = Color.FromRGB(0xE0E0E0)         
            tabNormalBgColor = Color.FromRGB(0x111827)    
            tabHighlightBgColor = Color.FromRGB(0x4B5970)  
            tabActiveBgColor = Color.FromRGB(0x273548)     
            tabBorderColor = Color.FromRGB(0x374151)       
            tabFlashBgColor = Color.FromRGB(0x991B1B)      

            tabHeight = -1
            tabMaxWidth = -1
            tabOverlap = -1
            tabHeightOffset = -1
            tabIndentFlipped = -1
            tabIndentNormal = -1
            tabBorderWidth = -1
            tabCornerRadius = -1
            tabGap = -1
            tabPadding = -1
            tabEdgeMargin = -1
        }

    member this.update f = this.settings <- f(this.settings)

    member private this.readSettings(settingsJson:JObject) : SettingsRec =
        {
            includedPaths = Set2(settingsJson.getStringArray("includedPaths").def(List2()))
            excludedPaths = Set2(settingsJson.getStringArray("excludedPaths").def(List2()))
            autoGroupingPaths = Set2(settingsJson.getStringArray("autoGroupingPaths").def(List2()))
            rememberOrderPaths = Set2(settingsJson.getStringArray("rememberOrderPaths").def(List2()))
            tabOrder = settingsJson.getStringArray("tabOrder").def(List2())
            excludedTitlePatterns = Set2(settingsJson.getStringArray("excludedTitlePatterns").def(List2()))
            excludedClasses = Set2(settingsJson.getStringArray("excludedClasses").def(List2()))
            hideInactiveTabs = settingsJson.getBool("hideInactiveTabs").def(hasExistingSettings.not)
            enableTabbingByDefault = settingsJson.getBool("enableTabbingByDefault").def(false)
            combineIconsInTaskbar = settingsJson.getBool("combineIconsInTaskbar").def(hasExistingSettings)
            replaceAltTab = settingsJson.getBool("replaceAltTab").def(false)
            groupWindowsInSwitcher = settingsJson.getBool("groupWindowsInSwitcher").def(false)
            enableCtrlNumberHotKey = settingsJson.getBool("enableCtrlNumberHotKey").def(true)
            enableHoverActivate = settingsJson.getBool("enableHoverActivate").def(false)
            autoHide = settingsJson.getBool("autoHide").def(true)
            enableShiftScroll = settingsJson.getBool("enableShiftScroll").def(true)
            tabsInTitleBar = settingsJson.getBool("tabsInTitleBar").def(true)
            showNewTabButton = settingsJson.getBool("showNewTabButton").def(true)
            closeButton = settingsJson.getString("closeButton").def("Always")
            boldActiveTab = settingsJson.getBool("boldActiveTab").def(false)
            version = settingsJson.getString("version").def(String.Empty)
            alignment = settingsJson.getString("alignment").def("Center")
            language = settingsJson.getString("language").def("auto")
            dragToGroupKey = settingsJson.getString("dragToGroupKey").def("Ctrl")
            tabAppearance =
                let appearanceObject = settingsJson.getObject("tabAppearance").def(JObject())
                appearanceObject.items.fold this.defaultTabAppearance <| fun appearance (key,value) ->
                try
                    let value =
                        let rawValue = (value :?> JValue).Value
                        let fieldType = Serialize.getFieldType (appearance.GetType()) key
                        if fieldType = typeof<Int32> then 
                            box(unbox<Int64>(rawValue).Int32)
                        elif fieldType = typeof<Color> then 
                            let colorStr = unbox<string>(rawValue)
                            box(Color.FromRGB(Int32.Parse(colorStr, Globalization.NumberStyles.HexNumber)))
                        else 
                            failwith "UNKNOWN APPEARANCE FIELD TYPE"

                    Serialize.writeField appearance key value :?> TabAppearanceInfo
                with ex ->
                    let errorMessage = "Error loading Appearance setting '" + key + "'. Using default value."
                    SettingsAlert.show "Appearance Setting Error" errorMessage
                    appearance 
        }

    member x.settings
        with get() =
            if cachedSettingsRec.IsNone then
                let settingsJson = this.settingsJson
                let settings =
                    try this.readSettings settingsJson
                    with ex ->
                        // valid JSON, but with a value of the wrong kind
                        this.setAsideBrokenFile ex
                        this.readSettings(JObject())
                cachedSettingsRec <- Some(settings)
            cachedSettingsRec.Value

        and set(settings) =
            let settingsJson = this.settingsJson
            settingsJson.setString("version", settings.version)
            settingsJson.setString("alignment", settings.alignment)
            settingsJson.setString("language", settings.language)
            settingsJson.setString("dragToGroupKey", settings.dragToGroupKey)
            settingsJson.setBool("hideInactiveTabs", settings.hideInactiveTabs)
            settingsJson.setBool("enableTabbingByDefault", settings.enableTabbingByDefault)
            settingsJson.setBool("combineIconsInTaskbar", settings.combineIconsInTaskbar)
            settingsJson.setBool("replaceAltTab", settings.replaceAltTab)
            settingsJson.setBool("groupWindowsInSwitcher", settings.groupWindowsInSwitcher)
            settingsJson.setBool("enableCtrlNumberHotKey", settings.enableCtrlNumberHotKey)
            settingsJson.setBool("enableHoverActivate", settings.enableHoverActivate)
            settingsJson.setBool("autoHide", settings.autoHide)
            settingsJson.setBool("enableShiftScroll", settings.enableShiftScroll)
            settingsJson.setBool("tabsInTitleBar", settings.tabsInTitleBar)
            settingsJson.setBool("showNewTabButton", settings.showNewTabButton)
            settingsJson.setString("closeButton", settings.closeButton)
            settingsJson.setBool("boldActiveTab", settings.boldActiveTab)
            settingsJson.setStringArray("includedPaths", settings.includedPaths.items)
            settingsJson.setStringArray("excludedPaths", settings.excludedPaths.items)
            settingsJson.setStringArray("autoGroupingPaths", settings.autoGroupingPaths.items)
            settingsJson.setStringArray("rememberOrderPaths", settings.rememberOrderPaths.items)
            settingsJson.setStringArray("tabOrder", settings.tabOrder)
            settingsJson.setStringArray("excludedTitlePatterns", settings.excludedTitlePatterns.items)
            settingsJson.setStringArray("excludedClasses", settings.excludedClasses.items)
            let appearanceObject =
                let appearance = settings.tabAppearance
                let obj = JObject()
                let props = appearance.GetType().GetProperties()
                let values = FSharpValue.GetRecordFields(appearance)
                List2(Seq.zip props values).iter <| fun (prop, value) ->
                    let key = prop.Name
                    match value with
                    | :? Color as value -> obj.setString(key, sprintf "%X" (value.ToRGB()))
                    | :? int as value -> obj.setInt64(key, int64(value))
                    | :? string as value -> obj.setString(key, value)
                    | _ -> ()
                obj
            settingsJson.setObject("tabAppearance", appearanceObject)
            this.settingsJson <- settingsJson

    interface ISettings with

        member x.setValue((key,value)) =
            lock sync <| fun() ->
                valueCache.Remove(key).ignore
                let settings = x.settings
                let settings = Serialize.writeField settings key value
                x.settings <- unbox<SettingsRec>(settings)
            // outside the lock: listeners may call back into settings from other threads
            settingChangedEvent.Trigger(key, value)

        member x.getValue(key) = 
            lock sync <| fun() ->
                match valueCache.GetValue(key) with
                | None ->
                    let settings = x.settings
                    let value = Serialize.readField settings key
                    valueCache.Add(key, value)
                    value
                | Some(value) -> value

        member x.notifyValue key f =
            // groups come and go on their own threads, and adding to an event is not thread safe
            let subscription = lock settingChangedEvent <| fun() ->
                settingChangedEvent.Publish.Subscribe(fun(changedKey, value) -> if changedKey = key then f(value))
            { new IDisposable with
                member x.Dispose() = lock settingChangedEvent subscription.Dispose }

        member x.root
            with get() = this.settingsJson
            and set(value) = this.settingsJson <- value 
