"""Ordered native expressions. Signatures describe operands, never evaluated values."""

# argument shapes, result, CanRestructure. LOG10 admits only the integer overload here.
SCALARS = {
    'HTML_STRINGLEN': (('s', 'si'), 'i', False),
    'HTML_GETPRINTEDSTR': (('i',), 's', False),
    'GETANIMETIMER': (('',), 'i', False),
    'COLOR_FROMNAME': (('s',), 'i', True),
    'GETKEYTRIGGERED': (('i',), 'i', False),
    'HTML_ESCAPE': (('s',), 's', False),
    'HTML_TOPLAINTEXT': (('s',), 's', False),
    'CONVERT': (('ii',), 's', True),
    'COLOR_FROMRGB': (('iii',), 'i', True),
    'PRINTCPERLINE': (('',), 'i', True),
    'CLIENTWIDTH': (('',), 'i', False),
    'LOG10': (('i',), 'i', True),
    'GETCHARA': (('i', 'ii'), 'i', False),
    'CHKDATA': (('i',), 'i', False),
    'FIND_CHARADATA': (('', 's'), 'i', False),
}

# Ordered, full-link-only host entry points. Not SCALARS or pure methods.
# Tuple layout matches binary_pack._EFFECTS: parameters, result, mode.
SYSTEM_EFFECTS = {
    'system.chkdata': ((1,), 1, 4),
    'system.check-save': ((1,), 0, 4),
    'system.save-live': ((1, 2), 0, 4),
    'system.save-global': ((), 0, 4),
    'system.title-globals': ((), 0, 4),
    'system.disable-input-macro': ((), 0, 4),
    'system.enable-input-macro': ((), 0, 4),
    'system.add-character': ((1,), 0, 4),
    'system.add-void-character': ((), 0, 4),
    'system.copy-character': ((1, 1), 0, 4),
    'system.delete-character': ((1,), 0, 4),
    'system.save-mark': ((1, 1), 0, 4),
    'system.character-no': ((1, 1), 0, 4),
}
MACRO_SOURCE = ('ERB/DLC/实用设置补丁/实用设置.ERB',
                '4c304a830000451fdf6d38f074e4989aed77be9d36931c2a8a894f4cd2955432')
INPUT_MACROS = {'DISABLE_INPUT_MACRO': 'disable-input-macro', 'ENABLE_INPUT_MACRO': 'enable-input-macro'}


def macro_site(action, line):
    # MACRO_PRESET_SET begins at 782. The next declaration starts at 831.
    return line == 823 if action == 'disable-input-macro' else (
        action == 'enable-input-macro' and 782 < line < 831 and line != 823)


IFRAND_EFFECTS = {f'host.ifrand.{n}': ((2,) + (1,) * n, 1, 4) for n in range(1, 31)}

# Native declaration and value queries, never expression parsing or writes.
VARIABLE_READS = frozenset(('EXISTVAR', 'GETVAR', 'GETVARS'))

# Command spellings with the same RESULT:0 effect as a checked integer call.
# VARSIZE must stay one-dimensional: higher ranks also write RESULT:1/2.
RESULT_QUERIES = frozenset(('VARSIZE', 'FINDELEMENT'))
GAME_RESULT_QUERIES = frozenset(('ISNUMERIC', 'TOINT', 'GETPALAMLV', 'MATCH'))

# (native head family, required and optional integer operands after the head)
ARRAY_QUERIES = {
    'MINARRAY': ('vector', 0, 2),
    'FINDLASTELEMENT': ('search', 1, 4),
    'INRANGEARRAY': ('row', 2, 4),
    'INRANGECARRAY': ('character', 2, 4),
}
from .w3_batch_caps_funcs import SYNTAX

SCALARS = SCALARS | SYNTAX | {'MOUSEB': (('',), 's', False)}
ORDERED_BUILTINS = frozenset(SCALARS) | ARRAY_QUERIES.keys()
LIVE_BUILTINS = frozenset(k for k, (_, _, fold) in SCALARS.items() if not fold) | {
    'MINARRAY', 'INRANGEARRAY', 'INRANGECARRAY',
}
