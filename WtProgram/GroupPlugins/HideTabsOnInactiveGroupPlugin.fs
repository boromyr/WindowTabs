namespace Bemo
open System

type HideTabsOnInactiveGroupPlugin() =
    let Cell = CellScope()
    let isDragging = Cell.create(false)

    // Looked up once on the group's own thread: drags and setting changes are announced from the
    // thread of another group, or of no group at all, where Services would give the wrong one.
    let mutable group = Unchecked.defaultof<WindowGroup>
    let mutable tabStrip = Unchecked.defaultof<TabStrip>

    member this.shouldShowCompact = 
        group.isForeground.value.not &&
        group.isMouseOver.value.not &&
        isDragging.value.not &&
        Services.settings.getValue("hideInactiveTabs").cast<bool>()

    member private this.onShowCompactChanged() =
        if this.shouldShowCompact then
            tabStrip.alpha <- byte(0x60)
        else
            tabStrip.alpha <- byte(0xFF)

    interface IDragDropNotification with
        member this.dragBegin() = group.invokeAsync <| fun() ->
            isDragging.set(true)

        member this.dragEnd() = group.invokeAsync <| fun() ->
            isDragging.set(false)

    interface IPlugin with
        member this.init() =
            group <- Services.get<WindowGroup>()
            tabStrip <- Services.get<TabStrip>()
            Services.dragDrop.registerNotification(this :> IDragDropNotification)
            group.exited.Add <| fun() ->
                Services.dragDrop.unregisterNotification(this :> IDragDropNotification)
            group.onSettingChanged "hideInactiveTabs" <| fun(_) ->
                group.invokeAsync <| fun() ->
                    this.onShowCompactChanged()
            group.zorder.changed.Add <| fun() ->
                this.onShowCompactChanged()
            group.isForeground.changed.Add <| fun() ->
                this.onShowCompactChanged()
            group.isMouseOver.changed.Add <| fun() ->
                this.onShowCompactChanged()
            Cell.listen <| fun() ->
                isDragging.value.ignore
                this.onShowCompactChanged()