#nullable enable
using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    // This exception is exclusively for the authored map, never the reading/advance path.
    private static NativeChoice? UniqueTravelChoice(NativeFrame frame,string function,string title)
    {
        var matches=frame.Choices.Where(c=>c.Source?.Function==function && c.Label==title).Take(2).ToArray();
        return matches is [var hit] && frame.Choices.Count(c=>c.Value==hit.Value)==1 ? hit : null;
    }

    private static bool HomeMenu(NativeFrame f) =>
        f is { InputType: "IntValue", DecisionId: not null, FunctionName: "SET_MAINHOME" or "引っ越し初期位置設定" };

    // The old chart also emits clickable digits. They are neither region selectors
    // nor proof that a room can be occupied. Use only the authored menu actions.
    private static bool HomeChoice(NativeFrame f, NativeChoice choice) =>
        choice.Source is { } source && source.Function == f.FunctionName && source.File == f.SourceFile &&
        !string.IsNullOrWhiteSpace(choice.Label) &&
        (f.FunctionName == "SET_MAINHOME"
            ? choice.Value is "1997" or "1999" || choice.Value.Length == 4 &&
                choice.Value.All(char.IsAsciiDigit) && int.TryParse(choice.Value, out int area) && area is >= 2000 and <= 2010
            // The residence function prints eligible hosts itself. A bracketed
            // room in the label is not the input value or a proven map binding.
            : f.FunctionName == "引っ越し初期位置設定" && choice.Value.Length > 0 && choice.Value.All(char.IsAsciiDigit));

    // The illustrated atlas only owns the waits it can project. An author's
    // route menu and mid-journey choices remain usable after closing the map.
    private static bool AtlasMenu(NativeFrame f) => HomeMenu(f) ||
        f.InputType is "IntValue" or "StrValue" && (f.FunctionName is "COM604" or "OTHERREGIONS" ||
            f.FunctionName is "COM400" or "SKIP_MOVE" && f.Region?.ProfileId == "n01-tw-a-4910");

    private bool TravelReady(NativeFrame f)
    {
        if (Exploring || ReadingHistory || EditingPalette || _closing || _transitioning ||
            _presentationFailure!=null || !ReferenceEquals(_shown,f) ||
            _submittedRevision==f.Revision || !NextBridge.Matches(f.SessionId,f.RequestId,f.Revision) ||
            f is not { Ended:false, Error:null, DecisionId:{ Length: > 0 }, InputType:"IntValue" or "StrValue" }) return false;
        // A script can offer named rows without publishing local coordinates.
        // Their identity comes solely from this wait, never a label or cached route.
        if (IsTravelPicker(f) && f.Choices.Any(c => TravelRow(f, c) != null || PlainTravelTool(f, c))) return true;
        if (f.Region is not { Status:"observed", Current:{Area:not null, Room:not null} } region) return false;
        if (f.FunctionName=="SKIP_MOVE") return region.ProfileId=="n01-tw-a-4910" && region.Movement is { Progress:"in-progress", Destination:not null } &&
            f.Choices.Length==2 && f.Choices.All(c=>UniqueTravelChoice(f,"SKIP_MOVE",c.Label)!=null);
        // Only LOCAL map markers become RegionCandidate exits. The native text
        // navigator, outing and region menus also have real, non-tile choices.
        return (f.FunctionName is "COM400" or "COM604" or "OTHERREGIONS") &&
            f.Choices.Any(c=>c.Source?.Function==f.FunctionName || MapOutput(c.Source?.Function));
    }

    // A plain PRINTBUTTON is a script command, never evidence of a place.
    // Keep malformed numbered rows and graphical controls outside this path.
    private static bool PlainTravelTool(NativeFrame frame, NativeChoice choice)
    {
        if (frame.FunctionName is not ("OTHERREGIONS" or "COM604") || frame.InputType != "IntValue" ||
            !(frame.TrialScrollInput || frame.ScrollTargets) ||
            frame.ButtonSurface != null || frame.Primitive != null ||
            choice.Source is not { Line: > 0, File.Length: > 0 } source ||
            source.Function != frame.FunctionName || source.File != frame.SourceFile ||
            !long.TryParse(choice.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value) ||
            value.ToString(CultureInfo.InvariantCulture) != choice.Value) return false;
        string label = choice.Label.Trim();
        return SafeTravelLabel(label) && label.Any(char.IsLetter) && label.IndexOfAny(['[', ']']) < 0 &&
            frame.Choices.Count(c => c.Label.Trim() == label) == 1 &&
            frame.DecisionId is { } id && NativeDecision.Allows(frame, id, choice.Value) &&
            ScrollOptionAllowed(frame, choice);
    }

    private static string? TravelRow(NativeFrame frame, NativeChoice choice)
    {
        if (choice.Source is not { } source || source.Function!=frame.FunctionName ||
            source.File!=frame.SourceFile || string.IsNullOrEmpty(source.File)) return null;
        string label=choice.Label.Trim();
        if (!SafeTravelLabel(label)) return null;
        bool local=frame.FunctionName=="COM400" && frame.InputType=="StrValue";
        if (local && choice.Value=="C" && label=="[C] - 移動先表示切替") return "切换目的地显示";
        if (choice.Value.Length==0 || !choice.Value.All(char.IsAsciiDigit)) return null;
        if (label=="返回") return label;
        // v17's centre and right buttons can share an input. Never deduplicate them.
        if (local && (label is "＜]" or "[＞" or "地圖切換"))
            return label=="＜]" ? "上一页" : label=="[＞" ? "下一页" : label;
        // Native labels are [n] - name, [n]name, or name[n] in the text navigator.
        // The label is presentation only; never use its number as input.
        int start=label.IndexOf('['), end=label.IndexOf(']');
        if (start<0 || end<=start+1 || label[(start+1)..end].Trim()!=choice.Value ||
            label.LastIndexOf('[')!=start || label.LastIndexOf(']')!=end) return null;
        string name=start==0 ? label[(end+1)..].Trim().TrimStart('-').Trim() :
            end==label.Length-1 && frame.FunctionName=="COM400" && frame.InputType=="IntValue" ? label[..start].Trim() : "";
        return name.Length==0 ? null : name;
    }

    // COM400 can print the same destination as a map number and a named shortcut.
    // Only the already validated map cell can own the click, never the shortcut.
    private static bool IsMapShortcut(NativeFrame frame, NativeChoice marker, RegionTile tile)
    {
        if (frame.FunctionName != "COM400" || !MapOutput(marker.Source?.Function) ||
            frame.Choices.Where(c => c.Value == marker.Value && !ReferenceEquals(c, marker)).Take(2).ToArray()
                is not [{ Source.Function: "COM400" } row]) return false;
        var label = row.Label.Trim();
        int end = label.IndexOf(']');
        if (end <= 1 || label[0] != '[' || label[1..end].Trim() != tile.Value || tile.Name is null) return false;
        string suffix = label[(end + 1)..].Trim();
        // The name column may be padded; only compare its text after checking
        // the live input, printed number and exact COM400 source.
        return suffix == "- " + tile.Name.Trim() ||
            frame.Region?.ProfileId == "n01-tw-a-4910" && tile.Source.Function == "GETMAP" &&
            marker.Source is { Function: "DRAW_MAP" or "DRAW_COLOREDMAP" } source &&
            source.File != tile.Source.File && row.Source?.File == frame.SourceFile &&
            suffix.StartsWith('-') && suffix[1..].Trim() == tile.Name.Trim();
    }

    // The capture filters non-null MAP_CAN_MOVE actors to the player. Both
    // the map button and COM400's full-number row lead to this same gate.
    private static bool RoomDenied(NativeRegionFrame region, RegionTile tile) =>
        region.Gates.Any(g => g.Kind == "MAP_CAN_MOVE" && g.Source.Function == g.Kind &&
            g.Actor is not null && g.Result == 0 &&
            g.Area == tile.Area && g.From == region.Current?.Room && g.To == tile.Room &&
            g.Source.Revision == tile.Source.Revision);

    private static bool TravelAllowed(NativeFrame f, NativeChoice choice, RegionTile? tile = null) =>
        ScrollOptionAllowed(f, choice) || tile is not null && f.DecisionId is { } id &&
        NativeDecision.Allows(f, id, choice.Value) && IsMapShortcut(f, choice, tile);

    private bool ConfirmTravelCommand(NativeFrame frame, NativeChoice selected, Action accept)
    {
        if (ProjectCommand(frame, selected) is not { Dangerous: true } risk) return false;
        ConfirmUi(risk.Caption + "？", "确认后执行该操作。", risk.Caption, accept);
        return true;
    }

    private void SendTravel(NativeFrame frame, NativeChoice selected, RegionTile? tile = null, bool confirmed = false)
    {
        if (!ReferenceEquals(_boundScroll, frame) || !ScrollReady() || !(HomeMenu(frame) || TravelReady(frame)) ||
            !frame.Choices.Any(c => ReferenceEquals(c, selected)) || !TravelAllowed(frame, selected, tile))
        {
            if (_submittedRevision != frame.Revision)
                _scroll?.ShowBetaMessage("当前无法确认该选项，请按绘卷重新选择。");
            return;
        }
        if (!confirmed && ConfirmTravelCommand(frame, selected, () => SendTravel(frame, selected, tile, true))) return;
        _scroll!.SubmitChoice(frame, selected.Value, tile);
    }

    private sealed partial class ScrollView
    {
        private long? _atlasPaintRevision;

        // Sample the VM paint cadence from the existing frame pump. Never
        // rebuild the map here: focus, scroll and held gestures belong to it.
        private void PaintAtlas()
        {
            if (!_atlas.IsVisibleInTree() || NextBridge.RefreshRevision(_frame) is not long next ||
                _atlasPaintRevision == next) return;
            _atlasPaintRevision = next;
            _chart.QueueRedraw();
            _atlasPaper.QueueRedraw();
        }

        private Panel _atlas=null!;
        private Control _atlasRim=null!, _atlasTitle=null!, _atlasGrip=null!, _chart=null!;
        private Label _atlasNote=null!, _atlasHeadline=null!;
        private readonly List<Button> _mapKeys=[];
        private Button? _atlasPress;
        private readonly List<(Button Button, Vector2 Cell)> _pins=[];
        private Button? _returnKey, _areaConfirm, _atlasDismiss;
        private ScrollContainer _travelList=null!;
        private VBoxContainer _travelRows=null!;
        private string? _listDecision;
        private NativeChoice? _homeFocus;
        private Button _atlasArtChoice = null!;
        private TextureRect _atlasPaper = null!;
        private ImageTexture? _atlasOriginal, _atlasAlternate;
        private string _atlasOriginalName = "";
        private long? _atlasArea, _atlasArtId;
        private int _atlasArtMode=1;
        internal Panel AtlasPanel=>_atlas;
        internal Button[] MapKeys=>_mapKeys.ToArray();

        private Button _tripKey=null!;

        private IEnumerable<Option> TripCommands() => _options.Where(o=>
            o.Choice.Source?.Function=="SHOW_USERCOM" && (o.Choice.Value is "405" or "464" or "604") &&
            _frame.DecisionId is { } id && NativeDecision.Allows(_frame,id,o.Choice.Value) && SafeTravelLabel(o.Choice.Label.Trim()) &&
            ReferenceEquals(UniqueTravelChoice(_frame,"SHOW_USERCOM",o.Choice.Label),o.Choice) &&
            ScrollOptionAllowed(_frame,o.Choice));

        private void BuildAtlas(string? folder)
        {
            // Outing, special transit and walking are separate training commands,
            // not destinations in COM400. Use the existing live command drawer.
            _tripKey=KeyButton(_locPanel,"出行",0,0,76,42,()=>{
                if (_tripKey.IsVisibleInTree()) ShowOptions("出行","仅显示当前可选的出行指令。",TripCommands());
            });
            _tripKey.Hide();
            _buttons.Remove(_tripKey);
            _atlas=CreateChrome(_veil,428,126,1064,724,out _atlasRim);
            _atlas.Hide(); _atlas.MouseForcePassScrollEvents=false;
            _atlasTitle=At(_atlas,new Control {MouseDefaultCursorShape=CursorShape.Move},14,8,850,55);
            _atlasHeadline=AddLabel(_atlasTitle,"",12,1,416,52,25,_accentLabels);
            _atlasNote=AddLabel(_atlas,"",28,65,960,34,18,_inkLabels);
            _chart=At(_atlas,new Control { ClipContents=true, MouseForcePassScrollEvents=false },20,108,1024,572);
            // Local artwork is visual only. Positions and exits always come from the live region.
            string? path=folder is null ? null : Path.Combine(folder,"scroll","gensokyo_map.png");
            if (folder is not null && !File.Exists(path)) path=Path.Combine(folder,"scroll","river-scroll.png");
            if (path is not null && MediaLocalPath(path) && File.Exists(path))
            {
                using var image=Image.LoadFromFile(path);
                if (image is { } && !image.IsEmpty())
                {
                    _atlasOriginal=ImageTexture.CreateFromImage(image);
                    _atlasOriginalName=Path.GetFileName(path);
                }
            }
            _atlasPaper=new TextureRect { Name="AtlasIllustratedPaper",Texture=_atlasOriginal,
                MouseFilter=MouseFilterEnum.Ignore, ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode=TextureRect.StretchModeEnum.KeepAspectCovered };
            _atlasPaper.SetMeta("map_source", _atlasOriginalName);
            _chart.AddChild(_atlasPaper); _atlasPaper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _atlas.VisibilityChanged += () => _atlasPaintRevision = null;
            _atlasArtChoice=AddButton(_atlas,"插画：原样",0,14,120,42,()=>{
                if (!_atlas.IsVisibleInTree() || !_owner.ScrollReady()) return;
                _atlasArtMode=_atlasArtId switch { null => 1, 99 => 0, _ => 2 };
                if (_atlasArtMode==1 && _atlasArea is not (>=0 and <=10)) _atlasArtMode=2;
                UpdateAtlasArt(_atlasArea);
            },16);
            _atlasArtChoice.Name="AtlasArtChoice";
            _atlasArtChoice.Visible=File.Exists(AtlasArtPath(99));
            var rim=new Panel { MouseFilter=MouseFilterEnum.Ignore };
            rim.AddThemeStyleboxOverride("panel",Box(Colors.Transparent,new Color("#be9b66"),2));
            _chart.AddChild(rim); rim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _travelList=At(_chart,new ScrollContainer { Visible=false, FollowFocus=true, MouseForcePassScrollEvents=false,
                HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled },8,8,0,0);
            _travelRows=new VBoxContainer { SizeFlagsHorizontal=SizeFlags.ExpandFill };
            _travelList.AddChild(_travelRows);
            _travelList.GetVScrollBar().ValueChanged += _ => _atlasPress = null;
            _atlasGrip=At(_atlas,new Control {MouseDefaultCursorShape=CursorShape.Fdiagsize},0,0,40,40);
            AddLabel(_atlasGrip,"◢",0,0,32,32,22,_accentLabels,align:HorizontalAlignment.Center);
            BindFloating(_atlas,_atlasTitle,_atlasGrip,new Vector2(690,420),LayoutAtlas);
        }

        private static string AtlasArtPath(long area) =>
            Path.Combine(GensokyoArtRoot,"scroll","variants",FormattableString.Invariant($"{area:00}.jpg"));

        private void UpdateAtlasArt(long? area, bool home = false)
        {
            _atlasArea=area;
            long? id=home || _atlasArtMode==1 ? (area is >=0 and <=10 ? area : 99L) :
                _atlasArtMode==2 ? 99L : null;
            if (id!=_atlasArtId)
            {
                var previous=_atlasAlternate;
                _atlasAlternate=id is long choice
                    ? _owner.LoadMediaPicture(new MediaPicture(AtlasArtPath(choice),"绘卷插画",true)) : null;
                if (_atlasAlternate is null && id is >=0 and <=10)
                {
                    id=99;
                    _atlasAlternate=_owner.LoadMediaPicture(new MediaPicture(AtlasArtPath(99),"绘卷插画",true));
                }
                _atlasPaper.Texture=_atlasAlternate ?? _atlasOriginal;
                _atlasPaper.SetMeta("map_source", _atlasAlternate is not null && id is long loaded
                    ? Path.GetFileName(AtlasArtPath(loaded)) : _atlasOriginalName);
                _atlasArtId=id;
                previous?.Dispose();
            }
            _atlasArtChoice.Text=_atlasAlternate is null ? "插画：原样" : id==99 ? "插画：全图" : "插画：本区";
        }

        // The location card never enters a command. Only the movement tab owns this choice.
        private NativeChoice? MovementEntry()
        {
            // Binding precedes visibility and input ownership. Selection still requires
            // ScrollReady in SelectInventoryTab and DispatchScroll on the same frame.
            if (!AtlasMenu(_frame) && Menu && _frame.DecisionId is { } id &&
                _frame.Choices.Where(c=>c.Source?.Function=="SHOW_USERCOM" && c.Value=="400").Take(2).ToArray() is [var move] &&
                ReferenceEquals(UniqueTravelChoice(_frame,"SHOW_USERCOM",move.Label),move) &&
                NativeDecision.Allows(_frame,id,move.Value) && ScrollOptionAllowed(_frame,move))
                return move;
            return null;
        }

        // A script polling an unlocated menu can publish a new request
        // without offering a single command. Decision IDs can change each
        // tick. Only retain local browsing at the same empty source line.
        private static bool EmptyTravelPage(NativeFrame? frame) => frame is
            { FunctionName: "COM604" or "OTHERREGIONS", Ended: false, Error: null, RequestId: >= 0,
              TimeoutMs: > 0, InputType: "IntValue" or "StrValue", Choices.Length: 0,
              Primitive: null, ButtonSurface: null } &&
            (frame.Region is null or { Tiles.Length: 0, Candidates.Length: 0 } &&
             frame.Region?.Current is null or { Area: null, Room: null, Name: null });

        private static bool SameEmptyTravelPage(NativeFrame? before, NativeFrame next) =>
            before != null && EmptyTravelPage(before) && EmptyTravelPage(next) &&
            before.SessionId == next.SessionId && before.LoadEpoch == next.LoadEpoch &&
            before.ContentEpoch == next.ContentEpoch && before.SourceLine > 0 &&
            !string.IsNullOrEmpty(before.SourceFile) &&
            before.FunctionName == next.FunctionName && before.SourceFile == next.SourceFile &&
            before.SourceLine == next.SourceLine && before.InputType == next.InputType &&
            before.TimeoutMs == next.TimeoutMs && before.AuthorShowsTimer == next.AuthorShowsTimer &&
            next.RequestId > before.RequestId && next.Revision > before.Revision;

        // A timed poll can advance after the atlas closes but before the
        // next projection. Reuse only the same decision's already painted
        // page. The owner leaves _boundScroll unset until the fresh bind.
        internal bool ResumeTimedPage(NativeFrame latest)
        {
            if (!RenewSide(latest)) return false;
            HoldInertPage(latest);
            Visible = true;
            GrabFocus();
            return true;
        }

        internal void HoldInertPage(NativeFrame? latest)
        {
            if (_atlas.Visible && _veil.Visible && _owner._overlays.Top == UiLayer.Menu &&
                !_owner._privacy && !_owner._transitioning && latest != null &&
                SameEmptyTravelPage(_frame, latest))
                CancelReadingGesture();
            else CancelGesture(latest != null && RenewSide(latest));
        }

        private void OpenAtlas()
        {
            if (!_owner.ScrollReady()) return;
            // Some profiles publish an all-null Current record. It cannot
            // supply a destination or a usable current-position card.
            if (EmptyTravelPage(_frame)) { BindAtlas(_frame, false); return; }
            if (_owner.OpenMapNavigation()) return;
            if (AtlasMenu(_frame)) { BindAtlas(_frame, HomeMenu(_frame) || _owner.TravelReady(_frame)); return; }
            if (_frame.Region?.Current is not null) BindAtlas(_frame, false);
            else ShowBetaMessage("当前没有可展示的地图。");
        }

        private Option? PreviewArea(long? area) => area is >= 0 and <= 10
            ? _options.FirstOrDefault(o => o.Choice.Value == FormattableString.Invariant($"{2000 + area.Value}")) : null;

        private void PrepareHomeStep(NativeFrame next)
        {
            bool continuous = HomeMenu(_frame) && _frame.SessionId == next.SessionId &&
                _frame.LoadEpoch == next.LoadEpoch && _frame.ContentEpoch == next.ContentEpoch;
            bool sameArea = continuous && _frame.Region?.Current?.Area is long area && area == next.Region?.Current?.Area;
            bool sameStep = continuous && _frame.FunctionName == next.FunctionName && _frame.SourceFile == next.SourceFile &&
                (next.FunctionName == "SET_MAINHOME" || sameArea);
            if (!sameStep)
            {
                _homeFocus = null;
                _travelList.ScrollVertical = 0;
            }
        }

        internal void BindAtlas(NativeFrame f,bool travel)
        {
            CancelGesture();
            var region = f.Region;
            var here = region?.Current;
            bool home=HomeMenu(f);
            string timer = f.TimeoutMs > 0 && f.AuthorShowsTimer ? " · 限时" : "";
            UpdateAtlasArt(here?.Area, home);
            bool encounter=travel && f.FunctionName=="SKIP_MOVE";
            int scroll = _travelList.ScrollVertical;
            var restore = _homeFocus;
            Button? focus = null;
            _showingAdvice=false;
            string heading=f.FunctionName switch { "COM604"=>"散步", "OTHERREGIONS"=>"跨区", _=>"绘卷" };
            _atlasHeadline.Text=encounter?"途中  ·  尚未到达":heading+"  ·  "+ObservedTravelPlace(here);
            _atlasNote.Text=!travel?"查看地图 · 仅浏览":encounter?
                "请选择下一步。":"请选择目的地。";
            foreach (var old in _mapKeys) old.Name="Retired_"+old.GetInstanceId();
            ClearButtons(_mapKeys); _pins.Clear(); _returnKey=_areaConfirm=_atlasDismiss=null;
            _travelList.Hide();
            if (!home && _listDecision!=f.DecisionId) _travelList.ScrollVertical=0;
            ShowLayer(_atlas);
            Button Make(Control parent,string text,Action action, bool local = false)
            {
                bool row = parent == _travelRows;
                Button? button=null;
                button=AddButton(parent,ScrollText(text),0,0,154,50,()=>{
                    var pressed = _atlasPress;
                    _atlasPress = null;
                    if (pressed != button || button==null || !_mapKeys.Contains(button) || !button.IsVisibleInTree() || button.Disabled || OutsideDialog) return;
                    if (row && !ChoiceVisibility.Readable(_travelList, button)) return;
                    if (local && !travel && EmptyTravelPage(f) && (ReferenceEquals(f, _frame) || SameEmptyTravelPage(f, _frame)) &&
                        _owner._overlays.Top == UiLayer.Menu && !_owner._privacy && !_owner._closing)
                        action(); // Only collapse or display the current notice. No native choice.
                    else if (ReferenceEquals(f,_frame) && _owner.ScrollReady()) action();
                    else if (AtlasMenu(f)) ShowBetaMessage("当前选择已刷新，请重新选择。");
                },18);
                UiButtons.GuardPress(button, () =>
                {
                    _atlasPress = !row || ChoiceVisibility.EnsureReadable(_travelList, button) ? button : null;
                }, () => { if (_atlasPress == button) _atlasPress = null; });
                button.MouseForcePassScrollEvents = row;
                _mapKeys.Add(button);
                return button;
            }
            _atlasNote.Position = new Vector2(28, 65);
            Button Tool(string title,Action action,float width=108, bool local=false)
            {
                var key=Make(_atlas,title,action,local);
                key.Position=_atlasNote.Position-new Vector2(10,1);
                key.Size=new Vector2(width,40);
                _atlasNote.Position+=new Vector2(width+8,0);
                return key;
            }
            void Notice(string title)
            {
                Button? entry = null;
                entry = Tool(title, () => {
                    OpenReport(EmptyTravelPage(_frame) ? "打开时的提示" : title, _owner._scrollNotice);
                    _reportReturn = (_frame, _atlas, entry!);
                }, local: true);
            }
            if (home)
            {
                bool area = f.FunctionName == "SET_MAINHOME";
                var preview = area ? PreviewArea(here?.Area) : null;
                var primary = _options.FirstOrDefault(o => o.Choice.Value == (area ? "1999" : "0"));
                int count = _options.Count(o => o.Choice.Value != "1997" && o != primary);
                string step = area ? "1 / 2　选择地区" : "2 / 2　选择住处";
                // Native setup can wait for Enter between the two menus.
                string place = preview is not null ? "预览 " + preview.Title :
                    !string.IsNullOrWhiteSpace(region?.MapTitle) ? "当前地区 " + region.MapTitle :
                    here?.Area is not null ? "当前地区 " + NativeNumber(here.Area) :
                    here?.Name is { Length: > 0 } room ? "当前位置 " + room : "";
                _atlasHeadline.Text = step + (place.Length > 0 ? "　·　" + place : "");
                _atlasNote.Text = area ? primary is null ? "当前无法确认地区" : $"点选仅预览 · 共 {count} 个地区" :
                    primary is not null ? "默认 · " + primary.Title :
                    count > 0 ? "点选住处，按入住条件办理" : "当前没有可选住处";
                _mode.Text = _storyMode = step + timer;
                _hint.Text = _storyHint = "收起后可从「" + _allActions.Text + "」返回绘卷";
                string guide = _atlasHeadline.Text + "\n" + _atlasNote.Text;
                if (area && primary is not null) guide += "，确定地区后再选择住处。";
                Passage.Text = _original = _owner._scrollText.Length == 0 ? guide : _owner._scrollText + "\n" + guide;
                _returnKey=Make(_atlas,"收起",CloseOverlay);
                foreach (var option in _options.OrderByDescending(o => o == primary))
                {
                    void Pick()
                    {
                        _homeFocus = option.Choice;
                        _owner.SendTravel(f, option.Choice);
                    }
                    var key = option == primary && area ? (_areaConfirm = Make(_atlas, "确定地区，选住处", Pick)) :
                        option == primary ? Tool("选择默认住处", Pick, 168) :
                        option.Choice.Value == "1997" ? Tool("预览地图", Pick) :
                        Make(_travelRows, (option == preview ? "当前 · " : "") + option.Title, Pick);
                    key.TooltipText=option.Title;
                    if (key.GetParent()==_travelRows)
                    {
                        key.CustomMinimumSize=new Vector2(0,44);
                        key.AutowrapMode=TextServer.AutowrapMode.WordSmart;
                        _travelList.Show();
                    }
                    key.Name="ScrollExit_"+option.Index;
                    BindNativeKey(key,option,f);
                    if (option == primary) key.SetMeta("home_primary", true);
                    key.FocusEntered += () => _homeFocus = option.Choice;
                    if (restore?.Source == option.Choice.Source && restore?.Value == option.Choice.Value)
                        focus = key;
                }
                if (_owner._scrollNotice.Length > 0)
                {
                    string title = area ? "地区介绍" : "入住条件";
                    Notice(title);
                }
            }
            else if (encounter)
            {
                foreach(var c in f.Choices)
                {
                    var key=Make(_chart,ChoiceCaption(f,c),()=>_owner.SendTravel(f,c));
                    key.Name="ScrollExit_"+f.Choices.IndexOf(c);
                    key.Disabled=!TravelAllowed(f,c);
                    key.SetMeta("native_value",c.Value);
                }
                _returnKey = Make(_atlas, "关闭", CloseOverlay);
            }
            else if (region == null || here == null || EmptyTravelPage(f))
            {
                _returnKey = Make(_atlas, "收起", CloseOverlay, local: true);
                _returnKey.Name = "CloseUnlocatedAtlas";
                _atlasNote.Text = "尚无位置资料，请收起绘卷查看本次提示。";
            }
            else
            {
                var rows=f.Choices.Select((choice,index)=>(choice,index,title:travel ? TravelRow(f,choice) : null))
                    .Where(row=>row.title!=null).ToArray();
                bool Allowed(NativeChoice c)=>ReferenceEquals(UniqueTravelChoice(f,f.FunctionName,c.Label),c) && TravelAllowed(f,c);
                var returns=rows.Where(row=>row.title=="返回").ToArray();
                var back=returns is [var only] && Allowed(only.choice) ? only.choice : null;
                _returnKey=Make(_atlas,back!=null?"返回":"关闭",()=>{
                    if (back!=null) _owner.SendTravel(f,back);
                    else CloseOverlay();
                });
                if (back!=null)
                {
                    _returnKey.Name="ScrollExit_"+f.Choices.IndexOf(back);
                    _returnKey.SetMeta("native_value",back.Value);
                    _atlasDismiss = Tool("关闭",CloseOverlay);
                }
                // An outing marker and a region number are not local room coordinates.
                bool localMap=f.FunctionName=="COM400" && f.InputType=="StrValue" && region.MapMode=="LOCAL";
                bool Direct(NativeChoice c, string? title) => Allowed(c) && rows.Count(row=>row.title==title)==1;
                foreach(var tile in region.Tiles.Where(t=>t.Area==here.Area && (!travel || localMap)))
                {
                    bool current=tile.Room==here.Room;
                    var candidates=region.Candidates.Where(c=>c.Kind=="exit" && c.Area==tile.Area && c.Room==tile.Room).ToArray();
                    NativeChoice? choice=null;
                    bool denied = RoomDenied(region,tile) || candidates.Any(c => c.Availability == "gate-denied");
                    bool distinct = travel && !current && !denied && tile.Row>=0 && tile.Column>=0 &&
                        region.Tiles.Count(t=>t.Row==tile.Row && t.Column==tile.Column)==1;
                    if (distinct && candidates.Length>0 && candidates.All(c=>c.Value==tile.Value &&
                            (c.Availability is "not-evaluated" or "gate-accepted-at-sample") &&
                            (uint)c.ChoiceIndex<(uint)f.Choices.Length && f.Choices[c.ChoiceIndex].Value==c.Value &&
                            f.Choices[c.ChoiceIndex].Label==c.Label) && NativeDecision.Allows(f,f.DecisionId!,tile.Value))
                    {
                        int matches=f.Choices.Count(c=>c.Value==tile.Value);
                        if (matches==1 && candidates is [{Unambiguous:true} exit] && ObservedExitPlace(region,exit)!=null)
                            choice=f.Choices[exit.ChoiceIndex];
                        if (matches==2 && candidates is [{ Unambiguous:false } marker] &&
                            region.Tiles.Count(t=>t.Value==tile.Value)==1 &&
                            region.Candidates.Count(c=>c.Value==tile.Value)==1 &&
                            tile.Name is { } place && SafeTravelLabel(place.Trim()) &&
                            MatchesExitSource(region,marker,tile) && MapOutput(marker.Source.Function) &&
                            f.Choices[marker.ChoiceIndex].Source?.Function==marker.Source.Function &&
                            IsMapShortcut(f,f.Choices[marker.ChoiceIndex],tile))
                            choice=f.Choices[marker.ChoiceIndex];
                    }
                    // COM400 can also offer a real full-number row for a GETMAP cell.
                    // Move that existing action onto the chart only if no marker was
                    // offered. Never replace an ambiguous or refused marker.
                    if (distinct && tile.Room > 0 && candidates.Length == 0 && !f.Choices.Any(c => c.Value == tile.Value) &&
                        tile.Source.Function == "GETMAP" && !string.IsNullOrEmpty(tile.Source.Revision) &&
                        region.Tiles.Count(t => t.Room == tile.Room || t.Value == tile.Value) == 1 &&
                        tile.Name is { } nameOnMap && SafeTravelLabel(nameOnMap.Trim()) &&
                        region.Gates.Any(g => g.Kind == "CAN_MOVE" && g.Source.Function == "CAN_MOVE" &&
                            g.Source.Revision == tile.Source.Revision && g.Area == tile.Area &&
                            g.From == here.Room && g.To == tile.Room && (g.Result & 1) == 1) &&
                        rows.Where(r => long.TryParse(r.choice.Value, out var room) && room == tile.Room).Take(2).ToArray()
                            is [var row] && row.title == nameOnMap.Trim() && Direct(row.choice,row.title))
                        choice = row.choice;
                    if (choice is not null && !TravelAllowed(f,choice,tile)) choice=null;
                    string name=tile.Name??"未命名";
                    string state = current ? "此处" : !travel ? "只读" : denied ? "禁行" : choice is null ? "未确认" : "";
                    var pin=Make(_chart,state.Length == 0 ? name : state + " · " + name,()=>{
                        if (choice!=null) _owner.SendTravel(f,choice,tile);
                    });
                    if (choice is not null)
                    {
                        int index = f.Choices.IndexOf(choice);
                        pin.Name = "ScrollExit_" + index;
                        pin.SetMeta("native_index",index);
                        pin.SetMeta("native_value",choice.Value);
                    }
                    pin.Disabled=choice==null;
                    pin.TooltipText = (state.Length == 0 ? "前往" : state) + " · " + name;
                    if (!current && travel && !denied && choice is null)
                        pin.TooltipText += "（当前无法选择此地）";
                    _pins.Add((pin,new Vector2(tile.Column,tile.Row)));
                }
                int count=0;
                foreach (var (choice,index,title) in rows)
                {
                    // A validated map shortcut stays owned by its pin (#159).
                    if (ReferenceEquals(choice,back) || _pins.Any(p=>p.Button.HasMeta("native_value") &&
                        p.Button.GetMeta("native_value").AsString()==choice.Value)) continue;
                    bool direct=Direct(choice,title);
                    var key=Make(_travelRows,title!,()=>{
                        if (direct) _owner.SendTravel(f,choice);
                    });
                    key.Disabled=!direct;
                    key.CustomMinimumSize=new Vector2(0,44);
                    key.TooltipText=direct ? key.Text : ScrollText(choice.Label);
                    if (direct)
                    {
                        key.Name="ScrollExit_"+index;
                        key.SetMeta("native_index",index);
                        key.SetMeta("native_value",choice.Value);
                    }
                    count++;
                }
                if (travel && count>0)
                {
                    Button? toggle=null;
                    void ShowRows(bool show)
                    {
                        _listDecision=show ? f.DecisionId : null;
                        _travelList.Visible=show;
                        foreach (var (pin,_) in _pins) pin.Visible=!show;
                        if (toggle!=null) toggle.Text=show ? "回到地图" : "列表 / 翻页";
                    }
                    if (_pins.Count>0)
                    {
                        toggle=Tool("列表 / 翻页",()=>ShowRows(!_travelList.Visible));
                        if (region.MapPage is long page) _atlasHeadline.Text+=$"  ·  第 {page} 页";
                    }
                    ShowRows(_pins.Count==0 || _listDecision==f.DecisionId);
                }
            }
            if (!home && AtlasMenu(f))
            {
                if (_owner._scrollNotice.Length > 0)
                    Notice("本次提示");
                bool available = _mapKeys.Any(key => !key.Disabled && key.HasMeta("native_value"));
                if (!available) _atlasNote.Text = here == null
                    ? "未提供位置资料，仅可查看提示。"
                    : "当前没有可确认的路线，仅可浏览。";
                _mode.Text = _storyMode = (encounter ? "途中" : "地图选择") + timer;
                _hint.Text = _storyHint = "收起后可从「" + _allActions.Text + "」重新查看";
            }
            _atlasDismiss ??= _returnKey;
            LayoutAtlas();
            TintAtlas();
            if (IsVisibleInTree()) FocusOverlay(false);
            if (home && (scroll > 0 || focus is not null))
            {
                var bound = _returnKey;
                Callable.From(() => {
                    if (!ReferenceEquals(_frame, f) || !_atlas.IsVisibleInTree() || !ReferenceEquals(_returnKey, bound)) return;
                    if (focus is not null && !focus.Disabled) focus.GrabFocus();
                    _travelList.ScrollVertical = scroll;
                }).CallDeferred();
            }
        }

        private void LayoutAtlas()
        {
            var size=_atlas.Size;
            _atlasRim.Size=size; _atlasRim.QueueRedraw();
            _atlasTitle.Size=new Vector2(size.X-320,55);
            _atlasHeadline.Size=new Vector2(_atlasTitle.Size.X-12,52);
            _atlasArtChoice.Position=new Vector2(size.X-300,14);
            // Keep region confirmation clear of every residence tool on the next wait.
            if (_areaConfirm is not null)
            {
                _areaConfirm.Size=new Vector2(168,40);
                _areaConfirm.Position=new Vector2(size.X-186,64);
            }
            _atlasNote.Size=new Vector2(size.X-_atlasNote.Position.X-28-(_areaConfirm is null ? 0 : 176),34);
            _atlasGrip.Position=size-new Vector2(40,40);
            _chart.Size=size-new Vector2(40,150);
            _travelList.Size=_chart.Size-new Vector2(16,16);
            _travelList.Position=new Vector2(8,8);
            if (_frame is not null && HomeMenu(_frame))
            {
                _travelList.Size=new Vector2(Math.Min(300,_chart.Size.X*.42f),_travelList.Size.Y);
                _travelList.Position=new Vector2(_chart.Size.X-_travelList.Size.X-8,8);
            }
            if (_returnKey!=null) _returnKey.Position=new Vector2(size.X-176,14);
            if (_pins.Count == 0)
            {
                int index = 0;
                foreach (var key in _mapKeys.Where(b => b.GetParent() == _chart))
                    key.Position = _chart.Size * .5f + new Vector2(-166 + index++ * 178, -25);
                return;
            }
            var first=new Vector2(_pins.Min(p=>p.Cell.X),_pins.Min(p=>p.Cell.Y));
            var last=new Vector2(_pins.Max(p=>p.Cell.X),_pins.Max(p=>p.Cell.Y));
            // Project sparse native coordinates independently on both axes. Snap
            // dense neighbours to the nearest unoccupied cell, never a new exit.
            int columns=Math.Max(1,(int)(_chart.Size.X/140));
            int rows=Math.Max(1,(int)(_chart.Size.Y/56));
            while (columns*rows<_pins.Count)
            {
                if (_chart.Size.X/columns > 2*_chart.Size.Y/rows) columns++; else rows++;
            }
            var step=new Vector2(_chart.Size.X/columns,_chart.Size.Y/rows);
            var free=Enumerable.Range(0,columns*rows).Select(i=>new Vector2(i%columns,i/columns)).ToList();
            foreach(var (pin,cell) in _pins)
            {
                var ideal=new Vector2(last.X==first.X ? 0.5f : (cell.X-first.X)/(last.X-first.X),
                    last.Y==first.Y ? 0.5f : (cell.Y-first.Y)/(last.Y-first.Y))*new Vector2(columns-1,rows-1);
                var slot=free.MinBy(p=>((p-ideal)*step).LengthSquared());
                free.Remove(slot);
                pin.Size=step-new Vector2(6,6);
                pin.Position=slot*step+new Vector2(3,3);
            }
        }

        private void TintAtlas()
        {
            var p=CurrentLook;
            var disabled = Box(new Color(p.ChromeBg,.97f),p.ChromeBorder,1,8);
            foreach(var key in _mapKeys)
            {
                bool primary=key.HasMeta("home_primary");
                key.BeginBulkThemeOverride();
                try
                {
                    StyleButton(key,new Color(p.ActiveSealBg,1),primary ? p.AccentBar : p.ChromeBorder,p.ActiveText,p.AccentText,
                        borderWidth:primary ? 2 : 1,radius:8);
                    key.AddThemeStyleboxOverride("disabled", disabled);
                    key.AddThemeColorOverride("font_disabled_color",p.Muted);
                }
                finally { key.EndBulkThemeOverride(); }
            }
        }
    }
}
