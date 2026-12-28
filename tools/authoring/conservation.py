"""Local faithful-source bindings. No request field grants approval."""
from __future__ import annotations

from difflib import unified_diff
from hashlib import sha256
import json
import os
from pathlib import Path
import re

from tools.n01.compiler import AUTHOR
from .document import AuthoringError
from .publication import publish_new


SCRIPTS = {'.story', '.erb'}


def digest(data):
    return sha256(data).hexdigest()


def project_root(source: Path) -> Path:
    source = source.resolve()
    for directory in (source, *source.parents):
        metadata = directory / '.eratw-next'
        if (metadata / 'faithful').exists() or (metadata / 'faithful').is_symlink():
            return directory
    return next((d for d in (source, *source.parents) if (d / '.eratw-next/editor-project.json').is_file()), source)


def _folder(workspace):
    metadata = workspace.root / '.eratw-next'
    folder = metadata / 'faithful'
    if metadata.is_symlink() or folder.is_symlink() or (folder.exists() and not folder.is_dir()):
        raise AuthoringError('SLOT_UNPROVEN', 'Invalid faithful baseline directory.')
    return folder


def _store(workspace, record, *, create):
    folder = _folder(workspace)
    folder.mkdir(exist_ok=True)
    target = folder / (workspace._path_id(record['path']) + '.json')
    data = json.dumps(record, ensure_ascii=False, sort_keys=True).encode()
    temporary = workspace._write_temporary(folder, data)
    try:
        if create:
            publish_new(temporary, target)
        else:
            os.replace(temporary, target)
    finally:
        temporary.unlink(missing_ok=True)


def bind(workspace, relative, original=None, *, source_path=None, actor=None, author=None):
    """Trusted local setup only, never callable from dispatch or a tool descriptor."""
    target = workspace.path(relative)
    with workspace._lock(relative) as metadata:
        if original is None:
            original = target.read_bytes()
        return pin_original(workspace, metadata, relative, original, source_path, actor, author)


def attribution(path, actor=None, author=None):
    if '個人口上/' in path:
        parts = path.split('個人口上/', 1)[1].split('/')
        if actor is None and (match := re.match(r'【?(\d+)', parts[0])):
            actor = int(match[1])
        if author is None and len(parts) > 2:
            author = parts[1]
    return actor, author


def pin_original(workspace, metadata, relative, original, source_path=None, actor=None, author=None):
    """Caller holds the document lock. Imports can only add protection, never replace it."""
    revision = digest(original)
    existing = binding(workspace, relative)
    if existing:
        if existing['original'] != revision:
            raise AuthoringError('SLOT_UNPROVEN', 'Cannot replace an existing faithful source.')
        return revision
    workspace._backup(metadata, relative, original, revision)
    source_path = source_path or relative
    actor, author = attribution(source_path, actor, author)
    record = dict(project=str(workspace.root), path=relative, source_path=source_path,
                  actor=actor, author=author, original=revision, accepted=revision)
    _store(workspace, record, create=True)
    return revision


def binding(workspace, relative):
    folder = _folder(workspace)
    if not folder.exists():
        target = workspace.path(relative)
        # A broader CLI root must not turn a nested faithful project into free drafts.
        for parent in target.parents:
            if parent == workspace.root:
                break
            if (parent / '.eratw-next/faithful').exists():
                raise AuthoringError('APPROVAL_REQUIRED', 'Use the owning faithful workspace.')
        return None
    key = workspace._path_id(relative)
    target = folder / (key + '.json')
    if not target.is_symlink() and not target.exists():
        return {} if Path(relative).suffix.lower() in SCRIPTS else None
    if target.is_symlink():
        raise AuthoringError('SLOT_UNPROVEN', 'Linked faithful baseline.')
    record = json.loads(target.read_bytes())
    if (not isinstance(record, dict) or record.get('project') != str(workspace.root)
            or record.get('path') != relative or not all(re.fullmatch('[0-9a-f]{64}', record.get(k, ''))
                                                          for k in ('original', 'accepted'))):
        raise AuthoringError('SLOT_UNPROVEN', 'Baseline identity mismatch.')
    return record


def _snapshot(workspace, relative, revision):
    folder = workspace.root / '.eratw-next/backups' / workspace._path_id(relative)
    path = folder / (revision + '.bin')
    if any(p.is_symlink() for p in (folder.parent, folder, path)):
        raise AuthoringError('SLOT_UNPROVEN', 'Linked baseline material.')
    data = path.read_bytes()
    if digest(data) != revision:
        raise AuthoringError('SLOT_UNPROVEN', 'Baseline material changed.')
    return data


def _slots(data, record):
    # Keep the raw spelling, whitespace, interpolation and terminator. Include
    # control/effect slots too: moving output past a wait or call is not neutral.
    event = None
    branch = []
    pool = group = 0
    in_group = False
    slots = []
    for line, raw in enumerate(data.splitlines(keepends=True), 1):
        text = raw.decode('utf-8-sig').lstrip()
        if not text or text.startswith(';'):
            continue
        word, *tail = text.split(None, 1)
        if word == '场景' or word.startswith('@'):
            event = (tail[0] if word == '场景' and tail else word[1:]).strip().split('(')[0]
            branch.clear()
            pool = group = 0
        kind = AUTHOR.get(word, word.upper())
        if kind in ('IF', 'SELECTCASE'):
            branch.append(text.rstrip('\r\n'))
        elif kind in ('ELSEIF', 'ELSE', 'CASE', 'CASEELSE') and branch:
            branch[-1] = text.rstrip('\r\n')
        elif kind in ('ENDIF', 'ENDSELECT') and branch:
            branch.pop()
        if kind.startswith('PRINTDATA') or kind == 'STRDATA':
            pool += 1
            group = 0
        elif kind == 'DATALIST' or (kind in ('DATA', 'DATAFORM') and not in_group):
            group += 1
        if kind == 'ENDDATA':
            group = 0
        if kind == 'DATALIST':
            in_group = True
        elif kind in ('ENDLIST', 'ENDDATA') or kind.startswith('PRINTDATA') or kind == 'STRDATA':
            in_group = False
        slots.append(dict(line=line, ordinal=len(slots) + 1, source=record['source_path'],
                          actor=record['actor'], author=record['author'], event=event,
                          branch=tuple(branch), pool=pool, group=group, kind=kind,
                          raw=raw.decode('utf-8')))
    return slots


def _changes(old, new):
    # Align a common prefix/suffix first so a deletion identifies the original
    # line rather than every later occurrence with a shifted ordinal.
    def identity(slot):
        return tuple(value for key, value in slot.items() if key not in ('line', 'ordinal'))
    start = 0
    while start < min(len(old), len(new)) and identity(old[start]) == identity(new[start]):
        start += 1
    end, stop = len(old), len(new)
    while min(end, stop) > start and identity(old[end-1]) == identity(new[stop-1]):
        end -= 1
        stop -= 1
    return [dict(before=old[i] if i < end else None, after=new[i] if i < stop else None)
            for i in range(start, max(end, stop))]


def review(workspace, relative, before, after, record):
    """Return exact review material, or None for an already proven version."""
    if record is None:
        return None
    if not record:
        return dict(code='SLOT_UNPROVEN', line=1, path=relative, message='No trusted mapping for this target.')
    original = _snapshot(workspace, relative, record['original'])
    accepted = original if record['accepted'] == record['original'] else _snapshot(workspace, relative, record['accepted'])
    current = accepted if before is None else before
    if current == accepted == after:
        return None
    old, now, new = (_slots(data, record) for data in (accepted, current, after))
    pending = _changes(old, new)
    edits = _changes(now, new)
    if not pending and not edits and Path(relative).suffix.lower() in SCRIPTS:
        return None
    delta = pending or edits
    first = delta[0] if delta else {}
    location = first.get('before') or first.get('after') or {}
    code = 'SLOT_LOSS' if len(new) < max(len(old), len(now)) else 'SLOT_CHANGED'
    if (not delta or not location.get('event') or
            (current == original and Path(record['source_path']).suffix.lower() != Path(relative).suffix.lower())):
        code = 'SLOT_UNPROVEN'
    def diff(data, label):
        return ''.join(unified_diff(data.decode('utf-8').splitlines(True), after.decode('utf-8').splitlines(True),
                                    fromfile=label, tofile=relative))
    return dict(project=str(workspace.root), path=relative, source_path=record['source_path'],
                original_sha256=record['original'], accepted_sha256=record['accepted'],
                before_sha256=digest(before) if before is not None else 'missing', after_sha256=digest(after),
                code=code, line=location.get('line', 1), event=location.get('event'),
                actor=record['actor'], author=record['author'], message=f'{relative}: {code}',
                diff=diff(current, 'current') + (diff(accepted, 'accepted') if current != accepted else ''),
                slots=delta, current_slots=edits, original_slots=_changes(_slots(original, record), new))


def accepted_write(workspace, relative, after):
    record = binding(workspace, relative)
    if record and digest(after) != record['accepted']:
        revision = digest(after)
        workspace._backup(workspace._metadata(), relative, after, revision)
        _store(workspace, {**record, 'accepted': revision}, create=False)


def missing_members(workspace, selected):
    folder = _folder(workspace)
    if folder.exists():
        for path in sorted(folder.glob('*.json')):
            if path.is_symlink():
                raise AuthoringError('SLOT_UNPROVEN', 'Linked baseline record.')
            relative = json.loads(path.read_bytes())['path']
            if relative not in selected:
                yield relative
