namespace Bemo
open System
open System.Drawing

type ISprite =
    abstract member image : Img
    abstract member children : List2<Pt * ISprite>
   
[<AutoOpen>]
module Sprite = 
    type ISprite with
        member this.render : Img =
            let image =
                use source = this.image
                source.clone()
            use gr = image.graphics
            let draw (childLocation:Pt, child:ISprite) = 
                use image = child.render
                do  gr.DrawImageUnscaled(image.bitmap, childLocation.Point) 
            do  this.children.reverse.iter draw
            image

        member this.tryHit(pt:Pt, path:List2<ISprite>) =
            let path = path.prepend(this)
            let hitPath = this.children.tryPick <| fun (location, child) ->
                let pt = pt.sub(location)
                child.tryHit(pt, path)
            match hitPath with
            | Some(path) -> Some(path)
            | None ->
                use image = this.image
                if image.containsPoint(pt) 
                then Some(path)
                else None

        member this.hit pt = this.tryHit(pt, List2([])).def(List2([]))
