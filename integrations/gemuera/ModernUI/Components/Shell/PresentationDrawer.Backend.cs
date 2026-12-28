#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private IBackendSettingsBridge? _backend;
    private readonly Action?[] _buildRows = new Action?[SettingsPages.Titles.Length];
    private event Action<int>? SyncBackend;

    internal void BindBackend(IBackendSettingsBridge backend, Func<long> reclaimable, Func<bool> clearIdle)
    {
        _backend = backend;
        _skinSetting = backend.Items.FirstOrDefault(item => item.Id == "ScrollTheme");
        // Read the real preferences at startup, but don't build device selectors
        // or subscribe their timers until their category is first opened.
        foreach (var page in backend.Items.Where(i => i.Id != "ScrollTheme").GroupBy(i => i.Page))
            _buildRows[page.Key] = () => BuildBackendRows(backend, page);
        _buildRows[4] += () => BuildCleanup(reclaimable, clearIdle);
    }

    private void BuildBackendRows(IBackendSettingsBridge backend, IEnumerable<BackendSetting> items)
    {
        foreach (var group in items.GroupBy(i => i.Group))
        {
            var entries = group.ToArray();
            var card = BackendCard(entries[0], entries);
            foreach (var item in entries) BuildRow(card, item);
        }

        void BuildRow(VBoxContainer card, BackendSetting item)
        {
            string note = item.Timing switch
            {
                BackendTiming.Restart => "重启生效 · ",
                BackendTiming.Session => "本次有效 · ",
                BackendTiming.SaveBound => "局内只读 · ",
                BackendTiming.ReadOnly => "只读 · ",
                _ => "即时 · "
            } + item.Note;
            string id = "Backend" + item.Id;
            string? Restriction(bool available)
            {
                if (item.LockedReason?.Invoke() is { } reason) return reason;
                if (available) return null;
                return item.Id switch
                {
                    "SceneMusic" => "当前没有可切换的场景配乐",
                    "Resolution" => "请切回横向窗口模式，并检查显示器可用空间",
                    "Mute" => "当前没有可调节的主声道",
                    "ScrollMute" or "TextRate" or "AutoPace" or "Intent" or "RightClick"
                        or "ScrollTheme" or "ScrollTypeface" or "ScrollStill" => "进入绘卷后可调整",
                    "Stagevoice" or "Stagemusic" or "Stageambience" or "Stageeffect" => "本次会话未挂载演出分轨",
                    _ => item.Note
                };
            }
            // Sample each capability only once per row. A device can disappear
            // between two enumerations even within a single Godot frame.
            (string Value, bool Editable, string Hint) ReadRow(Action<string?>? describe)
            {
                bool available = item.Available;
                string? restriction = Restriction(available);
                describe?.Invoke(restriction);
                return (available ? item.Read() : "未启用", available && item.SupportsChanges && restriction == null,
                    restriction ?? note);
            }
            void Adjust(int step)
            {
                if (!item.Editable)
                {
                    RefreshBackend();
                    Status(item.LockedReason?.Invoke() ?? "当前设置不可用");
                    return;
                }
                var review = backend.Review(item, step);
                if (item.Route != null && review?.Route == null) { RefreshBackend(); return; }
                if (review == null) { Apply(step); return; }
                // Godot toggles before Pressed. Restore the authoritative state
                // before opening the confirmation so Cancel needs no write.
                RefreshBackend();
                int request = _positionRequest;
                ConfirmRequested?.Invoke("更改「" + item.Title + "」？", review.Prompt, "确认更改", () =>
                {
                    if (!Visible || !_scrim.Visible || CurrentPage != item.Page || _directory.Visible) return;
                    if (request != _positionRequest || !item.Editable || item.Value != review.Display ||
                        item.Route?.Invoke(step) != review.Route || (review.Route?.Prompt ?? item.ConfirmChange?.Invoke()) != review.Prompt)
                    {
                        RefreshBackend();
                        Status("设置状态已变化，请重新确认");
                        return;
                    }
                    Apply(step, review);
                });
            }
            void Apply(int step, BackendReview? review = null)
            {
                string previous = item.Value;
                bool ok = backend.Change(item, step, review);
                RefreshBackend();
                if (item.Page == 0) ShowReading();
                Status(!ok && review?.Route != null ? "未完成切换 · " + item.Value + " · 请重新确认" :
                    !ok && item.Id == "SceneMusic" ? "无法读取所选配乐，已保留原曲。" :
                    !ok ? (previous != item.Value ? Unsaved : "设置未能保存") : item.Title + "  " + item.Value +
                    (item.Timing == BackendTiming.Restart ? " · 重启生效" : ""));
            }
            if (item.IsSwitch)
            {
                bool mute = item.Page == 1 && item.Id == "Mute";
                Action<string?>? describe = null;
                var row = mute ? _masterRow : Field(card, item.Title, note, out describe);
                var toggle = ActionButton(row, id, "", () => Adjust(1), toggle: true);
                toggle.AccessibilityName = item.Title;
                toggle.CustomMinimumSize = new(mute ? 76 : 100, 36);
                SyncBackend += page =>
                {
                    if (item.Page != page) return;
                    var (current, editable, reason) = ReadRow(describe);
                    toggle.Text = mute ? current switch { "已开启" => "已静音", "已关闭" => "静音", _ => current } : current;
                    toggle.SetPressedNoSignal(current == "已开启");
                    UiButtons.Availability(toggle, editable, note, reason);
                };
            }
            else if (item.Write != null || item.Route != null)
            {
                int start = _order.Count;
                var value = Selector(card, id, item.Title, note, Adjust, out var describe);
                var buttons = _order.Skip(start).OfType<Button>().ToArray();
                void SyncValue()
                {
                    var (current, editable, reason) = ReadRow(describe);
                    value.Text = current;
                    bool lostFocus = !editable && buttons.Any(button => button.HasFocus());
                    foreach (var button in buttons)
                        UiButtons.Availability(button, editable, button.AccessibilityName + " · " + current, reason);
                    if (lostFocus) FocusCurrentTab();
                }
                SyncBackend += page => { if (item.Page == page) SyncValue(); };
                if (item.Route != null)
                {
                    // Device hotplug has no Godot signal. Poll only the visible selector.
                    var poll = new Godot.Timer { WaitTime = 2 };
                    value.AddChild(poll);
                    poll.Timeout += SyncValue;
                    value.VisibilityChanged += () =>
                    {
                        if (value.IsVisibleInTree()) poll.Start();
                        else poll.Stop();
                    };
                }
            }
            else
            {
                var label = Badge(Field(card, item.Title, note), "", 150);
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                SyncBackend += page => { if (item.Page == page) label.Text = item.Value; };
            }
        }
    }

    private void BuildCleanup(Func<long> reclaimable, Func<bool> clearIdle)
    {
        void ConfirmCleanup()
        {
            int request = _positionRequest;
            ConfirmRequested?.Invoke("清理闲置背景缓存？",
                "仅释放内存中的闲置图片与纹理。下次访问时将重新加载。", "清理缓存", () =>
                {
                    if (!Visible || !_scrim.Visible || CurrentPage != 4 || _directory.Visible ||
                        request != _positionRequest) return;
                    Status(reclaimable() > 0 && clearIdle() ? "已清理闲置背景" : "当前没有可清理的背景");
                    RefreshBackend();
                });
        }
        var remove = ActionButton(Field(Card(4, "内存维护"), "闲置背景缓存", "保留正在显示的画面，不删除本地文件"),
            "ClearIdleCache", "清理缓存", ConfirmCleanup);
        remove.ThemeTypeVariation = "FolioDanger";
        SyncBackend += page =>
        {
            if (page == 4)
                UiButtons.Availability(remove, reclaimable() > 0, "释放闲置的背景图像与纹理", "没有闲置背景，或正在加载");
        };
    }

    private VBoxContainer BackendCard(BackendSetting first, BackendSetting[] entries)
    {
        var card = Card(first.Page, first.Group, first.Id);
        // Keep unavailable groups in the directory. Their rows explain the missing capability.
        if (first.Page != 4 || entries.Length < 9) return card;
        bool expanded = false;
        _expand[card.GetParentControl()] = () => expanded = true;
        var button = ActionButton(card.GetChild<Container>(0), "SettingsGroup" + first.Id, "", () =>
        {
            expanded = !expanded;
            RefreshBackend();
        }, toggle: true);
        SyncBackend += page =>
        {
            if (page != first.Page) return;
            button.Text = expanded ? "收起" : $"展开 {entries.Length} 项";
            button.AccessibilityName = first.Group + " · " + button.Text;
            button.SetPressedNoSignal(expanded);
            for (int i = 1; i < card.GetChildCount(); ++i) card.GetChild<Control>(i).Visible = expanded;
        };
        return card;
    }

    private void RefreshBackend()
    {
        UpdateSkin();
        SyncBackend?.Invoke(CurrentPage);
        RefreshInspector();
        _reset.Visible = !_directory.Visible && (CurrentPage < 3 ||
            _backend?.Items.Any(i => i.Page == CurrentPage && i.Editable) == true);
    }
}
