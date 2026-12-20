"""One production-package acceptance path, with disposable player data."""
from pathlib import Path
import subprocess
import sys
import time

def probe(bundle, source, scratch, engine):
    sys.path.insert(0, str(source))
    from tools.n01 import launch
    from tools.native_client import NativeClient

    data = scratch / "atlas-profile"
    data.mkdir()
    endpoint = data / "endpoint.json"
    mount = bundle / "mount"
    media = mount / "media"
    runtime = bundle / "runtime/dotnet"
    with launch.prepare(mount / "tables", mount / "n01/native.json", data / "saves") as staged:
        # This is the shipping pack, not an injected environment fixture.
        staged.verify()
        env = {**staged.env, "DOTNET_ROOT": str(runtime), "DOTNET_ROOT_X64": str(runtime),
               "DOTNET_MULTILEVEL_LOOKUP": "0", "ERATW_N01_LOCAL_LARGE_PACK": "384"}
        host = bundle / "host"
        cmd = [str(engine), "--headless", "--path", str(host), "res://Next/NextWorkbench.tscn", "--",
               f"--game-root={staged.game}", f"--next-media={media}", f"--next-watch={media / 'watch.json'}",
               "--next-region=n01-tw-a-4910", "--next-h07-live-preview", "--next-scroll",
               "--next-trial-acceptance", f"--next-control={endpoint}"]
        log = scratch / "atlas.log"
        with log.open("wb") as output, subprocess.Popen(cmd, env=env, cwd=host, stdout=output,
                                                            stderr=subprocess.STDOUT) as proc:
            deadline = time.monotonic() + 360
            try:
                client = None
                prev = -1

                def wait(test):
                    nonlocal client
                    while time.monotonic() < deadline and proc.poll() is None:
                        if endpoint.is_file():
                            if client is None:
                                client = NativeClient(endpoint, timeout=8)
                            try:
                                frame = client.observe().get("frame")
                                if frame and frame.get("RequestId", -1) >= 0 and test(frame):
                                    return frame
                            except (TimeoutError, ConnectionError):
                                pass  # Read retry only; never retransmit a choice.
                        time.sleep(.12)
                    raise RuntimeError(f"Production atlas flow stalled; last accepted request {prev}; game exit {proc.poll()}")

                def native(frame, value):
                    nonlocal prev
                    result = client.submit(frame, value)
                    if not result.get("queued"):
                        raise RuntimeError(f"Native action not accepted by frame {frame['RequestId']}")
                    prev = frame["RequestId"]

                def expected(frame, value, source_function=None):
                    options = [(i, x) for i, x in enumerate(frame["Choices"])
                               if x["Value"] == value and
                               (source_function is None or (x.get("Source") or {}).get("Function") == source_function)]
                    assert len(options) == 1
                    return options[0][0]

                def atlas(frame, value, choice_source, expected_art):
                    nonlocal prev
                    idx = expected(frame, value, choice_source)
                    for _ in range(30):
                        seen = client.request("trial_acceptance", action="snapshot")
                        if seen.get("request") == frame["RequestId"] and seen.get("ready") and seen.get("atlas"):
                            break
                        time.sleep(.10)
                    assert seen.get("ready") and seen.get("atlas") and seen.get("atlasArt"), "not the illustrated atlas"
                    assert seen.get("mapSource") == expected_art and value in seen.get("actions", []), "missing real atlas action"
                    result = client.request("trial_acceptance", action="move", index=idx,
                                            request=frame["RequestId"], revision=frame["Revision"])
                    assert result.get("ok"), "atlas did not dispatch its native choice"
                    prev = frame["RequestId"]
                    next_frame = wait(lambda f: f["RequestId"] > prev)
                    ack = next_frame.get("Receipt") or {}
                    assert (ack.get("SessionId"), ack.get("RequestId"), ack.get("Revision"),
                            ack.get("DecisionId"), ack.get("Value"), ack.get("Outcome")) == (
                                frame["SessionId"], prev, frame["Revision"], frame["DecisionId"],
                                value, "handled"
                            ), f"Missing matching native consumption for atlas action {value}"
                    return next_frame

                stage = ""
                for _ in range(50):
                    frame = wait(lambda f: f["RequestId"] > prev)
                    fun = frame["FunctionName"]
                    if fun == "SET_MAINHOME":
                        break
                    labels = [(o["Value"], o["Label"].strip()) for o in frame["Choices"]]
                    if fun == "SYSTEM_TITLE":
                        value = "0"
                    elif fun == "ASK_YN" and labels == [("0", "[那当然]"), ("1", "[再想想]")]:
                        value = "0"
                    elif fun == "ASK_YN" and labels == [("0", "[是]"), ("1", "[否]")]:
                        value = "0" if stage == "CUSTOM_TERMINAL" else "1"
                    elif fun == "ASK_CHOICES" and any(v == "0" and "START" in label for v, label in labels):
                        value = "0"
                    elif fun == "NEWGAME_MAKE_ANATA" and frame["InputType"] in ("EnterKey", "AnyKey"):
                        value = ""
                    elif fun == "CUSTOM_TERMINAL":
                        value = "9999"
                    elif fun == "DEFAULT_MAP_COLOR" and any(v == "0" and "自由滑动" in label for v, label in labels):
                        value = "0"
                    else:
                        raise RuntimeError(f"Unexpected production start wait {fun}")
                    if value:
                        expected(frame, value)
                    native(frame, value)
                    stage = fun
                else:
                    raise RuntimeError("No production region selection")
                assert frame["TimeoutMs"] <= 0
                # This wait previously became obsolete after 80 ms.
                time.sleep(1.25)
                current = wait(lambda f: True)
                assert current["RequestId"] == frame["RequestId"] and current["Revision"] == frame["Revision"]
                # Inspect the last real region offer, then return to the shrine
                # without conflating either region preview with home confirmation.
                moon = atlas(current, "2010", "SET_MAINHOME", "00.jpg")
                assert moon["FunctionName"] == "SET_MAINHOME" and moon["Region"]["Current"]["Area"] == 10
                shrine = atlas(moon, "2000", "SET_MAINHOME", "10.jpg")
                assert shrine["FunctionName"] == "SET_MAINHOME" and shrine["Region"]["Current"]["Area"] == 0
                atlas(shrine, "1999", "SET_MAINHOME", "00.jpg")

                for _ in range(5):
                    frame = wait(lambda f: f["RequestId"] > prev)
                    if frame["FunctionName"] == "引っ越し初期位置設定":
                        break
                    assert frame["InputType"] in ("EnterKey", "AnyKey") and not frame["Choices"]
                    native(frame, "")
                else:
                    raise RuntimeError("Did not reach production residence selection")
                assert frame["TimeoutMs"] <= 0
                shown = client.request("trial_acceptance", action="snapshot")
                available = set(shown.get("actions", []))
                assert {"0", "1997", "5", "9", "58"} <= available and "22" not in available
                atlas(frame, "0", "引っ越し初期位置設定", "00.jpg")

                for _ in range(22):
                    frame = wait(lambda f: f["RequestId"] > prev)
                    fun = frame["FunctionName"]
                    room = (frame.get("Region") or {}).get("Current") or {}
                    choices = {o["Value"] for o in frame["Choices"]}
                    if (room.get("Day") == 1 and room.get("Room") == 53 and (room.get("Time") or 0) >= 420
                        and {"400", "405"} <= choices and fun != "COM400"):
                        break
                    if fun == "ASK_CHOICES" and "100" in choices:
                        native(frame, "100")
                    elif fun == "ASK_YN" and {"0", "1"} <= choices:
                        native(frame, "1")
                    elif frame["InputType"] in ("EnterKey", "AnyKey") and not choices:
                        native(frame, "")
                    elif "100" in choices:
                        native(frame, "100")
                    else:
                        raise RuntimeError(f"Unexpected wait before Day 1 gameplay: {fun}")
                else:
                    raise RuntimeError("Day 1 gameplay not reached")
                native(frame, "400")
                frame = wait(lambda f: f["RequestId"] > prev and f["FunctionName"] == "COM400")
                assert frame["TimeoutMs"] <= 0
                atlas(frame, "22", "DRAW_COLOREDMAP", "00.jpg")
                moved = wait(lambda f: f["RequestId"] > prev and (
                             ((f.get("Region") or {}).get("Movement") or {}).get("Destination") == 22
                             or ((f.get("Region") or {}).get("Current") or {}).get("Room") == 22))
                assert moved["RequestId"] > prev
                assert client.request("close").get("ok")
                assert proc.wait(timeout=15) == 0
                print("ERATW_ATLAS_P0_PASS dynamic_new_game=1 graphics=1 residence=53 day=1 destination=22")
            except Exception:
                if proc.poll() is None:
                    proc.kill()
                    proc.wait()
                # Keep the log of this private isolated session outside the artifact.
                print(log.read_text(encoding="utf-8", errors="replace")[-6000:])
                raise
