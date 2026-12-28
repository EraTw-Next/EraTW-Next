#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

internal interface IBacklogViewService
{
    int Count { get; }
    int Position { get; }
    string? Current { get; }
    Task<bool> SearchAsync(string query, Func<CancellationToken, IEnumerable<string>> read);
    void Move(int step);
    bool Copy(Action<string> write);
    void Clear();
}

// One view owns a query at a time. Only the reader and literal matching run
// off-thread. UI state is published on the caller's synchronization context.
internal sealed class BacklogViewService : IBacklogViewService
{
    private CancellationTokenSource? _pending;
    private List<string> _matches = [];
    public int Count => _matches.Count;
    public int Position { get; private set; }
    public string? Current => Position == 0 ? null : _matches[Position - 1];

    public async Task<bool> SearchAsync(string query, Func<CancellationToken, IEnumerable<string>> read)
    {
        Clear();
        if (string.IsNullOrWhiteSpace(query)) return true;
        using var scope = new CancellationTokenSource();
        _pending = scope;
        try
        {
            var matches = await Task.Run(() =>
            {
                var found = new List<string>();
                foreach (string paragraph in read(scope.Token))
                {
                    using var reader = new StringReader(paragraph);
                    while (reader.ReadLine() is { } line)
                    {
                        scope.Token.ThrowIfCancellationRequested();
                        if (line.Contains(query, StringComparison.OrdinalIgnoreCase)) found.Add(line);
                    }
                }
                return found;
            }, scope.Token);
            if (_pending != scope) return false;
            _matches = matches;
            Position = Count > 0 ? 1 : 0;
            return true;
        }
        catch (Exception) when (scope.IsCancellationRequested) { return false; }
        finally { if (_pending == scope) _pending = null; }
    }

    public void Move(int step)
    {
        if (Count > 0) Position = (Position - 1 + Count + step) % Count + 1;
    }

    public bool Copy(Action<string> write)
    {
        if (Current is not { } line) return false;
        write(line);
        return true;
    }

    public void Clear()
    {
        _pending?.Cancel();
        _pending = null;
        _matches = [];
        Position = 0;
    }
}
