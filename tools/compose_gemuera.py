#!/usr/bin/env python3
"""Compose an exact upstream checkout with the original, reviewable Next overlay.

Only managed build files are written. Re-running is idempotent; edited managed
files are not overwritten. This is not a game/mod importer.
"""
from __future__ import annotations
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import struct
import zlib

try:
    from .kojo_regex_overlay import REGEX_PATH, patch_regex
except ImportError:
    from kojo_regex_overlay import REGEX_PATH, patch_regex

PIN = "ff3ce7e090f33c8f935878765e345e9cf1b8904c"
THREAD = "Scripts/EmueraThread.cs"
PRINT_INSTRUCTIONS = "Scripts/Emuera/GameProc/Function/Instraction.Child.cs"
PRINT = "Scripts/Emuera/GameView/EmueraConsole.Print.cs"
DISPLAY_LINE = "Scripts/Emuera/GameView/ConsoleDisplayLine.cs"
DISPLAY_BUTTON = "Scripts/Emuera/GameView/ConsoleButtonString.cs"
DISPLAY_IMAGE = "Scripts/Emuera/GameView/ConsoleImagePart.cs"
DISPLAY_SHAPE = "Scripts/Emuera/GameView/ConsoleShapePart.cs"
DISPLAY_BOX = "Scripts/Emuera/GameView/ConsoleDivPart.cs"
HOST = "Scripts/EmueraMain.cs"
LAUNCHER = "Scripts/FirstWindow.cs"
SURFACE = "Scripts/EmueraContent.cs"
CANVAS = "Scripts/EmueraContent.Canvas.cs"
ENGINE_UI = "Scripts/GenericUtils.cs"
CONTENT = "Scripts/Emuera/Content/AppContents.cs"
VARIABLE = "Scripts/Emuera/GameData/Variable/VariableToken.cs"
SAVE = "Scripts/Emuera/GameData/Variable/VariableEvaluator.cs"
UTILS = "Scripts/uEmuera/Utils.cs"
READER = "Scripts/Emuera/Sub/EraStreamReader.cs"
STATE = "Scripts/Emuera/GameProc/Process.State.cs"
CALLED = "Scripts/Emuera/GameProc/Process.CalledFunction.cs"
BUTTON = "Scripts/Emuera/GameView/ConsoleButtonString.cs"
SCRIPT = "Scripts/Emuera/GameProc/Process.ScriptProc.cs"
SYSTEM_PROC = "Scripts/Emuera/GameProc/Process.SystemProc.cs"
BUFFER = "Scripts/Emuera/GameView/PrintStringBuffer.cs"
PART = "Scripts/Emuera/GameView/AConsoleDisplayPart.cs"
STYLED = "Scripts/Emuera/GameView/ConsoleStyledString.cs"
CONTEXT = "Scripts/Emuera/GameProc/ExecutionContext.cs"
MANIFEST = ".next-overlay.json"


def replace_once(text: str, old: str, new: str) -> str:
    if text.count(old) != 1:
        raise ValueError(f"Upstream hook must match exactly once: {old[:100]!r}")
    return text.replace(old, new, 1)


def replace_between(text: str, start: str, end: str, replacement: str) -> str:
    if text.count(start) != 1 or text.count(end) != 1:
        raise ValueError("Native method boundary is not unique.")
    a, b = text.index(start), text.index(end)
    if b <= a:
        raise ValueError("Native method boundaries are reversed.")
    return text[:a] + replacement + text[b:]


def patch_thread(text: str) -> str:
    text = replace_once(text, "public class EmueraThread", "public partial class EmueraThread")
    text = replace_once(text, "sealed class PendingInput", "sealed partial class PendingInput")
    text = replace_once(text, "if (pendingInput == null)", "if (pendingInput == null && NextPlayerMaySubmit())")
    text = replace_once(text, "pendingInput = new PendingInput(c, skip, mouseButton, from_button);",
        "pendingInput = new PendingInput(c, skip, mouseButton, from_button);\n                NextBindPlayerInput(pendingInput);")
    text = replace_once(text, "void Work()\n\t{", """void Work()
\t{
        System.Exception nextError = null;
        try { EraTW.Next.GEmuera.NextBridge.Begin(); WorkCore(); }
        catch (System.Exception error) when (EraTW.Next.GEmuera.NextBridge.Enabled)
        { nextError = error; }
        finally
        {
            try { EraTW.Next.GEmuera.NextBridge.End(nextError); }
            finally { NextFinishCheckpoint(false); NextCancelAgent(); NextCancelMod(); }
        }
\t}

    void WorkCore()
\t{""")
    start = "MinorShift.Emuera.Program.Main(new string[0] { });"
    text = replace_once(text, start, "var nextFixtureInputs = NextCheckFixtureBeforeStart(effectiveDebug);\n\t\t"
        + start + "\n        NextCheckFixtureAfterStart(nextFixtureInputs);")
    # Mailbox initialization MUST precede the first advertised input request.
    marker = "ClearPendingInput();\n\t\tvar console = MinorShift.Emuera.GlobalStatic.Console;"
    text = replace_once(text, marker, marker +
        "\n        NextBeginCheckpointSession();\n        EraTW.Next.GEmuera.ModHost.After(EraTW.Next.GEmuera.ModPoint.Startup, \"session\");\n        NextStartKojo();\n        EraTW.Next.GEmuera.NextBridge.Publish(console, true);")
    marker = "while(running)\n\t\t{\n\t\t\tskipflag = false;"
    text = replace_once(text, marker, marker + "\n            NextServiceCheckpoint(console);\n            NextServiceAgent(console); NextServiceMod(console);\n            NextObserveCheckpointWait(console);")
    text = replace_once(text, "if(console.IsWaitingInput)",
        "if(console.IsWaitingInput && NextInputMatches(nextInput, console))")
    marker = "\t\t\t\t\tint resultMouseButton = originalMouseButton;"
    text = replace_once(text, marker,
        "\t\t\t\t\tif (NextConsumePrimitive(nextInput, console) || NextConsumeKojo(nextInput))\n"
        "\t\t\t\t\t{\n\t\t\t\t\t\tconsumed = true;\n\t\t\t\t\t\tcontinue;\n\t\t\t\t\t}\n" + marker)
    marker = '\t\t\t\t\tGodot.GD.PrintErr("[EmueraThread] Timer.Update failed: " + ex);\n\t\t\t\t}'
    text = replace_once(text, marker, marker + "\n                NextObserveCheckpointWait(console);"
        "\n                EraTW.Next.GEmuera.NextBridge.Publish(console);")
    marker = "inputEvent.Reset();\n\t\t\t\tnextInput = TakePendingInput();\n\t\t\t\tif (nextInput != null)\n\t\t\t\t\tbreak;"
    text = replace_once(text, marker, marker + "\n                NextServiceCheckpoint(console);\n                NextServiceAgent(console); NextServiceMod(console);")
    # Publish the resulting revision while the old envelope still owns the
    # mailbox. Releasing first permits a late duplicate of the old frame.
    text = replace_once(text, "void CompletePendingInput(PendingInput completedInput)",
        "void CompletePendingInput(PendingInput completedInput, string outcome)")
    text = replace_once(text,
        "void CompletePendingInput(PendingInput completedInput, string outcome)\n\t{",
        "void CompletePendingInput(PendingInput completedInput, string outcome)\n\t{\n"
        "        NextCompleteInput(completedInput, outcome);\n"
        "        EraTW.Next.GEmuera.NextBridge.Publish(MinorShift.Emuera.GlobalStatic.Console, true);")
    text = replace_once(text, "\t\t\t\t\tCompletePendingInput(nextInput);",
        '\t\t\t\t\tCompletePendingInput(nextInput, consumed ? "handled" : "handler-failed");')
    text = replace_once(text, "\t\t\t\tCompletePendingInput(nextInput);",
        '\t\t\t\tCompletePendingInput(nextInput, "stale-before-consumption");')
    # Never hold lifecycleGate while joining: a running timer/input publisher
    # may need SignalInputEvent(), which acquires that very gate.
    text = replace_between(text, "\tpublic void End()\n", "\n\t/// <summary>\n\t/// Lifecycle state",
        """\tpublic void End()
\t{
        Thread stoppingWorker;
        lock (lifecycleGate)
        {
            if (!running && thread == null) return;
            running = false;
            inputEvent?.Set();
            stoppingWorker = thread;
        }
        if (stoppingWorker != null)
            LegacyThreadQuiescence.WaitForStopOrThrow(stoppingWorker,
                TimeSpan.FromMilliseconds(StopJoinTimeoutMilliseconds), "ending the legacy session");
        lock (lifecycleGate)
        {
            // A new worker may start only after the old one exited. Do not
            // release its event if another owner started it in the meantime.
            if (ReferenceEquals(thread, stoppingWorker))
                ReleaseStoppedWorkerResourcesLocked();
        }
\t}
""")
    return text


def session_host(text: str) -> str:
    """Retain the pinned session lifecycle. No console, overlays, or UI event sink."""
    for statement in ("RuntimeDiagnosticsPanel.AttachFloatingTo(this);",
                      "EmueraDebugDialogPanel.AttachTo(this);", "CreateStartupOverlay();",
                      "ResolutionHelper.Apply();", "HideStartupOverlay();"):
        text = replace_once(text, statement, "")
    text = replace_between(text, "\t\t// Sprite debug viewer", '\t\tUpdateStartupStatus("Starting game...");', "")
    text = replace_once(text, "ApplyLauncherDebugSettings();",
                        "ApplyLauncherDebugSettings();\n\t\tdebugShowWindowOverride = false;")
    return replace_once(text, "if (startupStatusLabel != null)\n\t\t\tstartupStatusLabel.Text = status;",
                        "NextStartupStatus = status;")


def game_audio(text: str) -> str:
    """Reuse the pinned host's audio code, including channel notification semantics.

    Extract only the nonvisual sound service into a Node. The old console cannot
    be used as a sound player, even if its viewport is invisible.
    """
    def section(begin: str, end: str) -> str:
        if text.count(begin) != 1 or text.count(end) != 1 or text.index(end) <= text.index(begin):
            raise ValueError("Upstream audio service boundaries changed")
        return text[text.index(begin):text.index(end)]

    fields = section("\tAudioStreamPlayer bgmPlayer;", "\t// Rendered line indexes.")
    reset = section("\tvoid ClearSessionAudioState()", "\tvoid ClearHtmlIslandControls()")
    play = section("\tpublic void PlaySoundFile(string path, bool loop, int channel)", "\t// Drop unused CBG nodes")
    play = replace_once(play, "StopContentInertia();", "")
    play = replace_once(play, "bgmPlayer = new AudioStreamPlayer();",
                        "bgmPlayer = new AudioStreamPlayer { Bus = EraTW.Next.GEmuera.PresentationBuses.Music };")
    play = replace_once(play, "ResourceLoader.LoadThreadedRequest(resolved);",
                        "ResourceLoader.LoadThreadedRequest(resolved, cacheMode: ResourceLoader.CacheMode.Ignore);")
    publish = section("\tvoid PublishAudioPlaybackPositions()", "\t// Continue pointer tracking outside")
    return ("using System;\nusing System.Collections.Generic;\nusing Godot;\nusing MinorShift.Emuera;\n"
            "internal sealed partial class ModernGameAudio : Node\n{\n"
            + fields + reset + play + publish + "}\n")


def route_audio(text: str) -> str:
    for method in ("PlaySoundFile", "StopSounds", "PlayBgmFile", "StopBgm", "SetSoundVolume",
                   "SetBgmVolume", "PauseSoundChannel", "StopSoundChannel", "SetSoundChannelSpeed",
                   "PauseBgm", "SetBgmSpeed"):
        site = "EmueraContent.instance?." + method + "("
        if site not in text:
            raise ValueError("Upstream audio dispatch changed: " + method)
        text = text.replace(site, "ModernGameAudio.Current?." + method + "(")
    return text


def patch_surface(text: str) -> str:
    marker = ("void OnButtonPressed(string input, long generation, bool skip = false, int mouseVk = 0x01)\n"
              "\t{\n\t\tRememberCurrentContentScroll();")
    return replace_once(text, marker, marker +
        "\n        if (NextTrySubmitButton(input, generation, skip, mouseVk)) return;")


def patch_button(text: str) -> str:
    # The old renderer still needs separate laid-out buttons. Propagate an
    # opaque, in-process marker only along actual visual splits.
    property_anchor = "\t\tpublic Int64 Generation { get; private set; }"
    text = replace_once(text, property_anchor, property_anchor +
                        "\n\t\tinternal object NextFragmentGroup { get; private set; }")
    split_anchor = "\t\t\tret.Generation = this.Generation;"
    return replace_once(text, split_anchor, split_anchor +
                        "\n\t\t\tif (ret.IsButton && EraTW.Next.GEmuera.NextBridge.Enabled)" +
                        "\n\t\t\t\tret.NextFragmentGroup = this.NextFragmentGroup ??= new object();")


def patch_print_waits(text: str) -> str:
    # Capture the original request only after the native output path returns.
    # For PRINT_DATA, retain the actual draw before JumpTo replaces CurrentLine.
    output = "\t\t\t\t\texm.OutputToConsole(str, func.Function, isLineEnd);"
    text = replace_once(text, "\t\t\t\telse\n" + output,
        "\t\t\t\telse\n\t\t\t\t{\n" + output +
        "\n\t\t\t\t\tif (isLineEnd && func.Function.IsWaitInput() && !func.Function.IsPrintSingle())"
        "\n\t\t\t\t\t\texm.Console.NextMarkAtomicPrint(func);\n\t\t\t\t}")
    data = "\t\t\t\t\texm.Console.NewLine();\n\t\t\t\t\tif (func.Function.IsWaitInput())"
    read = "\n\t\t\t\t\t\texm.Console.ReadAnyKey();"
    tail = "\n\t\t\t\t}\n\t\t\t\texm.Console.UseSetColorStyle = true;"
    return replace_once(text, data + read + tail, data + "\n\t\t\t\t\t{" + read +
        "\n\t\t\t\t\t\texm.Console.NextMarkAtomicPrint(func, choice, iList, iTerm != null);"
        "\n\t\t\t\t\t}" + tail)


def patch_print(text: str) -> str:
    text = replace_once(text, "displayLineList.Clear();", 'displayLineList.Clear();\n                NextRecord("clear");')
    text = replace_once(text, "displayLineList.Add(line);",
        "displayLineList.Add(line);\n                NextRecordLine(line);")
    text = replace_once(text, "int delNum = 0;", "int delNum = 0;\n            int nextRemovedRows = 0;")
    marker = "displayLineList.RemoveAt(displayLineList.Count - 1);"
    text = replace_once(text, marker, marker + "\n                    nextRemovedRows++;")
    marker = "\t\t\t\tlastDrawnLineNo = -1;\n\t\t\t}\n\t\t\tif (delNum > 0)"
    text = replace_once(text, marker,
        '\t\t\t\tlastDrawnLineNo = -1;\n'
        '                if (nextRemovedRows > 0) NextRecord("remove", count: nextRemovedRows);\n'
        '\t\t\t}\n\t\t\tif (delNum > 0)')
    text = replace_once(text,
        "\t\t\t\tif (displayLineList.Count > Config.MaxLog)\n\t\t\t\t\tdisplayLineList.RemoveAt(0);",
        """                if (displayLineList.Count > Config.MaxLog)
                {
                    displayLineList.RemoveAt(0);
                    NextRecord("trim", count: 1);
                }""")
    text = replace_once(text, "this.bgColor = color;", 'this.bgColor = color;\n            NextRecord("background", color.ToArgb().ToString("X8"));')
    return text


def patch_content(text: str) -> str:
    # Keep first-definition ownership. A duplicate animation may collide with a
    # static image (Frames=null); its frames must not mutate either predecessor.
    return replace_once(text, "currentAnime = existing;",
        """definition.Frames = new List<LazySpriteDefinition>();
                            currentAnime = definition; // unregistered duplicate group, never the retained sprite""")


def patch_variable(text: str) -> str:
    # Emuera LOCAL(S/F) survives function returns and is shared by recursion.
    # ARG(S/F) and #DIM DYNAMIC remain owned by the upstream call-frame logic.
    for kind, code in (("Int64", "LOCAL"), ("double", "LOCALF"), ("string", "LOCALS")):
        marker = kind + "[] GetArrayLocal()\n\t\t\t{\n"
        text = replace_once(text, marker, marker +
            "\t\t\t\t// Legacy LOCAL storage is per function, including recursive calls.\n" +
            f"\t\t\t\tif (EraTW.Next.GEmuera.NextBridge.Enabled && Code == VariableCode.{code}) return FallbackArray();\n")
    return text


def patch_utils(text: str) -> str:
    for method, directory in (("ResolveExistingDirectoryPath", "true"), ("ResolveExistingFilePath", "false")):
        old = ("public static string " + method + "(string path)\n"
               "        {\n            if (UseGodotFileApi())\n"
               "                return ResolveExistingPath(path, " + directory + ");\n"
               "            return NormalizePath(path);\n        }")
        text = replace_once(text, old, old.replace("return NormalizePath(path);",
            "return EraTW.Next.GEmuera.NativePaths.Resolve(NormalizePath(path), " + directory + ");"))
    for old, new in (
        ("return Directory.Exists(path);", "return Directory.Exists(ResolveExistingDirectoryPath(path));"),
        ("return File.Exists(path);", "return File.Exists(ResolveExistingFilePath(path));"),
        ("return File.ReadAllBytes(path);", "return File.ReadAllBytes(ResolveExistingFilePath(path));"),
        ("return File.ReadAllLines(path, encoding);", "return File.ReadAllLines(ResolveExistingFilePath(path), encoding);"),
    ):
        text = replace_once(text, old, new)
    return text


def patch_region_state(text: str) -> str:
    text = replace_once(text, "internal sealed class ProcessState", "internal sealed partial class ProcessState")
    # Arguments have already been evaluated and assigned by the native VM.
    text = replace_once(text, "functionList.Add(call);",
        "functionList.Add(call);\n            EraTW.Next.GEmuera.NativeRegion.Enter(call, srcArgs);\n"
        "            EraTW.Next.GEmuera.NativeKojo.Enter(call, srcArgs);")
    text = replace_once(text, "TryFinalizeEraFlGMapLoad(called);",
        "EraTW.Next.GEmuera.NativeKojo.Returned(called, ret);\n"
        "            EraTW.Next.GEmuera.NativeRegion.Returned(called, ret);\n\t\t\tTryFinalizeEraFlGMapLoad(called);")
    text = replace_once(text, "public void ReturnF(SingleTerm ret)\n\t\t{",
        "public void ReturnF(SingleTerm ret)\n\t\t{\n"
        "            EraTW.Next.GEmuera.NativeKojo.Returned(functionList[functionList.Count - 1],\n"
        "                ret != null && ret.GetEraType() == EraType.Integer ? ret.Int : (long?)null);\n"
        "            EraTW.Next.GEmuera.NativeRegion.Returned(functionList[functionList.Count - 1],\n"
        "                ret != null && ret.GetEraType() == EraType.Integer ? ret.Int : (long?)null);")
    return text


def patch_region_button(text: str) -> str:
    marker = "\t\tpublic ScriptPosition ErrPos { get; set; }"
    text = replace_once(text, marker, marker +
        "\n        internal EraTW.Next.GEmuera.NativeSource NextOrigin { get; private set; } ="
        " EraTW.Next.GEmuera.NativeRegion.OutputOrigin();")
    return replace_once(text, "ret.Generation = this.Generation;",
        "ret.Generation = this.Generation;\n            ret.NextOrigin = this.NextOrigin;")


def patch_kojo_script(text: str) -> str:
    marker = "\t\t\t\t\tif (func.Function.Instruction != null)"
    text = replace_once(text, marker,
        "\t\t\t\t\tvar nextKojo = EraTW.Next.GEmuera.NativeKojo.BeforeInstruction(func);\n" + marker)
    marker = "\t\t\t\t\t\tdoNormalFunction(func);\n\t\t\t\t}"
    return replace_once(text, marker,
        "\t\t\t\t\t\tdoNormalFunction(func);\n"
        "\t\t\t\t\tEraTW.Next.GEmuera.NativeKojo.AfterInstruction(nextKojo, func, state.CurrentLine);\n\t\t\t\t}")


def patch_kojo_buffer(text: str) -> str:
    text = replace_once(text, "internal sealed class PrintStringBuffer", "internal sealed partial class PrintStringBuffer")
    marker = "AddDisplayPart(new ConsoleStyledString(builder.ToString(), lastStringStyle));"
    if text.count(marker) != 3 or text.count("builder.Append(str);") != 2:
        raise ValueError("Native print-buffer provenance hooks changed.")
    text = text.replace(marker, "AddDisplayPart(NextBuffered(new ConsoleStyledString(builder.ToString(), lastStringStyle)));")
    return text.replace("builder.Append(str);", "builder.Append(str);\n                NextAppended(str);")


def patch_kojo_part(text: str) -> str:
    return replace_once(text, "abstract class AConsoleDisplayPart", "abstract partial class AConsoleDisplayPart")


def patch_kojo_styled(text: str) -> str:
    return replace_once(text, "ret.XsubPixel = this.XsubPixel;",
        "ret.XsubPixel = this.XsubPixel;\n            NextSplit(ret, index);")


def patch_call_trace(text: str) -> str:
    text = replace_once(text, "functionList.Add(call);",
        "functionList.Add(call);"
        "\n            EraTW.Next.GEmuera.NativeCallTrace.Record(call, false, functionList.Count);")
    text = replace_once(text, "TryFinalizeEraFlGMapLoad(called);",
        ""
        "EraTW.Next.GEmuera.NativeCallTrace.Record(called, true, functionList.Count);\n\t\t\tTryFinalizeEraFlGMapLoad(called);")
    text = replace_once(text, "PushContext(new ExecutionContext(called.CurrentLabel, CurrentContext));",
        "PushContext(new ExecutionContext(called.CurrentLabel, CurrentContext));\n"
        "                    EraTW.Next.GEmuera.NativeCallTrace.Record(called, false, functionList.Count);")
    text = replace_once(text, "currentLine = functionList[functionList.Count - 1].ReturnAddress;",
        ""
        "EraTW.Next.GEmuera.NativeCallTrace.Record(functionList[functionList.Count - 1], true, functionList.Count);\n"
        "            currentLine = functionList[functionList.Count - 1].ReturnAddress;")


    return replace_once(text, "public LogicalLine ErrorLine", """// Diagnostic only: no locals, references, stack reconstruction or save writes.
        internal EraTW.Next.GEmuera.NativeCallSite[] CaptureNextWaitCallPath()
        {
            var result = new EraTW.Next.GEmuera.NativeCallSite[functionList.Count];
            for (int i = 0; i < functionList.Count; i++)
            {
                var call = functionList[i];
                var label = call.CurrentLabel;
                var ret = call.ReturnAddress;
                result[i] = new EraTW.Next.GEmuera.NativeCallSite(
                    new EraTW.Next.GEmuera.NativeSource(label?.Position?.Filename ?? "",
                        label?.Position?.LineNo ?? 0, label?.LabelName ?? ""),
                    ret == null ? null : new EraTW.Next.GEmuera.NativeSource(ret.Position?.Filename ?? "",
                        ret.Position?.LineNo ?? 0, ret.ParentLabelLine?.LabelName ?? ""));
            }
            return result;
        }

        public LogicalLine ErrorLine""")


def fixture_image() -> bytes:
    """Original 2x2 RGBA probe, generated in the private composed checkout."""
    def chunk(kind: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    pixels = b"\x00" + bytes([32, 64, 96, 255, 96, 64, 32, 255])
    pixels += b"\x00" + bytes([16, 16, 16, 255, 240, 240, 240, 255])
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 2, 2, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(pixels)) + chunk(b"IEND", b""))


def digest(data: bytes | Path) -> str:
    if isinstance(data, Path):
        with data.open("rb") as stream:
            return hashlib.file_digest(stream, "sha256").hexdigest()
    return hashlib.sha256(data).hexdigest()


def yuan_assets(folder: Path) -> dict[str, str]:
    """Only the frozen, fully verified model directory can enter the overlay."""
    manifest = folder / "manifest.json"
    expected = "d684cd9adc88adabb5ae7296c87aedc378afb6c7c27926f88c1ad3f1c3ec822b"
    if folder.is_symlink() or manifest.is_symlink() or not manifest.is_file() or digest(manifest) != expected:
        raise ValueError("Restore the pinned Yuan payload before packaging (tools/yuan).")
    files = {name: data["sha256"] for name, data in json.loads(manifest.read_bytes())["files"].items()}
    files[manifest.name] = expected
    if {item.name for item in folder.iterdir()} != files.keys():
        raise ValueError("Only the pinned model, tokenizer and notices may be packaged.")
    for name, checksum in files.items():
        path = folder / name
        if path.is_symlink() or not path.is_file() or digest(path) != checksum:
            raise ValueError(f"Invalid Yuan payload: {name}")
    return files


N01_PATHS = tuple("Scripts/Emuera/" + path for path in (
    "GameData/ParserMediator.cs",
    "Modern/Script/Functions/ModernSqlManager.cs",
    "Program.cs", "Config/Config.cs", "Sub/Preload.cs", "GameProc/Process.cs",
    "GameProc/ErbLoader.cs", "GameProc/Process.LazyLoading.cs", "GameData/StrForm.cs",
    "GameView/EmueraConsole.cs"))


def patch_n01(path: str, text: str) -> str:
    enabled = "MinorShift.Emuera.GameProc.ErbLoader.N01Selected"

    def guard(signature: str, statement: str) -> None:
        nonlocal text
        anchor = signature + "\n\t\t{"
        text = replace_once(text, anchor, anchor + f"\n\t\t\tif ({enabled}) {statement}")

    if path.endswith("/ModernSqlManager.cs"):
        # Share the engine's exact transaction, InnerText/InnerXml and duplicate
        # key behavior. Only the binary translation service supplies bound bytes.
        load = ("var connection = GetConnection(dbName);\n\t\tvar document = new XmlDocument();\n"
                "\t\tdocument.Load(ResolveDataPath(filePath, false));")
        text = replace_once(text, load, load + """
        return ImportMapRows(connection, tableName, document);
    }

    internal static long ImportTranslationMap(bool csv, byte[] data)
    {
        var connection = GetConnection("TR_DB");
        var document = new XmlDocument();
        using var stream = new MemoryStream(data, writable: false);
        document.Load(stream);
        return ImportMapRows(connection, csv ? "CSV_MAP" : "TASTE_MAP", document);
    }

    static long ImportMapRows(SqliteConnection connection, string tableName, XmlDocument document)
    {""")
    elif path.endswith("/Process.cs"):
        text = replace_once(text, "Preload.Load(Program.ErbDir, !Config.UseLazyLoading);",
                            "if (!ErbLoader.N01Selected) Preload.Load(Program.ErbDir, !Config.UseLazyLoading);")
        first = "HeaderFileLoader hLoader = new HeaderFileLoader(console, idDic, this);"
        last = 'MarkLoad("erb");'
        text = replace_once(text, first, """if (ErbLoader.N01Selected)
                {
                    LexicalAnalyzer.UseMacro = false;
                    if (!new ErbLoader(console, exm, this).LoadN01(labelDic)) return false;
                    noError = true;
                }
                else
                {
                """ + first)
        text = replace_once(text, last, last + "\n                }")
        guard("public async Task ReloadErbAsync()", "return;")
        guard("public async Task ReloadPartialErbAsync(List<string> path)", "return;")
        text = replace_once(text, "string extents = position.Filename.Substring(",
                            'if (ErbLoader.N01Selected) return string.Empty;\n            string extents = position.Filename.Substring(')
    elif path.endswith("/ParserMediator.cs"):
        text = replace_once(text, "private class ParserWarning",
                            "internal static string[] N01Warnings()\n"
                            "        {\n"
                            "            var result = new string[System.Math.Min(8, warningList.Count)];\n"
                            "            for (int i = 0; i < result.Length; ++i) result[i] = FormatWarning(warningList[i]);\n"
                            "            return result;\n"
                            "        }\n\n"
                            "        private class ParserWarning")
    elif path.endswith("/ErbLoader.cs"):
        text = replace_once(text, "string FunctionNotFoundName = null;",
                            "if (LinkN01DeferredMissing(func)) continue;\n\t\t\t\t\tstring FunctionNotFoundName = null;")
        text = replace_once(text, "internal sealed class ErbLoader", "internal sealed partial class ErbLoader")
        for name in ("LoadErbFilesAsync(string erbDir, bool displayReport, LabelDictionary labelDictionary, bool useLazyLoading = false)",
                     "LoadErbsAsync(List<string> path, LabelDictionary labelDictionary, bool isLazyLoading = false)"):
            guard("public async Task<bool> " + name, "return false;")
    elif path.endswith("/Process.LazyLoading.cs"):
        guard("public bool TryLazyLoadErb(string functionName)", "return false;")
        guard("public bool PreloadEventLoadLazyErbs()", "return false;")
    elif path.endswith("/EmueraConsole.cs"):
        marker = "req.StopMesskip = stopMesskip;"
        text = replace_once(text, marker, marker + "\n\t\t\tNextMarkScriptWait(req);")
        for name in ("ReloadErb()", "ReloadPartialErb(List<string> path)", "ReloadFolder(string erbPath)",
                     "DebugCommand(string com, bool munchkin, bool outputDebugConsole)"):
            guard("public void " + name, "return;")
    elif path == READER:
        for name in ("Open", "OpenOnCache"):
            guard(f"public bool {name}(string path, string name)",
                  'if (Path.GetExtension(path).ToLowerInvariant() is ".erb" or ".erh") return false;')
    elif path.endswith("/Program.cs"):
        text = replace_once(text, "int argsStart = 0;",
                            f'if ({enabled} && args.Length != 0) throw new System.InvalidOperationException("N01: script arguments");\n\t\t\tint argsStart = 0;')
        text = replace_once(text, "if (!uEmuera.Utils.DirectoryExists(ErbDir))\n",
                            f"if (!{enabled} && !uEmuera.Utils.DirectoryExists(ErbDir))\n")
    elif path.endswith("/Config.cs"):
        guard("private static long getUpdateKey()", "return 0;")
    elif path.endswith("/Preload.cs"):
        guard("static bool IsPreloadTarget(string path, bool includeErb)",
              'return Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase);')
    else:
        text = replace_once(text, "internal sealed class StrForm", "internal sealed partial class StrForm")
    return text


def agent_prompt_source(markdown: Path) -> bytes:
    # Compile the shipped role into the host so runtime never reads a mutable default file.
    literal = json.dumps(markdown.read_text(encoding="utf-8-sig").strip())
    return (
        "namespace EraTW.Next.GEmuera;\n"
        "internal static partial class AgentPrompt { "
        f"internal const string DefaultAddon = {literal}; }}\n"
    ).encode("utf-8")


def sync_existing_sources(host: Path, own: Path, old: dict, new: dict) -> bool:
    """Fast path for edits to already validated, verbatim source copies in a private host."""
    if old.keys() != new.keys():
        return False
    marker = host / MANIFEST
    manifest = json.loads(marker.read_text('utf-8'))
    changes = {}
    for source in (name for name in new if new[name] != old[name]):
        if source.startswith('integrations/gemuera/') and not source.startswith('integrations/gemuera/fixture/'):
            name = 'Next/' + source.removeprefix('integrations/gemuera/')
        elif source.startswith('packages/kojo-core/') and source.endswith('.cs'):
            name = 'Next/kojo-core/' + source.removeprefix('packages/kojo-core/')
            if (own / 'integrations/gemuera' / name[5:]).exists():
                return False
        else:
            return False  # Includes core csproj: its TFM also changes the upstream project.
        if not source.endswith(('.cs', '.csproj')) or manifest['files'].get(name) != old[source]:
            return False
        changes[name] = (own / source).read_bytes()
        if digest(changes[name]) != new[source]:
            raise ValueError(f'Source changed during sync: {source}')
    for name, data in changes.items():
        (host / name).write_bytes(data)
        manifest['files'][name] = digest(data)
    marker.write_text(json.dumps(manifest, sort_keys=True, indent=2), encoding='utf-8')
    return True


def compose(upstream: Path, own: Path) -> None:
    if __package__:
        from .mod_vm_hooks import EXTRA_PATHS, patch_mod_vm
    else:
        from mod_vm_hooks import EXTRA_PATHS, patch_mod_vm
    stream_path = 'Scripts/Emuera/Sub/EraDataStream.cs'
    actual = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=upstream, text=True).strip()
    if actual != PIN:
        raise ValueError(f"Expected gEmuera {PIN}, got {actual}")
    originals = {
        path: subprocess.check_output(["git", "show", f"{PIN}:{path}"], cwd=upstream)
        for path in (THREAD, PRINT, PRINT_INSTRUCTIONS, HOST, LAUNCHER, ENGINE_UI, CONTENT, VARIABLE, UTILS, READER, SURFACE, CANVAS, STATE, CALLED, BUTTON, SCRIPT, BUFFER, PART, STYLED, SAVE, CONTEXT, DISPLAY_LINE, DISPLAY_IMAGE, DISPLAY_SHAPE, DISPLAY_BOX, stream_path, REGEX_PATH, *EXTRA_PATHS, *N01_PATHS)
    }
    desired: dict[str, bytes | Path] = {}
    for path, raw in originals.items():
        text = raw.decode("utf-8-sig").replace("\r\n", "\n")
        if path == PRINT_INSTRUCTIONS:
            text = patch_print_waits(text)
        elif path in EXTRA_PATHS:
            pass  # The VM overlay below owns these files.
        elif path == stream_path:
            text = replace_once(text, 'public EraDataReader(FileStream file)', 'public EraDataReader(Stream file)')
            text = replace_once(text, 'FileStream file;', 'Stream file;')
        elif path in N01_PATHS:
            text = patch_n01(path, text)
        elif path == REGEX_PATH:
            text = patch_regex(text)
        elif path == SCRIPT:
            text = patch_kojo_script(text)
        elif path == BUFFER:
            text = patch_kojo_buffer(text)
        elif path == PART:
            text = patch_kojo_part(text)
        elif path == STYLED:
            text = patch_kojo_styled(text)
        elif path == STATE:
            text = patch_call_trace(text)
            text = patch_region_state(text)
        elif path == CALLED:
            text = replace_once(text, "internal sealed class CalledFunction", "internal sealed partial class CalledFunction")
        elif path == BUTTON:
            text = replace_once(text, "internal sealed class ConsoleButtonString",
                                "internal sealed partial class ConsoleButtonString")
            text = patch_region_button(patch_button(text))
        elif path == CONTEXT:
            text = replace_once(text, "internal sealed class ExecutionContext",
                                "internal sealed partial class ExecutionContext")
        elif path == DISPLAY_LINE:
            text = replace_once(text, "internal sealed class ConsoleDisplayLine",
                                "internal sealed partial class ConsoleDisplayLine")
        elif path == THREAD:
            text = patch_thread(text)
        elif path == PRINT:
            text = patch_print(text)
        elif path == SURFACE:
            desired["Next/ModernUI/Host/ModernGameAudio.Code.g.cs"] = game_audio(text).encode("utf-8")
            text = patch_surface(text)
        elif path == CANVAS:
            pass  # Restore any previously composed grid changes.
        elif path == ENGINE_UI:
            text = route_audio(text)
        elif path == CONTENT:
            text = patch_content(text)
        elif path == SAVE:
            text = replace_once(text, "internal sealed class VariableEvaluator",
                                "internal sealed partial class VariableEvaluator")
            anchor = "\t\t\treturn true;\n\t\t}\n\n\t\tpublic void DelData(int dataIndex)"
            text = replace_once(text, anchor, "\t\t\tEraTW.Next.GEmuera.NextBridge.LoadedSave(dataIndex);\n" + anchor)
            # Prepare the immutable mod snapshot from the same file handle before native mutation.
            api = 'global::EraTW.Next.GEmuera.'
            start = text.index('public EraDataResult CheckDataByFilename(')
            end = text.index('return result;', text.index('finally', start))
            probe = replace_once(text[start:end], 'FileStream fs = null;', 'Stream fs = null;')
            check = 'fs = new FileStream(filename, FileMode.Open, FileAccess.Read);'
            probe = replace_once(probe, check, 'fs = type == EraSaveFileType.Normal ? '
                                 + api + 'ModHost.PreviewSlot(filename) : new FileStream(filename, FileMode.Open, FileAccess.Read);')
            text = text[:start] + probe + text[end:]
            text = replace_once(text, 'byte[] saveBytes;',
                                api + 'ModHost.Before(' + api + 'ModPoint.Save, "native", saveIndex);\n                byte[] saveBytes;')
            text = replace_once(text, 'saveBytes = ms.ToArray();', 'saveBytes = ' + api + 'ModHost.PackSlot(ms.ToArray());')
            committed = 'File.Move(tmpPath, filepath, true);'
            text = replace_once(text, committed, committed + '\n                ' + api + 'ModHost.After(' + api + 'ModPoint.Save, "native", saveIndex);')
            start = text.index('public bool LoadFrom(int dataIndex)')
            end = text.index('public void DelData(int dataIndex)', start)
            body = replace_once(text[start:end], 'FileStream fs = null;', 'Stream fs = null; System.Action installMods = null;')
            body = replace_once(body, 'RuntimeDataStore.ClearSaveData(constant);',
                                'using var slot = new FileStream(filepath, FileMode.Open, FileAccess.Read);')
            body = replace_once(body, 'fs = new FileStream(filepath, FileMode.Open, FileAccess.Read);',
                                'try { fs = ' + api + 'ModHost.OpenSlot(slot, out installMods); }\n'
                                '                catch (InvalidDataException) { return false; }\n'
                                '                ' + api + 'ModHost.Before(' + api + 'ModPoint.Load, "native", dataIndex);\n'
                                '                RuntimeDataStore.ClearSaveData(constant);')
            body = replace_once(body, 'EraTW.Next.GEmuera.NextBridge.LoadedSave(dataIndex);',
                                'installMods();\n            EraTW.Next.GEmuera.NextBridge.LoadedSave(dataIndex);')
            text = text[:start] + body + text[end:]
        elif path == LAUNCHER:
            # Keep only the upstream session configuration API. The launcher is
            # not patched or mounted, including when an old scene URL is used.
            pass
        elif path == VARIABLE:
            text = patch_variable(text)
        elif path == UTILS:
            text = patch_utils(text)
        elif path == DISPLAY_IMAGE:
            text = replace_once(text, "class ConsoleImagePart :", "partial class ConsoleImagePart :")
        elif path == DISPLAY_SHAPE:
            text = replace_once(text, "abstract class ConsoleShapePart :", "abstract partial class ConsoleShapePart :")
            text = replace_once(text, "sealed class ConsoleRectangleShapePart :", "sealed partial class ConsoleRectangleShapePart :")
        elif path == DISPLAY_BOX:
            text = replace_once(text, "sealed class ConsoleDivPart :", "sealed partial class ConsoleDivPart :")
        elif path == READER:
            text = patch_n01(path, text)
            text = replace_once(text,
                "stream = new FileStream(filepath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);",
                "stream = new FileStream(uEmuera.Utils.ResolveExistingFilePath(filepath), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);")
        else:
            text = session_host(text)
            marker = "bool useSessionIsolation = GenericUtils.GetRuntimeDiagnosticsConfig()?.MigrationSessionIsolationEnabled == true;"
            text = replace_once(text, marker,
                "bool useSessionIsolation = EraTW.Next.GEmuera.NextBridge.Enabled || "
                "GenericUtils.GetRuntimeDiagnosticsConfig()?.MigrationSessionIsolationEnabled == true;")
        text = patch_mod_vm(path, text)
        if path == SYSTEM_PROC:
            # Observe the original wait after applying the independently owned Mod hooks.
            fence = "\t\tvoid setWait()\n\t\t{\n\t\t\tconsole.ReadAnyKey();"
            text = replace_once(text, fence, fence + "\n\t\t\tconsole.NextMarkActionEnd();")
        desired[path] = text.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8")
    # Every supported route and both historic scene URLs resolve to a single
    # workbench. Do not mount an upstream scene even for the initial frame.
    for scene in ("project.godot", "first_window.tscn", "main.tscn"):
        originals[scene] = subprocess.check_output(["git", "show", f"{PIN}:{scene}"], cwd=upstream)
        if scene == "project.godot":
            settings = replace_once(originals[scene].decode("utf-8"),
                'run/main_scene="res://first_window.tscn"',
                'run/main_scene="res://Next/NextWorkbench.tscn"')
            # Import the composed player without starting upstream editor services.
            desired[scene] = replace_once(settings,
                'enabled=PackedStringArray("res://addons/gdUnit4/plugin.cfg", "res://addons/godot_mcp/plugin.cfg")',
                'enabled=PackedStringArray()').encode("utf-8")
        else:
            desired[scene] = (own / "integrations/gemuera/NextWorkbench.tscn").read_bytes()
    project = 'gemuera-c#.csproj'
    originals[project] = subprocess.check_output(['git', 'show', f'{PIN}:{project}'], cwd=upstream)
    host = originals[project].decode('utf-8')
    core = own / 'packages/kojo-core'
    core_project = core / 'EraTW.Next.KojoCore.csproj'
    core_bytes = core_project.read_bytes()
    if b'<TargetFramework>net9.0</TargetFramework>' in core_bytes:
        host = replace_once(host, '<TargetFramework>net8.0</TargetFramework>',
                            '<TargetFramework>net9.0</TargetFramework>')
    desired[project] = replace_once(host, '</Project>', '''  <ItemGroup>
    <Compile Remove="Next/kojo-core/**;Next/**/bin/**;Next/**/obj/**" />
    <ProjectReference Include="Next/kojo-core/EraTW.Next.KojoCore.csproj" />
    <PackageReference Include="SkiaSharp.NativeAssets.Linux" Version="2.88.8" GeneratePathProperty="true" Condition=" '$(GodotTargetPlatform)' == 'linuxbsd' " />
    <EmbeddedResource Condition=" '$(GodotTargetPlatform)' == 'linuxbsd' " Include="$(PkgSkiaSharp_NativeAssets_Linux)/LICENSE.txt;$(PkgSkiaSharp_NativeAssets_Linux)/THIRD-PARTY-NOTICES.txt" Link="Notices/SkiaSharp/%(Filename)%(Extension)" />
    <PackageReference Include="Microsoft.ML.OnnxRuntime" Version="1.23.2" GeneratePathProperty="true" />
    <PackageReference Include="Microsoft.ML.Tokenizers" Version="1.0.2" GeneratePathProperty="true" />
    <EmbeddedResource Include="$(PkgMicrosoft_ML_OnnxRuntime)/LICENSE;$(PkgMicrosoft_ML_OnnxRuntime)/ThirdPartyNotices.txt" Link="Notices/OnnxRuntime/%(Filename)%(Extension)" />
    <EmbeddedResource Include="$(PkgMicrosoft_ML_Tokenizers)/LICENSE;$(PkgMicrosoft_ML_Tokenizers)/THIRD-PARTY-NOTICES.TXT" Link="Notices/Tokenizers/%(Filename)%(Extension)" />
  </ItemGroup>
</Project>''').encode('utf-8')
    desired['Next/kojo-core/' + core_project.name] = core_bytes
    for file in sorted(core.rglob('*.cs'), key=lambda p: p.relative_to(core).as_posix()):
        relative = file.relative_to(core)
        if file.is_file() and not {'bin', 'obj'}.intersection(relative.parts):
            desired['Next/kojo-core/' + relative.as_posix()] = file.read_bytes()
    overlay = own / "integrations/gemuera"
    # Restoration is a build operation. Players never locate or fetch a model.
    # A source-only checkout can still run the ordinary literal fallback.
    yuan = overlay / "media/yuan"
    assets = yuan_assets(yuan) if yuan.exists() or yuan.is_symlink() else {}
    for name in assets:
        desired["Next/media/yuan/" + name] = yuan / name
    desired["Next/AgentPrompt.Default.g.cs"] = agent_prompt_source(overlay / 'agent.md')
    for file in sorted(overlay.rglob("*"), key=lambda p: p.relative_to(overlay).as_posix()):
        rel = file.relative_to(overlay)
        if not file.is_file() or {'bin', 'obj'}.intersection(rel.parts):
            continue
        relative = rel.as_posix()
        if (relative.startswith('media/yuan/') or relative == 'agent.md' or
                (rel.parts[0] in ('KojoHost', 'N01Compat') and file.suffix != '.cs')):
            continue
        data = file.read_bytes()
        if relative.startswith("fixture/"):
            data = data.decode("utf-8-sig").replace("\r\n", "\n").encode("utf-8-sig")
        desired["Next/" + relative] = data
    desired["Next/fixture/resources/probe.png"] = fixture_image()
    marker = upstream / MANIFEST
    previous = json.loads(marker.read_text(encoding="utf-8"))["files"] if marker.exists() else {}
    for name, expected in previous.items():
        if not (name in originals or (name.startswith("Next/") and ".." not in Path(name).parts)):
            raise ValueError("Invalid managed build path.")
        path = upstream / name
        if path.is_symlink() or not path.is_file() or digest(path) != expected:
            raise ValueError(f"Managed source was edited; refusing to overwrite: {name}")
    for name in desired:
        path = upstream / name
        if name not in previous and path.exists():
            if name not in originals or path.read_bytes() != originals[name]:
                raise ValueError(f"Unmanaged source would be overwritten: {name}")
    hashes = {name: assets[data.name] if isinstance(data, Path) else digest(data)
              for name, data in desired.items()}
    # Every hook and every prior managed file is validated before the first write.
    for name, data in desired.items():
        path = upstream / name
        path.parent.mkdir(parents=True, exist_ok=True)
        if isinstance(data, Path):
            if previous.get(name) != hashes[name]:
                shutil.copyfile(data, path)
                if digest(path) != hashes[name]:
                    raise ValueError(f"Model changed during staging: {name}")
        elif not path.exists() or path.read_bytes() != data:
            path.write_bytes(data)
    for name in previous.keys() - desired.keys():
        (upstream / name).unlink()
    marker.write_text(json.dumps({"upstream": PIN, "files": hashes}, sort_keys=True, indent=2), encoding="utf-8")
    print(json.dumps({"upstream": PIN, "overlay": "integrations/gemuera",
        "modifiedUpstreamFiles": list(originals), "idempotent": True, "yuan": bool(assets),
        "note": "Parser, world state, timers, saves and canary lifecycle remain upstream-owned."}))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("upstream", type=Path)
    args = parser.parse_args()
    compose(args.upstream.resolve(), Path(__file__).resolve().parents[1])
