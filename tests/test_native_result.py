"""The modern UI and native lifecycle must both succeed, including shutdown."""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from tools.ci import native

from tools.ci.native import required_scroll_markers, validate_map_input, validate_preview, validate_run, validate_transition_trace


class NativeResultTests(unittest.TestCase):
    def result(self, *, stdout=None, stderr="", code=0, preview=False):
        records = {
            "JOURNAL": {"burst": 1024},
            "SMOKE": {"expectedWelcome": "NEXT_READY"},
            "SHUTDOWN": {
                "nativeStopped": True, "processingStopped": True, "readerReleased": True
            },
        }
        if preview:
            records["JOURNAL"].update(intermediate=2, nativeRestarts=2)
            records["SMOKE"]["projectionSampleCount"] = 1
        if stdout is None:
            stdout = "\n".join(f"ERATW_NATIVE_{stage}:PASS {json.dumps(data)}"
                               for stage, data in records.items())
            stdout += (
                "\nERATW_WAIT_CLOCK:PASS deadline=80 period=20 lateBind=true reload=true restoredTie=true frameExpiry=true"
                "\nERATW_SHORT_READING:PASS passage=true action=true input=true reflow=true sameVM=true"
                "\nERATW_ACTION_PAGING:PASS scroll=true focus=true sameWait=true selected=117"
                "\nERATW_HISTORY_VIEWS:PASS narrative=true fullTrace=true samePage=true sameVM=true"
                "\nERATW_INPUT_CONTEXT:PASS continue=true text=true number=true sameVM=true"
            )
            if preview:
                stdout += "\n" + "\n".join(required_scroll_markers("write"))
        return subprocess.CompletedProcess(["godot"], code, stdout, stderr)

    def test_map_requires_each_real_surface_once(self):
        rows = [
            "ERATW_MOD_TAB:PASS draft=true undo=true explicitRefresh=true sameWait=true",
            "ERATW_MOD_PREVIEW:PASS quick=true reading=true modal=true sameWait=true",
            "ERATW_HOME_NOTICE:PASS mouse=true keyboard=true offset=true focus=true",
            "ERATW_DISTINCT_COMMANDS:PASS names=true keyboard=true freshWait=true",
            "ERATW_SCROLL_MAP_PROJECTION:PASS neutral=true mountedN01=false realScrollView=true "
            "preferred=COM400,OTHERREGIONS fallback=true focus=true reopened=false sameWait=true",
            "ERATW_MAP_LIVE:PASS privacy=true rejectedOnce=true restored=true value=23 plain=100 signed=-1",
        ]
        output = "\n".join(rows)
        validate_map_input(self.result(stdout=output))
        for row in rows:
            for changed in ("", row + "\n" + row, row.replace("true", "false", 1)):
                with self.subTest(row=row, changed=changed), self.assertRaises(RuntimeError):
                    validate_map_input(self.result(stdout=output.replace(row, changed)))
        with self.assertRaises(RuntimeError):
            validate_map_input(self.result(stdout=output, stderr="ERROR: late shutdown failure"))

    def test_fixture_profile_never_inherits_player_inputs(self):
        inputs = ("ERATW_BOOT_MEDIA", "ERATW_N01_PACK", "ERATW_N01_MOD_COMMUNITY",
                  "ERATW_SCENE_MEDIA", "ERATW_AUTHOR_PROJECT", "ERATW_N01_HISTORY")
        paths = ("APPDATA", "LOCALAPPDATA", "XDG_DATA_HOME", "XDG_CONFIG_HOME",
                 "XDG_CACHE_HOME", "ERATW_N01_PREFERENCES", "ERATW_MEDIA_ROOT")
        parent = dict.fromkeys(inputs + paths, "/player")
        parent.update(PA_SOURCE="/reference", ERATW_FFMPEG_DIR="decoder", ERATW_TRACE_PROJECTION="1", ERATW_RESOURCE_REPORT="ci.jsonl")
        with tempfile.TemporaryDirectory() as tmp, patch.dict(os.environ, parent):
            root = Path(tmp)
            first = native.probe_environment(root / "write", root / "prefs")
            second = native.probe_environment(root / "read", root / "prefs")
            for env in (first, second):
                self.assertTrue(set(inputs).isdisjoint(env))
                self.assertEqual(env["PA_SOURCE"], "/reference")
                sentinel = Path(env["ERATW_MEDIA_ROOT"]) / "bad"
                self.assertTrue(sentinel.is_absolute() and sentinel.is_dir())
                self.assertFalse(list(sentinel.iterdir()))
                self.assertEqual(env["ERATW_FFMPEG_DIR"], "decoder")
                self.assertEqual(env["ERATW_TRACE_PROJECTION"], "1")
                self.assertEqual(env["ERATW_RESOURCE_REPORT"], "ci.jsonl")
                for key in paths:
                    self.assertTrue(Path(env[key]).is_relative_to(root) and Path(env[key]).is_dir())
                    self.assertEqual(os.environ[key], "/player")
            self.assertNotEqual(first["XDG_DATA_HOME"], second["XDG_DATA_HOME"])
            self.assertEqual(first["ERATW_N01_PREFERENCES"], second["ERATW_N01_PREFERENCES"])
        self.assertFalse(root.exists())

    def test_failed_and_timed_out_startup_dispose_profile(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(native, "verify_modern_entries"):
            for failure in (subprocess.TimeoutExpired("probe", 30), subprocess.CompletedProcess([], 1, "", "")):
                with self.subTest(failure=failure), patch.object(native.subprocess, "run", side_effect=[failure]) as run:
                    with self.assertRaises((subprocess.TimeoutExpired, RuntimeError)):
                        native.exercise_startup_recovery("probe", Path(tmp), Path(tmp))
                    env = run.call_args.kwargs["env"]
                    self.assertFalse(Path(env["ERATW_N01_PREFERENCES"]).exists())
                    self.assertFalse(Path(env["XDG_DATA_HOME"]).exists())

    def test_session_trace_requires_each_restart_in_order(self):
        rows = ["unrelated diagnostic"]
        for index in range(1, 5):
            phases = ["stop", "prepared", "stopped", "rebound"] if index == 1 else [
                "restart", "prepared", "stopped", "started", "rebound", "observed"]
            rows.extend(f"ERATW_SESSION_TRANSITION id={index} phase={phase}" for phase in phases)
        validate_transition_trace("\n".join(rows))
        for changed in (rows[:-1], rows + rows[-1:], rows[:7] + rows[7:9][::-1] + rows[9:],
                        rows[:-1] + [rows[-1].replace("observed", "failed")]):
            with self.subTest(changed=changed), self.assertRaises(RuntimeError):
                validate_transition_trace("\n".join(changed))

    def test_clean_run(self):
        self.assertEqual(validate_run(self.result()), {"expectedWelcome": "NEXT_READY"})

    def test_native_success_cannot_hide_lost_wait_or_changed_history(self):
        output = self.result().stdout
        for witness in ("sameWait=true", "samePage=true", "lateBind=true", "restoredTie=true", "frameExpiry=true"):
            with self.subTest(witness=witness), self.assertRaises(RuntimeError):
                validate_run(self.result(stdout=output.replace(witness, witness.replace("true", "false"))))

    def test_late_error_after_pass_is_failure(self):
        # Reduced from the actual green CI log's shutdown regression.
        error = "ERROR: System.ObjectDisposedException: Cannot access a disposed object."
        for stream in ("stdout", "stderr"):
            result = self.result()
            setattr(result, stream, getattr(result, stream) + "\n" + error)
            with self.subTest(stream=stream), self.assertRaises(RuntimeError):
                validate_run(result)

    def test_script_error_and_failure_marker(self):
        for error in ("  SCRIPT ERROR: invalid call", "Unhandled exception. System.Exception",
                      "ERATW_NATIVE_SMOKE:FAIL cleanup failed"):
            with self.subTest(error=error), self.assertRaises(RuntimeError):
                validate_run(self.result(stderr=error))

    def test_scroll_marker_coverage(self):
        # Keep the required stages independent of the generated success fixture.
        names = [line.partition(":")[0].removeprefix("ERATW_") for line in required_scroll_markers("write")]
        self.assertCountEqual(names, """
            MOD_BINDING APPEARANCE_DEFAULT APPEARANCE_KEYS READING_TOOLBAR SCROLL_THEME ACTION_CONTINUATION
            WIDE_MEASURE AUTHOR_FOCUS SCROLL_SEARCH SCROLL_REFRESH TIMED_CUE COMPACT_HISTORY CONTROLLER_RETURN HISTORY_LATEST
            INPUT_DRAFT INLINE_AUTO WORKBENCH_NAV LOCAL_BACKDROP SCROLL_FALLBACK SHARED_BACKDROP
            SCROLL_CAPTION SCROLL_CAPTION BACKDROP_COMPOSITION BACKDROP_COMPOSITION
        """.split())

    def test_each_stage_required_and_unique(self):
        result = self.result(preview=True)
        validate_preview(result, "NEXT_READY", "write")
        lines = result.stdout.splitlines()
        for index, marker in enumerate(lines):
            for mutation, changed in (("missing", lines[:index] + lines[index + 1:]),
                                      ("duplicate", lines + [marker])):
                with self.subTest(marker=marker, mutation=mutation), self.assertRaises(RuntimeError):
                    validate_preview(self.result(stdout="\n".join(changed)), "NEXT_READY", "write")

    def test_preview_rejects_changed_evidence(self):
        output = self.result(preview=True).stdout
        for witness, alternative in (("mode=write", "mode=read"), ("stableFocus=true", "stableFocus=false"),
                                     ("modernOnly=true", "modernOnly=false"), ("selected=131", "selected=130"),
                                     ('"nativeRestarts": 2', '"nativeRestarts": 1'),
                                     ('"intermediate": 2', '"intermediate": 1'),
                                     ('"projectionSampleCount": 1', '"projectionSampleCount": 0')):
            changed = output.replace(witness, alternative)
            with self.subTest(witness=witness), self.assertRaises(RuntimeError):
                validate_preview(self.result(stdout=changed), "NEXT_READY", "write")

    def test_malformed_payload(self):
        for payload in ("not-json", "[]", "null"):
            output = self.result().stdout.replace('{"burst": 1024}', payload)
            with self.subTest(payload=payload), self.assertRaises((RuntimeError, ValueError)):
                validate_run(self.result(stdout=output))

    def test_shutdown_claims_must_be_true(self):
        for key in ("nativeStopped", "processingStopped", "readerReleased"):
            output = self.result().stdout.replace(f'"{key}": true', f'"{key}": false')
            with self.subTest(key=key), self.assertRaises(RuntimeError):
                validate_run(self.result(stdout=output))

    def test_nonzero_exit_cannot_be_overridden_by_pass(self):
        with self.assertRaises(subprocess.CalledProcessError):
            validate_run(self.result(code=1))

    def test_warnings_are_retained_but_not_classified_as_errors(self):
        result = self.result(stderr="WARNING: Nodes with non-equal opposite anchors.")
        validate_run(result)
        self.assertIn("WARNING:", result.stderr)


if __name__ == "__main__":
    unittest.main()
