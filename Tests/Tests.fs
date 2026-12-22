module Tests
// Checks of the logic that broke before. No framework: prints each result, exit code 1 if any fails.
open System
open System.Diagnostics
open System.Drawing
open System.IO
open Bemo

let mutable failures = 0

let check name (test:unit -> bool) =
    let passed, detail = try test(), "" with ex -> false, " - " + ex.GetBaseException().Message
    if not passed then failures <- failures + 1
    printfn "%s %s%s" (if passed then "ok  " else "FAIL") name detail

let strip count width alignment : TabStripSprite<int> =
    let black = Color.Black
    let ids = List2([1..count])
    {
        tabs = Map2()
        appearance =
            {
                tabHeight = 25; tabMaxWidth = 200; tabOverlap = 20; tabHeightOffset = 1; tabIndentFlipped = 0; tabIndentNormal = 0
                tabTextColor = black; tabNormalBgColor = black; tabHighlightBgColor = black
                tabActiveBgColor = black; tabFlashBgColor = black; tabBorderColor = black
            }
        hover = None; captured = None; lorder = ids; zorder = ids; size = Sz(width, 25); slide = None
        alignment = alignment; direction = TabUp; transparent = true; onlyIcons = false
        leading = 0; leadingColor = black; showNewTab = true; newTabState = (false, false)
    }

let tabTests() =
    for alignment in [TabLeft; TabCenter; TabRight] do
        for count in [1; 2; 5; 10; 40] do
            check (sprintf "%A: %d tabs stay inside the strip" alignment count) <| fun () ->
                let strip = strip count 1000 alignment
                (strip.tabLocation 1).x >= 0 && (strip.tabLocation count).x + strip.tabSize.width <= 1000
    check "right aligned tabs leave room for the caption buttons" <| fun () ->
        let strip = strip 2 1000 TabRight
        (strip.tabLocation 2).x + strip.tabSize.width <= 1000 - 60

let monitorTests() =
    let monitor x y width height =
        // a 40px taskbar at the bottom
        Rect(Pt(x, y), Sz(width, height - 40)), Rect(Pt(x, y), Sz(width, height))
    /// How much of a hidden 800x600 window shows on all the monitors.
    let visibleArea monitors =
        let hidden = Rect(Mon.offScreenCorner(monitors), Sz(800, 600))
        monitors |> List.sumBy (fun (_, display) ->
            let shown = Rectangle.Intersect(hidden.Rectangle, display.Rectangle)
            shown.Width * shown.Height)
    for name, monitors in [
        "one monitor", [monitor 0 0 1920 1080]
        "smaller one on the right", [monitor 0 0 2560 1440; monitor 2560 0 1920 1080]
        "smaller one on the left", [monitor 0 0 2560 1440; monitor -1920 0 1920 1080]
        "one above the other", [monitor 0 0 1920 1080; monitor 0 -1080 1920 1080]
        ] do
        check ("hidden windows are out of sight: " + name) <| fun () ->
            // one column of pixels, over the taskbar too
            let area = visibleArea monitors
            area > 0 && area <= 41
    check "a taskbar on the left is taken off the corner" <| fun () ->
        Mon.offScreenCorner([Rect(Pt(60, 0), Sz(1860, 1080)), Rect(Pt(0, 0), Sz(1920, 1080))]) = Pt(1859, 1079)

let resolverTests() =
    let windows = List2([(nativeint 1, "Untitled"); (nativeint 2, "Untitled"); (nativeint 3, "Notes - Editor")])
    check "two saved windows with the same title get two windows" <| fun () ->
        let resolver = WindowResolver(windows)
        let resolve() = resolver.resolve(WorkspaceWindowTitleMatchType.ExactMatch, "Untitled")
        [resolve(); resolve(); resolve()] = [Some(nativeint 1); Some(nativeint 2); None]
    check "a wrong regex matches nothing" <| fun () ->
        WindowResolver(windows).resolve(WorkspaceWindowTitleMatchType.RegEx, "(") = None

let processTests() =
    check "process path" <| fun () ->
        String.Equals(Pid(Environment.ProcessId).processPath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
    check "process path of an ended process is empty" <| fun () -> Pid(-1).processPath = ""
    check "taskbar buttons can be created" <| fun () -> SuperBarPlugin().taskbar |> isNull |> not

/// Settings go next to this program (isStandAlone), not to the user's.
let settingsTests() =
    let path = Path.Combine(AppContext.BaseDirectory, "WindowTabsSettings.txt")
    File.Delete(path)
    let settings = Settings(true)
    let isettings = settings :> ISettings
    // one Settings per process: it registers itself as a service
    let reload (text:string) =
        File.Delete(path + ".bad")
        File.WriteAllText(path, text)
        settings.clearCaches()
        settings.settings
    check "settings are saved and read back" <| fun () ->
        isettings.setValue("alignment", box "Right")
        (reload (File.ReadAllText(path))).alignment = "Right"
    // the message box about it closes itself
    use closer = new System.Threading.Timer((fun _ ->
        let box = WinUserApi.FindWindow("#32770", "Settings Error")
        if box <> IntPtr.Zero then WinUserApi.PostMessage(box, 0x0010, IntPtr.Zero, IntPtr.Zero) |> ignore), null, 200, 200)
    for name, text in ["empty", ""; "cut off", "{ \"alignment\": "; "wrong type", "{ \"autoHide\": \"maybe\" }"] do
        check ("a broken settings file is set aside: " + name) <| fun () ->
            let read = reload text
            read.alignment = "Center" && File.ReadAllText(path + ".bad") = text && not (File.Exists(path))
    check "a listener that was disposed is not called" <| fun () ->
        let mutable calls = 0
        let listener = isettings.notifyValue "alignment" (fun _ -> calls <- calls + 1)
        isettings.setValue("alignment", box "Left")
        listener.Dispose()
        isettings.setValue("alignment", box "Right")
        calls = 1

[<EntryPoint; STAThread>]
let main _ =
    tabTests()
    monitorTests()
    resolverTests()
    processTests()
    settingsTests()
    printfn "%s" (if failures = 0 then "all passed" else sprintf "%d failed" failures)
    if failures = 0 then 0 else 1
