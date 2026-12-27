#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private BacklogSearch _backlog = null!;
    private Action<string> _writeHistoryLine = DisplayServer.ClipboardSet;

    private void BuildBacklog(HBoxContainer header, VBoxContainer layout)
    {
        _backlog = new BacklogSearch();
        header.AddChild(_backlog);
        layout.AddChild(_backlog.Result);
        _backlog.Attach(_historyText, () => ReadingHistory && !_historyLoading &&
            (_historyOpened is null || SameHistoryBranch(_historyOpened, NextBridge.Latest) &&
                (!_playerHistory || _paragraphs.Count > 0 || NextBridge.Latest?.SameInput(_historyOpened) == true)),
            line => _writeHistoryLine(line));
        _backlog.Query.FocusEntered += () =>
        {
            if (ReadingHistory) _overlays.Open(UiLayer.Search, _historyText, _backlog.ExitSearch);
        };
        _historyText.FocusEntered += () =>
        {
            // Clearing the query reveals the original body. Once the reader
            // returns there, Back must not pop an invisible search first.
            if (ReadingHistory && _overlays.Top == UiLayer.Search && !_backlog.Result.Visible &&
                string.IsNullOrWhiteSpace(_backlog.Query.Text)) _overlays.Closed(UiLayer.Search);
        };
    }

    // If the reviewed history is empty, offer a separate, clearly scoped
    // find-in-page operation. Never fall through to the technical journal.
    private void BindCurrentReading()
    {
        if (_paragraphs.Count > 0 || !ReadingHistory || !_playerHistory ||
            _historyOpened is not { Choices.Length: 0 } page || !ReferenceEquals(page, _shown) ||
            !ReferenceEquals(page, _boundScroll) || NextBridge.Latest?.SameInput(page) != true ||
            _scroll?.CurrentSearchPage(page) is not { Length: > 0 } text) return;
        _backlog.Bind("仅查找当前正文 · 最近 200 行", _ => new[] { text });
        _historyLocation.Text = "回顾仅收录已完成的剧情片段。上方可查找当前正文的最近 200 行。";
    }

    private void BindPlayerBacklog()
    {
        if (_paragraphs.Count == 0) return;
        // Include the portion above the current scroll window. Speaker headings
        // and empty-state labels belong only to the reader, never to a result.
        string[] paragraphs = _paragraphs.Select(p => p.Text).ToArray();
        _backlog.Bind("查找回顾", _ => paragraphs);
    }

    private void BindSessionBacklog(long through)
    {
        if (through == 0) { _backlog.Reset(); return; }
        string path = _historyPaths[_historySessions.Selected];
        var live = NextBridge.Journal;
        bool trace = _historyTechnical.ButtonPressed;
        bool preview = _showHistoryPerformancePreview && _historyPerformancePreview.ButtonPressed;
        bool scroll = _scroll != null;
        _backlog.Bind("查找本会话", Read);

        IEnumerable<string> Read(CancellationToken stop)
        {
            using var archive = live?.Path == path ? null : PresentationJournal.OpenReadOnly(path);
            var journal = archive ?? live!;
            for (long start = 0; start < through; start += 256)
            {
                stop.ThrowIfCancellationRequested();
                var page = journal.ReadPage(start, (int)Math.Min(256, through - start));
                string text = HistoryPageText(page, scroll, trace, preview);
                yield return scroll ? ScrollText(text) : text;
            }
        }
    }

    private static string HistoryPageText(IEnumerable<NativeEvent> page, bool scroll, bool trace, bool preview)
    {
        if (trace)
            return string.Join("\n", page.Select(e =>
                $"#{e.Sequence} {e.Kind} {e.Source?.File}:{e.Source?.Line} {e.Source?.Function}" +
                (e.Count > 0 ? $" · {e.Count} 行" : "") + $"\n{e.Text}" +
                (e.State is null ? "" : $"请求 {e.State.RequestId} · {e.State.InputType}")));
        var printed = page.Where(e => e.Kind == "append" && (!scroll || !MapOutput(e.Source?.Function)));
        return string.Join("\n", printed.Select(e => preview ? RenderVerifiedKojoLine(e) : e.Text));
    }
}
