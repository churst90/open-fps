using System.Collections.Concurrent;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace OpenFPS.Server.Core;

/// <summary>
/// Writes the server's log on a thread of its own. The console and the file were written on the tick that
/// logged, and the console blocks while a terminal or screen reader reads it (docs/SERVER_PLAN.md, batch 1).
/// </summary>
public sealed class BackgroundLogSink : ILogEventSink, IDisposable
{
    /// <summary>Lines held while the writer is slow; past this they are counted, not kept.</summary>
    public const int Capacity = 20_000;

    private readonly BlockingCollection<LogEvent> _queue = new(new ConcurrentQueue<LogEvent>(), Capacity);
    private readonly Logger _writer;
    private readonly Thread _thread;
    private long _dropped;

    /// <param name="writer">The sinks that do the writing (console, file), owned and disposed by this sink.</param>
    public BackgroundLogSink(Logger writer)
    {
        _writer = writer;
        _thread = new Thread(Run) { IsBackground = true, Name = "log writer", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    public void Emit(LogEvent logEvent)
    {
        if (!_queue.TryAdd(logEvent)) Interlocked.Increment(ref _dropped);
    }

    private void Run()
    {
        foreach (var logEvent in _queue.GetConsumingEnumerable())
        {
            long dropped = Interlocked.Exchange(ref _dropped, 0);
            if (dropped > 0) _writer.Warning("The log writer fell behind; {Dropped} line(s) were not written.", dropped);
            _writer.Write(logEvent);
        }
    }

    /// <summary>Writes what is queued, then closes the writers; at most a few seconds, so a stuck console
    /// cannot hold the exit.</summary>
    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join(TimeSpan.FromSeconds(5));
        _writer.Dispose();
    }
}
