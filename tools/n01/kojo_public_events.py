"""Private 4.981 event dispatcher for selected incoming calls, never a global alias."""
from dataclasses import replace
from hashlib import sha256

from . import kojo_calls, kojo_finish, kojo_finish_a, kojo_relations
from .batch import _candidates, _template, _try_envelope, _try_steps
from .gates import _fold
from .kojo_indices import _read
from .terms import Invalid, _index_shadowed


_PATH = (kojo_finish.BASE / 'KOJO_MESSAGE.ERB').as_posix()
_KEY = 'kfe_send'
_CASES = frozenset(('EVENT', 'SP_EVENT', 'COMMAND_ASSISTANT'))
_TRIES = (93, 99, 104, 106, 168, 182, 191, 194, 196, 1135)


def _source(new):
    source = _read(new, _PATH).decode('utf-8-sig').replace('\r\n', '\n')
    block = kojo_finish_a._block(source, 'KOJO_MESSAGE_SEND')
    if (sha256(block.encode()).hexdigest() != '3f722ff2d76cc14f9640d829d1632dcfd2af9c3726d7db2b5b39355a5e71927d'
            or not source.split('\n', 16)[-1].startswith(block)):
        raise Invalid('kfe-source')
    # Keep the original line numbers and ten-argument frame. The three allowed
    # cases share the MASTER rejection, but not the image or DLC preambles.
    lines = [''] * 16 + block.splitlines()
    keep = ((17, 25), (27, 27), (38, 39), (45, 51), (77, 111), (161, 202),
            (1097, 1126), (1135, 1138), (1214, 1214))
    for i in range(len(lines)):
        if not any(start <= i + 1 <= end for start, end in keep):
            lines[i] = ''
    lines[16] = lines[16].replace('@KOJO_MESSAGE_SEND', '@KFE_SEND')
    lines[37] = lines[37].removeprefix('ELSE')
    # With no installed check, the three-hole TRY envelope falls back to
    # every M_KOJO label. Format the same two decimal fragments as one text
    # operand so the binder can retain the check anchor even for an empty set.
    lines[92] = lines[92].replace('{NO:TARGET}_{ARG:1}', '%@"{NO:TARGET}_{ARG:1}"%')
    text = kojo_finish.project('\n'.join(lines)).replace('FLAG:情景文本设定', 'FLAG:情景文本設定')
    return text.encode()


def prepare(new, scope, package, project_in, aliases):
    """Return an incoming-only leaf. The shared selector and palette stay external."""
    view = replace(scope)
    scene = view.names.get(('FLAG', '情景文本設定'))
    if (not view.native or not view.engine_ordered or package.opaque or package.labels[_KEY]
            or package.declarations['KFE_SEND'] or _index_shadowed('KFE_SEND', view)
            or not scene or scene.number != 6 or _index_shadowed('情景文本設定', view)):
        raise Invalid('kfe-scope')
    view = kojo_relations._extend(view, kojo_finish.fields(0))
    raw = _source(new)
    unit, = project_in(raw, folder=_PATH.rpartition('/')[0], aliases=dict(aliases), symbols=view)
    if (unit.name != _KEY or unit.method or unit.header.line != 17 or len(unit.params) != 10
            or not kojo_calls.auxiliary_frame(unit)
            or tuple(o.at.line for o in unit.ops if o.kind.startswith('try')) != _TRIES):
        raise Invalid(f'kfe-abi:{unit.issues[:2]}')
    return _CASES, {_KEY: (_PATH + '#' + _KEY, raw, unit)}


def verify(build):
    """After ordered binding, check each TRY's full domain and positional actions."""
    targets = {}
    for path in build.engine_order:
        for unit in build.files[path]:
            if unit.name.startswith(('m_kojo', 'spevent_message_')):
                targets.setdefault(unit.name, unit)
            elif unit.name == _KEY:
                if _KEY in targets:
                    raise Invalid('kfe-duplicate')
                targets[_KEY] = unit
    send = targets.pop(_KEY, None)
    if not send or not kojo_calls.auxiliary_frame(send):
        raise Invalid('kfe-unbound')
    index = sorted((name.upper(), name) for name in targets)
    folded = sorted((_fold(name), name) for name in targets)
    sites = [o for o in send.ops if o.kind.startswith('try')]
    if tuple(o.at.line for o in sites) != _TRIES:
        raise Invalid('kfe-sites')
    for op in sites:
        form, args = (op.value.form, op.value.args) if op.kind == 'try-form-args' else (op.value, ())
        template = _template(form)
        if sum(p in ('*', '#') for p in template) > 2:
            names = _try_envelope(tuple(map(_fold, _template(form, exact=True))), folded)
        else:
            names = _candidates(template, index)
        expected = {k: _try_steps(args, targets[k].params) for k in names if not targets[k].method}
        if op.routes is None or len(op.routes) != len(expected) or dict(op.routes) != expected:
            raise Invalid(f'kfe-route:{op.at.line}')
