#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

/// <summary>
/// Single-consumer cursor. At most one page is prefetched; disk IO and JSON
/// decoding never run on the caller's UI thread. The journal retains the rest.
/// Disposing a cursor does not close or delete its session's history.
/// </summary>
internal sealed class PresentationCursor : IDisposable
{
    private const int PageSize = 128;
    private const int MetadataCheckInterval = 64;
    private readonly PresentationJournal _journal;
    private readonly Action<NativeEvent>? _observeKojo;
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<NativeEvent> _pending = Channel.CreateBounded<NativeEvent>(
        new BoundedChannelOptions(PageSize) { SingleReader = true, SingleWriter = true });
    private readonly Task _pump;
    private TaskCompletionSource? _refill;
    private bool _disposed;
    private double _maximumReadMs;
    private int _lastReadThreadId;
    public long Position { get; private set; }
    public double MaximumReadMs => Volatile.Read(ref _maximumReadMs);
    internal int BufferedCount => _pending.Reader.Count;
    internal int LastReadThreadId => Volatile.Read(ref _lastReadThreadId);

    public PresentationCursor(PresentationJournal journal, Action<NativeEvent>? observeKojo = null)
    {
        _journal = journal;
        _observeKojo = observeKojo;
        var token = _stop.Token;
        _pump = Task.Run(() => PumpAsync(token));
    }

    // An append burst can publish display text and the input boundary in
    // different short reads. Continue to the boundary without waiting for
    // the UI to drain each fragment first. Only the worker can back up.
    private async Task PumpAsync(CancellationToken stop)
    {
        long first = 0;
        while (true)
        {
            stop.ThrowIfCancellationRequested();
            await _journal.WaitForAppend(first).WaitAsync(stop).ConfigureAwait(false);
            // Once full, batch disk reads instead of reopening and scanning
            // the journal for every single event a slow UI consumes.
            if (BufferedCount == PageSize)
            {
                var refill = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Interlocked.Exchange(ref _refill, refill);
                if (BufferedCount > PageSize / 2)
                    await refill.Task.WaitAsync(stop).ConfigureAwait(false);
                Interlocked.CompareExchange(ref _refill, null, refill);
            }
            var page = Read(first, PageSize - BufferedCount);
            foreach (var entry in page)
            {
                await _pending.Writer.WriteAsync(entry, stop).ConfigureAwait(false);
                ++first;
            }
        }
    }

    public bool TryTake(out NativeEvent entry)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        entry = null!;
        long started = Stopwatch.GetTimestamp();
        int metadata = 0;
        while (true)
        {
            // Observe failure first so a final successful write cannot be skipped.
            bool failed = _pump.IsFaulted;
            if (!_pending.Reader.TryRead(out var current))
            {
                if (failed) _pump.GetAwaiter().GetResult();
                return false;
            }
            if (Volatile.Read(ref _refill) != null && BufferedCount <= PageSize / 2)
                Interlocked.Exchange(ref _refill, null)?.TrySetResult();
            entry = current;
            if (entry.SessionId != _journal.SessionId || entry.Sequence != Position + 1)
                throw new InvalidOperationException("Presentation cursor encountered an identity or sequence gap.");
            Position++;
            if (entry.Kind != "kojo") return true;
            if (entry.Kojo is null) throw new InvalidOperationException("Missing kojo trace.");
            _observeKojo?.Invoke(entry);
            entry = null!;
            // Pure metadata pages do not return through the outer apply loop.
            if (++metadata % MetadataCheckInterval == 0 &&
                Stopwatch.GetElapsedTime(started).TotalMilliseconds >= 2) return false;
        }
    }

    private IReadOnlyList<NativeEvent> Read(long first, int limit)
    {
        Volatile.Write(ref _lastReadThreadId, Environment.CurrentManagedThreadId);
        long start = Stopwatch.GetTimestamp();
        try { return _journal.ReadPage(first, limit); }
        finally
        {
            Volatile.Write(ref _maximumReadMs, Math.Max(_maximumReadMs,
                Stopwatch.GetElapsedTime(start).TotalMilliseconds));
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        // A read in progress may finish after a session switch.
        _ = _pump.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        _stop.Dispose();
    }
}
