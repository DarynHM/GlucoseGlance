using System.Collections.Concurrent;
using GlucoseGlance.Windows;

namespace GlucoseGlance.UI;

/// <summary>
/// One background thread for network work, so the UI never blocks. It sleeps until work is
/// queued, which is at most once per refresh.
/// </summary>
internal sealed class Worker : IDisposable
{
    private readonly BlockingCollection<Action> queue = new(boundedCapacity: 8);
    private readonly Thread thread;

    public Worker()
    {
        this.thread = new Thread(this.Run, maxStackSize: 256 * 1024)
        {
            IsBackground = true,
            Name = "GlucoseGlance network",
        };
        this.thread.Start();
    }

    /// <summary>Queues work; drops it if the queue is full (the network is stuck), rather than piling up.</summary>
    public void Post(Action work) => this.queue.TryAdd(work);

    public void Dispose()
    {
        this.queue.CompleteAdding();
        this.queue.Dispose();
    }

    private void Run()
    {
        try
        {
            foreach (var work in this.queue.GetConsumingEnumerable())
            {
                try
                {
                    work();
                }
#pragma warning disable CA1031 // one failed job must not stop the worker
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    Log.Error("background work", ex);
                }
            }
        }
        catch (ObjectDisposedException)
        {
            // shutting down
        }
    }
}

/// <summary>Runs callbacks on the UI thread by posting a message to the main window.</summary>
internal static class UiThread
{
    public const uint InvokeMessage = User32.WM_APP + 2;

    private static readonly ConcurrentQueue<Action> Pending = new();
    private static nint target;

    public static void Initialize(nint hwnd) => target = hwnd;

    public static void Post(Action action)
    {
        Pending.Enqueue(action);
        User32.PostMessageW(target, InvokeMessage, 0, 0);
    }

    public static void RunPending()
    {
        while (Pending.TryDequeue(out var action))
        {
            action();
        }
    }
}
