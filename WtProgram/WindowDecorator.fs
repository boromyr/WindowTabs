namespace Bemo
open System
open System.Drawing

module StripLayout =
    /// The space asked on each side of the tabs, but always leaving them at least half of the width.
    let sideSpace width space = between (0, max 0 (width / 4)) space

    /// Where the tab strip goes in a window's title bar (the part left of its caption buttons), and the
    /// space to leave in it left of the first tab. The strip draws its tabs one pixel below its top.
    let inTitleBar (titleBar:Rect) isMaximized (appearance:TabAppearanceInfo) =
        let margin = max 0 appearance.tabEdgeMargin
        let height = max 3 appearance.tabHeight
        // the tabs cannot be higher than the title bar; a large margin leaves them half of it
        let top = min (margin - 1) (titleBar.height - min height (titleBar.height / 2))
        let height = min height (titleBar.height - top)
        let left = sideSpace titleBar.width (margin + appearance.tabIndentNormal)
        // the caption buttons always keep some distance
        let right = sideSpace titleBar.width (max margin (Dpi.px 4) + appearance.tabIndentNormal)
        // A maximized window's title bar starts at the edge of the screen: so does the strip, to catch the
        // mouse there. Otherwise the margin is left to the window, whose corner is used to resize it.
        let outside = if isMaximized then 0 else min left margin
        let bounds =
            Rect(
                Pt(titleBar.x + outside, titleBar.y + top),
                Sz(titleBar.width - outside - right, height))
        bounds, left - outside

type WindowDecorator = {
    windowBounds: Rect
    monitorBounds: List2<Rect>
    decoratorHeight : int
    decoratorHeightOffset : int
    decoratorIndentFlipped : int
    decoratorIndentNormal : int
    decoratorEdgeMargin : int
    } with

    member private this.screenRegion =
        this.monitorBounds.fold (Rgn()) <| fun screenRegion monitorBounds ->
            let monitorRegion = Rgn(monitorBounds)
            screenRegion.union(monitorRegion)

    member private this.indent(isCentered) =
        let indent = if isCentered then this.decoratorIndentFlipped else this.decoratorIndentNormal
        StripLayout.sideSpace this.windowBounds.width (indent + this.decoratorEdgeMargin)

    member private this.outsideBounds =
        let rect = this.windowBounds
        let indent = this.indent(false)
        Rect(
            Pt(rect.x + indent, rect.y - this.decoratorHeight + this.decoratorHeightOffset),
            Sz(rect.width - 2 * indent, this.decoratorHeight)
        )

    member this.insideBounds = 
        let rect = this.windowBounds
        let indent = this.indent(true)
        Rect(
            Pt(rect.x + indent, rect.y - 1), // offset by one so it covers edge case #741
            Sz(rect.width - 2 * indent, this.decoratorHeight)
        )

    member this.shouldShowInside = 
        let decoratorOutsideRegion = Rgn(this.outsideBounds)
        let decoratorInsideRegion = Rgn(this.insideBounds)
        this.monitorBounds.any <| fun monitorBounds ->
            let monitorRegion = Rgn(monitorBounds)
            let onMonitorInsideRegion = monitorRegion.intersect(decoratorInsideRegion)
            let onMonitorOutsideRegion = monitorRegion.intersect(decoratorOutsideRegion)
            onMonitorInsideRegion.box.height > onMonitorOutsideRegion.box.height

    member this.bounds : Rect =
        if this.shouldShowInside then this.insideBounds else this.outsideBounds
    

