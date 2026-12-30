namespace Bemo
open System
open System.Drawing
open System.Drawing.Drawing2D
open System.Drawing.Imaging
open System.Windows.Forms

module RoundedRect =
    /// Outline of a rounded rectangle of the given outer size and radius, moved inwards by inset.
    /// Draw it with PixelOffsetMode.Half: whole coordinates are then the edges of the pixels.
    let path (size:Sz) (inset:float32) (radius:float32) =
        let path = new GraphicsPath()
        let w = max 0.0f (float32(size.width) - 2.0f * inset)
        let h = max 0.0f (float32(size.height) - 2.0f * inset)
        let d = min (2.0f * (radius - inset)) (min w h)
        if d > 0.0f then
            let right, bottom = inset + w - d, inset + h - d
            do path.AddArc(inset, inset, d, d, 180.0f, 90.0f)
            do path.AddArc(right, inset, d, d, 270.0f, 90.0f)
            do path.AddArc(right, bottom, d, d, 0.0f, 90.0f)
            do path.AddArc(inset, bottom, d, d, 90.0f, 90.0f)
            do path.CloseFigure()
        else
            do path.AddRectangle(RectangleF(inset, inset, w, h))
        path

module TabColors =
    /// amount 0 gives the first color, 1 the second
    let blend (first:Color) (second:Color) amount =
        let mix (a:byte) (b:byte) = int(Math.Round(float(a) + (float(b) - float(a)) * amount))
        Color.FromArgb(mix first.R second.R, mix first.G second.G, mix first.B second.B)

    /// black or white, whichever reads better on the given color
    let textOn (color:Color) =
        let luminance = 0.299 * float(color.R) + 0.587 * float(color.G) + 0.114 * float(color.B)
        if luminance > 140.0 then Color.Black else Color.White

    /// Colors offered in the tab menu, as text resource and RGB
    let palette = [
        "ColorRed", 0xE05252
        "ColorOrange", 0xE8893A
        "ColorYellow", 0xE8C93A
        "ColorGreen", 0x4CAF6A
        "ColorBlue", 0x3F88E0
        "ColorPurple", 0x9562D6
        "ColorPink", 0xE066A8
        "ColorGray", 0x8A929C
        ]

    /// Menu picture of a color, with a tick when it is the current one
    let swatch (color:Color) isCurrent =
        let img = Img(Sz(16, 16))
        use g = img.graphics
        do g.SmoothingMode <- SmoothingMode.AntiAlias
        use brush = new SolidBrush(color)
        do g.FillEllipse(brush, 1, 1, 14, 14)
        if isCurrent then
            use pen = new Pen(textOn color, 2.0f)
            do g.DrawLines(pen, [| Point(5, 8); Point(7, 10); Point(11, 6) |])
        img

type IconSprite = {
    icon: Icon
    size: Sz
    } with
    interface ISprite with
        member this.image = 
            let bitmap = Img(this.size)
            use g = bitmap.graphics
            try
                // pick the icon image closest to the target size, then scale it to fit exactly
                use sized = new Icon(this.icon, this.size.Size)
                do g.InterpolationMode <- InterpolationMode.HighQualityBicubic
                do g.DrawIcon(sized, Rect(Pt.empty, this.size).Rectangle)
            with | e -> ()
            bitmap
        member this.children = List2()

type CloseButtonSprite = {
    hover: bool
    captured: bool
    size: Sz
    // of the cross, when the mouse is elsewhere
    color: Color
    }
    with
    member private this.bgColor =
        match this.hover, this.captured with
        | true, true -> Some(Color.DimGray)
        | true, false -> Some(Color.DarkRed)
        | _ -> None
    member private this.penColor = if this.bgColor.IsSome then Color.White else this.color
    member private this.pen = new Pen(this.penColor, float32(Dpi.px 2))
    interface ISprite with
        member this.image = 
            let crossOffest = Dpi.px 3
            let bitmap = Img(this.size)
            use g = bitmap.graphics
            use brush = new SolidBrush(this.bgColor.def(Color.FromArgb(1, 1, 1, 1)))
            use pen = this.pen
            g.FillEllipse(brush, Rect(Pt.empty, this.size).Rectangle)
            g.DrawLine(pen, crossOffest, crossOffest, this.size.width - crossOffest, this.size.height - crossOffest)
            g.DrawLine(pen, crossOffest, this.size.height - crossOffest, this.size.width - crossOffest, crossOffest)
            bitmap
        member this.children = List2()

/// The "+" after the last tab that opens a new window of the active tab's program
type NewTabButtonSprite = {
    hover: bool
    captured: bool
    size: Sz
    appearance: TabAppearanceInfo
    }
    with
    interface ISprite with
        member this.image =
            let img = Img(this.size)
            use g = img.graphics
            do g.SmoothingMode <- SmoothingMode.AntiAlias
            let bgColor =
                if this.captured then this.appearance.tabActiveBgColor
                elif this.hover then this.appearance.tabHighlightBgColor
                // nearly transparent, so the button still gets the mouse
                else Color.FromArgb(1, 1, 1, 1)
            use path = RoundedRect.path this.size 0.0f (float32(this.appearance.tabCornerRadius))
            do g.PixelOffsetMode <- PixelOffsetMode.Half
            use brush = new SolidBrush(bgColor)
            do g.FillPath(brush, path)
            do g.PixelOffsetMode <- PixelOffsetMode.Default
            let arm = float32(min this.size.width this.size.height) * 0.22f
            let cx, cy = float32(this.size.width) / 2.0f, float32(this.size.height) / 2.0f
            use pen = new Pen(this.appearance.tabTextColor, float32(Dpi.px 1) * 1.5f)
            do g.DrawLine(pen, cx - arm, cy, cx + arm, cy)
            do g.DrawLine(pen, cx, cy - arm, cx, cy + arm)
            img
        member this.children = List2()

type TabDisplayInfo = {
    // replaces every other background, e.g. while the window asks for attention
    bgColor : Color option
    // given to the tab by the user
    color : Color option
    text: string
    textFont: Font
    icon: Icon
    }
    
type TabSprite<'id> = {
    id: 'id
    isTop: bool
    appearance: TabAppearanceInfo
    displayInfo: TabDisplayInfo
    size: Sz
    onlyIcon: bool
    closeButton: CloseButtonMode
    direction: TabDirection
    hover: TabPart option
    captured: TabPart option
    } with

    member private this.iconSprite =
        {
            IconSprite.icon = this.displayInfo.icon
            size = this.iconSize
        } :> ISprite
    
    member private this.closeButtonSprite = 
        {
            CloseButtonSprite.size = this.closeButtonSize
            hover = this.hover = Some(TabClose)
            captured = this.captured = Some(TabClose)
            color = if this.displayInfo.color.IsSome then this.textColor else Color.Gray
        } :> ISprite

    member private this.isHot = this.hover.IsSome || this.captured.IsSome

    member private this.showsCloseButton =
        this.onlyIcon.not &&
        match this.closeButton with
        | CloseAlways -> true
        | CloseOnHover -> this.isHot
        | CloseNever -> false
       
    // horizontal space between the tab border and its icon / close button
    member private this.edgeWidth =
        // the icon stays inside the narrowest tabs
        between (0, max 0 ((this.size.width - this.iconSize.width) / 2)) this.appearance.tabPadding

    member private this.bgColor =
        match this.displayInfo.bgColor with
        | Some(color) -> color
        | None ->
            let plain =
                if this.isTop then this.appearance.tabActiveBgColor
                elif this.isHot then this.appearance.tabHighlightBgColor
                else this.appearance.tabNormalBgColor
            match this.displayInfo.color with
            // paler on the inactive tabs, so the active one still stands out
            | Some(color) -> TabColors.blend plain color (if this.isTop then 1.0 elif this.isHot then 0.85 else 0.7)
            | None -> plain

    member private this.textColor =
        if this.displayInfo.color.IsSome then TabColors.textOn this.bgColor else this.appearance.tabTextColor

    member private this.drawBackground(g:Graphics) =
        // no more than a quarter of the tab, whatever the settings file says
        let width = between (0, (min this.size.width this.size.height) / 4) this.appearance.tabBorderWidth
        // the line is centered on the path: half its width inwards keeps all of it inside the tab
        use path = RoundedRect.path this.size (float32(width) / 2.0f) (float32(this.appearance.tabCornerRadius))
        use brush = new SolidBrush(this.bgColor)
        do g.SmoothingMode <- SmoothingMode.AntiAlias
        do g.PixelOffsetMode <- PixelOffsetMode.Half
        do g.FillPath(brush, path)
        if width > 0 then
            use pen = new Pen(this.appearance.tabBorderColor, float32(width))
            do g.DrawPath(pen, path)
        // the text is drawn on the usual pixel grid
        do g.PixelOffsetMode <- PixelOffsetMode.Default

    // shrink the icon on short tabs (e.g. inside a title bar) so it keeps some padding
    member private this.iconSize =
        let side = max (Dpi.px 10) (min (Dpi.px 16) (this.size.height - Dpi.px 8))
        Sz(side, side)

    member private this.iconLocation =
        let y = (this.size.height - this.iconSize.height) / 2
        Pt(this.edgeWidth, y)

    member private this.closeButtonSize = Sz(Dpi.px 13, Dpi.px 13)

    member private this.closeButtonLocation =
        let x = this.size.width - this.edgeWidth - this.closeButtonSize.width
        let y = (this.size.height - this.closeButtonSize.height) / 2
        Pt(x, y)

    member this.textLocation =
        let x = this.iconLocation.x + this.iconSize.width + Dpi.px 5
        Pt(x, 0)

    member this.textSize =
        let closeWidth = if this.showsCloseButton then this.closeButtonSize.width else 0
        let width = this.size.width - this.textLocation.x - this.edgeWidth - closeWidth
        let width = max 1 width
        Sz(width, this.size.height)

    member private this.textFormat =
        let format = new StringFormat()
        do format.LineAlignment <- StringAlignment.Center
        do format.Alignment <- StringAlignment.Near
        do format.Trimming <- StringTrimming.EllipsisCharacter
        do format.FormatFlags <- format.FormatFlags ||| StringFormatFlags.NoWrap
        format

    // true when the title doesn't fit and is drawn cut off with an ellipsis
    member this.isTextTruncated =
        if this.onlyIcon then false
        else
            use bmp = new Bitmap(1, 1)
            use g = Graphics.FromImage(bmp)
            use format = this.textFormat
            let size = g.MeasureString(this.displayInfo.text, this.displayInfo.textFont, PointF.Empty, format)
            size.Width > float32(this.textSize.width)

    interface ISprite with
        member this.image =
            let img = Img(this.size)
            use g = img.graphics
            do this.drawBackground(g)
            if this.onlyIcon.not then
                //the text can't be drawn as a separate bitmap because clearcase fonts
                //can't be drawn by gdi+ to a transparent background, need to draw directly on the tab background
                use brush = new SolidBrush(this.textColor)
                use format = this.textFormat
                let bounds = Rect(this.textLocation, this.textSize)
                do g.DrawString(this.displayInfo.text, this.displayInfo.textFont, brush, bounds.Rectangle.RectangleF, format)
            img
        member this.children =
            List2([
                Some(this.iconLocation,this.iconSprite)
                (if this.showsCloseButton then Some(this.closeButtonLocation, this.closeButtonSprite) else None)
                ]).choose(id)

type TabStripSprite<'id> when 'id : equality = {
    tabs: Map2<'id, TabDisplayInfo>
    appearance: TabAppearanceInfo
    hover: ('id * TabPart) option
    captured : ('id * TabPart) option
    lorder: List2<'id>
    zorder: List2<'id>
    size: Sz
    slide: ('id * int) option
    alignment: Bemo.TabAlignment
    direction: TabDirection
    transparent: bool
    onlyIcons: bool
    closeButton: CloseButtonMode
    // space left of the first tab
    leading: int
    showNewTab: bool
    // (hover, captured) of the new tab button
    newTabState: bool * bool
    } with

    // rounded tabs sit side by side with a small gap instead of overlapping
    member private this.tabOverlap =
        // with many tabs the gaps shrink too: they never take more than half of the strip
        let width = float(max 0 (this.size.width - this.leading - this.newTabSlot))
        -(min (float(max 0 this.appearance.tabGap)) (width / 2.0 / float(max 1 this.count)))
    member private this.tabMaxLen = float(this.appearance.tabMaxWidth)

    member private this.tabSprite (tab:'id) = this.tabRecord(tab) :> ISprite

    member private this.tabRecord (tab:'id) =
        {
            TabSprite.id = tab
            isTop =
                match this.zorder.tryHead with
                | Some(top) -> top = tab
                | None -> false 
            displayInfo = this.tabs.find(tab)
            appearance = this.appearance
            size = this.tabSize
            onlyIcon = this.onlyIcons
            closeButton = this.closeButton
            direction = this.direction
            hover = 
                match this.hover with
                | Some(id, part) when id = tab -> Some(part)
                | _ -> None
            captured =
                match this.captured with
                | Some(id, part) when id = tab -> Some(part)
                | _ -> None
        }

    member this.isTabTextTruncated tab = this.tabRecord(tab).isTextTruncated

    member private this.count = this.lorder.length

    member private this.bgImage =
        let bgColor = 
            if this.transparent then Color.FromArgb(0, 0, 0, 0)
            else Color.FromArgb(1, 1, 1, 1) 
        let gr, img = 
            let sz = this.size
            if sz.isEmptyArea then
                let bmp = new Bitmap(1,1)
                let gr = Graphics.FromImage(bmp)
                do gr.SmoothingMode <- SmoothingMode.AntiAlias
                (gr, bmp)
            else
                let bmp = new Bitmap(sz.width, sz.height)
                let gr = Graphics.FromImage(bmp)
                do gr.SmoothingMode <- SmoothingMode.AntiAlias
                (gr, bmp)   
        use _gr = gr
        let bounds = Rect(Pt(), this.size)
        use bgBrush = new SolidBrush(bgColor)
        do  gr.FillRectangle(bgBrush, bounds.Rectangle)
        img.img

    member private this.newTabGap = Dpi.px 4

    member this.newTabButtonSize =
        let side = max 0 (this.size.height - 2)
        Sz(side, side)

    // room taken right of the last tab by the new tab button
    member private this.newTabSlot =
        if this.showNewTab then this.newTabGap + this.newTabButtonSize.width else 0

    member this.newTabButtonLocation =
        let lastTabRight = this.tabOffset (this.count - 1) + this.tabLength + this.alignmentOffset
        let x = if this.count = 0 then float(this.leading) else lastTabRight + float(this.newTabGap)
        Pt(int(x), 1)

    member private this.newTabButtonSprite =
        {
            NewTabButtonSprite.hover = fst this.newTabState
            captured = snd this.newTabState
            size = this.newTabButtonSize
            appearance = this.appearance
        } :> ISprite

    member private this.tabLengthWithOverlap tabOverlap =
        let tsWidth = float(this.size.width - this.leading - this.newTabSlot)
        let tsWidth =
            if this.count < 2 then tsWidth 
            else 
                let tsWidth = tsWidth + float(this.count - 1) * tabOverlap
                tsWidth / float(this.count)
        min tsWidth this.tabMaxLen

    member private this.tabLength = this.tabLengthWithOverlap this.tabOverlap

    member private this.tabOffset index =
        let tabOffset = this.tabLength - this.tabOverlap
        float(this.leading) + float(index) * tabOffset

    member private this.alignmentOffset =
        let lastIndex = this.count - 1
        let lastTabRight = this.tabOffset lastIndex + this.tabLength
        let widthOfEmptySpace = float(this.size.width - this.newTabSlot) - lastTabRight
        match this.alignment with
        | TabLeft -> 0.0
        | TabCenter -> widthOfEmptySpace / 2.0
        // room for the caption buttons, as far as the tabs leave any
        | TabRight -> max 0.0 (widthOfEmptySpace - float(Dpi.px 60))
            
    member this.tabLocation tab =
        match this.slide with
        | Some(slideTab, x) when tab = slideTab-> 
            let bounds = (this.leading, this.size.width - int(this.tabLength))
            Pt(between bounds x, 1)
        | _ -> 
            let x = this.tabOffset (this.adjustedLorder.findIndex((=)tab))
            let x = x + this.alignmentOffset
            Pt(int(x), 1)

    member this.tabSize = Sz(int(this.tabLength), (this.size.height) - 2)

    member this.movedTab =
        match this.slide with
        | Some(tab, x) ->
            let index = 
                if this.count = 0 then 0
                else
                    let x = float(x)
                    let x = x - this.alignmentOffset - float(this.leading)
                    let mid = x + this.tabLength / 2.0
                    int((mid - this.tabOverlap / 2.0) / (this.tabLength - this.tabOverlap))
            Some(tab, index)
        | None -> None

    member this.adjustedLorder : List2<'id> =
        match this.movedTab with
        | Some(tab, index) -> this.lorder.move((=)tab, index)
        | None -> this.lorder

    
    member this.sprite =
        {
            new ISprite with
            member x.image = this.bgImage 
            member x.children =
                let tabs = this.zorder.map <| fun (tab:'id) ->
                    (this.tabLocation tab, this.tabSprite(tab))
                if this.showNewTab then tabs.append((this.newTabButtonLocation, this.newTabButtonSprite))
                else tabs
        }

    member this.hitsNewTabButton pt =
        match this.sprite.hit(pt).tryHead with
        | Some(:? NewTabButtonSprite) -> true
        | _ -> false

    member this.renderTab tab = this.tabSprite(tab).render

    member this.render = this.sprite.render

    member this.tryHit pt = 
        let path = this.sprite.hit(pt)
        maybe {
            let! tab = path.tryPick <| fun sprite ->
                match sprite with
                | :? TabSprite<'id> as ts -> Some(ts.id)
                | _ -> None 
            let part : TabPart = 
                match path.head with
                | :? TabSprite<'id> -> TabBackground
                | :? IconSprite -> TabIcon
                | :? CloseButtonSprite -> TabClose
                | _ -> TabBackground
            return tab,part
        }
