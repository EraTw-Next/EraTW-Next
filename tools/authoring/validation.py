"""PA-1 author diagnostics over the exact N01 input snapshot, never a runtime loader."""
from __future__ import annotations

from dataclasses import replace
import json
from types import SimpleNamespace
from pathlib import Path
import re
import stat

from tools.n01.batch import Profile, Session, enumerate_inputs
from tools.n01.compiler import CaseTest, Inclusive
from tools.n01.terms import Button, Call, Expr, Slot
from . import conservation as slots
from .document import AuthoringError


class DiagnosticReport(dict):
    def __init__(self, revision=None):
        super().__init__(spec='PA-1', revision=revision, syntax_validation='passed', status='passed',
                         writes=False, diagnostics=[], build_ok=False, phase_a_passed=False, complete=False)

    def add(self, code, path, line=1, *, stage='semantic', event=None, related=(), via=(),
            cause=None, message=None, hint=None, span=None, actor=None, author=None):
        uncertain = (code in {'dynamic', 'dynamic-coverage', 'DIAGNOSTICS_UNAVAILABLE'}
                     or code == 'callee' and cause in {'dynamic', 'dynamic-coverage'})
        if actor is None:
            match = re.search(r'(?:^|_)K(\d+)(?:_|$)', event or '', re.I)
            actor = int(match[1]) if match else None
        actor, author = slots.attribution(path, actor, author)
        source = dict(path=path, first=line, last=line, line=line, actor=actor, author=author, event=event)
        if span:
            source.update(start=span.start, stop=span.stop)
        self['diagnostics'].append(dict(code=code, severity='warning' if uncertain else 'error', stage=stage,
            source=source, related=list(related), via=list(via) or [source], cause=cause or code,
            path=path, line=line, start=source.get('start'), stop=source.get('stop'),
            message=message or f'{path}:{line}: {code}',
            hint=hint or '核对标注的源行、引用目标与工程词表，修正后重新检查。'))
        if stage in {'semantic', 'dependency', 'parse'}:
            if self['syntax_validation'] != 'failed':
                self['syntax_validation'] = 'indeterminate' if uncertain else 'failed'
        if self['status'] != 'failed':
            self['status'] = 'needs-review' if uncertain else 'failed'

    def problem(self, error, path, *, stage='parse'):
        match = re.match(r'^(.+?):(\d+): (.+)$', str(error))
        code = getattr(error, 'code', 'DIAGNOSTICS_UNAVAILABLE')
        if match:
            path, line, text = match.groups()
            code = text if re.fullmatch('[a-zA-Z0-9_-]+', text) else 'source-invalid'
        else:
            line = 1
        self.add(code, path, int(line), stage=stage, message=str(error), cause=f'{type(error).__name__}: {error}')

    def finish(self):
        self['diagnostics'].sort(key=lambda d: (d['path'], d['line'], d['code']))
        return self

    def require(self):
        if self['status'] != 'passed':
            first = self.finish()['diagnostics'][0]
            raise AuthoringError(self.get('approval', first['code']), f"{first['path']}:{first['line']}: {first['code']}: {first['message']}",
                                 details={'validation': self})


class _Inputs:
    """Flat, in-memory view of the recursive inventory accepted by Session.build.

    enumerate_inputs already checked the real directories and reparse points.
    Only the pending member may be absent, including its parent directories.
    """
    def __init__(self, directory, members):
        self.directory, self.members = directory, members

    def is_dir(self):
        return True

    def lstat(self):
        return SimpleNamespace(st_mode=stat.S_IFDIR)

    def iterdir(self):
        for path, data in self.members.items():
            yield _Member(path, data)


class _Member:
    def __init__(self, path, data):
        self.path, self.data, self.suffix = path, data, path.suffix

    def lstat(self):
        if self.data is None:
            return self.path.lstat()
        return SimpleNamespace(st_mode=stat.S_IFREG)

    def relative_to(self, root):
        return self.path.relative_to(root.directory)

    def read_bytes(self):
        return self.path.read_bytes() if self.data is None else self.data


class AuthorSession(Session):
    def _prepare_link(self, build, package, sources):
        # The existing binder/wire can represent an absent literal TRY only in
        # a closed, ordered package. Never infer absence from an opaque package.
        if build.engine_order or not package or package.opaque:
            return build
        names = {u.name for group in build.files.values() for u in group}
        optional = any(op.kind in ('trycall', 'tryjump') and type(op.value) is Call
                       and op.value.name not in names and not package.labels.get(op.value.name)
                       for group in build.files.values() for u in group for op in u.ops)
        if not optional:
            return build
        def rank(path):
            return tuple((int(i == len(path.parts) - 1), part.upper().encode('utf-16-be'))
                         for i, part in enumerate(path.parts))
        order = tuple(sorted(build.files, key=lambda name: rank(Path(name))))
        return replace(build, engine_order=order, profile=replace(build.profile, load_order='emuera-sorted-v1'))


_MIN, _MAX = -(1 << 63), (1 << 63) - 1


def _ranges(operator, number):
    return {'>': [(number+1, _MAX)], '>=': [(number, _MAX)], '<': [(_MIN, number-1)],
            '<=': [(_MIN, number)], '==': [(number, number)], '!=': [(_MIN, number-1), (number+1, _MAX)]}.get(operator)


def _guard(op):
    value = op.value
    if op.kind == 'if-flag':
        return Slot('FLAG', (value,)), _ranges('!=', 0)
    if isinstance(value, Slot):
        value = Expr('!=', (value, 0))
    if not isinstance(value, Expr) or len(value.args) != 2:
        return None
    slot, number = value.args
    operator = value.op
    if type(slot) is int:
        slot, number = number, slot
        operator = {'>': '<', '>=': '<=', '<': '>', '<=': '>='}.get(operator, operator)
    if type(slot) is not Slot or type(number) is not int or any(type(i) is not int for i in slot.indices):
        return None
    ranges = _ranges(operator, number)
    return (slot, ranges) if ranges else None


def _covered(interval, previous):
    low, high = interval
    for start, stop, _ in sorted(previous):
        if start > low:
            break
        low = max(low, stop + 1)
    return low > high


def _shadow(ops):
    stack = []
    for op in ops:
        if op.kind == 'end' and stack:
            stack.pop()
        if op.kind in ('if', 'if-flag'):
            stack.append({})
        if op.kind not in ('if', 'if-flag', 'elseif') or not stack:
            continue
        guard = _guard(op)
        if not guard:
            # Unknown guards can call methods or consume state.
            stack[-1].clear()
            continue
        slot, ranges = guard
        previous = stack[-1].setdefault(slot, [])
        if previous and all(_covered(r, previous) for r in ranges):
            yield op, sorted({line for start, stop, line in previous
                              if any(start <= hi and stop >= lo for lo, hi in ranges)})
        previous.extend((lo, hi, op.at.line) for lo, hi in ranges if lo <= hi)


def _case_matches(case, number):
    if type(case) is int:
        return case == number
    if isinstance(case, Inclusive) and type(case.low) is type(case.high) is int:
        return case.low <= number <= case.high
    if isinstance(case, CaseTest) and type(case.value) is int:
        ranges = _ranges(case.operator, case.value)
        if ranges:
            return any(lo <= number <= hi for lo, hi in ranges)
    return None


def _unhandled(ops):
    pending = []
    for index, op in enumerate(ops):
        if isinstance(op.value, Button) and type(op.value.value) is int:
            pending.append(op)
            continue
        if op.kind != 'input-int' or not pending:
            if op.kind not in ('line', 'text', 'button', 'button-c', 'button-lc'):
                pending.clear()
            continue
        buttons, pending = pending, []
        # Only a proven use of this very input. Another read, call, assignment
        # or a branch between INPUT and SELECT invalidates that evidence.
        selection = index + 1
        while selection < len(ops) and ops[selection].kind in ('line', 'text'):
            selection += 1
        if selection >= len(ops):
            continue
        selector = ops[selection]
        if selector.kind != 'select' or selector.value != Slot('RESULT', (0,)):
            continue
        cases = []
        depth = 0
        for end in range(selection + 1, len(ops)):
            item = ops[end]
            if item.kind == 'select':
                depth += 1
            elif item.kind == 'end-select':
                if not depth:
                    break
                depth -= 1
            elif not depth and item.kind in ('case', 'default'):
                cases.append(item)
        else:
            continue
        if not cases or any(item.kind == 'default' for item in cases):
            continue
        # Follow the unmatched path through literal output. A retry must target
        # a point leading back to this input, not simply be any later GOTO.
        cursor = end + 1
        while cursor < len(ops) and ops[cursor].kind in ('line', 'text', 'wait'):
            cursor += 1
        if cursor < len(ops) and ops[cursor].kind == 'local-retry-edge':
            label = ops[cursor].value
            point = next((i for i, item in enumerate(ops)
                          if item.kind == 'local-retry-point' and item.value == label), None)
            if point is None or point < index:
                continue
            cursor = point + 1
        if cursor < len(ops) and ops[cursor].kind not in ('return', 'fallthrough'):
            continue  # A new read, reassignment or unknown continuation is not proof.
        for button in buttons:
            if all(_case_matches(value, button.value.value) is False for item in cases for value in item.value):
                yield button, [op.at.line, selector.at.line, *(item.at.line for item in cases)]


def analyze(build, report, prefix=''):
    names = {u.name for group in build.files.values() for u in group}
    for path, group in build.files.items():
        for unit in group:
            def issue(code, at, related=(), *, stage='semantic', via=(), cause=None, hint=None):
                report.add(code, prefix + path, at.line, event=unit.source_name, span=at, stage=stage,
                           via=via, cause=cause, hint=hint,
                           related=[dict(path=prefix + path, line=n, first=n, last=n) for n in related])
            for item in unit.issues:
                chain = []
                seen = set()
                current, owner, name = item, unit, path
                while True:
                    chain.append(dict(path=prefix + name, line=current.at.line, event=owner.source_name))
                    if not current.via or current.via in seen:
                        break
                    seen.add(current.via)
                    name, ordinal = current.via
                    owner = build.files[name][ordinal]
                    if not owner.issues:
                        chain.append(dict(path=prefix + name, line=owner.header.line, event=owner.source_name))
                        break
                    current = owner.issues[0]
                issue(item.code, item.at, stage='dependency' if item.via or item.code == 'unresolved-call' else 'parse',
                      via=chain, cause=current.code)
            for op in unit.ops:
                if op.kind in ('call', 'jump') and isinstance(op.value, Call) and op.value.name not in names:
                    issue('unresolved-call', op.at, stage='dependency', cause=op.value.name)
            for op, lines in _shadow(unit.ops):
                issue('branch-shadowed', op.at, lines, hint='前序分支已覆盖该条件的全部取值，请调整顺序或范围。')
            for op, lines in _unhandled(unit.ops):
                issue('button-unhandled', op.at, lines, hint='为本次输入的按钮值提供分支、默认分支或重试。')
    return report.finish()


def _conserve(report, workspace, relative, before, data, *, confirm=False, faithful=False):
    record = slots.binding(workspace, relative)
    if record is None and faithful:
        record = {}
    change = slots.review(workspace, relative, before, data, record)
    if not change:
        return
    if (confirm and workspace.confirm is not None and record and report['syntax_validation'] == 'passed'
            and workspace.confirm(json.loads(json.dumps(change))) is True):
        target = workspace.path(relative)
        if ((target.read_bytes() if target.exists() else None) != before or slots.binding(workspace, relative) != record):
            report.add('WRITE_CONFLICT', relative, stage='write', hint='目标或基线已变化，重新查看实际差异。')
        return
    report['review'] = change
    report.add(change['code'], relative, change['line'], stage='conservation', message=change['message'],
               actor=change.get('actor'), author=change.get('author'), event=change.get('event'),
               hint='请本地操作者核对原稿、当前稿和候选的逐槽差异。')
    report['approval'] = 'APPROVAL_REQUIRED'
    report['diagnostics'][-1]['message'] += ' (APPROVAL_REQUIRED)'


def _workspace(project):
    from .workspace import Workspace
    if isinstance(project, Workspace):
        return project
    if hasattr(project, 'workspace'):
        return project.workspace
    return Workspace(Path(project))


def _input_root(workspace, relative):
    parts = Path(relative).parts
    if len(parts) == 1 or parts[0].lower() == 'csv':
        return workspace.root
    return workspace.root / parts[0]


def _inspect_members(workspace, root, members, report):
    prefix = '' if root == workspace.root else root.relative_to(workspace.root).as_posix() + '/'
    drafts = any(path.suffix.lower() == '.story' for path in members)
    build = AuthorSession().build(_Inputs(root, members), Profile.native_rules(), drafts=drafts, native=True)
    analyze(build, report, prefix)


def validate_candidate(project, relative_path, after_bytes, expected_revision, mode, *, confirm=False):
    workspace = _workspace(project)
    target = workspace.path(relative_path)
    before = target.read_bytes() if target.exists() else None
    report = DiagnosticReport(slots.digest(after_bytes))
    current = slots.digest(before) if before is not None else 'missing'
    if expected_revision is not None and current != expected_revision:
        report.add('WRITE_CONFLICT', relative_path, stage='write')
        return report.finish()
    try:
        faithful = mode == 'faithful' or slots.binding(workspace, relative_path) is not None
        report['mode'] = 'faithful' if faithful else 'free'
        suffix = target.suffix.lower()
        if suffix in slots.SCRIPTS | {'.erh', '.csv'}:
            root = _input_root(workspace, relative_path)
            members = dict.fromkeys(enumerate_inputs(root, True)) if root.exists() else {}
            members[target] = after_bytes
            _inspect_members(workspace, root, members, report)
        elif suffix == '.json':
            json.loads(after_bytes)
        elif suffix in {'.png', '.jpg', '.webp'}:
            signature = {'.png': b'\x89PNG\r\n\x1a\n', '.jpg': b'\xff\xd8\xff', '.webp': b'RIFF'}[suffix]
            if not after_bytes.startswith(signature) or (suffix == '.webp' and after_bytes[8:12] != b'WEBP'):
                report.add('resource-type', relative_path, stage='resource')
        if report['status'] == 'passed' and not (mode == 'import' and before is None and not slots.binding(workspace, relative_path)):
            _conserve(report, workspace, relative_path, before, after_bytes, confirm=confirm, faithful=faithful)
    except json.JSONDecodeError as error:
        report.add('json', relative_path, error.lineno, message=str(error))
    except (OSError, ValueError, AuthoringError, RecursionError) as error:
        report.problem(error, relative_path)
    return report.finish()


def save_report(workspace, relative, before, data):
    report = validate_candidate(workspace, relative, data, slots.digest(before) if before is not None else 'missing',
                                'free', confirm=True)
    if (report.get('mode') == 'free' and report['status'] != 'passed'
            and all(d['stage'] in ('parse', 'dependency', 'semantic') and d['code'] != 'DIAGNOSTICS_UNAVAILABLE'
                    for d in report['diagnostics'])):
        if report['status'] == 'failed':
            report['status'] = 'draft-with-errors'
    else:
        report.require()
    return report


def publication(workspace, entries, report=None, *, compiled=False):
    """Recheck actual selected bytes, including omissions, before publication."""
    if report is None:
        report = DiagnosticReport(next(iter(entries.values())) if len(entries) == 1 else None)
    try:
        owner = slots.project_root(workspace.root)
        if owner != workspace.root and (owner / '.eratw-next/faithful').exists():
            raise AuthoringError('APPROVAL_REQUIRED', 'Publish from the owning faithful workspace.')
        for relative in slots.missing_members(workspace, entries):
            report['approval'] = 'APPROVAL_REQUIRED'
            report.add('SLOT_LOSS', relative, stage='conservation', message='Bound source absent from publication.')
        groups = {}
        for relative, revision in sorted(entries.items()):
            target = workspace.path(relative)
            data = target.read_bytes()
            if slots.digest(data) != revision:
                report.add('WRITE_CONFLICT', relative, stage='write')
            elif compiled or target.suffix.lower() in slots.SCRIPTS | {'.erh', '.csv'}:
                _conserve(report, workspace, relative, data, data)
                if not compiled:
                    root = _input_root(workspace, relative)
                    groups.setdefault(root, {})[target] = data
            else:
                member = validate_candidate(workspace, relative, data, revision, 'free')
                if member['status'] != 'passed':
                    report['diagnostics'].extend(member['diagnostics'])
                    report['status'] = member['status']
                    if member['syntax_validation'] != 'passed':
                        report['syntax_validation'] = member['syntax_validation']
        # A dependency left out of the archive cannot satisfy a required call.
        for root, members in groups.items():
            _inspect_members(workspace, root, members, report)
    except (OSError, ValueError, AuthoringError, RecursionError) as error:
        report.problem(error, str(workspace.root), stage='conservation')
    return report.finish()


def inspect_tree(source, *, drafts=False, profile=None, method_source=None):
    source = Path(source).absolute()
    report = DiagnosticReport()
    build = None
    try:
        workspace = _workspace(slots.project_root(source))
        build = AuthorSession().build(source, profile or Profile.native_rules(), drafts=drafts,
                                      native=True, method_source=method_source)
        prefix = source.relative_to(workspace.root).as_posix()
        prefix = '' if prefix == '.' else prefix + '/'
        entries = {prefix + s.path: s.digest for s in build.manifest}
        scripts = [s for s in build.manifest if s.kind in ('story', 'erb')]
        if not scripts:
            report.add('empty-source', str(source))
        elif len(scripts) == 1:
            report['revision'] = scripts[0].digest
        else:
            report['revision'] = slots.digest(json.dumps(sorted(entries.items())).encode())
        analyze(build, report, prefix)
        if report['status'] == 'passed':
            publication(workspace, entries, report, compiled=True)
    except (OSError, ValueError, AuthoringError, RecursionError) as error:
        report.problem(error, str(source))
    return build, report.finish()
