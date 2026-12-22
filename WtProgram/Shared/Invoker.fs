namespace Bemo
open System
open System.Threading
open System.Windows.Forms

type InvokeDelegate<'a> = delegate of unit -> 'a
[<AllowNullLiteral>]
type Invoker() as this =
    let form = 
        let f = new Form()
        f.Handle.ignore
        f

    let lockDispose f = lock this <| fun() -> if form.IsDisposed.not then f()

    member this.invokeRequired = form.InvokeRequired

    member this.invoke f= 
        if this.invokeRequired then
            form.Invoke(InvokeDelegate(fun() -> f()), null) :?> 'a
        else
            f()

    member this.asyncInvoke f = 
        lockDispose <| fun() ->
            form.BeginInvoke(MethodInvoker(fun() -> f())).ignore

    interface IDisposable with
        member this.Dispose() =
            lockDispose <| fun() ->
                form.Dispose()

type InvokerService =
    [<DefaultValue>]
    [<ThreadStatic>]
    static val mutable private _invoker : Invoker

    static member invoker
        with get() =
            if InvokerService._invoker = null then
                InvokerService._invoker <- Invoker()
            InvokerService._invoker

/// The timers running on this thread. A running timer keeps itself, and all it refers to, in
/// memory even after its thread has ended, so they are stopped when the thread ends.
type private RunningTimers =
    [<DefaultValue>]
    [<ThreadStatic>]
    static val mutable private _timers : System.Collections.Generic.HashSet<Timer>

    static member timers
        with get() =
            if RunningTimers._timers = null then
                RunningTimers._timers <- System.Collections.Generic.HashSet<Timer>()
            RunningTimers._timers

module ThreadHelper =
    let queueBackground f =
        System.Threading.ThreadPool.QueueUserWorkItem(Threading.WaitCallback(fun _ -> f())).ignore

    let startOnThreadAndWait fStart =
        let evt = ManualResetEvent(false)
        let results = ref None
        let start() =
            results := Some(fStart())
            evt.Set().ignore
            Application.EnableVisualStyles()
            Application.Run()
            RunningTimers.timers |> Seq.iter (fun timer -> timer.Dispose())
        let thread = Thread(ThreadStart(start))
        thread.SetApartmentState(ApartmentState.STA)
        thread.Start()
        evt.WaitOne().ignore
        results.Value.Value

    /// Runs f on this thread after the interval (ms), unless disposed or the thread ends before.
    let cancelablePostBack interval f =
        let timer = new System.Windows.Forms.Timer()
        let timers = RunningTimers.timers
        let cancel() =
            timer.Dispose()
            timers.Remove(timer).ignore
        timers.Add(timer).ignore
        timer.Interval <- interval
        timer.Tick.Add <| fun _ ->
            cancel()
            f()
        timer.Start()
        { new IDisposable with member x.Dispose() = cancel() }
