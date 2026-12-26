#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private IBackendSettingsBridge? _backend;
    private event Action<int>? SyncBackend;

    internal void BindBackend(IBackendSettingsBridge backend, Func<long> reclaimable, Func<bool> clearIdle)
    {
        _backend = backend;
        var groups = new Dictionary<(int Page, string Group), VBoxContainer>();
        foreach (var item in backend.Items)
        {
            var key = (item.Page, item.Group);
            if (!groups.TryGetValue(key, out var card))
            {
                var entries = backend.Items.Where(i => i.Page == item.Page && i.Group == item.Group).ToArray();
                groups[key] = card = BackendCard(item, entries);
            }
            string note = item.Timing switch
            {
                BackendTiming.Restart => "重启生效 · ",
                BackendTiming.Session => "本次有效 · ",
                BackendTiming.SaveBound => "局内只读 · ",
                BackendTiming.ReadOnly => "只读 · ",
                _ => "即时 · "
            } + item.Note;
            string id = "Backend" + item.Id;
            void Adjust(int step)
            {
                bool ok = backend.Change(item, step);
                RefreshBackend();
                if (item.Page == 0) ShowReading();
                _status.Text = !ok ? "设置未能保存" : item.Title + "  " + item.Value +
                    (item.Timing == BackendTiming.Restart ? " · 重启生效" : "");
            }
            if (item.IsSwitch)
            {
                var toggle = ActionButton(Field(card, item.Title, note), id, "", () => Adjust(1), toggle: true);
                toggle.AccessibilityName = item.Title;
                toggle.CustomMinimumSize = new(100, 36);
                SyncBackend += page =>
                {
                    if (item.Page != page) return;
                    toggle.Text = item.Value;
                    toggle.SetPressedNoSignal(item.Value == "已开启");
                    UiButtons.Availability(toggle, item.Editable, note, "当前未启用 · " + item.Note);
                };
            }
            else if (item.Write != null)
            {
                int start = _order.Count;
                var value = Selector(card, id, item.Title, note, Adjust);
                var buttons = _order.Skip(start).OfType<Button>().ToArray();
                SyncBackend += page =>
                {
                    if (item.Page != page) return;
                    value.Text = item.Value;
                    foreach (var button in buttons)
                        UiButtons.Availability(button, item.Editable, button.AccessibilityName, "当前未启用 · " + item.Note);
                };
            }
            else
            {
                var label = Badge(Field(card, item.Title, note), "", 150);
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                SyncBackend += page => { if (item.Page == page) label.Text = item.Value; };
            }
        }
        var remove = ActionButton(Field(Card(4, "内存维护"), "闲置背景缓存", "保留正在显示的画面，不删除本地文件"),
            "ClearIdleCache", "清理缓存", () => ConfirmRequested?.Invoke("清理闲置背景缓存？",
                "仅释放内存中的闲置图片与纹理。下次访问时将重新加载。", "清理缓存", () =>
                {
                    _status.Text = clearIdle() ? "已清理闲置背景" : "当前没有可清理的背景";
                    RefreshBackend();
                }));
        UiButtons.Style(remove, danger: true);
        SyncBackend += page =>
        {
            if (page == 4)
                UiButtons.Availability(remove, reclaimable() > 0, "释放闲置的背景图像与纹理", "没有闲置背景，或正在加载");
        };
        Fit?.Invoke(_compact == true);
    }

    private VBoxContainer BackendCard(BackendSetting first, BackendSetting[] entries)
    {
        var card = Card(first.Page, first.Group);
        SyncBackend += page =>
        {
            if (page == first.Page) card.GetParentControl().Visible = entries.Any(item => item.Available);
        };
        if (first.Page != 4 || entries.Length < 9) return card;
        bool expanded = false;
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
        SyncBackend?.Invoke(CurrentPage);
        _reset.Visible = CurrentPage < 3 || _backend?.Items.Any(i => i.Page == CurrentPage && i.Editable) == true;
    }
}
