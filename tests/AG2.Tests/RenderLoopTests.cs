using System.Collections.Concurrent;
using AG2.Preview;

internal static class RenderLoopTests
{
    public static void Run(Action<bool, string> assert)
    {
        int caller = Environment.CurrentManagedThreadId, initialized = 0, released = 0, frames = 0;
        var errors = new ConcurrentQueue<Exception>();
        var loop = new RenderLoop(() => initialized = Environment.CurrentManagedThreadId,
            () => Interlocked.Increment(ref frames), () => released = Environment.CurrentManagedThreadId, errors.Enqueue);
        try
        {
            assert(loop.Invoke(() => Environment.CurrentManagedThreadId) == initialized && initialized != caller, "Render jobs run on the GL owner thread");
            assert(SpinWait.SpinUntil(() => Volatile.Read(ref frames) >= 3, 3000), "Frames continue without a UI message pump");
            var sequence = new List<int>();
            for (int i = 0; i < 20; i++) { var value = i; loop.Post(() => sequence.Add(value)); }
            assert(loop.Invoke(() => sequence.SequenceEqual(Enumerable.Range(0, 20))), "Parameter commands execute in FIFO order before snapshot reads");
            bool failed = false;
            try { loop.Invoke<int>(() => throw new InvalidDataException("expected failure")); } catch (InvalidDataException) { failed = true; }
            assert(failed && loop.Invoke(() => 42) == 42, "Failed loading commands report errors without stopping rendering");
        }
        finally { loop.Dispose(); }
        assert(released == initialized && errors.IsEmpty, "GL resources are released on the same render thread");
        loop.Dispose();
        bool rejected = false;
        try { loop.Invoke(() => 1); } catch (ObjectDisposedException) { rejected = true; }
        assert(rejected, "Commands after shutdown fail instead of waiting forever");

        using var broken = new RenderLoop(() => throw new InvalidOperationException("startup"), () => { }, () => { }, _ => { });
        var pending = broken.InvokeAsync(() => 1);
        assert(SpinWait.SpinUntil(() => pending.IsCompleted, 3000) && pending.IsFaulted, "Startup failure completes pending commands");
        _ = pending.Exception;
    }
}
