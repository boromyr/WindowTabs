namespace Bemo
open System
open System.Drawing
open System.IO
open System.Windows.Forms
open Bemo.Win32
open Bemo.Win32.Forms
open Microsoft.FSharp.Reflection
open System.Resources
open System.Reflection

type AppearanceProperty = {
    displayText : string
    key: string
    propertyType : AppearancePropertyType
    }

and AppearancePropertyType =
    | HotKeyProperty
    // smallest and largest value
    | IntProperty of int * int
    | ColorProperty

type AppearanceView() as this =
    let colorConfig key displayText =
        { displayText=displayText; key=key; propertyType=ColorProperty }

    let intConfig key displayText range =
        { displayText=displayText; key=key; propertyType=IntProperty range }

    let resources = new ResourceManager("Properties.Resources", Assembly.GetExecutingAssembly());

    // tabOverlap is left out: rounded tabs sit side by side, so it no longer has any effect
    let sizeProperties = List2([
        intConfig "tabHeight" "Height" (1, 200)
        intConfig "tabMaxWidth" "Max Width" (1, 1000)
        intConfig "tabEdgeMargin" "TabEdgeMargin" (0, 50)
        intConfig "tabIndentNormal" "Indent Normal" (0, 1000)
        intConfig "tabIndentFlipped" "Indent Flipped" (0, 1000)
        intConfig "tabGap" "TabGap" (0, 50)
        intConfig "tabPadding" "TabPadding" (0, 50)
        ])

    let borderProperties = List2([
        intConfig "tabBorderWidth" "BorderWidth" (0, 10)
        intConfig "tabCornerRadius" "CornerRadius" (0, 30)
        ])

    let colorProperties = List2([
        colorConfig "tabTextColor" "Text Color"
        colorConfig "tabNormalBgColor" "Background Normal"
        colorConfig "tabHighlightBgColor" "Background Highlight"
        colorConfig "tabActiveBgColor" "Background Active"
        colorConfig "tabFlashBgColor" "Background Flash"
        colorConfig "tabBorderColor" "Border"
        ])

    let properties = sizeProperties.appendList(borderProperties).appendList(colorProperties)

    let editors = properties.fold (Map2()) <| fun editors prop ->
        let editor =
            match prop.propertyType with
            | ColorProperty -> ColorEditor() :> IPropEditor
            | IntProperty(minimum, maximum) -> IntEditor(minimum, maximum) :> IPropEditor
            | HotKeyProperty -> HotKeyEditor() :> IPropEditor
        editors.add prop.key editor

    let card prop =
        let editor = editors.find prop.key
        // where a size has limits that are not plain to see, a text tells them
        let description = Option.ofObj (resources.GetString(prop.displayText + "_Description"))
        FluentUI.settingCard (resources.GetString(prop.displayText)) description editor.control

    let setEditorValues appearance =
        properties.iter <| fun prop ->
            let editor = editors.find prop.key
            try
                match Serialize.readField appearance prop.key with
                // the color presets have -1 for the sizes: leave those as they are
                | :? int as size when size < 0 -> ()
                | value -> editor.value <- value
            with | _ ->()

    let appearance = Services.program.tabAppearanceInfo

    let applyPreset preset = fun () ->
        setEditorValues preset
        this.applyAppearance()

    let presets =
        FluentUI.row [
            FluentUI.button None (resources.GetString("DarkMode")) (applyPreset Services.program.darkModeTabAppearanceInfo)
            FluentUI.button None (resources.GetString("DarkModeBlue")) (applyPreset Services.program.darkModeBlueTabAppearanceInfo)
            FluentUI.button None (resources.GetString("Reset")) (applyPreset Services.program.defaultTabAppearanceInfo)
        ]

    let page =
        FluentUI.page (resources.GetString("Appearance")) [
            yield FluentUI.sectionHeader (FluentUI.text "SectionSize")
            yield! sizeProperties.list |> List.map card
            yield FluentUI.sectionHeader (FluentUI.text "SectionBorder")
            yield! borderProperties.list |> List.map card
            yield FluentUI.sectionHeader (FluentUI.text "SectionColors")
            yield! colorProperties.list |> List.map card
            yield FluentUI.sectionHeader (FluentUI.text "SectionPresets")
            yield FluentUI.settingCard (FluentUI.text "ApplyColorScheme") None presets
        ]

    do
        setEditorValues appearance
        editors.items.map(snd).iter <| fun editor ->
            editor.changed.Add <| fun() -> this.applyAppearance()

    member this.applyAppearance() =
        let appearance = properties.fold appearance <| fun appearance property ->
            let value = (editors.find property.key).value
            (Serialize.writeField appearance property.key value) :?> TabAppearanceInfo
        Services.settings.setValue("tabAppearance", box(appearance))

    interface ISettingsView with
        member x.key = SettingsViewType.AppearanceSettings
        member x.title = resources.GetString("Appearance")
        member x.control = page
