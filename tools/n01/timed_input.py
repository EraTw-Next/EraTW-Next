"""Ordered timed input: time, default, optional display and timeout message."""
from .terms import Builtin, Expr, Invalid, Slot, Unsupported, arguments, expression, is_text, render


def presentation_period(delay):
    """Recover the repeated period without sampling the time or reading a slot."""
    if isinstance(delay, Slot):
        return delay
    if isinstance(delay, Expr) and delay.op == '-' and len(delay.args) == 2:
        period, phase = delay.args
        if isinstance(period, Slot) and phase == Expr('%', (Builtin('GETMILLISECOND', ()), period)):
            return period
    return None


# Only the waiting forms. Mouse and CanSkip are not part of this protocol.
_SIGNATURES = {
    'TINPUT': ('timed-int', '限时输入整数', 'iiis'),
    'TINPUTS': ('timed-text', '限时输入文本', 'isis'),
    'TINPUTNF': ('timed-int-nofocus', '无焦点限时输入整数', 'iiis'),
    'TINPUTSNF': ('timed-text-nofocus', '无焦点限时输入文本', 'isis'),
    'TONEINPUTS': ('timed-one-text', '限时单次输入文本', 'isis'),
}
TIMED_INPUTS = {key: (kind, word) for key, (kind, word, _) in _SIGNATURES.items()}
_WORDS = dict(TIMED_INPUTS.values())

# The markers carry no script data. They belong to the immediately following
# Interact and cannot turn an arbitrary host call into a wait.
WAIT_MARKERS = {'timed-int-nofocus': 'host.wait_no_focus', 'timed-text-nofocus': 'host.wait_no_focus',
                'timed-one-text': 'host.wait_one_text'}
WAIT_SETTINGS = {3: 'host.wait_display', 4: 'host.wait_options', 5: 'host.wait_mouse_options'}


def wait_marker(kind, values):
    if kind == 'timed-wait' and len(values) == 2 and values[1] == 1:
        return 'host.wait_expiry_only'
    return WAIT_MARKERS.get(kind)


def parse_timed_input(key, arg, symbols):
    if not (symbols.native and symbols.engine_ordered and key in _SIGNATURES):
        raise Unsupported('timed-input')
    signature = _SIGNATURES[key][2]
    fields = arguments(',' + arg)
    if not 2 <= len(fields) <= len(signature):
        raise Invalid('timed-input')
    values = []
    for field, expected in zip(fields, signature):
        text = expected == 's'
        value = expression(field, symbols, actual=text)
        if is_text(value) != text:
            raise Invalid('timed-input')
        values.append(value)
    return tuple(values)


def render_timed_input(kind, value):
    return _WORDS[kind] + ' ' + ', '.join(map(render, value))
