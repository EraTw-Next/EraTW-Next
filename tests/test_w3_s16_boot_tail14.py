from dataclasses import replace
from itertools import count
from operator import add, eq, ge, le, lt

import pytest

from tools.n01.batch import Source
from tools.n01.binary_pack import _ERH, read_requirements
from tools.n01.compiler import Op, Private, PrivateRef, Span, Unit
from tools.n01.kojo_core import _AxisTest, lower_unit
from tools.n01.symbols import Symbols
from tools.n01.terms import (BareActuals, BorrowedIntVector, Builtin, Call, Choice, Expr, Format, FormCall,
                            Index, Literal, Parameter, RandomIndex, SharedTextSlot, Slot, Store)
from tools.n01.w3_s16_boot_tail14 import late_query, ordered_store, private_shape, route_arm, ufufu_view


def at(n):
    return Span(n, 0, 1)


def local(n):
    return Slot('LOCAL', (n,))


def fresh():
    ids = count(40)
    return lambda bank: Slot(bank, (next(ids),))


def test_postfix_assignment_snapshots_rhs_before_address_and_never_adds_a_write_grant():
    # BONUS2.ERB:2177 and the two nRoster:(LOCAL:n++) cases.
    counter = local(1)
    dst = Slot('NROSTER', (0,))
    ops = ordered_store(dst, counter, counter, at(2177), fresh(), [Private('NROSTER', 12, True, at(1))], post=True)
    rows = [o.value for o in ops]
    assert rows[0].value == rows[1].value == counter
    assert rows[2].dest == counter and rows[3].value == rows[0].dest
    safe, original = rows[2].value, rows[3].dest.indices[0].value
    for old, pair in ((7, (8, 7)), (2**63 - 1, (2**63 - 1, 2**63 - 2))):
        read = lambda value: old if value == rows[1].dest else value
        def sample(choice):
            node = choice.yes if eq(*map(read, choice.test.args)) else choice.no
            return add(*map(read, node.args)) if isinstance(node, Expr) else read(node)
        assert (sample(safe), sample(original)) == pair
    live = RandomIndex(3)
    ops = ordered_store(SharedTextSlot('RESULTS', (0,)), Literal('杯'), live, at(2177), fresh(), [], operator="'=")
    assert ops[1].value.value is live and ops[2].value.dest.indices == (Index(ops[1].value.dest),)
    for bank in ('CALLNAME', 'NICKNAME', 'MASTERNAME'):
        with pytest.raises(ValueError):
            ordered_store(SharedTextSlot(bank, (0,)), Literal('称呼'), 59, at(129), fresh(), [], operator="'=")
    with pytest.raises(ValueError):
        ordered_store(dst, 1, live, at(3), fresh(), [], operator='+=')


def test_postfix_in_static_string_method_stays_on_the_taken_edge(tmp_path):
    from tests.test_w3_frame_join import _frame_output

    raw = """@SYSTEM_TITLE
RETURN SelectName(1) == "Alpha" && SelectName(0) == "Beta"
@SelectName(Condition)
#FUNCTIONS
#DIM Condition
#DIMS Options, 3
#DIM CursorN
CursorN = 0
SIF Condition
 Options:(CursorN++) = Alpha
Options:(CursorN++) = Beta
GOTO Pick
Options:(CursorN++) = invalid
$Pick
RETURNF Options:0
"""
    grants, (outcome,) = _frame_output(tmp_path, [raw])
    assert outcome == dict(State=2, Code='OK', Scalar=1, Text='')
    assert {'frame.s.i.postinc', 'frame.s.s.set'} <= grants[0].keys()


def test_real_game_score_appends_keep_typed_erh_pairs():
    import os
    from pathlib import Path
    from tests.n01_linked import original_public, public_package
    from tools.n01 import binary_pack as bp

    if not (root := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for original postfix counters')
    entries = {
        'ERB/fromEN/Custom_Commands/Add_CUSTOM_COM0 Game List.ERB': (
            'add_game_default_calculation', 'add_game_default_calculation_with_values'),
        'ERB/コマンド関連/COMF/依頼/一般依頼92_fairy_prank.ERB': ('irai_一般92_find_accomplices',),
        'ERB/COMMON.ERB': ('get_targetnum', 'shirahu'),
    }
    inv = original_public(Path(root), entries, b'@SYSTEM_TITLE\nCALL ADD_GAME_DEFAULT_CALCULATION()\nRETURN 0\n')
    _, _, grants = public_package(inv)
    assert {'write.erh.' + name for name in (
        'ADD_GAME_WINNERS', 'ADD_GAME_WINNER_COUNT', 'ADD_GAME_LOSERS', 'ADD_GAME_LOSER_COUNT',
        'Add_ACCOMPLICES', 'Add_ACCOMPLICECOUNT')} <= {g.name for g in grants}
    header = bp._ERH_HEADERS['erh.ADD_GAME_WINNERS'][0]
    altered = tuple(replace(s, digest='0' * 64) if s.path == header else s for s in inv.manifest)
    assert not bp.full_layout(replace(inv, manifest=altered, blocked=[]), {'op': {}})[1]['titleBound']
    with pytest.raises(ValueError, match='shared pair'):
        ordered_store(Slot('ADD_GAME_WINNERS', (0,)), 1, Slot('Add_ACCOMPLICECOUNT', (0,)),
                      at(147), fresh(), [], post=True, shared_symbols=inv.symbols)


def test_genuine_csv_frame_extents_and_non_integer_or_oversize_rejections():
    symbols = Symbols(native=True, game=True, engine_ordered=True, macro_names=set(), builtins={'VARSIZE'})
    symbols.table('CSV/VariableSize.csv', b'RELATION,301\nITEM,1200\n')
    assert private_shape('#DIM', ['VARSIZE("RELATION")'], symbols) == (301,)
    assert private_shape('#DIM', ['10', '100'], symbols) == (10, 100)
    for directive, dims in (('#DIM', ['VARSIZE("ITEM")']), ('#DIM', ['6 * VARSIZE("ITEM")']),
                            ('#DIM', ['300*100']), ('#DIM', ['100', '15']), ('#DIMF', ['1'])):
        with pytest.raises(ValueError):
            private_shape(directive, dims, symbols)


def test_findchara_does_not_consume_a_needle_on_invalid_bounds_but_does_on_an_empty_valid_range():
    def run(lo, hi, n=3):
        cells, sampled = {}, []
        expr = late_query(Builtin('FINDCHARA', (Slot('CFLAG', ('MASTER', 7)), RandomIndex(4), lo, hi)),
                          lambda v: v, fresh())
        def read(v):
            if type(v) is int:
                return v
            if isinstance(v, Slot):
                return n if v.bank == 'CHARANUM' else cells[v]
            if isinstance(v, _AxisTest):
                cells[v.temp] = read(v.source)
                return read(v.test)
            if isinstance(v, Expr):
                a, b = map(read, v.args)
                return {'&&': lambda a, b: a and b, '>=': ge, '<=': le, '<': lt}[v.op](a, b)
            if isinstance(v, Choice):
                return read(v.yes if read(v.test) else v.no)
            if isinstance(v, RandomIndex):
                sampled.append(v.bound)
                return 2
            start, end, actor, column, needle = map(read, v.args)
            assert actor == 0 and column == 7  # Unused actor expression was never read.
            if not (0 <= start < n and 0 <= end <= n):
                raise IndexError
            return next((i for i in range(start, end) if [1, 2, 1][i] == needle), -1)
        try:
            result = read(expr)
        except IndexError:
            result = 'range fault'
        return result, sampled
    assert run(1, 3) == (1, [4])
    assert run(2, 1) == (-1, [4])
    assert run(3, 3) == run(0, 4) == ('range fault', [])
    q = Builtin('FINDCHARA', (Slot('CFLAG', ('MASTER', 7)), RandomIndex(4), local(7)))
    expr = late_query(q, lambda v: Builtin('host.random', (v.bound,)) if isinstance(v, RandomIndex) else v, fresh())
    u = Unit('search', at(28), (Op('store', Store(local(0), expr), at(28)), Op('return', 0, at(29))), ())
    grants = read_requirements([(1, u)])
    nodes = lower_unit(u, bindings=grants).nodes
    assert {'query.FINDCHARA.CFLAG.2', 'CHARANUM', 'host.random'} <= {g.name for g in grants}
    assert any(n.tag == 2 for n in nodes) and all(1 <= n.tag <= 7 for n in nodes)


def test_closed_callback_arms_forward_real_vectors_and_values_but_deny_unproved_targets():
    def arm(path, digest, line, owner, key, width, args, *, child=None, refs=(), root=None, domain=(), foreign=False):
        name = key.casefold()
        cloc, tloc = (path, 0), (child or path, 1)
        owner = Unit(owner, at(1), (), (), private=refs)
        params = tuple(Parameter(Slot(refs[i].name, (0,)), None) if i < len(refs)
                       else Parameter(Slot('ARG', (i,)), 0) for i in range(width))
        target = Unit(name, at(16), (), (), params, refs, source_name=key)
        op = Op('try-form-args', FormCall(Format(('name',)), args), at(line))
        return route_arm(Source(path, digest, 'utf-8'), (cloc, owner), op, tloc, target,
                         names={name: [tloc]}, scopes={cloc: 'book', tloc: 'another' if foreign else 'book'},
                         domain=domain, root=root)
    mob = 'ERB/BBAS_MOB/MOB_SET_COMBINATION.ERB'
    mh = '423eaab5dae155b6fc64a0cc9f7c3c6d3825c9ca5eb2c9989d8d2cccc3dc9d84'
    refs = tuple(PrivateRef(n, False, at(i)) for i, n in enumerate(('COL_DATA', 'PALETTE'), 8))
    args = BareActuals((Slot('COL_DATA', (0,)), Slot('PALETTE', (0,)), local(0)), {0, 1})
    src = Source('ERB/BBAS_MOB/MOB_CREATE.ERB', '76c04ce7d32ac44fffb3c2407db874ad2300e9d6bca40776a5eba466d433632a', 'utf-8')
    edge = Op('call', Call('set_mob_combination', BareActuals((*args[:2], Literal('和風'), 7), {0, 1})), at(87))
    parent = Unit('mob_string_create', at(11), (edge,), (), private=(Private('PALETTE', 128, True, at(17)), Private('COL_DATA', 10, True, at(20))))
    root = (src, parent, edge)
    for width in (2, 3):
        key = 'SET_MOB_COMBINATION_' + ('基礎_髮色_和風' if width == 2 else '和風')
        call = arm(mob, mh, 13, 'set_mob_combination', key, width, args, refs=refs, root=root)
        assert call.args == (BorrowedIntVector('COL_DATA'), BorrowedIntVector('PALETTE'), local(0))[:width]
    with pytest.raises(ValueError):
        arm(mob, mh, 13, 'set_mob_combination', 'SET_MOB_COMBINATION_和風', 2, args, refs=refs, root=(src, replace(parent, private=parent.private[:1]), edge))
    body = 'ERB/BODY_INFO/PRINT_STATE_BODYGRAPH.ERB'
    bh = '901c158c4ba26ad0d20b2c92f8ad0071c8ad6e4c49f3b88d85a54bd7f48be8ab'
    assert arm(body, bh, 28, 'get_string_state_general', '肉体情報_M', 1, (local(0), 80),
               child='ERB/BODY_INFO/BODY_INFO.ERB', domain=('肉体情報_m',)) == ('pass', 'drop')
    mod = 'ERB/fromEN/Custom_Commands/Sex Modules/ADD_SEX_MODULES.ERB'
    h = '89d134004e56aa958a8867ae1583473026b82380a60ba934cb468bd191abb5be'
    for line, prefix, width in ((208, 'ABLE', 1), (311, 'ACTION', 2)):
        assert arm(mod, h, line, 'add_sex_module_com_able' if width == 1 else 'add_sex_module_execute',
                   'ADD_SEX_' + prefix + '_3_6', width, (5, 37)[:width],
                   child=mod.rpartition('/')[0]+'/Modules/MODULE_FINGERING.ERB') == ('pass',) * width
    qol = 'ERB/魔改内容/qol/qol_item.ERB'
    h = '168f72077251531f332b3a46a6157092bc8ad260f4579a0d0b2cb5595835f6b8'
    for key, domain in (('ITEM_BUY_瓶', ('ITEM_BUY_瓶',)), ('ITEM_BUY_UNIQUE', ('ITEM_BUY_UNIQUE',))):
        assert arm(qol, h, 288, 'qol_item_buy', key, 2, (7, 9), domain=domain) == ('pass', 'pass')
    with pytest.raises(ValueError):
        arm(qol, h, 288, 'qol_item_buy', 'ITEM_BUY_UNIQUE', 2, (7, 9), domain=('ITEM_BUY_UNIQUE', 'PERSISTED_CUSTOM'))
    k69 = 'ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB'
    kh = 'f63dc84e9c271fcfda035cf99c89b7eead353809ffffb2f97bd88c31cb01f65a'
    assert arm(k69, kh, 586, 'k69_callkojo_ev', 'EV', 2, (1, 2), domain=('ev',)) == ('pass', 'pass')
    with pytest.raises(ValueError):
        arm(k69, kh, 586, 'k69_callkojo_ev', 'EV', 2, (1, 2), domain=('EV',), foreign=True)


def test_ufufu_view_reads_live_shared_index_without_reborrowing_all_ten_thousand_rows():
    path = 'ERB/魔改内容/UFUFU_LOG.ERB'
    src = Source(path, '1e731b8b5e5580e1bcc0019a236a92e73971ad0dc10b54fc0c05c0bf24396f42', 'utf-8')
    edge = ((path, 'show_ufufu_history', 182),)
    param = Slot('ARR_IDS', (0,))
    tgt = 'print_ufufu_log_list'
    op = Op('call', Call(tgt, BareActuals((Slot('TEMP_LOG_ROWS', (0,)), 20, 1, 8), {0})), at(182))
    read = Store(Slot('L_ROW_INDEX', (0,)), Slot('ARR_IDS', ('L_IDX',)))
    u = Unit(tgt, at(534), (Op('store', read, at(556)),), (),
             tuple(Parameter(p, None) for p in (param, local(1), local(2), local(3))), (PrivateRef('ARR_IDS', False, at(535)),))
    out, body = ufufu_view(src, op, u, edge, _ERH['erh.TEMP_LOG_ROWS'])
    assert out.value.args == (20, 1, 8) and not body.private
    assert body.ops[0].value.value == Slot('TEMP_LOG_ROWS', ('L_IDX',))
    writer = replace(u, ops=(*u.ops, Op('store', Store(param, 1), at(557))))
    for bad, inbound in ((writer, edge), (u, (*edge, (path, 'writer', 162)))):
        with pytest.raises(ValueError):
            ufufu_view(src, op, bad, inbound, _ERH['erh.TEMP_LOG_ROWS'])
