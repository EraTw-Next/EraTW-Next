"""Additional expressions for the receipt-bound non-GMF kojo profile."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc, kojo_text as text
from .compiler import lower
from .kojo_indices import _read
from .kojo_state import _available
from .terms import Builtin, Invalid, Literal, Method, calls, is_text


KISS = 'is_firstkiss_turn'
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
        # kojo_text already verified the exact IFRAND body before granting
        # its method and private picker. No second synthetic leaf is needed.
        if name == 'IFRAND' or not _available(name,scope,package,unique):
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
        raw = body.encode()
        key = name.casefold()
        view = kc.helper_symbols(scope,[(key,raw)])
        u, = lower(raw,author=False,aliases={},symbols=view)
        if (key not in view.methods or u.name!=key or not u.method or not kc.auxiliary_frame(u)
                or any(any(calls(op.value)) for op in u.ops) or key in leaves):
            raise Invalid('expression-body:'+name+str(u.issues[:2]))
        leaves[key] = path+'#'+name,raw,u
        scope = view
    return scope


def bind_ifrand(symbols, path, raw):
    """Full game scan: call on the effective fromEN source, before lower()."""
    expected, digest = SPEC['IFRAND']
    hits = re.findall(rb'(?ims)^[ \t]*@IFRAND\b.*?(?=^[ \t]*@|\Z)', raw)
    symbols.ifrand_verified = (symbols.game and symbols.compati_rand is False and path == expected
                               and len(hits) == 1 and sha256(hits[0]).hexdigest() == digest)


def _pick(op):
    call = op.value
    if op.kind!='select' or type(call) is not Method or call.name!='ifrand':
        return op
    value = ordered_ifrand(call)
    return op if value is call else op._replace(value=value)


def ordered_ifrand(call):
    """Only after binding to the reviewed fromEN method, never by name alone."""
    if type(call) is not Method or call.name != 'ifrand':
        return call
    args = call.args
    if not 2 <= len(args) <= 40 or args[0] is None or args[1] is None:
        return call
    if len(args) % 2:
        args = (*args, 0)  # trailing CONDITION defaults to zero
    template, conditions = [], []
    for val, test in zip(args[::2], args[1::2]):
        if val is None:
            val = Literal('')  # optional VALSTR default
        if test is None:
            test = 0
        if type(val) is not Literal or is_text(test):
            return call
        # Keep both separators distinct: comma is inside one VALSTR. Leave
        # all expansion, deletion, capacity checks and the one draw to the
        # ordered host call, after every condition has been evaluated once.
        for part in val.text.replace(' ', '').replace('　', '').split(','):
            if part and not re.fullmatch(r'D?-?[0-9]+(?:TO-?[0-9]+)?', part):
                return call
        template.append(val.text)
        conditions.append(test)
    return Builtin(f'host.ifrand.{len(conditions)}', (Literal('|'.join(template)), *conditions))


def project(group, leaves):
    if text._PICK.casefold() not in leaves:
        return group
    return tuple(replace(u,ops=tuple(map(_pick,u.ops))) if not u.author and any(
        o.kind=='select' and type(o.value) is Method and o.value.name=='ifrand' for o in u.ops) else u for u in group)
