import hashlib
import json
import os
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from tools.n01.scan_routes import scan_author_slots, scan_routes
from tools.phase_a_e2e import MAX_BYTES, preflight


class PhaseARoutes(unittest.TestCase):
    def test_missing_route_fails_and_output_is_sorted(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "z.erb").write_text("z", encoding="utf-8")
            (root / "a.erb").write_text("a", encoding="utf-8")
            route_json = root / "routes.json"
            route_json.write_text(json.dumps({
                "format": "ETWKJ001",
                "routes": [
                    {"route": "z", "path": "z.erb"},
                    {"route": "missing", "path": "none.erb"},
                    {"route": "a", "path": "a.erb"},
                ]
            }), encoding="utf-8")
            result = scan_routes(root, route_json)
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual([item["route"] for item in result["present"]], ["a", "z"])
            self.assertEqual([item["route"] for item in result["missing"]], ["missing"])

    def test_duplicate_route_is_invalid(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "a.erb").write_text("a", encoding="utf-8")
            result = scan_routes(root, {"routes": [
                {"route": "same", "path": "a.erb"},
                {"route": "same", "path": "a.erb"},
            ]})
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual([item["reason"] for item in result["invalid"]],
                             ["duplicate-route", "duplicate-route"])

    def test_path_escape_is_invalid(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            result = scan_routes(root, {"routes": [
                {"route": "up", "path": "../outside.erb"},
                {"route": "absolute", "path": str(root.parent / "outside.erb")},
            ]})
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual({item["reason"] for item in result["invalid"]},
                             {"path-traversal", "path-outside-root"})

    def test_symlink_is_not_a_present_regular_file(self):
        with TemporaryDirectory() as folder, TemporaryDirectory() as outside:
            root = Path(folder)
            target = Path(outside) / "real.erb"
            target.write_text("real", encoding="utf-8")
            link = root / "link.erb"
            try:
                os.symlink(target, link)
            except OSError as exc:
                self.skipTest(f"symlink unavailable: {exc}")
            result = scan_routes(root, {"routes": [{"route": "link", "path": "link.erb"}]})
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual(result["invalid"][0]["reason"], "path-symlink")

    def test_preflight_accepts_matching_package_and_exact_size_ceiling(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "a.erb").write_text("a", encoding="utf-8")
            package = root / "candidate.etw"
            package.write_bytes(b"ETWKJ001\x00")
            digest = hashlib.sha256(package.read_bytes()).hexdigest()
            result = preflight(root, {"routes": [{"route": "a", "path": "a.erb"}]},
                               package, digest, True, MAX_BYTES)
            self.assertEqual(result["status"], "PASS")
            self.assertFalse(result["write_performed"])

    def test_preflight_rejects_size_above_ceiling(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "a.erb").write_text("a", encoding="utf-8")
            package = root / "candidate.etw"
            package.write_bytes(b"ETWKJ001\x00")
            digest = hashlib.sha256(package.read_bytes()).hexdigest()
            result = preflight(root, {"routes": [{"route": "a", "path": "a.erb"}]},
                               package, digest, True, MAX_BYTES + 1)
            self.assertEqual(result["status"], "FAIL")
            self.assertEqual(result["checks"]["size"]["reason"], "total-size-over-limit")

    def test_missing_evidence_is_unverified_not_pass(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "a.erb").write_text("a", encoding="utf-8")
            result = preflight(root, {"routes": [{"route": "a", "path": "a.erb"}]})
            self.assertEqual(result["status"], "UNVERIFIED")
            self.assertEqual(result["claims"]["baseline"], "UNVERIFIED")
            self.assertEqual(result["claims"]["live_machine"], "UNVERIFIED")

    def test_w4_missing_author_body_is_explicit(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            source = root / "ERB" / "author.erb"
            source.parent.mkdir()
            source.write_text("@EVENT\nPRINTFORM headless\n", encoding="utf-8")
            digest = hashlib.sha256(source.read_bytes()).hexdigest()
            (root / "sources.csv").write_text(
                "function_id,source_path,source_sha256,first_line,last_line,source_byte_start,source_byte_end,actor,author,entry,status\n"
                f"F001,{source.relative_to(root).as_posix()},{digest},1,2,0,{source.stat().st_size},1,A,slot,PACKED\n",
                encoding="utf-8",
            )
            (root / "missing.csv").write_text(
                "function_id,source_path,source_sha256,first_line,last_line,source_byte_start,source_byte_end\n",
                encoding="utf-8",
            )
            package = root / "package.json"
            package.write_text(json.dumps({"routes": [{
                "route": {"domain": "kojo", "actorNO": 1, "author": "A",
                          "eventClass": "event", "eventKey": "EVENT", "variant": ""},
                "target": {"block": 1, "node": 1},
            }]}), encoding="utf-8")
            inputs = root / "inputs.json"
            inputs.write_text(json.dumps({"slots": [{
                "domain": "kojo", "actorNO": 1, "author": "A", "slot": "slot",
                "menu_entry": "menu",
                "route": {"domain": "kojo", "actorNO": 1, "author": "A",
                          "eventClass": "event", "eventKey": "EVENT", "variant": ""},
                "source_path": "ERB/author.erb", "source_lines": [1, 2],
                "body_state": "empty", "public_dependencies": {"verified": True},
                "return_evidence": {"verified": True}, "cutout_evidence": {"verified": True},
            }]}), encoding="utf-8")
            result = scan_author_slots(package, root / "sources.csv", inputs)
            self.assertEqual(result["status"], "INPUT_INCOMPLETE")
            self.assertEqual(result["exit_code"], 2)
            self.assertEqual(result["summary"]["author_body_missing"], 1)
            self.assertEqual(result["slots"][0]["body_state"], "EMPTY_BODY")
            self.assertIn("AUTHOR_BODY_MISSING", result["slots"][0]["gaps"])

    def test_w4_duplicate_package_route_is_not_pass(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            source = root / "author.erb"
            source.write_text("@EVENT\nbody\n", encoding="utf-8")
            digest = hashlib.sha256(source.read_bytes()).hexdigest()
            (root / "sources.csv").write_text(
                "function_id,source_path,source_sha256,first_line,last_line,source_byte_start,source_byte_end,actor,author,entry,status\n"
                f"F001,author.erb,{digest},1,2,0,{source.stat().st_size},1,A,slot,PACKED\n",
                encoding="utf-8",
            )
            (root / "missing.csv").write_text(
                "function_id,source_path,source_sha256,first_line,last_line,source_byte_start,source_byte_end\n",
                encoding="utf-8",
            )
            route = {"domain": "kojo", "actorNO": 1, "author": "A",
                     "eventClass": "event", "eventKey": "EVENT", "variant": ""}
            package = root / "package.json"
            package.write_text(json.dumps({"routes": [
                {"route": route, "target": {"block": 1, "node": 1}},
                {"route": route, "target": {"block": 1, "node": 2}},
            ]}), encoding="utf-8")
            inputs = root / "inputs.json"
            inputs.write_text(json.dumps({"slots": [{
                **route, "slot": "slot", "menu_entry": "menu",
                "source_path": "author.erb", "source_lines": [1, 2],
            }]}), encoding="utf-8")
            result = scan_author_slots(package, root / "sources.csv", inputs)
            self.assertEqual(result["status"], "INPUT_INCOMPLETE")
            self.assertEqual(result["exit_code"], 2)
            self.assertIn("duplicate-package-route", {item["reason"] for item in result["invalid"]})


def test_w4_missing_ledger_provenance_blocks_present_slot():
    with TemporaryDirectory() as folder:
        root = Path(folder)
        source = root / "author.erb"
        source.write_text("@EVENT\nbody\n", encoding="utf-8")
        digest = hashlib.sha256(source.read_bytes()).hexdigest()
        header = (
            "function_id,source_path,source_sha256,first_line,last_line,"
            "source_byte_start,source_byte_end,actor,author,entry,status\n"
        )
        row = f"F001,author.erb,{digest},1,2,0,{source.stat().st_size},1,A,slot,PACKED\n"
        (root / "sources.csv").write_text(header + row, encoding="utf-8")
        missing_header = (
            "function_id,source_path,source_sha256,first_line,last_line,"
            "source_byte_start,source_byte_end,actor,author,entry\n"
        )
        missing_row = f"F001,author.erb,{digest},1,2,0,{source.stat().st_size},1,A,slot\n"
        (root / "missing.csv").write_text(missing_header + missing_row, encoding="utf-8")
        route = {
            "domain": "kojo", "actorNO": 1, "author": "A",
            "eventClass": "event", "eventKey": "EVENT", "variant": "",
        }
        package = root / "package.json"
        package.write_text(json.dumps({"routes": [{
            "route": route, "target": {"block": 1, "node": 1},
        }]}), encoding="utf-8")
        inputs = root / "inputs.json"
        inputs.write_text(json.dumps({"slots": [{
            **route, "slot": "slot", "menu_entry": "menu",
            "source_path": "author.erb", "source_lines": [1, 2],
            "body_state": "present",
            "body": {
                "text": "body", "author": "A", "route": route,
                "source": {"path": "author.erb", "lines": [1, 2]},
                "target": {"block": 1, "node": 1},
            },
            "public_dependencies": {"verified": True},
            "return_evidence": {"verified": True},
            "cutout_evidence": {"verified": True},
        }]}), encoding="utf-8")
        result = scan_author_slots(package, root / "sources.csv", inputs)
        assert result["slots"][0]["body_state"] == "PRESENT_BODY"
        assert result["slots"][0]["missing_ledger_provenance"] == ["F001"]
        assert "MISSING_SOURCE_UNVERIFIED" in result["slots"][0]["gaps"]
        assert result["present"] == []
        assert result["slots"][0]["first_gap"]["missing_ledger_provenance"] == ["F001"]


def _w4_tree(tmp_path, actor_folder, source_text):
    inputs = tmp_path / "inputs"
    inputs.mkdir()
    path = tmp_path / "ERB/口上・メッセージ関連/個人口上" / actor_folder / "fixture.ERB"
    path.parent.mkdir(parents=True)
    path.write_text(source_text, encoding="utf-8")
    header = "function_id,source_path,source_sha256,first_line,last_line,actor,author,entry,coverage_kind\n"
    (tmp_path / "sources.csv").write_text(header, encoding="utf-8")
    (tmp_path / "missing.csv").write_text(header, encoding="utf-8")
    return path


def _w4_scan(root):
    return scan_routes(package=root / "package.json", sources=root / "sources.csv",
                       inputs=root / "inputs", source=root)


def test_unsigned_default_is_menu_metadata_not_author_or_body(tmp_path):
    original = ("@M_KOJO_K159(ARG)\n#LOCALSIZE 1\n#LOCALSSIZE 1\nRETURN 1\n"
                "@M_KOJO_EVENT_K159_1\nPRINTL sample\n")
    path = _w4_tree(tmp_path, "159 先代", original)
    result = _w4_scan(tmp_path)
    assert result["invalid"] == [{"reason": "package-missing"}]
    slot, = result["slots"]
    assert (slot["author"], slot["display_label"], slot["slot"]) == ("", "初始剧本", "M_KOJO_K159")
    assert {"EVENT_ROUTE_MISSING", "AUTHOR_BODY_MISSING"} <= set(slot["gaps"])
    path.write_text(original.replace("RETURN 1", "RESULTS:1 = unexpected\nRETURN 1"), encoding="utf-8")
    assert {d["reason"] for d in _w4_scan(tmp_path)["invalid"]} >= {
        "declaration-author-invalid", "menu-author-invalid"}


def test_manifest_cannot_declare_its_own_unsigned_exception(tmp_path):
    path = _w4_tree(tmp_path, "159 先代", "@M_KOJO_K159(ARG)\nRETURN 1\n")
    (tmp_path / "inputs/slots.json").write_text(json.dumps({
        "derived_from_selector": True, "slots": [{
            "domain": "kojo", "actorNO": 159, "author": "", "eventClass": "event", "eventKey": "X",
            "slot": "M_KOJO_K159", "unsigned_default": True, "menu_entry": "初始剧本",
            "source_path": path.relative_to(tmp_path).as_posix(),
        }],
    }), encoding="utf-8")
    assert {d["reason"] for d in _w4_scan(tmp_path)["invalid"]} >= {
        "declaration-author-invalid", "menu-author-invalid"}


def test_parameter_root_uses_source_namespace_and_exact_package_author(tmp_path):
    entry = "M_KOJO_OwO_EVENT_K97_12"
    path = _w4_tree(tmp_path, "097 Seija/OwO", f"@M_KOJO_K97_1\nRETURN 1\n@{entry}(ARG,ARG:1)\nPRINTL event\n")
    with (tmp_path / "sources.csv").open("a", encoding="utf-8") as f:
        f.write(f"F040.012,{path.relative_to(tmp_path).as_posix()},{hashlib.sha256(path.read_bytes()).hexdigest()},"
                f"3,4,97,OwO,{entry},ORIGINAL_AUTHOR\n")
    missing, = _w4_scan(tmp_path)["w3_parameter_roots"]
    assert missing["registration"] == "UNVERIFIED"
    route = missing["route"]
    assert (route["actorNO"], route["author"], route["eventKey"]) == (97, "OwO", "M_KOJO_EVENT_K97_12")
    for author, expected in [("Other", "EVENT_ROUTE_MISSING"), ("OwO", "REGISTERED")]:
        (tmp_path / "package.json").write_text(json.dumps({"routes": [{
            "route": {**route, "author": author}, "target": [1, 9],
        }]}), encoding="utf-8")
        result = _w4_scan(tmp_path)
        item, = result["w3_parameter_roots"]
        assert item["registration"] == expected
        assert item["package_target"] == ({"block": 1, "node": 9} if author == "OwO" else None)
        assert "AUTHOR_BODY_MISSING" in result["slots"][0]["gaps"]


if __name__ == "__main__":
    unittest.main()


import csv
from collections import Counter
from types import SimpleNamespace
import pytest


@pytest.fixture(scope='module')
def w4_booklinks():
    from tools.n01.kojo_relink import plan
    studio = Path(__file__).resolve().parents[2]
    out = Path(os.getenv('PA_OUT', studio / 'ERATW-NEXT-work/phase-a'))
    src = Path(os.getenv('PA_SOURCE', studio / 'ERATW-NEXT/eraTW4.981-261127-SHISHASOSEI-ref'))
    inputs = Path(os.getenv('INPUT_ROOT', studio / 'ERATW-NEXT-inputs/phase-a'))
    if not ((out / 'W1/sources.csv').is_file() and (inputs/'04-events-123.csv').is_file() and src.is_dir()):
        pytest.skip('local frozen W1 / D6 / 4.981 not mounted')
    def rows(path):
        with path.open(encoding='utf-8-sig', newline='') as f:
            return list(csv.DictReader(f))
    return src, plan(src, rows(out/'W1/sources.csv'), rows(inputs/'04-events-123.csv'))


def test_w4_relink_frozen_coverage_and_directed_sharing(w4_booklinks):
    _, links = w4_booklinks
    audited = [(r, kind) for r, kind in links.rows.values() if r['coverage_kind'] != 'ORIGINAL_AUTHOR']
    c = Counter(kind for r, kind in audited if r['coverage_kind'] == 'NO_BOUND_TARGET')
    fairies = Counter(int(r['actor']) for r, _ in audited if int(r['actor']) in (5,6,7))
    assert len(audited) + sum(links.held.values()) == 1123
    assert (c['file-helper'], c['irai-root'], c['irai-child'], c['shared-helper']) == (221, 19, 189, 8)
    assert fairies == {5:125, 6:35, 7:28}
    assert links.held == {'owner':22, 'D6':8}
    print(f'W1: {len(audited)} independently source-bound; {dict(links.held)} retained')


def test_w4_relink_author_collision_and_quoted_fake_call(tmp_path):
    from tools.n01.kojo_relink import plan
    def item(actor, author, lines):
        p = f'ERB/口上・メッセージ関連/個人口上/{actor:03} Test/{author}/test.erb'
        path = tmp_path / p
        path.parent.mkdir(parents=True, exist_ok=True)
        raw = lines.encode()
        path.write_bytes(raw)
        return p, raw
    p, raw = item(1,'current','@START\nCALL HELPER\n@HELPER\nRETURN 1\n')
    foreign, _ = item(2,'other','@START\nCALL HELPER\n')
    row = dict(function_id='S.1', status='MISSING', coverage_kind='NO_BOUND_TARGET',
               source_sha256_verified='True', source_rows_verified='True', evidence='direct', actor='1',
               author='current', source_path=p, entry='HELPER', source_sha256=hashlib.sha256(raw).hexdigest(),
               first_line=3,last_line=4,source_byte_start=raw.index(b'@HELPER'),source_byte_end=len(raw))
    get = lambda origin: plan(tmp_path,[dict(row, activity_evidence=f'call:{origin}:2:start->helper')])
    assert get(p).sites == {(p,2,'helper'):(p,3)}
    assert not get(foreign).sites and not get(foreign).rows
    item(1,'current','@START\nPRINTL HELPER()\n@HELPER\nRETURN 1\n')
    raw=(tmp_path/p).read_bytes()
    row.update(source_sha256=hashlib.sha256(raw).hexdigest(),source_byte_start=raw.index(b'@HELPER'),source_byte_end=len(raw))
    assert not get(p).rows


def test_parameter_root_w4_relink_delivers_original_sender_operands(w4_booklinks):
    from tools.n01.kojo_relink import INPUTS, SENDER, frame_adapter
    from tools.n01.kojo_core import CoreProgram
    from tools.n01.compiler import Span
    from tools.n01.terms import Parameter, Slot, Literal
    _, links = w4_booklinks
    params = Counter()
    for key,(ln,loc) in links.senders.items():
        if key[3] != 'event':
            continue
        r,_=links.rows[loc]
        banks = tuple(bank for bank,_ in INPUTS[ln]) or ('ARG',)
        params[banks] += 1
        u = SimpleNamespace(name=r['entry'].casefold(), source_name=r['entry'], method=None,
            header=SimpleNamespace(line=loc[1]), params=tuple(
                Parameter(Slot(b,(i,)),Literal('') if b=='ARGS' else 0) for i,b in enumerate(banks)))
        src = SimpleNamespace(path=loc[0],digest=r['source_sha256'])
        actual = tuple(Slot(b,(i,)) for b,i in INPUTS[ln])
        call = links.bind(SENDER,ln,key,actual,src,u)
        assert call.name == r['entry'].casefold() and call.args == actual
        assert call.values_for(u.params) == (actual or (0,))
        typed = tuple(2 if b == 'ARGS' else 1 for b in banks)
        body = CoreProgram((),1,u.source_name,17,typed,1)
        wrapper, layout = frame_adapter(links,key,src,u,body,81,Span(ln,0,4))
        dispatch = wrapper.nodes[0].value
        assert wrapper.parameters == () and dispatch.target == (17,1)
        assert tuple(a.type for a in dispatch.args) == typed and layout == INPUTS[ln]
        assert tuple(a.value for a in dispatch.args) == (tuple(range(1,len(actual)+1)) or (0,))
        wrong = (key[0], key[1], 'other author', *key[3:])
        assert links.bind(SENDER,ln,wrong,actual,src,u) is None
        assert links.bind(SENDER,ln+1,key,actual,src,u) is None
    assert params == {('ARG','ARG'):27, ('ARGS','ARG','ARG'):7, ('ARG',):1}


def test_w4_relink_preserves_zero_argument_publication_and_irai_scoping():
    from tools.n01.kojo_relink import Relinks, book, install
    from tools.n01.compiler import Unit, Op, Span
    from tools.n01.terms import FormCall, Format, Parameter, Slot
    p = 'ERB/口上・メッセージ関連/個人口上/023 Youmu/Author/request.erb'
    loc, page = (p,1), (p,12)
    name = 'm_kojo_demo_irai_k23'
    text = Slot('ARGS',(0,)); num = Slot('ARG',(0,)); args = (text,text,num)
    params = tuple(Parameter(v, 0 if v == num else None) for v in args)
    at=Span(4,20,60)
    op=Op('try-form-args',FormCall(Format(('M_KOJO_DEMO_IRAI_',num,'_K23')),args),at)
    UNIT = lambda n,line,ops=(): Unit(n,Span(line,0,9),ops,(),params=params,source_name=n.upper())
    root=UNIT(name,1,(op,)); kid=UNIT('m_kojo_demo_irai_7_k23',12)
    other=p.replace('/Author/','/Other/')
    src=lambda path: SimpleNamespace(path=path,digest='d')
    inventory = SimpleNamespace(units=[(src(p),root,None),(src(p),kid,None),
               (src(other),UNIT('m_kojo_demo_irai_8_k23',20),None)], scopes={l:book(l[0]) for l in (loc,page)},
               events={page:('wrong',)}, owners={loc:(23,'Author'),page:(23,'Author')}, source_ranges={},
               original_intervals=(), shared_edges={})
    links=Relinks()
    for l,u,role in ((loc,root,'irai-root'),(page,kid,'irai-child')):
        links.rows[l]=(dict(source_sha256='d',source_path=p,actor=23,author='Author',function_id=u.name,
                        first_line=l[1],last_line=l[1],source_byte_start=0,source_byte_end=9,entry=u.source_name),role)
    install(inventory,links)
    revised, = inventory.units[0][1].ops
    assert revised.value == op.value and revised.kind == op.kind
    assert revised.routes == ((kid.name, ('pass','pass','pass')),)
    assert not inventory.events  # children are callee-only; nothing invokes them as zero-arg roots


def test_w4_relink_tier_preserves_actual_parent_and_inactive_command(w4_booklinks):
    src, links = w4_booklinks
    assert len(links.tier_sources) == 26
    c=Counter(tag for tag,_ in links.tier.values())
    assert c == {'command':6,'parent':14,'external':3,'custom-scom':2,'config':1}
    for tag, edge in links.tier.values():
        if tag == 'command':
            assert edge and all(row[2] == 'disabled' for row in edge)
    assert any(n == 'm_kojo_message_com_k11_81_1' for tag,edges in links.tier.values()
               if tag=='parent' for _,_,n in edges)
    assert any(n == 'kojo_update_k151' for tag,edges in links.tier.values()
               if tag=='config' for _,_,n in edges)



def test_parameter_root_w4_relink_v1_frame_gate(w4_booklinks):
    from tools.n01.binary_pack import encode_programs
    from tools.n01.binary_verify import verify_package
    from tools.n01.compiler import Op, Span, Unit
    from tools.n01.kojo_candidate import FullInventory
    from tools.n01.kojo_core import CoreNode, CoreProgram, CoreExpr, Entry, Return
    from tools.n01.kojo_relink import INPUTS, SENDER, SENDER_SHA, register_frame_routes
    from tools.n01.terms import Parameter, Slot
    src, links = w4_booklinks
    # Real event route identities and sender origins; small native bodies isolate the ABI.
    selected = {k:loc for k,(ln,loc) in links.senders.items() if k[3]=='event' and ln in (196,498)}
    a = next(k for k in selected if links.senders[k][0]==196)
    z = next(k for k in selected if links.senders[k][0]==498)
    keys = (a,z)
    source = lambda p,d: SimpleNamespace(path=p,digest=d)
    sender = source(SENDER,SENDER_SHA)
    offsets=[0]
    for raw in (src/SENDER).read_bytes().splitlines(keepends=True):
        offsets.append(offsets[-1]+len(raw))
    span=lambda ln: Span(ln, offsets[ln-1],offsets[ln]-2)
    title = Unit('system_title',span(1),(),(),source_name='SYSTEM_TITLE')
    entry = Unit('kojo_message',span(2),tuple(Op('try-form',None,span(links.senders[k][0])) for k in keys),
                 (),source_name='KOJO_MESSAGE')
    units=[(sender,title,None),(sender,entry,None)]
    for k in keys:
        row,_=links.rows[selected[k]]
        head=Span(int(row['first_line']),int(row['source_byte_start']),int(row['source_byte_start'])+1)
        params=tuple(Parameter(Slot('ARG',(i,)),0) for i in range(2 if k==a else 1))
        units.append((source(selected[k][0],row['source_sha256']),Unit(row['entry'].lower(),head,(),(),
                            params=params,source_name=row['entry']),None))
    inv=FullInventory((),units,[],{}, {}, {},{}, {},True)
    inv.w4_links=links
    inv.w4_sender_keys={k:selected[k] for k in keys}
    originals, provenance=[],{}
    for i,(s,u,_) in enumerate(units,1):
        types=(1,)*len(u.params)
        result=int(i>2)
        expr=CoreExpr(int(bool(result)),0 if result else None,(),result)
        node=CoreNode(6,(u.header,),Entry(1,0,types),Return(result,expr))
        originals.append(CoreProgram((node,),1,u.source_name,i,types,result))
        provenance[i]={u.header:[(s.path,s.digest,u.header)]}
    routes=[]
    cold, programs, _ = register_frame_routes(inv,originals,provenance,routes)
    assert [k for k,_ in routes] == [z]  # this sender genuinely omits its argument
    hot=[]
    _, programs, prov=register_frame_routes(inv,originals,provenance,hot,[(a,SENDER_SHA,196,INPUTS[196])])
    assert {k for k,_ in hot} == set(keys) and len(inv.units)==4
    blob=encode_programs(programs,prov,routes=[(k,programs[b-1].source_name) for k,b in hot])
    assert verify_package(blob,native=True,tables=())['packageSha256'] == hashlib.sha256(blob).hexdigest()
