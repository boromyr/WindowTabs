namespace Bemo
open System
open System.Collections.Generic
open System.Drawing
open System.Diagnostics
open System.IO
open System.Reflection
open System.Runtime.InteropServices
open System.Threading
open System.Windows.Forms
open Microsoft.FSharp.Reflection
open Bemo.Win32
//open Bemo.Licensing
open Newtonsoft.Json
open Newtonsoft.Json.Linq
    
type LaunchGroup(gi:IGroup, commands:List2<string * string option>) as this =

    let pidsCell = ref (Set2())
    // Many programs (Explorer, browsers) hand a new window over to a process already running,
    // so a window of the same program that shows up soon after the launch also counts.
    let paths = Set2(commands.map(fun (cmd, _) -> cmd.ToLowerInvariant()))
    let deadline = DateTime.Now.AddSeconds(10.0)
    member this.group = gi
    member this.pids = pidsCell.Value
    member this.isExpired = DateTime.Now > deadline
    member this.matches(window:Window) =
        pidsCell.Value.contains(window.pid.pid) ||
        paths.contains(window.pid.processPath.ToLowerInvariant())
    member this.run(fileName:string, arguments:string option) =
        let psi = ProcessStartInfo()
        psi.UseShellExecute <- true
        psi.FileName <- fileName
        psi.WorkingDirectory <- Path.GetDirectoryName(fileName)
        if arguments.IsSome then
            psi.Arguments <- arguments.Value

        try
            match Process.Start(psi) with
            | null -> None
            | proc -> Some(proc.Id)
        with _ -> None

    member this.launch() =
        pidsCell := Set2(commands.choose(fun(cmd,args) -> this.run(cmd, args)))

type Launcher() as this =
    let Cell = CellScope()
    let groupsCell = Cell.create(Set2<LaunchGroup>())

    member private this.removeExpired() =
        if groupsCell.value.items.any(fun lg -> lg.isExpired) then
            groupsCell.map(fun s -> Set2(s.items.where(fun lg -> lg.isExpired.not)))

    member this.launch(group, commands) =
        let lg = LaunchGroup(group, commands)
        groupsCell.map(fun s -> s.add lg)
        lg.launch()

    member this.isLaunching(group) =
        this.removeExpired()
        groupsCell.value.items.any(fun lg -> lg.group = group)

    /// The group a window opened by a launch goes to; each launch places one window.
    member this.findGroup(window:Window) =
        this.removeExpired()
        match groupsCell.value.items.tryFind(fun lg -> lg.matches(window)) with
        | Some(lg) ->
            groupsCell.map(fun s -> s.remove lg)
            Some(Some(lg.group))
        | None -> None
