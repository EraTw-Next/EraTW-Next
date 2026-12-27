from collections import Counter

import pytest

from tools.n01.batch import bind
from tools.n01.binary_pack import _frame_unit, _ref_layouts, read_requirements
from tools.n01.compiler import lower
from tools.n01.kojo_core import I64, VOID, _Target, lower_units
from tools.n01.symbols import BUILTINS, PackageNames, Symbols
from tools.n01.terms import BorrowedTextVector, calls
from tools.n01.w3_s16_split_tail import forward_i64_tails, prepare_frame


DEFAULTS = {'LOCAL': 50, 'LOCALS': 50}
SPLIT = '''@SPLIT_SINGLE(ARGS:0, ARG:0 = 0, ARGS:1 = ":")
#LOCALSIZE 1
#LOCALSSIZE 1
#FUNCTIONS
#DIMS DYNAMIC strSplit, 30
LOCAL = RESULT
SPLIT ARGS:0, ARGS:1, strSplit
RESULT = LOCAL
RETURNF strSplit:(ARG:0)
'''
# Menu check and real callee write/read from UPDATE_MAIN:1278 and UI_Components:479,485–492.
COLOR = '''@KOJO_OPTION_ITEM
#DIMS DYNAMIC BUTTON_COLOR
BUTTON_COLOR '= HTMLCCHK(BUTTON_COLOR) ? BUTTON_COLOR # ""
RETURN
@HTMLCCHK(COLOR_STR, DEFAULT_HEX = -1)
#LOCALSIZE 1
#LOCALSSIZE 1
#FUNCTION
#DIMS REF COLOR_STR
#DIMS DYNAMIC TEMP_COL
#DIM DYNAMIC DEFAULT_HEX
SIF STRCOUNT(COLOR_STR, "^#(|0x|0X)[0-9a-fA-F]{6}$") == 1
    RETURNF 1
TEMP_COL '= COLOR_STR
IF STRCOUNT(TEMP_COL, "[0-9a-fA-F]{6}$") == 1
    COLOR_STR '= "#" + TEMP_COL
    RETURNF 1
ENDIF
RETURNF 0
'''


def parse(source, methods=(), texts=()):
    syms = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), compati_rand=False,
                   methods=set(methods), text_methods=set(texts), builtins=BUILTINS)
    us = lower(source.encode(), author=False, aliases={}, symbols=syms)
    assert not any(u.issues for u in us), [u.issues for u in us]
    return syms, us


def test_split_single_preserves_result_and_field_index():
    # The actual E shape, including its implicit count and both source-level RESULT accesses.
    _, (u,) = parse(SPLIT, ('split_single',), ('split_single',))
    adapted = prepare_frame(u, DEFAULTS)
    assert adapted is not u, u
    framed = _frame_unit(adapted, defaults=DEFAULTS)
    grants = read_requirements([(1, framed)])
    program, = lower_units((framed,), bindings=grants)
    effects = [(grants[n.value.capability-1].name, n.value) for n in program.nodes
               if n.tag == 5 and n.value.capability]
    count, = [e for name, e in effects if name == 'host.split_count']
    writes = [e for name, e in effects if name == 'write.RESULT']
    assert len(writes) == 2 and writes[0].args[-1].value == count.destination
    assert writes[1].args[-1] != writes[0].args[-1]
    item, = [n.value.value for n in program.nodes if n.tag == 6]
    assert grants[item.value-1].name == 'SPLIT_ITEM'
    assert item.args[:2] == count.args[:2] and item.args[2].value == 2 and item.args[3].value == 30
    # Keep the nonempty sentinel in the selected empty-separator arm only.
    from tools.n01.terms import Expr, Literal, Slot, TextChoice
    sep, txt = Slot('ARGS', (1,)), Slot('ARGS', (0,))
    assert adapted.ops[1].value.value == TextChoice(Expr('==', (sep, Literal(''))),
                                                     Expr('+', (txt, Literal(':'))), sep)


def test_split_cannot_virtualize_a_mutated_destination():
    _, (u,) = parse(SPLIT.replace('RESULT = LOCAL', 'strSplit:0 \'= "changed"\nRESULT = LOCAL'),
                    ('split_single',), ('split_single',))
    assert prepare_frame(u, DEFAULTS) is u
    with pytest.raises(ValueError, match='split type or delimiter'):
        _frame_unit(u, defaults=DEFAULTS)


def test_com71_returns_child_register_not_earlier_result():
    _, (p, c) = parse('@COM60\nIF RESULT == 1\nJUMP COM71\nENDIF\nRETURN 8\n'
                      '@COM71\nIF TFLAG:192 == -1\nRETURN -1\nENDIF\nRETURN 1\n')
    a, b = _Target(p, 1, 1, (), I64), _Target(c, 2, 1, (), I64)
    forward_i64_tails({1: a, 2: b}, {1: {'com71': b}, 2: {}})
    framed = [_frame_unit(t.unit, defaults=DEFAULTS) for t in (a, b)]
    grants = read_requirements(enumerate(framed, 1))
    parent, _ = lower_units(framed, bindings=grants)
    call, = [n.value for n in parent.nodes if n.tag == 7]
    terminal = parent.node(call.next.node)
    assert (call.target.block, terminal.tag, terminal.value.kind) == (2, 6, I64)
    assert terminal.value.value.tag == 5 and terminal.value.value.value == call.destination > 0
    a.unit = p
    forward_i64_tails({1: a, 2: b}, {1: {'com71': b}, 2: {'com60': a}})
    assert a.unit.ops == p.ops


def test_jump_only_procedures_forward_the_child_even_across_implicit_falloff(tmp_path):
    from tests.n01_linked import linked_public_package, run_frame_packages
    source = b"""@SYSTEM_TITLE
RESULT = 99
CALL Parent(1)
RETURN RESULT
@Parent(ARG)
IF ARG
    JUMP Bridge(ARG)
ENDIF
RETURN 3
@Bridge(ARG)
JUMP Relay(ARG)
@Relay(ARG)
IF ARG
    JUMP Terminal(ARG)
ENDIF
@Terminal(ARG)
RETURN -16 - ARG
"""
    samples = (source, source.replace(b'Parent(1)', b'Parent(0)'),
               source.replace(b'Bridge(ARG)\nENDIF', b'Bridge(0)\nENDIF'))
    bindings, outcomes = run_frame_packages(tmp_path, (
        linked_public_package(tmp_path / str(i), raw) for i, raw in enumerate(samples)))
    assert all(set(grants) == {'RESULT', 'write.RESULT'} for grants in bindings)
    assert outcomes == [dict(State=2, Code='OK', Scalar=value, Text='') for value in (-17, 3, 0)]


def test_jump_inference_is_all_or_nothing_on_public_acyclic_edges():
    _, (wrapper, left, right) = parse('@Wrapper\nIF RESULT\nJUMP LeftChild\nENDIF\nJUMP RightChild\n'
                                    '@LeftChild\nRETURN 1\n@RightChild\nRETURN 2\n')
    for public, cycle, right_kind in [({1, 2}, False, I64), ({1, 2, 3}, True, I64), ({1, 2, 3}, False, VOID)]:
        a, b, c = (_Target(wrapper, 1, 1, (), VOID), _Target(left, 2, 2, (), I64),
                   _Target(right, 3, 2 if right_kind else 1, (), right_kind))
        graph = {1: {'leftchild': b, 'rightchild': c}, 2: {}, 3: {'wrapper': a} if cycle else {}}
        forward_i64_tails({1: a, 2: b, 3: c}, graph, public=public, signatures={((), VOID): 1, ((), I64): 2})
        assert (a.unit, a.result, a.signature) == (wrapper, VOID, 1)


def test_htmlcchk_binds_and_updates_callers_exact_bank():
    syms, us = parse(COLOR, ('htmlcchk',))
    names = Counter(u.name for u in us)
    units = bind({'menu': us}, package=PackageNames(labels=names, integer={'htmlcchk'}), writer_symbols=syms,
                 engine_order=('menu',))['menu']
    assert not any(u.issues for u in units), [u.issues for u in units]
    method, = list(calls(units[0].ops))
    assert method.args[0] == BorrowedTextVector('BUTTON_COLOR')
    scope = {1: ('public', 0xffffffff), 2: ('public', 0xffffffff)}
    shapes = _ref_layouts([(None, u, None) for u in units], DEFAULTS, names, scope, dict.fromkeys(scope), {})
    assert shapes[2] == {'COLOR_STR': (1,)}
    framed = [_frame_unit(prepare_frame(u, DEFAULTS, shapes.get(i)), defaults=DEFAULTS, ref_shapes=shapes.get(i))
              for i, u in enumerate(units, 1)]
    assert framed[0].ops[0].kind == 'frame.d.s.lend' and framed[1].ops[0].kind == 'frame.d.s.bind'
    grants = read_requirements(enumerate(framed, 1))
    owner, child = lower_units(framed, bindings=grants)
    call, = [n.value for n in owner.nodes if n.tag == 7]
    assert call.target.block == 2 and call.args[0].value == framed[0].ops[0].value[0]
    dest = framed[1].ops[0].value[0]
    assert any(n.tag == 5 and n.value.capability and grants[n.value.capability-1].name == 'frame.d.s.set'
               and n.value.args[0].value == dest for n in child.nodes)
    assert prepare_frame(units[1], DEFAULTS, {}) is units[1]
    with pytest.raises(ValueError, match='unproved frame formal'):
        _frame_unit(units[1], defaults=DEFAULTS)
