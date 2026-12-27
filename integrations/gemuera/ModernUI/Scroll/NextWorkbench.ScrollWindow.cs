#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        internal Panel WindowPanel => _windowPanel;
        private Panel _windowPanel=null!;
        private Control _trim=null!, _titleBar=null!, _handle=null!;
        private ScrollContainer _port=null!;
        private Control _cards=null!;
        internal Button[] MiniKeys => _items.ToArray();
        private Label _caption=null!, _sourceLabel=null!, _zoomText=null!;
        private Button _smaller=null!, _larger=null!, _dismiss=null!;
        private int _zoom=100;
        private Control? _drag;
        private Vector2 _origin, _initial;

        private Control _common = null!, _directoryView = null!, _directoryCards = null!;
        private ScrollContainer _directoryPort = null!;
        private Label _directoryTitle = null!;
        private Button _seeAll = null!;
        private readonly List<Button> _directoryItems = [], _links = [];
        private int _lastCommon = -1, _actorOffset, _selfOffset;

        private Control CardHost(Option option) => PaperMenu && option.Group is not ("工具" or "切换对象")
            ? _directoryCards : _cards;

        private void BuildDirectory()
        {
            _directoryView = At(_paperActions, new Control { Visible = false }, 16, 0, 473, 170);
            _directoryTitle = AddLabel(_directoryView, "", 0, 0, 342, 32, 18, _accentLabels);
            _directoryTitle.FocusMode = FocusModeEnum.All;
            _directoryPort = At(_directoryView, new ScrollContainer { FollowFocus = true,
                MouseForcePassScrollEvents = false, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled },
                0, 36, 473, 134);
            _directoryCards = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _directoryPort.AddChild(_directoryCards);
            _directoryPort.GetVScrollBar().ValueChanged += _ => _actionPress = null;
            _seeAll = KeyButton(_directoryView, "查看全部", 356, 0, 112, 32, () => OpenList(false));
        }

        private void SelectTabStop(Button tab)
        {
            foreach (var key in _categories)
                key.FocusMode = key == tab ? FocusModeEnum.All : FocusModeEnum.Click;
        }

        private void SyncDirectoryKeys()
        {
            _changeTarget.Visible = !_directoryView.Visible && (!_shop || !_changeTarget.Disabled);
            _directory.Text = _directory.AccessibilityName = _directoryView.Visible ? "返回常用" : "其他指令";
            if (!_directoryView.Visible) _group = "行动";
            SelectTabStop(_categories.FirstOrDefault(tab => tab.Text == _group) ?? _categories[0]);
        }

        private void ClearDirectory()
        {
            foreach (var key in _directoryItems) key.Hide();
            _directoryItems.Clear();
            ClearButtons(_links);
        }

        private void ShowDirectory(string category, IEnumerable<Option> options, bool locate)
        {
            if (_veil.Visible) CloseOverlay();
            if (_intent.Visible) ToggleIntent(false);
            FoldActions(false);
            var actors = _actorActions.GetParent<ScrollContainer>();
            var self = _selfActions.GetParent<ScrollContainer>();
            if (!_directoryView.Visible)
            {
                _actorOffset = actors.ScrollVertical;
                _selfOffset = self.ScrollVertical;
            }
            bool same = _directoryView.Visible && _group == category;
            int offset = same ? _directoryPort.ScrollVertical : 0;
            ClearDirectory();
            _group = category;
            _common.Visible = category == "行动";
            _directoryView.Visible = !_common.Visible;
            SyncDirectoryKeys();
            if (_common.Visible)
            {
                Refresh();
                var key = _rows.FirstOrDefault(row => row.IsVisibleInTree() && !row.Disabled &&
                    row.HasMeta("native_index") && row.GetMeta("native_index").AsInt32() == _lastCommon);
                actors.ScrollVertical = _actorOffset;
                self.ScrollVertical = _selfOffset;
                // Wheel scrolling can leave the last keyboard action clipped.
                // Keep the player's position without arming an invisible action.
                if (key != null && key.GetParent() is GridContainer grid &&
                    grid.GetParent() is ScrollContainer port &&
                    (key.Position.Y < port.ScrollVertical ||
                     key.Position.Y + key.Size.Y > port.ScrollVertical + port.Size.Y))
                    key = null;
                (key ?? _directory).GrabFocus();
                return;
            }

            var frame = _frame;
            foreach (var option in options)
            {
                var card = _catalogue[option.Index];
                if (locate || card.GetParent() != _directoryCards)
                {
                    string title = locate ? "定位 · " + option.Title : "前往" + option.Group + " · " + option.Title;
                    card = KeyButton(_directoryCards, title, 0, 0, 0, 0, () => LocateAction(frame, option), 17, _links);
                    card.ClipText = false;
                    card.TooltipText = option.Title;
                    card.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    card.MouseForcePassScrollEvents = true;
                    card.Disabled = !ScrollOptionAllowed(frame, option.Choice);
                }
                // Keep keyboard traversal in native order even when a row is a local link.
                _directoryCards.MoveChild(card, _directoryItems.Count);
                card.Show();
                _directoryItems.Add(card);
            }
            _directoryTitle.Text = category == "离线检索" ? _searchNote :
                _directoryItems.Count == 0 ? "当前没有这类行动" : category;
            _seeAll.Visible = category != "全部";
            Refresh();
            ArrangeKeys(_directoryPort, _directoryCards, _directoryItems);
            _directoryPort.ScrollVertical = offset;
            if (IsVisibleInTree()) _directoryTitle.GrabFocus();
        }

        private void BuildWindow()
        {
            _windowPanel=CreateChrome(_veil,432,145,590,500,out _trim);
            _titleBar=At(_windowPanel,new Control { MouseDefaultCursorShape=CursorShape.Move },12,8,320,59);
            _caption=AddLabel(_titleBar,"",12,3,286,45,24,_accentLabels);
            _sourceLabel=AddLabel(_windowPanel,"",25,68,540,40,17,_mutedLabels);
            _smaller=KeyButton(_windowPanel,"－",0,15,42,40,()=>Zoom(-10));
            _zoomText=AddLabel(_windowPanel,"",0,15,84,40,18,_inkLabels,align:HorizontalAlignment.Center);
            _larger=KeyButton(_windowPanel,"＋",0,15,42,40,()=>Zoom(10));
            _dismiss=KeyButton(_windowPanel,"关闭",0,15,76,40,CloseOverlay,18);
            _port=At(_windowPanel,new ScrollContainer { FollowFocus=true, MouseForcePassScrollEvents=false,
                HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled },24,118,540,336);
            _cards=new Control { SizeFlagsHorizontal=SizeFlags.ExpandFill };
            _port.AddChild(_cards);
            _port.GetVScrollBar().ValueChanged += _ => _actionPress = null;
            _handle=At(_windowPanel,new Control { MouseDefaultCursorShape=CursorShape.Fdiagsize, TooltipText="拖动调整大小" },0,0,40,40);
            AddLabel(_handle,"◢",0,0,32,32,22,_accentLabels,align:HorizontalAlignment.Center);
            BindFloating(_windowPanel,_titleBar,_handle,new Vector2(504,308),LayoutWindow);
            LayoutWindow();
        }

        private void BindFloating(Panel panel, Control title, Control handle, Vector2 minimum, Action layout)
        {
            title.GuiInput += e=>DragWindow(panel,title,false,minimum,layout,e);
            handle.GuiInput += e=>DragWindow(panel,handle,true,minimum,layout,e);
        }

        private void DragWindow(Panel panel, Control grip, bool resize, Vector2 minimum, Action layout, InputEvent e)
        {
            if (e is InputEventMouseButton {ButtonIndex:MouseButton.Left} click)
            {
                _drag=click.Pressed?grip:null;
                _origin=click.GlobalPosition;
                _initial=resize?panel.Size:panel.Position;
            }
            if (_drag!=grip || e is not InputEventMouseMotion m || (m.ButtonMask & MouseButtonMask.Left)==0) return;
            var target=_initial+m.GlobalPosition-_origin;
            var bounds=Size;
            if (resize) panel.Size=target.Clamp(minimum,bounds-panel.Position);
            else panel.Position=target.Clamp(Vector2.Zero,bounds-panel.Size);
            layout();
        }

        private void LayoutWindow()
        {
            var size=_windowPanel.Size;
            _trim.Size=size; _trim.QueueRedraw();
            _titleBar.Size=new Vector2(size.X-288,56);
            _caption.Size=new Vector2(_titleBar.Size.X-18,44);
            _sourceLabel.Size=new Vector2(size.X-48,40);
            _smaller.Position=new Vector2(size.X-268,15);
            _zoomText.Position=new Vector2(size.X-226,15);
            _larger.Position=new Vector2(size.X-142,15);
            _dismiss.Position=new Vector2(size.X-92,15);
            _handle.Position=size-new Vector2(40,40);
            _port.Size=size-new Vector2(48,162);
            ArrangeKeys(_port, _cards, _items);
        }

        private void Zoom(int delta)
        {
            _zoom=Math.Clamp(_zoom+delta,80,160); _zoomText.Text=$"{_zoom}%";
            _smaller.Disabled=_zoom==80; _larger.Disabled=_zoom==160;
            ArrangeKeys(_port, _cards, _items);
        }

        private void ArrangeKeys(ScrollContainer port, Control cards, List<Button> items)
        {
            const int gap=5;
            int font=Math.Max(15,17*_zoom/100);
            int width=(int)port.Size.X-20; // reserve the scrollbar before measuring wrapped labels
            int cols=Math.Max(2,(width+gap)/(6*font+24));
            int cell=(width+gap)/cols-gap, y=0;
            for(int start=0; start<items.Count; start+=cols)
            {
                int count=Math.Min(cols,items.Count-start);
                int height=font+17;
                for(int col=0; col<count; col++)
                {
                    var key=items[start+col];
                    key.AddThemeFontSizeOverride("font_size",font);
                    float measured=key.HasMeta("cleaning_card") ? 3 * _sans.GetHeight(font) :
                        _sans.GetMultilineStringSize(key.Text,HorizontalAlignment.Center,cell-22,font,-1,
                        TextServer.LineBreakFlag.WordBound|TextServer.LineBreakFlag.Adaptive).Y;
                    height=Math.Max(height,Mathf.CeilToInt(measured)+10);
                }
                for(int col=0; col<count; col++)
                {
                    var key=items[start+col];
                    key.Position=new Vector2(col*(cell+gap),y);
                    key.Size=new Vector2(cell,height);
                }
                y+=height+gap;
            }
            cards.CustomMinimumSize=new Vector2(0,Math.Max(0,y-gap));
        }

        // Main-thread handoff: providers can rank displayed choices, never submit arbitrary text.
        internal bool UpdateSuggestions(NativeFrame observed, params int[] indices)
        {
            // The journal deserializes the presented frame; identity is not object identity.
            if (!Menu || IsNativeConfirmation(_frame) || AtlasMenu(_frame) || !_owner.ScrollReady() ||
                observed.SessionId != _frame.SessionId ||
                observed.RequestId != _frame.RequestId || observed.Revision != _frame.Revision ||
                observed.ContentEpoch != _frame.ContentEpoch || observed.LoadEpoch != _frame.LoadEpoch ||
                observed.DecisionId != _frame.DecisionId || observed.Choices.Length != _frame.Choices.Length ||
                indices.Length > _options.Count || indices.Distinct().Count() != indices.Length) return false;
            var fresh = new Option[indices.Length];
            for (int i=0; i<indices.Length; ++i)
            {
                if ((uint)indices[i] >= (uint)observed.Choices.Length) return false;
                var source = _frame.Choices[indices[i]];
                if (source != observed.Choices[indices[i]]) return false;
                if (indices[i] >= _options.Count || !ReferenceEquals(_options[indices[i]].Choice, source)) return false;
                fresh[i] = _options[indices[i]];
            }
            _suggestions = fresh;
            FillSides(); Refresh();
            if (_showingAdvice && _windowPanel.IsVisibleInTree()) OpenList(true);
            return true;
        }
        private Option[]? _suggestions;
        private bool _showingAdvice;

        private string _searchNote="";
        private readonly List<Button> _searchKeys = [];

        private void SearchActions(string query)
        {
            if (!_owner.ScrollReady() || OutsideDialog || ScrollModal ||
                IsNativeConfirmation(_frame)) return;
            bool byNumber=long.TryParse(query,out _);
            var indices=Enumerable.Range(0,_options.Count).Where(i=>query.Length>0 &&
                (byNumber ? _options[i].Choice.Value==query :
                    _options[i].Title.Contains(query,StringComparison.OrdinalIgnoreCase) ||
                    _options[i].Choice.Label.Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();
            _searchNote=_options.Count==0 ? "当前没有可用行动。" : query.Length==0 ? "请输入编号或名称。" :
                indices.Length==0 ? "没有匹配，请换个关键词。" : $"匹配 {indices.Length} 项，点选定位。";
            ToggleIntent(false);
            ShowOptions("离线检索", _searchNote, indices.Select(i => _options[i]), locate: true);
            // A submitted slash command is no longer a speech draft. In particular
            // it must not keep TurnPage blocked after closing a no-actions WAIT.
            if ((_directoryView.IsVisibleInTree() || _windowPanel.IsVisibleInTree()) && DialogueInput.Text.TrimStart().StartsWith('/'))
                DialogueInput.Clear();
        }

        private void OpenGroup(string name)
        {
            var group = _options.Where(item => item.Group == name).ToArray();
            ShowOptions(name, group.Length == 0 ? "当前没有可用选项。" : $"当前选项 · {group.Length}", group, popup: true);
        }

        private bool InCategory(Option option, string category) => category switch
        {
            "交流" => option.Interaction || _partner is not null && ReferenceEquals(option.Choice, _mindEntry),
            "日常" => option.Group == "日常" || IsTimeEntry(option.Choice),
            "休憩" => option.Group == "休憩",
            _ => false
        };

        private bool _timedCatalogue;

        private void OpenList(bool suggest, string category = "全部")
        {
            if (BrowsingItems && !suggest)
            {
                SelectInventoryTab(_inventoryCaller == "SHOW_USERCOM" ? "行动" : "返回");
                return;
            }
            IEnumerable<Option> options = suggest ? _suggestions ?? [] : _options;
            if (_training && !suggest && category is not ("全部" or "行动"))
                options = options.Where(o => InCategory(o, category));
            var rows = options.ToArray();
            ShowOptions(suggest ? "行动建议" : PaperMenu ? category : "请选择",
                $"当前选项 · {rows.Length}", rows, locate: suggest, catalogue: !suggest);
            _showingAdvice = suggest;
        }

        private void LocateAction(NativeFrame frame, Option option)
        {
            if (!ReferenceEquals(frame, _frame) || !_owner.ScrollReady() || IsNativeConfirmation(frame) ||
                (uint)option.Index >= (uint)frame.Choices.Length ||
                !ReferenceEquals(frame.Choices[option.Index], option.Choice) ||
                !ScrollOptionAllowed(frame, option.Choice)) return;
            CloseOverlay();
            if (PaperMenu)
            {
                FoldActions(false);
                // Prefer the actual native card in the current category. Links
                // still resolve to their destination instead of focusing themselves.
                if (_directoryView.Visible && (uint)option.Index < (uint)_catalogue.Count &&
                    _catalogue[option.Index] is { Disabled: false } current && _directoryItems.Contains(current) &&
                    current.IsVisibleInTree() && current.HasMeta("native_index") &&
                    current.GetMeta("native_index").AsInt32() == option.Index)
                {
                    current.GrabFocus();
                    _directoryPort.EnsureControlVisible(current);
                    return;
                }
                if (_directoryView.Visible && (OnActionPanel(option) || option.Group == "切换对象"))
                    OpenList(false, "行动");
            }
            if (ReferenceEquals(option.Choice, _inventoryEdge))
            {
                (BrowsingItems ? _nav.Visible ? _categories[0] : _allActions : _itemLookup).GrabFocus();
                return;
            }
            if (ReferenceEquals(option.Choice, _moveEntry))
            {
                if (_moveTab.IsVisibleInTree() && !_moveTab.Disabled) _moveTab.GrabFocus();
                return;
            }
            if (PaperMenu && !OnActionPanel(option))
            {
                if (option.Group is "工具" or "切换对象")
                {
                    var origin = option.Group == "工具" ? _toolsKey : _changeTarget;
                    if (!origin.IsVisibleInTree() || origin.Disabled) return;
                    origin.GrabFocus();
                    LocateGroupCard(frame, option);
                    return;
                }
                OpenList(false);
                if ((uint)option.Index < (uint)_catalogue.Count &&
                    _catalogue[option.Index] is { Disabled: false } card && card.IsVisibleInTree())
                    card.GrabFocus();
                return;
            }
            if (!PaperMenu)
            {
                FillSides();
                Refresh();
            }
            int panelIndex = PanelIndex(option);
            var key = _rows.FirstOrDefault(row => row.IsVisibleInTree() && !row.Disabled &&
                row.HasMeta("native_index") && row.GetMeta("native_index").AsInt32() == panelIndex);
            if (key is not null) key.GrabFocus();
            else if (PaperMenu) _directory.GrabFocus();
            else LocateGroupCard(frame, option);
        }

        private void LocateGroupCard(NativeFrame frame, Option option)
        {
            OpenGroup(option.Group);
            if (!ReferenceEquals(_frame, frame) || !_windowPanel.IsVisibleInTree() ||
                (uint)option.Index >= (uint)_catalogue.Count) return;
            var item = _catalogue[option.Index];
            if (item.Disabled || !item.IsVisibleInTree() || !_items.Contains(item) ||
                !item.HasMeta("native_index") || item.GetMeta("native_index").AsInt32() != option.Index) return;
            item.GrabFocus();
            _port.EnsureControlVisible(item);
        }

        private void ShowOptions(string caption, string note, IEnumerable<Option> options, bool locate = false,
            bool popup = false, bool catalogue = false)
        {
            if (!_owner.ScrollReady() || IsNativeConfirmation(_frame)) return;
            if (AtlasMenu(_frame)) { OpenAtlas(); return; }
            _showingAdvice = false;
            if (PaperMenu && !popup) { ShowDirectory(caption, options, locate); return; }
            if (!locate) EnsureCatalogue(_frame);
            ShowLayer(_windowPanel);
            if (PaperMenu && caption is "工具" or "物品检索")
                _windowPanel.Position = new Vector2(Math.Max(0, 1904 - _windowPanel.Size.X),
                    Math.Min(124, 1080 - _windowPanel.Size.Y));

            _caption.Text = caption;
            _caption.FocusMode = FocusModeEnum.None;
            _sourceLabel.Text = note;
            foreach (var old in _items) old.Hide();
            _items.Clear();
            ClearButtons(_searchKeys);
            var frame = _frame;
            foreach (var option in options)
            {
                if (locate)
                {
                    var link = KeyButton(_cards, "定位 · " + option.Title, 0, 0, 0, 0,
                        () => LocateAction(frame, option), 17, _searchKeys);
                    link.TooltipText = option.Title;
                    link.Disabled = !ScrollOptionAllowed(frame, option.Choice);
                    _items.Add(link);
                    continue;
                }
                var card = _catalogue[option.Index];
                card.Show();
                _items.Add(card);
            }
            // The first opening of a timed list needs the same card styling
            // as a redisplay, without repainting the entire surrounding HUD.
            _timedCatalogue = catalogue && !PaperMenu && !AtlasMenu(frame) &&
                frame is { FunctionName: "COM400", TimeoutMs: > 0 } && _windowPanel.IsVisibleInTree() &&
                _items.Count > 0 && _items.Count == _options.Count;
            if (!_timedCatalogue || !RefreshTimedWorldRows()) Refresh();
            Zoom(0);
            _port.ScrollVertical = 0;
            if (PaperMenu && caption == "工具")
            {
                _caption.FocusMode = FocusModeEnum.All;
                _caption.FocusNext = _items.FirstOrDefault(key => !key.Disabled)?.GetPath() ?? _dismiss.GetPath();
                _caption.GrabFocus();
            }
            else _dismiss.GrabFocus();
        }
    }
}
