#nullable enable
using System;
using System.IO;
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

    private bool TravelReady(NativeFrame f)
    {
        if (NativeSurfaceActive || Exploring || ReadingHistory || EditingPalette || _closing || _transitioning ||
            _presentationFailure!=null || MustKeepNativeVisible() || !ReferenceEquals(_shown,f) ||
            _submittedRevision==f.Revision || !NextBridge.Matches(f.SessionId,f.RequestId,f.Revision) ||
            f is not { Ended:false, Error:null, DecisionId:not null, InputType:"IntValue" or "StrValue",
                Region:{ Status:"observed", ProfileId:"n01-tw-a-4910", Current:{Area:not null, Room:not null} } region }) return false;
        if (f.FunctionName=="SKIP_MOVE") return region.Movement is { Progress:"in-progress", Destination:not null } &&
            f.Choices.Length==2 && f.Choices.All(c=>UniqueTravelChoice(f,"SKIP_MOVE",c.Label)!=null);
        // Only LOCAL map markers become RegionCandidate exits. The native text
        // navigator, outing and region menus also have real, non-tile choices.
        return (f.FunctionName is "COM400" or "COM604" or "OTHERREGIONS") &&
            f.Choices.Any(c=>c.Source?.Function==f.FunctionName || MapOutput(c.Source?.Function));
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
        return end > 1 && label[0] == '[' && label[1..end].Trim() == tile.Value &&
            label[(end + 1)..].Trim() == "- " + tile.Name!.Trim();
    }

    private void SendTravel(NativeFrame frame,NativeChoice selected,RegionTile? shortcutTile=null)
    {
        if (!ReferenceEquals(_boundScroll,frame) || !ScrollReady() || !TravelReady(frame) ||
            !frame.Choices.Any(c=>ReferenceEquals(c,selected)) || !NativeDecision.Allows(frame,frame.DecisionId!,selected.Value)) return;
        if (shortcutTile is null ? frame.Choices.Count(c=>c.Value==selected.Value)!=1 || !ScrollChoiceAllowed(frame,selected.Value)
            : !IsMapShortcut(frame,selected,shortcutTile)) return;
        if (Submit(frame,selected.Value)) _scroll!.LeaveScrollWait();
    }

    private sealed partial class ScrollView
    {
        private Panel _atlas=null!;
        private Control _atlasRim=null!, _atlasTitle=null!, _atlasGrip=null!, _chart=null!;
        private Label _atlasNote=null!, _atlasHeadline=null!;
        private readonly List<Button> _mapKeys=[];
        private readonly List<(Button Button, Vector2 Cell)> _pins=[];
        private Button? _returnKey;
        private ScrollContainer _travelList=null!;
        private VBoxContainer _travelRows=null!;
        private string? _listDecision;
        private Button _atlasArtChoice = null!;
        private TextureRect _atlasPaper = null!;
        private ImageTexture? _atlasOriginal, _atlasAlternate;
        private string _atlasOriginalName = "";
        private long? _atlasArea, _atlasArtId;
        private int _atlasArtMode;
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
            _atlasArtChoice=AddButton(_atlas,"插画：原样",0,14,120,42,()=>{
                if (!_atlas.IsVisibleInTree() || !_owner.ScrollReady()) return;
                _atlasArtMode=(_atlasArtMode+1)%3;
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
            _atlasGrip=At(_atlas,new Control {MouseDefaultCursorShape=CursorShape.Fdiagsize},0,0,40,40);
            AddLabel(_atlasGrip,"◢",0,0,32,32,22,_accentLabels,align:HorizontalAlignment.Center);
            BindFloating(_atlas,_atlasTitle,_atlasGrip,new Vector2(690,420),LayoutAtlas);
        }

        private static string AtlasArtPath(long area) =>
            Path.Combine(GensokyoArtRoot,"scroll","variants",FormattableString.Invariant($"{area:00}.jpg"));

        private void UpdateAtlasArt(long? area)
        {
            _atlasArea=area;
            long? id=_atlasArtMode==2 ? 99L : _atlasArtMode==1 && area is >=0 and <=10 ? area : null;
            if (id!=_atlasArtId)
            {
                var previous=_atlasAlternate;
                _atlasAlternate=id is long choice
                    ? _owner.LoadMediaPicture(new MediaPicture(AtlasArtPath(choice),"绘卷插画",true)) : null;
                _atlasPaper.Texture=_atlasAlternate ?? _atlasOriginal;
                _atlasPaper.SetMeta("map_source", _atlasAlternate is not null && id is long loaded
                    ? Path.GetFileName(AtlasArtPath(loaded)) : _atlasOriginalName);
                _atlasArtId=id;
                previous?.Dispose();
            }
            _atlasArtChoice.Text=_atlasAlternate is null ? "插画：原样" : id==99 ? "插画：全图" : "插画：本区";
        }

        private void OpenAtlas()
        {
            if (!_owner.ScrollReady()) return;
            if (!_owner.TravelReady(_frame) && Menu && _frame.DecisionId is { } id &&
                _frame.Choices.Where(c=>c.Source?.Function=="SHOW_USERCOM" && c.Value=="400").Take(2).ToArray() is [var move] &&
                ReferenceEquals(UniqueTravelChoice(_frame,"SHOW_USERCOM",move.Label),move) &&
                NativeDecision.Allows(_frame,id,move.Value) && ScrollOptionAllowed(_frame,move))
            {
                // Only a player click on the location may open the native travel menu.
                _owner.DispatchScroll(_frame, move);
                return;
            }
            if (_frame.Region?.Current is not null) BindAtlas(_frame, _owner.TravelReady(_frame));
            else ShowBetaMessage("当前没有可展示的地图。");
        }

        internal void BindAtlas(NativeFrame f,bool travel)
        {
            CancelGesture();
            var region=f.Region!; var here=region.Current!;
            UpdateAtlasArt(here.Area);
            bool encounter=travel && f.FunctionName=="SKIP_MOVE";
            ShowLayer(_atlas); _showingAdvice=false;
            string heading=f.FunctionName switch { "COM604"=>"散步", "OTHERREGIONS"=>"跨区", _=>"绘卷" };
            _atlasHeadline.Text=encounter?"途中  ·  尚未到达":heading+"  ·  "+ObservedTravelPlace(here);
            _atlasNote.Text=!travel?"只读 · 当前没有移动菜单，合卷后仍在此处。":encounter?
                "途中 · 请选取原生脚本提供的下一步。":"通行和抵达由原生脚本判定。";
            foreach (var old in _mapKeys) old.Name="Retired_"+old.GetInstanceId();
            ClearButtons(_mapKeys); _pins.Clear(); _returnKey=null;
            _travelList.Hide();
            if (_listDecision!=f.DecisionId) _travelList.ScrollVertical=0;
            Button Make(Control parent,string text,Action action)
            {
                Button? button=null;
                button=AddButton(parent,ScrollText(text),0,0,154,50,()=>{
                    if (button!=null && _mapKeys.Contains(button) && button.IsVisibleInTree() && !button.Disabled &&
                        !OutsideDialog && ReferenceEquals(f,_frame) && _owner.ScrollReady()) action();
                },18);
                button.MouseForcePassScrollEvents=parent==_travelRows;
                _mapKeys.Add(button);
                return button;
            }
            void NativeMenu()
            {
                GetViewport().SetInputAsHandled();
                CloseOverlay(); _owner.SetSurfaceMode(SurfaceMode.FullNative,true); _owner.SyncScrollView();
            }
            _atlasNote.Position = new Vector2(28, 65);
            Button Tool(string title,Action action)
            {
                var key=Make(_atlas,title,action);
                key.Position=_atlasNote.Position-new Vector2(10,1);
                key.Size=new Vector2(108,40);
                _atlasNote.Position+=new Vector2(116,0);
                return key;
            }
            if (encounter)
            {
                foreach(var c in f.Choices)
                    Make(_chart,c.Label,()=>_owner.SendTravel(f,c)).SetMeta("native_value",c.Value);
                _returnKey = Make(_atlas, "关闭", CloseOverlay);
            }
            else
            {
                var rows=f.Choices.Select((choice,index)=>(choice,index,title:travel ? TravelRow(f,choice) : null))
                    .Where(row=>row.title!=null).ToArray();
                bool Allowed(NativeChoice c)=>ReferenceEquals(UniqueTravelChoice(f,f.FunctionName,c.Label),c) && ScrollOptionAllowed(f,c);
                var returns=rows.Where(row=>row.title=="返回").ToArray();
                var back=returns is [var only] && Allowed(only.choice) ? only.choice : null;
                _returnKey=Make(_atlas,back!=null?"返回":"关闭",()=>{
                    if (back!=null) _owner.SendTravel(f,back);
                    else CloseOverlay();
                });
                if (back!=null)
                {
                    _returnKey.SetMeta("native_value",back.Value);
                    Tool("关闭",CloseOverlay);
                }
                // An outing marker and a region number are not local room coordinates.
                bool localMap=f.FunctionName=="COM400" && f.InputType=="StrValue" && region.MapMode=="LOCAL";
                foreach(var tile in region.Tiles.Where(t=>t.Area==here.Area && (!travel || localMap)))
                {
                    bool current=tile.Room==here.Room;
                    var candidates=region.Candidates.Where(c=>c.Kind=="exit" && c.Area==tile.Area && c.Room==tile.Room).ToArray();
                    NativeChoice? choice=null;
                    bool nativeOnly=false;
                    if (travel && !current && tile.Row>=0 && tile.Column>=0 &&
                        region.Tiles.Count(t=>t.Row==tile.Row && t.Column==tile.Column)==1 &&
                        candidates.Length>0 && candidates.All(c=>c.Value==tile.Value &&
                            (c.Availability is "not-evaluated" or "gate-accepted-at-sample") &&
                            (uint)c.ChoiceIndex<(uint)f.Choices.Length && f.Choices[c.ChoiceIndex].Value==c.Value &&
                            f.Choices[c.ChoiceIndex].Label==c.Label) && NativeDecision.Allows(f,f.DecisionId!,tile.Value))
                    {
                        int matches=f.Choices.Count(c=>c.Value==tile.Value);
                        if (matches==1 && candidates is [{Unambiguous:true} exit] && ObservedExitPlace(region,exit)!=null)
                            choice=f.Choices[exit.ChoiceIndex];
                        nativeOnly=matches>1 && region.Tiles.Count(t=>t.Value==tile.Value)==1 &&
                            tile.Name is { } place && SafeTravelLabel(place.Trim()) && !string.IsNullOrEmpty(tile.Source.Revision) &&
                            candidates.All(c=>!c.Unambiguous && c.Source.File==tile.Source.File && c.Source.Revision==tile.Source.Revision &&
                                MapOutput(c.Source.Function) && f.Choices[c.ChoiceIndex].Source?.Function==c.Source.Function);
                        if (nativeOnly && matches==2 && candidates is [var marker] &&
                            region.Candidates.Count(c=>c.Value==tile.Value)==1 &&
                            IsMapShortcut(f,f.Choices[marker.ChoiceIndex],tile))
                        {
                            choice=f.Choices[marker.ChoiceIndex];
                            nativeOnly=false;
                        }
                    }
                    string name=tile.Name??"未命名";
                    if (nativeOnly) _atlasNote.Text="点选地点出发。标有「原生」的地点编号重复，只打开原生菜单，请自行确认。";
                    var pin=Make(_chart,current?"此处 · "+name:nativeOnly?"原生 · "+name:name,()=>{
                        if (choice!=null) _owner.SendTravel(f,choice,candidates[0].Unambiguous ? null : tile);
                        else if (nativeOnly && _owner.TravelReady(f)) NativeMenu();
                    });
                    if (choice is not null)
                    {
                        pin.Name = "ScrollExit_" + candidates[0].ChoiceIndex;
                        pin.SetMeta("native_value",choice.Value);
                    }
                    pin.Disabled=choice==null && !nativeOnly;
                    pin.TooltipText=nativeOnly?$"{name} · 编号 {tile.Value} 重复，请在原生菜单中确认":
                        current?"当前位置":pin.Disabled?"没有唯一可用出口":"按原生脚本前往 · "+name;
                    _pins.Add((pin,new Vector2(tile.Column,tile.Row)));
                }
                Tool("原生选项",NativeMenu);
                int count=0;
                foreach (var (choice,index,title) in rows)
                {
                    // A validated map shortcut stays owned by its pin (#159).
                    if (ReferenceEquals(choice,back) || _pins.Any(p=>p.Button.HasMeta("native_value") &&
                        p.Button.GetMeta("native_value").AsString()==choice.Value)) continue;
                    bool direct=Allowed(choice) && rows.Count(row=>row.title==title)==1;
                    var key=Make(_travelRows,(direct?"":"原生确认 · ")+title,()=>{
                        if (direct) _owner.SendTravel(f,choice);
                        else NativeMenu();
                    });
                    key.CustomMinimumSize=new Vector2(0,44);
                    key.TooltipText=choice.Label.Trim();
                    if (direct)
                    {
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
                else if (travel && _pins.Count==0) _atlasNote.Text="没有可确认的地点，请打开原生选项。";
            }
            LayoutAtlas(); Refresh();
            if (IsVisibleInTree()) FocusOverlay(false);
        }

        private void LayoutAtlas()
        {
            var size=_atlas.Size;
            _atlasRim.Size=size; _atlasRim.QueueRedraw();
            _atlasTitle.Size=new Vector2(size.X-320,55);
            _atlasHeadline.Size=new Vector2(_atlasTitle.Size.X-12,52);
            _atlasArtChoice.Position=new Vector2(size.X-300,14);
            _atlasNote.Size=new Vector2(size.X-_atlasNote.Position.X-28,34);
            _atlasGrip.Position=size-new Vector2(40,40);
            _chart.Size=size-new Vector2(40,150);
            _travelList.Size=_chart.Size-new Vector2(16,16);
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
            _tripKey.Position=new Vector2(_locPanel.Size.X+8,0);
            _tripKey.Visible=Menu && TripCommands().Any();
            var p=CurrentLook;
            foreach(var key in _mapKeys)
            {
                StyleButton(key,new Color(p.ActiveSealBg,1),p.ChromeBorder,p.ActiveText,p.AccentText,radius:8);
                key.AddThemeStyleboxOverride("disabled",Box(new Color(p.ChromeBg,.97f),p.ChromeBorder,1,8));
                key.AddThemeColorOverride("font_disabled_color",p.Muted);
            }
        }
    }
}
