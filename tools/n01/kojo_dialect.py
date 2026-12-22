"""Incoming 4.981 only: typed exits, display methods and real table lookups."""
from collections import defaultdict
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_binding, kojo_calls as kc, kojo_support
from .compiler import lower
from .equivalence import equal_ir
from .kojo_delta import digest
from .kojo_indices import _header, _read
from .kojo_state import _available
from .terms import Invalid, Literal, Method, _index_shadowed, calls


_LAYOUT = 'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB'
_UI = 'ERB/魔改内容/PRINT系/UI_Components_&_Tables.ERB'
_GIFT = 'ERB/イベント関連/贈り物関連/贈り物.ERB'
_FOOD = 'ERB/魔改内容/TRANSLATION/DISH_TASTE.ERB'
_TASTE = 'plugins/tw_taste_chs.xml'
_PLACE = 'ERB/MOVEMENTS/物件関連/PLACE_ERH.ERH'
_INVITE = 'ERB/コマンド関連/COMF/日常系/COMF351 連れ出す.ERB'
_TASK = 'ERB/コマンド関連/COMF/依頼/FUNC_IRAI.ERB'
_LOCK = {
    _LAYOUT:'32291a97a7f2cce708ebf7b1099e8fa8d5d2b388b060eb1df175378481d91aad',
    _UI:'534b79c19d417aec8f6c9b24b04660767168676a1eb12a340e8de146a702498a',
    _GIFT:'9b79f0708bd3a6f5faf66cf86252544ca344cd4dacb76fbf6cfa0b150b4103a1',
    _FOOD:'ee646898762d5ae9df690e4f074a8a66275b9b02e9ef77aa7ac4605171ca5003',
    _TASTE:'31d53c64b9ffb65a382383f9262aba798bf4daa17f382aed0a88d675992eef54',
    _PLACE:'1650c0258d68971d534a7921d664c7a8b4c0eccfa2053af1bb91d546c1a7ad3d',
    _INVITE:'367f5186d61eac0718a0000560f665917c7d2dca92f869a67d46776720e81cff',
}


def locked(new, path):
    raw = _read(new, path)
    if sha256(raw).hexdigest() != _LOCK[path]:
        raise Invalid('dialect-source:'+path)
    return raw.decode('utf-8-sig').replace('\r\n','\n')


def block(text, label):
    body, = re.findall(r'(?ms)^@'+label+r'\b.*?(?=^@|\Z)', text)
    return body.rstrip()+'\n'


def _tail(unit):
    if (not unit or not unit.method or not unit.adapted_return or unit.prefix_calls
            or unit.returns not in ('int','str') or len(unit.ops) < 3):
        return None
    kind, zero = ('return-method', 0) if unit.returns == 'int' else ('return-text-method', Literal(''))
    *body, end = unit.ops
    if (end.at != body[-1].at or end.kind != kind or not equal_ir(end.value, zero)
            or not any(op.kind == kind for op in body)):
        return None
    view = replace(unit, adapted_return=False)
    return view if kc.auxiliary_frame(view) else None


def witness(unit, source, scope):
    """Exhibit the same whole IR with a source-level typed default. No IR edits."""
    view = _tail(unit)
    if not view:
        return None
    explicit = source + (b'\nRETURNF 0\n' if unit.returns == 'int' else b'\nRETURNF ""\n')
    parsed = lower(explicit, author=False, aliases={}, symbols=scope)
    return view if len(parsed) == 1 and equal_ir(view, parsed[0]) else None


def prove(raw, requests, lookup, eligible, declarations, scope):
    # Changed or new author methods only. The resolver, protected callers,
    # signature, checked_edge and transitive closure still run afterwards.
    lines = None
    for row in requests:
        key, line = row['name'].casefold(), row['line']
        unit = lookup.get((key,line))
        if (key not in eligible or declarations.get(key) is not row or row['conflict']
                or not _tail(unit) or unit.source_name != row['name']):
            continue
        if lines is None:
            lines = raw.decode('utf-8-sig').replace('\r\n','\n').replace('\r','\n').split('\n')
        body = lines[line-1:row['end']]
        if digest(body) == row['raw_hash']:
            view = witness(unit, '\n'.join(body).encode(), scope)
            if view:
                lookup[key,line] = view


def installed(new, scope, old, package, unique, declarations, owners, previous, known, incoming):
    # Only same-author, byte-identical installed bodies actually needed by an
    # incoming edge. A rejected replacement cannot get an old-body proof.
    needed = {c.name for u in incoming.values() for op in u.ops for c in calls(op.value)
              if isinstance(c, Method) and c.name in old and old[c.name][1].adapted_return}
    sources = {}
    for key in needed:
        unit = old[key][1]
        if known.get(key) is not unit or package.labels[key] != 1 or not _tail(unit):
            continue
        row = declarations.get(key)
        if row and kojo_binding._same(row, owners.get((row['actor'],row['author'])), previous):
            path = row['path']
            if path not in sources:
                sources[path] = _read(new,path).decode('utf-8-sig').replace('\r\n','\n').replace('\r','\n').split('\n')
            lines = sources[path][row['line']-1:row['end']]
            if digest(lines) != row['raw_hash']:
                continue
            source = '\n'.join(lines)
        elif not unique.get(key) and key == 'get_giftdata' and old[key][0] == _GIFT:
            source = block(locked(new,_GIFT),'GET_GIFTDATA')
        elif not unique.get(key) and key == 'color' and old[key][0] == 'ERB/ステータス表示関連/COLOR.ERB':
            # Active UI definition, not the disabled COLOR.ERB. The new local
            # sizes cannot be observed: the complete SELECT reads ARGS only.
            source = block(locked(new,_UI),'COLOR').replace('#LOCALSIZE 1\n#LOCALSSIZE 1\n','')
            header = _header(new)
            source = re.sub(r'\bC_[A-Z_]+\b', lambda m:str(header.constant(m[0])), source)
        else:
            continue
        proof = witness(unit, source.encode(), scope)
        if proof:
            known[key] = proof


def dish(new):
    # QOL_DB imports this exact XML as a string->string map. Group equal
    # translations (mostly identity); no guessed translation or missing-key hit.
    sql = _read(new,'ERB/魔改内容/qol/qol_db.ERB').decode('utf-8-sig').splitlines()
    if sql.count('SQL_IMPORT_MAP_XML "TR_DB", "TASTE_MAP", "'+_TASTE+'"') != 1:
        raise Invalid('dialect-map-import')
    lines = locked(new,_TASTE).splitlines()
    groups, seen = defaultdict(list), set()
    for line in lines[1:-1]:
        match = re.fullmatch(r'<p><k>([^"<>\\&]*)</k><v>([^"<>\\&]*)</v></p>',line)
        if not match or match[1] in seen:
            raise Invalid('dialect-map-key')
        key, value = match.groups()
        seen.add(key)
        if value:
            groups['ARGS' if key == value else '"'+value+'"'].append('"'+key+'"')
    out = ['SELECTCASE ARGS']
    for result, keys in groups.items():
        for i in range(0,len(keys),16):
            out += ['CASE '+','.join(keys[i:i+16]), '    RETURNF '+result]
    source = block(locked(new,_FOOD),'DISHNAME_TR')
    return (source[:source.index('SAFE_NAME \'=')] + '\n'.join(out)+'\nENDSELECT\n'
            + source[source.index('SIF DISH_COMMENT'):])


def layout(new):
    # The native host exposes its plain line rule, not an HTML renderer.
    # Keep all five parameters, the negative-width error, regex and byte cut.
    return block(locked(new,_LAYOUT),'BREAKENG').replace('MAXWIDTH()', 'STRLENS(DRAWLINESTR)') + 'RETURNF ""\n'


_PORT = 'kjl_351_condition'
_TASK_CALL = 'can_irai_chara_go_togather'


def _invite(new, scope, old, package, unique):
    # New 351 checks 陪睡中 after the special permission checks. Reuse
    # the installed quest engine, not a guessed flag or a constant answer.
    if (not _available(_PORT.upper(),scope,package,unique) or unique.get(_TASK_CALL)
            or not old.get(_TASK_CALL) or old[_TASK_CALL][0] != _TASK
            or package.labels[_TASK_CALL] != 1 or old[_TASK_CALL][1].header.line != 227
            or not old.get('com_351_condition') or old['com_351_condition'][0] != _INVITE
            or package.labels['com_351_condition'] != 1 or unique.get('com_351_condition')):
        return {}
    for key,n in [('態度',6),('睡眠',313),('同行',320),('行動',325),('陪睡中',334),('败犬',921),('烂醉',145)]:
        col = scope.names.get(('TCVAR' if key == '烂醉' else 'CFLAG',key))
        if not col or col.number != n:
            return {}
    raw = block(locked(new,_INVITE),'COM_351_CONDITION').replace('@COM_351_CONDITION','@'+_PORT.upper()).encode()
    local = kc.helper_symbols(scope,[(_PORT,raw)])
    group = lower(raw,author=False,aliases={},symbols=local)
    if (_PORT not in local.methods or len(group) != 1 or not kc.auxiliary_frame(group[0])
            or group[0].params != old['com_351_condition'][1].params):
        return {}
    for op in group[0].ops:
        for edge in calls(op.value):
            if edge.name != _TASK_CALL:
                return {}
            kc.checked_edge(op,edge,old[_TASK_CALL][1],package)
    return {_PORT:(_INVITE,raw,group[0])}


def project(group, lookup, leaves):
    # Preserve the original caller spans. Both the checking and executable
    # IR must reference the same private replacement, never a v17 fallback.
    names = {'com_351_condition':_PORT}
    def redirect(u):
        ops = tuple(op._replace(value=kojo_support._redirect(op.value,names))
                    if any(isinstance(c,Method) and c.name in names for c in calls(op.value)) else op for op in u.ops)
        if ops == u.ops:
            return u
        if _PORT in leaves:
            key = (u.name,u.header.line)
            lookup[key] = replace(lookup[key],ops=ops)
            return replace(u,ops=ops)
        lookup.pop((u.name,u.header.line),None)
        return u
    return tuple(map(redirect,group))


def connect(edges, changed):
    # The one edge is a checked v17 port (not a free overlay dependency).
    if _PORT in edges:
        if edges[_PORT] != {_TASK_CALL} or _TASK_CALL in changed:
            raise Invalid('dialect-task-port')
        edges[_PORT] = set()


def prepare(new, scope, package, unique, old):
    if (package.opaque or not scope.native or not scope.engine_ordered or scope.kojo_base
            or not scope.headers_known or scope.macro_names is None):
        return scope, {}
    # Project in the incoming symbol view only. Neither the known v17 columns
    # nor the selected new source can be inferred from the P-number alone.
    places = locked(new,_PLACE)
    for key, prior, n in [('P213铃奈庵','P213鈴奈庵',213),('P226小铃私室','P226小鈴私室',226)]:
        if (not _index_shadowed(key,scope) and scope.constant(prior) == n
                and re.findall(r'(?m)^#DIM CONST '+key+r'\s*=\s*(\d+)\b',places) == [str(n)]):
            scope.constants[key] = scope.constants[prior]
            scope.constant_keys[key] = key
            scope.reserved.add(key)
    leaves = _invite(new,scope,old,package,unique)
    for name, path, source in [('BREAKENG',_LAYOUT,layout(new)), ('DISHNAME_TR',_FOOD,dish(new))]:
        if not _available(name,scope,package,unique):
            continue
        key, raw = name.casefold(), source.encode()
        local = kc.helper_symbols(scope, [(key,raw)])
        if key not in local.text_methods:
            continue
        group = lower(raw,author=False,aliases={},symbols=local)
        if (len(group) != 1 or group[0].source_name != name or not kc.auxiliary_frame(group[0])
                or any(any(calls(op.value)) for op in group[0].ops)):
            continue
        leaves[key] = path,raw,group[0]
        scope = local
    return scope, leaves
