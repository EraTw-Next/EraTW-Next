"""Original 4.981 source shapes; these tests do not need a full pack or a running host."""
from dataclasses import replace
from pathlib import Path
import sys
import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.n01.batch import Source
from tools.n01.compiler import Op, PrivateRef, Span, Unit
from tools.n01.symbols import Symbols
from tools.n01.terms import BareActuals, Call, Expr, Index, Invalid, Literal, Parameter, SharedTextSlot, Slot, Store
from tools.n01.w3_s16_preproc_batch92 import ReleasePP, batch92, k69_candidates, resource_actuals, resource_row

PUBLIC = ('public', 0xffffffff)
def span(n):
    return Span(n, 0, 1)

def source(path, digest):
    return Source(path, digest, 'utf-8')

def unit(name, n, ops=(), **kw):
    return Unit(name.casefold(), span(n), ops, (), source_name=name, **kw)

def test_release_parser_keeps_only_enabled_statements_and_raw_payloads():
    pp = ReleasePP({'ON'})
    rows = ['[IF_DEBUG]', '@INVISIBLE', '[IF_NDEBUG]', ';!;SIF LINECOUNT > 0',
            'CLEARLINE 1 ;#; gated', '[ENDIF]', '@STILL_INVISIBLE', '[ENDIF]',
            '[SKIPSTART]', '[IF_NDEBUG]', '{', '[ENDIF]', '[SKIPSTART]', '[SKIPEND]',
            ';#;SIF 0', ';!ordinary comment', '#!not_a_debug_marker',
            'PRINTFORM like ;#; not a comment', 'SIF "a;#;b" == ;!; "a;#;b"',
            '[IF OFF]', 'THROW bad', '[ELSEIF ON]', ';!;PRINTL first',
            '[ELSE]', 'THROW bad', '[ENDIF]']
    active = [(n, out.rstrip()) for n,line in enumerate(rows,1) if (out := pp.line(n,line)) is not None]
    assert active == [(4,'SIF LINECOUNT > 0'), (5,'CLEARLINE 1'), (17,'#!not_a_debug_marker'),
                      (18,'PRINTFORM like ;#; not a comment'), (19,'SIF "a;#;b" ==   "a;#;b"'), (23,'PRINTL first')]
    assert pp.finish(len(rows)) == ((13,'duplicate SKIPSTART'),)

def test_public_com_v0_is_the_original_cell_not_private_or_whole_vector():
    src = source('ERB/コマンド関連/COMF/COMF120 クンニ強制.ERB','c7e7193999bf57b94bc0fc08d4541e533e49d9518bbcdb3d07cdd009b7e96d80')
    csv = source('CSV/VariableSize.csv','b3fddc52f05987baa09cf868f5209801b29603d983cc32dcaf5b3c29fc13c787')
    op = Op('store',Store(Slot('V',(0,)),23),span(217))
    owner = unit('CAN_COM120',73,(op,))
    sym = Symbols(native=True,game=True,sum_sizes={'V':200})
    args = dict(book=None,scope=PUBLIC,symbols=sym,manifest=(src,csv))
    cell = batch92(src,owner,op,**args)
    assert cell.at(0) == op.value.dest
    with pytest.raises(Invalid):
        cell.at(1)
    assert batch92(src,owner,op,**(args | {'scope':('author',17)})) is None
    bad = op._replace(value=Store(Slot('V',(1,)),23))
    assert batch92(src,replace(owner,ops=(bad,)),bad,**args) is None

def test_fixed_ifon_and_set_dates_keep_the_live_saved_array_identity():
    from tools.n01.binary_pack import _ERH, _ERH_HEADERS
    def capture(owner_name, op_line, src, target_name, target_line, dst, formal, pos, actual, actuals, indices):
        head = span(target_line)
        op = Op('call',Call(target_name.casefold(),BareActuals(actuals,indices)),span(op_line))
        owner = unit(owner_name,1,(op,))
        ref = PrivateRef(formal,False,head)
        params = ((Parameter(Slot('Value',(0,)),None), Parameter(Slot('ARGS',(0,)),Literal('')))
                  if pos == 0 else tuple(Parameter(Slot(n,(0,)),None if n==formal else 0)
                                         for n in ('P_ID',formal,'NumberDates','所要時間')))
        target = unit(target_name,target_line,private=(ref,),params=params)
        wire = 'erh.'+actual
        field = replace(_ERH[wire],source=2)
        h = source(*_ERH_HEADERS[wire])
        return batch92(src,owner,op,scope=PUBLIC,book=None,manifest=(src,dst,h),
                       symbols=Symbols(native=True,game=True,shared={actual:field}),
                       target=target,target_src=dst,target_scope=PUBLIC,target_book=None)
    a = ('GETINFO_DLC_2',28,source('ERB/DLC/GETINFODLC.ERB','1cacb3b8aa6c2452dacd322de45f39119f7ede7e0a73c40e50a8b589a8a93223'),
         'IFOn',40,source('ERB/DLC/DLCCHIOSEMENU.ERB','4c1a447d97635ac1d7a2dbceee210fffcf28325bf576a968d16488b861e6d639'),
         'Value',0,'ENCOUNTDLC',(Slot('ENCOUNTDLC',(0,)),Literal('防袭击补丁')))
    switch = capture(*a,{0})
    assert switch.formal == 0 and switch.at(0).bank.removeprefix('erh.') == 'ENCOUNTDLC'
    assert capture(*a,set()) is None  # indexed cell zero is not a whole-array actual
    dates = capture('SLEEP_RESIDENT',315,source('ERB/MOVEMENTS/SLEEP.ERB','1e16b72541a3e7532268a4db78f03f78057d43c5871a690ee4a7fa00632aaa84'),
                    'SET_DATES',432,source('ERB/fromEN/Addition/Group Dates/MOREDATES_HELPERS.ERB','4d344906453c379dfe042f89d4147f6552cc21d41767dd7c9a4d667753cd1ba7'),
                    'C_IDS',1,'Datees',(99,Slot('Datees',(0,)),Slot('NumberOfDates',(0,))),{1})
    axis = Index(Slot('LOCAL',(0,)))
    assert dates.formal == 1 and dates.extent == 300 and dates.at(axis).indices == (axis,)
    assert dates.at(299).bank.removeprefix('erh.') == 'Datees'
    with pytest.raises(Invalid):
        dates.at(300)

def test_k69_literal_pair_preserves_middle_role_and_book_scope():
    src = source('ERB/K69_1_拡張.ERB','f63dc84e9c271fcfda035cf99c89b7eead353809ffffb2f97bd88c31cb01f65a')
    caller=(src.path,5)
    p,s = '別人変身版_EVENT_K69','_ONABARE_1'
    call = Call('k69_callkojo',(Literal(p),Literal(s),Slot('ARG',(0,))))
    names = {(p+mid+s).casefold():[('author1',i)] for i,mid in enumerate(('', '_K70', '_ROLE1', '_KX', '_ROLE2','_K01'))}
    scopes = {caller:'K69/1', **{loc[0]:'K69/1' for loc in names.values()}}
    hits = k69_candidates(call,names,caller,scopes,(), 'ROLE1',src)
    assert list(hits.values()) == [('author1',i) for i in range(3)]
    scopes['author1',1]='K69/0'
    with pytest.raises(Invalid):
        k69_candidates(call,names,caller,scopes,(), 'ROLE1',src)
    key=(p+'_K70'+s).casefold()
    assert k69_candidates(call,names,caller,scopes,{(caller,key):('author1',1)}, 'ROLE1',src)[key] == ('author1',1)
    with pytest.raises(Invalid):
        k69_candidates(call._replace(args=(Slot('ARGS',(0,)),Literal(s))),names,caller,scopes,(), 'ROLE1',src)

def test_real_resource_signatures_distinguish_empty_text_one_and_catch():
    def sig(name, seventh):
        defaults = (0,Literal(''),Literal(''),Literal(''),Literal(''),Literal(''),seventh,-1,0)
        return unit(name,1,params=tuple(Parameter((SharedTextSlot if type(v) is Literal else Slot)('P',(i,)),v)
                                         for i,v in enumerate(defaults)))
    actuals = resource_actuals('(1, "", "", "", "", "", , , 59)',
                                lambda s: Literal('') if s=='""' else int(s))
    assert actuals[6:9] == (None,None,59)
    for tgt,expected in ((sig('SPIRIT_GET_BASE_RESOURCE',Literal('')),Literal('')), (sig('DAIRICN_GET_BASE_RESOURCE',1),1)):
        assert resource_row(tgt,actuals).args[6:] == (expected,Expr('-', (1,)),59)
    tgt = sig('HIGHRES_GET_BASE_RESOURCE',1)
    assert resource_row(replace(tgt,params=(*tgt.params[:6],tgt.params[6]._replace(default=None),*tgt.params[7:])),actuals) is None
    assert resource_row(None,actuals) is None
    assert resource_actuals(',1,,',int) == (1,None)
