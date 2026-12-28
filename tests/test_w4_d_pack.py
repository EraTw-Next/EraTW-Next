"""Package D behavior at original 4.981 source and native service boundaries."""
import os
from pathlib import Path
import shutil
import subprocess

import pytest

from tools.n01 import kojo22_t, w4_d_pack as d
from tools.n01.binary_pack import frozen_table
from tools.n01.compiler import Op, Span, lower
from tools.n01.kojo_core import NodeRef
from tools.n01.kojo_relink import Original, Relinks
from tools.n01.symbols import Symbols
from tools.n01.terms import BUILTINS, Builtin, Expr, Literal, Slot
from tools.n01.trace_sources import TABLES


@pytest.fixture(scope='module')
def cohort():
    root = Path(os.environ.get('PA_SOURCE', 'D:/AI_studio/ERATW-NEXT/eraTW4.981-261127-SHISHASOSEI-ref'))
    if not root.is_dir():
        pytest.skip('4.981 PA_SOURCE is not mounted')
    rows = frozen_table('04-events-123.csv',*TABLES['04-events-123.csv'])
    links = Relinks()
    return root, rows, d.admit(root,rows,links)


def scope():
    return Symbols(native=True, builtins=BUILTINS, engine_ordered=True, headers_known=True,
                   methods=frozenset(), text_methods=frozenset(), macro_names=set())


def test_original_receipts_and_private_senders(cohort):
    root, rows, entries = cohort
    assert len(entries)==32 and {e.group for e in entries.values()}==d.GROUPS
    assert len({loc[0] for loc in entries})==17
    originals = {}
    for (p,n),e in entries.items():
        if p not in originals:
            originals[p] = (root/p).read_bytes()
        end,start,stop = e.interval
        body = originals[p][start:stop].decode('utf-8-sig').splitlines()
        assert body[0].strip().split('(')[0]=='@'+e.key[4] and len(body)==end-n+1
        if e.row in (40,41,42,43,44):
            call = {40:'TF_NATIVE_TICK(1)',41:'TF_NATIVE_TICK(1)',42:'TF_NATIVE_MIGRATE()',
                    43:'TF_NATIVE_BEFORE_COM()',44:'TF_NATIVE_AFTER_COM()'}[e.row]
            assert e.site==194 and any('CALL '+call in s for s in body)
        if e.row==3:
            assert not e.site and originals[p].count((e.key[4]+'(M_KOJO_K70_FOLLOWER())').encode())==3
        if e.row in (52,53,54,80,82,101,118):
            assert not e.site  # subpages still need an actual caller
    loc,entry=next(iter(entries.items()))
    ticket=(entry.interval[0],'D6:'+str(entry.row),'Tier 1')
    overlap=(entry.interval[0],'F00804','MISSING')
    assert d.execution_gaps({loc:[ticket,overlap]},entries)=={loc:[overlap]}
    with pytest.raises(ValueError,match='ledger drift'):
        d.admit(root,[r for r in rows if r['跳过CSV行']!='42'],Relinks())


def test_ten_real_button_waits_keep_default_and_retry(cohort):
    root,_,entries = cohort
    plans = [(e,n,default,values) for e in entries.values() for n,default,values in e.buttons]
    assert len(plans)==10
    for e,n,default,values in plans:
        accept,retry = NodeRef(7,4),NodeRef(7,3)
        path=next(p for (p,_),entry in entries.items() if e==entry)
        op=d.button_op(path,(root/path).read_bytes(),Span(n,20,32))
        w = d.button_node(op,3,accept,retry)
        assert [(o.id,o.value.value,o.target) for o in w.options]==[(0x40000000+v,v,accept) for v in values]
        assert w.kind==2 and w.retry==retry and w.default_value.value in values
    assert {(n,x,v) for _,n,x,v in plans if n in (72,974,1324)}=={
        (72,0,(0,1)),(974,1,(1,2,3,4,5,6)),(1324,0,(0,))}


def test_priority_masks_and_body_result():
    sym=scope()
    pri,specific = lower(b'@PRI(ARG,ARGS)\nRETURN 0\n@SPEC\nRETURN 1\n',author=False,aliases={},symbols=sym)
    ops = d.priority_prelude(sym,pri,specific,330,'COM')
    assert ops and d.priority_prelude(sym,specific,None,330,'COM') is None
    # Drive the compiled branch operations with the four actual handler returns.
    # Presentation overwrites RESULT to catch accidental rereads of the mask.
    def run(priority, ordinary):
        trace=[]; stack=[True]; result=0
        def val(v):
            if isinstance(v,Slot):
                return {'RESULT':result,'RESULTS':'已选','TARGET':0,'FLAG':1}[v.bank]
            if isinstance(v,Literal): return v.text
            if isinstance(v,Builtin):
                return 1 if v.name=='INRANGE' else val(v.args[0]) >> v.args[1] & 1
            if isinstance(v,Expr):
                a,*b=[val(x) for x in v.args]
                return {'==':lambda:a==b[0],'>':lambda:a>b[0],'!':lambda:not a,'&&':lambda:a and b[0]}[v.op]()
            return v
        for op in ops:
            if op.kind in ('if','if-flag'):
                stack.append(stack[-1] and (True if op.kind=='if-flag' else val(op.value)))
            elif op.kind=='else': stack[-1]=stack[-2] and not stack[-1]
            elif op.kind=='end': stack.pop()
            elif stack[-1]:
                if op.kind=='store': result=val(op.value.value)
                if op.kind=='return': return trace,val(op.value)
                if op.kind=='call':
                    trace.append(op.value.name)
                    if op.value.name=='pri': assert op.value.args==(330,Literal('COM'))
                    result={'pri':priority,'spec':ordinary}.get(op.value.name,17)
        return [*trace,'body'],91
    image,ground,paint='display_com_image','kj98_train_message','kj98_paint'
    for mask,sequence in enumerate(((image,ground,paint,'body'),(image,paint,'body'),(image,ground),(image,))):
        expected=91 if 'body' in sequence else 0
        assert run(mask,3)==(['pri',*sequence],expected)
        assert run(-1,mask)==(['pri','spec',*sequence],expected)


def test_group50_reads_current_character_cells(cohort):
    from tools.n01.kojo_finish_a import COUNTERS, _block
    root,_,_ = cohort
    aware = _block((root/COUNTERS).read_text(encoding='utf-8-sig'),'BABYMULTIAWARE')
    # Substitute only the known option/constant. Keep the original dynamic
    # character parameter, load the real source into the real N01 term binder.
    aware = kojo22_t._live_family(aware).replace('PREGNANCY_EGGS','2').replace('FLAG:EGGNANCY','FLAG:8')
    from tools.n01.kojo_calls import helper_symbols
    sym=helper_symbols(scope(),[('babymultiaware',aware.encode())])
    u,=lower(aware.encode(),author=False,aliases={},symbols=sym)
    assert not u.issues
    def reads(v):
        if isinstance(v,Slot): yield v
        elif isinstance(v,(Expr,Builtin)):
            for arg in v.args: yield from reads(arg)
    slots = list(reads(u.ops[0].value))
    count = next(s for s in slots if s.bank=='CFLAG')
    kind = next(s for s in slots if s.bank=='TALENT')
    assert count.indices[-1]==9170 and kind.indices[-1]==312 and count.indices[0]==kind.indices[0]
    ext=(root/'ERB/fromEN/PREGNANCY/Add_PregnancyTypes.ERB').read_text(encoding='utf-8-sig')
    assert 'CFLAG:ARG:9171 = 0' in kojo22_t._live_family(ext) and 'CFLAG:ARG:9172 = 0' in kojo22_t._live_family(ext)
    assert kojo22_t._live_family('CFLAG:11:LatestChildCount + CFLAG:BirthEventsCount')=='CFLAG:11:9172 + CFLAG:9171'


def test_two_real_mod_namespaces_restore_independently():
    # In-memory compile of the existing owner store and button adapter, no project
    # build or game launch. Exercise its real capture/prepare/hash trailer.
    import json
    root=Path(__file__).resolve().parents[1]
    mods=[json.loads((root/'mods/official'/p/'manifest.json').read_text(encoding='utf8'))
          for p in ('snake.birth-options','snake.auto-sweep')]
    probe=r"""
public static class W4Probe {
 public static void Run(string a,string b,string av,string bv) {
  const uint button=W4DPackAdapter.FirstId;
  Func<uint,bool> shown=id=>id==button || id==button+1;
  if(W4DPackAdapter.ButtonId("",1,shown)!=button+1 || W4DPackAdapter.ButtonId("0",1,shown)!=button ||
     W4DPackAdapter.ButtonId((button+1).ToString(),0,shown)!=button+1 ||
     W4DPackAdapter.ButtonId("7",0,shown)!=null || W4DPackAdapter.ButtonId("history",0,shown)!=null)
      throw new Exception("choice/default/retry");
  var store=new ModStateStore();
  store.Register(a,av,true); store.Register(b,bv,true);
  store.Set(a,store.Read(a).SetItem("same-key",71)); store.Set(b,store.Read(b).SetItem("same-key",8));
  byte[] first=ModStateStore.Pack(new byte[]{1},store.Capture());
  store.Set(a,store.Read(a).SetItem("same-key",99));
  byte[] second=ModStateStore.Pack(new byte[]{2},store.Capture());
  byte[] Read(byte[] bytes)=>ModStateStore.ReadTrailer(new System.IO.MemoryStream(bytes))!;
  foreach(var bytes in new[]{first,second,first}){
   var cold=new ModStateStore(); cold.Register(a,av,true); cold.Register(b,bv,true);
   cold.Prepare(Read(bytes))();
   if(cold.Read(a)["same-key"]!=(bytes==second?99:71) || cold.Read(b)["same-key"]!=8) throw new Exception("alias");
  }
  var disabled=new ModStateStore(); disabled.Register(b,bv,true); disabled.Set(b,disabled.Read(b).SetItem("old",14));
  try { disabled.Prepare(Read(first))(); throw new Exception("missing owner allowed"); }
  catch(System.IO.InvalidDataException){ if(disabled.Read(b)["old"]!=14)throw; }
  var reordered=new ModStateStore(); reordered.Register(b,bv,true); reordered.Register(a,av,true);
  try { reordered.Prepare(Read(first))(); throw new Exception("unresolved mod order accepted"); }
  catch(System.IO.InvalidDataException){if(!reordered.Read(a).IsEmpty || !reordered.Read(b).IsEmpty)throw;}
  first[8]^=1;
  try {store.Prepare(Read(first))(); throw new Exception("corrupt slot allowed");}
  catch(System.IO.InvalidDataException){ if(store.Read(a)["same-key"]!=99)throw; }
 }
}
"""
    pwsh=shutil.which('pwsh')
    if not pwsh: pytest.skip('PowerShell/.NET service test runner not installed')
    args=','.join("'"+s+"'" for s in (mods[0]['id'],mods[1]['id'],mods[0]['version'],mods[1]['version']))
    run="$ErrorActionPreference='Stop'; $s=[IO.File]::ReadAllText('integrations/gemuera/ModStateStore.cs');"
    run+="$b=[IO.File]::ReadAllText('integrations/gemuera/KojoHost/W4DPackAdapter.cs');"
    run+="$s='using System.Globalization;'+[Environment]::NewLine+$s+($b -split 'namespace EraTW.Next.GEmuera;',2)[1];"
    run+="Add-Type -TypeDefinition ($s + @'\n"+probe+"\n'@); [EraTW.Next.GEmuera.W4Probe]::Run("+args+")"
    p=subprocess.run([pwsh,'-NoProfile','-Command',run],cwd=root,capture_output=True,text=True,timeout=6)
    assert p.returncode==0,p.stderr


def test_real_sender_arguments_and_incomplete_form_stay_separate(cohort):
    from dataclasses import replace
    from types import SimpleNamespace as NS
    root, _, entries = cohort
    (path,n), e = next((loc,e) for loc,e in entries.items() if e.row==40)
    file = Original((root/path).read_bytes())
    raw = b'\n'*(n-1)+b''.join(file.lines[n-1:e.interval[0]])
    sym=replace(scope(),methods=frozenset({'tf_native_leader'}))
    child,=lower(raw,author=False,aliases={},symbols=sym)
    assert not child.issues
    senderfile=Original((root/d.SENDER).read_bytes())
    raw=b'@KOJO_MESSAGE_SEND\n'+b'\n'*192+senderfile.lines[193]
    sender,=lower(raw,author=False,aliases={},symbols=sym)
    stmt=next(o for o in sender.ops if o.at.line==194)
    assert stmt.value.args==d._ARGS[194]
    loc=(path,n); site=(d.SENDER,sender.header.line); public=('public',0xffffffff)
    for prior in (None,(('prior_target',('pass','pass','pass')),)):
        caller=replace(sender,ops=(stmt._replace(routes=prior),))
        inv=NS(linked=True,scopes={site:public,loc:d.book(path)},owners={loc:e.key[1:3]},
               source_ranges={},shared_edges={},units=[(NS(path=d.SENDER,digest=d.SENDER_SHA),caller,None),
                                                       (NS(path=path,digest=e.digest),child,None)])
        d.install(inv,NS(w4_d=entries))
        bound=inv.units[0][1].ops[0]
        if prior is None:
            assert bound.routes is None and inv.shared_edges=={}
        else:
            assert dict(bound.routes)==dict(prior)|{child.name:('pass','pass','pass')}
            assert bound.value.args==stmt.value.args and inv.shared_edges[public,child.name]==d.book(path)
        assert inv.source_ranges[loc]==e.interval and inv.units[1][1] is child
