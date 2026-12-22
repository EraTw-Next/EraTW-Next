"""v17 DANMAKU passes the release key and opponent lives, not player lives."""
import re
from dataclasses import fields, is_dataclass, replace
from .compiler import Op, Private
from .terms import Format, Literal, Slot


def finish(files, path):
    # 4.981 returns the actual battle result after restoring TARGET.
    send, = (u for u in files[path] if u.name == 'kojo_message_send')
    ops = send.ops
    i, = (j for j, op in enumerate(ops) if op.kind == 'try-form-args'
          and op.value.form.fragments[-1] == '_DANMAKU')
    if [o.kind for o in ops[i+1:i+4]] != ['reset-foreground', 'end', 'store']:
        raise ValueError('battle exit')
    ret = Op('return', Slot('RESULT', (0,)), ops[i+3].at)
    updated = replace(send, ops=(*ops[:i+4], ret, *ops[i+4:]))
    files[path] = tuple(updated if u is send else u for u in files[path])


def color(unit, op, known):
    if op.kind != 'try-form' or not unit.name.endswith('_danmaku'):
        return None
    m = re.fullmatch(r'(m_kojo\w*?)_message_com_k([0-9]+)_danmaku', unit.name)
    if m and isinstance(op.value, Format) and len(op.value.fragments) == 2:
        stem, no = op.value.fragments
        if (isinstance(stem, str) and stem.casefold() == m[1] + '_color_k'
                and no == Slot('NO', ('TARGET',))):
            name = stem.casefold() + m[2]
            paint = known.get(name)
            if paint and not paint.method and not paint.issues and paint.ops:
                return name
    return None


def accepts(row, unit, prior=None):
    if (row['kind'] != 'event' or not re.fullmatch(r'm_kojo.*_message_com_k[0-9]+_danmaku', unit.name)
            or len(unit.params) != 3 or unit.method or unit.returns is not None or unit.prefix_calls):
        return False
    key, lives, player = unit.params
    if (key.dest != Slot('ARGS', (0,)) or key.default != Literal('') or lives.default != 0
            or player.default != 0 or player.dest not in (Slot('ARG', (1,)), Slot('ARG', (2,)))
            or not any(type(d) is Private and d.size == 1 and not d.const and
                       lives.dest == Slot(d.name, (0,)) for d in unit.private)):
        return False
    if prior and (len(prior.params) != 2 or prior.params[0] != key or prior.params[1].default != 0):
        return False
    # Keep the new procedure and use the existing binder's omitted default.
    # Reject dynamic reads and bulk ARG uses as well as direct player reads.
    stack = [op.value for op in unit.ops]
    while stack:
        v = stack.pop()
        if isinstance(v, Slot) and v.bank == 'ARG' or isinstance(v, str) and v == 'ARG':
            return False
        if isinstance(v, tuple):
            stack.extend(v)
        elif is_dataclass(v):
            stack.extend(getattr(v, f.name) for f in fields(v))
    return True
