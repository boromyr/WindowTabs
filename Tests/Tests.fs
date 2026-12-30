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
                tabBorderWidth = 1; tabCornerRadius = 6; tabGap = 3; tabPadding = 8; tabEdgeMargin = 3
            }
        hover = None; captured = None; lorder = ids; zorder = ids; size = Sz(width, 25); slide = None
        alignment = alignment; direction = TabUp; transparent = true; onlyIcons = false; closeButton = CloseAlways
        leading = 0; showNewTab = true; newTabState = (false, false)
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

/// One red tab with a blue border.
let coloredTab borderWidth radius color : TabStripSprite<int> =
    let strip = strip 1 400 TabLeft
    let info = {
        TabDisplayInfo.text = "Title"; textFont = SystemFonts.MenuFont; icon = SystemIcons.Application
        bgColor = None; color = color
        }
    { strip with
        tabs = Map2(List2([1, info]))
        appearance =
            { strip.appearance with
                tabActiveBgColor = Color.Red; tabBorderColor = Color.Blue
                tabBorderWidth = borderWidth; tabCornerRadius = radius } }

let drawingTests() =
    let blue, red = Color.Blue.ToArgb(), Color.Red.ToArgb()
    let pixels (strip:TabStripSprite<int>) f =
        use img = strip.renderTab 1
        f img.bitmap
    for width in [0; 1; 2; 3] do
        for radius in [0; 6; 30] do
            check (sprintf "border of %d px, radius %d, is sharp on all four sides" width radius) <| fun () ->
                pixels (coloredTab width radius None) <| fun bmp ->
                    let midX, midY = bmp.Width / 2, bmp.Height / 2
                    // from each side inwards: the border, then at once the background
                    let sides = [
                        fun i -> bmp.GetPixel(midX, i)
                        fun i -> bmp.GetPixel(midX, bmp.Height - 1 - i)
                        fun i -> bmp.GetPixel(i, midY)
                        fun i -> bmp.GetPixel(bmp.Width - 1 - i, midY)
                        ]
                    // a radius of half the height leaves the left and right side round
                    let sides = if radius = 30 then List.take 2 sides else sides
                    sides |> List.forall (fun side ->
                        List.init (width + 1) (fun i -> (side i).ToArgb()) = List.replicate width blue @ [red])
    check "an enormous border does not fill the tab" <| fun () ->
        pixels (coloredTab 500 6 None) <| fun bmp -> bmp.GetPixel(bmp.Width - 1 - bmp.Height / 4 - 1, bmp.Height / 2).ToArgb() = red
    check "a tab takes the color given by the user" <| fun () ->
        pixels (coloredTab 0 0 (Some Color.Green)) <| fun bmp -> bmp.GetPixel(2, 2).ToArgb() = Color.Green.ToArgb()
    check "text on a color is readable" <| fun () ->
        TabColors.textOn Color.Yellow = Color.Black && TabColors.textOn Color.Navy = Color.White
    let hasCloseButton mode hover =
        let strip = { coloredTab 1 6 None with closeButton = mode; hover = hover }
        let edge = strip.tabSize.width - 8 - 5
        strip.tryHit(Pt(edge, 13)) = Some(1, TabClose)
    let hover = Some(1, TabBackground)
    check "close button: always, on hover, never" <| fun () ->
        [for mode in [CloseAlways; CloseOnHover; CloseNever] do
            yield hasCloseButton mode None
            yield hasCloseButton mode hover] = [true; true; false; true; false; false]
    for gap in [0; 10; 50] do
        check (sprintf "40 tabs with a gap of %d stay inside the strip" gap) <| fun () ->
            let strip = strip 40 1000 TabLeft
            let strip = { strip with appearance = { strip.appearance with tabGap = gap } }
            strip.tabSize.width > 0 && (strip.tabLocation 40).x + strip.tabSize.width <= 1000

let titleBarTests() =
    let look = (strip 1 400 TabLeft).appearance
    let layout maximized look = StripLayout.inTitleBar (Rect(Pt(100, 50), Sz(1000, 30))) maximized look
    /// Of the first tab, in the title bar: left, top, height; and the space right of the strip.
    let tab maximized look =
        let bounds, leading = layout maximized look
        bounds.x + leading - 100, bounds.y + 1 - 50, bounds.height - 2, 1100 - bounds.x - bounds.width
    for maximized in [true; false] do
        let name text = sprintf "title bar, %s: %s" (if maximized then "maximized" else "normal") text
        check (name "the margin is kept on the left, above and on the right") <| fun () ->
            [0; 3; 10] |> List.forall (fun margin ->
                let left, top, _, right = tab maximized { look with tabEdgeMargin = margin }
                (left, top, right) = (margin, margin, max margin 4))
        check (name "the height is the one asked, up to the title bar's") <| fun () ->
            [10; 20; 25; 100] |> List.map (fun height ->
                let _, _, tabHeight, _ = tab maximized { look with tabHeight = height }
                tabHeight) = [8; 18; 23; 26]
        check (name "the indent adds to the margin on both sides") <| fun () ->
            let left, _, _, right = tab maximized { look with tabIndentNormal = 40 }
            (left, right) = (43, 44)
        check (name "huge or negative sizes leave usable tabs inside the title bar") <| fun () ->
            [for size in [-5; 0; 1; 1000] do
                for look in [
                    { look with tabHeight = size }; { look with tabEdgeMargin = size }; { look with tabIndentNormal = size }
                    { look with tabHeight = size; tabEdgeMargin = size; tabIndentNormal = size }] do
                    let bounds, leading = layout maximized look
                    yield bounds.height >= 3 && bounds.width - leading >= 400 && leading >= 0
                        && bounds.x >= 100 && bounds.x + bounds.width <= 1100 && bounds.y >= 49 && bounds.y + bounds.height <= 80]
            |> List.forall id
    check "window edge: huge indents leave half of the width to the tabs" <| fun () ->
        let decorator = {
            windowBounds = Rect(Pt(100, 500), Sz(1000, 400)); monitorBounds = List2([Rect(Pt(0, 0), Sz(1920, 1080))])
            decoratorHeight = 25; decoratorHeightOffset = 1; decoratorIndentFlipped = 1000; decoratorIndentNormal = 1000; decoratorEdgeMargin = 3 }
        decorator.bounds.width = 500 && decorator.insideBounds.width = 500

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
    drawingTests()
    titleBarTests()
    monitorTests()
    resolverTests()
    processTests()
    settingsTests()
    printfn "%s" (if failures = 0 then "all passed" else sprintf "%d failed" failures)
    if failures = 0 then 0 else 1
