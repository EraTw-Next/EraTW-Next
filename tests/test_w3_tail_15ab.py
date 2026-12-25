"""Real 4.981 expressions use the same parser, grants and core nodes as the proposed seams."""
from dataclasses import replace
from hashlib import sha256
import os
from pathlib import Path
import re
import sys
from types import SimpleNamespace as N

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.n01 import terms as t, kojo_core as k
from tools.n01.compiler import lower, Unit, Span, Op
from tools.n01.symbols import Symbols, Shared, Definition
from tools.n01.w3_batch_caps_funcs import CSV_HASH
from tools.n01 import w3_tail_15ab as tail

P = Path(os.environ.get('PA_SOURCE', 'D:/AI_studio/ERATW-NEXT/eraTW4.981-261127-SHISHASOSEI-ref'))
D = Path(os.environ.get('PA_OUT', 'D:/AI_studio/ERATW-NEXT-work/phase-a'))
at = Span(1, 0, 1)


def data(name):
    return (P / name).read_bytes()


def row(name, n):
    return data(name).decode('utf-8-sig').splitlines()[n-1].strip()


def src(name):
    return N(path=name, digest=sha256(data(name)).hexdigest(), kind='erb')


def sym(**kwargs):
    return Symbols(native=True, engine_ordered=True, game=True, headers_known=True, macro_names=set(),
                   system_no_target=False, **kwargs)


def test_compound_reads_then_runs_rhs_then_rebinds_address():
    line = row('ERB/DLC/MEDICINE/Drug_Calculation.ERB', 127)
    lhs, rhs = line.split(' += ')
    bank, owner, column = lhs.split(':')
    method = re.fullmatch(r'(\w+)\(ARG\)', rhs)[1].casefold()
    assert (bank, owner, column) == ('EI_BASE', 'mCID', '患者体力')
    dest = t.Slot(bank, (t.Index(t.Slot(owner, (0,))), 0))
    op = Op('store', t.Store(dest, t.Method(method, (t.Slot('ARG', (0,)),)), '+='), at)
    # Include an existing high local; the generated spill may not overwrite it.
    u = Unit('ckbase', at, (op, Op('return', t.Slot('LOCAL', (6,)), at)), (), source_name='CkBase')
    a,b,last = tail.native_ops(N(unit=u), {})
    assert a.value.dest == t.Slot('LOCAL', (7,)) and a.at == b.at == op.at and last == u.ops[-1]
    state = {owner: 0, bank: [4, 100], 'ARG': 0}
    calls = []
    def ev(v):
        if type(v) is t.Method:
            calls.append(v.name); state[owner] = 1; return 3
        if type(v) is t.Expr:
            return ev(v.args[0]) + ev(v.args[1])
        if v.bank == bank:
            return state[bank][ev(v.indices[0].value)]
        return state[v.bank]
    state['LOCAL'] = ev(a.value.value)
    state[bank][ev(b.value.dest.indices[0].value)] = ev(b.value.value)
    assert calls == [method] and state[bank] == [4, 7]
    assert tail.native_ops(N(unit=replace(u, author=True)), {}) == u.ops


def test_callsite_lexical_positions_and_native_builtins(monkeypatch):
    s = sym(methods={'custom_選べない経験'}, builtins={'VARSIZE','CSVTALENT','GETNUM','MATCH','FINDELEMENT'})
    s.private['DEBUG'] = 1
    call = row('ERB/NEWGAME/NEWGAME_CUSTOM.ERB', 1023).removeprefix('SIF ')
    args = t.expression(call,s).args
    assert type(args) is t.BareActuals
    rebuilt = tail.rewritten_actuals(args, (*args[:2], t.Slot('LOCAL',(9,))))
    assert rebuilt.bare == args.bare and rebuilt.indexed == args.indexed and rebuilt[2].indices == (9,)
    ix = t.BareActuals((t.Slot('DEBUG',(2,)),), (), {0})
    assert tail.rewritten_actuals(ix, (t.Slot('LOCAL',(4,)),)).indexed == {0}
    read, call = tail.term_readers(t._resolve_slot, t._builtin)
    monkeypatch.setattr(t,'_resolve_slot',read);monkeypatch.setattr(t,'_builtin',call)
    layout = data('ERB/DLC/DLC.ERH').decode('utf-8-sig')
    size, second = map(int, re.search(r'#DIM SAVEDATA DLC_Toggle,\s*(\d+),\s*(\d+)', layout).groups())
    s.shared['DLC_Toggle'] = Shared('DLC_Toggle','int',size,True,0,1,second=second)
    assert t.expression(row('ERB/DLC/DLCCHIOSEMENU.ERB',4).split('>= ')[1],s) == size
    query = row('ERB/COMMON.ERB',3437).partition('= ')[2]
    assert t.expression(query,s).name == 'CSVTALENT'
    s.shared['PAIR_COLUMN_TYPE'] = Shared('PAIR_COLUMN_TYPE','int',2,False,0,1,const_values=(1,14))
    s.private['ARG_COLUMN_TYPE'] = 1; s.private_parameters=('ARG_COLUMN_TYPE',)
    name = 'MATCH(PAIR_COLUMN_TYPE, ARG_COLUMN_TYPE)'
    lowered = t.expression(name,s)
    assert lowered.name == 'GROUPMATCH' and lowered.args[1:] == (1,14)
    ref = t.Slot('LSUB_特殊効果_参照受取変数',(0,))
    s.private[ref.bank] = None
    assert tail.builtin('FINDELEMENT',(ref, 9),s).args[0] == ref
    s.macro_names.add('CSVTALENT')
    assert tail.builtin('CSVTALENT',(t.Slot('NO',('ARG',)),2),s) is None


def test_nested_pose_with_zero_and_checked_index(monkeypatch):
    shared = {}
    decl = data('ERB/fromEN/SEX_CONSTANTS.ERH').decode('utf-8-sig')
    for table,elements in re.findall(r'#DIM CONST (POSE(?:_A)?_TO_COMNO),MAXPOSE \+ 1\s*=\s*([^;]+)',decl):
        values = tuple(int(re.match(r'T?(\d+)', v.strip())[1]) for v in elements.split(',') if v.strip())
        shared[table] = Shared(table,'int',len(values),False,0,32,const_values=values)
    cq = next(p for p in (P/'CSV').iterdir() if p.name.casefold()=='tequip.csv')
    column = int(re.search(r'(?m)^\s*(\d+)\s*,\s*体位\s*(?:,|$)',cq.read_text('utf-8-sig'))[1])
    s=sym(shared=shared,names={('TEQUIP','体位'):Definition(cq.name,0,column)})
    read,_ = tail.term_readers(t._resolve_slot,t._builtin);monkeypatch.setattr(t,'_resolve_slot',read)
    for line in (row('ERB/DLC/实用设置补丁/实用设置.ERB',667),row('ERB/DLC/实用设置补丁/实用设置.ERB',696),
                 row('ERB/魔改内容/qol/qol_CLOTHES.ERB',505)):
        form=re.search(r'\{(POSE(?:_A)?_TO_COMNO:\(TEQUIP:TARGET:体位\))\}',line)[1]
        v=t.expression(form,s); lookup=v.args[0]
        table=tuple(map(int,lookup.args[0].text.split('/')))
        assert v.name=='TOINT' and lookup.name=='SPLIT_ITEM' and lookup.args[2]==t.Slot('TEQUIP',('TARGET',column))
        assert lookup.args[3]==14 and table[0]==table[13]==0 and table[1] in (60,62)
    assert tail.pose('POSE_TO_COMNO', [t.Index(t.Method('side_effect',()))],s) is None


def test_historical_shadow_keeps_diagnostic_and_cevent_real_body():
    name = 'ERB/口上・メッセージ関連/個人口上/038 Koishi [こいし]/ERATW用古明地恋口上《想起之途》2020 11 11/M_KOJO_K38_(2)セクハラコマンド.ERB'
    assert '1000' in row(name,239) and '100' in row(name,243)
    from tools.n01.kojo_relink import SENDER, book
    recv='ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/M_KOJO_K49_New_Api.ERB'
    name49=row(recv,79)[1:].split('(')[0]; scope=book(recv)
    target=N(unit=Unit(name49.casefold(),Span(79,0,1),(),(),source_name=name49),parameters=(1,2))
    inv=N(linked=True,units=[(src(recv),target.unit,None)],scopes={(recv,79):scope})
    assert tail.counter_target(src(SENDER),1244,name49,scope,inv,{1:target})==1
    assert tail.counter_target(src(SENDER),1244,name49,(49,'other',()),inv,{1:target}) is None
    decl=Shared('cEvent','str',1,True,0,1,chara=True)
    s=sym(methods={'cevent','split_check_c'},shared={'cEvent':decl},reserved={'CEVENT'})
    from tools.authoring.validation import analyze, DiagnosticReport
    story="场景 SYSTEM_TITLE\n若式 FLAG:1 >= 1\n说 A\n另若式 FLAG:1 >= 2\n说 B\n结束\n返回 0\n"
    sd,=analyze(N(files={'mod.story':lower(story.encode(),author=True,aliases={},symbols=s)}),DiagnosticReport())['diagnostics']
    assert sd['code']=='branch-shadowed' and sd['severity']=='error'
    original=Unit('cevent',Span(855, 0,1),(),(),source_name='CEVENT')
    diag=[dict(path=name,code='branch-shadowed',line=243),dict(path=name,code='menu-author-invalid',line=244),sd]
    groups, problems=tail.sources(P,(src(name),src(tail.MISC),N(path='mod.story',kind='story')),
                                   {tail.MISC:(original,)},diag,s,historical_root=P)
    assert problems[name]=={244:'menu-author-invalid'} and problems['mod.story']=={4:'branch-shadowed'}
    assert diag[0]['code']=='branch-shadowed' and tail.blocks(diag[0],historical_erb=False)
    u,=groups[tail.MISC]
    store=next(o for o in u.ops if o.at.line==860 and o.kind=='store')
    ret=next(o for o in u.ops if o.at.line==865 and o.kind=='return-method')
    assert store.value.dest==t.Slot('ARG',(0,)) and store.value.value==t.Slot('TARGET',(0,))
    assert ret.value.name=='split_check_c' and ret.value.args[0].bank=='cEvent' and ret.value.args[1]==t.Literal('/')


def test_five_mark_functions_share_one_authorized_cell():
    s=sym();s.sum_sizes['M']=200
    original=data(tail.MARK).decode('utf-8-sig').splitlines()
    ops = {}
    for header,rowno in [(4,5),(next(n for n,l in enumerate(original,1) if l.startswith('@MARK_MESSAGE_A')),75),
                          (next(n for n,l in enumerate(original,1) if l.startswith('@MARK_MESSAGE_P')),147),
                          (next(n for n,l in enumerate(original,1) if l.startswith('@MARK_MESSAGE_S')),173),
                          (next(n for n,l in enumerate(original,1) if l.startswith('@MARK_MESSAGE_R')),233)]:
        name=original[header-1].strip()[1:].split('(')[0].strip()
        txt=original[rowno-1]; cell=t.slot(re.search(r'\bM:1\b',txt)[0],s)
        a=Span(rowno,0,1)
        v=t.Store(cell,0) if name=='MARK_MESSAGE' else cell
        ops[name]=Unit(name.lower(),Span(header,0,1),(Op('store' if isinstance(v,t.Store) else 'return',v,a),),(),source_name=name)
    binds=[(src(tail.MARK),u,None) for u in ops.values()]
    inv=N(linked=True,symbols=s,units=binds,manifest=[N(path='CSV/VariableSize.csv',digest=CSV_HASH)])
    targets={i:N(unit=v) for i,v in enumerate(ops.values(),1)}
    grants=tail.link_mark(inv,targets,())
    assert {b.name for b in grants}=={'w52.M','write.w52.M'}
    assert targets[1].unit.ops[0].value.dest==t.Slot('w52.M',(1,))
    assert all(targets[i].unit.ops[0].value==t.Slot('w52.M',(1,)) for i in range(2,6))
    inv.units[0]=(N(path='mod.story',digest=tail.PINS[tail.MARK],kind='story'),binds[0][1],None)
    assert not tail.link_mark(inv,{1:N(unit=binds[0][1])},())


def test_recover_forwards_and_csv_reset_never_grants_core():
    s=data(tail.COMMON).decode('utf-8-sig').splitlines()
    assert s[601].strip().startswith('JUMP RECOVER_BASE(') and s[626].startswith('@RECOVER_BASE(')
    p=(t.Slot('ARG',(0,)), t.Slot('LOCAL',(1,)),t.Slot('LOCAL',(2,)),1,t.Slot('ARGS',(1,)))
    jump=Op('jump',t.Call('recover_base',p),Span(602,0,1))
    u=Unit('recover',Span(593,0,1),(jump,),(),source_name='RECOVER')
    child=Unit('recover_base',Span(627,0,1),(),(),source_name='RECOVER_BASE')
    caller=N(unit=u,result=k.I64,parameters=(1,1,2,2),block=1)
    to=N(unit=child,result=k.I64,parameters=(1,1,1,1,2),block=2)
    inv=N(units=[(src(tail.COMMON),u,None),(src(tail.COMMON),child,None)])
    op,=tail.native_ops(caller,{'recover_base':to},inv)
    assert op.kind=='form-jump' and op.value.args==p
    to.result=k.VOID
    assert tail.native_ops(caller,{'recover_base':to},inv)==(jump,)
    rst=Unit('ca_reset_csv_slot',Span(2,0,1),(),(),source_name='CA_RESET_CSV_SLOT')
    real=src(tail.RESET)
    assert row(tail.RESET,12)=='COPYCHARA SOURCE_SLOT, CHARACTER'
    assert (row(tail.RESET,10),row(tail.RESET,11),row(tail.RESET,13))==('SOURCE_SLOT = CHARANUM','ADDCHARA CSV_NO','DELCHARA SOURCE_SLOT')
    assert 'CA_ENTITY_VALID(CHARACTER)' in row(tail.RESET,8) and 'INRANGE(CHARACTER, 1, CHARANUM - 1)' in row(tail.RESET,6)
    assert tail.compat_site(real,rst,12,system_compat=True)
    assert not tail.compat_site(real,rst,12,system_compat=False)
    assert not tail.compat_site(real,replace(rst,author=True),12,system_compat=True)
    sort=Unit('qol_sort_list',Span(272,0,1),(),(),source_name='QOL_SORT_LIST')
    for line in (300,302,309):
        method=tail.compat_site(src(tail.SORT),sort,line,system_compat=True)
        assert method and method in row(tail.SORT,line)
    assert not tail.compat_site(src(tail.SORT),sort,309,system_compat=False)
    assert not tail.compat_site(N(path=tail.RESET,digest='altered',kind='erb'),rst,12,system_compat=True)
