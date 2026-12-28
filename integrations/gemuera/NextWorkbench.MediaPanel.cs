#nullable enable
using System;
using System.Collections.Generic;
using Godot;

public partial class NextWorkbench
{
    private Window? _mediaPanel;
    private Action? _cancelMediaPicker;
    private bool MediaPanelOpen => _mediaPanel is { Visible: true };

    private void BuildMediaPanel(HBoxContainer readingTools)
    {
        if (!MediaEnabled) return;
        var open = new Button { Name = "MediaOpen", Text = "美术", TooltipText = "场景背景与角色立绘" };
        readingTools.AddChild(open);

        // Own a separate focus scope, not a second appearance preview or a paused scene tree.
        var window = _mediaPanel = new Window
        {
            Name = "MediaPanel", Title = "本机美术 · 不暂停游戏", Visible = false,
            Transient = true, Exclusive = true, Unresizable = true, Theme = _readingTheme
        };
        AddChild(window);
        var panel = new PanelContainer();
        window.AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        panel.AddChild(column);

        static Label Line(Control parent)
        {
            var label = new Label
            {
                ClipText = true, MaxLinesVisible = 1, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass
            };
            parent.AddChild(label);
            return label;
        }

        HBoxContainer Row()
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            column.AddChild(row);
            return row;
        }

        static Button ActionButton(HBoxContainer row, string name, string text)
        {
            var button = new Button { Name = name, Text = text };
            row.AddChild(button);
            return button;
        }

        var header = Row();
        var scene = Line(header);
        var music = new Label();
        header.AddChild(music);
        var musicMode = new OptionButton { Name = "SceneBgmMode", AccessibilityName = "选择当前地点配乐情景" };
        musicMode.AddItem("按时段");
        musicMode.AddItem("热闹");
        musicMode.AddItem("紧张");
        musicMode.Visible = SceneMusicAvailable;
        header.AddChild(musicMode);
        var background = Line(column);
        var search = Row();
        var filter = new LineEdit
        {
            Name = "MediaSearch", PlaceholderText = "搜索预设背景", ClearButtonEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, AccessibilityName = "按名称筛选预设背景"
        };
        search.AddChild(filter);
        var apply = ActionButton(search, "MediaApply", "使用预设");
        var presets = new ItemList
        {
            Name = "MediaPresets", AccessibilityName = "预设背景", MaxColumns = 1, AutoHeight = false,
            SizeFlagsVertical = SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        var browser = Row();
        browser.SizeFlagsVertical = SizeFlags.ExpandFill;
        presets.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        browser.AddChild(presets);
        var preview = new TextureRect
        {
            Name = "MediaPreview", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(204, 92)
        };
        browser.AddChild(preview);
        var target = new TextureRect
        {
            Name = "MediaPreviewActor", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore
        };
        preview.AddChild(target);
        target.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ImageTexture? thumbnail = null;
        void Preview(int index = -1)
        {
            var old = thumbnail;
            thumbnail = null;
            if ((uint)index < (uint)_mediaChoices.Count)
            {
                var choice = _mediaChoices[index];
                var file = "scenes/thumbs/" + System.IO.Path.GetFileName(choice.File);
                thumbnail = choice.External ? LoadMediaPicture(choice) :
                    LoadMediaPicture(new MediaPicture(file, choice.Label)) ?? LoadMediaPicture(choice);
            }
            preview.Texture = thumbnail ?? _mediaBackground?.Texture;
            target.Texture = _mediaPortrait?.Texture;
            old?.Dispose();
        }
        var actions = Row();
        var choose = ActionButton(actions, "MediaChoose", "选择本机图片…");
        choose.TooltipText = "PNG、JPG 或 WebP · 仅用于当前场景";
        var resetBackground = ActionButton(actions, "MediaResetBackground", "恢复场景背景");
        var portrait = Line(column);
        var versions = Row();
        var previous = ActionButton(versions, "MediaPrevious", "上一版");
        var next = ActionButton(versions, "MediaNext", "下一版");
        var resetPortrait = ActionButton(versions, "MediaResetPortrait", "恢复默认立绘");
        var footer = Row();
        var status = Line(footer);
        status.Name = "MediaEditStatus";
        var close = ActionButton(footer, "MediaClose", "返回游戏");

        var matches = new List<int>();
        void FilterPresets(string query)
        {
            Preview();
            presets.Clear();
            matches.Clear();
            apply.Disabled = true;
            query = query.Trim();
            for (int i = 0; i < MediaBackgroundCount; i++)
            {
                string name = MediaBackgroundName(i);
                if (!name.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                presets.AddItem(name);
                matches.Add(i);
            }
            apply.Text = matches.Count == 0 ? "无匹配预设" : $"使用预设 ({matches.Count})";
        }

        // Bind actions to the context the user saw. A timed wait can finish even while
        // the image picker owns focus. Once invalidated, do not silently retarget the panel.
        (Guid? Session, long? Epoch, long? Load) context = default;
        string sceneKey = "", actorKey = "";
        bool picking = false, stale = false;
        var watch = new Godot.Timer { WaitTime = 0.2 };
        window.AddChild(watch);
        bool ContextChanged() => _transitioning || !MediaEnabled ||
            context != (_shown?.SessionId, _shown?.ContentEpoch, _shown?.LoadEpoch) ||
            sceneKey != MediaSceneKey || actorKey != MediaActorKey;

        void RefreshControls()
        {
            bool locked = picking || stale;
            bool noScene = locked || sceneKey.Length == 0;
            bool noActor = locked || actorKey.Length == 0 || MediaPortraitCount == 0;
            choose.Disabled = resetBackground.Disabled = noScene;
            apply.Disabled = noScene || presets.GetSelectedItems().Length == 0;
            previous.Disabled = next.Disabled = noActor || MediaPortraitCount < 2;
            resetPortrait.Disabled = noActor;
            close.Disabled = picking;
            musicMode.Disabled = noScene || _sceneMusic?.Stream is null;
        }

        void RefreshLabels(string message)
        {
            scene.Text = scene.TooltipText = $"场景 · {MediaSceneLabel}";
            music.Text = $"BGM · {MediaMusicLabel}";
            musicMode.Select(_sceneMusicMode);
            background.Text = background.TooltipText = $"背景 · {MediaBackgroundLabel}";
            portrait.Text = portrait.TooltipText = actorKey.Length == 0 || MediaPortraitCount == 0
                ? "立绘 · 暂无可用角色立绘"
                : $"{MediaActorLabel} · {MediaPortraitLabel}（共 {MediaPortraitCount} 版）";
            status.Text = status.TooltipText = message;
            RefreshControls();
        }

        bool CanEdit()
        {
            if (!MediaPanelOpen || _closing || stale) return false;
            if (!ContextChanged()) return !picking && !_privacy;
            stale = true;
            Preview();
            preview.Texture = target.Texture = null;
            watch.Stop();
            status.Text = status.TooltipText = "场景或角色已变化，请重新打开面板。";
            RefreshControls();
            return false;
        }

        void Change(Button source, Func<string> operation)
        {
            if (source.Disabled || !CanEdit()) return;
            string error = operation();
            Preview();
            RefreshLabels(error.Length == 0 ? "已更新 · 仅本机生效" : error);
        }

        musicMode.ItemSelected += index =>
        {
            if (CanEdit()) RefreshLabels(SelectSceneMusic((int)index)
                ? "配乐仅对当前地点生效。" : "无法读取所选配乐，已保留原曲。");
        };
        filter.TextChanged += FilterPresets;
        presets.ItemSelected += selected =>
        {
            RefreshControls();
            if ((ulong)selected < (ulong)matches.Count && CanEdit()) Preview(matches[(int)selected]);
        };
        apply.Pressed += () =>
        {
            if (presets.GetSelectedItems() is [var index] && index >= 0 && index < matches.Count)
                Change(apply, () => MediaSelectBackground(matches[index]));
        };
        resetBackground.Pressed += () => Change(resetBackground, () => MediaReset("background"));
        previous.Pressed += () => Change(previous, () => MediaCyclePortrait(-1));
        next.Pressed += () => Change(next, () => MediaCyclePortrait(1));
        resetPortrait.Pressed += () => Change(resetPortrait, () => MediaReset("portrait"));
        watch.Timeout += () => CanEdit();

        choose.Pressed += () =>
        {
            if (choose.Disabled || !CanEdit()) return;
            // Keep the chooser under the same window guard as the art panel.
            // A separate instance binds signals to this opening only.
            var picker = new FileDialog
            {
                Name = "MediaPicturePicker", Title = "选择当前场景的背景",
                Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = false,
                FileMode = FileDialog.FileModeEnum.OpenFile,
                Filters = ["*.png,*.jpg,*.jpeg,*.webp ; 背景图片"]
            };
            bool finished = false;
            void Finish(string? path)
            {
                if (finished) return;
                finished = true;
                _cancelMediaPicker = null;
                picking = false;
                picker.Hide();
                picker.QueueFree();
                if (!IsInsideTree() || _closing || !MediaPanelOpen) return;
                RefreshControls();
                if (path != null && CanEdit()) Change(choose, () => MediaChooseFile(path, false));
                (choose.Disabled ? close : choose).GrabFocus();
            }
            picking = true;
            RefreshControls();
            _cancelMediaPicker = () => Finish(null);
            picker.Canceled += _cancelMediaPicker;
            picker.FileSelected += Finish;
            window.AddChild(picker);
            picker.PopupCenteredRatio(.8f);
        };

        void Close()
        {
            if (!picking && MediaPanelOpen) window.Hide();
        }
        close.Pressed += Close;
        window.CloseRequested += Close;
        window.WindowInput += input =>
        {
            if (!IsReadingPanelCancel(input) || input.IsEcho() || picking) return;
            if (filter.HasFocus() && filter.HasImeText()) filter.CancelIme();
            else Close();
        };
        window.VisibilityChanged += () =>
        {
            if (_closing || !IsInsideTree()) return;
            Array.Clear(_pressedChoices);
            SyncInlinePlaceStrip();
            RefreshPaletteInput(); // SyncPanelInput, RenderChoices and RenderInput on both edges.
            if (MediaPanelOpen) watch.Start();
            else
            {
                _cancelMediaPicker?.Invoke();
                watch.Stop();
                Preview();
                preview.Texture = target.Texture = null;
                if (open.IsVisibleInTree()) open.GrabFocus();
            }
        };
        open.Pressed += _showArt = () =>
        {
            if (!MediaEnabled || MediaPanelOpen || picking || EditingPalette || ReadingHistory || _transitioning || _closing) return;
            context = (_shown?.SessionId, _shown?.ContentEpoch, _shown?.LoadEpoch);
            sceneKey = MediaSceneKey;
            actorKey = MediaActorKey;
            stale = false;
            var p = CurrentPalette;
            panel.AddThemeStyleboxOverride("panel", Surface(p.Rail, 18, 14));
            scene.AddThemeColorOverride("font_color", RailAccent(p));
            status.AddThemeColorOverride("font_color", p.Muted);
            presets.AddThemeStyleboxOverride("panel", Surface(p.Button, 8, 4));
            presets.AddThemeStyleboxOverride("selected", Surface(p.Pressed));
            presets.AddThemeStyleboxOverride("selected_focus", Surface(p.Pressed));
            presets.AddThemeColorOverride("font_color", p.Text);
            presets.AddThemeColorOverride("font_selected_color", p.Text);
            filter.Text = "";
            FilterPresets("");
            RefreshLabels(sceneKey.Length == 0 ? "暂无可绑定场景" : "更改即时生效 · 不暂停游戏");
            window.PopupCentered(new Vector2I(594, 464));
            (choose.Disabled ? close : choose).GrabFocus();
        };
    }
}
