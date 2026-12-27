import sys
from dataclasses import replace
from functools import lru_cache
from pathlib import Path

import pytest
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.n01.trace_sources import source_root
from tools.n01 import binary_pack as bp, terms as t
from tools.n01.compiler import Op, Span, Unit
from tools.n01.kojo_core import CoreLoweringError, Interact, lower_unit, lower_expr
from tools.n01.symbols import Symbols, Shared
from tools.n01.w3_boot22_io_gfx import ALIGNMENTS, METHODS, PINS, SOURCES, SPRITES, TIMER_WRITE, statement

ROOT = source_root()

@lru_cache(None)
def source(tail):
    path = next(p for p in SOURCES if p.endswith('/'+tail))
    if not ROOT.is_dir(): pytest.skip('requires the 4.981 source named by PA_SOURCE')
    raw = (ROOT/path).read_bytes()
    return path, raw, raw.splitlines(keepends=True)

def original(file, row, s=None, *, line=None, release=True, author=False, spell_columns=None):
    p,raw,ls = source(file)
    start = sum(map(len,ls[:row-1])); end = start + len(ls[row-1].rstrip(b'\r\n'))
    return statement(p, raw, Span(row,start,end), line if line is not None else ls[row-1].decode().strip(),
                     s or sym(), author=author, method=False, release=release, spell_columns=spell_columns)

def sym(**kw):
    return Symbols(native=True, game=True, engine_ordered=True, macro_names=set(),
                   builtins=frozenset(METHODS | {'TOSTR','COLOR_FROMRGB','GETANIMETIMER','GETKEYTRIGGERED','STRLENS','ERDNAME'}), **kw)

def test_release_debug_does_not_read_args():
    p, _, lines = source('COMMON_J.ERB')
    row = next(r for r in SOURCES[p][1] if 'DEBUGPRINTFORML' in lines[r-1].decode().upper())
    assert original('COMMON_J.ERB',row) == ()
    assert original('COMMON_J.ERB',row,release=False) is None
    assert original('COMMON_J.ERB',row,author=True) is None

def test_debug_menu_cancel_uses_the_actual_single_default():
    from tests.n01_linked import original_scripts
    from tools.n01.compiler import lower

    path, raw, _ = source('DEBUG_MENU.ERB')
    _, manifest, symbols, _ = original_scripts(ROOT, {path})
    assert manifest[path].digest == SOURCES[path][0]
    units = lower(raw, author=False, aliases={}, symbols=symbols, source_path=path)
    owner, = [u for u in units if u.name == 'debug_daily_event_call']
    assert not owner.issues
    wait, = [op for op in owner.ops if op.at.line == 1151]
    assert (wait.kind, wait.value) == ('input-int', (-1,))
    after = Op('return',0,wait.at)
    unit = Unit('cancel',wait.at,(wait,after),(),source_name='cancel')
    program = lower_unit(unit)
    pending, = [n.value for n in program.nodes if isinstance(n.value, Interact)]
    assert (pending.kind,pending.timing,pending.default_value.value,pending.options) == (3,0,-1,())
    assert original('DEBUG_MENU.ERB',1151,line='TWAIT 1500, 1') is None

def test_original_presentations_require_the_right_sites_and_live_queries():
    for f,row,kind in [('SEX_TATTOO.ERB',741,'center'),('MISC.ERB',183,'right'),('MISC.ERB',199,'left'),
                       ('TITLE.ERB',19,'resetbg'),('TITLE.ERB',63,'center'),('TITLE.ERB',75,'left'),
                       ('TITLE.ERB',95,'center'),('TITLE.ERB',111,'left'),
                       ('TITLE.ERB',22,'timer100'),('EVENTCOMEND.ERB',24,'timer100'),('OPTION.ERB',1005,'timer100'),
                       ('TUTORIAL.ERB',901,'resetbg'),('开锁系统.ERB',230,'clearbox')]:
        op, = original(f,row)
        path, _, _ = source(f)
        assert (path, SOURCES[path][0], row, op.at.start, op.at.stop) in PINS[op.kind]
        grants,_ = bp.native_policy({op.kind})
        unit=Unit('show',op.at,(op,Op('return',0,op.at)),(),source_name='show')
        assert lower_unit(unit,bindings=grants).nodes[0].value.capability == grants[0].id
        assert (grants[0].name,grants[0].mode,grants[0].result)==('host.boot22.'+kind,6,0)
    timer, = bp.native_policy({'GETANIMETIMER'})[0]
    assert (timer.mode,lower_expr(t.Builtin(timer.name,()),bindings=(timer,)).tag)==(1,7)
    with pytest.raises((CoreLoweringError,ValueError)):
        bp.native_policy({'GETKEYTRIGGERED'})
    rgb, = original('SHOW_PANTIES.ERB',114,sym(private=dict.fromkeys(('RED','GREEN','BLUE'),1)))
    assert rgb.value == t.Builtin('COLOR_FROMRGB',tuple(t.Slot(k,(0,)) for k in ('RED','GREEN','BLUE')))

def test_original_alignment_scopes_and_active_spans():
    from tests.n01_linked import original_scripts
    from tools.n01.compiler import lower
    from tools.n01.kojo_candidate import FullInventory
    from tools.n01.kojo_relink import book

    if not ROOT.is_dir():
        pytest.skip('requires the 4.981 source named by PA_SOURCE')
    paths = {p for group in ALIGNMENTS.values() for p, *_ in group}
    raw, manifest, symbols, _ = original_scripts(ROOT, paths | {
        'ERB/COMMON.ERB', 'ERB/魔改内容/PRINT系/UI_Components_&_Tables.ERB'})
    for wire, sites in ALIGNMENTS.items():
        for path, sha, row, start, stop in sites:
            assert manifest[path].digest == sha
            line = raw[path][start:stop].decode().partition(';')[0].strip()
            assert line.upper() == 'ALIGNMENT ' + wire.split('.')[-1].upper()
            at = Span(row, start, stop)
            assert statement(path, raw[path], at, line, symbols, author=False, method=False,
                             release=True) == (Op(wire, None, at),)
            assert statement(path, raw[path], at, line, symbols, author=True, method=False, release=True) is None

    selected = {p for p in paths if (book(p) or (None,))[0] in (11, 62) or 'Visual_Effects' in p}
    aligned = {u.name: (p, u) for p in selected
               for u in lower(raw[p], author=False, aliases={}, symbols=symbols, source_path=p)
               if any(o.kind in ALIGNMENTS for o in u.ops)}
    assert {name: [o.at.line for o in u.ops if o.kind in ALIGNMENTS] for name, (_, u) in aligned.items()} == {
        'update_tongkuan_guolv': [29, 34], 'k11_updatedate': [90, 95],
        'm_kojo_雾雨迷境_event_k11_31': [4401, 4405, 4467, 4470, 4473, 4476, 4479],
        'm_kojo_plus_message_com_k62_414_1': [2396, 2399], 'fullcutin': [816, 868]}
    path, u = aligned['m_kojo_plus_message_com_k62_414_1']
    key, owner = (path, u.header.line), book(path)
    inv = FullInventory(tuple(manifest.values()), [(manifest[path], u, None)], [], {key: owner[:2]},
                        {}, {}, {}, {}, True, symbols=symbols, scopes={key: owner})
    data, counts, grants = bp.full_layout(inv, {'op': {}})
    assert not data and counts['compiledUnits'] == 1 and not inv.blocked
    assert {b.name for b in grants if b.name in PINS} == {'host.boot22.center', 'host.boot22.left'}
    assert not any(b.name.startswith('system.') for b in grants)
    wrong = replace(u, ops=tuple(o._replace(kind='host.boot22.left') if o.at.line == 2396 else o for o in u.ops))
    for changes in (dict(scopes={}), dict(owners={}), dict(manifest=()), dict(units=[(manifest[path], wrong, None)])):
        altered = replace(inv, blocked=[], **changes)
        _, counts, _ = bp.full_layout(altered, {'op': {}})
        assert counts['compiledUnits'] == 0 and altered.blocked


@pytest.mark.parametrize('file,set_at,restore_at', [('Chara_data_25_藍.ERB', 280, 282),
                                                   ('Chara_data_2_る～こと.ERB', 255, 257),
                                                   ('Toolkits.ERB', 318, 325)])
def test_original_animation_intervals_are_not_general_timer_writes(file, set_at, restore_at):
    symbols = sym(private={'L_TIMER': 1})
    start, = original(file, set_at, symbols)
    restore, = original(file, restore_at, symbols)
    assert (start.kind, start.value) == (TIMER_WRITE, 30)
    assert (restore.kind, restore.value) == (TIMER_WRITE, t.Slot('L_TIMER', (0,)))
    assert original(file, set_at, symbols, author=True) is None
    assert original(file, restore_at, sym(private={'L_TIMER': 2})) is None
    path, raw, _ = source(file)
    for op in (start, restore):
        line = raw[op.at.start:op.at.stop].decode().strip()
        assert statement(path, raw + b' ', op.at, line, symbols, author=False, method=False, release=True) is None
        assert statement(path, raw, op.at, line, symbols, author=False, method=True, release=True) is None


def test_print_anime_restores_a_saved_interval_after_its_wait():
    from hashlib import sha256
    from tests.n01_linked import bind_public, original_scripts, public_package
    from tools.n01 import batch
    if not ROOT.is_dir():
        pytest.skip('PA_SOURCE required for the original PRINT_ANIME procedure')
    paths = {'ERB/魔改内容/PRINT系/Toolkits.ERB', 'ERB/ステータス表示関連/IMAGE.ERB'}
    raw, manifest, symbols, package = original_scripts(ROOT, paths)
    title = 'ERB/Interval.ERB'
    raw[title] = b'@SYSTEM_TITLE\nCALL PRINT_ANIME("Wave")\nRETURN GETANIMETIMER()\n'
    manifest[title] = batch.Source(title, sha256(raw[title]).hexdigest(), 'utf-8')
    order = (title, *batch.engine_order(ROOT, paths, sorted_mode=False))
    files = {}
    for path in order:
        units = batch.lower(raw[path], author=False, aliases={}, symbols=symbols, source_path=path)
        files[path] = tuple(u for u in units if path == title or u.name in ('print_anime', 'print_image'))
    inv = bind_public(files, raw, manifest, symbols, package, order)
    _, _, grants = public_package(inv)
    timer, = (g for g in grants if g.name == TIMER_WRITE)
    assert (timer.mode, timer.parameters, timer.result) == (6, (1,), 0)
    assert 'GETANIMETIMER' in {g.name for g in grants}


def test_debug_clear_is_an_impure_payload_free_native_operation():
    from dataclasses import replace
    from tools.n01.compiler import lower
    unit, = lower(b'@Clean()\n#FUNCTION\nDEBUGCLEAR\nRETURNF 4\n', author=False, aliases={},
                  symbols=sym(methods=frozenset({'clean'})))
    assert not unit.issues
    grants = bp.read_requirements([(1, unit)])
    effect, = (g for g in grants if g.name == 'debug-clear')
    assert (effect.mode, effect.parameters, effect.result) == (6, (), 0)
    program = lower_unit(unit, bindings=grants)
    assert program.nodes[0].entry.flags == 1
    assert program.nodes[0].value.capability == effect.id
    with pytest.raises(CoreLoweringError):
        lower_unit(replace(unit, author=True), bindings=grants)
    op, end = unit.ops
    with pytest.raises(CoreLoweringError, match='unexpected service payload'):
        lower_unit(replace(unit, ops=(op._replace(value=0), end)), bindings=grants)


def test_title_alignment_requires_the_original_line_and_file():
    path, raw, _ = source('TITLE.ERB')
    op, = original('TITLE.ERB', 63)
    assert original('TITLE.ERB', 63, author=True) is None
    assert original('TITLE.ERB', 63, line='ALIGNMENT LEFT') is None
    assert statement(path, raw + b' ', op.at, 'ALIGNMENT CENTER', sym(),
                     author=False, method=False, release=True) is None

def test_original_fixed_width_and_integer_magnitude_render_in_order():
    ops = original('DRUG_MENU.ERB',290)
    assert [o.kind for o in ops] == ['format','newline']
    assert [p for p in ops[0].value.fragments if type(p) is int]==[10000,2000,8000]
    amount, _ = original('MEDICAL_BILLS.ERB',85)
    assert amount.value.fragments[-1].args[1] == 1000
    val = original('COMMON.ERB',4050)[0].value.value
    assert val.fragments == (t.Builtin('format.integer',(t.Slot('ARG',(0,)),t.Choice(t.Slot('ARG',(1,)),0,5),0)),
                             t.Slot('LOCALS',(0,)))

    methods=frozenset({'三桁区切','金額表示'})
    casino=sym(methods=methods,text_methods=methods,shared={'CM_LIMIT': Shared('CM_LIMIT','int',1,True,0,1)})
    rendered = original('CASINO.ERB',14,casino)[0].value
    left,right = rendered.fragments
    assert left.args[1].args[1].args[0].name=='三桁区切' and right.args[0].name=='金額表示'
    from hashlib import sha256
    path='CSV/M_SPELL@2.csv'; column=(path,sha256((ROOT/path).read_bytes()).hexdigest())
    table=sym(shared={'M_SPELL':Shared('M_SPELL','int',100,True,0,1,second=3)})
    assert original('魔法相关函数.ERB',122,table,spell_columns=('CSV/M_SPELL@1.csv',column[1])) is None
    show=original('魔法相关函数.ERB',122,table,spell_columns=column)[0]
    quantity, = [v for v in show.value.fragments if isinstance(v,t.PaddedInteger) and isinstance(v.value,t.Slot) and v.value.bank=='M_SPELL']
    assert quantity.width == 3 and quantity.value.indices[1] == 0 and 'ARG' in str(quantity.value.indices[0])

def test_method_statements_use_the_original_result_type_and_reject_mutating_overload():
    sprite, = original('GET_BODY_SETS.ERB',113)
    assert sprite.value == t.Store(t.Slot('RESULT',(0,)),t.Builtin('SPRITECREATED',(t.Literal('bodyGraph_X'),)))
    audio, = original('音乐播放.ERB',469)
    assert audio.value.dest == sprite.value.dest and audio.value.value.name=='GETSOUNDORBGMINFO'
    assert original('音乐播放.ERB',469,line='GETSOUNDORBGMINFO -1') is None
    pop, = original('PRINT_STATE_BODYGRAPH.ERB',102)
    assert pop.value == t.TextStore(t.Slot('RESULTS',(0,)),t.Builtin('HTML_POPPRINTINGSTR',()))

def test_sprite_disposal_preserves_form_and_uses_only_the_authored_resource_family():
    s = sym(private={'CHARACTER':1,'INDEX':1})
    op, = original('CHILD_ACTOR_APPEARANCE.ERB',206,s)
    assert op.kind=='store' and op.value.dest == t.Slot('RESULT',(0,))
    expr=op.value.value
    assert expr.name=='qol.w52.boot22_sprite.child'
    assert expr.args[0].fragments==('mob_appearance_',t.Slot('CHARACTER',(0,)),'_',t.Slot('INDEX',(0,)))
    for f,row,owner in [('モブ子表示.ERB',159,'mob'),('モブ店員関連.ERB',568,'shop'),('DAIRICN_PLAYER_SPRITE.ERB',70,'cache')]:
        s2=sym(private={'角色番号':1,'番号':1,'L_MODES':2,'L_MODE':1,'L_CLOTHS':2,'L_CLOTH':1,'L_IDX':1},
               private_text={'L_MODES':'L_MODES','L_CLOTHS':'L_CLOTHS'})
        actual=original(f,row,s2)[0]
        assert actual.value.value.name=='qol.w52.boot22_sprite.'+owner
    assert original('CHILD_ACTOR_APPEARANCE.ERB',208,s) is None
    assert original('CHILD_ACTOR_APPEARANCE.ERB',206,s,line='SPRITEDISPOSE @"{RAND:9}"') is None
