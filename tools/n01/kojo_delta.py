"""Read-only, lexical kojo comparison. Only identities, spans, counts and hashes leave the scanner."""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
import re
import unicodedata
from collections import Counter, defaultdict
from dataclasses import dataclass, field
from pathlib import Path

from .terms import strip_comment

BASE = Path('ERB/口上・メッセージ関連')
PERSONAL = '個人口上'
HEAD = re.compile(r'^[ \t]*@([^\s(,;@"\\]+)')
SLOT = re.compile(r'M_KOJO_K(\d+)(?:_(\d+))?$', re.I)
QUALIFIED = re.compile(r'^(M_KOJO|KOJO)_(.+)_K(\d+)(?=_|$)', re.I)
ANCHOR = re.compile(r'(?:(.+?)_)?(?:FLAGSETTING|COLOR|UPDATE|ENCOUNTER|SPEVENT|EVENT|MESSAGE_(?:S?COM|COUNTER))$')
EVENT = re.compile(r'(?:MESSAGE|EVENT|SPEVENT|ENCOUNTER|COUNTER|COM|SCOM|NTR|PREGNANCY|BIRTH|AFTERTRAIN|BEFORETRAIN|DAILY|REQUEST|MARK|ORGASM)(?:_|$)')
OUTPUT = re.compile(r'(PRINT[A-Z0-9_]*|HTML_PRINT|DATAFORM|DATA|DRAWLINEFORM)(?:[ \t]|$)', re.I)
CALL = re.compile(r'(?:TRY)?(?:CALL|JUMP)F?\s+([^\s,;(]+)', re.I)
TOKEN = re.compile(r'@?"(?:\\.|[^"\\])*"|\w+|[^\s]')
TEMPLATE = re.compile(r'雛形|テンプレ|模板|TEMPLATE|_K(?:X+|\d*\[\])(?:_|\.|$)', re.I)


def digest(lines):
    return hashlib.sha256('\n'.join(lines).encode()).hexdigest()


def logic(line):
    # Keep quoted and interpolated text intact. Never lex PRINT through the comment parser.
    s = strip_comment(line).strip(' \t')
    if r'\@' in s or '@"' in s:
        return s
    return ' '.join(TOKEN.findall(s))


def scan(text, path, actor, author):
    """Yield physical 1-based, inclusive spans; disabled labels cannot split a function."""
    lines = text.replace('\r\n', '\n').replace('\r', '\n').split('\n')
    if lines[-1] == '':
        lines.pop()
    start = skip = 0
    code, output, calls, hints = [], [], set(), set()
    declarations = []

    def finish(end):
        return dict(path=path, line=start, end=end, name=name, actor=actor, author=author,
                    raw_hash=digest(lines[start - 1:end]), logic_hash=digest(code),
                    text_hash=digest(output), direct=any(x.strip() for x in output),
                    _calls=calls, _hints=hints)

    for i, raw in enumerate(lines, 1):
        line = raw.lstrip(' \t')
        if not line or line.startswith(';'):
            continue
        if line.startswith('['):
            marker = strip_comment(line).rstrip().upper()
            if marker == '[SKIPSTART]':
                skip += 1
                continue
            if marker == '[SKIPEND]':
                skip = max(0, skip - 1)
                continue
        if skip:
            continue
        head = HEAD.match(line)
        if head:
            if start:
                yield finish(i - 1)
            start, name = i, head[1]
            code, output, calls, hints = [logic(line[head.end():])], [], set(), set()
            continue
        if not start:
            if path.lower().endswith('.erh'):
                declarations.append(logic(line))
            continue
        out = OUTPUT.match(line)
        if out and not out[1].upper().startswith(('PRINTDATA', 'PRINT_RECT', 'PRINT_SPACE', 'PRINT_IMG')):
            code.append(out[1].upper())
            output.append(line[out.end():])
            continue
        code.append(logic(line))
        if call := CALL.match(line):
            calls.add(call[1].upper())
        if SLOT.fullmatch(name):
            hint = re.fullmatch(r'RESULTS(?::0)?\s*\'?=\s*"?_([\w.-]+)"?\s*', strip_comment(line), re.I)
            if hint:
                hints.add(hint[1].upper().rstrip('_'))
    if start:
        yield finish(len(lines))
    if declarations:
        yield {'declarations': digest(declarations)}


@dataclass(eq=False)
class Book:
    directory: str
    actor: int | None
    author: str
    functions: list = field(default_factory=list)
    files: Counter = field(default_factory=Counter)
    headers: list = field(default_factory=list)
    selectors: list = field(default_factory=list)
    namespaces: set = field(default_factory=set)
    events: set = field(default_factory=set)
    prints: set = field(default_factory=set)
    category: str = ''

    @property
    def active(self):
        return self.category == '实装候选'

    def index(self):
        anchors = Counter()
        names = Counter(f['name'].upper() for f in self.functions)
        callers = defaultdict(set)
        audible = set()
        for f in self.functions:
            name = f['name'].upper()
            hints = f.pop('_hints')
            for call in f.pop('_calls'):
                callers[call].add(name)
            if f['direct'] and names[name] == 1:
                audible.add(name)
            slot = SLOT.fullmatch(name)
            if slot and int(slot[1]) == self.actor:
                self.selectors.append(name)
                self.namespaces.update(hints)
            match = QUALIFIED.match(name)
            if match and int(match[3]) == self.actor and (a := ANCHOR.fullmatch(match[2])):
                anchors[a[1] or ''] += 1
        # A declared prefix must actually occur in a qualified function. No selector inference.
        self.namespaces.intersection_update(anchors)
        if not self.namespaces and anchors:
            self.namespaces = {n for n, count in anchors.items() if count == max(anchors.values())}
        pending = list(audible)
        while pending:
            for parent in callers[pending.pop()] - audible:
                if names[parent] == 1:
                    audible.add(parent)
                    pending.append(parent)
        for f in self.functions:
            name = f['name'].upper()
            key, kind, conflict = name, 'auxiliary', False
            if self.actor is None:
                kind = 'public'
            elif slot := SLOT.fullmatch(name):
                kind, key = 'resolver', '@resolver'
                conflict = int(slot[1]) != self.actor or len(self.selectors) != 1
            elif match := QUALIFIED.match(name):
                conflict = int(match[3]) != self.actor
                part = match[2]
                if len(self.namespaces) == 1:
                    ns = next(iter(self.namespaces))
                    if ns and part.startswith(ns + '_'):
                        part = part[len(ns) + 1:]
                        key = match[1] + '_' + part + name[match.end(2):]
                if match[1] == 'M_KOJO' and EVENT.match(part) and 'MESSAGECHECK' not in part:
                    kind = 'event'
            f.update(kind=kind, key=key, implemented=kind == 'event' and not conflict and
                     (f['direct'] or name in audible), conflict=conflict or names[name] > 1)
            if kind == 'event' and not conflict:
                self.events.add(key)
                if f['direct']:
                    self.prints.add((key, f['text_hash']))
        if self.actor is None:
            self.category = '公共'
        elif not self.files['.erb']:
            self.category = '仅ERH'
        elif TEMPLATE.search(self.directory) or (self.functions and not self.selectors and
                all(TEMPLATE.search(f['path']) or TEMPLATE.search(f['name']) for f in self.functions)):
            self.category = '模板'
        elif len(self.selectors) > 1 or len(self.namespaces) > 1:
            self.category = '多作者或重号'
        elif not self.selectors:
            self.category = '缺登记入口' if self.events else '纯辅助'
        elif not self.events:
            self.category = '纯辅助'
        elif not any(f['implemented'] for f in self.functions):
            self.category = '空壳'
        else:
            self.category = '实装候选'


def unsigned_default(book):
    """The attested 159 slot uses author ID zero and has no display name in the wire."""
    if (book.actor, book.author, book.selectors) != (159, '', ['M_KOJO_K159']) or not book.active:
        return False
    entries = [f for f in book.functions if f['kind'] == 'resolver']
    return (len(entries) == 1 and not entries[0]['conflict'] and
            entries[0]['logic_hash'] == digest([logic(s) for s in (
                '(ARG)', '#LOCALSIZE 1', '#LOCALSSIZE 1', 'RETURN 1')]))


def read_tree(root):
    base = root / BASE
    personal = base / PERSONAL
    if not personal.is_dir():
        raise FileNotFoundError(str(personal))
    books = {'': Book('', None, '')}
    directories, encodings, excluded = {}, Counter(), []
    for folder in sorted(personal.iterdir()):
        if folder.is_dir():
            m = re.match(r'^(?:【(\d+)】|(\d+)(?:\s|$))', folder.name)
            if m:
                directories[folder.name] = int(m[1] or m[2])
    for p in sorted(base.rglob('*')):
        ext = p.suffix.lower()
        if ext not in ('.erb', '.erh') or not p.is_file():
            continue
        rel = p.relative_to(root).as_posix()
        parts = p.relative_to(base).parts
        book = books['']
        if parts[0] == PERSONAL:
            folder = parts[1]
            actor = directories.get(folder)
            old = folder.startswith('【')
            author = folder.split('】', 1)[-1] if old else (parts[2] if len(parts) > 3 else '')
            directory = '/'.join(parts[1:2] if old or not author else parts[1:3])
            if actor is None:
                excluded.append(rel)
                # Unnumbered material is not a common entry or a candidate author.
                directory, author = PERSONAL + '/' + directory, ''
            book = books.setdefault(directory, Book(directory, actor, author))
        book.files[ext] += 1
        data = p.read_bytes()
        codecs = ('utf-16',) if data.startswith((b'\xff\xfe', b'\xfe\xff')) else ('utf-8-sig', 'cp932', 'gb18030')
        for codec in codecs:
            try:
                text = data.decode(codec)
                encodings[codec] += 1
                break
            except UnicodeDecodeError:
                continue
        else:
            raise ValueError(f'undecodable file: {rel}')
        for record in scan(text, rel, book.actor, book.author):
            if 'declarations' in record:
                book.headers.append(record['declarations'])
            else:
                book.functions.append(record)
    for book in books.values():
        book.index()
        if book.actor is None and book.directory:
            book.category = '无编号'
    # Cross-folder collisions are per role, per actual label (not per normalized event).
    # A selector reused in a different release is not a collision.
    labels = Counter((b.actor, f['name'].upper()) for b in books.values() if b.actor is not None
                     for f in b.functions)
    for book in books.values():
        for f in book.functions:
            if labels[book.actor, f['name'].upper()] > 1:
                f['conflict'] = True
        if book.active and (any(f['kind'] == 'resolver' and f['conflict'] for f in book.functions) or
                            not any(f['implemented'] and not f['conflict'] for f in book.functions)):
            book.category = '多作者或重号'
    occupied = {b.actor for b in books.values()}
    return list(books.values()), dict(numbered_dirs=len(directories), actor_ids=len(set(directories.values())),
        empty_ids=sorted(set(directories.values()) - occupied), encodings=dict(encodings), unnumbered=excluded)


def role_key(key, before, after):
    return re.sub(rf'(^|_)K{before}(?=_|$)', rf'\g<1>K{after}', key, count=1)


def label(book):
    author = book.author or re.sub(r'^\d+\s+', '', book.directory)
    s = unicodedata.normalize('NFKC', author).casefold().strip()
    return s.replace(f'【{book.actor}】', '').strip()


def evidence(a, b):
    if a.actor != b.actor or a.actor is None:
        return ''
    if {a.category, b.category} & {'多作者或重号', '模板'}:
        return ''
    same_name = label(a) and label(a) == label(b)
    overlap = a.events & b.events
    ns = (a.namespaces & b.namespaces) - {''}
    if same_name and (overlap or ns or (not a.events and not b.events)):
        return '同目录名'
    if ns and overlap:
        return '命名空间及事件'
    if len(a.prints & b.prints) >= 2:
        return '多事件同输出'
    if overlap and a.namespaces == b.namespaces and a.namespaces:
        # Version/translation suffixes alone do not establish identity.
        left, right = sorted((label(a), label(b)), key=len)
        if len(left) >= 2 and right.startswith(left) and re.match(r'^(?:[-(\s]?\d|\s*汉化|\s*v\d)', right[len(left):]):
            return '目录变体及命名空间事件'
    return ''


def pair_books(old, new):
    """Accept reciprocal unique evidence, never zip authors by order/selector."""
    left, right = old[1:], new[1:]
    yield old[0], new[0], '公共'
    edges = {(a, b): evidence(a, b) for a in left for b in right if a.actor == b.actor}
    for reason in ('同目录名', '命名空间及事件', '多事件同输出', '目录变体及命名空间事件'):
        candidates = [(a, b) for (a, b), r in edges.items() if r == reason and a in left and b in right]
        ac = Counter(a for a, b in candidates)
        bc = Counter(b for a, b in candidates)
        for a, b in candidates:
            if ac[a] == bc[b] == 1:
                left.remove(a)
                right.remove(b)
                yield a, b, reason
    # Tied directory names require independent output evidence. A role number may
    # move only between otherwise absent IDs, never between existing slots.
    old_ids = {a.actor for a in old if a.active}
    new_ids = {b.actor for b in new if b.active}
    supported = []
    for a in left:
        for b in right:
            if not (a.active and b.active and label(a) and label(a) == label(b)):
                continue
            if a.actor != b.actor and (a.actor in new_ids or b.actor in old_ids):
                continue
            common = {(role_key(k, a.actor, b.actor), h) for k, h in a.prints} & b.prints
            if len({h for _, h in common}) >= 2 and a.namespaces == b.namespaces:
                supported.append((a, b))
    ac = Counter(a for a, b in supported)
    bc = Counter(b for a, b in supported)
    next_ids, prior_ids = defaultdict(set), defaultdict(set)
    for a, b in supported:
        next_ids[a.actor].add(b.actor)
        prior_ids[b.actor].add(a.actor)
    uncertain_moves = set()
    for a, b in supported:
        if len(next_ids[a.actor]) != 1 or len(prior_ids[b.actor]) != 1:
            uncertain_moves.update((a, b))
        elif ac[a] == bc[b] == 1:
            left.remove(a)
            right.remove(b)
            yield a, b, '换号同名及多事件同输出' if a.actor != b.actor else '同名消歧及多事件同输出'
    for side, other, is_old in ((left, right, True), (right, left, False)):
        for book in side:
            uncertain = book in uncertain_moves or book.category in ('无编号', '多作者或重号', '缺登记入口', '模板') or any(
                x.actor == book.actor and (x.active or x.category in ('多作者或重号', '缺登记入口'))
                and (book.active or x.author == book.author) for x in other)
            yield (book if is_old else None), (None if is_old else book), '无法配对' if uncertain else '单侧'


def compare(a, b, reason):
    groups = defaultdict(lambda: ([], []))
    for i, book in enumerate((a, b)):
        if book:
            if book.active and not book.author:
                book.author = book.directory
            for f in book.functions:
                f.update(author=book.author, book_type=book.category, match=reason)
                if i == 0 and b and a.actor != b.actor:
                    f['key'] = role_key(f['key'], a.actor, b.actor)
                groups[f['key']][i].append(f)
    for left, right in groups.values():
        rows = left + right
        if reason == '无法配对' or max(len(left), len(right)) > 1 or any(f['conflict'] for f in rows):
            for f in rows:
                f.update(status='ambiguous', change='歧义', old_path=None, old_line=None)
            continue
        if not left or not right:
            rows[0].update(status='added' if right else 'removed', change='新增' if right else '删除',
                           old_path=None, old_line=None)
            continue
        x, y = left[0], right[0]
        body = x['text_hash'] != y['text_hash']
        flow = x['logic_hash'] != y['logic_hash']
        moved = (x['path'], x['line'], x['name']) != (y['path'], y['line'], y['name'])
        change = ('正文及逻辑' if body and flow else '正文' if body else '逻辑' if flow else
                  '注释或格式' if x['raw_hash'] != y['raw_hash'] else '移动' if moved else '不变')
        for f in rows:
            f.update(status='changed' if body or flow else 'same', change=change,
                     old_path=x['path'], old_line=x['line'], moved=moved)


def counts(functions):
    return dict(sorted(Counter(f['status'] for f in functions).items()))


def author_row(a, b, reason, old_ids):
    left, right = a.functions if a else [], b.functions if b else []
    old_events = [f for f in left if f['kind'] == 'event']
    new_events = [f for f in right if f['kind'] == 'event']
    before, after = Counter(f['status'] for f in old_events), Counter(f['status'] for f in new_events)
    live = [{f['key'] for f in events if f['implemented'] and f['status'] != 'ambiguous'}
            for events in (old_events, new_events)]
    change = Counter(f['change'] for f in right)
    adjusted = any(f['status'] in ('added', 'changed') for f in right) or any(f['status'] == 'removed' for f in left)
    decl = sorted(a.headers if a else []) != sorted(b.headers if b else [])
    if reason == '无法配对':
        category = '无法配对' if (a or b).active else (a or b).category
    elif b and b.active and not (a and a.active):
        category = '同角色新增作者' if b.actor in old_ids else '新增角色'
    elif a and a.active and not b:
        category = '仅旧保留'
    elif not ((a and a.active) or (b and b.active)):
        category = (b or a).category
    elif adjusted or decl or not b.active:
        category = '旧版调整'
    elif change['歧义']:
        category = '无法配对'
    elif change['移动'] or change['注释或格式']:
        category = '仅移动/注释/格式'
    else:
        category = '不变'
    row = {'编号': (b or a).actor, '旧编号': a.actor if a else '', '新编号': b.actor if b else '',
           '改动类别': category, '明确匹配': '是' if a and b else '否', '依据': reason}
    for prefix, book in [('旧', a), ('新', b)]:
        row.update({prefix + '目录': book.directory if book else '', prefix + '作者': book.author if book else '',
                    prefix + '类型': book.category if book else '',
                    prefix + '登记': '|'.join(book.selectors) if book else '',
                    prefix + '命名空间': '|'.join(sorted(book.namespaces)) if book else '',
                    prefix + 'ERB': book.files['.erb'] if book else 0, prefix + 'ERH': book.files['.erh'] if book else 0,
                    prefix + '函数': len(book.functions) if book else 0,
                    prefix + '实装入口候选': sum(f['implemented'] for f in book.functions) if book else 0})
    row.update({'旧入口': len(old_events), '新入口': len(new_events), '入口新增': after['added'],
                '入口修改': after['changed'], '入口删除': before['removed'], '入口相同': after['same'],
                '旧入口歧义': before['ambiguous'], '新入口歧义': after['ambiguous'],
                '实装入口增加': len(live[1] - live[0]), '实装入口减少': len(live[0] - live[1]),
                '两版实装且入口修改': sum(f['status'] == 'changed' and f['key'] in live[0] and f['key'] in live[1]
                                           for f in new_events),
                '入口正文候选含混合': sum(f['change'] in ('正文', '正文及逻辑') for f in new_events),
                '入口仅逻辑候选': sum(f['change'] == '逻辑' for f in new_events),
                '函数新增': change['新增'], '函数修改': sum(change[x] for x in ('正文', '逻辑', '正文及逻辑')),
                '函数删除': sum(f['status'] == 'removed' for f in left), '函数歧义旧': sum(f['status'] == 'ambiguous' for f in left),
                '函数歧义新': change['歧义'], '仅正文候选': change['正文'], '仅逻辑候选': change['逻辑'],
                '正文及逻辑候选': change['正文及逻辑'], 'ERH声明差异': int(decl)})
    return row


def entries(pairs):
    for a, b, reason in pairs:
        for book, old in ((a, True), (b, False)):
            if not book:
                continue
            for f in book.functions:
                if old and f['status'] in ('same', 'changed'):
                    continue
                yield {'编号': f['actor'], '作者': f['author'], '类别': f['kind'], '函数名': f['name'],
                       '状态': f['status'], '改动': f['change'], '依据': reason, '实装入口候选': int(f['implemented']),
                       '旧路径': f['path'] if old else f['old_path'], '旧行': f['line'] if old else f['old_line'],
                       '新路径': '' if old else f['path'], '新行': '' if old else f['line']}


def write_csv(path, rows):
    with path.open('x', encoding='utf-8-sig', newline='') as stream:
        writer = None
        for row in rows:
            if writer is None:
                writer = csv.DictWriter(stream, fieldnames=list(row))
                writer.writeheader()
            writer.writerow(row)


def run(old, new, out):
    out.mkdir(parents=True, exist_ok=True)
    for name in ('inventory.json', 'authors.csv', 'entries.csv', 'summary.json'):
        if (out / name).exists():
            raise FileExistsError(out / name)
    previous, old_meta = read_tree(old)
    current, new_meta = read_tree(new)
    pairs = list(pair_books(previous, current))
    for a, b, reason in pairs:
        compare(a, b, reason)
    old_ids = {x.actor for x in previous if x.active}
    rows = [author_row(a, b, reason, old_ids) for a, b, reason in pairs if reason != '公共']
    inventory = {s: [f for book in books for f in book.functions] for s, books in [('old', previous), ('new', current)]}
    return emit(out, old_meta, new_meta, inventory, rows, entries(pairs))


def emit(out, old_meta, new_meta, inventory, rows, detail):
    rows.sort(key=lambda r: (r['编号'] or 0, r['旧目录'], r['新目录']))
    old_ids, new_ids = ({r[p + '编号'] for r in rows if r[p + '类型'] == '实装候选'} for p in ('旧', '新'))
    moves = {r['旧编号']: r['新编号'] for r in rows if r['明确匹配'] == '是' and r['旧编号'] != r['新编号']}
    summary = {'old': old_meta, 'new': new_meta, 'renumbered': moves,
               'new_actor_ids': sorted(new_ids - old_ids - set(moves.values())),
               'old_only_actor_ids': sorted(old_ids - new_ids - set(moves)), 'categories': Counter(r['改动类别'] for r in rows),
               'actors_by_category': {c: sorted({r['编号'] for r in rows if r['改动类别'] == c and r['编号'] is not None})
                                      for c in sorted({r['改动类别'] for r in rows})},
               'definitions': {
                   '范围': 'ERB/口上・メッセージ関連下 ERB/ERH，函数头至下个有效头前一行或文件末行；排除注释、SKIP 块。',
                   '作者': '旧编号目录/新编号下作者子目录。每个实装候选须有唯一同号登记、非模板、可辨命名空间、至少一个输出事件。非实机。',
                   '入口': 'M_KOJO 命名空间去前缀后的角色事件族，不含 MESSAGECHECK；入口增删改包含空事件。实装入口候选须有非空输出或同册唯一静态调用链到输出。',
                   '配对': '同编号下双向唯一：同名目录加事件等证据、非空同命名空间及事件、多事件同输出、目录变体及命名空间事件。选择号不参与作者匹配。',
                   '状态': '按作者内事件键、登记或裸函数名；重复/冲突隔离。old_path/old_line 仅指明确匹配。entries 每对一行，歧义逐侧。',
                   '消歧和换号': '同名同命名空间，事件键对齐后至少两个不同输出指纹相同，双向唯一；跨编号还须各自在对侧缺席。直接挂载的实装册用角色目录作作者目录。',
                   '分类': '角色按实装候选编号集合扣除已证换号；作者分类按册，旧版调整含辅助与ERH声明差异。编号可跨类别。公共不计作者。',
                   '实装入口增减': '排除歧义后按册内有输出的事件键作集合差，包括空事件填充和退回空壳；非宿主实测。',
                   '指纹': 'SHA256。正文候选为输出指令首分隔符后的内容（含分号、动态文本及空白）；逻辑含签名参数、输出操作及其他非注释词元。非语义等价证明。',
                   '限制': '不执行语料；动态调用、跨册调用、复杂宏和运行时可达性未判定。目录原名和裸标识仅用于定位。'}}
    for s, p, ids in [('old', '旧', old_ids), ('new', '新', new_ids)]:
        records = inventory[s]
        active = Counter(r[p + '编号'] for r in rows if r[p + '类型'] == '实装候选')
        summary[s].update(active_actors=len(ids), active_books=sum(active.values()),
                          multi_author_ids=sorted(k for k, n in active.items() if n > 1),
                          book_types=Counter(r[p + '类型'] for r in rows if r[p + '类型']),
                          functions=len(records), statuses=counts(records),
                          public=counts(f for f in records if f['book_type'] == '公共'),
                          events=counts(f for f in records if f['kind'] == 'event'),
                          event_changes=Counter(f['change'] for f in records if f['kind'] == 'event' and f['status'] == 'changed'),
                          active_events=counts(f for f in records if f['book_type'] == '实装候选' and f['implemented']),
                          changes=Counter(f['change'] for f in records if f['status'] == 'changed'))
    with (out / 'inventory.json').open('x', encoding='utf-8') as stream:
        json.dump(inventory, stream, ensure_ascii=False, separators=(',', ':'))
    write_csv(out / 'authors.csv', rows)
    write_csv(out / 'entries.csv', detail)
    with (out / 'summary.json').open('x', encoding='utf-8') as stream:
        json.dump(summary, stream, ensure_ascii=False, indent=2)
    return summary


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ('old', 'new', 'out'):
        parser.add_argument('--' + arg, type=Path, required=True)
    report = run(**vars(parser.parse_args()))
    print(json.dumps({k: v for k, v in report.items() if k not in ('definitions', 'actors_by_category')}, ensure_ascii=False))
