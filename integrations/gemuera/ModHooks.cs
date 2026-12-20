#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    // A callback is for one displayed observation. Empty result means applied (image) or queued
    // (player input), never proof that a native option changed. Re-read the view after each click.
    private sealed record ModAction(string Label, Func<string> Run);
    private sealed record ModView(string Status, string Hint, ImmutableArray<ModAction> Actions);
    private ModMount? _mountedMods;
    private readonly Dictionary<string, ModManifest> _modScenes = new(StringComparer.Ordinal);
    private (Guid Session, long Epoch, string Scene, MediaLight Light) _modScene;
    private MediaPicture? _modPicture;
    private string _modSceneError = "";

    private ModMount InitMods()
    {
        if (_mountedMods is not null) return _mountedMods;
        _mountedMods = ModMount.Load(path => MediaImageHeader(
            ReadBackdropFile(path, BackdropWorkingSet.MaxFileBytes), Path.GetExtension(path), out _, out _));
        if (_mountedMods.Ordered.Any(m => m.Target is not null))
        {
            var timer = new Godot.Timer { WaitTime = 0.25, Autostart = true };
            timer.Timeout += SyncModScene;
            AddChild(timer);
        }
        return _mountedMods;
    }

    private ModView DescribeMod(ModManifest mod)
    {
        if (_mountedMods is null || !_mountedMods.Ordered.Contains(mod)) return new("底包不可用", "请检查清单和依赖。", []);
        if (mod.Official && mod.Id == ModManifest.SafeSave)
        {
            if (!EmueraThread.instance.NextHasCheckpointProfile) return new("不可用", "宿主未启用等待点存档。", []);
            var observedSave = NextBridge.Observe();
            bool ready = _checkpointAction is null && !_transitioning && !_closing && ScrollReady() &&
                ModPresetRules.CanOpenSave(_shown, observedSave);
            return ready ? new("可打开", "在宿主存读档页选择手动槽，覆盖仍需确认。不能恢复的节点将拒绝保存。", [])
                : new("等待安全点", "需由玩家控制的非计时等待，且没有存读档操作在进行。", []);
        }
        if (mod.Target is not null) return ModBackground(mod);
        if (mod.Official && mod.Id == ModMagic.Id)
        {
            if (NextBridge.Observe() is not { } wait || !ModNativeAdapter.SameWait(_shown, wait) ||
                ModHost.Display(wait) is not { } panel) return new("等待安全点", "请在原生行动或商店主菜单打开。", []);
            if (panel.Metrics.Any(m => m.Owner == mod.Id && m.Id == "mp"))
                return new("已启用", "Next 双术 · 先购书再学习；习得与护盾随当前存档保存。", []);
            return panel.Commands.Any(c => c.Owner == mod.Id && c.Id == "enable")
                ? new("未启用", "独立于魔法 233。仅当前档启用，启用后请另存新槽。", [])
                : new("不可用", "宿主未注册此规则或本局写入已熔断。", []);
        }
        if (mod.TablePath is not null && _mountedMods.Table(mod) is { } table)
            return new("已加载", $"只读数据表 · {table.Keys.Count()} 行", []);
        var observed = NextBridge.Observe();
        if (observed is null || !ModNativeAdapter.SameWait(_shown, observed))
            return new("状态未验证", "等待当前游戏画面。", []);
        if (mod.Official && mod.Capabilities is ["native.option", "native.legacy"] &&
            ModHost.Display(observed)?.Metrics.FirstOrDefault(m => m.Owner == mod.Id && m.Id == "enabled") is { } setting)
            return new(setting.Value == 1 ? "已启用" : "未启用", "旧版等效 · " + setting.Label + "。启用后此档依赖对应模块和底包。", []);
        var reading = ModNativeAdapter.Read(mod, observed);
        if (reading.Steps.IsEmpty) return new(reading.Status, reading.Hint, []);
        var actions = ImmutableArray.CreateBuilder<ModAction>();
        foreach (var step in reading.Steps)
        {
            if (ShownModChoice(observed, step.Choice) is null) continue;
            actions.Add(new(step.Label, () =>
            {
                if (ShownModChoice(observed, step.Choice) is not { } displayed) return "画面或输入权已变化，请刷新。";
                var shown = _shown!;
                DispatchScroll(shown, displayed, confirmation: ScrollView.IsNativeConfirmation(shown));
                return _submittedRevision == observed.Revision ? "" : "原生输入未受理，请刷新。";
            }));
        }
        return new(reading.Status, actions.Count == 0 ? reading.Hint + " 当前无玩家输入权或按钮已失效。" : reading.Hint,
            actions.ToImmutable());
    }

    private NativeChoice? ShownModChoice(NativeFrame observed, NativeChoice choice)
    {
        var now = NextBridge.Observe();
        if (now is not { InputControl: { Owner: "player", Permit: null, Pending: false }, DecisionId.Length: > 0 } ||
            now.InputControl != observed.InputControl || !ModNativeAdapter.SameWait(observed, now) ||
            _scroll is not { Menu: true } || _shown is not { ButtonSurface: null } shown || now.ButtonSurface != null ||
            !ScrollReady() || !ScrollOptionAllowed(now, choice) || !_scroll.ModChoiceReady(shown) ||
            !NativeDecision.Allows(now, now.DecisionId, choice.Value)) return null;
        return ModNativeAdapter.BindDisplayed(_shown, now, choice);
    }

    private sealed partial class ScrollView
    {
        internal bool ModChoiceReady(NativeFrame shown) => ReferenceEquals(_frame, shown) && _submittedChoice is null &&
            (!IsNativeConfirmation(shown) || ReferenceEquals(_question, shown));
    }

    // RefreshMedia owns scene changes and preference restoration. Only reapply an explicit selection
    // for this exact scene. A later manual/agent selection supersedes it, even in the same wait.
    private void SyncModScene()
    {
        if (_closing || _transitioning || !MediaEnabled || _mediaBackground is null) return;
        var current = (_mediaSession, _mediaEpoch, MediaSceneKey, _mediaLight);
        if (_modScene == current)
        {
            if (_modPicture is not null && !ReferenceEquals(_modPicture, _mediaBackdropChoice))
            {
                _modScenes.Remove(MediaSceneKey);
                _modPicture = null;
            }
            return;
        }
        if (_modScene.Session != _mediaSession || _modScene.Epoch != _mediaEpoch) _modScenes.Clear();
        _modScene = current;
        _modPicture = null;
        _modSceneError = "";
        if (_modScenes.TryGetValue(MediaSceneKey, out var mod))
        {
            _modSceneError = ShowModPicture(mod);
            if (_modSceneError.Length != 0) _modScenes.Remove(MediaSceneKey);
        }
    }

    private bool ModSceneReady(ModManifest mod) => !_closing && !_transitioning && MediaEnabled &&
        _mediaBackground is not null && MediaSceneKey.Length != 0 && _mediaSession != Guid.Empty &&
        _shown is { Ended: false, Error: null } frame && frame.SessionId == _mediaSession &&
        frame.ContentEpoch == _mediaEpoch && mod.Target == (MediaSceneKey == "title" ? "title" : "default");

    private ModView ModBackground(ModManifest mod)
    {
        SyncModScene();
        if (!ModSceneReady(mod)) return new("当前不可用", mod.Target == "title" ? "仅适用标题背景。" : "请进入已识别的游戏场景。", []);
        var scene = _modScene;
        var prior = _mediaBackdropChoice;
        bool active = _modPicture is not null && _modScenes.GetValueOrDefault(MediaSceneKey) == mod;
        string Toggle()
        {
            SyncModScene();
            if (!ModSceneReady(mod) || scene != _modScene || !ReferenceEquals(prior, _mediaBackdropChoice))
                return "场景或背景已变化，请刷新。";
            if (!active) return _modSceneError = ShowModPicture(mod);
            string error = ApplyMediaDefault(false, usePreference: true);
            if (error.Length != 0) return error;
            _modPicture = null;
            _modScenes.Remove(MediaSceneKey);
            SyncInlinePlaceStrip();
            return _modSceneError = "";
        }
        return new(active ? "本场景已应用" : "未应用", _modSceneError.Length == 0 ? "仅本场景，不写入偏好。" : _modSceneError,
            [new ModAction(active ? "恢复原背景" : "应用到当前场景", Toggle)]);
    }

    private string ShowModPicture(ModManifest mod)
    {
        if (!ModSceneReady(mod) || _mountedMods?.ImagePath(mod) is not { } path) return "背景或场景不可用。";
        var picture = new MediaPicture(path, mod.Name, External: true);
        if (LoadMediaPicture(picture) is not { } texture) return "静态背景读取或解码失败，未替换当前背景。";
        string error = PresentMedia(false, picture, texture, reset: false, save: false);
        if (error.Length != 0) return error;
        _modScenes[MediaSceneKey] = mod;
        _modPicture = picture;
        SyncInlinePlaceStrip();
        return "";
    }
}
