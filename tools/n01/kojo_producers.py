"""Candidate-only lifecycle for the 4.981 Alice and Mamizou palette leaves."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc, kojo_paint_state as paint
from .batch import Source
from .compiler import lower
from .kojo_delta import digest
from .kojo_indices import _read
from .symbols import Symbols
from .terms import Call, Invalid, Literal, Slot, Store, TextStore, calls


_COMMON = 'ERB/COMMON.ERB'
_BEFORE = 'ERB/イベント関連/BEFORETRAIN.ERB'
_VISIT = 'ERB/イベント関連/来訪フラグ.ERB'
_TRIGGER = 'ERB/コマンド関連/COMF/外出系/NASIKUZUSI.ERB'
_SEND = 'ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB'
_IMAGE = 'ERB/ステータス表示関連/IMAGE.ERB'
_BOOK = 'ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/'
_EVENTS = _BOOK + 'M_KOJO_K69_1_イベント.ERB'
_BODY = _BOOK + '派生口上/M_KOJO_K69_1_イベント_拡張.ERB'
_AUX = _BOOK + 'M_KOJO_K69_1_拡張.ERB'
_OWNER = 'm_kojo_k69_1'
_ENTRY = 'm_kojo_別人変身版_event_k69_onabare_1'
_IMPL = '別人変身版_event_k69_onabare_1'
_METHOD = 'kj98_ona'
_PREFIX = 'KOJO_別人変身版_CUSTOM_BUTTON'
_DECL = 'zz-kojo-delta/options.erh'
# Inverted because the actual new Chara69 starts with TALENT:139 set.
# The old game has no such talent; never reuse an anonymous older cell.
_RAW = b'#DIM CHARADATA SAVEDATA KJ98_OFF, 1\n'


def _expect(ok, detail):
    if not ok:
        raise Invalid('kojo-producer:' + detail)


def _section(raw, first, last, signature):
    lines = raw.decode('utf-8-sig').splitlines()[first-1:last]
    _expect(digest(lines) == signature, 'source:' + str(first))
    return lines


def _event(files, path):
    found = [u for u in files[path] if u.name == 'eventtrain']
    _expect(len(found) == 1 and not found[0].issues, path)
    return found[0]


def _resume(build, sources, new):
    # v17's #PRI returns on resume but consumes the saved flag first. Its
    # *only* successor is the old COMMON ledger event. Defer that single
    # store into the successor's taken arm, before its RETURN. No new latch
    # or saved flag, and no other event can see the deferred value.
    files = build.files.copy()
    first, last = _event(files, _BEFORE), _event(files, _COMMON)
    _expect(sum(u.name == 'eventtrain' for g in files.values() for u in g) == 2, 'event-order')
    _section(sources[_COMMON], 281, 286, 'ff3a84b50a2985f13cdffef53e673b3ac805ac68cefb7d47a17def362a121c0a')
    ref = _read(new, _BEFORE)
    _section(ref, 614, 616, '67fdfa678a8d57dd2ab9cfe7c55569f2332d37b7049e41d3be23cdab2d0c45b6')
    code = ref.decode('utf-8-sig').splitlines()
    _expect([code[i-1].strip() for i in (27,62,64,193)] == [
        'IF SaveDataInTrain', 'SaveDataInTrain = 0', 'RETURN', 'CALL 来訪フラグ'], 'release-resume')
    a, b = first.ops, last.ops
    flag = Slot('SaveDataInTrain', (0,))
    hits = [i for i, op in enumerate(a) if op.kind == 'store' and op.value == Store(flag, 0)]
    _expect(len(hits) == 1 and a[0].kind == 'event-priority' and a[1].kind == 'if'
            and a[1].value == flag and a[1].at.line == 28, 'train-priority')
    i, = hits
    _expect(a[i].at.line == 45 and a[i+1].kind == 'return' and a[i+1].at.line == 46
            and a[i+2].kind == 'end' and any(o.at.line == 138 and o.value == Call('来訪フラグ', ()) for o in a)
            and [o.kind for o in b] == ['if','return','end','for','text-store','next']
            and b[0].value == flag and b[4].value == TextStore(Slot('CSTR', ('LOCAL', 1)), ''), 'train-ledger')
    for path, u, ops in ((_BEFORE, first, a[:i] + a[i+1:]),
                         (_COMMON, last, (b[0], a[i]._replace(at=b[1].at), *b[1:]))):
        files[path] = tuple(replace(v, ops=ops) if v is u else v for v in files[path])
    return replace(build, files=files)


def _field(source):
    scope = Symbols(native=True, engine_ordered=True, macro_names=set())
    scope.header(_DECL, _RAW, strict=True, source=source)
    d, = scope.shared.values()
    _expect(d.name == 'KJ98_OFF' and d.size == 1 and d.chara and d.save and d.kind == 'int', 'option-wire')
    return scope.shared


def _scope(scope, source):
    fields = _field(source)
    _expect(not scope.has_shared('KJ98_OFF'), 'option-collision')
    return replace(scope, shared=scope.shared | fields, reserved=scope.reserved | fields.keys())


def install(build, selected, sources, new):
    # Apply after character sorting has re-lowered the entire COMMON source.
    if paint.ALICE in selected:
        build = _resume(build, sources, new)
    if _ENTRY in selected:
        _expect(_DECL not in sources and build.manifest[-1].path < _DECL, 'option-source')
        sources[_DECL] = _RAW
        header = Source(_DECL, sha256(_RAW).hexdigest(), 'utf-8')
        build = replace(build, symbols=_scope(build.symbols, len(build.manifest)), manifest=(*build.manifest, header))
    return paint.install(build, selected, sources)


def verify_layout(build, selected, original):
    if _ENTRY in selected:
        pos = len(build.manifest)-2
        _expect(build.manifest[pos] == Source(_DECL, sha256(_RAW).hexdigest(), 'utf-8'), 'option-header')
        original = original + [d.wire() for d in _field(pos).values()]
    paint.verify_layout(build, selected, original)


def _shop(new, event):
    # Project exactly the three bool controls onto v17's custom shop ports.
    # Display is indexed by TARGET, the actual option cells by literal 69.
    _section(_read(new,'ERB/fromEN/NEW_UPDATE/UPDATE_MAIN.ERB'),1188,1216,
             'a6fc666f87ea3affa2fb1976e42af0689d9a79be452bfbb510c3b139998ef55a')
    data = _read(new, 'CSV/Chara/Chara69 マミゾウ.csv').decode('utf-8-sig').splitlines()
    _expect([s for s in data if s.startswith(('番号,', '素質,変化,', '素質,139,'))] == ['番号,69,','素質,変化,1']
            and '139,変化,;変化能力持ち' in _read(new,'CSV/TALENT.als').decode('utf-8-sig').splitlines(), 'trait')
    lines = _section(event,137,167,'2b5626cbc0d8e54c1ac2420cb300c5f6c7195ff0a89384404a94ca529dc3c967')
    for i, row in enumerate((153,158,163),1):
        title = lines[142+i-137].split('"')[1]
        toggle = lines[row-137].strip().replace('TALENT:69:変化','KJ98_OFF:69:0')
        cell = toggle.split(' = ')[0]
        value = '!' + cell if i == 1 else cell
        # Only offer the trait UI if the actual template at constant position
        # 69 has its certified initial value. This does not gate ONABARE itself.
        guard = ['SIF CHARANUM <= 69','    RETURN 0','SIF NO:69 != 69','    RETURN 0']
        if i != 1:
            guard += ['SIF KJ98_OFF:69:0','    RETURN 0']
        label = f'{_PREFIX}_CONDITION_K69_{i}'
        yield label, [f'@{label}', *guard, 'IF '+value,
                      f'custom_button_name:TARGET:{i} = {title}：已启用','ELSE',
                      f'custom_button_name:TARGET:{i} = {title}：不启用','ENDIF','RETURN 1']
        label = f'{_PREFIX}_K69_{i}'
        yield label, [f'@{label}', *guard, toggle]


def _units(new, scope):
    event, aux, body = (_read(new,p) for p in (_EVENTS,_AUX,_BODY))
    entry = _section(event,1154,1174,'ae62f21de47177fbad9d7f598274a910f192ab60bda56852b89ab2321f55673c')
    reset = _section(event,207,228,paint._DIGEST[paint.RESTORE])
    impl = _section(body,3166,3267,'0c33ce98d09bc3970a8fe317bd138b8087014efb61eb691558879f51bec51ae4')
    dispatch = _section(aux,496,567,'03fc8f7b96b7a86244a42364da0b1c94842e4c342cf8c02a722f840641688045')
    _expect(paint._field(new,_BOOK+'M_KOJO_K69_1.ERH','K69_ROLE =','#DIMS CONST K69_ROLE = "ROLE1","ROLE2"'), 'role')
    _expect(all(scope.names.get((bank,key)) and scope.names[bank,key].number == n for bank,key,n in (
        ('CFLAG','性格傾向',560),('TALENT','体型',100),('TALENT','胸围',105),('TALENT','恋慕',3),('FLAG','口上色',1031))), 'columns')
    # Single private call site: VALUE1 and VALUE2 are constant strings and
    # all four trailing args omitted (-999). Preserve the sentinel fallback,
    # both real TRYs, RESULT:1 and the missing-role return. Bare K69_ROLE
    # reads element zero, not LOCAL. Keep K69_CNUM separate from TARGET.
    entry[1161-1154] = 'CALL KJ98_ONA(ARG)'
    d = ['']*len(dispatch)
    d[:3] = ['@KJ98_ONA(ARG)',dispatch[1],dispatch[2]]
    d[5:18] = dispatch[5:18]
    d[512-496] = 'VALUE = _ROLE1'
    d[542-496] = 'IF ARG != -999'
    d[543-496:] = dispatch[543-496:]
    d = [s.replace('%VALUE1%%VALUE%%VALUE2%','別人変身版_EVENT_K69%VALUE%_ONABARE_1') for s in d]
    scope = paint.symbols(_scope(scope,0), {paint.SHIFT})
    units = {}
    def add(key, src, start, lines):
        view = paint.shift_view(('\n'*(start-1)+'\n'.join(lines)+'\n').encode()).replace(b'K69_CNUM', b'69')
        group = lower(view, author=False, aliases={}, symbols=scope)
        _expect(len(group) == 1 and group[0].name == key and not group[0].issues and group[0].ops
                and not group[0].method, key+':'+str([u.issues[:3] for u in group]))
        units[key] = src+'#'+key, view, group[0]
    for k,src,start,lines in ((_ENTRY,_EVENTS,1154,entry),(_METHOD,_AUX,496,d),(_IMPL,_BODY,3166,impl),
                              (paint.RESTORE,_EVENTS,207,reset)):
        add(k,src,start,lines)
    for name,lines in _shop(new,event):
        add(name.casefold(),_EVENTS,137,lines)
    return units


def stage(session, build, package, sources, scope, grants, leaves, known, targets, size, count):
    if paint.SHIFT not in session.selected:
        return build
    _expect({paint.SHIFT,paint.RESTORE} <= grants and _OWNER in session.selected, 'owner')
    _expect(digest(_read(session.new,_EVENTS).decode('utf-8-sig').splitlines()[39:52]) ==
            '53a836ffbd65248d35ae0c5bbd35d30986312a69bf543c6fae4940f9cf5c2e4c','prefix')
    for path, start, end, sig in (
        (_SEND,557,592,'7c15e14b25a51adaf1bada9c547849a0c2a881c533c82d8555f0f0cee39c9805'),
        (_SEND,922,938,'6f4b72e792d1b125e8040486be56a069dd57721352d4ec3d22f96efc3b7c6d40'),
        (_SEND,979,1008,'1dbf311a50601500d09a8d600480d893a91360074aa881d117e9123a66970149'),
        (_SEND,1410,1416,'59b2eb2bec7e537211c4b7b39fd5f174c0b6e29fccfc0b7a9e71712f9e409b41'),
        (_IMAGE,406,412,'b85365043ff068b5bf1cc74d1e9b0ff702388c2c9826ff9c7838a161f8f65fcf'),
        (_TRIGGER,27,27,'586a38657b1505ffa524aae5647bbf6b06742992e22c695fc7fe09529361cfa1'),
        (_VISIT,32,34,'8fcf8b5f13c0a59563a80547cffcf1092ae578c4be76c18f204e11f126681fe2')):
        _section(sources[path],start,end,sig)
        if path in (_TRIGGER,_VISIT):
            offset = 11 if path == _TRIGGER else 3
            _section(_read(session.new,path),start+offset,end+offset,sig)
    units = _units(session.new,scope)
    _expect(not (units.keys() & (session.selected | leaves.keys())) and not package.opaque, 'collision')
    wired = known | {k:u for k,(_,_,u) in units.items()}
    names = targets | {k:(99999,u.source_name) for k,(_,_,u) in units.items()}
    cost = 0
    for k,(_,_,u) in units.items():
        _expect(not package.labels[k] and not package.declarations[k.upper()] and k.upper() not in scope.builtins, k)
        for op in u.ops:
            for edge in calls(op.value):
                _expect(edge.name in (paint.SHIFT, _METHOD, 'printonanismimage'), 'foreign-call')
                kc.checked_edge(op,edge,wired[edge.name],package,existing=edge.name=='printonanismimage')
        cost += size(u,names)+350
    _expect(cost <= session.budget and count+len(units) <= session.unit_limit,'capacity')
    session.budget -= cost
    for k in units:
        session.reasons.pop(k,None)
        session.failures.pop(k,None)
    leaves.update(units)
    known.update({k:t[2] for k,t in units.items()})
    session.selected.update(units)
    session.owners.update(dict.fromkeys(units,_OWNER))
    return build


def verify(build, selected, chains):
    if paint.ALICE in selected:
        first, last = _event(build.files, _BEFORE), _event(build.files, _COMMON)
        flag = Slot('SaveDataInTrain', (0,))
        clear = Store(flag, 0)
        _expect(not any(o.kind == 'store' and o.value == clear for o in first.ops)
                and [o.kind for o in last.ops] == ['if', 'store', 'return', 'end', 'for', 'text-store', 'next']
                and last.ops[0].value == flag and last.ops[1].value == clear
                and last.ops[5].value == TextStore(Slot('CSTR', ('LOCAL', 1)), ''), 'bound-resume')
    if paint.SHIFT not in selected:
        return
    _expect({_OWNER,_ENTRY,paint.RESTORE,_IMPL,_METHOD} <= selected and {_OWNER,_ENTRY} <= chains,'unwired')
    ports = {574:{_ENTRY},935:{paint.RESTORE}}
    for line, suffix in ((989,'_CONDITION'), (1007,'')):
        ports[line] = {f'{_PREFIX}{suffix}_K69_{n}'.casefold() for n in (1,2,3)}
    send, = [u for u in build.files[_SEND] if u.name == 'kojo_message_send']
    for line, keys in ports.items():
        site, = [o for o in send.ops if o.at.line == line and o.kind.startswith('try')]
        _expect(keys <= {k for k,steps in site.routes or () if steps is not None},'route:'+str(line))
    proc, = [u for path,g in build.files.items() if path.startswith('zz-kojo-delta/') for u in g if u.name == _METHOD]
    sites = [o for o in proc.ops if o.kind.startswith('try')]
    _expect(len(sites) == 2 and all(len(o.routes or ()) == 1 and o.routes[0][0] == _IMPL
            and o.routes[0][1] is not None for o in sites),'role-domain')
