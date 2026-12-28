"""Offline rule composition. Only the native ERB compiler produces executable bytes."""
from __future__ import annotations

from collections import defaultdict
from dataclasses import dataclass
from hashlib import sha256
import json
import ntpath
from pathlib import Path, PureWindowsPath
import re
from tempfile import TemporaryDirectory

from .batch import Profile
from .compiler import lower
from .launch import _decode, _local, _read
from .binary_verify import verify_package
from .pack import _encode, _pack, _require_valid, _rule_proof
from tools.authoring.validation import inspect_tree
from .symbols import Symbols
from .variants import method_path_key


_ID = re.compile(r'[a-z][a-z0-9_-]*(?:\.[a-z0-9][a-z0-9_-]*)+')
_VERSION = re.compile(r'[0-9][A-Za-z0-9]*(?:[.+_-][A-Za-z0-9]+)*')
_FUNCTION = re.compile(r'MOD_[A-Z][A-Z0-9_]{0,59}')
_FIELDS = {'schema', 'id', 'version', 'name', 'kind', 'save_binding', 'requires',
           'conflicts', 'load_after', 'capabilities', 'entry'}
_CAPS = {'commands': 'rules.command', 'events': 'rules.event', 'lifecycle': 'rules.lifecycle'}
_HOOKS = {'events': {'EVENTSHOP', 'EVENTBUY', 'EVENTTRAIN', 'EVENTCOM', 'EVENTCOMEND',
                     'EVENTEND', 'EVENTTURNEND'}, 'lifecycle': {'EVENTFIRST', 'EVENTLOAD'}}
# Keep every original source, shared declaration and static call target at its old ordinal.
_IMPORT = '～N01_RULES.erb'


def _text(value, pattern=None):
    if (not isinstance(value, str) or not value or value.strip() != value or not value.isprintable()
            or len(value.encode('utf-16-le')) > 256 or any(c in value for c in '<>[]')
            or pattern and not pattern.fullmatch(value)):
        raise ValueError('Invalid rule string or identifier')
    return value


def _literal(value):
    _text(value)
    if any(c in value for c in ';"\\{}%'):
        raise ValueError('Expected literal rule text')
    return value


def _ids(values):
    if not isinstance(values, list) or len({_text(x, _ID) for x in values}) != len(values):
        raise ValueError('Expected unique rule IDs')
    return set(values)


def _manifest(raw):
    m = _decode(raw)
    if (m.keys() != _FIELDS or type(m['schema']) is not int or m['schema'] != 1
            or m['kind'] != 'rules' or m['save_binding'] != 'required'
            or _text(m['id'], _ID).startswith('snake.') or not isinstance(m['requires'], dict)):
        raise ValueError('Invalid community rules manifest')
    _text(m['name'])
    _text(m['version'], _VERSION)
    for name, version in m['requires'].items():
        _text(name, _ID)
        _text(version, _VERSION)
    _ids(m['conflicts'])
    _ids(m['load_after'])
    entry = m['entry']
    if (not isinstance(entry, dict) or not entry or not entry.keys() <= _CAPS.keys()
            or _ids(m['capabilities']) != {_CAPS[k] for k in entry}):
        raise ValueError('Rule capabilities must match registrations')
    functions = set()
    for kind, items in entry.items():
        if not items:
            raise ValueError('Empty rule registration')
        if kind == 'commands':
            if not isinstance(items, list):
                raise ValueError('Expected command list')
            for cmd in items:
                if (not isinstance(cmd, dict) or cmd.keys() != {'number', 'label', 'function'}
                        or type(cmd['number']) is not int or not 1 <= cmd['number'] <= 999999):
                    raise ValueError('Invalid rule command')
                _literal(cmd['label'])
                functions.add(_text(cmd['function'], _FUNCTION))
        else:
            if not isinstance(items, dict) or not items.keys() <= _HOOKS[kind]:
                raise ValueError('Invalid native event registration')
            functions.update(_text(fn, _FUNCTION) for fn in items.values())
    return m, functions


def _rules(raw, functions):
    """No expressions from the author escape this grammar. N01 checks IF structure too."""
    bodies = {}
    body = None
    for number, row in enumerate(raw.decode('utf-8-sig').split('\n'), 1):
        line = row.removesuffix('\r').strip(' \t')
        if not line or line.startswith(';'):
            continue
        if line.startswith('@'):
            fn = _text(line[1:], _FUNCTION)
            if fn in bodies or fn not in functions:
                raise ValueError('Duplicate or undeclared rule function')
            bodies[fn] = body = []
            continue
        if body is None:
            raise ValueError('Expected rule function header')
        if line.startswith('PRINTL '):
            body.append('PRINTL ' + _literal(line[7:]))
        elif re.fullmatch(r'LOCAL (?:=|\+=|-=) (?:0|[1-9][0-9]{0,7})', line):
            body.append(line)
        elif re.fullmatch(r'IF (?:LOCAL|DAY|MONEY) (?:==|!=|<=|>=|<|>) (?:0|[1-9][0-9]{0,7})', line):
            body.append(line)
        elif line in ('PRINTVL LOCAL', 'PRINTVL DAY', 'PRINTVL MONEY', 'ELSE', 'ENDIF'):
            body.append(line)
        else:
            raise ValueError(f'rules.erb:{number}: unsupported statement')
    if bodies.keys() != functions:
        raise ValueError('Missing rule function')
    for body in bodies.values():
        if not any(line.startswith(('PRINTL ', 'PRINTVL ')) for line in body):
            raise ValueError('Rule must have visible output')
        if (any(line.startswith(('LOCAL ', 'IF LOCAL ', 'PRINTVL LOCAL')) for line in body)
                and not body[0].startswith('LOCAL = ')):
            raise ValueError('Initialize LOCAL at entry before using it')
        # Bare RETURN lowers to RETURN 0. Only the adapter may return, preserving
        # the caller's RESULT:0 (the selected number, or a native event input).
        body.append('RETURN RESULT')
    return bodies


def _packages(packages):
    if not 1 <= len(packages) <= 64:
        raise ValueError('Expected 1 to 64 rule packages')
    pending = {}

    def read_package(path):
        root = _local(path)
        if not root.is_dir() or {p.name for p in root.iterdir()} != {'manifest.json', 'rules.erb'}:
            raise ValueError('Expected only manifest.json and rules.erb')
        data = []
        for file, limit in (('manifest.json', 32768), ('rules.erb', 65536)):
            item = _local(root / file)
            if not 0 < item.stat().st_size <= limit:
                raise ValueError('Invalid rule file size')
            data.append(_read(item))
        manifest, rules = data
        m, functions = _manifest(manifest)
        digest = sha256(len(manifest).to_bytes(4, 'big') + manifest + rules).hexdigest()
        return m, _rules(rules, functions), digest

    # Validate the whole selection before invoking N01. Group direct causes, not paths
    # or source text, so a batch can be corrected together without leaking local data.
    failures = defaultdict(list)
    for ordinal, path in enumerate(packages, 1):
        try:
            m, bodies, digest = read_package(path)
        except (OSError, ValueError, RecursionError) as error:
            cause = str(error) if type(error) is ValueError else 'Unreadable or invalid rule input'
            cause = re.sub(r'^rules[.]erb:[0-9]+: ', '', cause)
            failures[cause].append(f'#{ordinal}')
            continue
        if m['id'] in pending:
            failures['Duplicate rule ID'].append(m['id'])
        else:
            pending[m['id']] = m, bodies, digest
    for m, _, _ in pending.values():
        if pending.keys() & m['conflicts'] or any(k not in pending or pending[k][0]['version'] != v
                                                for k, v in m['requires'].items()):
            failures['Conflicting or missing rule dependency'].append(m['id'])
    if failures:
        raise ValueError('; '.join(f'{why}: {", ".join(members)}' for why, members in sorted(failures.items())))
    # As in ModRegistry, load_after is a soft edge; requires also pins an exact version.
    while pending:
        ready = [k for k, (m, _, _) in pending.items()
                 if not pending.keys() & (m['requires'].keys() | m['load_after'])]
        if not ready:
            raise ValueError('Cyclic rule order')
        yield pending.pop(min(ready))


def _menu(ops, numbers):
    """Find the owning SELECT, not another INPUT or an arm of a nested submenu."""
    candidates = []
    stack = []
    for i, op in enumerate(ops):
        kind = op['kind']
        if kind == 'select':
            stack.append((i, []))
        elif kind == 'case':
            stack[-1][1].append(i)
        elif kind == 'end-select':
            start, cases = stack.pop()
            if (not start or ops[start - 1]['kind'] != 'input-int'
                    or ops[start]['value'] != dict(type='Slot', bank='RESULT', indices=[0])):
                continue
            for pc in cases:
                call = ops[pc + 1]
                if (ops[pc]['value'] == [91] and call['kind'] == 'call'
                        and call['value']['name'] == 'option_dlc'):
                    candidates.append((start - 1, pc, cases))
    if stack or len(candidates) != 1:
        raise ValueError('Expected one OPTION input with CASE 91 calling OPTION_DLC')
    prompt, branch, cases = candidates[0]
    for pc in cases:
        for item in ops[pc]['value']:
            if type(item) is int:
                lo = hi = item
            elif item['type'] == 'Inclusive':
                lo, hi = item['low'], item['high']
            elif item['type'] == 'DebugCase':
                lo = hi = item['value']
            else:
                raise ValueError('Cannot prove OPTION case disjointness')
            if type(lo) is not int or type(hi) is not int or any(lo <= n <= hi for n in numbers):
                raise ValueError('Unsafe or occupied OPTION number')
    return prompt, branch, cases


@dataclass
class _Insert:
    unit: int
    pc: int
    offset: int
    data: bytes
    expected: list[tuple[str, object]]


def _counter_filter(packet, names, functions, records, extra):
    # Built in, never supplied by a community manifest. Preserve the native DebugCase
    # and its display guard. Only touch the known broken, unresolved cooking call.
    units = packet['units']
    option, = names['OPTION']
    target, = names['OPTION_COUNTER_FILTER']
    consumer, = names['EVENT_COUNTER']
    cell, = [item for item in packet['shared'] if item['name'].upper() == 'CCOM_FILTER']
    handler = units[target]
    body = handler['ops']
    if (not cell.get('global_save') or not cell['save'] or cell['kind'] != 'int' or cell['size'] != 150
            or cell['chara'] or cell['second'] is not None or handler['params'] or handler['method']
            or handler['origins'] or not {'input-int', 'load-global', 'save-global'} <= {o['kind'] for o in body}
            or not any(o['kind'] == 'store' and o['value']['dest'].get('bank') == 'CCOM_FILTER' for o in body)
            or not any(o['kind'] == 'if' and isinstance(o['value'], dict) and o['value'].get('bank') == 'CCOM_FILTER'
                       for o in units[consumer]['ops'])):
        raise ValueError('Incomplete native counter filter')
    ops = units[option]['ops']
    _, branch, direct_cases = _menu(ops, ())
    matches = [i for i in direct_cases if ops[i]['value'] == [dict(type='DebugCase', value=97)]]
    if len(matches) != 1:
        raise ValueError('Expected one direct debug 97 branch in OPTION')
    case = matches[0]
    call = ops[case + 1]
    bridge = 'MOD_COUNTER_FILTER'
    if (case <= branch or names[bridge] or bridge in functions or names['SET_OPTION_COOKING']
            or call['kind'] != 'trycall' or call['exact_target'] != 'SET_OPTION_COOKING'
            or call['value'] != dict(type='Call', name='set_option_cooking', target=None, args=[])):
        raise ValueError('Not the missing debug 97 dispatch')
    bound, = [op for op in body if op['kind'] == 'case' and
              op['value'] == [dict(type='Inclusive', low=0, high=150)]]
    # Equal-width substitutions keep the base spans valid. The packet is the expected
    # preimage for comparison only; the compiler still emits every executable byte.
    call.update(kind='call', exact_target=None,
                value=dict(type='Call', name=bridge.lower(), target=len(units) + len(functions), args=[]))
    bound['value'][0]['high'] = cell['size'] - 1
    functions[bridge] = ['CALL OPTION_COUNTER_FILTER']
    extra[bridge] = [('call', dict(type='Call', name='option_counter_filter', target=target, args=[]))]
    records.append(dict(id='snake.counter-filter', version='1', digest=sha256(b'debug-97:counter-filter:0..149').hexdigest()))
    fixes = defaultdict(list)
    fixes[units[option]['source']].append((call['at'], b'TRYCALL SET_OPTION_COOKING', b'CALL    MOD_COUNTER_FILTER'))
    fixes[handler['source']].append((bound['at'], b'CASE 0 TO CCOM_MAXNUM', b'CASE 0 TO 149'))
    return fixes


def _compose(packet, packages, counter_filter):
    units = packet['units']
    names = defaultdict(list)
    for i, unit in enumerate(units):
        names[unit['name'].upper()].append(i)
    reserved = set(names) | {d['name'].upper() for d in packet['shared']}
    functions, callbacks, commands, records = {}, defaultdict(list), {}, []
    for m, bodies, digest in packages:
        if bodies.keys() & (reserved | functions.keys()):
            raise ValueError('Duplicate native rule symbol')
        functions.update(bodies)
        for cmd in m['entry'].get('commands', []):
            if cmd['number'] in commands:
                raise ValueError('Duplicate rule command number')
            commands[cmd['number']] = cmd
        for kind in _HOOKS:
            for event, fn in m['entry'].get(kind, {}).items():
                callbacks[event].append(fn)
        records.append(dict(id=m['id'], version=m['version'], digest=digest))
    extra = {}
    fixes = _counter_filter(packet, names, functions, records, extra) if counter_filter else {}
    if len(records) > 64 or len(commands) > 128 or len(functions) > 1024:
        raise ValueError('Too many rule registrations')
    targets = {fn: len(units) + i for i, fn in enumerate(functions)}

    def call(fn):
        return 'call', dict(type='Call', name=fn.lower(), args=[], target=targets[fn])

    edits = []
    if commands:
        index, = names['OPTION']
        option = units[index]
        if option['origins'] or option['method']:
            raise ValueError('Ambiguous OPTION procedure')
        ops = option['ops']
        prompt, branch, _ = _menu(ops, commands)
        labels, arms = [], []
        buttons, calls = [], []
        for number, cmd in commands.items():
            caption = f'[{number}] {cmd["label"]}'
            labels.extend([f'PRINTBUTTON "{caption}", {number}', 'PRINTL'])
            buttons.extend([('button', dict(type='Button', text=dict(type='Literal', text=caption), value=number)),
                            ('text', ''), ('newline', None)])
            arms.extend([f'CASE {number}', 'CALL ' + cmd['function']])
            calls.extend([('case', [number]), call(cmd['function'])])
        for pc, lines, expected in ((prompt, labels, buttons), (branch, arms, calls)):
            edits.append(_Insert(index, pc, ops[pc]['at'][1], ('\n'.join(lines) + '\n').encode(), expected))

    # Prepend once, before a native BEGIN/RETURN can transfer control. Keep #PRI and
    # declarations first. A previously absent native event gets a real entry point.
    rank = {src: i for i, src in enumerate(packet.get('engineOrder', {}).get('files', []))}
    for event, handlers in sorted(callbacks.items()):
        lines = ['CALL ' + fn for fn in handlers]
        expected = [call(fn) for fn in handlers]
        if not names[event]:
            functions[event] = lines
            extra[event] = expected
            continue
        def precedence(i):
            unit = units[i]
            first = unit['ops'][0]['kind']
            return (first != 'event-priority', first == 'event-later', rank.get(unit['source']), unit['header'][0])
        index = min(names[event], key=precedence)
        unit = units[index]
        if unit['origins'] or unit['method'] or unit['params']:
            raise ValueError('Ambiguous native event')
        first = unit['ops'][0]
        pc = int(first['kind'] in ('event-priority', 'event-later'))
        offset = max([unit['header'][2], *(d['at'][2] for d in unit['private']), first['at'][2] if pc else 0])
        if first['kind'] == 'fallthrough':
            unit['ops'].clear()  # Empty-label marker disappears when the first instruction is added.
        edits.append(_Insert(index, pc, offset, ('\n' + '\n'.join(lines)).encode(), expected))
    # Bind metadata-only changes to the compiler's ordinary source digest too.
    identity = sha256(json.dumps(records, sort_keys=True, separators=(',', ':')).encode()).hexdigest()
    script = ('; N01 rules ' + identity + '\n' + ''.join(
        '@' + fn + '\n' + '\n'.join(body) + '\n' for fn, body in functions.items())).encode()
    # Compare the compiled handlers with their isolated, macro-free lowering. No
    # author expression may acquire a call, another bank or a hidden side effect.
    symbols = Symbols(native=True, macro_names=set(), engine_ordered='engineOrder' in packet)
    for unit in lower(script, author=False, aliases={}, symbols=symbols):
        if unit.issues or unit.source_name not in functions:
            raise ValueError('Invalid native rule body')
        if unit.source_name not in extra:
            if any(op.kind not in {'store', 'if', 'else', 'end', 'text', 'newline',
                                   'print-values-line', 'return'} for op in unit.ops):
                raise ValueError('Unexpected rule instruction')
            extra[unit.source_name] = [(op.kind, _encode(op.value, {}, _IMPORT)) for op in unit.ops]
    if extra.keys() != functions.keys():
        raise ValueError('Incomplete rule lowering')
    return records, edits, script, list(functions), extra, fixes


def _stage(source, root, packet, edits, script, fixes):
    sources = packet['sources']
    if not sources or len(sources) >= 100000 or sources[-1]['path'] >= _IMPORT:
        raise ValueError('Cannot append rule source without changing source ordinals')
    changes = defaultdict(list)
    for edit in edits:
        changes[packet['units'][edit.unit]['source']].append(edit)
    seen = {_IMPORT.casefold()}
    for i, src in enumerate(sources):
        name = src['path']
        parts = name.split('/')
        ext = Path(name).suffix.lower()
        if (ext not in ('.csv', '.erh', '.erb') or ':' in name or '\\' in name
                or any(not p or p.endswith((' ', '.')) or not p.replace('\u3000', ' ').isprintable()
                       or (ntpath.isreserved(p) if hasattr(ntpath, 'isreserved') else PureWindowsPath(p).is_reserved())
                       for p in parts)):
            raise ValueError('Unsafe native source path')
        key = method_path_key(name) if ext == '.erb' else name.casefold()
        if key in seen:
            raise ValueError('Duplicate native source path')
        seen.add(key)
        path = _local(source / name)
        if path.relative_to(source).as_posix() != name:
            raise ValueError('Aliased native source path')
        raw = _read(path)
        if sha256(raw).hexdigest() != src['digest']:
            raise ValueError('Native source digest mismatch')
        for (_, start, stop), old, new in fixes.get(i, ()):
            line = raw[start:stop]
            if ext != '.erb' or line.strip() != old or len(new) > len(old):
                raise ValueError('Counter filter source does not match the approved repair')
            raw = raw[:start] + line.replace(old, new.ljust(len(old))) + raw[stop:]
        if i in changes or i in fixes:
            for edit in sorted(changes[i], key=lambda e: e.offset, reverse=True):
                at = edit.offset
                if ext != '.erb' or not 0 <= at <= len(raw):
                    raise ValueError('Invalid native insertion site')
                raw = raw[:at] + edit.data + raw[at:]
            src['digest'] = sha256(raw).hexdigest()
        dest = root / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        with dest.open('xb') as out:
            out.write(raw)
    with (root / _IMPORT).open('xb') as out:
        out.write(script)
    sources.append(dict(path=_IMPORT, digest=sha256(script).hexdigest(), encoding='utf-8'))
    return changes


def _relocate(packet, changes):
    """Reference positions for comparison only. Never serialize this model as a pack."""
    for unit in packet['units']:
        for site in (unit, *unit['origins'], *unit['placeholders']):
            inserts = changes.get(site['source'])
            if not inserts:
                continue
            spans = [site['header']]
            if site.get('method'):
                spans.append(site['method'])
            for field in ('private', 'ops'):
                spans.extend(o['at'] if isinstance(o, dict) else o for o in site.get(field, ()))
            for span in spans:
                start = span[1]
                for edit in inserts:
                    if start >= edit.offset:
                        span[0] += edit.data.count(b'\n')
                        span[1] += len(edit.data)
                        span[2] += len(edit.data)
    for edit in sorted((e for group in changes.values() for e in group), key=lambda e: -e.pc):
        for op in packet['units'][edit.unit]['ops']:
            if op['kind'] == 'forward' and op['value'] >= edit.pc:
                op['value'] += len(edit.expected)


def _fingerprint(packet):
    # Release the large decoded base before invoking N01. Compare every old operand,
    # including formerly missing targets, routes, variant origins and shared storage.
    h = sha256()
    for value in (*packet.pop('units'), packet):
        h.update(json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode())
    return h.digest()


def _verify(packet, proof, edits, functions, extra):
    def check(ops, expected):
        if [(op['kind'], op['value']) for op in ops] != expected:
            raise ValueError('Rule binding differs from requested native registration')

    units = packet['units']
    source = len(packet['sources']) - 1
    if len(units) > 100000 or [u['name'] for u in units[-len(functions):]] != functions:
        raise ValueError('Unexpected native rule definitions')
    for unit in units[-len(functions):]:
        if unit['source'] != source or unit['method'] or unit['private'] or unit['params'] or unit['origins']:
            raise ValueError('Unexpected native rule declaration')
        check(unit['ops'], extra[unit['name']])
    del units[-len(functions):]
    if 'engineOrder' in packet and packet['engineOrder']['files'].pop() != source:
        raise ValueError('Rule import did not follow the native engine order')
    for edit in sorted(edits, key=lambda e: e.pc):
        ops = units[edit.unit]['ops']
        added = slice(edit.pc, edit.pc + len(edit.expected))
        check(ops[added], edit.expected)
        del ops[added]
    if _fingerprint(packet) != proof:
        raise ValueError('Native baseline, method selection or existing bindings changed')


def compile_rules(source: Path, base: bytes, packages: list[Path],
                  method_source: tuple[str, ...] | None = None, *, counter_filter: bool = False
                  ) -> tuple[bytes, list[dict]]:
    """Compose explicit rules against a launch-checked native pack, never the live tree."""
    try:
        selected = [] if counter_filter and not packages else list(_packages(packages))
        verify_package(base)
        profile = Profile.native_rules()
        original, report = inspect_tree(_local(source), profile=profile, method_source=method_source)
        _require_valid(report)
        if _pack(original) != base:
            raise ValueError('PACK_DIGEST: rule base does not match the selected source')
        packet = _rule_proof(original)
        records, edits, script, functions, extra, fixes = _compose(packet, selected, counter_filter)
        with TemporaryDirectory() as folder:
            root = Path(folder)
            changes = _stage(_local(source), root, packet, edits, script, fixes)
            _relocate(packet, changes)
            proof = _fingerprint(packet)
            del packet
            build, report = inspect_tree(root, profile=profile, method_source=method_source)
            _require_valid(report)
            _verify(_rule_proof(build), proof, edits, functions, extra)
            merged = _pack(build)
        return merged, records
    except (OSError, KeyError, IndexError, TypeError, AttributeError, RecursionError) as exc:
        raise ValueError('Invalid native rule input or baseline') from exc
