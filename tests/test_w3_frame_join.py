"""Host operations on bound private text arrays and selected vector slices."""
from dataclasses import replace
from hashlib import sha256

import pytest

from tests.n01_linked import linked_public_package, run_frame_packages
from tools.n01.binary_pack import _SystemFrameSizes, _frame_unit, encode_programs, read_requirements
from tools.n01.binary_verify import verify_package
from tools.n01.compiler import lower
from tools.n01.kojo_core import lower_unit
from tools.n01.symbols import BUILTINS, GAME_QUERIES, Symbols


def _frame_output(tmp_path, samples):
    packages = (linked_public_package(tmp_path / str(i), sample.encode()) for i, sample in enumerate(samples))
    return run_frame_packages(tmp_path, packages)


def test_for_saves_signed_step_after_initializing_counter(tmp_path):
    # Both BREAK and CONTINUE advance by the saved step. An inner FOR must
    # leave its parent's step intact even when the same source cell changes.
    _, results = _frame_output(tmp_path, [
        """@SYSTEM_TITLE
#DIM DYNAMIC Stride
#DIM DYNAMIC StopCell
#DIM DYNAMIC Total
Stride = 2
StopCell = 8
FOR LOCAL, 1, StopCell, Stride
    Stride = 0
    StopCell = 0
    SIF LOCAL == 3
        CONTINUE
    Total = Total * 10 + LOCAL
    SIF LOCAL == 5
        BREAK
NEXT
RETURN Total * 10 + LOCAL
""",
        """@SYSTEM_TITLE
CALL Down(-1)
RETURN RESULT
@Down(ARG)
#DIM DYNAMIC SumDigits
FOR LOCAL, 7, 0, ARG * 2
    SumDigits = SumDigits * 10 + LOCAL
    ARG = 0
NEXT
RETURN SumDigits * 10 - LOCAL
""",
        """@SYSTEM_TITLE
#DIM DYNAMIC StepCell
FOR LOCAL, 6, 0, StepCell
    RETURN -1
NEXT
RETURN LOCAL
""",
        """@SYSTEM_TITLE
#DIM DYNAMIC Hits
FOR LOCAL, 2, LOCAL * 4, LOCAL
    Hits = Hits * 10 + LOCAL
NEXT
RETURN Hits
""",
        """@SYSTEM_TITLE
#DIM DYNAMIC CountHits
#DIM DYNAMIC Velocity
Velocity = 2
FOR LOCAL, 1, 6, Velocity
    Velocity = -1
    FOR LOCAL:1, 2, 0, Velocity
        CountHits += LOCAL + LOCAL:1
    NEXT
NEXT
RETURN CountHits
""",
    ])
    assert results == [dict(State=2, Code='OK', Scalar=value, Text='')
                       for value in (157, 75311, 6, 246, 27)]


def test_original_scroll_stride_and_last_character_wait():
    from tests.n01_linked import bind_public, original_scripts
    from tools.n01 import batch
    from tools.n01.binary_pack import full_layout
    from tools.n01.terms import Builtin, Choice, Slot
    from tools.n01.trace_sources import source_root

    root = source_root()
    if not root.is_dir():
        pytest.skip('requires the 4.981 source named by PA_SOURCE')
    animation = 'ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB'
    paths = {animation, 'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB'}
    raw, manifest, symbols, package = original_scripts(root, paths)
    names = {'rolltext_component', 'animation_roll_text', 'scrolltext', 'scrolltextl', 'anime_config', 'maxwidth'}
    files = {p: tuple(u for u in lower(raw[p], author=False, aliases={}, symbols=symbols, source_path=p)
                      if u.name in names) for p in paths}
    unit, = (u for u in files[animation] if u.name == 'rolltext_component')
    loop, = (o.value for o in unit.ops if o.kind == 'for' and o.at.line == 318)
    assert loop.step == Builtin('MAX', (Slot('L_SPEED', (0,)), 1))
    (delay, flag), = (o.value for o in unit.ops if o.kind == 'timed-wait' and o.at.line == 380)
    assert isinstance(delay, Choice) and (delay.yes, delay.no, flag) == (Slot('L_WAIT', (0,)), 200, 0)
    order = batch.engine_order(root, paths, sorted_mode=False)
    inv = bind_public(files, raw, manifest, symbols, package, order)
    _, metrics, _ = full_layout(inv, {'op': {}})
    assert not inv.blocked and metrics['compiledUnits'] == len(names)


@pytest.mark.parametrize('body,reason', [
    ('FOR LOCAL, 0, 4, MAX(CFLAG:TARGET:1, 1)\nNEXT', 'for-step'),
    ('FOR LOCAL, 0, 4, MIN(ARGS, 1)\nNEXT', 'builtin-arguments'),
    ('TWAIT (LOCAL < 5 ? LOCALS # 200), 0', 'choice-type'),
    ('TWAIT (LOCAL < 5 ? 1 # 2147483648), 0', 'timed-wait'),
])
def test_scroll_uses_only_bounded_integer_inputs(body, reason):
    unit, _ = _capture_unit(f'@SYSTEM_TITLE\n{body}\nRETURN\n')
    assert unit.issues[0].code == reason


def test_score_writer_reads_the_borrowed_counter_before_postincrement(tmp_path):
    # QOL_DISPLAY_SCORE_MAKE_HTML: the mask method and both reads must
    # precede the single address update. A skipped SIF must leave it alone.
    raw = """@SYSTEM_TITLE
#DIMS Scores, 3
#DIM Hits
CALL AppendCell(Scores, Hits, 0)
CALL AppendCell(Scores, Hits, 1)
CALL AppendCell(Scores, Hits, 1)
PRINTS STRJOIN(Scores, "|")
RETURN Hits
@AppendCell(Pages, Cursor, Active)
#DIMS REF Pages
#DIM REF Cursor
#DIM Active
#DIMS DYNAMIC Words, 3
Words:0 '= "first"
Words:1 '= "second"
Words:2 '= "last"
SIF Active
    Pages:(Cursor++) '= @"%Words:Cursor%-%PageName(Cursor, !HasPage(Cursor))%"
RETURN 0
@HasPage(Id)
#FUNCTION
#DIM Id
RETURNF Id > 0
@PageName(Id, Mask=0)
#FUNCTIONS
#DIM Id
#DIM Mask
IF Mask
    RETURNF "?"
ELSE
    RETURNF "page"
ENDIF
"""
    (grants,), (result,) = _frame_output(tmp_path, [raw])
    assert {'frame.s.i.lend', 'frame.s.s.lend', 'frame.d.i.bind', 'frame.d.s.bind',
            'frame.d.i.postinc'} <= grants.keys()
    assert result == dict(State=2, Code='OK', Scalar=2, Text='first-?|second-page|')


def test_specialized_ref_counters_require_initialized_cells_and_no_reentry(tmp_path):
    from tests.n01_linked import public_inventory
    from tools.n01.binary_pack import full_layout

    raw = """@SYSTEM_TITLE
#DIM SmallBuf, 3
#DIM LargeBuf, 6
CALL Paint(SmallBuf)
CALL Paint(LargeBuf)
PRINTS STRJOIN(SmallBuf, "-")
PRINTS STRJOIN(LargeBuf, "-")
RETURN 0
@Paint(BufRef)
#DIM REF BufRef
#DIM Stored
#DIM PageCount
Stored = 7
PageCount = GetRows()
FOR LOCAL:10, 0, PageCount
    IF LOCAL:10 == 0
        BufRef:0 = Stored
    ELSE
        BufRef:1 = Stored + 1
    ENDIF
NEXT
RETURN 0
@GetRows()
#FUNCTION
RETURNF 2
"""
    _, (result,) = _frame_output(tmp_path, [raw])
    assert result == dict(State=2, Code='OK', Scalar=0, Text='7-8-07-8-0-0-0-0')
    for i, bad in enumerate((raw.replace('Stored = 7', 'SIF BufRef:0 == 1\n    Stored = 7'),
                             raw.replace('PageCount = GetRows()', 'PageCount = GetRows()\nCALL Paint(BufRef)'))):
        inv = public_inventory(tmp_path / f'bad{i}', bad.encode())
        _, counts, _ = full_layout(inv, {'op': {}})
        assert not counts['titleBound'] and 'blocked dependency: paint' in counts['titleFailure']


def test_private_sort_keeps_tails_and_narrows_bounds_before_access(tmp_path):
    number = """@SYSTEM_TITLE
#DIM Keys, 50
#DIM DYNAMIC Copies
Copies = 4
Keys:0 = 90
Keys:1 = 12
Keys:2 = -3
Keys:3 = 19
Keys:4 = -3
Keys:5 = 80
ARRAYSORT Keys, FORWARD, 1, Copies
PRINTS STRJOIN(Keys, ",", 0, 6)
ARRAYSORT Keys, BACK, 1, Copies
PRINTS STRJOIN(Keys, ",", 0, 6)
RETURN Keys:1
"""
    text = """@SYSTEM_TITLE
#DIMS DYNAMIC Words, 5
Words:0 '= "A"
Words:1 '= "C"
Words:2 '= "B"
Words:3 '= "D"
Words:4 '= "A"
ARRAYSORT Words, BACK, 1, 3
PRINTS STRJOIN(Words, ",")
ARRAYSORT Words, FORWARD, 1
PRINTS STRJOIN(Words, ",")
RETURN 1
"""
    guard = """@SYSTEM_TITLE
#DIM DYNAMIC Bucket, 3
Bucket:1 = 9
ARRAYSORT Bucket, BACK, BOUNDS
RETURN Bucket:1
"""
    bounds = ('3, 0', '4294967296, 4294967296', '-1, 0', '0, -1', '3', '1, 3', '2, 2147483647')
    grants, (numbers, words, zero, wrapped, *bad) = _frame_output(
        tmp_path, [number, text, *(guard.replace('BOUNDS', v) for v in bounds)])
    assert 'frame.s.i.sort' in grants[0]
    assert {'frame.d.s.sort', 'frame.d.s.sortrest'} <= grants[1].keys()
    assert numbers == dict(State=2, Code='OK', Scalar=19, Text='90,-3,-3,12,19,8090,19,12,-3,-3,80')
    assert words == dict(State=2, Code='OK', Scalar=1, Text='A,D,C,B,AA,A,B,C,D')
    assert zero == wrapped == dict(State=2, Code='OK', Scalar=9, Text='')
    assert [(x['State'], x['Code'], x['Text']) for x in bad] == [(3, 'HOST_FAULT', '')] * 5


def test_private_arraymsort_keeps_labels_with_keys_and_stops_at_first_zero(tmp_path):
    # SHOW_TASTE calls CNT_SPLIT by reference before ordering the two local arrays.
    text = """@SYSTEM_TITLE
#DIM DYNAMIC Counts, 6
#DIMS DYNAMIC Labels, 6
CALL Populate(Counts, Labels)
ARRAYMSORT Counts, Labels
PRINTS STRJOIN(Counts, ",")
PRINTS STRJOIN(Labels, ",")
RETURN RESULT
@Populate(Keys, Words)
#DIM REF Keys
#DIMS REF Words
Keys:0 = 3
Keys:1 = -1
Keys:2 = 3
Keys:3 = 1
Keys:5 = -20
Words:0 '= "a"
Words:1 '= "b"
Words:2 '= "c"
Words:3 '= "d"
Words:4 '= "e"
Words:5 '= "f"
RETURN 0
"""
    number = """@SYSTEM_TITLE
#DIM Weights, 3
#DIM Ids, 3
Weights:0 = 3
Weights:1 = 1
Weights:2 = 2
Ids:0 = 12
Ids:1 = 22
Ids:2 = 32
ARRAYMSORT Weights, Ids
PRINTS STRJOIN(Weights, ",")
PRINTS STRJOIN(Ids, ",")
RETURN RESULT
"""
    empty = """@SYSTEM_TITLE
#DIM DYNAMIC Weights, 3
#DIM DYNAMIC Ids, 3
Ids:1 = 7
ARRAYMSORT Weights, Ids
PRINTS STRJOIN(Ids, ",")
RETURN RESULT
"""
    grants, (labels, ids, none) = _frame_output(tmp_path, [text, number, empty])
    assert {'frame.d.s.msort', 'frame.d.i.lend', 'frame.d.s.lend', 'write.RESULT'} <= grants[0].keys()
    assert 'frame.s.i.msort' in grants[1] and 'frame.d.i.msort' in grants[2]
    assert labels == dict(State=2, Code='OK', Scalar=1, Text='-1,1,3,3,0,-20b,d,a,c,e,f')
    assert ids == dict(State=2, Code='OK', Scalar=1, Text='1,2,322,32,12')
    assert none == dict(State=2, Code='OK', Scalar=1, Text='0,7,0')


def test_private_arraymsort_rejects_aliases_and_mismatched_storage():
    profile = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
    raw = b'@SYSTEM_TITLE\n#DIM DYNAMIC Keys, 4\n#DIM DYNAMIC Ids, 4\nARRAYMSORT Keys, Ids\nRETURN 0\n'

    def compile_frame(text):
        unit, = lower(text, author=False, aliases={}, symbols=profile)
        assert not unit.issues
        return _frame_unit(unit, defaults={'LOCAL': 50, 'LOCALS': 50}, symbols=profile)

    for alternate in (raw.replace(b'Keys, Ids', b'Keys, Keys'), raw.replace(b'Ids, 4', b'Ids, 3'),
                      raw.replace(b'DYNAMIC Ids', b'Ids')):
        with pytest.raises(ValueError, match='paired sort'):
            compile_frame(alternate)
    unit = compile_frame(raw)
    grants = read_requirements([(1, unit)])
    program = lower_unit(unit, bindings=grants)
    origins = {program.block: {at: [('test.erb', sha256(raw).hexdigest(), at)]
                               for n in program.nodes for at in n.sources}}
    first, *rest = program.nodes
    assert grants[first.value.capability - 1].name == 'frame.d.i.msort'
    target, length, source = first.value.args
    for bad in (target.value, 1, 512):
        effect = first.value._replace(args=(target, length, replace(source, value=bad)))
        altered = replace(program, nodes=(replace(first, value=effect), *rest))
        blob = encode_programs([altered], origins, grants=grants)
        with pytest.raises(ValueError, match='PACK_CAPABILITY: paired sort vectors'):
            verify_package(blob, native=True, tables=())


def test_frame_join_round_trip_and_live_bounds(tmp_path):
    raw = """@SYSTEM_TITLE
#DIMS DYNAMIC Parts, 4
#DIM DYNAMIC Hits, 3
Parts:0 '= "A"
Parts:2 '= "雨"
Hits:0 = -12
Hits:2 = 8
PRINTS STRJOIN(Parts)
PRINTS STRJOIN(Hits, "|")
PRINTS STRJOIN(Parts, "", 4, 0)
PRINTS STRJOIN(Parts,,++LOCAL)
PRINTS STRJOIN(Hits, ".", , 2)
LOCALS:1 '= "X"
PRINTS STRJOIN(LOCALS, "--", 1, 2)
CALL Display(Parts)
RETURN LOCAL
@Display(Items)
#DIMS REF Items, 0
PRINTS STRJOIN(Items, "@", 1, 3)
RETURN 0
"""
    bad = ('-1, 2', '1, -1', '4, 0', '2, 2', '1, 9223372036854775807')
    samples = [raw] + [f"""@SYSTEM_TITLE
#DIM DYNAMIC Hits, 3
LOCAL = {pair}
PRINTS STRJOIN(Hits, "", LOCAL, LOCAL:1)
RETURN 0
""" for pair in bad]
    bindings, (first, *failures) = _frame_output(tmp_path, samples)
    assert {'frame.d.s.bind', 'frame.d.s.lend', 'frame.s.s.join',
            'frame.d.s.joinrest', 'frame.d.i.join', 'frame.d.i.joinrest'} <= bindings[0].keys()
    assert all(g.permission == 1 and g.result == 2 for n, g in bindings[0].items() if '.join' in n)
    assert first == dict(State=2, Code='OK', Scalar=1, Text='A,,雨,-12|0|8,雨,-12.0X--@雨@')
    assert [(x['State'], x['Code'], x['Text']) for x in failures] == [(3, 'HOST_FAULT', '')] * len(bad)


CAPTURES = """@SYSTEM_TITLE
#DIM GROUPS
#DIMS KEYS, 3
LOCAL = REGEXPMATCH("a1a2a3", "a([0-9])", GROUPS, KEYS)
LOCAL:1 = GROUPS
LOCAL:2 = REGEXPMATCH("b", "(z)(z*)", GROUPS, KEYS)
PRINTFORML %KEYS%/%KEYS:1%/%KEYS:2%
RETURN LOCAL * 1000 + LOCAL:1 * 100 + LOCAL:2 * 10 + GROUPS
"""


def test_capture_count_and_groups_survive_clipped_and_empty_writes(tmp_path):
    bindings, (ok, failed) = _frame_output(tmp_path, [CAPTURES, CAPTURES.replace('a([0-9])', '[')])
    service = bindings[0]['frame.s.s.captures']
    assert (service.permission, service.result, service.limit) == (2, 1, 1000)
    assert ok == dict(State=2, Code='OK', Scalar=3203, Text='a1/1/a2')
    assert (failed['State'], failed['Code'], failed['Text']) == (3, 'HOST_FAULT', '')


def _capture_unit(raw):
    profile = Symbols(native=True, engine_ordered=True, game=True, headers_known=True,
                      macro_names=set(), builtins=BUILTINS | GAME_QUERIES)
    unit, = lower(raw.encode(), author=False, aliases={}, symbols=profile)
    return unit, profile


@pytest.mark.parametrize(('token', 'replaced'), [
    ('"a([0-9])"', 'LOCALS'), (', GROUPS,', ', RESULT,'), (', KEYS)', ', KEYS:1)'),
    ('#DIM GROUPS', '#DIM GROUPS, 2'),
])
def test_captures_reject_unbound_writes(token, replaced):
    unit, _ = _capture_unit(CAPTURES.replace(token, replaced))
    assert (unit.issues[0].code, unit.issues[0].at.line) == ('regex-expression-write', 4)


@pytest.mark.parametrize(('token', 'replaced'), [
    ('#DIM GROUPS', '#DIM DYNAMIC GROUPS'), ('#DIMS KEYS', '#DIMS DYNAMIC KEYS'),
    ('#DIMS KEYS, 3', '#DIMS CONST KEYS, 3 = "x","y","z"'), ('KEYS, 3', 'KEYS, 1001'),
])
def test_captures_require_static_private_arrays(token, replaced):
    unit, profile = _capture_unit(CAPTURES.replace(token, replaced))
    assert not unit.issues
    with pytest.raises(ValueError, match='CAPABILITY_DENIED: (unbound private regex destinations|unregistered wide frame layout)'):
        _frame_unit(unit, defaults=_SystemFrameSizes({'LOCAL': 50, 'LOCALS': 50}, {}), symbols=profile)


@pytest.mark.parametrize('args', ['"text"', 'RESULTS', 'ARG', 'FLAG', 'LOCAL:1', 'LOCALS, 3',
                                  'LOCAL, "x", "1"', 'LOCAL,,, "two"', 'LOCAL, "", 1, 2, 3'])
def test_join_rejects_unproved_shapes_and_ill_typed_operands(args):
    profile = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
    unit, = lower(f'@Bad\nPRINTS STRJOIN({args})\nRETURN\n'.encode(),
                  author=False, aliases={}, symbols=profile)
    assert unit.issues and unit.issues[0].at.line == 2


def test_join_static_overrun_is_rejected_before_link_and_after_encoding():
    profile = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
    raw = b'@SYSTEM_TITLE\n#DIM DYNAMIC Hits, 4\nPRINTS STRJOIN(Hits, ",", 2, 2)\nRETURN 0\n'
    def compile_frame(text):
        unit, = lower(text, author=False, aliases={}, symbols=profile)
        assert not unit.issues
        return _frame_unit(unit, defaults={'LOCAL': 50, 'LOCALS': 50}, symbols=profile)
    with pytest.raises(ValueError, match='frame join bounds'):
        compile_frame(raw.replace(b'2, 2)', b'2, 3)'))
    unit = compile_frame(raw)
    grants = read_requirements([(1, unit)])
    program = lower_unit(unit, bindings=grants)
    origins = {program.block: {at: [('test.erb', sha256(raw).hexdigest(), at)]
                               for n in program.nodes for at in n.sources}}
    first, *rest = program.nodes
    assert grants[first.value.capability - 1].name == 'frame.d.i.join'
    args = first.value.args
    effect = first.value._replace(args=(*args[:-1], replace(args[-1], value=3)))
    altered = replace(program, nodes=(replace(first, value=effect), *rest))
    blob = encode_programs([altered], origins, grants=grants)
    with pytest.raises(ValueError, match='PACK_BOUNDS: frame join range'):
        verify_package(blob, native=True, tables=())
