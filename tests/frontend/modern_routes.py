"""Exercise every packaged scene URI with no media and an isolated user profile."""
from __future__ import annotations

import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time


sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools.ci.native import check_clean_exit, probe_environment
from tools.modern_entry import ALIASES, WORKBENCH, verify_modern_entries
from tools.native_client import NativeClient


def checkpoint_roundtrip(project: Path) -> None:
    """Drive the real gallery only in a fresh copy with its own empty user profile."""
    verify_modern_entries(project)
    with tempfile.TemporaryDirectory(prefix="modern-slots-") as temporary:
        root = Path(temporary)
        game = root / "game"
        shutil.copytree(project / "Next/fixture", game, ignore=shutil.ignore_patterns("debug", "DEBUG"))
        env = probe_environment(root)
        endpoint = root / "control.json"
        log = root / "host.log"
        command = [env["GODOT_BIN"], "--headless", "--audio-driver", "Dummy", "--path", str(project),
                   WORKBENCH, "--", "--game-root=" + str(game), "--next-control=" + str(endpoint),
                   "--next-trial-acceptance", "--next-content-checkpoints", "--next-window-size=1280x720"]
        with log.open("w", encoding="utf-8") as output:
            host = subprocess.Popen(command, cwd=project, env=env, stdout=output, stderr=subprocess.STDOUT)
        client = None
        deadline = time.monotonic() + 60

        def wait():
            if host.poll() is not None or time.monotonic() >= deadline:
                raise RuntimeError("Checkpoint fixture stopped or timed out")
            time.sleep(.05)

        def ready(after=None):
            while True:
                state = client.request("trial_acceptance", action="snapshot")
                if (state.get("ready") and state["scroll"] and state["checkpoints"] and not state["savePanel"]
                        and (after is None or state["epoch"] > after)):
                    return state["request"], state["revision"], state["epoch"]
                wait()

        try:
            while not endpoint.exists():
                wait()
            client = NativeClient(endpoint)
            request, revision, epoch = ready()
            for action in ("save", "save", "load"):
                # Only observation may be retried. Never replay an ambiguous write.
                reply = client.request("trial_acceptance", action=action, request=request, revision=revision, slot=1)
                if reply.get("ok") is not True:
                    raise RuntimeError(f"Gallery {action} refused: {reply.get('reason')}")
                if action == "save" and ready() != (request, revision, epoch):
                    raise RuntimeError("Saving advanced the native input")
            if ready(after=epoch)[2] != epoch + 1:
                raise RuntimeError("Expected exactly one restore")
            files = list(root.rglob("manual-1.checkpoint"))
            if len(files) != 1 or not Path(str(files[0]) + ".previous").is_file():
                raise RuntimeError("Missing current or previous manual slot")
        finally:
            try:
                if client and host.poll() is None:
                    client.request("close")
                host.wait(timeout=12)
            finally:
                if host.poll() is None:
                    host.kill()
                    host.wait()
        text = log.read_text(encoding="utf-8")
        check_clean_exit(subprocess.CompletedProcess(command, host.returncode, text, ""))
        marker = "ERATW_NATIVE_SHUTDOWN:PASS "
        shutdown = [json.loads(line[len(marker):]) for line in text.splitlines() if line.startswith(marker)]
        if len(shutdown) != 1 or not all(shutdown[0].get(key) is True for key in
                                         ("nativeStopped", "processingStopped", "readerReleased")):
            raise RuntimeError("Checkpoint host did not release all resources")
        print("ERATW_GALLERY_ROUNDTRIP:PASS sameWait=true previous=true restoredOnce=true")


def run(project: Path) -> None:
    verify_modern_entries(project)
    with tempfile.TemporaryDirectory(prefix="modern-route-") as temporary:
        root = Path(temporary)
        env = probe_environment(root)
        for route in ("", *ALIASES, WORKBENCH):
            command = [env["GODOT_BIN"], "--headless", "--audio-driver", "Dummy", "--path", str(project)]
            if route:
                command.append(route)
            command += ["--", "--next-modern-entry-test"]
            if route == WORKBENCH:
                # Exercise the real local checkpoint profile in a disposable game.
                game = root / "game"
                shutil.copytree(project / "Next/fixture", game, ignore=shutil.ignore_patterns("debug", "DEBUG"))
                command += ["--game-root=" + str(game), "--next-check-boot-theme", "--next-content-checkpoints", "--next-window-size=1280x720"]
            result = subprocess.run(command, cwd=project, env=env, text=True, encoding="utf-8",
                                    errors="replace", capture_output=True, timeout=60)
            log = result.stdout + result.stderr
            try:
                check_clean_exit(result)
            except (subprocess.CalledProcessError, RuntimeError) as error:
                raise RuntimeError(f"Modern entry failed {route!r} {result.returncode}\n{log}") from error
            if route == WORKBENCH and result.stdout.splitlines().count(
                    "ERATW_CHECKPOINT_RETURN:PASS controller=true mouse=true escape=true sameWait=true") != 1:
                raise RuntimeError(f"Missing checkpoint return evidence\n{log}")
            if route == WORKBENCH and log.splitlines().count(
                    "ERATW_BOOT_THEME:PASS mounted=true persisted=true sameWait=true") != 1:
                raise RuntimeError(f"Missing startup theme evidence\n{log}")
            evidence = [line for line in result.stdout.splitlines() if line.startswith("ERATW_MODERN_ENTRY:PASS ")]
            expected = f"ERATW_MODERN_ENTRY:PASS root={route or WORKBENCH} stage=ScrollView vm=IntValue clip=False"
            if evidence != [expected] or "leaked at exit" in log:
                raise RuntimeError(f"Modern entry failed {route!r} {result.returncode}\n{log}")
            print(route or "default", evidence[0])
        for stage in ("slots", "passage", "portrait", "history", "scene", "text", "sidebar", "atlas",
                      "settings-connection", "settings-agent", "settings", "gallery", "art", "movie"):
            result = subprocess.run([env["GODOT_BIN"], "--headless", "--audio-driver", "Dummy",
                                     "--path", str(project), "--", "--next-modern-entry-test",
                                     "--next-close-during-build=" + stage], cwd=project, env=env,
                                    text=True, encoding="utf-8", errors="replace", capture_output=True, timeout=60)
            check_clean_exit(result)
            log = result.stdout + result.stderr
            marker = "ERATW_BOOT_CLOSE:PASS stage=" + stage
            if log.splitlines().count(marker) != 1 or "ERATW_MODERN_ENTRY:" in log or "leaked at exit" in log:
                raise RuntimeError(f"Close during {stage} did not stop startup cleanly\n{log}")
            print(marker)
    checkpoint_roundtrip(project)


if __name__ == "__main__":
    run(Path(sys.argv[1]).resolve())
