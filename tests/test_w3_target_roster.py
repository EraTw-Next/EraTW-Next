"""Bind native TARGET and private rosters to the same two original REF procedures."""
from dataclasses import replace
from hashlib import sha256
import os
from pathlib import Path
import pytest

from tests.n01_linked import original_scripts
from tools.n01 import batch, binary_pack as bp
from tools.n01.binary_verify import verify_package
from tools.n01.kojo_candidate import FullInventory
from tools.n01.w3_boot22_io_gfx import ROSTER, ROSTER_FUNC
from tools.n01.w3_f0d1 import QOL
from tools.n01.terms import BorrowedIntVector, Slot

COMMON = 'ERB/COMMON.ERB'
MAKE = 'ERB/CHARA_LIST.ERB'
OBJECT = 'ERB/OBJ/CLASS/METH_キャラリスト.ERB'
ENTRIES = {
    COMMON: ('targetset_check', 'check_chara', 'charasort_ex'),
    MAKE: ('make_chara_list',),
    QOL: ('qol_sort_list',),
    OBJECT: ('fキャラリスト33',),
    'ERB/OBJ/GETOBJ.ERB': ('objname_to_id',),
    'ERB/魔改内容/qol/qol_OBJ.ERB': ('getmeth_int', 'getmeth_str', 'getmeth_objname_to_id', 'obj_name_key'),
    'ERB/OBJ/TEMPVAR.ERB': ('temp_stock', 'temp_int', 'temp_get', 'temp_re_int', 'temp_varclear'),
    'ERB/ステータス表示関連/PRINT_TALENTNAME.ERB': ('get_tribename', 'is_vampire'),
    'ERB/fromEN/QOL/QoL_Misc.ERB': ('qol_is_in_recovery',),
    'ERB/fromEN/PREGNANCY/Add_PregnancyTypes.ERB': ('pregnancy_egglayer',),
}
PUBLIC = ('public', bp.PUBLIC)


def roster(root, selected=0, *, menu=False):
    entries = ENTRIES | ({ROSTER: ('show_chara_list_dt',)} if menu else {})
    extra = {ROSTER_FUNC, 'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB',
             'ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT_個別処理.ERB'} if menu else set()
    raw, manifest, symbols, package = original_scripts(root, entries.keys() | extra)
    title = 'ERB/TargetEntry.ERB'
    shared = ('CHRLIST:309 = 71\nCALL SHOW_CHARA_LIST_DT("TARGET列表")\n'
              'TFLAG:106 = CHRLIST:0*100+CHRLIST:1*10+CHRLIST:2+CHRLIST:309\n') if menu else ''
    raw[title] = ('@SYSTEM_TITLE\n#DIM DYNAMIC L_ID\n#DIM DYNAMIC PEOPLE, 300\n#DIM DYNAMIC FOUND\n'
                  f'TARGET:0 = {selected}\nTFLAG:104 = 0\nTARGET:298 = 99\nCALL TARGETSET_CHECK("")\n'
                  'CALL MAKE_CHARA_LIST("TARGET列表", L_ID, PEOPLE, FOUND)\n'
                  'CALL QOL_SORT_LIST(1075, PEOPLE, FOUND)\n'
                  'TFLAG:105 = PEOPLE:0*100+PEOPLE:1*10+PEOPLE:2\n'
                  f'{shared}RETURN TARGET:0*10000+TARGET:1*1000+TARGET:2*100+TARGET:3*10+TARGET:299\n').encode()
    manifest[title] = batch.Source(title, sha256(raw[title]).hexdigest(), 'utf-8')
    files = {}
    for path, names in (entries | {title: ('system_title',)}).items():
        units = batch.lower(raw[path], author=False, aliases={}, symbols=symbols, source_path=path)
        files[path] = tuple(u for u in units if u.name in names)
        if path == ROSTER:
            # The menu is a caller only. Keep the complete borrower and all
            # its static dependencies, including the dynamic lookup methods.
            caller, = files[path]
            files[path] = (replace(caller, ops=tuple(o for o in caller.ops if o.at.line == 254)),)
        assert {u.name for u in files[path]} == set(names)
    order = (title, *batch.engine_order(root, set(entries), sorted_mode=False))
    linked = batch.bind(files, package=package, sources=raw, writer_symbols=symbols, engine_order=order)
    rows = [(manifest[p], u, None) for p, group in linked.items() for u in group]
    assert not any(u.issues for _, u, _ in rows)
    scopes = {(s.path, u.header.line): PUBLIC for s, u, _ in rows}
    return FullInventory(tuple(manifest.values()), rows, [], {}, {}, {}, {}, {}, True, symbols=symbols,
                         scopes=scopes, public_actor_nos=dict.fromkeys(scopes, bp.PUBLIC))


@pytest.fixture(scope='module')
def inventory():
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the original TARGET roster chain')
    return roster(Path(root))


def test_target_method_assigns_once_on_entry_and_requires_an_actual():
    from tools.n01.kojo_core import lower_units
    from tools.n01.symbols import BUILTINS, Symbols
    from tools.n01.terms import Method

    raw = (b'@SYSTEM_TITLE\nRETURN CaptureTarget(TARGET+1)\n'
           b'@CaptureTarget(TARGET)\n#FUNCTION\nRETURNF TARGET\n')
    sym = Symbols(native=True, game=True, engine_ordered=True, macro_names=set(),
                  methods={'capturetarget'}, builtins=BUILTINS)
    caller, method = batch.lower(raw, author=False, aliases={}, symbols=sym)
    assert not caller.issues and not method.issues
    sizes = bp._SystemFrameSizes({'LOCAL': 50, 'LOCALS': 50}, {'TARGET': 300})
    body = bp._frame_unit(method, defaults=sizes, symbols=sym)
    grants = bp.read_requirements([(1, caller), (2, body)])
    _, callee = lower_units((caller, body), bindings=grants)
    write, result = callee.nodes
    assert write.entry.flags == 1 and write.sources == (method.header,)
    assert grants[write.value.capability - 1].name == 'write.TARGET'
    assert [(a.tag, a.value) for a in write.value.args] == [(1, 0), (5, 1)]
    read = result.value.value
    assert read.tag == 4 and grants[read.value - 1].name == 'TARGET'

    omitted = replace(caller, ops=(caller.ops[0]._replace(value=Method(method.name, ())),))
    with pytest.raises(ValueError, match='required TARGET actual'):
        lower_units((omitted, body), bindings=grants)
    with pytest.raises(ValueError, match='unbound TARGET parameter'):
        lower_units((caller, replace(body, ops=body.ops[1:])), bindings=grants)
    player = replace(method, params=(method.params[0]._replace(dest=Slot('PLAYER', (0,))),))
    with pytest.raises(ValueError, match='CAPABILITY_DENIED: foreign system frame'):
        bp._frame_unit(replace(method, author=True), defaults=sizes, symbols=sym)
    for original, defaults in ((method, sizes.frame), (method, bp._SystemFrameSizes(sizes.frame, {'TARGET': 299})),
                               (player, sizes)):
        with pytest.raises(ValueError, match='non-value private parameter'):
            bp._frame_unit(original, defaults=defaults, symbols=sym)


def test_live_target_and_private_roster_share_both_bodies(inventory):
    inv = replace(inventory, blocked=[])
    data, counts, grants = bp.full_layout(inv, {'op': {}})
    assert counts['titleBound'] and counts['compiledUnits'] == len(inv.units) == 21 and not inv.blocked
    assert counts['refExtraBlocks'] == 0 and counts['dispatchEntries'] == 3
    assert {'TARGET', 'write.TARGET', 'bulk.shift0.TARGET', 'query.FINDELEMENT.TARGET.2',
            'frame.d.i.lend', 'frame.d.i.bind', 'frame.d.i.qolsort'} <= {b.name for b in grants}
    identity = verify_package(data, native=True, tables=bp.runtime_tables(inv))
    assert identity['packageSha256'] == sha256(data).hexdigest()


def test_target_ref_requires_verified_shape_operand_and_origins(inventory):
    rows = inventory.units
    index = next(i for i, (_, u, _) in enumerate(rows) if u.name == 'targetset_check')
    src, owner, _ = rows[index]
    build, sort = [o for o in owner.ops if o.kind == 'call']
    assert build.value.args[2] == sort.value.args[1] == BorrowedIntVector('TARGET')

    def rejects(*, changed=None, wrong=None):
        def source(s):
            return replace(s, digest=sha256(b'changed').hexdigest()) if s.path == wrong else s
        units = [(source(s), changed if changed and u is owner else u, failed) for s, u, failed in rows]
        inv = replace(inventory, units=units, manifest=tuple(map(source, inventory.manifest)), blocked=[])
        _, counts, _ = bp.full_layout(inv, {'op': {}})
        assert not counts['titleBound'] and any((p, n) == (src.path, owner.header.line) for p, n, _ in inv.blocked)

    for path in (COMMON, MAKE, QOL, 'CSV/VariableSize.csv'):
        rejects(wrong=path)
    for op, pos in ((build, 2), (sort, 1)):
        args = list(op.value.args)
        args[pos] = Slot('TARGET', (0,))
        for altered in (op._replace(value=op.value._replace(args=tuple(args))),
                        op._replace(at=op.at._replace(start=op.at.start + 1))):
            rejects(changed=replace(owner, ops=tuple(altered if o is op else o for o in owner.ops)))


def test_roster_lifetime_closes_over_typed_dispatch_only():
    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the original menu loan')
    inv = roster(Path(root), menu=True)
    data, counts, grants = bp.full_layout(inv, {'op': {}})
    assert not inv.blocked and counts['titleBound'] and counts['compiledUnits'] == 22
    assert counts['refExtraBlocks'] == counts['compiledRefExtraBlocks'] == 1
    assert {'dispatch.s.is', 'dispatch.required_i.is', 'dispatch.required_i.iss',
            'write.erh.CHRLIST', 'bulk.set0.CHRLIST'} <= {g.name for g in grants}
    verify_package(data, native=True, tables=bp.runtime_tables(inv))

    # Either hazard in the sort helper invalidates just the shared borrower.
    # The private and TARGET callers still share the original physical body.
    for statement in ('WAIT', 'TRYCALLFORM CMD_{TFLAG:5}'):
        raw = f'@CHARASORT_EX\n{statement}\nRETURN 0\n'.encode()
        src = batch.Source('ERB/Order.ERB', sha256(raw).hexdigest(), 'utf-8')
        proc, = batch.lower(raw, author=False, aliases={}, symbols=inv.symbols, source_path=src.path)
        assert not proc.issues
        rows = [(src, proc, None) if u.name == 'charasort_ex' else (s, u, c) for s, u, c in inv.units]
        altered = replace(inv, units=rows, manifest=(*inv.manifest, src), blocked=[],
                          scopes=inv.scopes | {(src.path, 1): PUBLIC},
                          public_actor_nos=inv.public_actor_nos | {(src.path, 1): bp.PUBLIC})
        _, counts, _ = bp.full_layout(altered, {'op': {}})
        assert not counts['titleBound'] and counts['compiledRefExtraBlocks'] == 0
        assert {(p, n) for p, n, _ in altered.blocked} == {(ROSTER, 51), ('ERB/TargetEntry.ERB', 1)}
