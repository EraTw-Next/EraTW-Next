"""Optional Windows test. Build tests/frontend-godot and set GODOT_BIN to the .NET executable.
Run python tests/frontend/focus_windows.py --evidence-dir <scratch> with pywin32 installed.
"""
import argparse
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import traceback

import win32api
import win32con as c
import win32event as event
import win32gui as gui
import win32process as proc
import win32service as service


PROJECT = Path(__file__).resolve().parents[1] / "frontend-godot"


def desktop_of(thread):
    return service.GetUserObjectInformation(service.GetThreadDesktop(thread), c.UOI_NAME)


def launch(args, folder):
    info = proc.STARTUPINFO()
    info.lpDesktop = folder.name
    info.dwFlags |= c.STARTF_USESHOWWINDOW
    info.wShowWindow = c.SW_HIDE
    env = dict(os.environ, APPDATA=str(folder / "appdata"), LOCALAPPDATA=str(folder / "localappdata"))
    return proc.CreateProcess(None, subprocess.list2cmdline(args), None, None, False,
                              c.CREATE_NO_WINDOW, env, str(PROJECT), info)


def drive(folder):
    thread = win32api.GetCurrentThreadId()
    if not folder.name.startswith("EraFocusQA") or desktop_of(thread) != folder.name:
        raise RuntimeError("Private desktop required")
    neutral = gui.CreateWindow("STATIC", "Focus QA", c.WS_OVERLAPPEDWINDOW, 0, 0, 180, 110, 0, 0, 0, None)
    gui.ShowWindow(neutral, c.SW_SHOWNA)
    ph, _, pid, _ = launch([os.environ["GODOT_BIN"], "--path", PROJECT, "--audio-driver", "Dummy",
                            "--log-file", folder / "godot.log", "--", f"--focus-dir={folder}"], folder)
    try:
        end = time.monotonic() + 90
        seq = 1
        with (folder / "driver.log").open("w", buffering=1) as log:
            while event.WaitForSingleObject(ph, 5) != 0:
                if time.monotonic() > end:
                    raise TimeoutError("Godot focus test timed out")
                gui.PumpWaitingMessages()
                path = folder / f"{seq}.req"
                if not path.exists():
                    continue
                hwnd = int(path.with_suffix(".hwnd").read_text(encoding="utf-8")) or neutral
                tid, owner = proc.GetWindowThreadProcessId(hwnd)
                if hwnd != neutral and (owner != pid or desktop_of(tid) != folder.name):
                    raise RuntimeError("Unknown window")
                if seq == 1:
                    # The first request identifies the Godot main window. Only link our two test threads.
                    proc.AttachThreadInput(thread, tid, True)
                gui.SetActiveWindow(hwnd)
                gui.SetFocus(hwnd)
                active, focused = gui.GetActiveWindow(), gui.GetFocus()
                print(seq, hwnd, active, focused, file=log)
                if (active, focused) != (hwnd, hwnd):
                    raise RuntimeError(f"Win32 focus did not reach requested HWND at {seq}")
                (folder / f"{seq}.done").touch()
                seq += 1
        return proc.GetExitCodeProcess(ph)
    finally:
        if event.WaitForSingleObject(ph, 0) != 0:
            proc.TerminateProcess(ph, 124)
            event.WaitForSingleObject(ph, 5000)
        gui.DestroyWindow(neutral)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--evidence-dir", type=Path, required=True)
    parser.add_argument("--worker", action="store_true", help=argparse.SUPPRESS)
    args = parser.parse_args()
    root = args.evidence_dir.resolve()
    if args.worker:
        try:
            return drive(root)
        except Exception:
            with (root / "error.log").open("w", encoding="utf-8") as log:
                traceback.print_exc(file=log)
            return 1
    if not os.environ.get("GODOT_BIN"):
        parser.error("set GODOT_BIN to the Godot .NET executable")
    # The console launcher forks a child. Launch its GUI sibling directly to verify window ownership.
    engine = Path(os.environ["GODOT_BIN"]).resolve()
    if engine.stem.endswith("_console"):
        engine = engine.with_name(engine.stem.removesuffix("_console") + engine.suffix)
    if not engine.is_file():
        parser.error(f"missing Godot GUI executable: {engine}")
    os.environ["GODOT_BIN"] = str(engine)
    root.mkdir(parents=True, exist_ok=True)
    folder = Path(tempfile.mkdtemp(prefix="EraFocusQA", dir=root))
    print(folder)
    desktop = service.CreateDesktop(folder.name, 0, c.GENERIC_ALL, None)
    try:
        ph, _, _, _ = launch([sys.executable, "-B", Path(__file__).resolve(), "--worker",
                               "--evidence-dir", folder], folder)
        event.WaitForSingleObject(ph, -1)
    finally:
        desktop.CloseDesktop()
    log = folder / "godot.log"
    output = log.read_text(encoding="utf-8") if log.exists() else ""
    print(output)
    if (folder / "error.log").exists():
        print((folder / "error.log").read_text(encoding="utf-8"), file=sys.stderr)
    return proc.GetExitCodeProcess(ph) or int("ERATW_FOCUS:PASS" not in output or "ERROR:" in output)


if __name__ == "__main__":
    raise SystemExit(main())
