"""Read-only incoming kojo predicates. No global declarations or changes to old units."""
from dataclasses import replace
from hashlib import sha256
import re

from . import kojo_calls as kc
from .compiler import lower
from .kojo_indices import _original_spans, _read
from .kojo_state import _available
from .symbols import canonical_key
from .terms import Invalid, _index_shadowed, calls


_COMMON = 'ERB/COMMON.ERB'
_MONTH = 'ERB/日時天候管理.ERB'
_PREDICATES = {
    'IS_FEMALE': ('2c64819b9d6a17df6d0efa7881b091ca60ab685f9813f79bafcdd6a9a22b1ba1', {'性別': 2}),
    'IS_FUTA': ('85bf88e6e1176b26f8c46bb2ba3a775fde25049edf7646c274148037b7d76dda', {'性別': 2}),
    'HAS_VAGINA': ('35856a7a63682a0eee1d5a0cd250ad9f558adb098e6e3de39807364704ff0b82', {'性別': 2}),
    'IS_VIRGIN': ('3d12a9bb9209bcf4ebdb96c0f03137ebf72538adcb16ba427f317718548d165a', {'処女': 0}),
    'IS_DOUTEI': ('f32c4c082ef74cca935bb4b0e2d7754dd17ba9951bb5a238efb8d5c070b7898c', {'非童貞': 1, '性別': 2}),
    'IN_HEAT': ('f9b72caad8760632162df2a0ff19d99d968470fb5fc973f148db438b99571a02', {'媚薬': 140, '発情': 142}),
    'IS_CHILD': ('c2d30a29bf371d05216fd6c047f49dcf67a283b95a6415f769abda7708d9d9b6',
                 {'年齢': 17, '幼稚': 151, '体型': 100}),
}
_HEADERS = {
    'MONTH': 'ecd8b4e3ee25a22f4e98652d8daff9ede00cff72df4d6b88dfe97fb9e12783d2',
    'FESTIVAL': '3b1495fb6d225554040dd52e7ff00a74a1c08cd98eea74599e7315bf1f33cd47',
    'TASTE': '4d232faa586be51320f49cd03f8a02791ae7b0e458e8268a77d2b615404812da',
}


def _block(raw, name, digest):
    hits = list(re.finditer(rb'(?ims)^[ \t]*@' + name.encode() + rb'\b.*?(?=^[ \t]*@|\Z)', raw))
    if len(hits) == 1 and sha256(hits[0][0]).hexdigest() == digest:
        return hits[0]


def _methods(new, scope, package, unique, leaves):
    result = {}
    common = _read(new, _COMMON)
    for name, (digest, columns) in _PREDICATES.items():
        bank = 'TCVAR' if name == 'IN_HEAT' else 'TALENT'
        if (not _available(name, scope, package, unique) or name.casefold() in leaves
                or any(_index_shadowed(label, scope) or not (d := scope.names.get((bank, label)))
                       or d.number != number for label, number in columns.items())):
            continue
        path = 'ERB/fromEN/MISC.ERB' if name == 'IS_CHILD' else _COMMON
        raw = common if path == _COMMON else _read(new, path)
        hit = _block(raw, name, digest)
        if not hit:
            continue
        block = hit[0]
        if name == 'IS_CHILD':
            # Every explicit case returns. Move the original default after
            # ENDSELECT so the compiler sees the guaranteed final return.
            head, tail = block.split(b'CASEELSE', 1)
            default, end = tail.split(b'ENDSELECT', 1)
            block = head + b'ENDSELECT' + default + end
        key = name.casefold()
        local = kc.helper_symbols(scope, [(key, block)])
        view = re.sub(rb'[^\r\n]', b' ', raw[:hit.start()]) + block
        group = lower(view, author=False, aliases={}, symbols=local)
        if len(group) != 1 or key not in local.methods:
            continue
        unit, = group
        if unit.source_name != name or not unit.method or unit.returns == 'str' or not kc.auxiliary_frame(unit):
            continue
        try:
            for op in unit.ops:
                for edge in calls(op.value):
                    kc.checked_edge(op, edge, leaves[edge.name][2], package)
        except (KeyError, Invalid):
            continue
        result[key] = path, view, unit
        scope = local
    return scope, result


def _tags(new, family, package):
    raw = _read(new, f'ERB/Headers/{family}_TAGS.ERH')
    if sha256(raw).hexdigest() != _HEADERS[family]:
        return {}
    return {key: value for key, value in re.findall(r'(?m)^#DIMS CONST ([\w·]+)\s*=\s*"([^"]+)"',
                                                   raw.decode('utf-8-sig'))
            if key.startswith(family + '_') and not package.labels[key.casefold()]
            and not package.declarations[canonical_key(key)]}


def _calendar(old, new, package):
    expressions = {}
    # Equal slots 1..4, nonempty cache sentinel in both versions. Keep the
    # actual old call: first SPLIT writes RESULT=5 and later calls do not.
    if (package.labels['get_month'] == 1
            and _block(_read(old, _MONTH), 'GET_MONTH', '16d951f9d9474c0e1067bd247f52130ccd3fd97c0b2a2a77a6976089c7a1daf3')
            and _block(_read(new, _MONTH), 'GET_MONTH', 'cd26520d3f0a5a2e1fb5d8cc1a91c9d0a174cdee32a19758cfef9b30c0877bb2')):
        for key, value in _tags(new, 'MONTH', package).items():
            if key != 'MONTH_无之月':
                expressions['GET_MONTH', key] = f'GET_MONTH() == "{value}"'
    # Only the equality predicate is portable. The old localized return
    # strings differ. Invert all real month/day arms, including repeated names.
    festival = _block(_read(new, 'ERB/イベント関連/祭日イベント.ERB'), 'FESTIVAL',
                      'bc38751a5ea3d74a08bb9269feb3928cf66bea196bf1ad0c53f042a0d3303f38')
    if festival and not package.declarations['FESTIVAL'] and package.labels['festival'] <= 1:
        cases = {}
        for month, arm in re.findall(r'IF DAY:2 == (\d+)(.*?)ENDSELECT', festival[0].decode(), re.S):
            for day, value in re.findall(r'CASE (\d+)\s+RETURNF "([^"]+)"', arm):
                cases.setdefault(value, []).append(f'(DAY:2 == {month} && DAY:3 == {day})')
        for key, value in _tags(new, 'FESTIVAL', package).items():
            if value in cases:
                expressions['FESTIVAL', key] = '(' + ' || '.join(cases[value]) + ')'
    return expressions


_DATE = re.compile(r'(^|&&|\|\||\()([ \t]*)(GET_MONTH|FESTIVAL)\(\)[ \t]*==[ \t]*'
                   r'((?:MONTH|FESTIVAL)_\w+)(?=[ \t]*(?:$|&&|\|\||\)))')
_GIFT = re.compile(r'\bSTRCOUNT\((SENSE|GIFT_NAME),[ \t]*'
                   r'(?:(TASTE_[\w·]+)([ \t]*\+[ \t]*"/")?|@"\(([\w·%|]+)\)")\)')
_CONDITION = re.compile(r'([ \t]*(?:SIF|IF|ELSEIF)[ \t]+)(.+)')


def _condition(text, dates, tastes, symbols):
    def date(m):
        expr = dates.get((m[3], m[4]))
        if (not expr or _index_shadowed(canonical_key(m[4]), symbols)
                or m[3].casefold() not in symbols.text_methods or m[3] in symbols.macro_names):
            return m[0]
        return m[1] + m[2] + expr

    def pattern(m):
        pieces = []
        for part in ([f'%{m[2]}%'] if m[2] else m[4].split('|')):
            if part.startswith('%') and part.endswith('%'):
                key = part[1:-1]
                if key not in tastes or _index_shadowed(canonical_key(key), symbols):
                    return m[0]
                part = tastes[key]
            if not re.fullmatch(r'[\w·]+', part):
                return m[0]
            pieces.append(part)
        literal = pieces[0] + ('/' if m[3] else '') if m[2] else '(' + '|'.join(pieces) + ')'
        return f'STRCOUNT({m[1]}, "{literal}")'

    if 'TASTE_' in text:
        # Only complete boolean chains over live gift parameters. Never treat
        # a normal quoted string as @-form, or read the saved DISH_TASTE.
        if re.fullmatch(r'[!() \t&|]+', _GIFT.sub('()', text)):
            return _GIFT.sub(pattern, text)
    elif not re.search(r'["@{}\\]', text):
        return _DATE.sub(date, text)
    return text


def prepare(old, new, scope, folders, package, unique, leaves, project_in):
    """Wrap the incoming lower only. Restore physical offsets after both views."""
    if (not scope.native or not scope.engine_ordered or scope.kojo_base or package.opaque
            or not scope.headers_known or scope.macro_names is None):
        return scope, folders, {}, project_in
    scope, added = _methods(new, scope, package, unique, leaves)
    folders = {p: replace(v, methods=v.methods | added.keys()) for p, v in folders.items()}
    dates = _calendar(old, new, package)
    tastes = _tags(new, 'TASTE', package)

    def project(raw, *, folder, aliases, symbols):
        if not any(t in raw for t in (b'FESTIVAL_', b'MONTH_', b'TASTE_')):
            return project_in(raw, folder=folder, aliases=aliases, symbols=symbols)
        lines = raw.split(b'\n')
        ends, shifts = [], [0]
        active = gift = False
        offset = 0
        for i, line in enumerate(lines):
            code, sep, comment = line.partition(b';')
            head = code.removeprefix(b'\xef\xbb\xbf').lstrip(b' \t')
            if head.startswith(b'@'):
                active = not re.search(rb'(?:MONTH_|FESTIVAL_|TASTE_|\[\[)', head, re.I)
                gift = bool(re.fullmatch(rb'@[^\s(]+_GIFT\([^()]*\bGIFT_NAME,\s*SENSE\)[ \t\r]*', head))
            elif (head.startswith((b'{', b'[')) or line.lstrip().startswith((b';!;', b';#;'))
                  or head.startswith(b'#') and re.search(rb'(?:MONTH_|FESTIVAL_|TASTE_|\[\[)', head, re.I)):
                active = False
            elif active and (b'FESTIVAL_' in code or b'MONTH_' in code or gift and b'TASTE_' in code):
                m = _CONDITION.fullmatch(code.removesuffix(b'\r').decode())
                if m and (test := _condition(m[2], dates, tastes, symbols)) != m[2]:
                    lines[i] = (m[1] + test).encode() + (b'\r' if code.endswith(b'\r') else b'') + sep + comment
                    delta = len(lines[i]) - len(line)
                    if delta:
                        ends.append(offset + len(lines[i].removesuffix(b'\r')))
                        shifts.append(shifts[-1] + delta)
            offset += len(lines[i]) + 1
        units = project_in(b'\n'.join(lines), folder=folder, aliases=aliases, symbols=symbols)
        return _original_spans(units, ends, shifts) if ends else units
    return scope, folders, added, project
