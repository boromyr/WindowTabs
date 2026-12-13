namespace Bemo
open System
open System.Drawing
open System.Text.RegularExpressions
open System.Windows.Forms
open Bemo.Win32.Forms

/// Windows excluded from grouping by title (regex) or window class: list with add / remove.
type ExclusionsView() =
    let titleKey = "excludedTitlePatterns"
    let classKey = "excludedClasses"

    let getRules key = Services.settings.getValue(key).cast<Set2<string>>()
    let setRules key (rules:string seq) =
        Services.settings.setValue(key, box(Set2<string>(List2(List.ofSeq rules))))
        Services.program.refresh().ignore

    let kindCombo =
        let combo = new FluentComboBox()
        combo.Font <- FluentTheme.Body
        combo.Width <- Dpi.px 170
        combo.Items.AddRange([| box (FluentUI.text "ExclusionByTitle"); box (FluentUI.text "ExclusionByClass") |])
        combo.SelectedIndex <- 0
        combo

    let input =
        let tb = new FluentTextBox()
        tb.Font <- FluentTheme.Body
        tb.Size <- Size(Dpi.px 320, Dpi.px 32)
        tb

    let error =
        let l = FluentUI.secondaryLabel ""
        l.ForeColor <- Color.FromArgb(255, 153, 164)
        l

    // (isTitle, rule) behind each list row
    let mutable entries : (bool * string) array = [||]

    let list =
        let lb = new ListBox()
        lb.BorderStyle <- BorderStyle.None
        lb.BackColor <- FluentTheme.Card
        lb.ForeColor <- FluentTheme.Text
        lb.Font <- FluentTheme.Body
        lb.IntegralHeight <- false
        lb.HorizontalScrollbar <- true
        lb.DrawMode <- DrawMode.OwnerDrawFixed
        lb.ItemHeight <- Dpi.px 32
        lb.DrawItem.Add(fun e ->
            if e.Index >= 0 && e.Index < entries.Length then
                let selected = (e.State &&& DrawItemState.Selected) = DrawItemState.Selected
                let back = if selected then FluentTheme.Accent else FluentTheme.Card
                use brush = new SolidBrush(back)
                e.Graphics.FillRectangle(brush, e.Bounds)
                let isTitle, rule = entries.[e.Index]
                let kind = FluentUI.text (if isTitle then "ExclusionByTitle" else "ExclusionByClass")
                let pad = Dpi.px 10
                let kindWidth = Dpi.px 120
                let flags = TextFormatFlags.VerticalCenter ||| TextFormatFlags.EndEllipsis ||| TextFormatFlags.NoPrefix
                let kindColor = if selected then FluentTheme.Text else FluentTheme.TextSecondary
                TextRenderer.DrawText(e.Graphics, kind, lb.Font, Rectangle(e.Bounds.X + pad, e.Bounds.Y, kindWidth, e.Bounds.Height), kindColor, flags)
                TextRenderer.DrawText(e.Graphics, rule, lb.Font, Rectangle(e.Bounds.X + pad + kindWidth, e.Bounds.Y, e.Bounds.Width - kindWidth - 2 * pad, e.Bounds.Height), FluentTheme.Text, flags))
        FluentTheme.UseDarkScrollBars(lb)
        lb

    let reload() =
        entries <-
            Array.append
                ((getRules titleKey).items.toArray |> Array.map (fun r -> (true, r)))
                ((getRules classKey).items.toArray |> Array.map (fun r -> (false, r)))
        list.Items.Clear()
        for _ in entries do list.Items.Add("") |> ignore

    let validate (isTitle:bool) (value:string) =
        if value = "" then Some ""
        elif isTitle then
            try Regex(value).ignore; None
            with ex -> Some(FluentUI.text "ExclusionInvalidRegex" + " " + ex.Message)
        else None

    let removeEntry (isTitle, rule) =
        let key = if isTitle then titleKey else classKey
        setRules key ((getRules key).items.toArray |> Array.filter ((<>) rule))

    let addEntry (isTitle, rule) =
        let key = if isTitle then titleKey else classKey
        setRules key ((getRules key).add rule).items.toArray

    let add() =
        let value = input.Text.Trim()
        let isTitle = kindCombo.SelectedIndex = 0
        match validate isTitle value with
        | Some message -> error.Text <- message
        | None ->
            error.Text <- ""
            addEntry (isTitle, value)
            input.Text <- ""
            reload()

    // replaces the selected rule with what is in the editor
    let update() =
        let index = list.SelectedIndex
        if index >= 0 && index < entries.Length then
            let value = input.Text.Trim()
            let isTitle = kindCombo.SelectedIndex = 0
            match validate isTitle value with
            | Some message -> error.Text <- message
            | None ->
                error.Text <- ""
                removeEntry entries.[index]
                addEntry (isTitle, value)
                reload()

    let remove() =
        let index = list.SelectedIndex
        if index >= 0 && index < entries.Length then
            removeEntry entries.[index]
            error.Text <- ""
            reload()
            if list.Items.Count > 0 then list.SelectedIndex <- min index (list.Items.Count - 1)

    let panel =
        input.Inner.KeyDown.Add(fun e ->
            if e.KeyCode = Keys.Enter then
                e.SuppressKeyPress <- true
                add())
        list.KeyDown.Add(fun e -> if e.KeyCode = Keys.Delete then remove())
        // selecting a rule loads it into the editor
        list.SelectedIndexChanged.Add(fun _ ->
            let index = list.SelectedIndex
            if index >= 0 && index < entries.Length then
                let isTitle, rule = entries.[index]
                kindCombo.SelectedIndex <- (if isTitle then 0 else 1)
                input.Text <- rule
                error.Text <- "")
        reload()
        FluentUI.fillPage (FluentUI.text "Exclusions") [
            FluentUI.secondaryLabel (FluentUI.text "ExclusionsDescription")
            FluentUI.row [
                kindCombo :> Control
                input :> Control
                FluentUI.button (Some "\uE710") (FluentUI.text "Add") add :> Control
                FluentUI.button (Some "\uE70F") (FluentUI.text "ExclusionUpdate") update :> Control
                FluentUI.button (Some "\uE74D") (FluentUI.text "Remove") remove :> Control
            ]
            error :> Control
        ] list

    interface ISettingsView with
        member x.key = SettingsViewType.ExclusionSettings
        member x.title = FluentUI.text "Exclusions"
        member x.control = panel
