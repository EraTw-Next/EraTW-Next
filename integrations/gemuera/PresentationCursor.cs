#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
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
    private Task<IReadOnlyList<NativeEvent>>? _loading, _ahead;
    private IReadOnlyList<NativeEvent>? _page;
    private int _pageIndex;
    private bool _disposed;
    private double _maximumReadMs;
    private int _lastReadThreadId;
    public long Position { get; private set; }
    public double MaximumReadMs => Volatile.Read(ref _maximumReadMs);
    internal int LastReadThreadId => Volatile.Read(ref _lastReadThreadId);

    public PresentationCursor(PresentationJournal journal, Action<NativeEvent>? observeKojo = null)
    {
        _journal = journal;
        _observeKojo = observeKojo;
    }

    public bool TryTake(out NativeEvent entry)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        entry = null!;
        long started = Stopwatch.GetTimestamp();
        while (true)
        {
            if (_page is null || _pageIndex == _page.Count)
            {
                _page = null;
                long first = Position;
                if (_loading is null)
                {
                    // Arm a single worker read while idle. A short timed
                    // prompt should not spend its first render frame just
                    // scheduling disk IO. ContinueWith always targets the
                    // pool, including publication during registration.
                    _loading = _journal.WaitForAppend(first).ContinueWith(_ => Read(first),
                        _stop.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
                }
                if (!_loading.IsCompleted)
                {
                    // Start the successor on the worker even when a whole page of
                    // diagnostics will be consumed in one UI call. A short tail
                    // can grow during IO, so use the actual returned length.
                    if (_ahead is null && _journal.Count > first + PageSize)
                        _ahead = _loading.ContinueWith(t => Read(first + t.Result.Count), _stop.Token,
                            TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
                    return false;
                }
                var loading = _loading;
                _loading = _ahead;
                _ahead = null;
                _page = loading.GetAwaiter().GetResult(); // Completed task only.
                _pageIndex = 0;
                if (_page.Count == 0) return false;
                long next = first + _page.Count;
                if (_loading is null && next < _journal.Count)
                    _loading = Task.Run(() => Read(next), _stop.Token);
            }
            entry = _page[_pageIndex++];
            if (entry.SessionId != _journal.SessionId || entry.Sequence != Position + 1)
                throw new InvalidOperationException("Presentation cursor encountered an identity or sequence gap.");
            Position++;
            if (entry.Kind != "kojo") return true;
            if (entry.Kojo is null) throw new InvalidOperationException("Missing kojo trace.");
            _observeKojo?.Invoke(entry);
            entry = null!;
            // Pure metadata pages do not return through the outer apply loop.
            if ((_pageIndex % MetadataCheckInterval == 0 || _pageIndex == _page.Count) &&
                Stopwatch.GetElapsedTime(started).TotalMilliseconds >= 2) return false;
        }
    }

    private IReadOnlyList<NativeEvent> Read(long first)
    {
        Volatile.Write(ref _lastReadThreadId, Environment.CurrentManagedThreadId);
        long start = Stopwatch.GetTimestamp();
        try { return _journal.ReadPage(first, PageSize); }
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
        _page = null;
        foreach (var loading in new[] { _loading, _ahead })
        {
            if (loading is null) continue;
            // A bounded read already executing may finish after a session switch.
            // Observe its failure without delivering it into the new session.
            _ = loading.ContinueWith(t => { _ = t.Exception; },
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted |
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
        _stop.Dispose();
    }
}
