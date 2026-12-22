"""Rin, private 4.981 overlay. Never use the augmented tables for v17 approval."""
from copy import copy
from dataclasses import replace
from hashlib import sha256
from pathlib import Path
import re

from . import launch
from .batch import Source
from .compiler import lower
from .kojo_calls import _book
from .kojo_indices import _read
from .kojo_slots import registration_bytes
from .terms import Invalid


BOOK = (160, '麟', ('160 Rin [麟]', '麟'))
EVENTS = 'ERB/口上・メッセージ関連/個人口上/160 Rin [麟]/麟/M_KOJO_K160_events.ERB'
REG = 'm_kojo_k160'
HOOKS = frozenset(('m_kojo_flagsetting_k160', 'm_kojo_color_k160'))
ENTRY = 'm_kojo_encounter_k160'
TABLE = 'CSV/Chara/Chara160 麟.csv'
DATA = 'ERB/キャラデータ/Chara_data_160_麟.ERB'
AREA = 'ERB/MOVEMENTS/物件関連/02人間の里/'
ORDER = 'ERB/COMMON.ERB'
MOVE = AREA + 'MOVEMENT_CAN_MOVE_02.ERB'
SKIP = AREA + 'SKIP_MOVE_02.ERB'
ROOM = AREA + 'ROOMSETTING_2.ERB'
MAP = AREA + 'MAP_02.ERB'
LEGACY = {ORDER: 'charasort_ex', MOVE: 'can_move_2', SKIP: 'skip_move_2', ROOM: 'roomsetting_2', MAP: 'map_sato_2'}
_ROLE = ('charamove_data_160', 'exist_角色データ160', '角色データ160')


def _locked(raw, digest):
    if sha256(raw).hexdigest() != digest:
        raise Invalid('character-source-changed')
    return raw


def _columns(raw):
    result = {}
    for line in raw.decode('utf-8-sig').splitlines():
        row = line.partition(';')[0].split(',')
        if len(row) >= 2 and row[0].strip().isdecimal() and (key := row[1].strip()):
            result.setdefault(key, set()).add(int(row[0]))
    return result


# Only the reviewed spelling changes. A matching number alone is not a grant.
_NAMES = {'情绪': '情緒', '愤怒': '憤怒', 'キス未経験': '無接吻経験', '胸围': '胸圍',
          '开朗／阴郁': '開朗／阴郁', '谜之魅力': '謎之魅力', '一線越えない': '難以越過的底線',
          '釣りLv': '釣魚Lv', 'よく行く地域': '經常去的地方', '工作情报': '工作情報'}


def _character(base, new):
    raw = _locked(_read(new, TABLE), 'f6409d7aa4ec1547e99bc4380edc0d1290c2dd69c28927a2dc62c557f5236dfc')
    columns = {}
    for kind, bank in (('基礎', 'Base'), ('能力', 'Abl'), ('素質', 'Talent'), ('フラグ', 'CFLAG'), ('CSTR', 'CSTR')):
        old_names = _columns(base[bank + '.csv'])
        current = _columns(_read(new, f'CSV/{bank}.csv'))
        aliases = _columns(_read(new, f'CSV/{bank}.als'))
        columns[kind] = old_names, current, aliases
    lines = raw.decode('utf-8-sig').splitlines(keepends=True)
    for i, line in enumerate(lines):
        kind, _, rest = line.partition(',')
        if kind not in columns:
            continue  # Locked identity, comments and numeric RELATION rows.
        key, tail = rest.split(',', 1)
        if kind == 'CSTR' and key == '10':
            continue
        old_names, current, aliases = columns[kind]
        dest = _NAMES.get(key, key)
        ids = current.get(key, aliases.get(key, set()))
        if len(ids) != 1 or old_names.get(dest) != ids:
            raise Invalid('character-column:' + key)
        lines[i] = f'{kind},{dest},{tail}'
    return ''.join(lines).encode('utf-8-sig')


def _overlay(base, new):
    # ADD_ALL_CHARACTERS passes LOCAL as both NO and live index. A gap, duplicate
    # or another Chara file (even outside Chara/) breaks that invariant.
    numbers = []
    for path, raw in base.items():
        if not path.casefold().startswith(('chara/', 'chara')):
            continue
        match = re.fullmatch(r'Chara/Chara(\d+)(?:[ _].+)?\.csv', path, re.I)
        ids = re.findall(r'(?m)^\s*番号\s*,\s*(\d+)\b', raw.decode('utf-8-sig'))
        if not match or ids != [match[1]]:
            raise Invalid('character-slot-collision')
        numbers.append(int(ids[0]))
    if sorted(numbers) != list(range(160)):
        raise Invalid('character-number-gap')
    for path, name in (('Chara158 先代.csv', '先代'), ('Chara159 行きずり.csv', '路人子')):
        if re.findall(r'(?m)^呼び名,([^,]+),', base['Chara/' + path].decode('utf-8-sig')) != [name]:
            raise Invalid('character-neighbor')
    rename = _locked(base['_Rename.csv'], 'f8948af78e70d2426ebdbbe51443cfc62daf5d70e34878cc69ca48ba9adb54f8')
    strings = _locked(base['Str.csv'], '6487d32634ed467462217a66a044d8902c20bbce94adff1a18dce96495856463')
    names = _columns(_read(new, 'CSV/_Rename.csv'))
    room, = (s for s in _read(new, 'CSV/Str.csv').decode('utf-8-sig').splitlines() if s.startswith('8242,'))
    if names.get('麟') != {160} or room != '8242,麟的房间':
        raise Invalid('character-rename-or-room')
    return {TABLE: _character(base, new), 'CSV/_Rename.csv': rename + '\r\n160 , 麟\r\n'.encode(),
            'CSV/Str.csv': strings + ('\r\n' + room + '\r\n').encode()}


def payload(old: Path, new: Path) -> dict[str, bytes]:
    """Only added/extended tables, keyed by the exact manifest path."""
    return _overlay(launch._tables(old.resolve(strict=True) / 'CSV'), new.resolve(strict=True))


def tables(old: Path, new: Path, out: Path) -> Path:
    """Create a fresh CSV-only --game directory; never update an existing tree."""
    old, new, out = old.resolve(strict=True), new.resolve(strict=True), out.resolve()
    if out.is_relative_to(old) or out.is_relative_to(new):
        raise ValueError('Isolated table destination required')
    base = launch._tables(old / 'CSV')
    base.update({k.removeprefix('CSV/'): v for k, v in _overlay(base, new).items()})
    out.mkdir(parents=True, exist_ok=False)
    (out / 'CSV/Chara').mkdir(parents=True)
    for path, raw in base.items():
        with (out / 'CSV' / path).open('xb') as target:
            target.write(raw)
    return out


def prepare(old, new, rows, old_roles, new_roles, package, symbols, read_new):
    book = [r for r in rows if r['actor'] == 160]
    if not book:
        return {}
    if (160 in old_roles or new_roles.get(160) != '麟' or symbols.constant('人物数量上限') != 200
            or '麟' in symbols._rename_names or package.opaque
            or any(_book(r) != BOOK or r['book_type'] != '实装候选' or r['status'] != 'added' for r in book)
            or any(re.fullmatch(r'm_kojo_k160(?:_\d+)?', k) and v for k, v in package.labels.items())):
        raise Invalid('character-identity')
    raw = _locked(read_new(EVENTS), 'f1af3799ab703ae8bea28cc5d3ad890b26e5c9df59f7c8c11088b197534539ca')
    for key in HOOKS | {REG, ENTRY}:
        row, = (r for r in book if r['name'].casefold() == key)
        kind = 'resolver' if key == REG else 'event' if key == ENTRY else 'auxiliary'
        if (row['path'] != EVENTS or row['kind'] != kind or row['conflict'] or package.labels[key]
                or package.declarations[key.upper()] or key.upper() in symbols.builtins):
            raise Invalid('character-registration')
        registration_bytes(row, raw)
    if sum(r['kind'] == 'resolver' for r in book) != 1:
        raise Invalid('character-multiple-selectors')
    return payload(old, new)


def local_symbols(view):
    aliases = copy(view.numeric_renames)
    if '麟' in aliases:
        raise Invalid('character-rename-conflict')
    aliases['麟'] = '160'
    return replace(view, numeric_renames=aliases)


_KEYS = {'称呼': '稱呼', '今日のパジャマ': '今天的睡衣', '普段着_靴': '便装：靴', '普段着_靴下': '便装：襪子',
         '普段着_スカート': '便装：裙子', '普段着_上半身上着２': '便装：上身衣服２', '普段着_その他１': '便装：其他１',
         '固有下着形容詞': '固有内衣形容詞', '固有下半身下着名': '固有下半身内衣名', '固有上半身下着': '固有上半身内衣',
         '固有上半身下着名': '固有上半身内衣名', '固有下着着用条件': '固有内衣着用条件', '固有下着透ける_前': '固有内衣半透明(前)',
         '固有下着透ける_後': '固有内衣半透明(後)', '固有下着生地厚さ': '固有内衣布料厚度', '料理_喜欢的味道': '料理：喜欢的味道',
         '料理_讨厌的味道': '料理：讨厌的味道', '料理_助手效果': '料理：助手効果', '感性_喜欢': '感性：好き', '感性_讨厌': '感性：嫌い'}


def role_source(new):
    """Project the three real movement/existence/OBJ definitions, not a stub."""
    raw = _locked(_read(new, DATA), 'fbba4ba83cddbe63ce668ef5c856975f68c3106111c1df742d3eb7ee93f3668f')
    text = raw.decode('utf-8-sig').split('@SPECIAL_MENU_160', 1)[0]
    # Room numbers (P...) and regional encounter IDs are distinct namespaces.
    constants = {}
    for path in ('ERB/DIM.ERH', 'ERB/MOVEMENTS/物件関連/PLACE_ERH.ERH'):
        constants.update(re.findall(r'(?m)^#DIM CONST\s+(\w+)\s*=\s*(\d+)\b', _read(new, path).decode('utf-8-sig')))
    def places(m):
        return m[1] + ', '.join(constants[s.strip()] for s in m[2].split(','))
    text = re.sub(r'(?m)^(\t{3}CASE )([^\r\n]+)', places, text)
    text = text.replace('キャラデータ160', '角色データ160').replace('【睡衣】襦袢', '睡衣（襦袢）套')
    text = re.sub(r'OBJKEY_(\w+)', lambda m: '"' + _KEYS[m[1]] + '"', text)
    # Same IDs in v17: 靴1, 襪子1, 裙子6, 上身衣服_はだけ可能1, 其他衣装24.
    aliases = _columns(_read(new, 'CSV/_Rename.csv'))
    expected = {'麟': 160, '靴_鞋子': 1, '靴下_袜子': 1, 'スカート_无袖连衣裙': 6,
                '上半身上着_はだけ可能_女式衬衫': 1, 'その他衣装_丝带': 24}
    if any(aliases.get(k) != {v} for k, v in expected.items()):
        raise Invalid('character-equipment')
    text = re.sub(r'\[\[(\w+)\]\]', lambda m: str(expected[m[1]]), text)
    tags = dict(re.findall(r'(?m)^#DIMS CONST (TASTE_\w+)\s*=\s*("[^"]*")',
                           _read(new, 'ERB/Headers/TASTE_TAGS.ERH').decode('utf-8-sig')))
    return re.sub(r'TASTE_\w+', lambda m: tags[m[0]], text).encode('utf-8-sig')


def project(path, raw, new):
    """Extend the existing v17 list and 214↔242 edge only in the candidate."""
    def swap(old, replacement, count=1):
        nonlocal raw
        if raw.count(old.encode()) != count:
            raise Invalid('character-path-drift:' + path)
        raw = raw.replace(old.encode(), replacement.encode())
    if path == ORDER:
        if re.search(rb'(?im)^\s*RESULT:302\s*=', raw):
            raise Invalid('character-order-occupied')
        swap('RESULT:301 = [[先代]]', 'RESULT:301 = [[先代]]\r\nRESULT:302 = 160')
    elif path == MOVE:
        swap('P241空的部屋, P236公用廁所', 'P241空的部屋, 242, P236公用廁所', 2)
    elif path == SKIP:
        swap('P241空的部屋', 'P241空的部屋, 242', 2)
    elif path == ROOM:
        swap(', P241空的部屋', ', P241空的部屋, 242')
    elif path == MAP:
        # New longhouse plan without the unrelated, unavailable room 243.
        reference = _locked(_read(new, MAP), 'c8125c1a01439bb42d91cc0921054ced37c575a37af0e017b7b1d15f70bc3db8')
        def lines(data):
            return data.decode('utf-8-sig').split('@MAP_SATO_2(AA)', 1)[1].splitlines()[3:12]
        for before, after in zip(lines(raw), lines(reference), strict=True):
            swap(before, after.replace('　43　', '　　　'))
    else:
        raise Invalid('character-unexpected-script')
    return raw


def _source(path, raw):
    return Source(path, sha256(raw).hexdigest(), 'utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8')


def role_symbols(symbols, raw):
    # #FUNCTION needs a declaration at parse time. The binder still needs
    # the complete method body, its unique typed label and every dependency.
    from .kojo_calls import helper_symbols
    method = raw[raw.index(('@' + _ROLE[-1] + '(').encode()):]
    return helper_symbols(symbols, [(_ROLE[-1], method)])


def install(build, package, sources, new, provenance):
    """Post-approval, pre-bind: lower with the original writer, no new shared state."""
    files = build.files.copy()
    manifest = list(build.manifest)
    positions = {s.path: i for i, s in enumerate(manifest)}
    def parse(raw, symbols):
        group = lower(raw, author=False, aliases=dict(build.profile.aliases), symbols=symbols)
        errors = [(u.name, i.at.line, i.code) for u in group for i in u.issues]
        if errors:
            raise ValueError(f'Character lowering: {errors[:4]}')
        return group
    for path, label in LEGACY.items():
        raw = project(path, sources[path], new)
        group = parse(raw, build.symbols)
        if package.labels[label] != 1 or [u.name for u in group] != [u.name for u in files[path]]:
            raise Invalid('character-public-interface')
        sources[path], files[path] = raw, group
        manifest[positions[path]] = _source(path, raw)
    name = 'zz-kojo-delta/99999.erb'
    raw = role_source(new)
    group = parse(raw, role_symbols(build.symbols, raw))
    if (name <= manifest[-1].path or tuple(u.name for u in group) != _ROLE
            or any(package.labels[k] or package.declarations[k.upper()] for k in _ROLE)
            or not group[-1].method or group[-1].returns == 'str'):
        raise Invalid('character-support-collision')
    package.labels.update(_ROLE)
    package.integer.add(_ROLE[-1])
    sources[name], files[name], provenance[name] = raw, group, DATA
    return replace(build, manifest=(*manifest, _source(name, raw)), files=files,
                   engine_order=(*build.engine_order, name))


def attach(build, changes):
    """After v17 layout/order checks, reindex source coordinates, never storage."""
    index = {s.path: s for s in build.manifest}
    if TABLE in index or set(changes) != {TABLE, 'CSV/_Rename.csv', 'CSV/Str.csv'}:
        raise Invalid('character-manifest')
    for path, raw in changes.items():
        if path != TABLE and sha256(raw.rsplit(b'\r\n', 2)[0]).hexdigest() != index[path].digest:
            raise Invalid('character-table-preimage')
        index[path] = _source(path, raw)
    manifest = tuple(index[path] for path in sorted(index))
    ids = {s.path: i for i, s in enumerate(manifest)}
    shared = {k: replace(d, source=ids[build.manifest[d.source].path]) for k, d in build.symbols.shared.items()}
    return replace(build, manifest=manifest, symbols=replace(build.symbols, shared=shared))


def verify(build, session, routed, chains):
    required = HOOKS | {REG, ENTRY}
    if (not required <= session.selected & routed & chains
            or any(session.owners.get(k) != REG for k in required)):
        raise Invalid('character-unbound-entry')
    registration, = (u for group in build.files.values() for u in group if u.name == 'kojo_multiple')
    if not any(name == REG and steps is not None for op in registration.ops for name, steps in op.routes or ()):
        raise Invalid('character-unbound-selector')
