"""Only mock child processes and temporary candidates; never signs the actual game."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys

from tools.signoff import run_phase_a_signoff as r


def candidate(tmp, monkeypatch):
    pack = tmp/"native.etw"
    pack.write_bytes(b"ETWKJ001fixture")
    pin = hashlib.sha256(pack.read_bytes()).hexdigest()
    mounted = tmp/"bundle/mount/n01/native.etw"
    mounted.parent.mkdir(parents=True)
    mounted.write_bytes(pack.read_bytes())
    Path(str(pack)+".report.json").write_text('{"bootable": true}')
    reference = tmp/"ref.py"
    reference.write_text("# mock")
    monkeypatch.setenv("PA_REF", str(reference))
    monkeypatch.setenv("PA_BUNDLE", str(tmp/"bundle"))
    for k in ("PA_LOADER_PROBE","PA_STORY_OFFSET"): monkeypatch.delenv(k, raising=False)
    return pack, pin


def cold(): return dict(unvisitedBytes=0,firstTouchBytes=18,revisitMatched=True)


def bad(pin):
    return [dict(mutation=k,motherSha256=pin,firstError=v,runtimeWrites=0) for k,v in (("truncate127","PACK_BOUNDS"),("flipBlock","PACK_DIGEST"),("major2","PACK_VERSION"),("cap63","PACK_CAPABILITY"),("nodeFlags2","PACK_DECODE"))]


def bench(stage, pin):
    hot = dict(status="PASS",complete=True,projection_samples_ms=[1],projection_samples_dropped=0,
               dropped=0,pattern_history_evictions=0,probePoints=["route.lookup.hit","route.parameter-preparation",
               "pattern-cache.lookup","pattern-cache.construct"],route_hits=1,route_preparations=1,route_reused=1,
               constant_requests=1,steady_misses=0,dynamic_changes=1,route_misses=1,unexpectedStacks=[],
               unclassifiedRouteStacks=[],constant_hits=1,constant_regex_constructions=0,route_bytes=0)
    hot.update({f"route_{k}_{v}":0 for k in ("temp_dictionary","temp_array","concat_key") for v in ("bytes","allocations")})
    rows=[]
    for entry in ("developer","mounted"):
        for i in range(1,6):
            k=f"{entry}-{i}"
            raw=dict(mode="full",entry=entry,round=i,stage=stage,packageSha256=pin,legacyFallbacks=0,stringReinterpretations=0)
            if i == 1 and stage == "baseline":
                raw["coldPrivate"] = cold()
                if entry == "developer": raw["badPackages"] = bad(pin)
            rows.extend([dict(status="RAW",reason="observer",sample=raw),dict(status="RAW",reason="hot path",sample=hot),
                         dict(status="PAIR",reason=k,T_host=800 if i==1 else 450,T_full=1100 if i==1 else 750,T_kojo=300,B="FAIL" if i==1 else "PASS"),
                         dict(status="RESIDENT",reason=k,stableMax=314572800)])
            if i==1: rows.append(dict(status="OPTIMIZE_HOST",reason=k,cause="driver warm-up",stages={"draw":3},rerun=["observer"]))
    rows.append(dict(status="PASS",reason="container",failures=[],missing=[],B="FAIL",B_exempt=True,B_failed=["developer-1","mounted-1"]))
    return rows


def route(pin):
    return dict(status="PASS",exit_code=0,denominator=dict(actual=r.DENOMINATOR,match=True),
                summary=dict(author_body_missing=0,slots=204,present=204,missing=0,invalid=0,package_identity=dict(packageSha256=pin)),
                slots=[dict(actorNO=159,slot="M_KOJO_K159",author="",author_kind="BUILTIN_UNSIGNED",display_label="初始剧本")]
                      + [dict(actorNO=(i%137)+1,slot=f"M_KOJO_K{i}",author="author") for i in range(203)],
                w3_parameter_roots=[dict(function_id=k,registration="REGISTERED",package_target={"block":4,"node":2})
                                    for k in r._W3_PARAMETER_ROOT_IDS])


def story():
    scenes=[*r.ACTIONS,"gui-120/default","gui-120/overseas","gui-97/1","gui-72/0"]
    return dict(status="PASS",seeds=list(r.SEEDS),completed=[f"{s}/{n}" for n in r.SEEDS for s in scenes]+["U70728-byte"])


def standins(tmp, monkeypatch, responses):
    actual = subprocess.Popen
    calls=[]
    def start(argv, **kwargs):
        if "--stage" in argv: key=argv[-1]
        else: key={"tools.signoff.asset_budget_audit":"budget","tools.n01.scan_routes":"routes",
                   "tools.signoff.live_bridge":"live"}[argv[argv.index("-m")+1]]
        calls.append(key)
        rc, data=responses[key]
        payload="\n".join(json.dumps(i) for i in data) if isinstance(data,list) else json.dumps(data)
        script=tmp/(key+".py")
        script.write_text(f"print({payload!r})\nraise SystemExit({rc})",encoding="utf8")
        return actual([sys.executable,"-B",str(script)],**kwargs)
    monkeypatch.setattr(subprocess,"Popen",start)
    return calls


def test_signed_subcommands_and_host_only_overrun(tmp_path,monkeypatch):
    pack,pin=candidate(tmp_path,monkeypatch)
    responses={s:(0,bench(s,pin)) for s in ("baseline","final")}
    responses.update(budget=(0,dict(status="PASS",total_upper_bound_bytes=171000000,headroom_bytes=0)),
                     routes=(0,route(pin)),live=(0,story()))
    calls=standins(tmp_path,monkeypatch,responses)
    out=tmp_path/"signoff"
    argv=["--package",str(pack),"--expected-sha256",pin,"--out",str(out),"--story",str(tmp_path/"real.story"),"--offset","43"]
    assert r.main(argv)==0
    receipt=json.loads((out/"signoff.json").read_text(encoding="utf8"))
    assert calls==["budget","baseline","routes","final","live"]
    assert receipt["status"]=="PASS" and len(receipt["gates"])==6
    entry=receipt["gates"]["W3-W5-performance"]["evidence"][1]["evidence"]["host"]["mounted-1"]
    assert entry["B"]=="FAIL" and entry["T_host"]==800 and "driver warm-up" in (out/"signoff.md").read_text(encoding="utf8")


def test_b_failure_dominates_missing_final(tmp_path,monkeypatch):
    pack,pin=candidate(tmp_path,monkeypatch)
    base=bench("baseline",pin)
    next(x for x in base if x.get("status")=="PAIR")["T_host"]=650
    next(x for x in base if x.get("status")=="RESIDENT")["stableMax"]=314572801
    calls=standins(tmp_path,monkeypatch,dict(budget=(0,dict(status="PASS",total_upper_bound_bytes=5,headroom_bytes=170999995)),
                baseline=(0,base),routes=(2,{"status":"INPUT_INCOMPLETE","invalid":["ledger missing"]})))
    out=tmp_path/"r"
    assert r.main(["--package",str(pack),"--expected-sha256",pin,"--out",str(out)])==1
    g=json.loads((out/"signoff.json").read_text(encoding="utf8"))["gates"]
    assert g["W3-W5-performance"]["status"]=="FAIL" and g["W4-routes"]["status"]=="UNVERIFIED"
    assert "resident" in g["W3-W5-performance"]["evidence"][0]["evidence"]["failed"]
    assert "final" not in calls and "live" not in calls


def test_real_mother_and_five_specific_first_errors():
    pin="a"*64
    # Standalone authorized loader observations, not generic green unit tests.
    d=dict(status="PASS",packageSha256=pin,coldPrivate={k:cold() for k in ("developer","mounted")},badPackages=bad(pin))
    def loader(): return r.measure({"baseline":(2,[]),"final":(2,[])},pin,(0,d))[0]["evidence"][-1]["status"]
    assert loader()=="PASS"
    d["badPackages"][2]["motherSha256"]="fixture"
    assert loader()=="UNVERIFIED"
    d["badPackages"][2].update(motherSha256=pin,firstError="PACK_DIGEST")
    assert loader()=="FAIL"


def test_scan_and_cp932_require_specific_evidence():
    d=route("pin")
    d["w3_parameter_roots"][0]["registration"]="EVENT_ROUTE_MISSING"
    assert r.contract("routes",0,d,"pin")["status"]=="FAIL"
    d=route("pin")
    d["slots"][0]["author"]="初始剧本"
    assert r.contract("routes",0,d,"pin")["status"]=="FAIL"
    paired=story()
    paired["completed"].remove("U70728-byte")
    assert r.contract("live",0,paired,"pin")["status"]=="UNVERIFIED"


def test_dry_run_and_missing_real_inputs_start_no_program(tmp_path,monkeypatch):
    monkeypatch.delenv("PA_REF",raising=False)
    monkeypatch.delenv("PA_BUNDLE",raising=False)
    monkeypatch.setattr(subprocess,"Popen",lambda *a,**k: (_ for _ in ()).throw(AssertionError("subprocess launched")))
    out=tmp_path/"dry"
    argv=["--package",str(tmp_path/"native.etw"),"--out",str(out)]
    for flags in (["--dry-run"],[]):
        assert r.main(argv+flags)==2
        report=json.loads((out/"signoff.json").read_text(encoding="utf8"))
        assert [v["status"] for v in report["gates"].values()]==["UNVERIFIED"]*5+["PASS"]
        assert "tools.signoff.live_bridge" in report["commands"]["live"] and report["dry_run"]==bool(flags)
