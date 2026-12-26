from dataclasses import replace
from types import SimpleNamespace as N
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.n01 import w3_f0d1_salvage as w
from tools.n01.batch import Source
from tools.n01.compiler import Span, Unit


def test_selected_k49_counter_only():
    name = 'M_KOJO_MESSAGE_MESSAGECHECK_PRI_GENERAL_K49'
    u = Unit(name.lower(), Span(79, 0, 1), (), (), source_name=name)
    caller = Source(w.SENDER, w.SENDER_SHA, 'utf-8')
    receiver = Source(w.K49, 'ab' * 32, 'utf-8')
    scope = w.book(w.K49)
    inventory = N(linked=True, scopes={(w.K49, 79): scope}, units=[(receiver,u,None)])
    live = {1: N(unit=u,parameters=(1,2))}
    def resolve(line=1244, selected=scope, digest=receiver.digest):
        return w.counter_target(caller,line,name,selected,inventory,live,selected_digest=digest)
    assert resolve() == 1
    assert resolve(239) is None and resolve(selected=(49,'other',())) is None
    assert resolve(digest='cd' * 32) is None
    live[1].parameters = (1,1)
    assert resolve() is None


def sort_site():
    src = Source(w.QOL, w.QOL_SHA, 'utf-8')
    unit = Unit('qol_sort_list', Span(272, 0, 1), (), (), source_name='QOL_SORT_LIST')
    cells = {name: object() for name in ('VAR_STR','SORT_VALUES','LINKED_ARRAYS','IS_ASC','CHARA_CNT','CHARA_LIST')}
    frame = object()
    values = {cells['VAR_STR']:'TALENT:7:312', cells['LINKED_ARRAYS']:['CHARA_LIST']}
    return src, unit, cells, values, dict(system_frame=frame, current_frame=frame, private=cells.get,
                                           value=values.__getitem__, bound_ref=lambda h: h is cells['CHARA_LIST'])


def test_qol_queries_are_scoped_to_private_character_expression():
    src, u, cells, values, kw = sort_site()
    table = {'TALENT:7:312': 9}
    def run(line, args):
        def invoke(method, params):
            if method == 'EXISTVAR': return int(params[0] in table and params[1] == 1)
            assert method == 'GETVAR'
            return table[params[0]]
        return w.qol_sort_call(src,u,line,args,invoke=invoke,**kw)
    variable = cells['VAR_STR']
    assert run(300,(variable,1)) == 1 and run(302,(variable,)) == 9
    assert run(300,(variable,False)) is None and run(302,(object(),)) is None
    values[variable] = 'FLAG:7:312'
    assert run(302,(variable,)) is None
    kw['current_frame'] = object()
    values[variable] = 'TALENT:7:312'
    assert run(302,(variable,)) is None


def test_sort_passes_original_handles_to_native_and_refuses_foreign_ref():
    src, u, cells, values, kw = sort_site()
    operands = tuple(cells[k] for k in ('SORT_VALUES','LINKED_ARRAYS','IS_ASC','CHARA_CNT'))
    calls = []
    def native(method, args):
        calls.append((method,args))
        return len(args)
    def run(unit=u):
        return w.qol_sort_call(src,unit,309,operands,invoke=native,**kw)
    assert run() == 4
    assert run(replace(u,author=True)) is None
    kw['bound_ref'] = lambda _: False
    assert run() is None
    kw['bound_ref'] = lambda v: v is cells['CHARA_LIST']
    values[cells['LINKED_ARRAYS']] = ['CHARA_LIST','TARGET']
    assert run() is None
    assert calls == [('ARRAYMSORTEX',operands)] and calls[0][1] is operands
