"""Incoming kojo only: resolve verified spellings against the native target's cells."""
from __future__ import annotations

from bisect import bisect_right
from collections import Counter, defaultdict
from copy import copy
from dataclasses import replace
from hashlib import sha256
from pathlib import Path
import re

from .compiler import lower
from .symbols import TABLES, Symbols, canonical_key
from .terms import _index_shadowed


# Paired old/new operands where neither spelling in the new table is the old
# translation. Require all four fields; e.g. TALENT 311 was repurposed.
_PAIRED = {
    ('BASE', 10, '情绪'): '情緒',
    ('CFLAG', 1, '既成事实'): '既成事實',
    ('CFLAG', 4, '信赖度'): '信賴度',
    ('TFLAG', 98, '信赖度管理'): '信賴度管理',
    ('TALENT', 6, '无接吻经验'): '無接吻経験',
    ('TALENT', 105, '胸围'): '胸圍',
    ('TALENT', 142, '风骚'): '風騷',
    ('TEQUIP', 13, '振动棒'): '振動棒',
    ('TEQUIP', 45, '继续接吻'): '継続接吻',
    ('TCVAR', 109, '口服避孕药'): '口服避孕薬',
    ('EX', 15, '肛门内精液'): '肛門内精液',
    ('EXP', 27, '接吻经验'): '接吻経験',
    ('ABL', 55, '肛门'): '肛門',
    ('BASE', 12, '愤怒'): '憤怒',
    ('CFLAG', 13, '约会后事件标志'): '约会後イベントフラグ',
    ('CFLAG', 15, '跳蛋插入'): '跳蛋挿入',
    ('CFLAG', 16, '跳蛋A插入'): '跳蛋A挿入',
    ('CFLAG', 33, '居住必要信赖度'): '居住必要信賴度',
    ('CFLAG', 287, '肛门射精'): '肛門射精',
    ('CFLAG', 373, '扮演剧本有'): '扮演口上有',
    ('CFLAG', 374, '破瓜中止剧本有'): '破瓜中止口上有',
    ('CFLAG', 385, '清醒剂'): '清醒劑',
    ('CFLAG', 520, '累计肛门射精'): '累計肛門射精',
    ('CFLAG', 528, '烂醉奸'): '烂酔奸',
    ('CFLAG', 561, '自动喘息'): '自動喘息',
    ('CFLAG', 912, '儿童人数'): '兒童人数',
    ('CSTR', 45, '初吻丧失履历'): '初吻喪失履歴',
    ('CSTR', 47, '肛门处女丧失履历'): '尻穴処女喪失履歴',
    ('EX', 70, '处女丧失记号'): '処女喪失记号',
    ('EXP', 26, '乳交经验'): '乳交経験',
    ('EXP', 51, '百合经验'): '百合経験',
    ('EXP', 77, '约会经验'): '約會経験',
    ('FLAG', 7, '口上文本设定'): '口上文本設定',
    ('FLAG', 560, '祈愿内容'): '祈願内容',
    ('FLAG', 853, '胖次输送'): '胖次輸送',
    ('FLAG', 998, '守矢神签约会的对象'): '守矢神簽约会的对象',
    ('FLAG', 1047, '立绘种类'): '立絵種類',
    ('TALENT', 14, '傲娇'): '傲嬌',
    ('TALENT', 24, '开朗／阴郁'): '開朗／阴郁',
    ('TALENT', 25, '难以越过的底线'): '難以越過的底線',
    ('TALENT', 26, '喜欢引人注目'): '喜歡引人注目',
    ('TALENT', 52, '舌头灵活'): '舌頭靈活',
    ('TALENT', 78, '子宫口性快感'): '子宮口性感',
    ('TALENT', 94, '谜之魅力'): '謎之魅力',
    ('TALENT', 144, '禁断的知识'): '禁断的知識',
    ('TCVAR', 132, '愤怒'): '憤怒',
    ('TCVAR', 139, '催情药'): '催情薬',
    ('TCVAR', 140, '媚药'): '媚薬',
    ('TEQUIP', 3, '上半身裸露状态'): '上半身裸露状態',
    ('TEQUIP', 11, '阴蒂夹'): '陰蒂夾',
    ('TEQUIP', 12, '飞机杯'): '飛機杯',
    ('TEQUIP', 14, '肛用振动棒'): '肛用振動棒',
    ('TEQUIP', 15, '后庭拉珠'): '後庭拉珠',
    ('TEQUIP', 16, '乳头夹'): '乳頭夾',
    ('TEQUIP', 22, '扩张气球'): '拡張氣球',
    ('TEQUIP', 23, '肛门电极'): '肛門電極',
    ('TEQUIP', 26, '媚药'): '媚薬',
    ('TEQUIP', 34, '围裙'): '圍裙',
}


def _read(root: Path, name: str) -> bytes:
    file = root / name
    if file.resolve() != file or file.is_symlink():
        raise ValueError('Linked kojo dependency')
    try:
        return file.read_bytes()
    except FileNotFoundError:
        # Minimal roots may omit public tables. Absence grants no new names.
        return b''


def _columns(new, view):
    # ConstantData loads the primary names first, then Add-only aliases.
    # An ALS file can publish several names for ONE number (not vice versa).
    old = {(bank, d.number): key for (bank, key), d in view.names.items()}
    for bank in sorted(TABLES & view.seen_tables):
        primary = Symbols(native=True, engine_ordered=True)
        path = f'CSV/{bank}.csv'
        raw = _read(new, path)
        if not raw:
            continue
        # Previously excluded banks are conflict evidence only, never grants.
        reject_only = bank in ('TRAIN', 'ITEM')
        primary.table(path, raw, strict=not reject_only)
        aliases = defaultdict(list)
        for row in _read(new, f'CSV/{bank}.als').decode('utf-8-sig').split('\n'):
            line = row.strip(' \t\r')
            if not line or line.startswith(';') and not line.startswith((';!;', ';#;')):
                continue
            fields = line.split(',', 2)
            if len(fields) < 2 or not re.fullmatch(r'[0-9]{1,9}', fields[0].strip()):
                raise ValueError(f'Invalid {bank} alias table')
            aliases[int(fields[0])].append(fields[1].strip())
        counts = Counter(key for group in aliases.values() for key in group)
        slots = {k: d.number for k, d in (primary.names | primary.digit_columns).items()}
        for number, group in aliases.items():
            for key in group:
                if counts[key] == 1:
                    slots.setdefault((bank, key), number)
        # The reference moved this value, but explicitly publishes the old
        # spelling in ALS. Both spellings must use v17's existing storage.
        strength = view.names.get(('FLAG', '催眠強度'))
        if (bank == 'FLAG' and strength and strength.number == 6666
                and slots.get(('FLAG', '催眠强度')) == 9021
                and counts['催眠強度'] == 1 and '催眠強度' in aliases[9021]
                and slots.get(('FLAG', '催眠強度')) == 9021
                and not _index_shadowed('催眠强度', view)):
            slots['FLAG', '催眠強度'] = slots['FLAG', '催眠强度'] = strength.number
            view.names.setdefault(('FLAG', '催眠强度'), strength)
        # A matching spelling alone does not prove that a moved cell kept its
        # meaning. Drop only contradictory bindings, before considering grants.
        for k, number in slots.items():
            for table in (view.names, view.digit_columns):
                if k in table and table[k].number != number:
                    del table[k]
        if reject_only:
            continue
        for (_, key), d in primary.names.items():
            label = old.get((bank, d.number))
            target = view.names.get((bank, label))
            if target is None or target.number != d.number:
                continue
            group = {a for a in aliases[d.number] if counts[a] == 1 and (bank, a) not in primary.names}
            if label != key and label not in group and label != _PAIRED.get((bank, d.number, key)):
                continue
            # Preserve existing names, including variable/macro ownership. The
            # ordinary slot parser still checks private names, axes and types.
            for name in group | {key}:
                # A full-width slash belongs to one CSV identifier, not division.
                if (not name.isascii() and re.fullmatch(r'[^\W\d]\w*(?:／[^\W\d]\w*)?', name)
                        and (bank, name) not in view.names and not _index_shadowed(canonical_key(name), view)):
                    view.names[bank, name] = target


def _characters(old, new, view):
    # The new table also contains items with the same numbers as characters.
    # Only explicit decimal rows with matching character identities qualify.
    entries = defaultdict(list)
    for line in _read(new, 'CSV/_Rename.csv').decode('utf-8-sig').split('\n'):
        line = line.removesuffix('\r')
        if not line or line.startswith(';'):
            continue
        if line.count(',') != 1 or any(c in line for c in '\\[]\0\r'):
            return
        value, key = map(str.strip, line.split(','))
        if not key or not re.fullmatch(r'0|[1-9][0-9]{0,9}', value):
            return
        entries[key].append(value)
    # A published Japanese filename stem is also an explicit rename, but
    # only if both actual records have that stem and the same character ID.
    for number, stem, before, after in (
            ('1', '霊夢', '霊夢', '灵梦'), ('3', 'カナ', '喀娜', 'カナ'),
            ('5', 'サニー', '桑尼', 'サニー'), ('6', 'ルナ', '露娜', 'ルナ'),
            ('7', 'スター', '斯塔', 'スター'), ('14', 'チルノ', '琪露諾', 'チルノ'),
            ('17', 'アリス', '愛麗絲', 'アリス'), ('20', 'リリカ', '莉莉喀', 'リリカ'),
            ('21', 'メルラン', '梅露蘭', 'メルラン'), ('23', '妖夢', '妖夢', '妖梦'),
            ('25', '藍', '藍', '蓝'), ('33', '諏訪子', '諏訪子', '诹访子'),
            ('39', 'ナズーリン', '納茲琳', 'ナズーリン'), ('42', 'はたて', '極', 'はたて'),
            ('51', 'にとり', '荷取', 'にとり'), ('52', '鈴仙', '鈴仙', '铃仙'),
            ('60', 'パルスィ', '帕露西', 'パルスィ'), ('70', '小鈴', '小鈴', '小铃'),
            ('93', 'わかさぎ姫', '若鷺姫', 'わかさぎ姫'), ('99', '豊姫', '豊姫', '丰姬'),
            ('111', 'クラウンピース', '克勞恩皮絲', '克劳恩皮丝'), ('140', '龍', '龍', '龙'),
            ('151', 'ユウゲンマガン', 'マガン', '幽幻魔眼')):
        if (view.numeric_renames.get(before) != number or entries[after] != [number]
                or after in view._rename_names or after in view.numeric_renames):
            continue
        path = f'CSV/Chara/Chara{number} {stem}.csv'
        pair = Symbols(native=True, engine_ordered=True)
        for root in (old, new):
            if raw := _read(root, path):
                pair.table(path, raw, strict=True)
        if len(pair._characters) == 2 and all(
                alias == stem and n == number and full and call
                and (key in (full, call) or key == after == stem)
                for (alias, n, full, call), key in zip(pair._characters, (before, after), strict=True)):
            view.numeric_renames[after] = number


def _header(new):
    scope = Symbols(native=True, engine_ordered=True)
    path = 'ERB/DIM.ERH'
    scope.header(path, _read(new, path))
    return scope


def prepare(old: Path, new: Path, symbols: Symbols) -> Symbols:
    """Once per candidate, never as the writer/binder or base symbol table."""
    view = replace(symbols, kojo_base=False, names=symbols.names.copy(),
                   digit_columns=symbols.digit_columns.copy(),
                   numeric_renames=copy(symbols.numeric_renames), constants=symbols.constants.copy(),
                   constant_keys=symbols.constant_keys.copy(), reserved=symbols.reserved.copy())
    if not (view.native and view.engine_ordered and view.headers_known):
        return view
    _columns(new, view)
    if view.macro_names is None:
        return view
    _characters(old, new, view)
    header = _header(new)
    for key, original, value in (
            ('妖精的大树', '妖精的大樹', 50), ('倒垂的柳树下', '倒垂的柳樹下', 120),
            ('广场', '広場', 210), ('商业街', '商家町', 220), ('吞屋小道', '呑屋小道', 230),
            ('大众浴场', '大衆浴場', 250), ('情侣酒店', '情人用宿屋', 260), ('长屋街', '長屋街', 270),
            ('雾之湖', '霧之湖', 310), ('永远亭', '永遠亭', 450), ('太阳花田', '太陽花田', 470),
            ('永远亭的内院', '永遠亭的内院', 480), ('古木的大树', '古木的大樹', 530),
            ('雾雨魔法店', '霧雨魔法店', 540), ('山麓树海', '山麓樹海', 710),
            ('玄武之泽', '玄武之澤', 720), ('情人旅馆', '情人旅館', 950)):
        if (view.constant(original) == header.constant(key) == value and not _index_shadowed(key, view)):
            view.constants[key] = view.constants[original]
            view.constant_keys[key] = key
            view.reserved.add(key)
    return view


_GUARD = re.compile(rb'[ \t]*(?:IF|ELSEIF)[ \t]+ARGS[ \t]*==[ \t]*(OPR_\S+?)[ \t]*\r?')


def prepare_guards(new: Path, symbols: Symbols):
    """Fold only the two published argument guards; retain every byte offset."""
    header = _header(new)
    literals = {}
    for key, value in (('OPR_幼儿期', '幼児期'), ('OPR_幼年期', '幼少期')):
        if (symbols.native and symbols.engine_ordered and not _index_shadowed(key, symbols)
                and header.text_constant(key) == value):
            literals[key.encode()] = f'"{value}"'.encode().ljust(len(key.encode()))

    def adapt(raw: bytes) -> bytes:
        if not literals or b'OPR_' not in raw:
            return raw
        lines = raw.split(b'\n')
        enabled = False
        for i, line in enumerate(lines):
            code = line.removeprefix(b'\xef\xbb\xbf').lstrip(b' \t')
            if code.startswith(b'@'):
                enabled = bool(re.fullmatch(rb'@M_KOJO_\S+_CHILD_RAISING_\w+\(ARGS,ARG,ARG:1\)[ \t]*\r?', code))
            elif code.startswith((b'#', b'{', b'[', b';!;', b';#;')):
                enabled = False
            elif enabled and (m := _GUARD.fullmatch(line)) and m[1] in literals:
                lines[i] = line[:m.start(1)] + literals[m[1]] + line[m.end(1):]
        return b'\n'.join(lines)
    return adapt


# These are complete, reviewed headers, not per-event decisions. New book
# cells may only name a free column in the two documented kojo ranges.
_PERSONAL = 'ERB/口上・メッセージ関連/個人口上/'
_BOOKS = {
    '017 Alice [アリス]/アリス': ('追加ファイル/M_KOJO_K17_追加ライブラリ.ERH',
                              '2cdbb8c81ba772d8fbd23f3fc75964c7e1a91b6f346823b58958156061f1fc55'),
    '027 Wriggle [リグル]/リグル': ('Lib/K27C_リグル用DIM.ERH',
                               '0afe337307cecbf4052864a593f62ff747e6bd7409f2efa44ae01e4236014a75'),
    '060 Parsee [パルスィ]/Parsee': ('K60_2C_PARSEEDIM.ERH',
                               '9350d8402520c4fcf5f76ff44e9150a3ff35a125d780a02a5499e1a7167ba04f'),
    '151 YuugenMagan [ユウゲンマガン]/YuugenMagan': ('K151C_YUUGENMAGANDIM.ERH',
                               '2b37fa0953453e8b718106e9f119f82450445963931fcbc03cbf29f9516e6180'),
}


def _book_columns(old, new, symbols, original):
    occupied = {(bank, d.number) for view in (original, symbols)
                for table in (view.names, view.digit_columns) for (bank, _), d in table.items()}
    for book, (file, digest) in _BOOKS.items():
        folder = _PERSONAL + book
        path = folder + '/' + file
        raw = _read(new, path)
        if sha256(raw).hexdigest() != digest:
            continue
        header = Symbols(native=True, engine_ordered=True)
        if book.startswith('017 '):
            # The two versions each have 147 scalars. Pair by declaration
            # line AND value only within this exact reviewed translation.
            prior = _PERSONAL + '【17】アリス/' + file
            before = _read(old, prior)
            if sha256(before).hexdigest() != '3c9b425d04e633819675a9ed2656654cc32c62ce307cc93da9d9c1261b4e6a48':
                continue
            target = Symbols(native=True, engine_ordered=True)
            target.header(prior, before)
            header.header(path, raw)
            previous = {v.line: k for k, v in target.constants.items()}
            for key, d in header.constants.items():
                label = previous.get(d.line)
                if (key.startswith('K17C_') and label and key != label
                        and target.constant(label) == symbols.constant(label) == d.number):
                    yield folder, None, key, symbols.constants[label]
            continue
        # In particular, K60's SAVEDATA variables are not imports. The
        # projection retains declaration lines and never executes an ERH.
        header.header(path, b'\n'.join(line.partition(b';')[0] if line.startswith(b'#DIM CONST K') else b''
                                       for line in raw.removeprefix(b'\xef\xbb\xbf').split(b'\n')))
        for key, d in header.constants.items():
            bank = 'TCVAR' if '_TCVAR_' in key else 'CFLAG'
            allowed = range(350, 400) if bank == 'TCVAR' else range(1000, 2000)
            if (d.number in allowed and d.number < symbols.sum_sizes.get(bank, 0)
                    and (bank, d.number) not in occupied and (bank, key) not in symbols.names):
                yield folder, bank, key, d


# ALCOHOL_FACE returns different strings, not the integer 酒気_* codes.
# Match the exact v17 method and the reference method + threshold helper.
def _face_tags(old, new, symbols, header):
    if ('alcohol_face' not in symbols.text_methods or ('BASE', '酒気') not in symbols.names
            or symbols.names['BASE', '酒気'].number != 15):
        return {}
    for root, hashes in ((old, ['f7746d6113cfc070547228fd52311457d5da863a9f080a73508b58a8ad32c858']),
                         (new, ['24412ab749c63c4f962a43a8fec75e9ec76c72f0a9a9ae67ab95e5ec38f29dad',
                                'f054a880463a3c3984a22034b26ff48f40512c1513d3aead5ea9cd361b191b95'])):
        blocks = re.finditer(rb'(?ims)^@(?:IS_DRUNK|ALCOHOL_FACE)\b.*?(?=^@|\Z)', _read(root, 'ERB/COMMON.ERB'))
        if [sha256(m.group()).hexdigest() for m in blocks] != hashes:
            return {}
    tags = Symbols(native=True, engine_ordered=True)
    path = 'ERB/Headers/ALCOHOL_TAGS.ERH'
    tags.header(path, _read(new, path))
    return {'ALCOHOL_' + key: old_text for i, (key, label, old_text) in enumerate((
        ('清醒', '素面', '　清醒　'), ('微醺', 'ほろ酔い', '微醺'), ('醉酒', '酔いどれ', '酔酒'),
        ('不省人事', 'ぐでぐで', '不省人事')))
        if header.constant('酒気_' + label) == i and tags.text_constant('ALCOHOL_' + key) == key}


# Literal substitution is limited to bare operands in code. In particular,
# text emitted by PRINT/DATA and strings containing those names are not code.
_COMPARE = re.compile(r'(?P<lhs>\bALCOHOL_FACE\((?:\w+|\[\[\w+\]\])\)[ \t]*)?'
                      r'(?P<op>==|!=)[ \t]*(?P<tag>(?:OPR|ALCOHOL)_\w+)(?=[ \t]*(?:\)|&&|\|\||$))')
_SCENE = re.compile(r'[ \t]*CASE[ \t]+(OPR_\w+)[ \t]*')
_COMMISSION = re.compile(r'[ \t]*(?:SELECTCASE[ \t]+STR_DATA_IRAI\(\w+,[ \t]*(OPR_委托名),[ \t]*\w+\)'
                         r'|IRAI_NAME[ \t]*=[ \t]*%STR_DATA_IRAI\(\w+,[ \t]*(OPR_委托名),[ \t]*\w+\)%)[ \t]*')


def _project_tags(raw, literals, symbols):
    if not literals or b'OPR_' not in raw and b'ALCOHOL_' not in raw:
        return raw, (), ()
    lines = raw.split(b'\n')
    active = False
    ends, shifts = [], [0]
    offset = 0
    for i, line in enumerate(lines):
        code, sep, comment = line.partition(b';')
        head = code.removeprefix(b'\xef\xbb\xbf').lstrip(b' \t')
        if head.startswith(b'@'):
            active = not re.search(rb'(?:OPR_|ALCOHOL_|\[\[)', head, re.I)
        elif (head.startswith((b'{', b'[')) or line.lstrip(b' \t').startswith((b';!;', b';#;'))
              or head.startswith(b'#') and re.search(rb'(?:OPR_|ALCOHOL_|\[\[)', head, re.I)):
            active = False
        elif active and (b'OPR_' in code or b'ALCOHOL_' in code) and not re.search(rb'["@{}\\]', code):
            text = code.removesuffix(b'\r').decode('utf-8')
            matches = []
            if m := _SCENE.fullmatch(text) or _COMMISSION.fullmatch(text):
                matches.append(m.span(m.lastindex))
            elif re.match(r'[ \t]*(?:IF|ELSEIF|SIF)[ \t]', text):
                for m in _COMPARE.finditer(text):
                    if m['tag'].startswith('OPR_') or m['lhs'] and 'alcohol_face' in symbols.text_methods:
                        matches.append(m.span('tag'))
            for start, stop in reversed(matches):
                tag = text[start:stop]
                if tag in literals and not _index_shadowed(canonical_key(tag), symbols):
                    text = text[:start] + '"' + literals[tag] + '"' + text[stop:]
            if matches:
                changed = text.encode() + (b'\r' if code.endswith(b'\r') else b'') + sep + comment
                lines[i] = changed
                if len(changed) != len(line):
                    ends.append(offset + len(changed.removesuffix(b'\r')))
                    shifts.append(shifts[-1] + len(changed) - len(line))
        offset += len(lines[i]) + 1
    return b'\n'.join(lines), ends, shifts


def _original_spans(units, ends, shifts):
    # The compiler records whole physical lines (or their unions). A long
    # literal such as すけこまし must not shift any following source location.
    def pos(n):
        return n - shifts[bisect_right(ends, n)]

    def span(at):
        return at._replace(start=pos(at.start), stop=pos(at.stop))

    def restore(items):
        return tuple(item._replace(at=span(item.at)) for item in items)

    return tuple(replace(u, header=span(u.header), method=span(u.method) if u.method else None,
                         ops=restore(u.ops), private=restore(u.private), issues=restore(u.issues),
                         prefix_calls=restore(u.prefix_calls)) for u in units)


def prepare_lower(old: Path, new: Path, scope: Symbols, package, *, original=None):
    """Incoming only. Return ordinary unlinked units with original byte spans."""
    books = defaultdict(list)
    literals = {}
    if (scope.native and scope.engine_ordered and scope.headers_known and scope.macro_names is not None
            and not scope.kojo_base and not package.opaque):
        header = _header(new)
        for key in header.shared:
            if (key.startswith('OPR_') and (value := header.text_constant(key))
                    and re.fullmatch(r'\w+', value)):
                literals[key] = value
        literals.update(_face_tags(old, new, scope, header))
        literals = {k: v for k, v in literals.items()
                    if not package.declarations[canonical_key(k)] and not package.labels[k.casefold()]}
        for folder, bank, key, d in _book_columns(old, new, scope, original or scope):
            if not package.declarations[canonical_key(key)] and not package.labels[key.casefold()]:
                books[folder].append((bank, key, d))

    def project(raw: bytes, *, folder: str, aliases, symbols: Symbols):
        if books and (rows := books.get('/'.join(folder.split('/')[:5]))):
            symbols = replace(symbols, names=symbols.names.copy(), constants=symbols.constants.copy(),
                              constant_keys=symbols.constant_keys.copy(), reserved=symbols.reserved.copy())
            for bank, key, d in rows:
                folded = canonical_key(key)
                if _index_shadowed(folded, symbols):
                    continue
                if bank is None:
                    symbols.constants[key] = d
                    symbols.constant_keys[folded] = key
                    symbols.reserved.add(folded)
                else:
                    symbols.names[bank, key] = d
        view, ends, shifts = _project_tags(raw, literals, symbols)
        units = lower(view, author=False, aliases=aliases, symbols=symbols)
        return _original_spans(units, ends, shifts) if ends else units
    return project
