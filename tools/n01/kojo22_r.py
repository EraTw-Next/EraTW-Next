"""Release K98: retain the native non-local scene transfer (not a RETURN)."""
from dataclasses import replace
from . import kojo_calls as kc, kojo_support
from .kojo_delta import digest
from .kojo_indices import _read
from .terms import Call, Slot, Invalid

SITE = ('ERB/口上・メッセージ関連/個人口上/098 Yorihime [依姫]/依姬 自制/依姬/M_KOJO_K98_刻印取得.ERB', 4, '59f1cb9f95dfc3fe484963b0c43072fccc6a2b18df225b8aa5291dea8cd628f1', (26, 49, 68, 302))
SLEEP = ('ERB/SET_CMN.ERB', 110, 181, '6aac55827fb93698388952a8914fd4db324abd2bd3336f4a37919171fe4f6e48')

PORT = 'v22r_set_sleep'


def prepare(new, scope, package, project_in, aliases):
    path, a, b, fingerprint = SLEEP
    lines = _read(new,path).decode('utf-8-sig').replace('\r\n','\n').replace('\r','\n').split('\n')[a:b]
    if (package.opaque or package.labels[PORT] or package.declarations[PORT.upper()]
            or scope.has_shared(PORT) or PORT.upper() in scope.reserved or digest(lines) != fingerprint):
        return {}
    lines[0] = lines[0].replace('@SET_SLEEP(', '@'+PORT.upper()+'(', 1)
    home = kojo_support._NAMES['GET_HOME_MAP']
    lines = [s.replace('GET_HOME_MAP()', home+'()') for s in lines]
    raw = ('\n'*a + '\n'.join(lines) + '\n').encode()
    view = replace(scope, methods=frozenset(scope.methods) | {home.casefold(),'睡眠時間'}, dialogue_operands=True)
    try:
        u, = project_in(raw, folder='ERB', aliases=aliases, symbols=view)
    except (Invalid, ValueError, KeyError):
        return {}
    if u.name != PORT or u.method or len(u.params)!=3 or not kc.auxiliary_frame(u) or u.prefix_calls:
        return {}
    return {PORT:(path+'#'+PORT, raw, u)}


def project(raw, requests, held, scope, ports):
    if PORT in ports and any((r['path'],r['line'],r['raw_hash']) == SITE[:3]
                             and r['name'].casefold() not in held for r in requests):
        lines = raw.decode('utf-8').split('\n')
        for n in SITE[3]:
            lines[n-1] = lines[n-1].replace('CALL SET_SLEEP(', 'CALL '+PORT.upper()+'(', 1)
        raw = '\n'.join(lines).encode()
    return raw,scope


def transition(row, unit, op, known):
    # _dependencies: before the generic dynamic-target rejection. The native
    # binder checks EVENTEND including event groups; no procedure edge to it.
    if (op.kind != 'begin' or op.value != 'AFTERTRAIN' or PORT not in known
            or (row['path'],row['line'],row['raw_hash']) != SITE[:3]
            or row['name'].casefold()!=unit.name or unit.params or unit.method):
        return False
    sites = [i for i,x in enumerate(unit.ops) if x.kind=='begin']
    if len(sites) != len(SITE[3]):
        return False
    for i,n in zip(sites,SITE[3]):
        seq = unit.ops[i-3:i+1]
        if tuple(x.at.line for x in seq) != (n,n+1,n+2,n+3):
            return False
        call,bed,clear,scene = seq
        if (call.kind!='call' or not isinstance(call.value,Call) or call.value.name!=PORT
                or len(call.value.args)!=3 or call.value.args[::2]!=(1,0)
                or bed.kind!='store' or bed.value.dest.bank!='CFLAG' or clear.kind!='store'
                or clear.value.dest!=Slot('TFLAG',(106,)) or clear.value.value!=0
                or scene.value!='AFTERTRAIN'):
            return False
    return True
