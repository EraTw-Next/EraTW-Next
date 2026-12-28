"""Wave64 witnesses; PA_SOURCE is read-only. No build or full-package fixture."""
import os
import re
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from tools.n01 import w3_batch_caps_funcs as batch
from tools.n01 import w3_s16_gfx_expr as gfx
from tools.n01.binary_pack import _native_descriptors
from tools.n01.compiler import Op, Span, Unit, lower
from tools.n01.kojo_core import CoreLoweringError, lower_unit
from tools.n01.symbols import Symbols
from tools.n01.terms import Builtin, Expr, Format, SharedTextSlot, Slot

SOURCE = Path(os.getenv('PA_SOURCE', 'D:/AI_studio/ERATW-NEXT/eraTW4.981-261127-SHISHASOSEI-ref'))

@pytest.fixture
def original():
    if not (SOURCE / gfx.PICTURE).is_file():
        pytest.skip('requires read-only 4.981 PA_SOURCE')
    s = Symbols(native=True, game=True, engine_ordered=True, macro_names=set())
    header = gfx.PICTURE[:-1] + 'H'
    s.header(header,(SOURCE / header).read_bytes())
    s.header(gfx.LAYOUT,(SOURCE / gfx.LAYOUT).read_bytes())
    raw = (SOURCE / gfx.PICTURE).read_bytes()
    lines = raw.splitlines(keepends=True)
    for line in lines[51:64]:
        m = re.fullmatch(r'#DIM(S)? (\w+)',line.decode().strip())
        if m:
            s.private[m[2]] = 1
            if m[1]: s.private_text[m[2]] = m[2]
    def site(row):
        start = sum(map(len,lines[:row-1]))
        at = Span(row,start,start+len(lines[row-1].rstrip(b'\r\n')))
        return gfx.picture_ops(gfx.PICTURE,raw,'PICTURE_EFFECT',at,s)
    return s,raw,site

def test_cache_hit_assigns_text_without_overwriting_result_in_if(original):
    _,_,site=original
    dst = SharedTextSlot('L_SPRNAME',(0,))
    for n in (113,185):
        write,following = site(n)
        assert write.value.dest == dst
        xml,xpath,old = write.value.value.args
        assert write.value.value.name == gfx.FIRST and old == dst and xml.bank == 'XML_GLIST'
        assert xpath.fragments == ('/GLIST_ROOT/', SharedTextSlot('L_XPATH',(0,)),
                                   '/text()' if n==113 else '/GLIST_GRAPHICSID/text()')
        count = Builtin('W52_XML_GET',(xml,xpath))
        if n == 113:
            assert following.kind == 'if' and following.value == Expr('==',(count,0))
        else:
            assert following.value.dest == Slot('RESULT',(0,)) and following.value.value == count

def test_cache_construction_and_eviction_use_the_real_sprite_and_gid(original,monkeypatch):
    _,_,site=original
    for name,descriptor in gfx.DESCRIPTORS.items():
        monkeypatch.setitem(batch.BATCH,name,descriptor)
    add=site(164)[0].value.value
    env={'ARG_SPR':'窓','ARG_EFFECT':'夜','L_NEWSPR':'窓_27','L_GID':7}
    def rendered(x): return ''.join(piece if type(piece) is str else str(env[piece.bank]) for piece in x.fragments)
    assert list(map(rendered,add.args)) == ['/GLIST_ROOT',"<GLISTELEM ORIGINAL_SPR='窓' GLIST_EFFECTNAME='夜'>窓_27</GLISTELEM>"]
    assert list(map(rendered,site(165)[0].value.value.args)) == ['/GLIST_ROOT/GLISTELEM[last()]','<GLIST_GRAPHICSID>7</GLIST_GRAPHICSID>']
    for n in (136,145):
        assert site(n)[0].value.value.args == (SharedTextSlot('L_NEWSPR',(0,)),Slot('L_GID',(0,)))
    for n,path in ((203,'/GLIST_ROOT/*[1]/GLIST_GRAPHICSID/text()'),(209,'/GLIST_ROOT/*[1]/text()'),(213,'/GLIST_ROOT/*[1]')):
        act,=site(n)
        assert rendered(act.value.value.args[0]) == path and act.value.dest.bank=='RESULT'
        grants,_ = _native_descriptors({'write.RESULT',gfx.WIRES[n]})
        method=next(g for g in grants if g.name==gfx.WIRES[n])
        assert method.mode==6 and method.result==1
        unit=Unit('picture_effect',act.at,(act,Op('return',0,act.at)),())
        program=lower_unit(unit,bindings=grants)
        assert any(getattr(node.value,'capability',None)==method.id for node in program.nodes)
        with pytest.raises(CoreLoweringError):
            lower_unit(unit,bindings=tuple(g for g in grants if g!=method))

def test_695_fanout_k9_sets_then_restores_authentic_layout_fields(original):
    s,_,_ = original
    raw=(SOURCE/gfx.K9).read_bytes()
    header=(SOURCE/gfx.LAYOUT).read_bytes()
    rows=raw.decode('utf-8-sig').splitlines()
    def resolve(n):
        return gfx.k9_layout_line(gfx.K9,raw,n,rows[n-1].strip(),s,header)
    source = '@layout\n#DIM 画像情報保存２\n#DIM 画像情報保存３\n'+'\n'.join(resolve(n) for n in (1518,1519,1524,1526,1596,1597))+'\nRETURN 1'
    unit,=lower(source.encode(),author=False,aliases={},symbols=s)
    assert not unit.issues
    state={'默认角色画像横幅':720,'角色画像表示尺寸比':125}
    for index,op in enumerate(unit.ops[:-1]):
        dest,rhs,_=op.value
        state[dest.bank] = rhs if type(rhs)==int else state[rhs.bank]
        if index==3: assert (state['默认角色画像横幅'],state['角色画像表示尺寸比'])==(300,100)
    assert (state['默认角色画像横幅'],state['角色画像表示尺寸比'])==(720,125)
    for n in (1568,1587): assert '角色画像表示尺寸比' in resolve(n) and 'CALL 画像セット' in resolve(n)

def test_source_pin_story_and_shadow_never_grant_layout_or_presentation(original):
    s,raw,site=original
    x=site(136)[0].at
    assert not gfx.picture_ops(gfx.PICTURE,raw,'PICTURE_EFFECT',x,s,author=True)
    assert not gfx.picture_ops(gfx.PICTURE,raw+b' ','PICTURE_EFFECT',x,s)
    assert not gfx.picture_ops(gfx.PICTURE,raw,'PICTURE_EFFECT',x._replace(start=x.start+1),s)
    s.private['L_GID']=2
    assert not site(136)
    k=(SOURCE/gfx.K9).read_bytes(); l=(SOURCE/gfx.LAYOUT).read_bytes()
    line=k.decode('utf-8-sig').splitlines()[1523].strip()
    assert gfx.k9_layout_line(gfx.K9,k,1524,line,s,l+b' ')==line
    assert gfx.k9_layout_line(gfx.K9,k,1524,line,s,l,author=True)==line
    s.private['デフォルトキャラ画像横幅']=1
    assert gfx.k9_layout_line(gfx.K9,k,1524,line,s,l)==line
