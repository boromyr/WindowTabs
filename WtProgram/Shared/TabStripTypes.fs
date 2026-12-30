namespace Bemo
open System
open System.Drawing

type Tab = Tab of IntPtr

and TabInfo = {
    text: string
    iconSmall: Icon
    iconBig: Icon
    preview: unit -> Img
    isRenamed: bool
    /// Color the user gave to this tab
    color: Color option
}

and TabDragInfo = {
    tab: Tab
    tabOffset: Pt
    tabInfo: TabInfo
    }

and TabStripPlacment = {
    showInside: bool
    // drawn over the window's own title bar
    inTitleBar: bool
    bounds: Rect
    // space left of the first tab
    leading: int
    }

and TabPart =
    | TabBackground
    | TabIcon
    | TabClose

and TabDirection =
    | TabUp
    | TabDown

and TabAlignment =
    | TabLeft
    | TabCenter
    | TabRight

and TabDock =
    | TabDockTop
    | TabDockBottom
    | TabDockLeft
    | TabDockRight

and TabAppearanceInfo = {
    tabHeight: int
    tabMaxWidth: int
    tabOverlap: int
    tabTextColor : Color
    tabNormalBgColor: Color
    tabHighlightBgColor: Color
    tabActiveBgColor: Color
    tabFlashBgColor: Color
    tabBorderColor: Color
    tabHeightOffset : int
    tabIndentFlipped : int
    tabIndentNormal : int
    tabBorderWidth : int
    tabCornerRadius : int
    /// space between two tabs
    tabGap : int
    /// space between the edge of a tab and its icon or close button
    tabPadding : int
    /// space between the tabs and the edges of the window
    tabEdgeMargin : int
    } with
    // sizes are stored in 96-DPI units; this converts them to physical pixels
    member this.scaled =
        { this with
            tabHeight = Dpi.px this.tabHeight
            tabMaxWidth = Dpi.px this.tabMaxWidth
            tabHeightOffset = Dpi.px this.tabHeightOffset
            tabIndentFlipped = Dpi.px this.tabIndentFlipped
            tabIndentNormal = Dpi.px this.tabIndentNormal
            tabBorderWidth = Dpi.px this.tabBorderWidth
            tabCornerRadius = Dpi.px this.tabCornerRadius
            tabGap = Dpi.px this.tabGap
            tabPadding = Dpi.px this.tabPadding
            tabEdgeMargin = Dpi.px this.tabEdgeMargin }

/// When the tabs show their close button
type CloseButtonMode =
    | CloseAlways
    | CloseOnHover
    | CloseNever
    with
    static member parse text =
        match text with
        | "Hover" -> CloseOnHover
        | "Never" -> CloseNever
        | _ -> CloseAlways
