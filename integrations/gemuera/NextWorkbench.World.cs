#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private enum WorldPage { Reading, Atlas, People }
    private WorldPage _worldPage;
    private sealed record ExplorationReturn(WorldPage Page, Guid Session, long Request, string? Decision,
        bool ReviewConversation = false, Button? ReturnFocus = null);
    private ExplorationReturn? _explorationReturn;
    private (NativeFrame Frame, string Value)? _worldSubmission;
    private sealed record AtlasBrowseReturn(NextRegionMap Atlas, Guid Session, string Decision, Vector2I Window,
        int Scroll, Button? ReturnFocus);
    private AtlasBrowseReturn? _atlasBrowseReturn;
    private long _worldNavigationVersion;
    private bool Exploring => _worldPage != WorldPage.Reading;
    // A title function can also initialize or call into other gameplay.
    // Label only its own observed input before any characters are admitted.
    private static bool IsNativeOpening(NativeFrame? frame) =>
        frame is { Ended: false, RequestId: >= 0, FunctionName: "SYSTEM_TITLE", World.CharacterCount: 0 };

    private bool OpeningWait => IsNativeOpening(_shown) || IsNativeOpening(NextBridge.Latest);

    private void RefreshExploreEntry()
    {
        bool opening = OpeningWait;
        UiButtons.Availability(_worldOpen, !opening && !Exploring, "查看地点与同场人物",
            opening ? "完成开场后即可查看地图。" : Exploring ? "已在探索视图" : "请先完成当前独占交互");
    }
    private HBoxContainer _explorationTabs = null!, _explorationActions = null!;
    private PanelContainer _worldShell = null!;
    private Button _worldOpen = null!, _worldBack = null!, _worldPeople = null!, _worldOriginalMenu = null!;
    private PanelContainer _worldFallback = null!;
    private Button _worldFallbackNative = null!;
    private Label _worldFallbackTitle = null!, _worldFallbackDetail = null!;
    private Label _worldStatus = null!, _worldHeading = null!;
    private ScrollContainer _worldScroll = null!;
    private NextRegionMap? _worldAtlas;
    private NextPeoplePanel? _worldRoster;
    private bool _originalWorld;
    private Guid _worldSession;

    private static readonly SeenPerson[] OriginalPeople =
    [
        new("keeper", "青岚", "守渡人", "守在河边，等雾散去。"),
        new("traveller", "白芷", "行旅", null)
    ];

    private void BuildWorldNavigation(Control host, bool original)
    {
        _originalWorld = original;
        _worldShell = new PanelContainer { Name = "WorldWorkspace", Theme = _readingTheme, Visible = false };
        _worldShell.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _worldShell.AddThemeStyleboxOverride("panel",
            NextRegionMap.Surface(WorkbenchSurface.World, WorkbenchSurface.WorldBorder, 16));
        host.AddChild(_worldShell);
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 10);
        _worldShell.AddChild(content);
        var tabs = _explorationTabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 10);
        content.AddChild(tabs);
        _worldBack = new Button { Name = "WorldBack", Text = "返回阅读" };
        _worldBack.Pressed += BackFromWorld;
        tabs.AddChild(_worldBack);
        _worldPeople = new Button { Name = "WorldPeople", Text = "同场人物" };
        _worldPeople.Pressed += () => GoToWorld(WorldPage.People, true);
        tabs.AddChild(_worldPeople);
        _worldHeading = new Label { Name = "WorldHeading", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.All };
        _worldHeading.AddThemeColorOverride("font_color", new Color("#e6b87c"));
        tabs.AddChild(_worldHeading);
        var originalMenu = _worldOriginalMenu = new Button { Name = "WorldOriginal", Text = "返回游玩", Visible = false };
        originalMenu.Pressed += () => OpenOriginalFromExploration(originalMenu);
        tabs.AddChild(originalMenu);
        _worldStatus = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _worldStatus.AddThemeColorOverride("font_color", new Color("#cddbd7"));
        content.AddChild(_worldStatus);
        BuildMovementControls(content);
        _worldScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill, FollowFocus = true };
        content.AddChild(_worldScroll);
        BuildWorldFallback(content);
        ApplyWorldChrome();
    }

    private void BuildWorldFallback(VBoxContainer content)
    {
        _worldFallback = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _worldFallback.AddThemeStyleboxOverride("panel", NextRegionMap.Surface(WorkbenchSurface.World,
            WorkbenchSurface.WorldBorder, 20));
        content.AddChild(_worldFallback);
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 10);
        _worldFallback.AddChild(body);
        _worldFallbackTitle = new Label { Name = "WorldFallbackTitle", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _worldFallbackTitle.AddThemeFontSizeOverride("font_size", 22);
        body.AddChild(_worldFallbackTitle);
        _worldFallbackDetail = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        body.AddChild(_worldFallbackDetail);
        _worldFallbackNative = new Button { Name = "WorldFallbackNative", Text = "返回游戏",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            TooltipText = "返回当前操作，不发送游戏选择。" };
        _worldFallbackNative.Pressed += () =>
        {
            if (_worldFallback.IsVisibleInTree() && _shown is { } current &&
                NextBridge.Latest is { } live && live.SessionId == current.SessionId &&
                live.RequestId == current.RequestId && live.Revision == current.Revision)
                GoToWorld(WorldPage.Reading, true);
        };
        body.AddChild(_worldFallbackNative);
    }

    private void RefreshWorldFallback()
    {
        bool missing = !_originalWorld && Exploring &&
            _shown is { Ended: false, RequestId: >= 0 } shown &&
            shown.Region is not { Status: "observed", Current: not null };
        if (!missing && _worldFallbackNative.HasFocus() && Exploring)
            _worldHeading.GrabFocus();
        _worldFallback.Visible = missing;
        _worldScroll.Visible = !missing;
        _worldStatus.Visible = !missing;
        _worldOriginalMenu.Visible = false;
        if (!missing) return;
        bool people = _worldPage == WorldPage.People;
        _worldFallbackTitle.Text = people ? "尚未取得人物资料" : "尚未取得地图和出口资料";
        _worldFallbackDetail.Text = people ? "暂时无法确认同场人物；返回游戏可处理当前操作。"
            : "暂时无法确认出口；可返回游戏查看当前行动。";
    }

    private void PrepareOriginalWorld(Guid session)
    {
        if (_worldAtlas is not null && _worldSession == session) return;
        _worldSession = session;
        if (_worldAtlas is not null)
        {
            WorldPages.RemoveChild(_worldAtlas);
            _worldAtlas.QueueFree();
        }
        _worldAtlas = new NextRegionMap { Name = "WorldAtlas", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill, Visible = false };
        // Separate scroll child slots as ScrollContainer manages one content child.
        WorldPages.AddChild(_worldAtlas);
        _worldAtlas.SetAccent(ChosenAccent);
        _worldAtlas.Build(new("青雾河谷", "闻雨渡", "暮前 · 16:20", "同场：两人",
        [
            new(new MapPlace("river", 7), "望潮桥", new(.59f, .37f), ExitAccess.Available, "原创示例，当前只查看。", "river_7"),
            new(new MapPlace("river", 7), "望潮桥 · 岸边小路", new(.59f, .37f), ExitAccess.Unknown, "岸边小路通行未确认。", "river_bank"),
            new(new MapPlace("ridge", 4), "听松栈道", new(.79f, .7f), ExitAccess.Unknown, "无原生通行观测。", "ridge_4"),
            new(new MapPlace("ridge", 4), "听松栈道 · 身份未明", new(.79f, .7f), ExitAccess.Unknown, "没有可核实的绑定。", null)
        ]));
        if (_worldRoster is null)
        {
            _worldRoster = new NextPeoplePanel { Name = "WorldPeopleView", PortraitAssets = _originalPortraitAssets,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill, Visible = false };
            WorldPages.AddChild(_worldRoster);
            _worldRoster.Build();
            _worldRoster.SetAccent(ChosenAccent);
            _worldRoster.SetReducedMotion(ReduceMotion);
        }
        _worldRoster.Present(session, OriginalPeople, null, "keeper");
        ShareExplorationBackdrop(_localBackdrop.Texture);
    }

    private void ShareExplorationBackdrop(Texture2D? observed)
    {
        // Use the same already-decoded, observation-checked object. A
        // page, focus change, or selected exit cannot choose a backdrop.
        _worldAtlas?.SetObservedBackdrop(observed, _backdropOpacity);
        _worldRoster?.SetObservedBackdrop(observed, _backdropOpacity);
    }

    private VBoxContainer WorldPages
    {
        get
        {
            if (_worldScroll.GetChildCount() == 0)
                _worldScroll.AddChild(new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    SizeFlagsVertical = SizeFlags.ExpandFill });
            return (VBoxContainer)_worldScroll.GetChild(0);
        }
    }

    // Author labels are presentation only; the frame's value and source stay exact.
    private static string? DisplayObservedOption(string label, string value)
    {
        label = label.Trim();
        int end = label.IndexOf(']');
        if (end > 0 && label[0] == '[' &&
            label[1..end].Trim() == value)
            label = label[(end + 1)..].TrimStart();
        return label.Length == 0 || label == value ? null : label;
    }

    private void OpenOriginalFromExploration(Button? returnFocus)
    {
        if (Exploring) GoToWorld(WorldPage.Reading, true);
    }

    private void UpdateExplorationReturn()
    {
        if (_explorationReturn is { } saved && (_shown is null || _shown.Ended || _shown.SessionId != saved.Session))
            _explorationReturn = null;
    }

    private bool _peopleFromScroll;

    private sealed record ReadingReturn(PresentationWaitKey Wait, string Person);
    private ReadingReturn? _fromReading;

    private void BackFromWorld()
    {
        var origin = _fromReading;
        GoToWorld(_worldPage == WorldPage.People && !_peopleFromScroll && origin == null
            ? WorldPage.Atlas : WorldPage.Reading, true);
        if (origin == null || _worldPage != WorldPage.Reading) return;
        long version = _worldNavigationVersion;
        Callable.From(() =>
        {
            if (_worldNavigationVersion != version || !FloatingAllowed || CurrentCommandWait() != origin.Wait) return;
            UpdateReadingContextBar();
            if (_readingContextBar?.Entry(origin.Person) is { } entry) ReturnFocus(entry);
        }).CallDeferred();
    }

    private void OpenAtlasPerson(NextRegionMap atlas, string id, Button entry)
    {
        if (_worldPage != WorldPage.Atlas || _originalWorld || !ReferenceEquals(atlas, _worldAtlas) ||
            !entry.IsVisibleInTree() || OpeningWait || ReadingHistory || EditingPalette ||
            _transitioning || _closing ||
            _shown is not { Ended: false, RequestId: >= 0,
                Region: { Status: "observed", Current: not null } } shown ||
            NextBridge.Latest is not { Ended: false, Error: null, RequestId: >= 0,
                Region: { Status: "observed", Current: not null } region } live ||
            !SameRouteWait(KeyOf(shown), live) ||
            region.People.Count(person => person.Id == id) != 1 ||
            _lastObservedMap?.PeopleLinks?.Any(link => link.Id == id) != true)
            return;

        GoToWorld(WorldPage.People, focus: false, atlasReturnFocus: entry);
        if (_worldPage != WorldPage.People || _worldRoster?.Inspect(id, focus: true) != true)
        {
            GoToWorld(WorldPage.Atlas, focus: true);
        }
    }

    private AtlasBrowseReturn? RememberAtlasScroll(Button? returnFocus)
    {
        if (_originalWorld || (_worldScroll.ScrollVertical <= 0 && returnFocus is null) || _worldAtlas is not { } atlas ||
            !atlas.IsVisibleInTree() || _shown is not { Ended: false, RequestId: >= 0, DecisionId: { } decision } shown ||
            NextBridge.Latest is not { Ended: false } live || live.SessionId != shown.SessionId ||
            live.DecisionId != decision)
            return null;
        return new(atlas, shown.SessionId, decision, GetWindow().Size, _worldScroll.ScrollVertical, returnFocus);
    }

    private async Task RestoreAtlasScrollAsync(AtlasBrowseReturn saved, long navigation, Control? restoredFocus)
    {
        // The shared scroll container must first size its newly visible atlas.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_closing || _transitioning || ReadingHistory || EditingPalette ||
            _worldNavigationVersion != navigation || _worldPage != WorldPage.Atlas ||
            !ReferenceEquals(FocusOwner, restoredFocus) ||
            !ReferenceEquals(_worldAtlas, saved.Atlas) || !saved.Atlas.IsVisibleInTree() ||
            GetWindow().Size != saved.Window || _worldScroll.ScrollVertical != 0 ||
            NextBridge.Latest is not { Ended: false } live || live.SessionId != saved.Session ||
            live.DecisionId != saved.Decision)
            return;
        _worldScroll.ScrollVertical = saved.Scroll;
    }

    private void GoToWorld(WorldPage page, bool focus, Button? atlasReturnFocus = null,
        ReadingReturn? fromReading = null)
    {
        if (page != WorldPage.Reading && (OpeningWait || ReadingHistory || EditingPalette ||
            _transitioning || _closing || _shown is not { Ended: false })) return;
        var trace = _traceProjection && page == WorldPage.Atlas && _shown is { TimeoutMs: > 0 }
            ? new ProjectionTrace() : null;
        var previous = _worldPage;
        var browse = previous == WorldPage.People && page == WorldPage.Atlas ? _atlasBrowseReturn : null;
        if (previous != page)
        {
            _worldNavigationVersion++;
            _fromReading = page == WorldPage.People && previous == WorldPage.Reading ? fromReading : null;
            _atlasBrowseReturn = previous == WorldPage.Atlas && page == WorldPage.People
                ? RememberAtlasScroll(atlasReturnFocus) : null;
        }
        if (previous == WorldPage.Atlas && page != WorldPage.Atlas && _exitIntent is not null)
            ClearExitInspection();
        if (previous != page)
            _peopleFromScroll = page == WorldPage.People && previous == WorldPage.Reading && _scroll is { Visible: true };
        _worldPage = page;
        if (Exploring && _scroll is { Visible: true }) SyncScrollView();
        trace?.Mark("leave");
        if (Exploring)
        {
            if (_originalWorld) PrepareOriginalWorld(_shown!.SessionId);
            else PresentObservedWorld(_shown!, trace);
            trace?.Mark("observe");
            _worldHeading.Text = page == WorldPage.Atlas ? "区域图志" : "人物手记";
            _worldBack.Text = _peopleFromScroll ? "返回绘卷" :
                page == WorldPage.People && _fromReading == null ? "返回地图" : "返回阅读";
            _worldPeople.Visible = page == WorldPage.Atlas;
            _worldStatus.Text = _originalWorld ? "原创联验样例 · 仅查看；不代表游戏当前地点或人物。"
                : WorldPageStatus(_shown!);
            if (previous != page) _worldScroll.ScrollVertical = 0;
        }
        trace?.Mark("heading");
        if (_worldAtlas is not null) _worldAtlas.Visible = page == WorldPage.Atlas;
        if (_worldRoster is not null) _worldRoster.Visible = page == WorldPage.People;
        trace?.Mark("visibility");
        UpdateDepartureControl();
        UpdateTargetAction();
        Array.Clear(_pressedChoices);
        trace?.Mark("actions");
        ApplyModernCanvas();
        trace?.Mark("canvas");
        RefreshWorldFallback();
        RenderChoices();
        RenderInput();
        trace?.Mark("input");
        trace?.Report(_shown!.Revision, "ATLAS");
        if (!focus) return;
        if (page == WorldPage.Reading)
        {
            SyncScrollView();
            if (previous != WorldPage.Reading && _scroll is { Visible: false } pageView &&
                _boundScroll == null && !_closing && _presentationFailure == null &&
                _shown is { Ended: false, Error: null, FunctionName: "COM400", TimeoutMs: > 0 } shown &&
                NextBridge.Latest is { Ended: false, Error: null, RequestId: >= 0 } latest &&
                SameRouteWait(KeyOf(shown), latest) && pageView.ResumeTimedPage(latest)) return;
            if (_scroll is not { Visible: true }) _worldOpen.GrabFocus();
        }
        else if (previous == WorldPage.People && page == WorldPage.Atlas)
        {
            if (browse is { ReturnFocus: { } entry } && ReferenceEquals(_worldAtlas, browse.Atlas) &&
                NextBridge.Latest is { Ended: false } live && live.SessionId == browse.Session &&
                live.DecisionId == browse.Decision && GodotObject.IsInstanceValid(entry) &&
                entry.IsVisibleInTree() && !entry.Disabled)
                entry.GrabFocus();
            else _worldPeople.GrabFocus();
            // Never scroll a newly focused route or person out of view when
            // the old bookmark becomes applicable two frames later.
            if (browse != null) _ = RestoreAtlasScrollAsync(browse, _worldNavigationVersion, FocusOwner);
        }
        else if (_worldFallback.IsVisibleInTree()) _worldFallbackNative.GrabFocus();
        else _worldHeading.GrabFocus();
    }
}
