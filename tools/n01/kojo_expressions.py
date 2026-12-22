"""Additional expressions for the receipt-bound non-GMF kojo profile."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc, kojo_text as text
from .compiler import lower
from .kojo_indices import _read
from .kojo_state import _available
from .terms import Invalid, Literal, Method, calls, is_text


KISS = 'is_firstkiss_turn'
PICK = 'P98_INTERVAL_PICK'
SPEC = {
    'HE_SHE_CHILD_CN': ('ERB/魔改内容/TRANSLATION/GRAMMAR_CN.ERB','0d0b428f8af44e83d5dcb4781509e6f8e3f70cb18156896125b52aee21d5e5b9'),
    'DATE_PLACEID': ('ERB/イベント関連/DATE_CMN.ERB','01afc937de1e3aa915d83baee0d79483bd7a8f72bbc80a8522d9baa12a3867dc'),
    'IFRAND': ('ERB/fromEN/lib/IFRAND.ERB',text._PUBLIC['ERB/fromEN/lib/IFRAND.ERB']['IFRAND']),
}


def source(new,name):
    path,digest = SPEC[name]
    hits = re.findall(rb'(?ms)^@'+name.encode()+rb'\b.*?(?=^@|\Z)',_read(new,path))
    if len(hits)!=1 or sha256(hits[0]).hexdigest()!=digest:
        raise Invalid('expression-source:'+name)
    return hits[0].decode().replace('\r\n','\n')


def grant(scope, ports):
    # I already installs this actual 4.981 method; F produces TCVAR:18.
    # Only its parse visibility was restricted to the three fairy folders.
    u = ports.get(KISS)
    if u and u.method and u.returns!='str' and kc.auxiliary_frame(u):
        return replace(scope,methods=frozenset(scope.methods)|{KISS})
    return scope


def prepare(new,scope,package,unique,leaves):
    if package.opaque or not scope.engine_ordered or not scope.native or scope.kojo_base:
        return scope
    for name,(path,_) in SPEC.items():
        label = PICK if name=='IFRAND' else name
        if not _available(label,scope,package,unique):
            continue
        body = source(new,name)
        if name=='HE_SHE_CHILD_CN':
            d = scope.shared_decl('CHILD_SEX')
            if not (d and d.chara and d.save and d.kind=='int' and d.size==11):
                continue
        elif name=='DATE_PLACEID':
            d = scope.shared_decl('MAIN_MAP')
            if (scope.has_shared('GMF_MAXROOM') or scope.has_shared('GENSOKYO_MAP_FIX')
                    or not d or d.kind!='int' or d.chara or not d.save):
                continue
            # No large-map provider in v17. GET_HOME_MAP returns MAIN_MAP;
            # inline CHK_DATENOW's pure zero test, preserving the fantasy guard.
            body = body.partition('IF GMF_GETBIT')[0] + body.split('\nELSE\n')[1].replace('ENDIF\n','')
            body = body.replace('CHK_DATENOW(CFLAG:MASTER:约会中) == 0','CFLAG:MASTER:12 == MAIN_MAP')
            body = body.replace('TFLAG:妄想中','TFLAG:117').replace('CFLAG:MASTER:约会中','CFLAG:MASTER:12')
            body = body.replace('DATE_PID妄想','-1').replace('DATE_PID空','-2')
        else:
            if text._PICK.casefold() not in leaves or 'ifrand' not in scope.methods:
                continue
            # Conditional-only lists can be empty. The old interval picker
            # requires a literal enabled arm. Keep the release's THROW before RAND.
            fail, = re.findall(r'(?m)^\s*(THROW IFRAND[^\n]+)',body)
            body = text._picker().decode().replace(text._PICK,PICK).replace(
                'LOCAL:1 = RAND:', 'SIF LOCAL:2 == 0\n    '+fail+'\nLOCAL:1 = RAND:')
        raw = body.encode()
        key = label.casefold()
        view = kc.helper_symbols(scope,[(key,raw)])
        u, = lower(raw,author=False,aliases={},symbols=view)
        if (key not in view.methods or u.name!=key or not u.method or not kc.auxiliary_frame(u)
                or any(any(calls(op.value)) for op in u.ops) or key in leaves):
            raise Invalid('expression-body:'+label+str(u.issues[:2]))
        leaves[key] = path+'#'+label,raw,u
        if label!=PICK:
            scope = view
    return scope


def _pick(op):
    call = op.value
    if op.kind!='select' or type(call) is not Method or call.name!='ifrand':
        return op
    args = call.args
    if not 2<=len(args)<=40:
        return op
    if len(args)%2:
        args += (0,)  # trailing condition has a zero default
    packed = []
    total = 0
    for val,test in zip(args[::2],args[1::2]):
        if type(val) is not Literal or test is None or is_text(test):
            return op
        hit = re.fullmatch(r'([0-9]{1,9})(?:TO([0-9]{1,9}))?',val.text.replace(' ','').replace('　',''))
        if not hit:
            return op
        lo,hi = sorted((int(hit[1]),int(hit[2] or hit[1])))
        width = hi-lo+1
        total += width
        packed.extend((test,width,lo))
    return op._replace(value=Method(PICK.casefold(),tuple(packed))) if total<=10000 else op


def project(group, leaves):
    if PICK.casefold() not in leaves:
        return group
    return tuple(replace(u,ops=tuple(map(_pick,u.ops))) if any(
        o.kind=='select' and type(o.value) is Method and o.value.name=='ifrand' for o in u.ops) else u for u in group)
