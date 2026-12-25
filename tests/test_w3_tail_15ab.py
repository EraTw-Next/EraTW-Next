"""4.981 source witnesses, with ordinary v1 nodes / frame arguments as the observable output."""
import os
import re
import sys
from dataclasses import replace
from hashlib import sha256
from pathlib import Path

import pytest
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.n01 import terms as t, w3_tail_15ab as h
from tools.n01.batch import Source, _resolve_const_vectors, _game_headers
from tools.n01.compiler import Op, Span, Unit, lower
from tools.n01.kojo_core import Binding, CoreCall, Effect, Return, lower_units
from tools.n01.symbols import Symbols
from tools.n01.w3_batch_caps_funcs import CSV_HASH

P = Path(os.environ.get('PA_SOURCE', 'D:/AI_studio/ERATW-NEXT/eraTW4.981-261127-SHISHASOSEI-ref'))


def witness(path):
    data = (P / path).read_bytes()
    return Source(path, sha256(data).hexdigest(), 'utf-8-sig'), data.decode('utf-8-sig').splitlines()


def symbols():
    return Symbols(native=True, engine_ordered=True, game=True, headers_known=True, macro_names=set(),
                   builtins=frozenset(('CSVTALENT', 'VARSIZE', 'MATCH', 'FINDELEMENT', 'GETNUM')))


def test_e_compound_reads_old_actor_before_call_but_writes_reselected_actor():
    _, code = witness('ERB/DLC/MEDICINE/Drug_Calculation.ERB')
    assert code[126].strip() == 'EI_BASE:mCID:患者体力 += DRUG_HP(ARG)'
    _, columns = witness('CSV/EI_BASE.csv')
    col = next(int(line.split(',')[0]) for line in columns if line.split(',')[1:2] == ['患者体力'])
    at = Span(127, 0, 14)
    axis, arg = t.Slot('mCID', (0,)), t.Slot('ARG', (0,))
    cell = t.Slot('EI_BASE', (t.Index(axis), col))
    update = h.compound(t.Store(cell, t.Method('drug_hp', (arg,)), '+='))
    params = (t.Parameter(arg, 0),)
    proc = Unit('ckbase', at, (Op('store', update, at), Op('return', 0, at)), (), params)
    # A callee that changes mCID distinguishes the two legal E lookups from an incorrect alias.
    method = Unit('drug_hp', at, (Op('store', t.Store(axis, 1), at), Op('return-method', 9, at)), (), params,
                  method=at, returns='int')
    grants = (Binding(1, 'read', 'mCID', (1,), 1, 1, 1), Binding(2, 'write', 'write.mCID', (1,1), 0,3,2,4),
              Binding(3, 'read', 'EI_BASE', (1,1),1,1,1), Binding(4,'write','write.EI_BASE',(1,1,1),0,3,2,4))
    block, callee = lower_units((proc,method), bindings=grants)
    def order(node):
        yield node.value
        if isinstance(node.value, Return): return
        yield from order(block.node(node.value.next.node))
    steps = list(order(block.node(block.entry))) if type(block.entry) is int else list(order(block.nodes[0]))
    def reads(expr):
        return [expr.value] * (expr.tag == 4) + [c for child in expr.args for c in reads(child)]
    j = next(i for i,s in enumerate(steps) if isinstance(s, CoreCall))
    assert steps[j].target.block == callee.block
    assert any(3 in reads(a) and 1 in reads(a) for s in steps[:j] for a in getattr(s,'args',()))
    write = next(s for s in steps[j+1:] if isinstance(s,Effect) and s.capability == 4)
    assert reads(write.args[0]) == [1] and 3 not in reads(write.args[-1])
    signed = h.compound(t.Store(cell, t.Expr('-', (2,)), '+='))
    assert (signed.operator,signed.value) == ('-=',2)


def test_private_actuals_keep_positions_and_do_not_manufacture_borrows_or_defaults():
    _, code = witness('ERB/NEWGAME/NEWGAME_CUSTOM.ERB')
    words = re.search(r'CUSTOM_選べない経験\(([^)]+)\)', code[1022])[1].split(', ')
    user = t.Slot(words[2], (0,))
    real = t.BareActuals([t.Slot(n,(0,)) for n in words], {0,1,2})
    moved = t.Slot('frame.s.i', (9,1,0))
    after = h.rebound(real, [moved if x == user else x for x in real])
    assert tuple(after) == (*real[:2], moved) and after.bare == {0,1,2} and not after.indexed
    holes = t.BareActuals([None,user], set(), {1})
    fixed = h.rebound(holes,(None,moved))
    assert fixed[0] is None and fixed.indexed == {1} and not fixed.bare
    assert type(h.rebound(t.FormArgs([user]),[moved])) is t.FormArgs


def test_original_builtin_shapes_bind_declared_extents_template_ids_and_search_identity():
    s = symbols()
    _, dlc = witness('ERB/DLC/DLCCHIOSEMENU.ERB')
    # Actual 2D ERH, not a value substituted for the switch at index 0.
    header = 'ERB/DLC/DLC.ERH'
    if not (P/header).is_file(): header = next((P/'ERB').rglob('DLC.ERH')).relative_to(P).as_posix()
    s.header(header,(P/header).read_bytes())
    bank = re.search(r'VARSIZE\("([^"]+)"\)',dlc[3])[1]
    assert h.builtin('VARSIZE',(t.Literal(bank),),s) == 200
    _, lines = witness('ERB/fromEN/Addition/ADD_EXTENDED_TRAITS.ERB')
    assert 'CSVTALENT(NO:ARG, GETNUM(TALENT, "体型"))' in lines[36]
    args = (t.Slot('NO', ('ARG',)),t.GetNum('TALENT',t.Literal('体型')))
    assert h.builtin('CSVTALENT',args,s) == t.Builtin('CSVTALENT',args)
    assert h.builtin('CSVTALENT',(args[0],t.Literal('体型')),s) is None
    f = next((P/'ERB').rglob('TEMP_CHARA_LIST_BY_DT.ERH'))
    s.header(f.relative_to(P).as_posix(),f.read_bytes())
    _resolve_const_vectors(s,strict=True)
    needle = t.Slot('ARG_COLUMN_TYPE',(0,))
    assert h.builtin('MATCH',(t.Slot('PAIR_COLUMN_TYPE',(0,)),needle),s) == t.Builtin('GROUPMATCH',(needle,1,14))
    head = 'LSUB_特殊効果_参照受取変数'
    args = (t.Slot(head,(0,)),t.Slot('COM641_AC_記録配列_特殊効果',(0,)))
    assert h.builtin('FINDELEMENT',args,replace(s,private={head.upper():None})) == t.Builtin('FINDELEMENT',args)
    actual = (t.Slot('TARGET',(0,)),t.Method('dokudim_real_target',()),1,t.Slot('CHARANUM',()))
    found = h.builtin('FINDELEMENT',actual,s)
    assert found.yes.args[-1] == actual[1] and actual[1] not in found.no.args and found.no.name == found.yes.name


def test_pose_uses_live_actor_and_original_constant_vector_including_zero_and_bounds():
    s = symbols()
    coord = 'CSV/Tequip.csv'
    s.table(coord,(P/coord).read_bytes())
    hdr = 'ERB/fromEN/SEX_CONSTANTS.ERH'
    _, lines = witness(hdr)
    tr = 'ERB/Headers/AutoConst_TRAIN.ERH'
    rows = [row for idx, path in enumerate((tr,hdr)) for row in s.game_header_rows(path,(P/path).read_bytes(),idx)]
    _game_headers(s,rows)
    _, constants = witness(tr)
    train = {m[1]:int(m[2]) for x in constants if (m:=re.match(r'^#DIM CONST (\S+)\s*=\s*(\d+)',x))}
    axis = t.Slot('TEQUIP',('TARGET',s.names['TEQUIP','体位'].number))
    _, clothing = witness('ERB/魔改内容/qol/qol_CLOTHES.ERB')
    _, relay = witness('ERB/DLC/实用设置补丁/实用设置.ERB')
    assert 'POSE_TO_COMNO:(TEQUIP:TARGET:体位)' in clothing[503] and 'POSE_A_TO_COMNO:(TEQUIP:TARGET:体位)' in relay[695]
    for name,lo in (('POSE_TO_COMNO',32),('POSE_A_TO_COMNO',55)):
        words = [x.strip().rstrip(',') for x in lines[lo:lo+14]]
        vals = tuple(0 if x=='0' else train[x] for x in words)
        assert s.shared_decl(name).const_values == vals
        parsed = h.pose(name,(t.Index(axis),),s)
        lookup, = parsed.args
        vector, delim, live, length = lookup.args
        assert lookup.name == 'SPLIT_ITEM' and length == 14 and live == axis
        assert tuple(map(int,vector.text.split(delim.text))) == vals and vals[-1]==0
        assert h.pose(name,(t.Index(t.Slot('TEQUIP',('MASTER',110))),),s) is None


def test_mark_shared_cell_cevent_method_and_csv_reset_are_source_owned():
    s = symbols()
    s.sum_sizes['M'] = 200
    mark, lines = witness(h.MARK[0])
    cell = t.Slot('M',(1,))
    for name,row in h.MARK_UNITS.items():
        u = Unit(name,Span(row,0,1),(),())
        assert lines[row-1].lower() == '@'+name
        assert h.mark_cell(mark,u,cell,s,CSV_HASH) == t.Slot('w52.M',(1,))
        assert h.mark_cell(mark,replace(u,author=True),cell,s,CSV_HASH) == cell
    misc, lines = witness(h.MISC[0])
    s = replace(s,methods={'cevent','split_check_c'},reserved={'CEVENT'})
    hdr = 'ERB/fromEN/TR_VARS.ERH'
    s.header(hdr,(P/hdr).read_bytes())
    assert h.method_policy(misc,'cevent',858,s,author=False)
    assert not h.method_policy(misc,'cevent',858,s,author=True)
    # Run the actual body through the same compiler with only this resolved name unreserved.
    real = lower(('\n'.join(lines[854:865])+'\n').encode(),author=False,aliases={},
                 symbols=replace(s,reserved=s.reserved-{'CEVENT'}))[0]
    assert not real.issues and real.returns == 'int'
    assert any(isinstance(op.value,t.Method) and op.value.name=='split_check_c' for op in real.ops)
    from tools.n01.kojo_relink import SENDER, book
    sender, relay = witness(SENDER)
    path='ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/M_KOJO_K49_New_Api.ERB'
    target, original = witness(path)
    name=original[78].split('(')[0][1:]
    assert 'TRYCCALLFORM' in relay[1243] and '(TCVAR:20, "COUNTER")' in relay[1243]
    typed=(t.Slot('TCVAR',('TARGET',20)), t.Literal('COUNTER'))
    site=Op('try-catch-form-args', t.FormCall(t.Format(('M_KOJO',)),typed),Span(1244,0,1))
    child=Unit(name.casefold(),Span(79,0,1),(),(),(t.Parameter(t.Slot('ARG',(0,)),0),t.Parameter(t.Slot('ARGS',(0,)),t.Literal(''))))
    assert h.sender_arm(sender,site,book(path),target,child,{path:target.digest},resolved_name=name).args==typed
    assert h.sender_arm(sender,site,(49,'other',('other',)),target,child,{path:target.digest},resolved_name=name) is None
    origin,_=witness('ERB/DLC/实用设置补丁/实用设置.ERB')
    nom='m_kojo_message_com_k49_60'
    arm=Op('try-form',t.Format((nom,)),Span(667,0,1))
    # A real provider must appear in the selected author's verified manifest: no fallback to the K49 counter body.
    assert h.sender_arm(origin,arm,book(path),target,child,{path:target.digest},resolved_name=nom) is None
    src, lines = witness(h.RESET[0])
    raw=(P/src.path).read_bytes(); text=lines[11].strip().encode()
    at=Span(12,raw.index(text),raw.index(text)+len(text))
    u=Unit('ca_reset_csv_slot',Span(2,0,1),(),())
    assert h.system_site(src,u,at) and not h.system_site(src,replace(u,author=True),at)
    assert not h.system_site(src,u,at._replace(line=13))
    path='ERB/ステータス表示関連/QOL_能力表示.ERB'
    source, original = witness(path)
    assert original[273].split(';')[0].split()==['#DIM','REF','CHARA_LIST']
    assert original[308].split()==['ARRAYMSORTEX','SORT_VALUES,','LINKED_ARRAYS,','IS_ASC,','CHARA_CNT']
    sort=Unit('qol_sort_list',Span(272,0,1),(),())
    assert h.system_site(source,sort,Span(309,9722,9780))=='sort'
    assert h.system_site(source,replace(sort,author=True),Span(309,9722,9780)) is None


def test_recover_forwards_result_and_shadow_policy_leaves_editor_and_mcp_blocked():
    src, lines = witness(h.COMMON[0])
    assert 'JUMP RECOVER_BASE(ARG, GETNUM(BASE, ARGS), 回復量, 1, ARGS:1)' in lines[601]
    a = Span(602,0,1)
    arg = t.Slot('ARG',(0,))
    params = tuple(t.Parameter(t.Slot('ARG',(i,)),0) for i in range(4)) + (t.Parameter(t.Slot('ARGS',(0,)),t.Literal('')),)
    callee = Unit('recover_base',Span(627,0,1),(Op('return',17,a),),(),params)
    call = Op('jump',t.Call('recover_base',(arg,3,20,1,t.Literal('note'))),a)
    caller = Unit('recover',Span(593,0,1),(call,),())
    op = h.recover(src,caller,call,src,callee)
    assert op.kind=='form-jump' and op.value is call.value
    branch=(Op('if',arg,a), Op('return',0,a), Op('end',None,a), op)
    blocks=lower_units((replace(caller,ops=branch),callee))
    forwarded=next(n.value for n in blocks[0].nodes if isinstance(n.value,CoreCall))
    assert forwarded.destination and blocks[0].node(forwarded.next.node).value.value.value==forwarded.destination
    assert h.recover(src,caller,call._replace(at=a._replace(line=601)),src,callee).kind=='jump'
    assert h.recover(src,caller,call,src,replace(callee,method=a))==call
    vid, code = witness('ERB/VIDEO.ERB')
    assert code[283].strip().startswith('ELSEIF')
    d={'path':vid.path,'line':284,'code':'branch-shadowed','severity':'error'}
    manifest={vid.path:vid.digest}
    assert h.diagnostic(d,vid,manifest,purpose='historical-import')['severity']=='warning'
    assert h.diagnostic(d,vid,manifest,purpose='mcp') is d and d['severity']=='error'
    story=replace(vid,path='ERB/VIDEO.story')
    authored={**d,'path':story.path}
    assert h.diagnostic(authored,story,{story.path:vid.digest},purpose='historical-import') is authored
    assert h.diagnostic(d,vid,{},purpose='historical-import') is d
