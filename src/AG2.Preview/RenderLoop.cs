using System.Collections.Concurrent;
using System.Diagnostics;

namespace AG2.Preview;

// One owner for GL and animation state. No work item may synchronously invoke the UI thread.
internal sealed class RenderLoop : IDisposable
{
    private sealed record Work(Action Run, Action<Exception> Fail)
    {
        public void Execute() { try { Run(); } catch (Exception ex) { Fail(ex); } }
    }
    private readonly ConcurrentQueue<Work> pending = new();
    private readonly AutoResetEvent wake = new(false);
    private readonly object gate = new();
    private readonly Thread thread;
    private readonly Action<Exception> failure;
    private volatile bool stopping;
    private bool disposed;
    private Exception? terminalError;

    public RenderLoop(Action initialize, Action frame, Action release, Action<Exception> failure)
    {
        this.failure = failure;
        thread = new Thread(() => Run(initialize, frame, release)) { IsBackground = true, Name = "AG2 model render" };
        thread.Start();
    }
    public Task<T> InvokeAsync<T>(Func<T> action)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(new(() => completion.TrySetResult(action()), ex => completion.TrySetException(ex)));
        return completion.Task;
    }
    public T Invoke<T>(Func<T> action) => InvokeAsync(action).GetAwaiter().GetResult();
    public void Post(Action action) => Enqueue(new(action, ex => { if (!stopping) failure(ex); }));
    private void Enqueue(Work work)
    {
        lock (gate)
        {
            if (stopping) { work.Fail(terminalError ?? new ObjectDisposedException(nameof(RenderLoop))); return; }
            pending.Enqueue(work); wake.Set();
        }
    }
    private void Run(Action initialize, Action frame, Action release)
    {
        try
        {
            initialize();
            long nextFrame = Stopwatch.GetTimestamp();
            while (!stopping)
            {
                // Bound each batch so a stream of mouse/parameter events cannot starve frames.
                for (int i = 0; i < 128 && !stopping && pending.TryDequeue(out var work); i++) work.Execute();
                if (stopping) break;
                long now = Stopwatch.GetTimestamp();
                if (now >= nextFrame)
                {
                    frame();
                    nextFrame = now + Stopwatch.Frequency / 60;
                }
                int delay = (int)Math.Clamp(Math.Ceiling((nextFrame - Stopwatch.GetTimestamp()) * 1000.0 / Stopwatch.Frequency), 1, 17);
                if (pending.IsEmpty) wake.WaitOne(delay);
            }
        }
        catch (Exception ex) { terminalError = ex; failure(ex); }
        finally
        {
            lock (gate)
            {
                stopping = true;
                while (pending.TryDequeue(out var work)) work.Fail(terminalError ?? new ObjectDisposedException(nameof(RenderLoop)));
            }
            try { release(); } catch (Exception ex) { failure(ex); }
        }
    }
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true; stopping = true; wake.Set();
        }
        thread.Join(); // Render work never waits on UI, including during teardown.
        wake.Dispose();
    }
}
