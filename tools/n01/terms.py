"""Typed IR operands for the closed N01 subset. No evaluation or host lookup."""
from __future__ import annotations

import re
from dataclasses import dataclass, fields, is_dataclass
from typing import NamedTuple

from .control_rules import ORDERED_SIZE_BANKS
from .builtin_rules import ARRAY_QUERIES, ORDERED_BUILTINS, SCALARS
from .w3_batch_caps_funcs import SQL_NAMES
from .expression_rules import BOUND_ARITY, FOLD_MIN, GUARD_MAX
from .format_rules import (ALIGNMENTS, FIELD_TYPES, INTEGER_CELL, MAX_WIDTH, MISPLACED_PREFIX,
                           OPEN_TEXT_CALL, TEXT_PARAMETER, WRAPPED_CELL)
from .index_rules import COLUMN_ALIASES, INTEGER_PRIMARIES, LIVE_COLUMNS
from .symbols import (BUILTINS, DT_METHODS, MAP_METHODS, EXPRESSION_BUILTINS, GAME_QUERIES, INSTRUCTION_METHODS, LETTER_BANKS,
                      NON_RESTRUCTURABLE_BUILTINS, PURE_BUILTINS, Shared, Symbols, _IDENTIFIER,
                      canonical_key, ordered_renames, rename_arg_defaults)


class Unsupported(ValueError):
    """Outside this dialect. Only fixed category names may be reported."""


class Invalid(ValueError):
    """Malformed within the supported subset."""


# VariableCode + VariableParser: LOCAL and ARG are function-relative arrays,
# not fresh call-frame temporaries. An omitted character owner requires explicit dialect evidence.
ARRAYS = frozenset('LOCAL ARG RESULT FLAG TFLAG TARGET MASTER ASSI PLAYER COUNT DAY TIME MONEY '
                   'SELECTCOM PREVCOM NEXTCOM ASSIPLAY ITEM GLOBAL UP DOWN PALAMLV EXPLV EJAC '
                   'NOITEM LOSEBASE ITEMSALES PBAND BOUGHT'.split()) | frozenset(LETTER_BANKS)
CHAR_ARRAYS = frozenset('BASE MAXBASE ABL TALENT EXP MARK PALAM CFLAG TCVAR RELATION EQUIP TEQUIP '
                        'SOURCE EX JUEL STAIN GOTJUEL NOWEX DOWNBASE CUP CDOWN'.split())
NAMES = frozenset('NAME CALLNAME NICKNAME MASTERNAME'.split())
STRINGS = frozenset('LOCALS ARGS RESULTS STR SAVESTR TSTR GLOBALS ABLNAME TALENTNAME TRAINNAME '
                    'ITEMNAME FLAGNAME TFLAGNAME CFLAGNAME EQUIPNAME BASENAME'.split())
# ConstantData.GetKeywordDictionary reuses tables, not necessarily dimensions.
KEYWORDS = {
    'EQUIPNAME': 'EQUIP', 'UP': 'PALAM', 'DOWN': 'PALAM', 'JUEL': 'PALAM', 'GOTJUEL': 'PALAM',
    'CUP': 'PALAM', 'CDOWN': 'PALAM', 'LOSEBASE': 'BASE', 'MAXBASE': 'BASE',
    'DOWNBASE': 'BASE', 'NOWEX': 'EX', 'ITEMSALES': 'ITEM', 'TRAINNAME': 'TRAIN',
}
# ConstantData.GetKeywordDictionary: only dimensions implemented by the
# native loader. Do not substitute GETNUM; it has different missing-key rules.
_KEYWORD_AXIS = {'ITEM': 0, 'FLAG': 0, 'EQUIP': 1, 'TALENT': 1, 'CFLAG': 1, 'BASE': 1, 'MAXBASE': 1}
# Ordered imports bind these live engine cells, never metadata sampled at import.
SYSTEM_SCALARS = {
    'int': frozenset('GAMEBASE_VERSION LASTLOAD_VERSION'.split()),
    'str': frozenset('GAMEBASE_TITLE GAMEBASE_INFO GAMEBASE_YEAR DRAWLINESTR WINDOW_TITLE'.split()),
}
READONLY = (frozenset('CHARANUM LINECOUNT ISTIMEOUT LASTLOAD_NO ITEMPRICE'.split())
            | SYSTEM_SCALARS['int'] | (SYSTEM_SCALARS['str'] - {'WINDOW_TITLE'}))
NUMBER = re.compile(r'0|[1-9][0-9]{0,18}')
BINARY_POWER = re.compile(r'1[pP](?:[0-9]|[1-5][0-9]|6[0-2])')
DECIMAL_POWER = re.compile(r'([1-9][0-9]{0,15})[eE]([0-9]|1[0-5])')
NAME = re.compile(r'[^\W\d][\w？]*')
# From OperatorCode's priority mask; equal priority reduces left-to-right.
LEVEL = {op: level for level, group in enumerate((
    '&& || ^^ !& !|', '& | ^', '== !=', '< > <= >=', '<< >>', '+ -', '* / %'), 1) for op in group.split()}
QUOTED = re.compile(r'"[^"\\\r\n]*"')
_STRING = re.compile(r'"(?:[^"\\\r\n]|\\[^\r\n])*"')
TOKEN = re.compile(_STRING.pattern + r'|[\w？]+（[\w？]+）|[\w？]+|&&|\|\||==|!=|<=|>=|<<|>>|\+\+|--|!&|!\||\^\^|[^ \t]')


_FORM_START = ('@"', r'\@')


def _quoted_end(text: str, start: int, level: int = 0) -> int:
    """Exclusive end of a string, @-form or conditional operand. Scan boundaries; do not unescape."""
    if text[start] == '"':
        match = _STRING.match(text, start)
        if not match:
            raise Invalid('argument-boundary')
        return match.end()
    if level >= 16:
        raise Unsupported('complexity')
    pos = start + 2
    if text[start] == '\\':  # A standalone yen-at is also a string operand in Analyse.
        return _conditional_parts(text, pos, level + 1)[1]
    while pos < len(text):
        ch = text[pos]
        if ch == '"':
            return pos + 1
        if ch == '\\':
            if text.startswith(r'\@', pos):
                pos = _conditional_parts(text, pos + 2, level + 1)[1]
                continue
            pos += 2
        elif ch in '%{':
            pos = interpolation_end(text, pos, level + 1) + 1
        else:
            pos += 1
    raise Invalid('argument-boundary')


def interpolation_end(text: str, start: int, level: int = 0) -> int:
    """ff3ce7e Analyse: a percent inside parentheses is modulo, not the terminator."""
    closing = '%' if text[start] == '%' else '}'
    pos = start + 1
    depth = 0
    while pos < len(text):
        ch = text[pos]
        if ch == '"' or text.startswith(_FORM_START, pos):
            pos = _quoted_end(text, pos, level)
            continue
        if ch == closing and not depth:
            return pos
        if ch == '(':
            depth += 1
        elif ch == ')':
            depth -= 1
            if depth < 0:
                raise Invalid('parentheses')
        elif ch in '{};':
            raise Invalid('format-delimiter')
        elif ch in '[]\\':
            raise Unsupported('format-mode')
        pos += 1
    raise Invalid('format-delimiter')


def _expression_tokens(text: str, symbols: Symbols) -> list[str]:
    if '@"' not in text and r'\@' not in text and text.isascii():
        return TOKEN.findall(text)
    tokens = []
    pos = 0
    while match := TOKEN.search(text, pos):
        if text.startswith(_FORM_START, match.start()):
            pos = _quoted_end(text, match.start())
            tokens.append(text[match.start():pos])
        elif (word := _IDENTIFIER.match(text, match.start())) and (
                (tokens and tokens[-1] == ':') or
                (word.end() > match.end() and (symbols.constant(word[0]) is not None
                    or symbols.engine_ordered and canonical_key(word[0]) in symbols.private
                    or symbols.game and (symbols.has_shared(word[0]) or word[0].casefold() in symbols.methods)))):
            # Consume a whole CSV subscript or an exact, proven constant. Keep
            # the spelling until parsing; never splice its value into the text.
            tokens.append(word[0])
            pos = word.end()
        else:
            tokens.append(match[0])
            pos = match.end()
    return tokens


def _unquote(text: str) -> str:
    # LexicalAnalyzer.ReadString (ff3ce7e), before the regex engine sees the pattern.
    escapes = {'s': ' ', 'S': '\u3000', 't': '\t', 'n': '\n', 'e': r'\e'}
    return re.sub(r'\\(.)', lambda m: escapes.get(m[1], m[1]), text[1:-1])


class Index(NamedTuple):
    # Parentheses give the index a new expression scope (including nested colons).
    value: Operand

    def __str__(self) -> str:
        return '(' + render(self.value) + ')'


class PostIncrementIndex(NamedTuple):
    # Destination only. SET evaluates the formatted RHS before this axis.
    counter: Slot

    def __str__(self) -> str:
        return '(' + self.counter.bank + '++)'


class KeywordIndex(NamedTuple):
    value: Slot

    def __str__(self) -> str:
        return '(' + self.value.render() + ')'


class Slot(NamedTuple):
    bank: str
    indices: tuple[int | str | Index | KeywordIndex | PostIncrementIndex, ...]

    def render(self) -> str:
        return ':'.join((self.bank, *map(str, self.indices)))


class _NameReadSlot(Slot):
    # A direct text cell, not a FINDELEMENT array head or dynamic target.
    __slots__ = ()


class _PriceSlot(Slot):
    # Context-checked reads only; encoded as Slot, never added to writable ARRAYS.
    __slots__ = ()


class SharedTextSlot(Slot):
    # Type evidence only. Encoded as Slot; the packet declaration supplies the type.
    __slots__ = ()


@dataclass(frozen=True, slots=True)
class BorrowedIntVector:
    # Linked procedure actual. Never encode an element access as an array identity.
    bank: str


@dataclass(frozen=True, slots=True)
class BorrowedTextVector:
    bank: str


class BareActuals(tuple):
    # Position evidence only. An indexed variable is not a bare argument.
    def __new__(cls, values, bare, indexed=()):
        result = super().__new__(cls, values)
        result.bare = frozenset(bare)
        result.indexed = frozenset(indexed)  # Literal subscripts, never bare or inferred from a value.
        return result


class BareFirst(tuple):
    # Lexical evidence only; the first slot remains by value until binding.
    __slots__ = ()


class BareSlot(Slot):
    # A verified reference renders without :0; no extra wire field.
    __slots__ = ()

    def render(self) -> str:
        return self.bank


class BareTextSlot(BareSlot, SharedTextSlot):
    __slots__ = ()


@dataclass(frozen=True, slots=True)
class Expr:
    op: str
    args: tuple[Operand, ...]


@dataclass(frozen=True, slots=True)
class Draw:
    # Preserve exactly one draw at this position; do not sample or fold it.
    bound: int
    modulo: int | None = None


@dataclass(frozen=True, slots=True)
class RandomIndex:
    bound: Operand


@dataclass(frozen=True, slots=True)
class RandomRange:
    # The host reads low, then high, then checks the interval and draws once.
    low: int | Slot | Builtin
    high: Operand


@dataclass(frozen=True, slots=True)
class Method:
    name: str
    # None is a positional omission only until the package linker runs.
    args: tuple[Operand | None, ...]


@dataclass(frozen=True, slots=True)
class TextMethod(Method):
    """An expression call with all Method binding checks and a string result."""


@dataclass(frozen=True, slots=True)
class Literal:
    text: str


@dataclass(frozen=True, slots=True)
class StyleRead:
    name: str


@dataclass(frozen=True, slots=True)
class CsvText:
    number: int | Slot
    index: int | Slot


@dataclass(frozen=True, slots=True)
class GetNum:
    bank: str
    key: Operand


@dataclass(frozen=True, slots=True)
class Builtin:
    name: str
    args: tuple[Operand | None, ...]  # Only FINDELEMENT's fourth argument may be absent.


@dataclass(frozen=True, slots=True)
class Choice:
    test: Operand
    yes: Operand
    no: Operand


@dataclass(frozen=True, slots=True)
class TextChoice:
    # Not a Choice subclass: neither stable_index nor the EXP axis admits this node.
    test: Operand
    yes: Operand
    no: Operand


@dataclass(frozen=True, slots=True)
class ConditionalText:
    test: Operand
    yes: Format | str
    no: Format | str

    def render(self) -> str:
        def arm(value):
            return (value if isinstance(value, Format) else Format((value,))).render(arm=True)
        return r'\@' + render(self.test) + '?' + arm(self.yes) + '#' + arm(self.no) + r'\@'


Operand = int | Slot | Expr | Draw | RandomIndex | RandomRange | Method | Literal | StyleRead | CsvText | GetNum | Builtin | Choice | TextChoice | ConditionalText
TEXT_BANKS = frozenset('RESULTS LOCALS ARGS STR SAVESTR TSTR GLOBALS CSTR'.split())
_TEXT_RESULTS = frozenset({'host.menu.pop', 'host.xml.9', 'host.xml.10', 'host.xml.15', 'host.xml.16', 'GETTIMES', 'SUBSTRING', 'SUBSTRINGU', 'TOSTR', 'REPLACE', 'TOUPPER', 'CHARATU', 'GETFONT',
                           'GETDOINGFUNCTION', 'GETDISPLAYLINE', 'SPLIT_ITEM', 'STRJOIN', 'closed.getvars', 'GETVARS', 'host.dt_ids',
                           'format.integer', 'format.text', 'BARSTR', 'CURRENTALIGN', 'GETLINESTR', 'CSVCSTR',
                           'CSVNAME', 'CSVNICKNAME', 'CSVMASTERNAME', 'TOLOWER', 'TOHALF', 'MOUSEB', 'W52_ERD_TALENT', 'ERDNAME',
                           'CSVCALLNAME', 'ESCAPE', 'MONEYSTR', 'TOFULL', 'UNICODE', 'GETCONFIGS'}) | frozenset(
    name for name, (_, result, _) in SCALARS.items() if result == 's') | frozenset(
    f'frame.{life}.{kind}.{op}' for life in 'sd' for kind in 'is' for op in ('join', 'joinrest'))
# ff3ce7e Creator.Method.cs: fixed signatures have no holes or floats.
# Additional scalar methods are visible only in the ordered game profile.
_GAME_SCALARS = {
    **dict.fromkeys('CBRT LOG EXPONENT SIN COS TAN ASIN ACOS ATAN FLOOR CEIL ROUND UNCHECKED_NEG GETSPCHARA'.split(), ('i',)),
    **dict.fromkeys(('UNCHECKED_ADD', 'UNCHECKED_SUB', 'UNCHECKED_MUL'), ('ii',)),
    'BARSTR': ('iii',), 'CURRENTALIGN': ('',), 'PRINTCLENGTH': ('',),
    'UNICODEBYTE': ('s',), 'GETLINESTR': ('s',),
    'ERDNAME': ('ii', 'iii', 'si', 'sii'),  # source variable identity, not a by-value scalar
    'EXISTVAR': ('s', 'si'),  # declaration query only; no runtime name parser
}
_SIGNATURES = {
    **_GAME_SCALARS,
    'STRFINDU': ('ss', 'ssi'), 'UNICODE': ('i',), 'SPRITEHEIGHT': ('s',), 'SPRITEWIDTH': ('s',),
    'EXISTCSV': ('i', 'ii'), 'SPRITECREATED': ('s',), 'ESCAPE': ('s',), 'MONEYSTR': ('i', 'is'), 'TOFULL': ('s',),
    'SQRT': ('i',), 'SIGN': ('i',), 'POWER': ('ii',), 'CSVABL': ('ii', 'iii'), 'CSVBASE': ('ii', 'iii'),
    'CSVCFLAG': ('ii', 'iii'), 'CSVCALLNAME': ('i', 'ii'), 'GCREATED': ('i',),
    'GETPALAMLV': ('ii',), 'CHKFONT': ('s',), 'CSVEXP': ('ii', 'iii'), 'LINEISEMPTY': ('',),
    'CSVMARK': ('ii', 'iii'), 'CSVRELATION': ('ii', 'iii'), 'CSVEQUIP': ('ii', 'iii'), 'CSVJUEL': ('ii', 'iii'),
    'CSVNAME': ('i', 'ii'), 'CSVNICKNAME': ('i', 'ii'), 'CSVMASTERNAME': ('i', 'ii'),
    'TOLOWER': ('s',), 'TOHALF': ('s',), 'GETEXPLV': ('ii',),
    'GETBGCOLOR': ('',), 'GETDEFBGCOLOR': ('',), 'GETFOCUSCOLOR': ('',), 'ISSKIP': ('',), 'MESSKIP': ('',),
    'CURRENTREDRAW': ('',), 'GETFONT': ('',), 'GETDEFCOLOR': ('',), 'GETMILLISECOND': ('',),
    'TOUPPER': ('s',), 'CHARATU': ('si',), 'STRLENSU': ('s',),
    'STRCOUNT': ('ss',), 'STRLENS': ('s',), 'STRFIND': ('ss', 'ssi'), 'TOSTR': ('i', 'is'),
    'SUBSTRING': ('s', 'si', 'sii'), 'SUBSTRINGU': ('s', 'si', 'sii'),
    'TOINT': ('s',), 'ISNUMERIC': ('s',), 'REPLACE': ('sss',),
    'ABS': ('i',), 'LIMIT': ('iii',), 'INRANGE': ('iii',), 'GETBIT': ('ii',),
}

# Closed in-memory METHOD statements. 'm' is a checked private 5x5 window,
# expanded to by-value integers before encoding, never a package reference.
GRAPHICS = {
    **dict.fromkeys(('cbgclear', 'cbgclearbutton', 'cbgremovebmap'), ('',)),
    **dict.fromkeys(('gdispose', 'cbgsetbmapg'), ('i',)),
    **dict.fromkeys(('cbgremoverange', 'gclear', 'gclearlowalpha', 'gsetbrush'), ('ii',)),
    **dict.fromkeys(('gcreate', 'gsetpen', 'gdashstyle'), ('iii',)),
    **dict.fromkeys(('cbgsetg', 'gsetcolor', 'grotate'), ('iiii',)),
    **dict.fromkeys(('gfillrectangle', 'gdrawline', 'gdrawgwithmask'), ('iiiii',)),
    **dict.fromkeys(('gdrawstring', 'gdrawtext'), ('is', 'isii')),
    **dict.fromkeys(('cbgsetsprite', 'cbgsetcimg'), tuple('s' + 'i' * n for n in range(7)) + ('siiiiiim',)),
    'gsetfont': ('isi', 'isii'), 'cbgsetbuttonsprite': ('issiii', 'issiiis'),
    'gdrawg': ('i' * 10, 'i' * 10 + 'm'), 'sprite-dispose': ('s',),
    'gdraw-sprite': ('is', 'isii', 'isiiii', 'isiiiim'),
}


def graphics_operands(kind, value):
    args = () if value is None else value if type(value) is tuple else (value,)
    shape = next((s for s in GRAPHICS[kind] if len(s) == len(args)), None)
    if shape is None:
        raise ValueError('SPEC_CONFLICT: graphics arity ' + kind)
    return 'gfx.' + kind + '.' + (shape or '0'), shape, args


# Only by-value, non-writing native handlers. Being parseable (e.g. GETTIME,
# CHKDATA or a reference query) is not itself permission to run as Expr 7.
_PURE_SHAPES = {
    **{k: v for k, v in _GAME_SCALARS.items() if k not in ('ERDNAME', 'EXISTVAR')},
    'VARSIZE': ('s', 'si'),
    'EXISTVAR': ('s',), 'GETVAR': ('s',), 'GETVARS': ('s',),
    **{name: _SIGNATURES[name] for name in (
        'STRFINDU UNICODE SPRITEHEIGHT SPRITEWIDTH EXISTCSV SPRITECREATED ESCAPE MONEYSTR TOFULL '
        'SQRT SIGN POWER CSVABL CSVBASE CSVCFLAG CSVCALLNAME CHKFONT GETPALAMLV CSVEXP LINEISEMPTY '
        'CSVMARK CSVRELATION CSVEQUIP CSVJUEL CSVNAME CSVNICKNAME CSVMASTERNAME TOLOWER TOHALF GETEXPLV '
        'GETBGCOLOR GETDEFBGCOLOR GETFOCUSCOLOR ISSKIP MESSKIP CURRENTREDRAW GETFONT GETDEFCOLOR '
        'TOUPPER CHARATU STRLENSU STRCOUNT STRLENS STRFIND TOSTR SUBSTRING SUBSTRINGU TOINT ISNUMERIC '
        'REPLACE ABS LIMIT INRANGE GETBIT').split()},
    **{name: SCALARS[name][0] for name in (
        'HTML_STRINGLEN HTML_GETPRINTEDSTR COLOR_FROMNAME HTML_ESCAPE HTML_TOPLAINTEXT CONVERT '
        'COLOR_FROMRGB PRINTCPERLINE CLIENTWIDTH LOG10 GETCHARA').split()},
    'ENCODETOUNI': ('s', 'si'), 'CSVTALENT': ('ii', 'iii'), 'CSVCSTR': ('ii', 'iii'),
    'GETCONFIG': ('s',), 'GETCONFIGS': ('s',),
    'EXISTSOUND': ('s',), 'EXISTFUNCTION': ('s', 'si'),
    'MOUSEB': ('',), 'W52_ERD_TALENT': ('i',),
    'CLIENTHEIGHT': ('',), 'GETPLATFORM': ('',), 'MIN': ('ii',), 'MAX': ('ii',),
}
_VARIADIC = {'MIN', 'MAX', 'GROUPMATCH', 'NOSAMES', 'ALLSAMES'}


def pure_wire(value):
    # Keep v1 primary spellings. Overloads must coexist in one grant set.
    name = value.name
    shapes = _PURE_SHAPES.get(name)
    if name not in _VARIADIC and (not shapes or len(shapes) == 1):
        return name
    kinds = ''.join('s' if is_text(a) else 'i' for a in value.args)
    return name if shapes and kinds == shapes[0] else name + '.' + kinds


# Str1DConstantToken declarations in the pinned engine's VariableData.
# These columns have one integer axis, including the two CDFLAG labels.
_SEARCH_NAMES = frozenset((
    'TALENTNAME EXPNAME MARKNAME PALAMNAME ITEMNAME TRAINNAME SOURCENAME EXNAME EQUIPNAME '
    'TEQUIPNAME FLAGNAME TFLAGNAME CFLAGNAME TCVARNAME CSTRNAME STAINNAME CDFLAGNAME1 '
    'CDFLAGNAME2 STRNAME TSTRNAME SAVESTRNAME GLOBALNAME GLOBALSNAME DAYNAME TIMENAME '
    'MONEYNAME'
).split())
CSV_NAME_BANKS = _SEARCH_NAMES | {'ABLNAME', 'BASENAME'}

# Query grants bind the method AND the audited system bank. A caller
# supplies only values, never a variable name or a writable reference.
_QUERY_ARRAYS = frozenset('ITEM TARGET FLAG TFLAG GLOBAL RESULT UP DOWN'.split())
QUERY_TEXT_VECTORS = CSV_NAME_BANKS | {'RESULTS'}
_QUERY_SIZES = _QUERY_ARRAYS | CHAR_ARRAYS | QUERY_TEXT_VECTORS | {'STR', 'TSTR', 'SAVESTR'}
_QUERY_START = {
    'SUMCARRAY': 1, 'MAXCARRAY': 1,
    'MATCH': 2, 'CMATCH': 2, 'FINDCHARA': 2, 'FINDELEMENT': 2,
    'INRANGEARRAY': 3, 'INRANGECARRAY': 3,
}


ERH_COLUMN_SUM = 'query.SUMCARRAY.初期貞操.0'


def query_signature(wire):
    if wire == ERH_COLUMN_SUM:
        return (1, 1), 1
    parts = wire.split('.')
    if len(parts) != 4 or parts[0] != 'query' or parts[3] not in ('0', '1', '2', '3'):
        return None
    _, op, bank, count = parts
    bounds = (1,) * int(count)
    if bank in QUERY_TEXT_VECTORS and op in ('FINDELEMENT', 'FINDLASTELEMENT'):
        return (*bounds, 1, 2), 1
    if count == '3':
        return None
    if bank in QUERY_TEXT_VECTORS and op == 'MATCH':
        return (*bounds, 1, 2), 1
    if op == 'VARSIZE' and bank in _QUERY_SIZES and not bounds:
        return (), 1
    if op in ('SUMCARRAY', 'MAXCARRAY', 'INRANGEARRAY', 'INRANGECARRAY') and bank in CHAR_ARRAYS:
        # E resolves the range first, then the variable head, then any thresholds.
        return (*bounds, 1, 1, *((1, 1) if op.startswith('INRANGE') else ())), 1
    if op in ('CMATCH', 'FINDCHARA') and bank in CHAR_ARRAYS | NAMES | {'NO', 'CSTR'}:
        axes = (1,) if bank in NAMES or bank == 'NO' else (1, 1)
        return (*bounds, *axes, 2 if bank in NAMES or bank == 'CSTR' else 1), 1
    if op in ('SUMARRAY', 'FINDELEMENT', 'MATCH') and bank in _QUERY_ARRAYS | CHAR_ARRAYS:
        axes = (1, 1) if bank in CHAR_ARRAYS else (1,)
        return (*bounds, *axes, *((1,) if op != 'SUMARRAY' else ())), 1
    return None


def _native_range(name, args, symbols):
    if (name not in _QUERY_START or symbols.author_source or not args or type(args[0]) is not Slot
            or _index_shadowed(name, symbols) or _index_shadowed(args[0].bank, symbols)):
        return False
    return query_signature(f'query.{name}.{args[0].bank}.2') is not None


# A bounded postfix shape, not expression text. Leaves are v1 values;
# E owns every intermediate operation and the final integer conversion.
_FP_OPS = {'+': 'a', '-': 's', '*': 'm', '/': 'q', 'POWER': 'p',
           'ROUND': 'r', 'CEIL': 'c', 'FLOOR': 'f'}


def _float_set(tree, *, decimals=0):
    leaves = []

    def shape(term):
        if type(term) is Builtin and term.name == 'fp.d':
            leaves.append(term.args[0])
            return 'd'
        if decimals:
            # Only the decimal-connected arithmetic belongs to the double helper.
            # Keep each integer subtree intact (division, lazy arms, calls and reads).
            name = term.op if isinstance(term, Expr) else term.name if isinstance(term, Builtin) else None
            if name in _FP_OPS:
                start = len(leaves)
                children = ''.join(map(shape, term.args))
                if 'd' in children:
                    if name in ('+', '-') and len(term.args) == 1:
                        return children + ('n' if name == '-' else '')
                    return children + _FP_OPS[name]
                del leaves[start:]
            if term is None or is_text(term):
                raise Unsupported('float-operand')
            leaves.append(term)
            return 'i'
        if isinstance(term, (Expr, Builtin)):
            if isinstance(term, Expr) and term.op in ('+', '-') and len(term.args) == 1:
                return shape(term.args[0]) + ('n' if term.op == '-' else '')
            if isinstance(term, Builtin) and term.name not in _FP_OPS:
                raise Unsupported('float-operand')
            op = _FP_OPS.get(term.op if isinstance(term, Expr) else term.name)
            if not op or len(term.args) != (1 if op in 'rcf' else 2):
                raise Unsupported('float-operation')
            return ''.join(map(shape, term.args)) + op
        # A later actual must not run a method or fault before an earlier POW.
        if not (type(term) is int or type(term) is Slot and not is_text(term)
                and term.bank in ('ARG', 'LOCAL') and len(term.indices) == 1 and type(term.indices[0]) is int):
            raise Unsupported('float-operand')
        leaves.append(term)
        return 'i'

    wire = ('ft.' if decimals else 'fp.') + shape(tree)
    if (decimals and wire.count('d') != decimals) or not pure_signature(wire):
        raise Unsupported('float-expression')
    return Builtin(wire, tuple(leaves))


def pure_signature(wire):
    if wire == 'format.text':
        return (2, 1, 1), 2
    if wire == 'format.integer':
        return (1, 1, 1), 2
    if (wire.startswith('getnum.') and wire[7:] in _GETNUM_TABLES or
            wire.startswith('keyword.') and wire[8:] in _KEYWORD_AXIS.keys() | LIVE_COLUMNS.keys()):
        return (2,), 1
    if wire.startswith(('fp.', 'ft.')):
        if len(wire) > 67 or 'd' not in wire[3:]:
            return None
        params = []
        depth = 0
        for op in wire[3:]:
            if op in 'id':
                params.append(1 if op == 'i' else 2)
                depth += 1
            elif op in 'asmqp' and depth >= 2:
                depth -= 1
            elif op not in 'rcfn' or not depth:
                return None
        return (tuple(params), 1) if depth == 1 else None
    if wire.startswith('query.'):
        return query_signature(wire)
    name, dot, kinds = wire.partition('.')
    shapes = _PURE_SHAPES.get(name, ())
    if not dot:
        if not shapes:
            return None
        kinds = shapes[0]
    elif name in ('MIN', 'MAX'):
        if not 1 <= len(kinds) <= 256 or kinds == 'ii' or set(kinds) != {'i'}:
            return None
    elif name in _VARIADIC:
        if not 2 <= len(kinds) <= 256 or set(kinds) not in ({'i'}, {'s'}):
            return None
    elif kinds not in shapes[1:]:
        return None
    return tuple(2 if c == 's' else 1 for c in kinds), 2 if name in _TEXT_RESULTS else 1


# Verified non-character 1D heads only (VariableData and VariableCode).
# ff3ce7e VariableData: Str1DConstantToken arrays for search heads and literal
# VARSIZE. Direct read-only cells have separate admission checks.
_NAME_READS = _SEARCH_NAMES - STRINGS
_SEARCH_ARRAYS = _SEARCH_NAMES | (TEXT_BANKS - {'CSTR'}) | {'ABLNAME', 'BASENAME', 'FLAG', 'TFLAG', 'LOCAL', 'ARG', 'RESULT', 'TARGET', 'ITEM'}
_GETNUM_BANKS = frozenset('TALENT ABL EXP PALAM MARK BASE EQUIP TEQUIP FLAG TFLAG CFLAG TCVAR '
                          'SOURCE EX STAIN CSTR ITEM TRAINNAME'.split())
# ConstantData uses day.csv for DAY and the PALAM dictionary for JUEL.
# Keep the variable codes distinct and don't add new VARSIZE heads.
_GETNUM_TABLES = _GETNUM_BANKS | {'DAY', 'JUEL'}


# The table grammar excludes reference destinations, odd name/value lists and
# both Float methods. DT_SELECT consumes DataTable filters, not SQL commands.
_DT_SHAPES = {
    **dict.fromkeys(('DT_CREATE', 'DT_EXIST', 'DT_RELEASE', 'DT_CLEAR', 'DT_COLUMN_LENGTH',
                     'DT_COLUMN_NAMES', 'DT_ROW_LENGTH', 'DT_TOXML'), 's'),
    'DT_NOCASE': 'si', 'DT_ROW_REMOVE': 'si', 'DT_COLUMN_ADD': 'ss(?:[is]i?)?',
    'DT_COLUMN_EXIST': 'ss', 'DT_COLUMN_REMOVE': 'ss',
    'DT_ROW_ADD': 's(?:s[is])*', 'DT_ROW_SET': 'si(?:s[is])*',
    'DT_CELL_GET': 'sisi?', 'DT_CELL_GETS': 'sisi?', 'DT_CELL_ISNULL': 'sisi?',
    'DT_CELL_SET': 'sis(?:[is]i?)?', 'DT_SELECT': 's{1,3}', 'DT_FROMXML': 'sss',
}


_MAP_SHAPES = {
    **dict.fromkeys(('MAP_CREATE', 'MAP_EXIST', 'MAP_RELEASE', 'MAP_CLEAR', 'MAP_SIZE', 'MAP_TOXML'), 's'),
    **dict.fromkeys(('MAP_GET', 'MAP_HAS', 'MAP_REMOVE', 'MAP_MERGE', 'MAP_FROMXML'), 'ss'),
    **dict.fromkeys(('MAP_SET', 'MAP_REMOVEIF', 'MAP_FINDKEY'), 'sss'),
    'MAP_TOSTRING': 's{1,3}', 'MAP_FROMSTRING': 's{2,4}', 'MAP_GETKEYS': 'si?', 'MAP_VALUES': 'si?',
}
_MAP_TEXT = {'MAP_GET', 'MAP_GETKEYS', 'MAP_VALUES', 'MAP_TOSTRING', 'MAP_TOXML', 'MAP_FINDKEY'}


def map_writes(wire: str):
    # E's WriteStringResults falls back to RESULTS on a failed destination
    # write; enumerate both targets before opening the host capability.
    if wire == 'map.MAP_FINDKEY.sss':
        return {'write.RESULT'}
    if wire.startswith(('map.MAP_GETKEYS.si', 'map.MAP_VALUES.si')):
        parts = wire.split('.')
        return {'write.RESULT', 'write.RESULTS'} | ({'write.' + parts[3]} if len(parts) == 4 else set())
    return set()


# Closed SQL sites. No database path or SQL text is a service argument.
QOL_SITES = {
    'graphquery': ('qol_graph_query', '', 'fee3a3e34b3494c4f51bac47568eb86935c4ef319ad9e79425807e721dea2d1a', (), {}),
    'csv': ('CSV', 'MOB_TR', '8c237ea07dbc8aa82ebf787c0409288b79da1fdd214d1ed3f41ca5cbfce9ab7a', (), {}),
    'item': ('qol_item', 'QOL_ITEM_INIT', '168f72077251531f332b3a46a6157092bc8ad260f4579a0d0b2cb5595835f6b8', (64, 65, 66), {67: 'LOCALS'}),
    'pharma': ('qol_PHARMACY', 'QOL_PHARMACY_INIT', 'bfdb0a05f66ede5d2d10b75a5e0667beb194cd63ac6a3fb4da24ae2a9382ddee', (89, 90, 91, 92), {93: 'LOCALS'}),
    'dish': ('qol_dish', 'QOL_DISH_INIT', 'e02ac34241c629fea0ee6fb788cab900e68346d1602b5baeeda667317de0f00d', (112, 113, 114), {116: 'LOCALS'}),
    'mushi': ('qol_mushi', 'QOL_MUSHI_INIT', '4943df21c2efb36c8c54f6b962c04eaa67ae113e59f3ed5984475de323fecaf2', (76, 77, 78), {79: 'LOCALS'}),
    'wood': ('qol_wood', 'QOL_WOOD_INIT', '0f5f267c10c48648cd3f44c9a1d7a9f5b4f7b18da598e6324b89689c7d80282c', (72, 73, 74), {75: 'LOCALS'}),
    'fish': ('qol_fish', 'QOL_FISH_INIT', '5d383c341fe96f5447d750b3cb213b681d513c1f4964011462f66c7cf3704634', (96, 97, 106), {98: 'L_SCHEMA', 111: 'L_DATA'}),
    'graph': ('qol_graph_init', 'GRAPH_DB_INIT', 'd4596a29a017f9b68ab4cefa6ee6a4e53782683cadeae351070c52f239130426', (37, 39, 41, 43, 45, 47), {49: 'LOCALS'}),
    'img': ('qol_tachie', 'IMG_SQL_INIT', '02d22b158f1891f00292226a292bbd2b02c8f3a358ad1339abb4adeda6d2cd10', (35,), {}),
    'portrait': ('qol_portrait_map', 'PORTRAIT_MAP_INIT', '22cfa27ccca2cfce51be3786833a930d41b5de1a3bf74a6fe6966d86dd7ec4e1', (41, 42), {}),
    'card': ('qol_card', 'QOL_CARD_INIT', '7376060db4f4306eedcb4d83b2e3ea8ec0a4bb26650c17dd09d99a09c03917a8', (49, 53), {54: 'L_VER'}),
}
QOL_INSERTS = {'item': (99, 'isssssiss'), 'mushi': (114, 's'*20), 'wood': (106, 's'*9),
               'fish': (140, 's'*14), 'dish': (147, 's'*13)}
_QOL_SIGNATURES = {f'qol.{key}.{line}': ((), 2 if line in queries else 1, 4)
                   for key, (_, _, _, fixed, queries) in QOL_SITES.items() for line in (*fixed, *queries)}
_QOL_SIGNATURES.update({f'qol.{key}.{line}': (tuple(2 if c == 's' else 1 for c in types), 1, 4)
                        for key, (line, types) in QOL_INSERTS.items()})


QOL_TABLES = {'qol.img.35': 'd88d33a65a2b1349860bc83649b09d0862ac60da2658746ef6ba82b29c475bca',
              'qol.portrait.41': '29c4c3591f01421ec4fc6d554a1ee8194982c29b33f64ddfae871020526a3414',
              'qol.card.49': '198d34202b89c957d2cf42507ef1746ea00da580b4218902048e21fec9bf8f76'}
QOL_TABLES['qol.card.159'] = QOL_TABLES['qol.card.49']


# Original owner, parameter types, result, bound operands (None: explicit @N tail).
QOL_COMMANDS = {
    'qol.pharma.385': ('QOL_INGREDIENTS_FOR_RECIPE', 'ii', 2, ('PRODUCT_ID', 'RECIPE_NUM')),
    'qol.pharma.462': ('QOL_PHARMACY_RANK', 'i', 1, ('ARG:0',)),
    **{f'qol.pharma.{row}': ('QOL_CraftingDeny', 'i', 2, ('R_ID',)) for row in (492, 495, 497)},
    **{f'qol.pharma.{row}': ('QOL_RECIPE_DATA', 'ii', 2 if row == 433 else 1, ('PRODUCT_ID', 'RECIPE_NUM'))
       for row in (433, 443, 445, 447)},
    'qol.graphquery.42': ('MOVEMENT_DISTANCE', 'sss', 1, ('TOSTR(L_MAPID)', 'TOSTR(START_POSITION % 100)', 'TOSTR(END_POSITION % 100)')),
    'qol.graphquery.336': ('GRAPH_NODE_EXISTS', 'ss', 1, ('TOSTR(GET_MAPID(PLACE))', 'TOSTR(PLACE % 100)')),
    **{f'qol.graphquery.{row}': ('GRAPH_DB_DEBUG_DUMP', '', 1, ()) for row in (351, 357, 360)},
    'qol.graphquery.354': ('GRAPH_DB_DEBUG_DUMP', 's', 1, ('TOSTR(GRAPH_UNREACHABLE)',)),
    'qol.card.159': ('QOL_CARD_LOAD_DEFS', '', 1, ()),
    'qol.card.163': ('QOL_CARD_LOAD_DEFS', '', 1, ()),
    'qol.card.164': ('QOL_CARD_LOAD_DEFS', '', 2, ()),
    'qol.card.188': ('QOL_CARD_LOAD_DEFS', '', 1, ()),
    'qol.card.189': ('QOL_CARD_LOAD_DEFS', 'i', 1, ('L_READER',)),
    'qol.card.190': ('QOL_CARD_LOAD_DEFS', 'i', 1, ('L_READER',)),
    'qol.card.194': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.195': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.196': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.197': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.198': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.199': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.200': ('QOL_CARD_LOAD_DEFS', 'i', 1, ('L_READER',)),
    'qol.card.201': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.202': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.203': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.204': ('QOL_CARD_LOAD_DEFS', 'i', 2, ('L_READER',)),
    'qol.card.205': ('QOL_CARD_LOAD_DEFS', 'i', 1, ('L_READER',)),
    'qol.card.206': ('QOL_CARD_LOAD_DEFS', 'i', 1, ('L_READER',)),
    'qol.card.207': ('QOL_CARD_LOAD_DEFS', 'i', 1, ('L_READER',)),
    'qol.card.208': ('QOL_CARD_LOAD_DEFS', 'i', 1, ('L_READER',)),
    'qol.card.219': ('QOL_CARD_LOAD_DEFS', 'i', 1, ('L_READER',)),
    'qol.csv.247': ('MOB_TR', 's', 2, ('MOB_SEGS:MOB_I',)),
    'qol.fish.105': ('QOL_FISH_INIT', '', 1, ()),
    'qol.fish.107': ('QOL_FISH_INIT', 's', 1, ('@"{QOL_FISH_SCHEMA_VERSION}"',)),
    'qol.fish.152': ('QOL_FISH_DATA_REGISTER', '', 1, ()),
    'qol.fish.430': ('QOL_FISH_DATA_REGISTER', 's', 1, ('@"{NOW_VERSION}"',)),
    'qol.fish.431': ('QOL_FISH_DATA_REGISTER', '', 1, ()),
    'qol.fish.432': ('QOL_FISH_DATA_REGISTER', '', 1, ()),
    'qol.fish.445': ('QOL_FISH_HAS_DATA', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.458': ('QOL_FISH_GET_NAME', 's', 2, ('TOSTR(F_ID)',)),
    'qol.fish.477': ('QOL_FISH_GET_SIZE', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.478': ('QOL_FISH_GET_SIZE', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.479': ('QOL_FISH_GET_SIZE', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.499': ('QOL_FISH_GET_TIER', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.512': ('QOL_FISH_GET_SPOTS', 's', 2, ('TOSTR(F_ID)',)),
    'qol.fish.529': ('QOL_FISH_GET_PRODUCT', 's', 2, ('TOSTR(F_ID)',)),
    'qol.fish.552': ('QOL_FISH_GET_SEASON', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.553': ('QOL_FISH_GET_SEASON', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.554': ('QOL_FISH_GET_SEASON', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.600': ('QOL_FISH_GET_ITEM_ID', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.615': ('QOL_FISH_GET_DESC', 's', 2, ('TOSTR(F_ID)',)),
    'qol.fish.629': ('QOL_FISH_GET_DESC_MODE', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.642': ('QOL_FISH_GET_DESC_DIFF', 's', 2, ('TOSTR(F_ID)',)),
    'qol.fish.787': ('QOL_FISHING_HINT', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.788': ('QOL_FISHING_HINT', 's', 1, ('TOSTR(F_ID)',)),
    'qol.fish.789': ('QOL_FISHING_HINT', 's', 1, ('TOSTR(F_ID)',)),
    'qol.item.112': ('QOL_ITEM_DATA_REGISTER', '', 1, ()),
    'qol.item.119': ('QOL_ITEM_DATA_REGISTER', 's', 1, ('@"{NOW_VERSION}"',)),
    'qol.item.120': ('QOL_ITEM_DATA_REGISTER', '', 1, ()),
    'qol.item.121': ('QOL_ITEM_DATA_REGISTER', '', 1, ()),
    'qol.wood.120': ('QOL_WOOD_DATA_REGISTER', '', 1, ()),
    'qol.wood.130': ('QOL_WOOD_DATA_REGISTER', 's', 1, ('@"{NOW_VERSION}"',)),
    'qol.wood.131': ('QOL_WOOD_DATA_REGISTER', '', 1, ()),
    'qol.wood.132': ('QOL_WOOD_DATA_REGISTER', '', 1, ()),
    'qol.wood.145': ('QOL_WOOD_HAS_DATA', 's', 1, ('TOSTR(W_ID)',)),
    'qol.wood.157': ('QOL_WOOD_GET_NAME', 's', 2, ('TOSTR(W_ID)',)),
    'qol.wood.170': ('QOL_WOOD_GET_VALUE_LOG', 's', 1, ('TOSTR(W_ID)',)),
    'qol.wood.182': ('QOL_WOOD_GET_VALUE_PLANK', 's', 1, ('TOSTR(W_ID)',)),
    'qol.wood.194': ('QOL_WOOD_GET_EFFORT', 's', 1, ('TOSTR(W_ID)',)),
    'qol.wood.206': ('QOL_WOOD_GET_ITEM', 's', 1, ('TOSTR(W_ID)',)),
    'qol.wood.218': ('QOL_WOOD_GET_INTRO1', 's', 2, ('TOSTR(W_ID)',)),
    'qol.wood.231': ('QOL_WOOD_GET_INTRO2', 's', 2, ('TOSTR(W_ID)',)),
    'qol.wood.244': ('QOL_WOOD_GET_TRIBE', 's', 2, ('TOSTR(W_ID)',)),
    'qol.wood.264': ('QOL_WOOD_LOAD', 's', 1, ('TOSTR(W_ID)',)),
    **{f'qol.wood.{line}': ('QOL_WOOD_LOAD', 'i', 2 if line in (266, 271, 272, 273) else 1, ('reader',))
       for line in (*range(265, 274), 275)},
    'qol.mushi.134': ('QOL_MUSHI_DATA_REGISTER', '', 1, ()),
    'qol.mushi.146': ('QOL_MUSHI_DATA_REGISTER', '', 1, ()),
    'qol.mushi.147': ('QOL_MUSHI_DATA_REGISTER', 's', 1, ('@"{NOW_VERSION}"',)),
    'qol.mushi.148': ('QOL_MUSHI_DATA_REGISTER', '', 1, ()),
    'qol.mushi.149': ('QOL_MUSHI_DATA_REGISTER', '', 1, ()),
    'qol.mushi.162': ('QOL_MUSHI_HAS_DATA', 's', 1, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.176': ('QOL_MUSHI_GET_NAME', 's', 2, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.184': ('QOL_MUSHI_GET_RARE', 's', 1, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.191': ('QOL_MUSHI_GET_TRIBE', 's', 2, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.199': ('QOL_MUSHI_GET_TYPE', 's', 2, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.207': ('QOL_MUSHI_GET_FIELD', 's', 1, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.214': ('QOL_MUSHI_GET_AREA', 's', 1, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.221': ('QOL_MUSHI_GET_FAVOS', 's', 2, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.229': ('QOL_MUSHI_GET_SIZE', 's', 1, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.236': ('QOL_MUSHI_GET_HP', 's', 1, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.243': ('QOL_MUSHI_GET_ATK', 's', 1, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.250': ('QOL_MUSHI_GET_SPD', 's', 1, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.257': ('QOL_MUSHI_GET_SKL', 's', 2, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.265': ('QOL_MUSHI_HAS_DYNAMIC', 's', 1, ('TOSTR(MUSHI_ID)',)),
    'qol.mushi.394': ('QOL_MUSHI_GET_GETABLE', 's', 2, ('TOSTR(MUSHI_ID)',)),
    'qol.pharma.113': ('QOL_PHARMA_RANK_REGISTER', 'ii', 1, ('PHARMA_ID', 'PHARMA_RANK_VAL')),
    'qol.pharma.169': ('QOL_CRAFT_COND_SET', 'isii', 1, ('PRODUCT_ID', 'COND_TYPE', 'CHARA_ID', 'REQ_VAL')),
    'qol.pharma.196': ('QOL_RECIPE_DATA_SET', 'iisiiii', 1, ('PRODUCT_ID', 'RECIPE_NUM', 'INGREDIENTS', 'AMOUNT', 'WATER', 'LOT', 'IS_CUSTOM')),
    'qol.pharma.208': ('QOL_PHARMA_DATA_REGISTER', '', 1, ()),
    'qol.pharma.212': ('QOL_PHARMA_DATA_REGISTER', 's', 1, ('@"{NOW_VERSION}"',)),
    'qol.pharma.213': ('QOL_PHARMA_DATA_REGISTER', '', 1, ()),
    'qol.pharma.214': ('QOL_PHARMA_DATA_REGISTER', '', 1, ()),
    'qol.dish.160': ('QOL_DISH_DATA_REGISTER', '', 1, ()),
    'qol.dish.161': ('QOL_DISH_DATA_REGISTER', '', 1, ()),
    'qol.dish.181': ('QOL_DISH_DATA_REGISTER', 'iiiiiiiiiiii', 1, ('DISH_可乐饼', 'DISH_鳗鱼饭', 'DISH_酒寿司', 'DISH_年节菜', 'DISH_七草汤', 'DISH_惠方卷', 'DISH_跨年荞麦面', 'DISH_烤鸡', 'DISH_赏月团子', 'DISH_万圣节蛋糕', 'DISH_圣诞蛋糕', 'DISH_七色蓬莱团子')),
    'qol.dish.182': ('QOL_DISH_DATA_REGISTER', 'i', 1, ('DISH_Tarte_Lune',)),
    'qol.dish.183': ('QOL_DISH_DATA_REGISTER', 'iiiiii', 1, ('[[千百合]]', '[[诹访子]]', '[[慧音]]', '[[雏]]', '[[屠自古]]', '[[舞]]')),
    'qol.dish.184': ('QOL_DISH_DATA_REGISTER', 'i', 1, ('[[霊夢]]',)),
    'qol.dish.185': ('QOL_DISH_DATA_REGISTER', 's', 1, ('@"{NOW_VERSION}/{DISH_DISPLAY_BLOCK}"',)),
    'qol.dish.186': ('QOL_DISH_DATA_REGISTER', '', 1, ()),
    'qol.dish.187': ('QOL_DISH_DATA_REGISTER', '', 1, ()),
    'qol.dish.260': ('QOL_DISH_HAS_DATA', 's', 1, ('TOSTR(DISH_ID)',)),
    'qol.dish.272': ('QOL_DISH_GET_NAME', 's', 2, ('TOSTR(DISH_ID)',)),
    'qol.dish.285': ('QOL_DISH_GET_TASTE', 's', 2, ('TOSTR(DISH_ID)',)),
    'qol.dish.298': ('QOL_DISH_GET_COMMENT', 's', 2, ('TOSTR(DISH_ID)',)),
    'qol.dish.311': ('QOL_DISH_GET_TYPE', 's', 2, ('TOSTR(DISH_ID)',)),
    'qol.dish.324': ('QOL_DISH_GET_TIME', 's', 1, ('TOSTR(DISH_ID)',)),
    'qol.dish.336': ('QOL_DISH_GET_MAXLIMIT', 's', 1, ('TOSTR(DISH_ID)',)),
    'qol.dish.348': ('QOL_DISH_GET_SKILL_LV', 's', 1, ('TOSTR(DISH_ID)',)),
    'qol.dish.360': ('QOL_DISH_HAS_DYNAMIC', 's', 1, ('TOSTR(DISH_ID)',)),
    'qol.dish.375': ('QOL_DISH_RESOLVE_ING', 's', 2, ('TOSTR(DISH_ID)',)),
    'qol.dish.548': ('QOL_DISH_MIGRATE_SEMANTIC_COLS', '', 2, ()),
    'qol.dish.551': ('QOL_DISH_MIGRATE_SEMANTIC_COLS', '', 1, ()),
    'qol.dish.552': ('QOL_DISH_MIGRATE_SEMANTIC_COLS', '', 1, ()),
    'qol.dish.553': ('QOL_DISH_MIGRATE_SEMANTIC_COLS', '', 1, ()),
    'qol.dish.554': ('QOL_DISH_MIGRATE_SEMANTIC_COLS', '', 1, ()),
    'qol.dish.555': ('QOL_DISH_MIGRATE_SEMANTIC_COLS', '', 1, ()),
    'qol.dish.556': ('QOL_DISH_MIGRATE_SEMANTIC_COLS', '', 1, ()),
    'qol.dish.557': ('QOL_DISH_MIGRATE_SEMANTIC_COLS', '', 1, ()),
    'qol.dish.569': ('QOL_DISH_IS_SPECIAL', 's', 1, ('TOSTR(DISH_ID)',)),
    'qol.dish.576': ('QOL_DISH_OWNER_OF', 's', 1, ('TOSTR(DISH_ID)',)),
    'qol.dish.583': ('QOL_DISH_SLOT_OF', 's', 1, ('TOSTR(DISH_ID)',)),
    'qol.dish.709': ('QOL_DISH_GET_TEACH_DIFFICULTY', 's', 1, ('TOSTR(DISH_ID)',)),
    'qol.graph.68': ('GRAPH_DB_REBUILD_ALL', '', 1, ()),
    'qol.graph.70': ('GRAPH_DB_REBUILD_ALL', '', 1, ()),
    'qol.graph.71': ('GRAPH_DB_REBUILD_ALL', '', 1, ()),
    'qol.graph.72': ('GRAPH_DB_REBUILD_ALL', '', 1, ()),
    'qol.graph.73': ('GRAPH_DB_REBUILD_ALL', '', 1, ()),
    'qol.graph.85': ('GRAPH_DB_REBUILD_ALL', '', 1, ()),
    'qol.graph.87': ('GRAPH_DB_REBUILD_ALL', 's', 1, ('@"{NOW_VERSION}"',)),
    'qol.graph.89': ('GRAPH_DB_REBUILD_ALL', '', 1, ()),
    'qol.graph.129': ('GRAPH_DB_BUILD_MAP', 'sssss', 1, None),
    'qol.graph.181': ('GRAPH_DB_BFS_MAP', 's', 1, ('TOSTR(MAPID)',)),
    'qol.graph.182': ('GRAPH_DB_BFS_MAP', 'i', 1, ('L_READER',)),
    'qol.graph.183': ('GRAPH_DB_BFS_MAP', 'i', 1, ('L_READER',)),
    'qol.graph.184': ('GRAPH_DB_BFS_MAP', 'i', 1, ('L_READER',)),
    'qol.graph.193': ('GRAPH_DB_BFS_MAP', 'i', 1, ('L_READER',)),
    'qol.graph.229': ('GRAPH_DB_BFS_MAP', 'sssss', 1, None),
    'qol.graph.276': ('GRAPH_DB_BUILD_CROSS_MAP', 'ssssss', 1, None),
    'qol.graph.320': ('GRAPH_DB_BUILD_ATTR', 'sssssssssssss', 1, None),
    'qol.graph.417': ('GRAPH_DB_SELF_CHECK', 's', 1, ('TOSTR(L_MAPID)',)),
    'qol.graph.421': ('GRAPH_DB_SELF_CHECK', 's', 1, ('TOSTR(L_MAPID)',)),
    'qol.graph.430': ('GRAPH_DB_SELF_CHECK', 'ss', 1, ('TOSTR(L_MAPID)', 'TOSTR(L_MAPID2)')),
    'qol.card.80': ('QOL_CARD_LOAD_EFFECTS', '', 1, ()),
    'qol.card.81': ('QOL_CARD_LOAD_EFFECTS', 'i', 1, ('L_READER',)),
    'qol.card.82': ('QOL_CARD_LOAD_EFFECTS', 'i', 1, ('L_READER',)),
    'qol.card.84': ('QOL_CARD_LOAD_EFFECTS', 'i', 2, ('L_READER',)),
    'qol.card.85': ('QOL_CARD_LOAD_EFFECTS', 'i', 1, ('L_READER',)),
    'qol.card.86': ('QOL_CARD_LOAD_EFFECTS', 'i', 1, ('L_READER',)),
    'qol.card.89': ('QOL_CARD_LOAD_EFFECTS', 'i', 1, ('L_READER',)),
    'qol.card.105': ('QOL_CARD_LOAD_NAME_RANK', '', 1, ()),
    'qol.card.107': ('QOL_CARD_LOAD_NAME_RANK', 'i', 1, ('L_READER',)),
    'qol.card.108': ('QOL_CARD_LOAD_NAME_RANK', 'i', 1, ('L_READER',)),
    'qol.card.114': ('QOL_CARD_LOAD_NAME_RANK', 'i', 1, ('L_READER',)),
}
_QOL_SIGNATURES.update({wire: (tuple(2 if c == 's' else 1 for c in types), result, 4)
                        for wire, (_, types, result, _) in QOL_COMMANDS.items()})
_QOL_SIGNATURES.update(dict.fromkeys(QOL_TABLES, ((2,), 1, 4)))


def native_signature(name: str) -> tuple[tuple[int, ...], int, int] | None:
    """Describe one canonical wire name (parameters, result, mode), not a grant."""
    if name.startswith(('W52_', 'qol.w52.')):
        from .w3_batch_caps_funcs import BATCH
        spec = BATCH.get(name)
        return spec[1:4] if spec else None
    if name.startswith('qol.'):
        return _QOL_SIGNATURES.get(name)
    if name in ('tr.csv', 'tr.taste'):
        return (2,), 2, 1
    if name == 'debug.enabled':
        return (), 1, 1
    if name in ('aa.play', 'aa.show', 'aa.close'):
        return ((2,) if name in ('aa.play', 'aa.show') else ()), 0, 6
    prefix, _, tail = name.partition('.')
    method, _, types = tail.partition('.')
    if prefix == 'map' and method in _MAP_SHAPES:
        if method in ('MAP_GETKEYS', 'MAP_VALUES') and types in ('si.RESULTS', 'si.TSTR', 'si.STR', 'si.SAVESTR'):
            return (2, 1), 2, 4
        if re.fullmatch(_MAP_SHAPES[method], types):
            return tuple(1 if c == 'i' else 2 for c in types), 2 if method in _MAP_TEXT else 1, 4
    if prefix == 'dt' and method in _DT_SHAPES and len(types) <= 256 and re.fullmatch(_DT_SHAPES[method], types):
        result = 2 if method in ('DT_CELL_GETS', 'DT_TOXML') else 1
        return tuple(1 if c == 'i' else 2 for c in types), result, 4
    if (prefix == 'dispatch' and method in ('i', 's', 'required_i', 'required_s')
            and (types == '0' or re.fullmatch('[is]{1,254}', types))):
        result = 2 if method.endswith('s') else 1
        actuals = () if types == '0' else tuple(1 if c == 'i' else 2 for c in types)
        return (2, result, *actuals), result, 5
    return None


def method_dispatch(key, default, actuals, *, required: bool) -> Builtin:
    if not is_text(key) or len(actuals) > 254 or any(v is None for v in actuals):
        raise Invalid('dispatch-arguments')
    kind = 's' if is_text(default) else 'i'
    suffix = ''.join('s' if is_text(v) else 'i' for v in actuals) or '0'
    prefix = 'required_' if required else ''
    return Builtin(f'dispatch.{prefix}{kind}.{suffix}', (key, default, *actuals))


def is_text(value: Operand | Format) -> bool:
    if isinstance(value, Expr) and len(value.args) == 2:
        if value.op == '*':
            return is_text(value.args[0]) != is_text(value.args[1])
        return value.op == '+' and all(map(is_text, value.args))
    return (isinstance(value, (Literal, CsvText, SharedTextSlot, TextMethod, TextChoice, ConditionalText, Format))
            or isinstance(value, Builtin) and (value.name in _TEXT_RESULTS or
                value.name.startswith(('tr.', 'dt.', 'map.', 'qol.', 'dispatch.', 'W52_')) and
                (signature := native_signature(value.name)) is not None and signature[1] == 2)
            or isinstance(value, Slot) and value.bank in STRINGS | _NAME_READS | NAMES | {'CSTR'})


def _check_builtin_bound(value: Operand | None, maximum: int | None) -> None:
    # Only validate literal endpoints. Keep live values and omitted ends on the host.
    sign = 1
    while isinstance(value, Expr) and len(value.args) == 1 and value.op in ('+', '-'):
        if value.op == '-':
            sign = -sign
        value = value.args[0]
    if isinstance(value, int) and (maximum is None or not 0 <= sign * value <= maximum):
        raise Invalid('builtin-arguments')


_LAYOUT_KEYS = {
    'GETCONFIG': {'ウィンドウ幅', 'フォントサイズ', '一行の高さ', 'PRINTCを並べる数', 'PRINTCの文字数',
                  'WINDOW WIDTH', 'FONT SIZE', 'LINE HEIGHT', 'ITEMS PER LINE FOR PRINTC',
                  'NUMBER OF ITEM CHARACTERS FOR PRINTC'},
    'GETCONFIGS': {'フォント名', '描画インターフェース', 'FONT NAME', 'DRAWING INTERFACE'},
}


def _map_number(value: Operand) -> bool:
    # Ordered MAP_GET is not a stable index. Keep the native call in the
    # operand tree, with a literal table and an effect-free key only.
    return (isinstance(value, Builtin) and value.name == 'TOINT' and len(value.args) == 1
            and isinstance(read := value.args[0], Builtin) and read.name == 'map.MAP_GET.ss'
            and type(read.args[0]) is Literal and stable_index(read.args[1]))


def _talent_lookup(value: Operand, symbols: Symbols) -> bool:
    if not isinstance(value, GetNum) or value.bank != 'TALENT' or not symbols.headers_known:
        return False
    for name in ('GETNUM', 'TALENT'):
        if (name in symbols.reserved or name in symbols.private or name in symbols.shared
                or name.casefold() in symbols.methods):
            return False
    key = value.key
    return isinstance(key, Literal) or (isinstance(key, Slot) and is_text(key)
            and all(type(i) is int for i in key.indices) and symbols.private.get(key.bank.upper(), 0) is not None)


def _varsize_const_length(args, symbols: Symbols) -> int | None:
    if not args or type(args[0]) is not Literal:
        return None
    bank = args[0].text
    key = bank.upper()
    if (not symbols.headers_known or symbols.macro_names is None or key in symbols.macro_names
            or bank in symbols.constants or bank.casefold() in symbols.methods):
        return None
    shared = symbols.shared_decl(bank) if symbols.engine_ordered else symbols.shared.get(bank)
    if (symbols.game and symbols.engine_ordered and shared and shared.kind == 'str' and not shared.chara
            and shared.second is None and shared.third is None and shared.const_strings is not None
            and len(shared.const_strings) == shared.size and key not in symbols.private and args[1:] in ((), (0,))):
        return shared.size
    if (shared is not None and shared.kind == 'int' and not shared.chara and shared.second is None
            and shared.third is None and shared.const_values is not None and len(shared.const_values) == shared.size
            and key not in symbols.private):
        return shared.size
    size = symbols.private.get(key)
    if (bank in symbols.const_text and symbols.private_text.get(key) == bank
            or key in symbols.const_int) and type(size) is int and size >= 1 and bank not in symbols.shared:
        return size
    return None


def _game_varsize(args, symbols: Symbols) -> Operand:
    if _index_shadowed('VARSIZE', symbols):
        raise Unsupported('varsize-arguments')
    if type(args[0]) is not Literal:
        return Builtin('VARSIZE', args)
    name = args[0].text
    if not name:
        raise Invalid('builtin-arguments')
    # Resolve each spelling in lexical order before trying a language suffix.
    # Positive dimensions depend on VarsizeDimConfig; keep them on the host.
    default_axis = args[1:] in ((), (0,))
    for bank in (name, name + '_ENG', name + '_JP'):
        key = canonical_key(bank)
        if key in symbols.private:
            spelling = symbols.private_text.get(key) or bank_name(bank, symbols.private_parameters, ordered=True)
            if default_axis:
                # REF (including rank two) has no storage declaration of its
                # own. Never fold lookup bounds or the size of a dynamic frame.
                for decl in getattr(symbols, 'unit_declarations', ()):
                    if canonical_key(decl.name) == key and not getattr(decl, 'dynamic', True):
                        return decl.size
                if ((key in symbols.const_int or spelling in symbols.const_text)
                        and type(symbols.private[key]) is int):
                    return symbols.private[key]
            return Builtin('VARSIZE', (Literal(spelling), *args[1:]))
        if key in ('LOCAL', 'LOCALS', 'ARG', 'ARGS'):
            size = symbols.local_sizes.get('#' + key + 'SIZE')
            if default_axis and size is not None:
                return size
            return Builtin('VARSIZE', (Literal(key), *args[1:]))
        decl = symbols.shared_decl(bank)
        if decl is not None:
            # Shared.size is the declared first dimension, excluding the
            # implicit character owner, not the product of all dimensions.
            if default_axis and decl.size > 0:
                return decl.size
            return Builtin('VARSIZE', (Literal(decl.name), *args[1:]))
        if key in symbols.reserved:
            raise Unsupported('varsize-bank')
        if key in ARRAYS | CHAR_ARRAYS | STRINGS | _SEARCH_NAMES | {'CSTR', 'ITEMPRICE'}:
            return Builtin('VARSIZE', (Literal(key), *args[1:]))
    raise Invalid('builtin-arguments')


def _match_cflag(args: tuple[Operand | None, ...], symbols: Symbols) -> bool:
    """Fixed CFLAG character table match with stable integer and fixed bounds."""
    if (len(args) != 4 or not symbols.native or not symbols.headers_known
            or symbols.macro_names is None):
        return False
    head, middle, start, end = args
    if any(k in symbols.reserved or k in symbols.private or k in symbols.shared
           or k in symbols.macros or k in symbols.macro_names or k in symbols.constant_keys
           or k.casefold() in symbols.methods for k in ('CFLAG', 'MATCH')):
        return False
    if not (type(head) is Slot and not is_text(head) and head.bank == 'CFLAG'
            and len(head.indices) == 2 and type(head.indices[0]) is int
            and 0 <= head.indices[0] <= 2147483647 and head.indices[1] == 0):
        return False
    if not (type(middle) is int or type(middle) is Slot and stable_index(middle) and not is_text(middle)):
        return False
    return (type(start) is int and type(end) is int
            and 0 <= start < end <= 2147483647)


AUDIO_EFFECTS = {
    'audio.playsound': ((2,), 0, 6), 'audio.playbgm': ((2,), 0, 6),
    'audio.stopsound': ((), 0, 6), 'audio.stopbgm': ((), 0, 6),
    'audio.setsoundvolume': ((1,), 0, 6), 'audio.setbgmvolume': ((1,), 0, 6),
}


def audio_operand(value):
    # A single %text% has no formatting or evaluation beyond the cell read.
    if isinstance(value, Format) and len(value.fragments) == 1:
        value = value.fragments[0]
    if isinstance(value, Literal):
        clip = value.text
        if (len(clip) > 512 or '..' in clip or not re.fullmatch(r'[\w .()（）-]+\.(?i:mp3|ogg|wav)', clip)
                or re.match(r'(?i)^(?:CON|PRN|AUX|NUL|(?:COM|LPT)[0-9¹²³]) *\.', clip)):
            raise Invalid('sound-name')
    elif not isinstance(value, Slot) or not is_text(value) or not stable_index(value):
        raise Unsupported('sound-name')
    return value


def _builtin(name: str, args: tuple[Operand | None, ...], symbols: Symbols) -> Operand:
    # FindElementMethod resolves an omitted end to the array length, not zero.
    kinds = ''.join('-' if arg is None else 's' if is_text(arg) else 'i' for arg in args)
    if name == 'STRJOIN':
        # JoinMethod treats the first operand as an array, never as its value.
        # Only a zero head may be elided without losing an evaluated subscript.
        if (not symbols.native or not symbols.engine_ordered or not symbols.game
                or _index_shadowed(name, symbols) or not 1 <= len(args) <= 4
                or not isinstance(args[0], Slot) or args[0].indices != (0,)
                or kinds[1:2] == 'i' or 's' in kinds[2:]):
            raise Invalid('builtin-arguments')
        key = canonical_key(args[0].bank)
        if key not in symbols.private and (key not in ('LOCAL', 'LOCALS') or _index_shadowed(key, symbols)):
            raise Unsupported('unproved join array')
        delimiter = args[1] if len(args) > 1 and args[1] is not None else Literal(',')
        start = args[2] if len(args) > 2 and args[2] is not None else 0
        count = args[3:] if len(args) == 4 and args[3] is not None else ()
        return Builtin(name, (args[0], delimiter, start, *count))
    ordered_search = (symbols.native and symbols.engine_ordered and symbols.game and symbols.headers_known
                      and name in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT') and args
                      and isinstance(args[0], Slot) and (args[0].bank in ('LOCAL', 'LOCALS')
                      or not symbols.author_source and args[0].bank in CSV_NAME_BANKS
                      or type(symbols.private.get(canonical_key(args[0].bank))) is int))
    if '-' in kinds and not ordered_search and not (name == 'FINDELEMENT' and kinds in ('ssi-i', 'iii-i')):
        raise Invalid('builtin-arguments')
    ordered = symbols.native and symbols.engine_ordered and symbols.headers_known
    if ordered and symbols.game and _native_range(name, args, symbols):
        # VariableTerm.Restructure checks a constant column even when the
        # character axis is live or ignored by an across-character query.
        head = args[0]
        if head.bank in CHAR_ARRAYS and len(head.indices) == 2 and type(head.indices[1]) is int:
            size = symbols.sum_sizes.get(head.bank)
            if size is not None and not 0 <= head.indices[1] < size:
                raise Invalid('builtin-arguments')
    if name in ('EXISTVAR', 'GETVAR', 'GETVARS'):
        if symbols.qol_sort_line and name in ('EXISTVAR', 'GETVAR'):
            check = name == 'EXISTVAR'
            if (not ordered or not symbols.game or symbols.author_source or _index_shadowed(name, symbols)
                    or symbols.qol_sort_line != (300 if check else 302)
                    or symbols.private_text.get('VAR_STR') != 'VAR_STR' or symbols.private.get('VAR_STR') != 1
                    or kinds != ('si' if check else 's') or not isinstance(args[0], SharedTextSlot)
                    or args[0] != SharedTextSlot('VAR_STR', (0,))
                    or check and (type(args[1]) is not int or args[1] != 1)):
                raise Unsupported('function')
            return Builtin('closed.qolexists' if check else 'closed.qolvalue', args[:1])
        # Only mode zero queries declarations. GETVAR/S defaults would need
        # default-before-name evaluation, not the ordinary operand order.
        if (not ordered or not symbols.game or symbols.author_source or _index_shadowed(name, symbols)
                or name not in symbols.builtins or kinds != 's' and not (
                    name == 'EXISTVAR' and kinds == 'si' and type(args[1]) is int and args[1] == 0)):
            raise Unsupported('function')
        if name == 'GETVAR':
            return Builtin(name, args)
    if name == 'EXISTVAR':
        # Keep the existing exact ERH proof; other declarations are live.
        if (type(args[0]) is not Literal or (decl := symbols.shared_decl(args[0].text)) is None
                or decl.name != args[0].text or decl.chara or decl.kind not in ('int', 'str')
                or canonical_key(decl.name) in symbols.macro_names):
            return Builtin(name, args[:1])
        kind = 1 if decl.kind == 'int' else 2
        const = 4 if decl.const_values is not None or decl.const_strings is not None else 0
        rank = 16 if decl.third is not None else 8 if decl.second is not None else 0
        return kind | const | rank
    if name == 'ERDNAME':
        if (not ordered or not symbols.game or symbols.author_source or _index_shadowed(name, symbols)
                or kinds not in ('si', 'sii') or type(args[0]) is not Literal):
            raise Invalid('builtin-arguments')
        # The host uses the declared identifier, not the value of cell zero.
        # Keep an explicit @index, including negative/default semantics.
        if len(args) == 3 or args[0].text != 'M_TALENT':
            return Builtin(name, args if len(args) == 3 else (*args, -1))
        # Only a bare, declared character table identifies this ERD. Its
        # implicit TARGET is metadata, not a cell read or a runtime argument.
        table = symbols.shared_decl('M_TALENT')
        if (not table or (table.name, table.kind, table.size, table.chara, table.save) != ('M_TALENT', 'int', 22, True, True)
                or table.second is not None or table.third is not None or 'M_TALENT' in symbols.private
                or symbols.macro_names is None or 'M_TALENT' in symbols.macro_names):
            raise Invalid('builtin-arguments')
        return Builtin('W52_ERD_TALENT', (args[1],))
    if ordered and symbols.game and name == 'TOINT' and kinds == 'i':
        return args[0]
    if name in ORDERED_BUILTINS and not ordered:
        raise Unsupported('function')
    if (ordered and symbols.game and not symbols.author_source and name in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT')
            and args and isinstance(args[0], Slot) and args[0].bank in CSV_NAME_BANKS):
        head = args[0]
        if _index_shadowed(head.bank, symbols) or _index_shadowed(name, symbols):
            raise Unsupported('builtin-shadow')
        if (type(head) is not SharedTextSlot or head.indices != (0,) or not kinds.startswith('ss')
                or len(args) > (4 if name == 'MATCH' else 5) or 's' in kinds[2:]):
            raise Invalid('builtin-arguments')
        return Builtin(name, args)
    if (ordered and symbols.game and name in ('MINARRAY', 'MAXARRAY', 'SUMARRAY', 'MATCH', 'FINDELEMENT', 'FINDLASTELEMENT')
            and args and isinstance(args[0], Slot) and canonical_key(args[0].bank) not in symbols.private):
        head = args[0]
        decl = symbols.shared_decl(head.bank)
        if ((decl and decl.second is None and decl.const_strings is None and decl.const_values is None)
                or not decl and head.bank in (ARRAYS | CHAR_ARRAYS | TEXT_BANKS) - {'LOCAL', 'LOCALS', 'ARG', 'ARGS'}
                and not _index_shadowed(head.bank, symbols)):
            search = name in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT')
            start = 2 if search else 1
            if (start <= len(args) <= start + 2 and (not search and not is_text(head) or search and kinds[0] == kinds[1])
                    and set(kinds[start:]) <= {'i'} and stable_index(head)):
                for bound in args[start:]:
                    _check_builtin_bound(bound, decl.size if decl else symbols.sum_sizes.get(head.bank, 2147483647))
                return Builtin(name, args)
    if ordered and symbols.game and name == 'GETVARS':
        # Resolve prefix + CONST category + :localIndex without ever passing an
        # expression or variable name to E's dynamic parser.
        if kinds == 's' and type(args[0]) is Expr and args[0].op == '+':
            stem, suffix = args[0].args
            if (type(stem) is Expr and stem.op == '+' and type(stem.args[0]) is Literal
                    and type(stem.args[1]) is SharedTextSlot and type(suffix) is Literal
                    and re.fullmatch(r':[^\W\d]\w*', suffix.text)):
                category = stem.args[1]
                table = symbols.shared_decl(category.bank)
                key = canonical_key(suffix.text[1:])
                if (table and table.const_strings and not table.chara and table.second is None
                        and canonical_key(category.bank) not in symbols.private and table.size == len(table.const_strings)
                        and len(category.indices) == 1 and isinstance(category.indices[0], Index)
                        and type(category.indices[0].value) is Slot and category.indices[0].value.indices == (0,)
                        and symbols.private.get(key) == 1 and key not in symbols.private_text
                        and key not in symbols.const_int and symbols.macro_names is not None and key not in symbols.macro_names):
                    return Builtin('closed.getvars', (stem.args[0], category, Slot(suffix.text[1:], (0,))))
        # A raw scratch/result register isn't a declared name parameter. Keep
        # the closed selector above, literal names and the method's own text inputs.
        source = args[0]
        if not (type(source) is Literal or isinstance(source, Slot) and
                (source.bank == 'ARGS' or canonical_key(source.bank) in symbols.private_text)):
            raise Unsupported('function')
        return Builtin(name, args)
    if ordered and symbols.game and name in GAME_QUERIES:
        if name == 'MOUSEB':
            if args or _index_shadowed(name, symbols):
                raise Invalid('builtin-arguments')
            return Builtin(name, ())
        if name in ('EXISTSOUND', 'EXISTFUNCTION'):
            if kinds not in _PURE_SHAPES[name] or _index_shadowed(name, symbols):
                raise Invalid('builtin-arguments')
            if name == 'EXISTSOUND':
                args = (audio_operand(args[0]),)
            elif not stable_index(args[0]) or len(args) == 2 and (type(args[1]) is not int or args[1] not in (0, 1)):
                raise Unsupported('function-lookup')
            return Builtin(name, args)
        if name == 'DT_SELECT' and len(args) == 4:
            dest = args[3]
            if (symbols.author_source or name not in symbols.builtins or _index_shadowed(name, symbols)
                    or kinds != 'sssi' or type(dest) is not Slot or dest.indices != (0,)
                    or dest.bank in READONLY or symbols.readonly_integer(dest.bank)):
                raise Unsupported('dt-destination')
            key = canonical_key(dest.bank)
            decl = symbols.shared_decl(dest.bank)
            if (key in symbols.private_text or key in symbols.macro_names
                    or type(symbols.private.get(key)) is tuple
                    or decl and (decl.kind != 'int' or decl.chara or decl.second is not None or decl.third is not None)
                    or not decl and key not in symbols.private and (key not in ARRAYS or _index_shadowed(key, symbols))):
                raise Unsupported('dt-destination')
            # Keep the identifier intact. Only the backend can prove its bank
            # and capacity and write the selected IDs; this isn't a pure query.
            return Builtin('closed.dt_select', args)
        if name in DT_METHODS or name in MAP_METHODS:
            wire = ('map.' if name in MAP_METHODS else 'dt.') + name + '.' + kinds
            if name in ('MAP_GETKEYS', 'MAP_VALUES') and len(args) == 3:
                dest = args[1]
                if (kinds != 'ssi' or not isinstance(dest, Slot) or dest.indices != (0,)
                        or dest.bank not in ('RESULTS', 'STR', 'TSTR', 'SAVESTR') or _index_shadowed(dest.bank, symbols)):
                    raise Unsupported('map-destination')
                wire = f'map.{name}.si.{dest.bank}'
                args = (args[0], args[2])
            if name in ('DT_CELL_GETF', 'DT_CELL_SETF'):
                raise Unsupported('dt-float')
            if native_signature(wire) is None:
                raise Unsupported('dt-arguments')
            # Native lookup can fail before it touches later operands. Never
            # pre-run a conditional side effect just to materialize a value.
            def passive(v):
                if isinstance(v, Format):
                    return all(type(f) is str or passive(f) for f in v.fragments)
                if name in MAP_METHODS:
                    if isinstance(v, GetNum):
                        return stable_index(v.key)
                    if isinstance(v, Builtin) and v.name == 'TOSTR' and len(v.args) == 1 and isinstance(v.args[0], GetNum):
                        return stable_index(v.args[0].key)
                return stable_index(v)
            if not all(passive(v) for v in args[1:]):
                # MapGet/Set check the map before reading the key/value. Only
                # probe a literal name, and only admit operands that cannot
                # replace that map. Nested lookups and draws remain lazy.
                def lookup_term(v):
                    if (type(v) is Expr and v.op == '+'
                            or type(v) is Builtin and v.name == 'TOSTR' and len(v.args) == 1):
                        return all(map(lookup_term, v.args))
                    if type(v) is Builtin and v.name == 'map.MAP_GET.ss':
                        return all(map(passive, v.args))
                    return type(v) is Draw or type(v) is RandomIndex and passive(v.bound) or passive(v)
                if (name in ('MAP_SET', 'MAP_GET') and not symbols.author_source and type(args[0]) is Literal
                        and 'MAP_EXIST' in symbols.builtins and not _index_shadowed('MAP_EXIST', symbols)
                        and all(map(lookup_term, args[1:]))):
                    exists = Builtin('map.MAP_EXIST.s', (args[0],))
                    if name == 'MAP_GET':
                        return TextChoice(exists, Builtin(wire, args), Literal(''))
                    return Choice(exists, Builtin(wire, args), -1)
                raise Unsupported('dt-lazy-argument')
            return Builtin(wire, args)
        if name in ('GETMETH', 'GETMETHS'):
            if not kinds.startswith('s') or len(args) > 1 and kinds[1] != ('s' if name == 'GETMETHS' else 'i'):
                raise Invalid('dispatch-arguments')
            fallback = args[1] if len(args) > 1 else Literal('') if name == 'GETMETHS' else 0
            return method_dispatch(args[0], fallback, args[2:], required=len(args) == 1)
        if name == 'REGEXPMATCH':
            # Four arguments write two private destinations before returning
            # the count. Retain both identities for the frame binder.
            if (kinds == 'ssis' and not symbols.author_source and not _index_shadowed(name, symbols)
                    and type(args[1]) is Literal and type(args[2]) is Slot and type(args[3]) is SharedTextSlot
                    and args[2].indices == args[3].indices == (0,)
                    and symbols.private.get(canonical_key(args[2].bank)) == 1
                    and symbols.private_text.get(canonical_key(args[3].bank)) == args[3].bank):
                return Builtin('closed.captures', args)
            if kinds != 'ss':
                raise Unsupported('regex-expression-write')
            if 'STRCOUNT' not in symbols.builtins:
                raise Unsupported('builtin-shadow')
            return Builtin('STRCOUNT', args)
        valid = kinds == 'i' if name == 'GETDISPLAYLINE' else not args
    elif ordered and symbols.game and name == 'HTML_GETPRINTEDSTR' and not args:
        return Builtin(name, (0,))
    elif name in SCALARS:
        valid = kinds in SCALARS[name][0]
        if name in ('GWIDTH', 'GHEIGHT', 'GGETCOLOR'):
            # E can reject the graphics ID before reading either coordinate.
            valid = (valid and symbols.game and not symbols.author_source and not _index_shadowed(name, symbols)
                     and all(type(v) is int or type(v) is Slot and v.indices == (0,)
                             and type(symbols.private.get(canonical_key(v.bank))) is int for v in args[1:]))
    elif ordered_search:
        head = args[0]
        key = canonical_key(head.bank)
        size = symbols.private.get(key)
        text = key == 'LOCALS' or key in symbols.private_text
        valid = (2 <= len(args) <= (4 if name == 'MATCH' else 5) and len(head.indices) == 1
                 and is_text(head) == text and kinds[0] == kinds[1] and 's' not in kinds[2:]
                 and (key in ('LOCAL', 'LOCALS') or size > 0 and (not text or symbols.private_text[key] == head.bank)))
        if valid and size is not None:
            for bound in args[2:4]:
                _check_builtin_bound(bound, size)
    elif name in ARRAY_QUERIES:
        family, lo, hi = ARRAY_QUERIES[name]
        if not (lo <= len(args) - 1 <= hi and type(args[0]) is Slot and 's' not in kinds):
            raise Invalid('builtin-arguments')
        head = args[0]
        key = canonical_key(head.bank)
        if family in ('row', 'character'):
            valid = (head.bank in CHAR_ARRAYS and len(head.indices) == 2 and stable_index(head)
                     and key not in symbols.private and key not in symbols.shared and key not in symbols.reserved)
        else:
            size = symbols.private.get(key)
            if key in symbols.private:
                valid = type(size) is int and key not in symbols.const_int
            else:
                decl = symbols.shared_decl(head.bank)
                valid = (decl is not None and decl.kind == 'int' and decl.name == head.bank and not decl.chara
                         and decl.second is None and decl.third is None and decl.const_values is None)
                if valid:
                    size = decl.size
            valid = valid and head.indices == (0,)
            if valid:
                start = 2 if family == 'search' else 1
                for bound in args[start:start + 2]:
                    _check_builtin_bound(bound, size)
    elif name in ('MAX', 'MIN'):
        valid = 1 <= len(args) <= 256 and 's' not in kinds
    elif name in ('GETCONFIG', 'GETCONFIGS'):
        # Ordered game calls use E's public ERB lookup, including its key/type errors.
        valid = (symbols.headers_known and kinds == 's' and (ordered and symbols.game
                 or type(args[0]) is Literal and args[0].text in _LAYOUT_KEYS[name]))
    elif name == 'CSVTALENT':
        # Old template-number form, plus the native direct ARG slot with a
        # fixed non-negative integer column. No unknown head or shadow.
        legacy = (kinds == 'ii' and name.casefold() not in symbols.methods
                  and _talent_lookup(args[1], symbols)
                  and (type(args[0]) is int or type(args[0]) is Slot
                       and all(type(i) is int for i in args[0].indices)
                       and symbols.private.get(args[0].bank.upper(), 0) is not None))
        direct_arg = (
            symbols.native and symbols.headers_known and symbols.macro_names is not None
            and kinds == 'ii' and name.casefold() not in symbols.methods
            and type(args[0]) is Slot and not is_text(args[0])
            and args[0].bank == 'ARG' and args[0].indices == (0,)
            and type(args[1]) is int and 0 <= args[1] <= 2147483647
            and all(k not in symbols.reserved and k not in symbols.private and k not in symbols.shared
                    and k not in symbols.macros and k not in symbols.macro_names
                    and k not in symbols.constant_keys and k.casefold() not in symbols.methods
                    for k in ('ARG', 'CSVTALENT')))
        live_column = (ordered and kinds == 'ii' and type(args[1]) is Slot and args[1].bank == 'LOCAL'
                       and len(args[1].indices) == 1 and type(args[1].indices[0]) is int
                       and 'LOCAL' not in symbols.reserved and 'LOCAL' not in symbols.private
                       and 'LOCAL' not in symbols.shared)
        private_template = (ordered and kinds == 'ii' and type(args[0]) is Slot
                            and symbols.private.get(canonical_key(args[0].bank)) == 1
                            and args[0].indices == (0,) and type(args[1]) is int
                            and 0 <= args[1] <= 2147483647 and not _index_shadowed(name, symbols))
        # In a linked game CsvDataMethod takes the live template number
        # (e.g. NO:ARG), not a character reference or a preloaded CSV value.
        by_value = (ordered and symbols.game and kinds == 'ii' and not _index_shadowed(name, symbols)
                    and stable_index(args[0]) and (stable_index(args[1]) or not symbols.author_source
                    and (_talent_lookup(args[1], symbols) or _map_number(args[1]))))
        valid = legacy or direct_arg or live_column or private_template or by_value
    elif name == 'VARSIZE':
        if ordered and symbols.game and not symbols.author_source:
            if kinds not in ('s', 'si'):
                raise Invalid('builtin-arguments')
            return _game_varsize(args, symbols)
        if ordered and symbols.game and kinds in ('s', 'si') and (type(args[0]) is not Literal or
                len(args) == 2 and args[1] != 0 and canonical_key(args[0].text) not in symbols.private):
            # Name and dimension are by-value metadata, never an array reference.
            if _index_shadowed(name, symbols) or len(args) == 2 and not stable_index(args[1]):
                raise Unsupported('varsize-arguments')
            return Builtin(name, args)
        # Only exact, permanent 1D tokens and read-only CONST vectors.
        if kinds not in ('s', 'si') or type(args[0]) is not Literal:
            raise Invalid('builtin-arguments')
        bank = args[0].text
        key = canonical_key(bank) if ordered else bank.upper()
        if ordered and key in symbols.private_text and bank != symbols.private_text[key]:
            # Literal variable names bind to the declaring method, not an ERH alias.
            bank = symbols.private_text[key]
            args = (Literal(bank), *args[1:])
        known = symbols.headers_known and symbols.macro_names is not None
        const_vector = _varsize_const_length(args, symbols) is not None
        fixed = (known and bank in _GETNUM_BANKS | _SEARCH_NAMES | (ORDERED_SIZE_BANKS if ordered else set()) | {'ABLNAME', 'BASENAME', 'GLOBAL', 'GLOBALS',
                                                                   'SAVESTR', 'TSTR', 'STR', 'RESULT'}
                 and bank not in symbols.reserved and bank not in symbols.private and bank not in symbols.shared
                 and key not in symbols.macro_names and bank not in symbols.constants
                 and bank.casefold() not in symbols.methods)
        shared_decl = symbols.shared_decl(bank)
        # The shared declaration itself reserves its spelling; do not reject
        # that self-reservation. Other owners still block the form.
        shared_fixed = (
            known and symbols.native and shared_decl is not None
            and shared_decl.name == bank and shared_decl.second is None and shared_decl.third is None
            and (ordered and symbols.game and shared_decl.chara and shared_decl.kind == 'int'
                 or not shared_decl.chara and (shared_decl.kind == 'str' or kinds == 'si')
                 and (key not in symbols.reserved or bank in symbols.shared_text_headers))
            and shared_decl.const_values is None and shared_decl.size >= 1
            and key not in symbols.private
            and bank not in symbols.macros and key not in symbols.macro_names
            and key not in symbols.constant_keys and bank.casefold() not in symbols.methods)
        private_live = (
            known and ordered and key in symbols.private
            and (symbols.private[key] is None or type(symbols.private[key]) is int)
            and key not in symbols.const_int
            and (key not in symbols.private_text or symbols.private_text[key] == bank))
        valid = (known and (len(args) == 1 or args[1] == 0)
                 and (const_vector or fixed or shared_fixed or private_live))
    elif name == 'SUMARRAY' and kinds == 'iii' and type(args[0]) is Slot and len(args[0].indices) == 2:
        # GetArraySum fixes the first axis and walks [start,end) on the last.
        # Pass the original head: even the unused head column is range checked.
        head, start, end = args
        row, column = head.indices
        bank = head.bank
        if (not symbols.headers_known or symbols.macro_names is None or type(column) is not int
                or type(start) is not int or type(end) is not int):
            raise Invalid('builtin-arguments')
        rows = 2**31  # Character count is live, never inferred from column capacity.
        if bank.upper() in symbols.private:
            shape = symbols.private[bank.upper()]
            if type(shape) is not tuple or bank.upper() in symbols.const_int:
                raise Invalid('builtin-arguments')
            rows, size = shape
        elif (decl := symbols.shared_decl(bank)) is not None:
            if decl.kind != 'int' or decl.const_values is not None or decl.chara == (decl.second is not None):
                raise Invalid('builtin-arguments')
            if decl.chara:
                size = decl.size
            else:
                rows, size = decl.size, decl.second
        elif (bank in CHAR_ARRAYS and bank not in symbols.reserved and bank not in symbols.macro_names
              and bank not in symbols.constant_keys and bank.casefold() not in symbols.methods):
            size = symbols.sum_sizes.get(bank)
        else:
            raise Invalid('builtin-arguments')
        if type(row) is int:
            _check_builtin_bound(row, rows - 1)
        elif (ordered and symbols.game and bank in CHAR_ARRAYS and type(row) is Index
              and type(row.value) is Slot and not is_text(row.value) and row.value.indices == (0,)
              and symbols.private.get(canonical_key(row.value.bank)) == 1):
            # Preserve the array head and live character axis, not its scalar value.
            # The host checks the character at use time; size bounds only the columns.
            pass
        else:
            # Declared matrices render a named index as (BANK:0). No calls or draws.
            if type(row) is Index and type(row.value) is Slot and row.value.indices == (0,):
                row = row.value.bank
            if (row not in ('TARGET', 'MASTER', 'ASSI', 'PLAYER', 'ARG', 'LOCAL', 'RESULT', 'FLAG', 'TFLAG', 'GLOBAL')
                    and not (ordered and row == 'COUNT')
                    or row in symbols.reserved or row in symbols.private or row in symbols.shared
                    or row in symbols.macro_names or row in symbols.constant_keys or row.casefold() in symbols.methods):
                raise Invalid('builtin-arguments')
        valid = size is not None and 0 <= column < size and 0 <= start <= size and 0 <= end <= size
    elif name == 'SUMARRAY':
        # Preserve the fixed head. GetArraySum walks [start,end), not [head,end).
        if (not symbols.headers_known or kinds not in ('i', 'ii', 'iii') or type(args[0]) is not Slot
                or len(args[0].indices) != 1 or type(args[0].indices[0]) is not int):
            raise Invalid('builtin-arguments')
        bank = args[0].bank
        if bank.upper() in symbols.private:
            size = symbols.private[bank.upper()]
            valid = type(size) is int and size > 0 and bank.upper() not in symbols.const_int
        elif (decl := symbols.shared_decl(bank)) is not None:
            size = decl.size
            valid = decl.kind == 'int' and not decl.chara and decl.second is None and decl.const_values is None
        else:
            valid = bank in ('FLAG', 'TFLAG', 'GLOBAL', 'ITEM', 'RESULT', 'LOCAL', 'ARG') and bank not in symbols.reserved
            # IsArrayRangeValid checks each supplied endpoint independently, even
            # with a live start or an omitted end. Never substitute an allocation cap.
            size = symbols.sum_sizes.get(bank)
            if bank == 'LOCAL':
                size = symbols.local_sizes.get('#LOCALSIZE', size)
        if not valid and (bank.upper() in symbols.private and symbols.private[bank.upper()] is None):
            # An integer REF vector has no known extent until its caller binds the
            # actual. Only the first parameter token of a two-parameter integer
            # method may use the live SUMARRAY form with an explicit zero start.
            params = symbols.private_parameters
            ref_form = (len(params) == 2 and bank == params[0]
                        and type(symbols.private.get(params[1].upper())) is int
                        and len(args) == 3 and args[0].indices == (0,)
                        and type(args[1]) is int and args[1] == 0 and not is_text(args[2])
                        and not any(calls(args[2])))
            valid = ref_form
        if valid:
            axis = args[0].indices[0]
            # Admit a nonzero head only with explicit compile-time size evidence.
            if axis and not (bank.upper() in symbols.private or bank in symbols.shared
                             or bank == 'LOCAL' and '#LOCALSIZE' in symbols.local_sizes):
                raise Invalid('builtin-arguments')
            if size is not None:
                _check_builtin_bound(axis, size - 1)
            if size is not None or bank.upper() not in symbols.private:
                for bound in args[1:]:
                    _check_builtin_bound(bound, size)
    elif name in ('SUMCARRAY', 'MAXCARRAY'):
        # Pass the live character head. GetArraySumChara walks axis 0 and
        # keeps the resolved column; the host supplies [0, CHARANUM).
        if (kinds not in ('i', 'ii', 'iii') or not symbols.headers_known or type(args[0]) is not Slot
                or len(args[0].indices) != 2):
            raise Invalid('builtin-arguments')
        bank = args[0].bank
        shared = symbols.shared_decl(bank) if ordered else None
        if (canonical_key(bank) in symbols.private
                or not (bank in CHAR_ARRAYS and bank not in symbols.reserved and bank not in symbols.shared
                        or shared and shared.kind == 'int' and shared.chara and shared.second is None)):
            raise Invalid('builtin-arguments')
        if shared is not None and args[0].indices[0] == Index(Slot('TARGET', (0,))):
            args = (Slot(bank, ('TARGET', args[0].indices[1])), *args[1:])
        owner, column = args[0].indices
        valid = (type(column) is int and 0 <= column < _HOST_ARRAY_LIMIT
                 and (type(owner) is int and 0 <= owner <= 2147483647
                      or owner in ('TARGET', 'MASTER', 'ASSI', 'PLAYER', 'ARG', 'LOCAL', 'RESULT', 'FLAG', 'TFLAG', 'GLOBAL')
                      and owner not in symbols.reserved and owner not in symbols.private
                      and owner not in symbols.shared and owner not in symbols.macros
                      and symbols.macro_names is not None and owner not in symbols.macro_names and owner not in symbols.constant_keys
                      and owner.casefold() not in symbols.methods))
    elif name in ('FINDCHARA', 'CMATCH'):
        valid = (2 <= len(args) <= 4 and isinstance(args[0], Slot)
                 and args[0].bank in CHAR_ARRAYS | NAMES | {'NO', 'CSTR'}
                 and kinds[0] == kinds[1] and 's' not in kinds[2:])
    elif name in ('GROUPMATCH', 'NOSAMES', 'ALLSAMES'):
        valid = 2 <= len(args) <= 256 and len(set(kinds)) == 1
    elif name == 'GETTIMES':
        valid = kinds == '' and symbols.native and symbols.game and symbols.engine_ordered
    elif name == 'GETTIME':
        valid = kinds == '' and symbols.native
    elif name == 'GETKEY':
        valid = kinds == 'i' and symbols.native
    elif name == 'ENCODETOUNI':
        valid = kinds == 's' and symbols.native or ordered and kinds == 'si'
    elif name == 'MAXARRAY':
        # Preserve the live head. TCVAR keeps its fixed character-column form;
        # other static/private/system 1D integer vectors use the host defaults.
        head = args[0] if 1 <= len(args) <= 3 else None
        valid = False
        size: int | None = None
        if (symbols.native and symbols.headers_known and kinds in ('i', 'ii', 'iii')
                and head is not None and type(head) is Slot and not is_text(head)):
            if (kinds == 'iii' and head.bank == 'TCVAR'
                    and len(head.indices) == 2 and type(head.indices[1]) is int
                    and 0 <= head.indices[1] < _HOST_ARRAY_LIMIT
                    and (type(head.indices[0]) is int and 0 <= head.indices[0] <= 2147483647
                         or head.indices[0] in ('TARGET', 'MASTER', 'PLAYER', 'ASSI')
                         and head.indices[0] not in symbols.reserved)
                    and head.bank not in symbols.private and head.bank not in symbols.shared
                    and head.bank not in symbols.reserved
                    and (symbols.macro_names is None or 'TCVAR' not in symbols.macro_names)):
                valid = True
            elif head.indices == (0,):
                key = head.bank.upper()
                if key in symbols.private:
                    size = symbols.private[key]
                    valid = (type(size) is int and size > 0 and key not in symbols.const_int)
                elif (decl := symbols.shared_decl(head.bank)) is not None:
                    size = decl.size
                    valid = (decl.name == head.bank and decl.kind == 'int' and not decl.chara
                             and decl.second is None and decl.third is None
                             and head.bank not in symbols.macros and symbols.macro_names is not None and key not in symbols.macro_names
                             and key not in symbols.constant_keys and head.bank.casefold() not in symbols.methods)
                else:
                    valid = (head.bank in _SEARCH_ARRAYS and head.bank not in symbols.reserved)
                    size = symbols.sum_sizes.get(head.bank)
        if valid and size is not None:
            for bound in args[1:]:
                _check_builtin_bound(bound, size)
    elif (name == 'FINDELEMENT' and kinds in ('ii', 'iii', 'iiii') and type(args[0]) is Slot
          and (decl := symbols.shared_decl(args[0].bank)) is not None and decl.const_values is not None):
        # ff3ce7e checks the head cell, then searches [start,end), not [cell,end).
        # Missing start/end use the host defaults 0 and the vector's full length.
        # Keep the live ARG and the original VariableTerm; no folding or borrowing.
        head, needle = args[0], args[1]
        start = args[2] if len(args) >= 3 else 0
        end = args[3] if len(args) >= 4 else decl.size
        valid = (symbols.native and symbols.headers_known and decl.kind == 'int'
                 and not decl.chara and decl.second is None and decl.size == len(decl.const_values)
                 and head.bank.upper() not in symbols.private and len(head.indices) == 1
                 and type(head.indices[0]) is int and 0 <= head.indices[0] < decl.size
                 and direct_int_cell(needle, symbols)
                 and (needle.bank == 'ARG' and needle.indices[0] < symbols.sum_sizes.get('ARG', 0)
                      or symbols.engine_ordered and type(symbols.private.get(canonical_key(needle.bank))) is int
                      and needle.indices[0] < symbols.private[canonical_key(needle.bank)])
                 and type(start) is int and start == 0 and type(end) is int and 0 < end <= decl.size)
    elif (ordered and name == 'FINDELEMENT' and kinds == 'iii' and type(args[0]) is Slot
          and (decl := symbols.shared_decl(args[0].bank)) is not None and decl.chara):
        # CHARADATA is one vector per actor. The actor is a live, unit-local
        # scalar; the zero column and zero search start are independent.
        head, needle, start = args
        actor, column = head.indices
        valid = (decl.kind == 'int' and decl.name == head.bank and decl.second is None and decl.third is None
                 and not _index_shadowed(name, symbols) and type(needle) is int and type(start) is int and start == 0
                 and type(column) is int and column == 0 and type(actor) is Index
                 and direct_int_cell(actor.value, symbols) and actor.value.indices == (0,)
                 and type(symbols.private.get(canonical_key(actor.value.bank))) is int)
    elif name in ('MATCH', 'FINDELEMENT'):
        # Both methods use the array identity. A bare head renders as its canonical :0.
        if (ordered and name == 'MATCH' and kinds in ('ii', 'iii', 'iiii') and type(args[0]) is Slot
                and args[0].bank == 'TCVAR' and len(args[0].indices) == 2
                and all(type(i) is int for i in args[0].indices) and args[0].indices[1] == 0):
            valid = True
        elif name == 'MATCH' and _match_cflag(args, symbols):
            valid = True
        else:
            if (not 2 <= len(args) <= (4 if name == 'MATCH' else 5) or not isinstance(args[0], Slot)
                    or args[0].indices != (0,) or kinds[0] != kinds[1] or 's' in kinds[2:]):
                raise Invalid('builtin-arguments')
            head = args[0]
            key = head.bank.upper()
            if key in symbols.private:
                size = symbols.private[key]  # None is REF, a tuple is a matrix.
                valid = (type(size) is int and size > 0 and
                         (type(head) is SharedTextSlot and symbols.private_text[key] == head.bank
                          if key in symbols.private_text else type(head) is Slot and not is_text(head)))
                # REF borrows its extent at link time. Only a rank-one head
                # reaches this branch, and frame.range checks the actual bounds.
                if ordered and size is None and (name == 'FINDELEMENT' or symbols.game and not symbols.author_source):
                    valid = (type(head) is SharedTextSlot if key in symbols.private_text else type(head) is Slot)
                if valid and size is not None:
                    # UserDefinedVariableToken checks each endpoint independently, including length.
                    for bound in args[2:4]:
                        _check_builtin_bound(bound, size)
            elif name == 'FINDELEMENT' and (decl := symbols.shared_decl(head.bank)) is not None:
                # The bound shared token, not a copy of the first value, is searched.
                valid = (symbols.native and symbols.headers_known and decl.name == head.bank and not decl.chara
                         and decl.second is None and decl.third is None and decl.const_values is None
                         and (decl.kind == 'int' and type(head) is Slot
                              or ordered and decl.kind == 'str' and type(head) is SharedTextSlot))
                if valid:
                    for bound in args[2:4]:
                        _check_builtin_bound(bound, decl.size)
            elif name == 'MATCH' and (decl := symbols.shared_decl(head.bank)) is not None:
                if (ordered and symbols.game and not symbols.author_source and kinds == 'ii'
                        and type(head) is Slot and decl.name == head.bank == 'PAIR_COLUMN_TYPE'
                        and decl.kind == 'int' and decl.const_values is not None
                        and _varsize_const_length((Literal(head.bank),), symbols) == 2
                        and not _index_shadowed(name, symbols) and not _index_shadowed('GROUPMATCH', symbols)):
                    # Keep the declaration identity until the linked ERH is checked.
                    return Builtin(name, args)
                # MATCH keeps the live shared array identity; only 1D non-const heads.
                valid = (symbols.native and symbols.headers_known and decl.name == head.bank
                         and not decl.chara and decl.second is None and decl.third is None
                         and decl.const_values is None
                         and head.bank not in symbols.macros and symbols.macro_names is not None and key not in symbols.macro_names
                         and key not in symbols.constant_keys and head.bank.casefold() not in symbols.methods
                         and (decl.kind == 'str') == is_text(args[1]))
                if valid:
                    for bound in args[2:4]:
                        _check_builtin_bound(bound, decl.size)
            else:
                valid = head.bank in _SEARCH_ARRAYS
    else:
        valid = kinds in _SIGNATURES.get(name, ())
    if not valid:
        raise Invalid('builtin-arguments')
    if name == 'GCREATED':
        gid = args[0]
        if (not symbols.headers_known or name.casefold() in symbols.methods or name in symbols.shared
                or name in (symbols.macro_names or ()) or name in symbols.constant_keys):
            raise Unsupported('builtin-shadow')
        if not (type(gid) is int and 0 <= gid <= 2147483647
                or isinstance(gid, Slot) and not is_text(gid) and stable_index(gid)
                or ordered and symbols.game and not symbols.author_source and type(gid) is Builtin
                   and gid.name == 'TOINT' and len(gid.args) == 1 and stable_index(gid.args[0])):
            raise Invalid('gcreated-gid')
    if name == 'UNICODE':
        _check_builtin_bound(args[0], 0xffff)
    if name == 'GETBIT' and isinstance(args[1], int) and not 0 <= args[1] <= 63:
        raise Invalid('bit-position')
    return Builtin(name, args)


class Parameter(NamedTuple):
    dest: Slot
    default: int | Literal | None  # None requires an explicit actual (REF or TARGET).

    def render(self) -> str:
        if self.default is None:
            return self.dest.bank
        default = render(self.default)
        if isinstance(self.default, Literal):
            # A raw [[ makes the declaration scan opaque. Break every overlapping pair.
            default = re.sub(r'(?<=\[)\[', r'\\[', default)
        return f'{self.dest.render()} = {default}'



def render(value: Operand | BorrowedIntVector | BorrowedTextVector | Format) -> str:
    if isinstance(value, Format):
        return f'@"{value.render(quoted=True)}"'
    if isinstance(value, (BorrowedIntVector, BorrowedTextVector)):
        return value.bank
    if isinstance(value, int):
        return str(value)
    if isinstance(value, Literal):
        text = value.text.replace('\\', '\\\\').replace('"', r'\"').replace('\n', r'\n').replace('\t', r'\t')
        return '"' + text + '"'
    if isinstance(value, ConditionalText):
        return value.render()
    if isinstance(value, RandomRange):
        return f'RAND({render(value.low)}, {render(value.high)})'
    if isinstance(value, RandomIndex):
        return 'RAND:(' + render(value.bound) + ')'
    if isinstance(value, Draw):
        return 'RAND:' + str(value.bound if value.modulo is None else value.modulo)
    if isinstance(value, GetNum):
        return f'GETNUM({value.bank}, {render(value.key)})'
    if isinstance(value, CsvText):
        return f'CSVCSTR({render(value.number)}, {render(value.index)})'
    if isinstance(value, StyleRead):
        return value.name + '()'
    if isinstance(value, (Choice, TextChoice)):
        return f'({render(value.test)} ? {render(value.yes)} # {render(value.no)})'
    if isinstance(value, Builtin) and value.name in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT'):
        return value.name + '(' + ', '.join('' if a is None else render(a) for a in value.args) + ')'
    if isinstance(value, (Method, Builtin)):
        name = value.name.upper() if value.name.upper() in INSTRUCTION_METHODS else value.name
        return name + '(' + ', '.join(map(render, value.args)) + ')'
    if isinstance(value, Slot):
        return value.render()
    if len(value.args) == 1:
        if value.op in ('++', '--'):
            return render(value.args[0]) + value.op
        if value.op in ('preinc', 'predec'):
            return ('(++' if value.op == 'preinc' else '(--') + render(value.args[0]) + ')'
        return f'({value.op}{render(value.args[0])})'
    left, right = value.args
    return f'({render(left)} {value.op} {render(right)})'


def integer_literal(token: str) -> bool:
    # The host reads the magnitude as Int64 before applying unary minus.
    digits = token.removeprefix('-')
    return NUMBER.fullmatch(digits) is not None and int(digits) < 2**63


def unsigned(token: str) -> int:
    if token.startswith('-') or not integer_literal(token):
        raise Invalid('integer')
    return int(token)


def bank_name(token: str, parameters: tuple[str, ...], *, ordered: bool = False) -> str:
    """Resolve references to the declaration spelling, not the caller spelling."""
    if ordered:
        key = canonical_key(token)
        return next((name for name in parameters if canonical_key(name) == key), key)
    for exact in parameters:
        if token == exact:
            return exact
        if token.upper() == exact.upper() or token.casefold() == exact.casefold():
            raise Invalid('private-spelling')
    return token.upper()


def slot(text: str, symbols: Symbols | None = None, *, string: bool = False) -> Slot:
    base, *parts = text.split(':')
    return _resolve_slot(base, parts, symbols, string)


def tcvar_text_destination(text: str, symbols: Symbols, owners: set[str]) -> Slot | None:
    # SET only. The draft encloses each nested live cell in parentheses.
    match = re.fullmatch(r'TCVAR:(\w+|\(\w+:0\)):(\w+|\(\w+:0\))', text)
    if not match:
        return None
    actor, column = (part[1:-3] if part.startswith('(') else part for part in match.groups())
    if column.upper() not in symbols.private_text:
        return None  # Leave literal columns and ordinary integer axes alone.
    if (not symbols.headers_known or symbols.macro_names is None or not symbols.sum_sizes.get('TCVAR')
            or 'TCVAR' in symbols.private or column in symbols.const_text
            or symbols.private_text[column.upper()] != column):
        raise Unsupported('tcvar-keyword')
    for word in ('TCVAR', actor, column):
        key = word.upper()
        if (key in symbols.reserved or key in symbols.macro_names or key in symbols.constant_keys
                or word.casefold() in symbols.methods or any(n.casefold() == word.casefold() for n in symbols.shared)):
            raise Unsupported('tcvar-keyword')
    if actor == 'ARG' and match[1] == actor:
        if 'ARG' in symbols.private or not symbols.sum_sizes.get('ARG'):
            raise Unsupported('tcvar-keyword')
        row = actor
    elif actor in owners:
        row = Index(slot(actor, symbols))
    else:
        raise Unsupported('tcvar-keyword')
    if type(symbols.private.get(column.upper())) is not int:
        raise Unsupported('tcvar-keyword')  # A borrowed text vector has no local capacity.
    return Slot('TCVAR', (row, KeywordIndex(slot(column, symbols, string=True))))


def _declared_index(indices, size, symbols, *, text=False):
    if isinstance(size, tuple):
        if len(indices) != len(size):
            return False
        for i, bound in enumerate(size):
            axis = [indices[i]]
            if not _declared_index(axis, bound, symbols):
                return False
            indices[i] = axis[0]
        return True
    if len(indices) != 1:
        return False
    index = indices[0]
    if isinstance(index, str) and symbols.native:
        index = indices[0] = Index(Slot(index, (0,)))
    if size is None:
        # REF has no extent until binding. Only a private array can supply it;
        # reject impossible literals, leaving actual bounds to the host.
        if not symbols.native:
            return False
        value = index.value if isinstance(index, Index) else index
        if isinstance(value, int):
            return 0 <= value < (65536 if text else 1_000_000)
        # Borrowed arrays retain their actual bounds. Permit stable integer
        # arithmetic only; in particular a dynamic write cannot call or draw.
        return ((isinstance(value, Slot) or symbols.engine_ordered and isinstance(value, (Expr, Builtin)))
                and not is_text(value) and stable_index(value))
    if isinstance(index, int):
        return 0 <= index < size
    if not symbols.native:
        return False
    return not isinstance(index.value, int) or 0 <= index.value < size


def stable_index(value) -> bool:
    """A destination must not invoke a method or sample, even via a nested index."""
    if isinstance(value, (int, Literal, CsvText, StyleRead)):
        return True
    if isinstance(value, Slot):
        return all(not isinstance(i, (Index, KeywordIndex)) or stable_index(i.value) for i in value.indices)
    if isinstance(value, (Expr, Builtin)):
        if isinstance(value, Expr) and value.op in ('++', '--', 'predec', 'preinc'):
            return False
        if isinstance(value, Builtin) and (value.name.startswith(('host.', 'dt.', 'map.', 'qol.', 'dispatch.'))
                                           or value.name == 'closed.captures'
                                           or value.name == 'ERDNAME' or value.name in NON_RESTRUCTURABLE_BUILTINS):
            return False
        return all(map(stable_index, value.args))
    if isinstance(value, Choice):
        return all(map(stable_index, (value.test, value.yes, value.no)))
    return False


def _const_vector_axis(axis, symbols: Symbols) -> bool:
    # Only live integer cells and arithmetic on them. Never turn an invalid
    # constant expression into a deferred read, or evaluate a dynamic index here.
    live = False
    pending = [axis]
    while pending:
        value = pending.pop()
        if type(value) is int:
            continue
        if type(value) is Expr and value.op in ('+', '-', '*') and len(value.args) == 2:
            pending.extend(value.args)
            continue
        if (type(value) is not Slot or is_text(value) or len(value.indices) != 1
                or type(value.indices[0]) is not int or symbols.readonly_integer(value.bank)
                or symbols.private.get(value.bank.upper(), 0) is None):
            return False
        live = True
    return live


def direct_int_cell(value, symbols: Symbols) -> bool:
    # Only an already resolved integer read. No computed axis or REF borrow.
    return (type(value) is Slot and not is_text(value) and len(value.indices) == 1
            and type(value.indices[0]) is int and 0 <= value.indices[0] <= 2147483647
            and symbols.private.get(value.bank.upper(), 0) is not None)


def ordered_bound(value) -> bool:
    if type(value) is int:
        return 0 <= value <= 2147483647
    if type(value) is Slot:
        return not is_text(value) and stable_index(value)
    if type(value) not in (Expr, Builtin):
        return False
    op = value.op if type(value) is Expr else value.name
    return len(value.args) == BOUND_ARITY.get(op) and all(map(ordered_bound, value.args))


def _range_extreme(value, name: str, op: str) -> bool:
    # MIN(cell, cell - cell) / MAX(cell, cell + cell). Only direct integer
    # reads: a computed axis could hide a call, draw or negative literal.
    if not (type(value) is Builtin and value.name == name and len(value.args) == 2):
        return False
    first, delta = value.args
    return (type(delta) is Expr and delta.op == op and len(delta.args) == 2
            and all(type(cell) is Slot and not is_text(cell)
                    and all(type(i) in (int, str) for i in cell.indices)
                    for cell in (first, *delta.args)))


def _price_cell(cell, symbols: Symbols) -> bool:
    return (type(cell) is Slot and not is_text(cell) and len(cell.indices) == 1
            and type(cell.indices[0]) is int and 0 <= cell.indices[0] <= 2147483647
            and symbols.private.get(cell.bank.upper(), 0) is not None and cell.bank.upper() not in symbols.reserved)


# ff3ce7e ConstantData caps configurable 1D arrays. The live table may be shorter.
_HOST_ARRAY_LIMIT = 1_000_000


def _name_cell_axis(axis: str | Index, symbols: Symbols) -> Index:
    # ReduceVariableArgument binds a bare declared variable before CSV keywords.
    # The draft spells the same live first cell as (bank:0), not its sampled value.
    if isinstance(axis, Index):
        if (symbols.engine_ordered and type(axis.value) is Slot and axis.value.bank in ARRAYS
                and len(axis.value.indices) == 1 and type(axis.value.indices[0]) is int):
            if _index_shadowed(axis.value.bank, symbols):
                raise Unsupported('index')
            return axis
        if type(axis.value) is not Slot or is_text(axis.value):
            raise Unsupported('index')
        name = axis.value.bank
        if axis.value.indices != (0,):
            key = canonical_key(name)
            if (symbols.engine_ordered and symbols.game and not symbols.author_source
                    and type(symbols.private.get(key)) is int and key not in symbols.private_text
                    and key not in symbols.const_int and key not in symbols.reserved and not symbols.has_shared(name)
                    and key not in symbols.macro_names and key not in symbols.constant_keys
                    and name.casefold() not in symbols.methods and stable_index(axis.value)):
                # The inner subscript was bound by _resolve_slot. Retain it;
                # the CSV lookup consumes the live cell, not vector[0].
                return axis
            raise Unsupported('index')
    else:
        name = axis
    key = name.upper()
    if (not NAME.fullmatch(name) or key in symbols.macro_names or key in symbols.constant_keys
            or name.casefold() in symbols.methods or key in ARRAYS | READONLY | CHAR_ARRAYS | STRINGS
            or key in _NAME_READS | NAMES | {'CSTR', 'NO', 'RAND'}):
        raise Unsupported('index')
    if shared := symbols.shared_decl(name):
        if (shared.kind != 'int' or shared.chara or shared.second is not None
                or shared.const_values is not None or key in symbols.private):
            raise Unsupported('index')
    elif (type(symbols.private.get(key)) is not int or key in symbols.private_text
          or key in symbols.const_int or key in symbols.reserved):
        raise Unsupported('index')
    return Index(_resolve_slot(name, [], symbols, False))


def _index_shadowed(key: str, symbols: Symbols, *, shared: bool = False) -> bool:
    # A checked ERH declaration itself reserves the key in the native loader.
    return (not symbols.headers_known or symbols.macro_names is None or key in symbols.macro_names
            or key in symbols.private or (not shared and key in symbols.reserved) or symbols.has_shared(key) != shared
            or key in symbols.macros or key in symbols.constant_keys or key.casefold() in symbols.methods)


def _column_number(table: str, part: str, symbols: Symbols) -> int | None:
    # CSV keys are exact, unlike variable names. Never fold or translate text.
    entry = symbols.names.get((table, part))
    if entry is not None:
        return entry.number
    alias = COLUMN_ALIASES.get((table, part)) if symbols.engine_ordered and symbols.native else None
    if alias is not None:
        label, expected = alias
        target = symbols.names.get((table, label))
        if target is not None and target.number == expected and not _index_shadowed(canonical_key(part), symbols):
            return target.number
    return None


def _resolve_slot(token: str, parts: list[str | Index], symbols: Symbols | None, string: bool,
                  *, price_field: bool = False) -> Slot:
    ordered = bool(symbols and symbols.native and symbols.engine_ordered)
    bank = bank_name(token, symbols.private_parameters if symbols else (), ordered=ordered)
    if ordered:
        token = symbols.private_text.get(canonical_key(bank), bank)
        if bank in SYSTEM_SCALARS['str'] | SYSTEM_SCALARS['int']:
            if (parts or not symbols.headers_known or bank in symbols.reserved or bank in symbols.private
                    or symbols.has_shared(bank) or string != (bank in SYSTEM_SCALARS['str'])):
                raise Invalid('scalar-binding')
            return (SharedTextSlot if string else Slot)(bank, ())
    if bank in _NAME_READS:
        # Reuse a live Slot, not a folded CSV label or an effectful index.
        if (not string or token != bank or len(parts) > 1 or not symbols or not symbols.native
                or not symbols.headers_known or symbols.macro_names is None):
            raise Unsupported('symbol')
        axis = parts[0] if parts else '0'
        if ordered and isinstance(axis, str) and canonical_key(axis) in ARRAYS:
            axis = canonical_key(axis)
        def shadowed(k: str) -> bool:
            return (k in symbols.reserved or k in symbols.private or symbols.has_shared(k)
                    or k in symbols.macro_names or k in symbols.constant_keys or k.casefold() in symbols.methods)

        if shadowed(bank):
            raise Unsupported('symbol')
        if isinstance(axis, Index) or not (axis in ARRAYS or NUMBER.fullmatch(axis)):
            return _NameReadSlot(bank, (_name_cell_axis(axis, symbols),))
        if shadowed(axis):
            raise Unsupported('symbol')
        if axis in ARRAYS:
            return _NameReadSlot(bank, (axis,))
        if int(axis) >= _HOST_ARRAY_LIMIT:
            raise Invalid('index')
        return _NameReadSlot(bank, (int(axis),))
    if bank in ('EQUIPNAME', 'BASENAME') and not (
            symbols and symbols.native and symbols.headers_known and bank not in symbols.reserved):
        raise Unsupported('symbol')
    if bank == 'RAND':
        raise Unsupported('random-policy')
    # VariableParser inserts TARGET only under the verified permissive policy.
    character_array = bank in CHAR_ARRAYS or bank == 'CSTR'
    shared_decl = symbols.shared_decl(token) if symbols else None
    shared_chara = (shared_decl is not None and symbols.native and symbols.headers_known
                    and shared_decl.chara and shared_decl.second is None
                    and (shared_decl.kind == 'int' or ordered and string and len(parts) == 1))
    if shared_chara and len(parts) < 2 and (not parts and not ordered or symbols.macro_names is None
            or 'TARGET' in symbols.reserved or 'TARGET' in symbols.private
            or 'TARGET' in symbols.macro_names or symbols.has_shared('TARGET')):
        raise Unsupported('implicit-target')
    table = KEYWORDS.get(bank, bank)
    column_axis = int(character_array)
    if ordered and symbols.game:
        if bank == 'ITEMPRICE' and not symbols.author_source and not _index_shadowed(bank, symbols):
            table = 'ITEM'  # GetKeywordDictionary shares names, not array extents.
        elif shared_decl is not None and shared_decl.second is None:
            table = canonical_key(shared_decl.name)
            column_axis = int(shared_decl.chara)
        elif (shared_decl is not None and shared_decl.chara and shared_decl.kind == 'int'
              and shared_decl.second is not None and shared_decl.third is None
              and canonical_key(bank) not in symbols.private):
            table = canonical_key(shared_decl.name) + '@2'
            column_axis = 2
        elif canonical_key(bank) in symbols.private:
            # A same-named local does not inherit the ERH variable's CSV.
            column_axis = -1
    keyword_axis = _KEYWORD_AXIS.get(bank) if symbols and symbols.native else None
    if ordered and bank in LIVE_COLUMNS:
        keyword_axis = LIVE_COLUMNS[bank]
    if ((character_array and len(parts) < 2) or (bank in NAMES | {'NO'} and not parts)
            or (shared_chara and len(parts) < 2)):
        if symbols is None or symbols.system_no_target is None:
            raise Unsupported('implicit-target')
        if symbols.system_no_target:
            raise Invalid('target-forbidden')
        parts = (['TARGET', *(parts or ['0'])] if character_array or shared_chara
                 else ['TARGET'])
    ordinary = STRINGS if string else ARRAYS
    indices: list[int | str | Index | KeywordIndex] = []
    matrix_columns = (ordered and symbols.game and not symbols.author_source and shared_decl is not None
                      and shared_decl.kind == 'int' and not shared_decl.chara and shared_decl.second is not None
                      and shared_decl.third is None and canonical_key(bank) not in symbols.private)
    for i, part in enumerate(parts):
        if matrix_columns:
            # VAR2D: each declared dimension has its own exact keyword table.
            # Never infer a missing column from a similar generated constant.
            table = f'{canonical_key(shared_decl.name)}@{i + 1}'
            column_axis = i if table in symbols.seen_tables else -1
        if isinstance(part, Index):
            if is_text(part.value):
                if i != keyword_axis or not isinstance(part.value, Slot):
                    raise Invalid('index-expression')
                indices.append(KeywordIndex(part.value))
            else:
                indices.append(part)
            continue
        key = canonical_key(part) if ordered else part.upper()
        if ordered and key in CHAR_ARRAYS:
            # ReduceVariableArgument binds one *bare* name here. The next
            # colon belongs to the outer slot. ReduceVariable supplies the
            # inner TARGET and column exactly as for a standalone bare read.
            if _index_shadowed(key, symbols) or _index_shadowed('TARGET', symbols):
                raise Unsupported('index')
            indices.append(Index(_resolve_slot(key, [], symbols, False)))
        elif (ordered and (fixed := symbols.constant(part)) is not None
              and key not in ARRAYS | CHAR_ARRAYS | STRINGS | READONLY | NAMES | {'RAND', 'CSTR', 'NO'}):
            # Punctuated constants are whole identifiers, not CSV aliases.
            if not 0 <= fixed <= 2147483647:
                raise Invalid('index')
            indices.append(fixed)
        elif ordered and key in symbols.private and not re.fullmatch(r'\w+', part):
            indices.append(Index(_resolve_slot(part, [], symbols, False)))
        elif symbols and symbols.native and not re.fullmatch(r'\w+', part):
            # Punctuated names require exact, unique table evidence, never
            # a macro, variable or declaration with competing ownership.
            if (not symbols.headers_known or i != column_axis or (table, part) not in symbols.names
                    or key in symbols.reserved or canonical_key(part) in symbols.reserved
                    or key in symbols.private or key in symbols.macros or symbols.has_shared(part)
                    or ordered and _index_shadowed(key, symbols)):
                raise Unsupported('index')
            indices.append(symbols.names[table, part].number)
        elif key in ARRAYS:
            if ordered and (key in symbols.private or key in symbols.reserved or symbols.has_shared(key)):
                raise Unsupported('index')
            if (symbols and symbols.native and i == keyword_axis and bank == 'ITEM'
                    and key == 'RESULT' and 'RESULT' not in symbols.private
                    and not symbols.has_shared('RESULT')):
                indices.append(Index(_resolve_slot('RESULT', [], symbols, False)))
            else:
                indices.append(key)
        elif part.isascii() and part.isdigit():
            indices.append(unsigned(part))
        elif symbols and (macro := symbols.macro(part)) is not None:
            indices.append(macro.number)
        elif (symbols and i == keyword_axis and
              (key in symbols.private_text or key in STRINGS or
               (shared_part := symbols.shared_decl(part)) is not None and shared_part.kind == 'str')):
            indices.append(KeywordIndex(_resolve_slot(part, [], symbols, True)))
        elif symbols and symbols.native and (key in symbols.private or symbols.has_shared(part)):
            if key in symbols.private_text or (shared_part := symbols.shared_decl(part)) is not None and shared_part.kind == 'str':
                raise Invalid('index-type')
            indices.append(Index(_resolve_slot(part, [], symbols, False)))
        elif symbols and symbols.native and not ordered and (fixed := symbols.constant(part)) is not None:
            if not 0 <= fixed <= 2147483647:
                raise Invalid('index')
            indices.append(fixed)
        elif (symbols and symbols.headers_known and i == column_axis
              and key not in symbols.reserved and key not in symbols.private
              and key not in READONLY | CHAR_ARRAYS | STRINGS | NAMES | {'CSTR', 'NO', 'RAND'}
              # Without parentheses GetFunctionMethod checks REF methods only, not ordinary
              # #FUNCTION labels. Only an exact CSV key can coexist with such a label.
              and (not ordered or key not in (symbols.macro_names or ())
                   and (part.casefold() not in symbols.methods or (table, part) in symbols.names))
              and (number := _column_number(table, part, symbols)) is not None):
            indices.append(number)
        else:
            raise Unsupported('index')
    if ordered and bank in LIVE_COLUMNS and len(indices) == 2 and isinstance(indices[1], KeywordIndex):
        column = indices[1].value
        column_key = canonical_key(column.bank)
        if (column.indices != (0,) or symbols.private_text.get(column_key) != column.bank
                or type(symbols.private.get(column_key)) is not int or column.bank in symbols.const_text):
            raise Unsupported('index')
    if bank == 'ITEMPRICE' and (ordered or price_field):
        if (not symbols or not symbols.native or not symbols.headers_known or string or len(indices) != 1
                or bank in symbols.reserved or bank in symbols.private or symbols.has_shared(token)
                or bank in symbols.macros or bank in symbols.constants):
            raise Unsupported('symbol')
        axis, = indices
        if not (ordered and isinstance(axis, Index) and type(axis.value) is GetNum and axis.value.bank == 'ITEM'
                or ordered and symbols.game and not symbols.author_source and isinstance(axis, Index)
                and type(axis.value) is Method and axis.value.name in symbols.methods
                and axis.value.name not in symbols.text_methods and symbols.sum_sizes.get(bank, 0) > 0
                or ordered and symbols.game and not symbols.author_source and isinstance(axis, Index)
                and type(axis.value) is Expr and _const_vector_axis(axis.value, symbols)
                and symbols.sum_sizes.get(bank, 0) > 0
                or isinstance(axis, Index) and _price_cell(axis.value, symbols)
                or isinstance(axis, int) and 0 <= axis < _HOST_ARRAY_LIMIT
                or isinstance(axis, str) and axis in ARRAYS and axis not in symbols.reserved):
            raise Unsupported('index')
        if ordered:
            if (symbols.macro_names is None or bank in symbols.macro_names or bank in symbols.constant_keys
                    or bank.casefold() in symbols.methods or isinstance(axis, int) and axis >= symbols.sum_sizes.get(bank, 0)):
                raise Unsupported('price-context')
            return Slot(bank, (axis,))
        return _PriceSlot(bank, (axis,))
    if symbols and bank.upper() in symbols.private_text:
        if not indices:
            indices.append(0)
        if (not string or symbols.private_text[bank.upper()] != token
                or not _declared_index(indices, symbols.private[bank.upper()], symbols, text=True)):
            raise Invalid('private-text-index')
        if (not parts and symbols.private[bank.upper()] is None
                and any(symbols.private.get(canonical_key(n)) is not None for n in symbols.private_parameters)):
            return BareTextSlot(token, (0,))  # Mixed REF: never an implicit scalar read.
        return SharedTextSlot(token, tuple(indices))
    if symbols and (shared := symbols.shared_decl(token)) is not None:
        if not ordered and shared.name != token:
            raise Unsupported('symbol')
        if string != (shared.kind == 'str'):
            raise Invalid('shared-type')
        if not indices:
            indices.append(0)
        if shared.third is not None:
            if shared.chara or shared.second is None or len(indices) != 3:
                raise Invalid('shared-dimension')
            if not _declared_index(indices, (shared.size, shared.second, shared.third), symbols):
                raise Invalid('shared-index')
        elif shared.chara or shared.second is not None:
            if symbols.game and shared.chara and shared.second is not None:
                if not _declared_index(indices, (2**31, shared.size, shared.second), symbols):
                    raise Invalid('shared-index')
                return (SharedTextSlot if string else Slot)(shared.name, tuple(indices))
            if len(indices) != 2 or (shared.chara and shared.second is not None):
                raise Invalid('shared-dimension')
            # Only the column has a declared length. The host resolves the
            # current character at evaluation time; never flatten it to a row.
            bounds = (2**31, shared.size) if shared.chara else (shared.size, shared.second)
            if not _declared_index(indices, bounds, symbols):
                raise Invalid('shared-index')
        elif not _declared_index(indices, shared.size, symbols):
            raise Invalid('shared-index')
        if shared.const_values is not None and isinstance(indices[0], Index):
            # Preserve live named axes and their canonical draft spelling, not arbitrary calls.
            axis = indices[0].value
            if type(axis) is RandomIndex:
                # Keep the draw in the read. Prove its whole [0, bound) domain without sampling.
                if not (symbols.native and symbols.headers_known and symbols.compati_rand is False
                        and shared.kind == 'int' and not shared.chara and shared.second is None
                        and shared.size == len(shared.const_values) and type(axis.bound) is int
                        and 0 < axis.bound <= shared.size):
                    raise Unsupported('index')
            elif not (type(axis) is int or type(axis) is Slot and axis.indices == (0,) and not is_text(axis)
                      or symbols.native and symbols.headers_known and _const_vector_axis(axis, symbols)
                      or symbols.game and symbols.engine_ordered and symbols.headers_known and type(axis) is Slot
                      and axis.bank == 'TEQUIP' and len(axis.indices) == 2 and stable_index(axis)
                      and not _index_shadowed(axis.bank, symbols) and shared.size == len(shared.const_values)):
                raise Unsupported('index')
        return (SharedTextSlot if string else Slot)(shared.name, tuple(indices))
    if not string and symbols and bank.upper() in symbols.private:
        if not indices:
            indices.append(0)
        size = symbols.private[bank.upper()]
        if not _declared_index(indices, size, symbols):
            raise Invalid('private-index')
        # Identity is relative to the owning Unit, never to the caller.
        cell = Slot(bank, tuple(indices))
        if isinstance(size, tuple) and not stable_index(cell):
            raise Unsupported('unstable-index')
        return cell
    if bank in ordinary:
        if not indices:
            indices.append(0)
        width = 1
    elif bank in (NAMES if string else {'NO'}):
        width = 1
    elif (string and bank == 'CSTR') or (not string and bank in CHAR_ARRAYS):
        width = 2
    else:
        raise Unsupported('symbol')
    if len(indices) > width:
        raise Invalid('dimension')
    if len(indices) < width:
        raise Unsupported('implicit-target')
    if symbols and symbols.native and (bank in ordinary or character_array):
        # The actor is not a column. Parenthesized literals bind as SingleTerm too.
        column = indices[-1]
        if isinstance(column, Index):
            column = column.value
        if type(column) is int and not 0 <= column < _HOST_ARRAY_LIMIT:
            raise Invalid('index')
    return Slot(bank, tuple(indices))


def _bounded_ifrand(tokens: list[str], symbols: Symbols) -> bool:
    # Budget only a complete bound call. Quoted strings/forms are single
    # tokens. The normal argument parser below still binds each term, keeps
    # omissions and bare-name evidence, and checks nested call boundaries.
    if (symbols.author_source or tokens[0].casefold() != 'ifrand' or tokens[1] != '('
            or tokens[-1] != ')' or 'ifrand' not in symbols.methods or 'ifrand' in symbols.text_methods):
        return False
    start, depth, count = 2, 0, 0
    for i in range(2, len(tokens)):
        token = tokens[i]
        if depth == 0 and token in (',', ')'):
            if token == ')' and i != len(tokens) - 1 or i - start > 128:
                return False
            if token == ',' or i > start:
                count += 1
            start = i + 1
        elif token == '(':
            depth += 1
        elif token == ')':
            depth -= 1
    return start == len(tokens) and 2 <= count <= 40


def expression(text: str, symbols: Symbols | None = None, *, actual: bool = False, callf: bool = False,
               author_condition: bool = False, percent_field: bool = False, price_field: bool = False,
               call_head: bool = False, format_field: bool = False, append_args: tuple[Slot, ...] = (),
               return_root: bool = False, guard: bool = False, float_set: bool = False) -> Operand | Format:
    """Integer result unless parsing a value argument. Preserve operand order."""
    tokens = _expression_tokens(text, symbols) if symbols and symbols.native else TOKEN.findall(text)
    if symbols and symbols.game_macros:
        # HeaderFileLoader registers token replacements, not evaluated values.
        # Do not expand text inside quoted tokens or assume a macro is pure.
        tokens = [item for t in tokens for item in (TOKEN.findall(symbols.game_macros[canonical_key(t)])
                  if canonical_key(t) in symbols.game_macros else (t,))]
    # GROUPMATCH may carry 256 arguments; retain the original depth limit.
    ordered = bool(symbols and symbols.native and symbols.engine_ordered)
    # Only bounded, fully parsed logical guards get additional column tokens.
    chain_guard = (guard and ordered and 128 < len(tokens) <= 384
                   and FOLD_MIN - 1 <= tokens.count('&&') + tokens.count('||') < GUARD_MAX)
    canonical_only = False
    if (not chain_guard and len(tokens) > 128 and not (ordered and _bounded_ifrand(tokens, symbols))
            and (not symbols or not symbols.native or _VARIADIC.isdisjoint(tokens)
                 or len(tokens) > 640 or len(tokens) - 2 * tokens.count(',') > 128)):
        # Drafts parenthesize every operator and spell out implicit indices.
        # Give only canonical native guards a bounded punctuation allowance;
        # the raw source budget and the wire depth limit do not change.
        if (not author_condition or not symbols or not symbols.native or len(tokens) > 384
                or sum(token not in ('(', ')', ':') for token in tokens) > 128):
            raise Unsupported('complexity')
        canonical_only = True
    tokens.append('')
    pos = 0
    hex_point = None

    def string_operand(form, parts, token):
        if not 1 <= len(parts) <= 16:
            raise Unsupported('string-form')
        # A whole first argument only. Never turn an individual price slot or
        # padded fragment into an operand of an enclosing expression.
        if (call_head and token.startswith('@"') and len(tokens) == 2
                and any(isinstance(p, (PaddedInteger, _PriceSlot)) for p in parts)):
            return _call_form(form, symbols)
        for i, part in enumerate(parts):
            if isinstance(part, str):
                part = Literal(part)
            elif isinstance(part, (PaddedLiteral, PaddedInteger, PaddedText)) or _contains_node(part, _PriceSlot):
                raise Unsupported('string-form')
            elif not is_text(part):
                if 'TOSTR' not in symbols.builtins or 'TOSTR' in symbols.reserved or 'TOSTR' in symbols.private:
                    raise Unsupported('string-form')
                part = Builtin('TOSTR', (part,))
            left = Expr('+', (left, part)) if i else part
        return left

    decimals = 0

    def parse(minimum: int, *, choice: bool = True, radix: bool = False, query_template: bool = False) -> Operand:
        nonlocal pos, hex_point, decimals
        token = tokens[pos]
        if not token or token == ')':
            raise Invalid('operand')
        pos += 1
        left: Operand
        if token == '(':
            left = parse(1, radix=radix)
            if tokens[pos] != ')':
                raise Invalid('parentheses')
            pos += 1
        elif (ordered and symbols.game and not symbols.author_source and token == '++'
              and symbols.private.get(key := canonical_key(tokens[pos])) == 1
              and key not in symbols.private_text and key not in symbols.const_int
              and any(canonical_key(d.name) == key and not d.dynamic
                      for d in getattr(symbols, 'unit_declarations', ()))):
            child = parse(8)
            if type(child) is not Slot or canonical_key(child.bank) != key or child.indices != (0,):
                raise Unsupported('prefix-destination')
            left = Expr('preinc', (child,))
        elif (token in ('++', '--') and ordered and symbols.game
              and (canonical_key(tokens[pos]) == 'LOCAL' or not symbols.author_source and tokens[pos] == '(')):
            # ReduceUnaryTerm examines the reduced variable. Grouping may
            # enclose a single fixed LOCAL, never a computed destination.
            if _index_shadowed('LOCAL', symbols):
                raise Unsupported('prefix-destination')
            child = parse(8)
            if (type(child) is not Slot or child.bank != 'LOCAL' or len(child.indices) != 1
                    or type(child.indices[0]) is not int):
                raise Unsupported('prefix-destination')
            left = Expr('preinc' if token == '++' else 'predec', (child,))
        elif token == '--' and ordered and symbols.game and append_args:
            # Only a fixed, actually bound by-value ARG may be mutated here.
            if canonical_key(tokens[pos]) != 'ARG' or _index_shadowed('ARG', symbols):
                raise Unsupported('prefix-destination')
            child = parse(8)
            if (type(child) is not Slot or child.bank != 'ARG' or len(child.indices) != 1
                    or type(child.indices[0]) is not int or child not in append_args):
                raise Unsupported('prefix-destination')
            left = Expr('predec', (child,))
        elif token in ('!', '~', '+', '-'):
            child = parse(8)
            if is_text(child):
                raise Invalid('unary-type')
            left = Expr(token, (child,))
        elif token.startswith(_FORM_START) and symbols and symbols.native:
            # Bare yen-at and @"..." are string operands. Keep conditionals lazy;
            # unpadded braces use the same Int64.ToString() as unary TOSTR.
            form = formatted(token[2:-1] if token.startswith('@"') else token, symbols,
                             dialogue=symbols.dialogue_operands)
            parts = form.fragments if isinstance(form, Format) else (form,)
            # Query linking needs the original typed fields. Padded or long
            # forms also stay intact to preserve evaluation order and widths.
            if (ordered and isinstance(form, Format) and token.startswith('@"')
                    and (query_template or len(parts) > 16 or any(isinstance(p, (PaddedLiteral, PaddedInteger, PaddedText))
                                                                 for p in parts)) and not _contains_node(form, _PriceSlot)):
                if len(parts) > 256:
                    raise Unsupported('string-form')
                left = form
            else:
                left = string_operand(form, parts, token)
        elif QUOTED.fullmatch(token):
            left = Literal(token[1:-1])
        elif symbols and symbols.native and _STRING.fullmatch(token):
            left = Literal(_unquote(token))
        elif (symbols and symbols.native and (ordered or radix) and BINARY_POWER.fullmatch(token)):
            if (not symbols.headers_known or symbols.macro_names is None or not ordered and len(tokens) != 2
                    or token.upper() in symbols.macro_names or token.upper() in symbols.macros
                    or token.upper() in symbols.reserved or token.upper() in symbols.private
                    or token.upper() in symbols.constant_keys or token in symbols.shared
                    or token.casefold() in symbols.methods):
                raise Unsupported('operator')
            left = 1 << int(token[2:])
        elif (ordered and symbols.game and not symbols.author_source
              and (power := DECIMAL_POWER.fullmatch(token))):
            # ff3ce7e ReadInt64: without a decimal point this is an integer.
            # Keep the significand, 10**n and product exact even in binary64.
            left = int(power[1]) * 10 ** int(power[2])
            if left > 2**53 or _index_shadowed(token.upper(), symbols):
                raise Unsupported('operator')
        elif (ordered and symbols.game and token.isascii() and token.isdigit() and tokens[pos] == '.'
              and tokens[pos+1].isascii() and tokens[pos+1].isdigit()):
            literal = token + '.' + tokens[pos+1]
            if len(literal) > 64 or literal not in text or re.search(r'\d[ \t]+\.|\.[ \t]+\d', text):
                raise Invalid('float-expression')
            decimals += 1
            left = Builtin('fp.d', (Literal(literal),))
            pos += 2
        elif token.isascii() and token.isdigit():
            # Only the native expression lexer accepts decimal zero padding.
            if symbols and symbols.native and len(token) <= 19:
                token = token.lstrip('0') or '0'
            left = unsigned(token)
        elif ((ordered or radix) and token.startswith(('0x', '0X', '0b', '0B'))
              and re.fullmatch(r'0(?:[xX][0-9a-fA-F]{1,16}|[bB][01]{1,64})', token)):
            # ff3ce7e ReadInt64 consumes one literal. Convert.ToInt64 treats
            # bit 63 as a sign; never draft that pattern as a positive value.
            key = token.upper()
            if (not symbols or not symbols.headers_known or symbols.macro_names is None
                    or key in symbols.macro_names or key in symbols.macros or key in symbols.private
                    or key in symbols.reserved or key in symbols.constant_keys or token in symbols.constants
                    or token in symbols.shared or token.casefold() in symbols.methods):
                raise Unsupported('operator')
            left = int(token, 0)
            if left >= 2**63:
                raise Unsupported('operator')
        elif (symbols and symbols.native and not NAME.fullmatch(token)
              and (literal := symbols.constant(token)) is not None):
            # An ERH symbol containing punctuation is an integer operand only;
            # it cannot become a label, method, assignment target or prefix.
            left = literal
        elif (NAME.fullmatch(token) or symbols and symbols.native and symbols.engine_ordered
              and (canonical_key(token) in symbols.private or symbols.game and
                   (symbols.has_shared(token) or token.casefold() in symbols.methods))):
            key = canonical_key(token) if ordered else token.upper()
            user_method = ordered and symbols.game and tokens[pos] == '(' and token.casefold() in symbols.methods
            builtin = None if user_method else key if symbols and symbols.native else token
            if ordered and key in INSTRUCTION_METHODS:
                token = key
            shared = symbols.shared_decl(token) if symbols else None
            string = shared.kind == 'str' if shared else key in STRINGS | _NAME_READS | NAMES | {'CSTR'}
            if symbols and key in symbols.private_text:
                string = True
            subs: list[str | Index] = []
            while tokens[pos] == ':':
                pos += 1
                if not tokens[pos]:
                    raise Invalid('index')
                if tokens[pos] == '(':
                    pos += 1
                    value = parse(1)
                    if tokens[pos] != ')':
                        raise Invalid('index-expression')
                    subs.append(Index(value))
                elif (ordered and symbols.game and pos + 1 < len(tokens) and tokens[pos + 1] == '('
                      and (tokens[pos].casefold() in symbols.methods or canonical_key(tokens[pos]) in symbols.builtins)):
                    # ReduceVariableArgument consumes exactly one primary. Preserve
                    # method invocation and argument order for the actual binder.
                    value = parse(8)
                    if is_text(value):
                        raise Invalid('index-type')
                    subs.append(Index(value))
                    continue
                elif (ordered and pos + 1 < len(tokens) and tokens[pos + 1] == '('
                      and ((primary := canonical_key(tokens[pos])) in INTEGER_PRIMARIES
                           or key == 'RAND' and not subs and primary == 'VARSIZE')):
                    if _index_shadowed(primary, symbols) or primary == 'VARSIZE' and _index_shadowed(key, symbols):
                        raise Unsupported('index')
                    # Exactly one primary: leave the following operator or
                    # outer colon for its owner. Do not evaluate/duplicate it.
                    value = parse(8)
                    if is_text(value):
                        raise Invalid('index-type')
                    subs.append(Index(value))
                    continue
                elif (pos + 1 < len(tokens) and NAME.fullmatch(tokens[pos])
                      and tokens[pos + 1] == '(' and symbols and symbols.native
                      and tokens[pos].casefold() in symbols.methods):
                    if not ordered and key == 'CALLNAME' and tokens[pos + 2] != ')':
                        raise Unsupported('index')
                    method = tokens[pos]
                    method_key = canonical_key(method) if ordered else method.upper()
                    if (method.casefold() in symbols.text_methods
                            or method_key in symbols.reserved or method_key in symbols.private
                            or method_key in symbols.macros or method_key in symbols.constant_keys
                            or (symbols.macro_names is not None and method_key in symbols.macro_names)
                            or method in symbols.shared):
                        raise Unsupported('index')
                    value = parse(8)
                    if is_text(value):
                        raise Invalid('index-type')
                    subs.append(Index(value))
                    continue
                elif (not ordered and symbols and symbols.native and key == 'TALENT' and len(subs) == 1
                      and tokens[pos] == 'GETNUM' and tokens[pos + 1] == '('):
                    # ReduceVariableArgument consumes one primary, not the following binary operator.
                    lookup = parse(8)
                    if (not _talent_lookup(lookup, symbols) or not isinstance(subs[0], str)
                            or subs[0].upper() not in ARRAYS or subs[0].upper() in symbols.reserved
                            or subs[0].upper() in symbols.private or subs[0] in symbols.shared):
                        raise Unsupported('talent-index')
                    subs.append(Index(lookup))
                    continue
                else:
                    subs.append(tokens[pos])
                pos += 1
            if subs and key != 'RAND':
                left = _resolve_slot(token, subs, symbols, string, price_field=price_field)
            elif key == 'RAND' and symbols and symbols.native and (not subs and tokens[pos] == '(' or
                    len(subs) == 1 and (isinstance(subs[0], Index) or NAME.fullmatch(subs[0]))):
                if symbols.compati_rand is not False or key in symbols.reserved:
                    raise Unsupported('random-policy')
                root_range = return_root and pos == 1 and not subs
                low = None
                if not subs:
                    pos += 1
                    limit = parse(1)
                    if tokens[pos] == ',':
                        new_range = (symbols.headers_known and symbols.macro_names is not None
                                     and 'RAND' not in symbols.macro_names)
                        signed_range = (ordered and symbols.game and not symbols.author_source and new_range
                                        and not _index_shadowed('RAND', symbols))
                        if (signed_range and type(limit) is Expr and limit.op == '-' and len(limit.args) == 1
                                and type(limit.args[0]) is int and 0 <= limit.args[0] <= 1 << 63):
                            limit = -limit.args[0]
                        if not (type(limit) is int and (limit in (0, 1) or signed_range and limit < 0 or
                                new_range and 0 <= limit < 2147483647) or
                                type(limit) is Slot and not is_text(limit) and stable_index(limit) or
                                symbols.headers_known and _range_extreme(limit, 'MIN', '-')):
                            raise Invalid('random-bound')
                        low = limit
                        pos += 1
                        limit = parse(1)
                    if tokens[pos] != ')':
                        raise Invalid('random-bound')
                    pos += 1
                elif isinstance(subs[0], Index):
                    limit = subs[0].value
                elif subs[0].upper() == 'CHARANUM':
                    if not symbols.headers_known or 'CHARANUM' in symbols.reserved or 'CHARANUM' in symbols.private:
                        raise Unsupported('scalar-binding')
                    limit = Slot('CHARANUM', ())
                else:
                    limit = symbols.constant(subs[0])
                    if limit is None:
                        limit = _resolve_slot(subs[0], [], symbols, False)
                if isinstance(low, Builtin) and not (
                        type(limit) is Expr and limit.op == '+' and len(limit.args) == 2
                        and _range_extreme(limit.args[0], 'MAX', '+')
                        and type(limit.args[1]) is int and limit.args[1] >= 0):
                    raise Invalid('random-bound')
                live_range = (ordered and type(low) in (Slot, int) and not _index_shadowed('RAND', symbols)
                              and ordered_bound(low) and ordered_bound(limit))
                if not live_range and isinstance(low, Slot) and not (type(limit) is Slot and stable_index(limit)):
                    # Only an entire integer RETURNF or a fixed LOCAL cell with
                    # a non-shadowed positive integer constant. Host RandMethod
                    # still checks max > min after both reads, not at import.
                    local_range = (
                        type(low) is Slot and not is_text(low) and low.bank == 'LOCAL'
                        and len(low.indices) == 1 and type(low.indices[0]) is int
                        and 0 <= low.indices[0] <= 2147483647
                        and type(limit) is int and 0 < limit <= 2147483647
                        and symbols.headers_known and symbols.macro_names is not None
                        and 'RAND' not in symbols.macro_names
                        and low.bank not in symbols.reserved and low.bank not in symbols.private
                        and low.bank not in symbols.shared and low.bank not in symbols.macros
                        and low.bank not in symbols.macro_names
                        and low.bank not in symbols.constant_keys
                        and low.bank.casefold() not in symbols.methods)
                    if not (local_range or (root_range and not tokens[pos] and symbols.headers_known
                            and direct_int_cell(low, symbols) and type(limit) is Expr
                            and limit.op == '+' and len(limit.args) == 2
                            and direct_int_cell(limit.args[0], symbols)
                            and type(limit.args[1]) is int and limit.args[1] >= 0)):
                        raise Invalid('random-bound')
                if type(low) is int and low < 0 and signed_range:
                    if type(limit) is Expr and limit.op == '-' and len(limit.args) == 1 and type(limit.args[0]) is int:
                        limit = -limit.args[0]
                    if type(limit) is not int or not 0 < limit - low < 1 << 63:
                        raise Invalid('random-bound')
                    live_range = True
                elif is_text(limit) or (type(limit) is int and (limit <= 0 or type(low) is int and limit <= low)) or (
                        isinstance(limit, Expr) and limit.op == '-' and len(limit.args) == 1):
                    raise Invalid('random-bound')
                if not live_range and type(low) is int and low not in (0, 1) and not (
                        symbols.headers_known and symbols.macro_names is not None
                        and 'RAND' not in symbols.macro_names
                        and type(limit) is int and 0 <= low < limit <= 2147483647):
                    raise Invalid('random-bound')
                left = RandomIndex(limit) if low is None else RandomRange(low, limit)
            elif not subs and tokens[pos] == '(' and builtin == 'GETNUM':
                # Variable identity, not an ordinary evaluated argument. Keep
                # the key as an operand: missing names yield -1 at runtime.
                if (not symbols or not symbols.native or not symbols.headers_known or builtin not in symbols.builtins
                        or pos + 2 >= len(tokens) or (canonical_key(tokens[pos + 1]) if ordered else tokens[pos + 1]) not in _GETNUM_TABLES or tokens[pos + 2] != ','):
                    raise Unsupported('getnum-bank')
                table = canonical_key(tokens[pos + 1]) if ordered else tokens[pos + 1]
                if table in ('TRAINNAME', 'DAY', 'JUEL') and not (ordered and symbols.game and not symbols.author_source):
                    raise Unsupported('getnum-bank')
                if (table in symbols.reserved or table in symbols.private
                        or ordered and (_index_shadowed(table, symbols) or _index_shadowed(builtin, symbols))):
                    raise Unsupported('getnum-shadow')
                pos += 3
                lookup = parse(1)
                if tokens[pos] != ')' or not is_text(lookup):
                    raise Invalid('getnum-key')
                pos += 1
                left = GetNum(table, lookup)
            elif not subs and tokens[pos] == '(' and builtin == 'CSVCSTR':
                if not symbols or builtin not in symbols.builtins or pos + 4 >= len(tokens):
                    raise Unsupported('csv-text')
                pos += 1
                if NUMBER.fullmatch(tokens[pos]) and int(tokens[pos]) <= 2147483647:
                    number = int(tokens[pos])
                    pos += 1
                elif symbols.native and NAME.fullmatch(tokens[pos]):
                    number = parse(1)
                    if type(number) is not Slot or is_text(number):
                        raise Unsupported('csv-text')
                    # CsvcstrMethod takes the template number. Resolve the
                    # current roster entry through NO at the point of use.
                    if not all(type(i) is int for i in number.indices) and not (
                            ordered and symbols.game and not symbols.author_source and number.bank == 'NO'
                            and not _index_shadowed('NO', symbols) and not _index_shadowed(builtin, symbols)
                            and stable_index(number)):
                        raise Unsupported('csv-text')
                else:
                    raise Unsupported('csv-text')
                if tokens[pos] != ',':
                    raise Unsupported('csv-text')
                pos += 1
                if NUMBER.fullmatch(tokens[pos]) and int(tokens[pos]) <= 2147483647:
                    column = int(tokens[pos])
                    pos += 1
                elif ordered and canonical_key(tokens[pos]) == 'LOCAL' and not _index_shadowed('LOCAL', symbols):
                    column = parse(1)
                    if type(column) is not Slot or column.bank != 'LOCAL' or not all(type(i) is int for i in column.indices):
                        raise Unsupported('csv-text')
                else:
                    raise Unsupported('csv-text')
                # CsvcstrMethod: an omitted third argument is the two-argument lookup.
                if ordered and tokens[pos] == ',':
                    pos += 1
                if tokens[pos] != ')':
                    raise Unsupported('csv-text')
                left = CsvText(number, column)
                pos += 1
            elif not subs and tokens[pos] == '(' and builtin in BUILTINS and builtin not in PURE_BUILTINS \
                    and builtin not in EXPRESSION_BUILTINS:
                if (builtin not in ('GETCOLOR', 'GETSTYLE') or not symbols or builtin not in symbols.builtins
                        or tokens[pos + 1] != ')'):
                    raise Unsupported('function')
                pos += 2
                left = StyleRead(builtin)
            elif not subs and tokens[pos] == '(':
                if not user_method and (not symbols or key in symbols.reserved or (symbols.native and key in symbols.private
                        and not (ordered and token.casefold() in symbols.methods and builtin not in BUILTINS))):
                    raise Unsupported('function')
                pure = symbols.native and (builtin in PURE_BUILTINS or builtin in EXPRESSION_BUILTINS
                                           or ordered and symbols.game and (builtin in GAME_QUERIES or builtin in _GAME_SCALARS))
                if pure and builtin not in symbols.builtins:
                    raise Unsupported('builtin-shadow')
                if (symbols.native and token.casefold().upper() in INSTRUCTION_METHODS
                        and token not in INSTRUCTION_METHODS):
                    raise Unsupported('function')
                if not pure and token.casefold() not in symbols.methods:
                    raise Unsupported('function')
                pos += 1
                decimal_start = decimals
                actual = []
                bare_first = False
                bare_positions = set()
                # Only the complete, sole argument of the granted native builtin.
                # Keep the existing UNICODE bound check and decimal draft spelling.
                if (not ordered and pure and builtin == 'UNICODE' and re.fullmatch(r'0[xX][0-9a-fA-F]{1,4}', tokens[pos])
                        and tokens[pos + 1] == ')'):
                    hex_point = int(tokens[pos], 16)
                    actual.append(hex_point)
                    pos += 1
                elif tokens[pos] != ')':
                    while True:
                        if (tokens[pos] == ',' and ordered and symbols.game and pure
                                and builtin in ('GETMETH', 'GETMETHS') and len(actual) >= 2):
                            actual.append(0)  # explicit holes in the variadic tail
                        elif (tokens[pos] == ',' and ordered and symbols.game and not symbols.author_source
                              and pure and builtin == 'DT_SELECT' and len(actual) in (1, 2)):
                            actual.append(Literal(''))  # absent filter or sort, never the destination
                        elif tokens[pos] == ',' and ordered and pure and builtin in ('SUBSTRING', 'SUBSTRINGU') and len(actual) == 1:
                            actual.append(0)
                        elif (tokens[pos] == ',' and ordered and symbols.game and pure
                              and len(actual) == _QUERY_START.get(builtin) and tokens[pos + 1] != ','
                              and _native_range(builtin, actual, symbols)):
                            # E defaults only the omitted lower endpoint to zero.
                            # A missing end still uses the live length or CHARANUM.
                            actual.append(0)
                        elif tokens[pos] == ',' and pure and builtin == 'SUMARRAY' and len(actual) == 1:
                            # SumArrayMethod: an omitted start is zero. Require an explicit end.
                            if tokens[pos + 1] in (',', ')'):
                                raise Invalid('builtin-arguments')
                            actual.append(0)
                        elif (tokens[pos] == ',' and ordered and symbols.game and pure
                              and builtin == 'STRJOIN' and 1 <= len(actual) < 4):
                            actual.append(None)
                        elif (tokens[pos] == ',' and ordered and symbols.game and pure
                              and builtin in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT')
                              and 2 <= len(actual) < (4 if builtin == 'MATCH' else 5)
                              and isinstance(actual[0], Slot) and (actual[0].bank in ('LOCAL', 'LOCALS')
                              or not symbols.author_source and actual[0].bank in CSV_NAME_BANKS
                              or type(symbols.private.get(canonical_key(actual[0].bank))) is int)):
                            actual.append(None)
                        elif tokens[pos] == ',' and pure and builtin == 'FINDELEMENT':
                            # ff3ce7e FindElementMethod: missing start is exactly zero;
                            # missing end reads the live length. Only accept the pair
                            # of omissions or the existing end hole before arg five.
                            if len(actual) == 2 and tokens[pos + 1] == ',':
                                actual.append(0)
                            elif len(actual) == 3:
                                actual.append(None)
                            else:
                                raise Invalid('builtin-arguments')
                        elif tokens[pos] == ',' and symbols.native and not pure:
                            actual.append(None)
                        elif (ordered and symbols.game and not symbols.author_source and not pure
                              and NAME.fullmatch(tokens[pos]) and tokens[pos + 1] in (',', ')')
                              and type(symbols.private.get(matrix_key := canonical_key(tokens[pos]))) is tuple
                              and matrix_key not in symbols.private_text and not symbols.has_shared(matrix_key)
                              and symbols.macro_names is not None and matrix_key not in symbols.macro_names
                              and matrix_key not in symbols.constant_keys and matrix_key.casefold() not in symbols.methods):
                            # Only the unindexed identifier carries rank-two loan
                            # evidence. Ordinary matrix reads still require axes.
                            matrix_name = bank_name(tokens[pos], symbols.private_parameters, ordered=True)
                            bare_positions.add(len(actual))
                            actual.append(Slot(matrix_name, (0, 0)))
                            pos += 1
                        elif (pure and not actual and (
                                builtin == 'FINDELEMENT' and (canonical_key(tokens[pos]) if ordered else tokens[pos]) in _SEARCH_NAMES
                                or ordered and symbols.game and not symbols.author_source
                                and builtin in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT')
                                and canonical_key(tokens[pos]) in CSV_NAME_BANKS)):
                            table = canonical_key(tokens[pos]) if ordered else tokens[pos]
                            if (not symbols.headers_known or table in symbols.reserved or table in symbols.private
                                    or table in symbols.shared or table in symbols.macros or table in symbols.constants):
                                raise Unsupported('symbol')
                            pos += 1
                            if tokens[pos:pos + 2] == [':', '0']:
                                pos += 2
                            if tokens[pos] != ',':
                                raise Invalid('builtin-arguments')
                            actual.append(SharedTextSlot(table, (0,)))
                        elif pure and builtin == 'ERDNAME' and not actual:
                            # VariableTerm.Identifier only: never dereference a matrix
                            # without axes or accept a caller-supplied string as a bank.
                            bank = canonical_key(tokens[pos])
                            table = symbols.shared_decl(tokens[pos])
                            if (not ordered or not symbols.game or symbols.author_source or table is None
                                    or not NAME.fullmatch(tokens[pos]) or tokens[pos + 1] != ','
                                    or bank in symbols.private or symbols.macro_names is None
                                    or bank in symbols.macro_names or bank in symbols.macros):
                                raise Invalid('builtin-arguments')
                            actual.append(Literal(table.name))
                            pos += 1
                        else:
                            start = pos
                            query = (len(actual) == 1 and pure and builtin in SQL_NAMES and ordered
                                     and symbols.game and not symbols.author_source
                                     and tokens[pos].startswith('@"') and tokens[pos + 1] in (',', ')'))
                            arg = parse(1, query_template=query)
                            if (ordered and symbols.game and pure and builtin in ('CHARATU', 'INRANGE')
                                    and tokens[pos] in ('++', '--') and tokens[pos+1] in (',', ')')):
                                if (type(arg) is not Slot or is_text(arg) or arg.indices != (0,)
                                        or symbols.private.get(canonical_key(arg.bank)) != 1
                                        or canonical_key(arg.bank) in symbols.const_int):
                                    raise Invalid('postfix-destination')
                                arg = Expr(tokens[pos], (arg,))
                                pos += 1
                            if ordered and builtin == 'FINDELEMENT' and not actual and type(arg) is BareTextSlot:
                                arg = SharedTextSlot(*arg)
                            if (ordered and not pure and (symbols.game or token.casefold() not in symbols.text_methods)
                                    and isinstance(arg, Slot) and pos == start + 1 and NAME.fullmatch(tokens[start])):
                                bare_positions.add(len(actual))
                                if type(arg) is BareTextSlot:
                                    arg = SharedTextSlot(*arg)
                            elif (not pure and symbols.native and token.casefold() not in symbols.text_methods
                                    and isinstance(arg, Slot)
                                    and (arg.bank.upper() in symbols.private or arg.bank in symbols.shared)):
                                bare = pos == start + 1 and NAME.fullmatch(tokens[start])
                                if isinstance(arg, BareTextSlot):
                                    if actual or not bare:
                                        raise Invalid('ref-argument')
                                elif not actual and bare and type(arg) is SharedTextSlot:
                                    bare_first = arg.bank not in symbols.const_text
                                elif (not actual and bare and type(arg) is Slot
                                      and not is_text(arg) and arg.indices == (0,)):
                                    # Preserve lexical bare-name evidence for a
                                    # possible single read-only integer REF actual.
                                    bare_first = True
                                elif (len(actual) == 2 and bare and type(arg) is Slot
                                      and isinstance(actual[0], BareTextSlot)):
                                    arg = BareSlot(arg.bank, arg.indices)
                            actual.append(arg)
                        if tokens[pos] != ',':
                            break
                        pos += 1
                        # ReduceArguments checks ')' before parsing another term.
                        # A single trailing separator is not another omitted value.
                        # A final omitted slot also terminates the outer CALLF list;
                        # keep its None for the linker's arity and default checks.
                        if (ordered and symbols.game and tokens[pos] == ')' and
                                (user_method and not symbols.author_source or
                                 pure and builtin == 'DT_SELECT' and not symbols.author_source or
                                 pure and _native_range(builtin, actual, symbols) or
                                 pure and builtin in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT', 'STRJOIN'))):
                            break
                        if (symbols.native and tokens[pos] == ')' and (not pure or token == 'GROUPMATCH' or ordered and builtin in _PURE_SHAPES)
                                and (actual[-1] is not None or (callf and not pure and pos == len(tokens) - 2))):
                            break
                if tokens[pos] != ')':
                    if ordered and symbols.game and tokens[pos] == '.' and tokens[pos+1].isdigit():
                        raise Invalid('float-expression')
                    raise Invalid('method-arguments')
                pos += 1
                method = TextMethod if token.casefold() in symbols.text_methods else Method
                if (bare_positions == {0} and type(actual[0]) is Slot
                        and (canonical_key(actual[0].bank) in symbols.private or actual[0].bank in symbols.shared)):
                    bare_first = True
                args = (BareFirst(actual) if bare_first else BareActuals(actual, bare_positions)
                        if bare_positions else tuple(actual))
                left = _builtin(builtin, args, symbols) if pure else method(token.casefold(), args)
                if (ordered and not symbols.author_source and type(left) is Method and left.name == 'ifrand'
                        and getattr(symbols, 'ifrand_verified', False)):
                    from .kojo_expressions import ordered_ifrand
                    left = ordered_ifrand(left)
                if pure and builtin == 'TOINT' and decimals != decimal_start:
                    left = _float_set(left, decimals=decimals - decimal_start)
                    decimals = decimal_start
                if (pure and builtin == 'VARSIZE' and args[1:] in ((), (0,))
                        and not (ordered and symbols.game and not symbols.author_source)):
                    left = _varsize_const_length(args, symbols) or left
            elif ordered and key in SYSTEM_SCALARS['int'] | SYSTEM_SCALARS['str']:
                left = _resolve_slot(token, [], symbols, key in SYSTEM_SCALARS['str'])
            elif key in READONLY:
                if key in SYSTEM_SCALARS['int'] | SYSTEM_SCALARS['str'] | {'ITEMPRICE'}:
                    raise Unsupported('symbol')
                if symbols and (not symbols.headers_known or key in symbols.reserved):
                    raise Unsupported('scalar-binding')
                left = Slot(key, ())  # Runtime read only; never legal as a destination.
            elif key == 'RAND':
                if symbols is None or symbols.compati_rand is None:
                    raise Unsupported('random-policy')
                if len(subs) > 1 or (subs and not isinstance(subs[0], str)):
                    raise Unsupported('random-bound')
                bound = unsigned(str(subs[0]) if subs else '0')
                if symbols.compati_rand:
                    left = Draw(32768, bound) if bound else 0
                elif not bound:
                    raise Invalid('random-bound')
                else:
                    left = Draw(bound)
            elif (symbols and symbols.native and 'TIME' not in symbols.reserved
                  and (clock := symbols.macro(token, clock=True)) is not None):
                left = Slot('TIME', (clock.number,))
            elif symbols and (constant := symbols.constant(token)) is not None:
                # Match the draft parser's tree for a signed decimal.
                left = constant if constant >= 0 else Expr('-', (-constant,))
            elif (symbols and (macro := symbols.macro(token)) is not None
                    and key not in ARRAYS | CHAR_ARRAYS | NAMES | STRINGS | READONLY | {'NO', 'RAND', 'CSTR'}):
                left = macro.number
            else:
                left = _resolve_slot(token, [], symbols, string)
                if (symbols and symbols.game and type(left) is SharedTextSlot and left.indices == (0,)
                        and canonical_key(left.bank) not in symbols.private and
                        (literal := symbols.text_constant(left.bank)) is not None):
                    left = Literal(literal)
        else:
            raise Unsupported('operator')
        while LEVEL.get(tokens[pos], 0) >= minimum:
            operator = tokens[pos]
            if operator in ('^^', '!&', '!|') and not (symbols and symbols.native):
                raise Unsupported('trailing')
            pos += 1
            right = parse(LEVEL[operator] + 1, radix=radix)
            left_text, right_text = is_text(left), is_text(right)
            if left_text != right_text:
                # ff3ce7e MultStrInt evaluates both sides in source order, then checks
                # 0 <= count < 10000. Do not swap operands, expand or fold here.
                if operator != '*' or not (symbols and symbols.native):
                    raise Invalid('mixed-types')
            elif left_text and operator not in ('==', '!='):
                # The native host applies SCExpression to ordered string comparisons.
                if not (symbols and symbols.native and operator in ('+', '<', '<=', '>', '>=')):
                    raise Unsupported('string-operator')
            left = Expr(operator, (left, right))
        # Integer-only consumers include axes and computed CALLFORM suffixes.
        # A string choice must not enter through an integer wrapper such as STRLENS.
        if '?' in text and not is_text(left) and _contains_node(left, TextChoice):
            # A linked integer method can consume a text actual directly. Do
            # not let an integer builtin, axis or arithmetic hide a text choice.
            def method_actual(v):
                if type(v) is Expr and v.op in ('!', '&&'):
                    return all(map(method_actual, v.args))
                if type(v) is Method and v.name == 'check_chara' and v.name in symbols.methods:
                    return (len(v.args) == 2 and not _contains_node(v.args[0], TextChoice)
                            and type(v.args[1]) is TextChoice)
                return not _contains_node(v, TextChoice)
            if not (ordered and symbols.game and not symbols.author_source and method_actual(left)):
                raise Unsupported('choice-context')
        # ? and # both bind below logical operators. Do not fold either arm:
        # the host evaluates only the selected value, linking checks both.
        if choice and minimum == 1 and tokens[pos] == '?' and symbols and symbols.native:
            pos += 1
            yes = parse(1, choice=False, radix=radix)
            if tokens[pos] != '#':
                raise Invalid('choice')
            pos += 1
            no = parse(1, choice=False, radix=radix)
            if is_text(left) or is_text(yes) != is_text(no):
                raise Invalid('choice-type')
            left = TextChoice(left, yes, no) if is_text(yes) else Choice(left, yes, no)
        return left

    # Grant only integer expressions. Calls, variable subscripts and RAND
    # enter parse() with their original, separate literal policies. A form
    # (including one nested in a string operand) starts fresh expressions:
    # keep its condition, braces and width off this path, just like actuals.
    tree = parse(1, radix=bool(symbols and symbols.native and not (
        actual or callf or call_head or author_condition or percent_field or price_field or format_field)))
    if tokens[pos]:
        raise Unsupported('trailing')
    if percent_field and hex_point is not None:
        # Fixed repetitions already went through _unicode_text. Permit a live
        # integer cell, clamped MAX, or an explicitly parenthesized bounded count.
        repeat_parens = False
        match = re.fullmatch(
            r'UNICODE[ \t]*\([ \t]*0[xX][0-9a-fA-F]{1,4}[ \t]*\)[ \t]*\*[ \t]*\((.*)\)',
            text, re.S)
        if match:
            depth = 0
            for ch in match[1]:
                if ch == '(':
                    depth += 1
                elif ch == ')':
                    depth -= 1
                    if depth < 0:
                        break
            repeat_parens = depth == 0
        if (not isinstance(tree, Expr) or tree.op != '*' or len(tree.args) != 2
                or tree.args[0] != Builtin('UNICODE', (hex_point,))
                or not _format_repeat_count(tree.args[1], repeat_parens)):
            raise Unsupported('format-mode')
        _check_unicode_char(chr(hex_point))
    if decimals:
        if not float_set:
            raise Unsupported('float-expression')
        tree = _float_set(tree)
    if not actual and is_text(tree):
        raise Invalid('expected-integer')
    if chain_guard and not (type(tree) is Expr and tree.op in ('&&', '||') and stable_index(tree)):
        raise Unsupported('complexity')
    if canonical_only and render(tree) != text:
        raise Unsupported('complexity')
    return tree


def strip_comment(line: str) -> str:
    if '"' not in line and r'\@' not in line:
        return line.partition(';')[0]
    pos = 0
    while pos < len(line):
        if line[pos] == ';':
            return line[:pos]
        if line[pos] == '"' or line.startswith(_FORM_START, pos):
            try:
                pos = _quoted_end(line, pos)
            except (Invalid, Unsupported):
                # Keep all bytes for the expression parser to diagnose.
                return line
        else:
            pos += 1
    return line


def arguments(text: str, *, holes: bool = False, allow_trailing: bool = False) -> tuple[str, ...]:
    """CALL and label headers support both parenthesized and comma forms."""
    text = text.strip(' \t')
    if not text:
        return ()
    if text.startswith('(') and text.endswith(')'):
        text = text[1:-1].strip(' \t')
        if not text:
            return ()
    elif text.startswith(','):
        text = text[1:]
    else:
        raise Unsupported('arguments')
    # Commas inside a quoted literal or nested call are not separators.
    depth = start = i = 0
    items = []
    while i < len(text):
        ch = text[i]
        if ch == '"' or text.startswith(_FORM_START, i):
            i = _quoted_end(text, i)
            continue
        if ch == '(':
            depth += 1
        elif ch == ')':
            depth -= 1
            if depth < 0:
                raise Invalid('parentheses')
        elif ch == ',' and depth == 0:
            items.append(text[start:i].strip(' \t'))
            start = i + 1
        i += 1
    if depth:
        raise Invalid('argument-boundary')
    items.append(text[start:].strip(' \t'))
    if not all(items) and (not holes or (not items[-1] and not allow_trailing)):
        raise Invalid('missing-argument')
    return tuple(items)


def parameters(text: str) -> tuple[Parameter, ...]:
    """Function-relative, fixed index, by value. ErbLoader resolves defaults at load."""
    params = []
    seen = set()
    for item in arguments(text):
        dest_text, sep, source = item.partition('=')
        dest_text = dest_text.strip(' \t')
        match = re.fullmatch(r'(ARGS?)(?::[0-9]+)?', dest_text, re.I | re.ASCII)
        if not match:
            raise Unsupported('parameter')
        string = match[1].upper() == 'ARGS'
        dest = slot(dest_text, string=string)
        if dest in seen:
            raise Invalid('duplicate-parameter')
        seen.add(dest)
        source = source.strip(' \t')
        default: int | Literal
        if not sep:
            default = Literal('') if string else 0
        elif string and QUOTED.fullmatch(source):
            default = Literal(source[1:-1])
        elif not string and integer_literal(source):
            default = int(source)
        else:
            raise Invalid('parameter-default')
        params.append(Parameter(dest, default))
    return tuple(params)


class Counted(NamedTuple):
    counter: Slot
    start: Operand
    limit: Operand
    step: int | Slot | Expr | Builtin

    def render(self) -> str:
        return ', '.join((self.counter.render(), render(self.start), render(self.limit), render(self.step)))


class Call(NamedTuple):
    name: str
    args: tuple[Operand | BorrowedIntVector | BorrowedTextVector | Format | None, ...]

    def values_for(self, params: tuple[Parameter, ...]) -> tuple[Operand | Format, ...]:
        """All caller reads precede callee writes. Keep omissions symbolic in drafts."""
        if len(self.args) > len(params):
            raise Invalid('arity')
        values = self.args + tuple(p.default for p in params[len(self.args):])
        if any(value is None and p.default is None for p, value in zip(params, values)):
            raise Invalid('arity')
        if any(is_text(value) != is_text(p.dest) for p, value in zip(params, self.args)):
            raise Invalid('argument-type')
        return values

    def render(self) -> str:
        return self.name + '(' + ', '.join(map(render, self.args)) + ')'


def _single_integer(value: Operand) -> bool:
    # SP_SET tests SingleTerm *after* Restructure. Signed literals and
    # arithmetic on integer constants qualify; a stable slot is still live.
    return (type(value) is int or type(value) is Expr
            and (value.op in LEVEL or value.op in ('!', '~'))
            and all(map(_single_integer, value.args)))


class Store(NamedTuple):
    dest: Slot
    value: Operand
    operator: str = '='

    @property
    def plus_value(self) -> bool:
        return self.operator in ('+=', '-=') and _single_integer(self.value)

    def ordered_set(self) -> Store:
        """Expand a bound binary SP_SET in read, RHS, write-address order."""
        if self.operator not in ('+=', '-=', '*=', '/=', '%=') or self.plus_value:
            return self
        return Store(self.dest, Expr(self.operator[:-1], (self.dest, self.value)))

    def render(self) -> str:
        return f'{self.dest.render()} {self.operator} {render(self.value)}'


class TextStore(NamedTuple):
    dest: Slot
    value: Format | str | Operand

    def render(self, *, append: bool = False, operand: bool = False) -> str:
        if append:
            return self.dest.render() + ' += ' + render(self.value)
        if not operand and isinstance(self.value, (str, Format)):
            form = self.value if isinstance(self.value, Format) else Format((self.value,))
            return self.dest.render() + ' = ' + form.render()
        return self.dest.render() + " '= " + render(self.value)


class SplitText(NamedTuple):
    text: Operand
    delimiter: Operand
    dest: str
    count: Slot | None

    def render(self) -> str:
        fields = [render(self.text), render(self.delimiter), self.dest]
        if self.count is not None:
            fields.append(self.count.render())
        return ', '.join(fields)


class RemoveArray(NamedTuple):
    bank: str
    start: Operand
    count: Operand


class FormCall(NamedTuple):
    # Resolve the name before evaluating actuals. Only the selected declaration
    # can supply a default for an omitted position in an ordered source call.
    form: Format
    args: tuple[Operand | None, ...]


class FormMethod(NamedTuple):
    form: Format
    args: tuple[Operand, ...]


class CopyArray(NamedTuple):
    source: str
    dest: str


class Fill(NamedTuple):
    bank: str
    value: Operand

    def render(self) -> str:
        return f'{self.bank}, {render(self.value)}'


@dataclass(frozen=True, slots=True)
class PaddedLiteral:
    text: str
    width: int
    align: str | None


@dataclass(frozen=True, slots=True)
class PaddedInteger:
    value: Operand | Format
    width: Operand
    align: str | None


class FormArgs(tuple):
    # Binding evidence only. The host receives ordinary Method/TextMethod args.
    __slots__ = ()


@dataclass(frozen=True, slots=True)
class PaddedText:
    value: Operand | Format
    width: Operand
    align: str | None


class Format(NamedTuple):
    fragments: tuple[str | Operand | PaddedLiteral | PaddedInteger | PaddedText | ConditionalText, ...]

    def render(self, *, arm: bool = False, quoted: bool = False) -> str:
        def part(item):
            if isinstance(item, str):
                body = ''.join(r'\#' if arm and c == '#' else ENCODE.get(c, c) for c in item)
                return body.replace('"', r'\"') if quoted else body
            if isinstance(item, ConditionalText):
                # An arm ends at a bare yen-at. Nest via a percent expression instead.
                return '%' + item.render() + '%' if arm else item.render()
            if isinstance(item, (PaddedLiteral, PaddedInteger, PaddedText)):
                suffix = ',' + item.align if item.align else ''
                if isinstance(item, PaddedText):
                    return f'%{render(item.value)},{render(item.width)}{suffix}%'
                if isinstance(item, PaddedInteger):
                    return f'{{{render(item.value)},{render(item.width)}{suffix}}}'
                return f'%"{item.text}",{item.width}{suffix}%'
            if is_text(item):
                return '%' + render(item) + '%'
            return '{' + render(item) + '}'
        return ''.join(map(part, self.fragments))


class Button(NamedTuple):
    text: Operand | Format
    value: Operand

    def render(self) -> str:
        caption = f'@"{self.text.render(quoted=True)}"' if isinstance(self.text, Format) else render(self.text)
        return f'{caption}, {render(self.value)}'


class DataGroups(NamedTuple):
    # One random choice per outer entry, never per line. Plain DATA stays literal.
    groups: tuple[tuple[Format | str, ...], ...]
    dest: Slot | None


def _contains_node(value, kinds) -> bool:
    if isinstance(value, kinds):
        return True
    if isinstance(value, tuple):
        return any(_contains_node(item, kinds) for item in value)
    return is_dataclass(value) and any(_contains_node(getattr(value, f.name), kinds) for f in fields(value))


def dynamic_name(form: Format | str) -> bool:
    # The host requires a genuinely dynamic name, not just a constant expression.
    def runtime(value):
        if isinstance(value, Choice):
            return any(map(runtime, (value.test, value.yes, value.no)))
        if isinstance(value, (Expr, Builtin)):
            return any(map(runtime, value.args))
        return isinstance(value, (Slot, Method, Draw, RandomIndex, RandomRange, StyleRead, CsvText))

    # A second dynamic fragment must not admit padding or a string ternary,
    # even inside a nested arm, index or argument.
    return (isinstance(form, Format) and any(map(runtime, form.fragments))
            and not _contains_node(form, (PaddedInteger, PaddedText, TextChoice, _PriceSlot, _NameReadSlot))
            and all(not isinstance(x, str) or re.fullmatch(r'\w+', x) for x in form.fragments))


def calls(value):
    """Find calls even inside short-circuited terms without evaluating either arm."""
    if isinstance(value, (Method, Call)):
        yield value
    if isinstance(value, (Choice, TextChoice, ConditionalText)):
        for child in (value.test, value.yes, value.no):
            yield from calls(child)
    elif isinstance(value, (Expr, Method, Call, Builtin)):
        for child in value.args:
            yield from calls(child)
    elif isinstance(value, Slot):
        for index in value.indices:
            if isinstance(index, (Index, KeywordIndex)):
                yield from calls(index.value)
    elif isinstance(value, GetNum):
        yield from calls(value.key)
    elif isinstance(value, RandomIndex):
        yield from calls(value.bound)
    elif isinstance(value, RandomRange):
        yield from calls(value.low)
        yield from calls(value.high)
    elif isinstance(value, Button):
        yield from calls(value.text)
        yield from calls(value.value)
    elif isinstance(value, DataGroups):
        yield from calls(value.dest)
        yield from calls(value.groups)
    elif isinstance(value, (FormMethod, FormCall)):
        yield from calls(value.form)
        yield from calls(value.args)
    elif isinstance(value, RemoveArray):
        yield from calls(value.start)
        yield from calls(value.count)
    elif isinstance(value, SplitText):
        yield from calls(value.text)
        yield from calls(value.delimiter)
    elif isinstance(value, Counted):
        yield from calls(value.counter)
        yield from calls(value.start)
        yield from calls(value.limit)
        yield from calls(value.step)
    elif isinstance(value, (PaddedText, PaddedInteger)):
        yield from calls(value.value)
        yield from calls(value.width)
    elif isinstance(value, Store):
        yield from calls(value.value)
        yield from calls(value.dest)
    elif isinstance(value, (Fill, TextStore)):
        yield from calls(value.value)
        if isinstance(value, TextStore):
            yield from calls(value.dest)
    elif isinstance(value, Format):
        for part in value.fragments:
            yield from calls(part)
    elif isinstance(value, tuple):
        # Includes compiler.Inclusive: both bounds can contain method calls.
        # Keep this after specialized NamedTuples so no child is visited twice.
        for item in value:
            yield from calls(item)


# LexicalAnalyzer.AnalyseFormattedString: these escape forms do not depend on
# a configuration switch. Never fold a conditional or reinterpret escaped text.
ESCAPES = {'s': ' ', 'S': '\u3000', 't': '\t', 'n': '\n',
           **{c: c for c in '\\%{}*+=/$'}}
ENCODE = {c: '\\' + c for c in '\\%{}*+=/$'} | {'\n': r'\n'}


_UNICODE = re.compile(r'UNICODE[ \t]*\([ \t]*0[xX]([0-9a-fA-F]{1,4})[ \t]*\)'
                      r'(?:[ \t]*\*[ \t]*([1-9][0-9]{0,2}))?')
_PADDED = re.compile(r'"([^"\\%{}\[\]]*)"[ \t]*,[ \t]*(0|[1-9][0-9]{0,3})'
                     r'(?:[ \t]*,[ \t]*(LEFT|RIGHT))?')


def _check_unicode_char(char: str) -> None:
    # Reject button delimiters, numeric button components and format/escape triggers.
    if not char.isprintable() or char.isdecimal() or char in ENCODE or char in '[]-;':
        raise Unsupported('format-mode')


def _unicode_text(match: re.Match, symbols: Symbols | None) -> str:
    # Append once to the literal buffer, never feed the result back into the lexer.
    char = chr(int(match[1], 16))
    count = int(match[2] or '1')
    if not symbols or 'UNICODE' not in symbols.builtins or count > 256:
        raise Unsupported('format-mode')
    _check_unicode_char(char)
    return char * count


def _conditional_parts(text: str, start: int, level: int = 0) -> tuple[list[str], int]:
    # AnalyseYenAt lexes the test as an expression but both arms as forms.
    # Bare quotes in an arm are text; only an interpolation starts a new expression.
    if level >= 16:
        raise Unsupported('complexity')
    pos = start
    parts = []
    depth = 0
    while pos < len(text):
        char = text[pos]
        if not parts:
            if char == '"' or text.startswith(_FORM_START, pos):
                pos = _quoted_end(text, pos, level + 1)
                continue
            if char == '(':
                depth += 1
            elif char == ')':
                depth -= 1
                if depth < 0:
                    raise Invalid('parentheses')
            elif not depth and char == '?':
                parts.append(text[start:pos])
                start = pos + 1
        elif char in '%{':
            pos = interpolation_end(text, pos, level + 1) + 1
            continue
        elif char == '\\':
            if text.startswith(r'\@', pos):
                parts.append(text[start:pos])
                return parts, pos + 2
            pos += 2
            continue
        elif len(parts) == 1 and char == '#':
            parts.append(text[start:pos])
            start = pos + 1
        pos += 1
    raise Invalid('conditional-boundary')


_CONDITIONAL_STORE = re.compile(r'([^\W\d]\w*)(?::\w+)*[ \t]*=(?!=)[ \t]*(%?)\\@')
_CONDITIONAL_NUMBER = re.compile(
    r'(?<![^ \t(,=<>!&|^+*/%:-])\[\[([^\[\]";\\\r\n]+)\]\](?=$|[ \t),=<>!&|^+*/%:-])')
# Only a complete call token may contain a numeric infix; a bare identifier,
# dynamic dispatch, a host built-in or an ungranted method is not evidence.
_RENAME_METHOD = re.compile(
    r'(?<![^ \t(,=<>!&|^+*/%-])([^\W\d]\w*)\[\[([\w\u200b]+)\]\](\w*)(?=[ \t]*\()')
_RENAME_FORM = re.compile(r'(?ai:PRINTFORM[LW]?)[ \t]+|(?:LOCALS|RESULTS)(?::[0-9]+)?[ \t]*=(?!=)[ \t]*')
_RENAME_KEY = re.compile(r'\[\[[\w\u200b .\-·]+\]\]')
# These physical rows contain exactly one key, once or twice. Outside the
# markers no bracket is admitted, so a second table key cannot overlap.
_FIXED_MARK = '(' + _RENAME_KEY.pattern + ')'
_TWIN_NOTE = re.compile(r';' + _FIXED_MARK + r'[^\[\]]*\1[^\[\]]*')
_TWIN_CELLS = re.compile(r'\w+:' + _FIXED_MARK + r':\w+[ \t]*=[ \t]*(%?)\w+:\1:\w+\2[ \t]*')
_PRINT_CELL = re.compile(r'(?ai:PRINTFORML)[ \t][^%{}\\\[\]]*%\w+:' + _FIXED_MARK + r':\w+%[^%{}\\\[\]]*')
_NUMERIC_CONDITION = re.compile(r'(?ai:IF|ELSEIF|SIF|CASE)[ \t]+')
_NUMERIC_STORE = re.compile(r'([^\W\d]\w*(?::(?:\w+|\[\[[^\[\]\r\n;]+\]\]))*)[ \t]*[+\-*/%]?=(?!=)[ \t]*')
_NUMERIC_CALL = re.compile(r'(?ai:CALLF|SELECTCASE)[ \t]+[^\W\d]\w*[ \t]*(?=\()')


def _rename_fields(text: str, symbols: Symbols) -> str:
    # EraStreamReader substitutes before AnalyseFormattedString. Mask simple keys
    # at equal width for delimiter scanning only; emit only checked operands from
    # the original spans. Literal buffers, escapes and nested forms are not grants.
    if '"' in text or '\\' in text.replace(r'\@', '') or ';' in text:
        raise Unsupported('rename')
    scan = _RENAME_KEY.sub(lambda m: '0' * len(m[0]), text)
    pieces = []
    start = pos = 0
    while pos < len(text):
        if text.startswith(r'\@', pos):
            # Resolve only the numeric test. Arms and literal buffers stay opaque.
            parts, end = _conditional_parts(scan, pos + 2)
            test_start = pos + 2
            test_end = test_start + len(parts[0])
            if '[[' in text[test_end:end] or ']]' in text[test_end:end]:
                raise Unsupported('rename')
            if '[[' in text[test_start:test_end]:
                pieces.extend((text[start:test_start], _rename_operands(text[test_start:test_end], symbols)))
                start = test_end
            pos = end
        elif text[pos] in '%{':
            end = interpolation_end(scan, pos)
            body = text[pos + 1:end]
            if '[[' in body:
                pieces.extend((text[start:pos + 1], _rename_operands(body, symbols)))
                start = end
            pos = end + 1
        elif text.startswith(('[[', ']]'), pos):
            # A single display bracket is literal, never a key delimiter.
            raise Unsupported('rename')
        else:
            pos += 1
    return ''.join(pieces) + text[start:]


def _rename_operands(text: str, symbols: Symbols) -> str:
    # Scan only expressions. Keys are opaque, including any zero-width code
    # points. Neither a quoted operand nor a replacement is searched again.
    pieces = []
    start = pos = 0
    scan = _RENAME_KEY.sub(lambda m: '0' * len(m[0]), text) if '@"' in text else text
    while pos < len(text):
        if text[pos] == '"' or text.startswith(_FORM_START, pos):
            end = _quoted_end(scan, pos)
            if '[[' in text[pos:end] or ']]' in text[pos:end]:
                if not text.startswith('@"', pos) or ';' in text:
                    raise Unsupported('rename')
                pieces.extend((text[start:pos + 2], _rename_fields(text[pos + 2:end - 1], symbols)))
                start = end - 1
            pos = end
        elif method := _RENAME_METHOD.match(text, pos):
            prefix, key, suffix = method.groups()
            if key not in symbols.numeric_renames:
                raise Unsupported('rename')
            name = prefix + symbols.numeric_renames[key] + suffix
            if (name.casefold() not in symbols.methods or name.casefold() in symbols.text_methods
                    or name.upper() in BUILTINS or name.upper() in symbols.private or name.upper() in symbols.reserved):
                raise Unsupported('rename')
            pieces.extend((text[start:pos], name))
            start = pos = method.end()
        elif text[pos] in '[]':
            match = _CONDITIONAL_NUMBER.match(text, pos)
            if not match or match[1] not in symbols.numeric_renames:
                raise Unsupported('rename')
            pieces.extend((text[start:pos], symbols.numeric_renames[match[1]]))
            start = pos = match.end()
        else:
            pos += 1
    return ''.join(pieces) + text[start:]


def has_unresolved_rename(line: str) -> bool:
    """Only a complete table-shaped marker with a word is an unresolved token."""
    return any(any(ch.isalnum() or ch == '_' for ch in match[2:-2])
               for match in _RENAME_KEY.findall(line))


def resolve_conditional_renames(line: str, symbols: Symbols) -> str:
    """Resolve known decimal operands only; leave uncertain lines intact for rejection."""
    if (not symbols.native or not symbols.headers_known or not symbols.numeric_renames
            or '[[' not in line):
        return line
    if symbols.engine_ordered:
        # EraStreamReader.ReadEnabledLine: full-line String.Replace over the
        # verified numeric table, before comments, literals, joins and lexing.
        # Unknown markers stay intact for the caller's unresolved-rename check.
        return ordered_renames(line, symbols.numeric_renames)
    if ';!;' in line or ';#;' in line:
        return line
    # Substitute before comment or FORM handling, never truncate at ';'. A
    # nonempty decimal makes a leading ;[[...]] an ordinary comment, while
    # PRINTFORML keeps the semicolon as data. Normal slot/type checks follow.
    fixed = _TWIN_NOTE.fullmatch(line) or _TWIN_CELLS.fullmatch(line) or _PRINT_CELL.fullmatch(line)
    if fixed and (digits := symbols.numeric_renames.get(fixed[1][2:-2])) is not None:
        return line.replace(fixed[1], digits)
    try:
        if line.startswith('@'):
            return rename_arg_defaults(line, symbols.numeric_renames)
        if match := _CONDITIONAL_STORE.match(line):
            name, wrapper = match.groups()
            if not (name.upper() in TEXT_BANKS or name in symbols.private_text.values()
                    or name in symbols.shared and symbols.shared[name].kind == 'str'):
                return line
            start = match.end()
            parts, end = _conditional_parts(line, start)
            if (line[end:].rstrip(' \t') != wrapper or any('[[' in arm or ']]' in arm for arm in parts[1:])):
                return line
            return line[:start] + _rename_operands(parts[0], symbols) + line[start + len(parts[0]):]

        if form := _RENAME_FORM.match(line):
            return line[:form.end()] + _rename_fields(line[form.end():], symbols)

        # A semicolon is ordinary commentary only in the statement contexts
        # below. Preserve the suffix verbatim for the compiler's comment policy.
        # Scan at original offsets: a key in a percent field would otherwise
        # make interpolation_end stop before a following ordinary comment.
        scan = _RENAME_KEY.sub(lambda m: '0' * len(m[0]), line) if '@"' in line else line
        code = line[:len(strip_comment(scan))]
        if '[[' not in code:
            return line
        # Keep the static target and every separator. Only the normal argument
        # parser and linker may decide omissions, types and target ownership.
        direct = re.match(r'(?ai:CALL)[ \t]+[^\W\d]\w*[ \t]*(?=[,(])', code)
        result = re.match(r'(?ai:RETURNF?)[ \t]+', code)
        if head := direct or result:
            return line[:head.end()] + _rename_operands(code[head.end():], symbols) + line[len(code):]
        # Keep the narrower character and bit destination rule.
        field = re.match(r'(?:(?ai:SETBIT|CLEARBIT|INVERTBIT)[ \t]+CFLAG|'
                         r'(?:(?ai:SELECTCASE)[ \t]+)?(?:CFLAG|TCVAR|TALENT|EXP|SOURCE)):(?=\[\[)', code)
        if head := field:
            token = _CONDITIONAL_NUMBER.match(code, head.end())
            if not token or token[1] not in symbols.numeric_renames:
                return line
            tail = code[token.end():].lstrip(' \t')
            if ('[[' in tail and code.startswith(':', token.end())
                    and (assignment := _NUMERIC_STORE.match(code))
                    and code[assignment.end():].startswith(('MIN(', 'MAX('))):
                lhs = assignment[1]
                rhs = code[assignment.end():]
                if re.fullmatch(r'(?:MIN|MAX)\(' + re.escape(lhs) + r',[ \t]*[0-9]+\)[ \t]*', rhs):
                    return _rename_operands(code, symbols) + line[len(code):]
            if '[[' in tail or ']]' in tail or not code.startswith(':', token.end()):
                return line
            return line[:token.start()] + symbols.numeric_renames[token[1]] + line[token.end():]
        call = _NUMERIC_CALL.match(code)
        prefix = None
        if call:
            start = call.end()
        elif condition := _NUMERIC_CONDITION.match(code):
            start = condition.end()
        elif store := _NUMERIC_STORE.match(code):
            target = store[1]
            if '[[' in target:
                # A shared character bank has an actor axis before its column.
                bank, _, axes = target.partition(':')
                decl = symbols.shared.get(bank)
                if not decl or not decl.chara or not _CONDITIONAL_NUMBER.fullmatch(axes.partition(':')[0]) or axes.count(':') != 1:
                    return line
                target = _rename_operands(target, symbols)
                prefix = target + code[store.end(1):store.end()]
            dest = slot(target, symbols)
            if is_text(dest) or dest.bank in READONLY:
                return line
            start = store.end()
        else:
            return line
        original = code[start:]
        resolved = _rename_operands(original, symbols)
        if call:
            # A string-returning method may take numeric arguments. Check only
            # the affected arguments, not the type of the enclosing call.
            before = arguments(original, holes=True)
            after = arguments(resolved, holes=True)
            if len(before) != len(after):
                return line
            for old, new in zip(before, after):
                if old != new and is_text(expression(new, symbols, actual=True)):
                    return line
        return (prefix if prefix is not None else line[:start]) + resolved + line[len(code):]
    except (Invalid, Unsupported):
        return line


def _conditional(text: str, start: int, symbols: Symbols, *, dialogue: bool) -> tuple[ConditionalText, int]:
    parts, end = _conditional_parts(text, start)
    test = expression(parts[0], symbols, format_field=True)
    # AnalyseYenAt uses the enclosing form rules in both arms, never in the test.
    yes = formatted(parts[1], symbols, trim=True, dialogue=dialogue)
    no = formatted(parts[2], symbols, trim=True, dialogue=dialogue) if len(parts) == 3 else ''
    return ConditionalText(test, yes, no), end


def _call_form(form: Format, symbols: Symbols) -> Format:
    # Bind the original fragments in order. No callback, including in an index
    # or a lazy arm; leave padded text and price arithmetic on their old paths.
    if any(calls(form)):
        raise Unsupported('string-form')
    for part in form.fragments:
        if type(part) is _PriceSlot:
            axis, = part.indices
            size = symbols.sum_sizes.get('ITEMPRICE', 0)
            if (not size or symbols.macro_names is None or 'ITEMPRICE' in symbols.macro_names
                    or 'itemprice' in symbols.methods or 'ITEMPRICE' in symbols.constant_keys
                    or not (0 <= axis < size if type(axis) is int else _live_price_axis(axis, symbols))):
                raise Unsupported('price-context')
        elif (not isinstance(part, (str, Slot, PaddedInteger, ConditionalText))
              or _contains_node(part, _PriceSlot)):
            raise Unsupported('string-form')
    return form


def _live_price_axis(axis, symbols: Symbols, *, count_limit: bool = False) -> bool:
    # Keep the index live. A bare bank denotes cell zero; an Index must name
    # one literal cell. No draw, method, private or reference can supply it.
    if isinstance(axis, str):
        bank, cell = axis, 0
    elif isinstance(axis, Index) and _price_cell(axis.value, symbols):
        bank, (cell,) = axis.value
    else:
        return False
    if bank not in ('LOCAL', 'ARG', 'RESULT', 'FLAG', 'TFLAG', 'GLOBAL', 'ITEM', *LETTER_BANKS):
        if not count_limit or axis != 'COUNT':
            return False
    if (symbols.macro_names is None or any(k in symbols.reserved or k in symbols.private
            or k in symbols.shared or k in symbols.macro_names or k in symbols.constant_keys
            or k.casefold() in symbols.methods for k in ('ITEMPRICE', bank))):
        return False
    size = symbols.sum_sizes.get(bank, 0)
    if bank == 'LOCAL':
        size = symbols.local_sizes.get('#LOCALSIZE', size)
    return 0 <= cell < size


def _price_comparison(text: str, value: Expr, axis, fixed: int | None, symbols: Symbols) -> bool:
    # A threshold is not a table subscript. Require known live capacity even
    # without a second table cell; keep the actual lookup in the host.
    size = symbols.sum_sizes.get('ITEMPRICE', 0)
    # Only ITEMPRICE:COUNT < integer. Never grant COUNT as an explicit
    # index expression, a threshold bank, a call fragment or a price pair.
    right = value.args[1]
    count_limit = value.op == '<' and type(right) is int and right >= 0
    if (not _live_price_axis(axis, symbols, count_limit=count_limit) or not size
            or fixed is not None and not 0 <= fixed < size):
        return False
    # Approved numeric renames are resolved before parsing and checked above
    # like literal indices. Only canonical drafts add outer parentheses here.
    spelling = ''.join(text.split())
    canonical = ''.join(render(value).split())
    # _resolve_slot inserts cell zero for a bare 1D bank. Only its spelling
    # differs: price_read already checked both cells, identities and bounds.
    if (axis == 'LOCAL' and value.op == '>' and type(right) is Slot and right.indices == (0,)
            and spelling == 'ITEMPRICE:LOCAL>' + right.bank):
        return True
    return spelling in (canonical, canonical[1:-1])


def _stable_price_cell(cell, symbols: Symbols) -> bool:
    if type(cell) is not Slot or is_text(cell) or len(cell.indices) != 1 or type(cell.indices[0]) is not int:
        return False
    key = cell.bank.upper()
    size = symbols.private.get(key)
    if size is None:
        size = (symbols.local_sizes.get('#LOCALSIZE', symbols.sum_sizes.get(key, 0))
                if key == 'LOCAL' else symbols.sum_sizes.get(key, 0))
    return (type(size) is int and 0 <= cell.indices[0] < size and _price_cell(cell, symbols)
            and symbols.macro_names is not None and key not in symbols.private_text
            and key not in symbols.const_int and key not in symbols.macro_names
            and key not in symbols.constant_keys and cell.bank.casefold() not in symbols.methods
            and all(name.casefold() != cell.bank.casefold() for name in symbols.shared))


def _price_axis_ok(axis, symbols: Symbols) -> bool:
    table = symbols.sum_sizes.get('ITEMPRICE', 0)
    return ((type(axis) is int and 0 <= axis < table)
            or isinstance(axis, Index) and _stable_price_cell(axis.value, symbols)
            or isinstance(axis, str) and _live_price_axis(axis, symbols))


def _price_factor_ok(value, symbols: Symbols) -> bool:
    if type(value) is int:
        return True
    if type(value) is Slot:
        return _stable_price_cell(value, symbols)
    if type(value) is Expr and value.op in ('+', '-', '*') and len(value.args) in (1, 2):
        return all(_price_factor_ok(arg, symbols) for arg in value.args)
    return False


def _price_threshold_ok(value, symbols: Symbols) -> bool:
    if type(value) is int:
        return True
    if type(value) is not Slot or is_text(value) or len(value.indices) != 1:
        return False
    if _stable_price_cell(value, symbols):
        return True
    if (value.bank == 'MONEY' and value.indices[0] == 0
            and symbols.headers_known and symbols.macro_names is not None):
        return all(key not in symbols.reserved and key not in symbols.private
                   and key not in symbols.shared and key not in symbols.macro_names
                   and key not in symbols.constant_keys and key.casefold() not in symbols.methods
                   for key in ('MONEY', 'ITEMPRICE'))
    return _live_price_axis(Index(value), symbols)


def _sale_price(symbols: Symbols) -> bool:
    table = symbols.sum_sizes.get('ITEMPRICE', 0)
    return (table > 0 and symbols.macro_names is not None
            and 'ITEMPRICE' not in symbols.private_text and 'ITEMPRICE' not in symbols.private
            and 'ITEMPRICE' not in symbols.reserved and 'ITEMPRICE' not in symbols.macro_names
            and 'ITEMPRICE' not in symbols.constant_keys and 'itemprice' not in symbols.methods
            and all(name.casefold() != 'itemprice' for name in symbols.shared))


def price_read(text: str, symbols: Symbols, *, comparison: bool, author: bool = False,
               private_limits: dict[str, str] | None = None) -> Operand:
    # The caller has proved MONEY:0 += or SIF (an IF in the canonical draft).
    # Only grant the table while parsing the complete, side-effect-free operand.
    price = symbols.native and 'ITEMPRICE' in text.upper()
    value = expression(text, symbols, author_condition=author, price_field=price, guard=comparison)
    if not price or not _contains_node(value, _PriceSlot):
        return value

    match value:
        case Expr('>', (_PriceSlot(indices=(axis,)), _PriceSlot(indices=(int(fixed),)))) if comparison:
            if _price_comparison(text, value, axis, fixed, symbols):
                return value
        case Expr('>', (_PriceSlot(indices=('LOCAL',)), Slot() as limit)) if (
                comparison and private_limits and limit.bank in private_limits):
            # A private threshold is not an index capability. Keep the original
            # Slot in the IR and check its declaration before matching spelling.
            key = limit.bank.upper()
            size = symbols.private.get(key)
            if (_price_cell(limit, symbols) and type(size) is int and limit.indices[0] < size
                    and key not in symbols.private_text and key not in symbols.const_int
                    and symbols.macro_names is not None and key not in symbols.macro_names
                    and key not in symbols.constant_keys and limit.bank.casefold() not in symbols.methods
                    and not any(name.casefold() == limit.bank.casefold() for name in symbols.shared)):
                # Ordinary private names are normalized in the IR; compare the
                # source against the exact declaration, not a folded alias.
                spelled = Expr('>', (value.args[0], Slot(private_limits[limit.bank], limit.indices)))
                if _price_comparison(text, spelled, 'LOCAL', None, symbols):
                    return value
        case Expr('<' | '>', (_PriceSlot(indices=(str(axis),)), threshold)) if comparison:
            if ((type(threshold) is int or type(threshold) is Slot and _live_price_axis(Index(threshold), symbols)
                 or axis == 'LOCAL' and value.op == '>' and private_limits is None and _stable_price_cell(threshold, symbols))
                    and _price_comparison(text, value, axis, None, symbols)):
                return value
        case Expr('/', (Expr('*', (_PriceSlot(indices=('RESULT',)), int(scale))), int(divisor))) if not comparison:
            # Preserve even a zero divisor for the native operator, not Python arithmetic.
            if scale >= 0 and divisor >= 0:
                return value
        case Expr('*', (Expr('/', (_PriceSlot(indices=(axis,)), int(divisor))), factor)) if not comparison:
            if (_sale_price(symbols) and divisor >= 0 and _price_axis_ok(axis, symbols)
                    and (type(factor) is int or _stable_price_cell(factor, symbols))):
                return value
        case Expr('/', (Expr('*', (_PriceSlot(indices=(axis,)), factor)), int(divisor))) if not comparison:
            if _sale_price(symbols) and divisor >= 0 and _price_axis_ok(axis, symbols) and _price_factor_ok(factor, symbols):
                return value
        case Expr(op, (Expr('/', (Expr('*', (_PriceSlot(indices=(axis,)), factor)), int(divisor))), threshold)) if (
                comparison and op in ('<', '>', '<=', '>=', '==', '!=')
                and _sale_price(symbols) and divisor >= 0 and _price_axis_ok(axis, symbols)
                and _price_factor_ok(factor, symbols) and _price_threshold_ok(threshold, symbols)):
            return value
    raise Unsupported('price-context')


def _ordered_padding(marker: str, args: tuple[str, ...], symbols: Symbols, *, value=None):
    # AnalyseFormattedString isolates the expression before consuming width and direction.
    if not symbols.headers_known or len(args) not in (2, 3):
        raise Unsupported('format-mode')
    align = canonical_key(args[2]) if len(args) == 3 else None
    if align is not None and align not in ALIGNMENTS:
        raise Unsupported('format-mode')
    text = FIELD_TYPES[marker] == 'str'
    if value is None:
        value = expression(args[0], symbols, actual=text, percent_field=text, format_field=True)
    if is_text(value) != text or type(value) is BareTextSlot:
        raise Invalid('format-type')
    width = expression(args[1], symbols, format_field=True)
    if type(width) is int:
        if not 0 <= width <= MAX_WIDTH:
            raise Invalid('format-width')
    elif not (isinstance(width, (Slot, Expr, Builtin)) and stable_index(width)
              and not (isinstance(width, Expr) and width.op == '-' and len(width.args) == 1)):
        raise Unsupported('format-width')
    if not text:
        return PaddedInteger(value, width, align)
    if type(value) is TextMethod:
        # The selected declaration, not the supplied arity, determines the graph policy.
        value = TextMethod(value.name, FormArgs(value.args))
    return PaddedText(value, width, align)


def _integer_field(body: str, symbols: Symbols | None) -> Operand | PaddedInteger:
    # Split only outer commas: a nested method's arguments belong to the value.
    args = arguments(',' + body) if symbols and symbols.native and ',' in body else (body,)
    price = len(args) == 1 and 'ITEMPRICE' in body.upper()
    value = expression(args[0], symbols, price_field=price, format_field=True)
    if price and _contains_node(value, _PriceSlot):
        # Only a direct read or price * integer cell / positive literal.
        match value:
            case _PriceSlot():
                return value
            case Expr('/', (Expr('*', (_PriceSlot(), scale)), int(divisor))) if divisor > 0 and _price_cell(scale, symbols):
                return value
            case Expr('*', (Expr('/', (_PriceSlot(indices=(axis,)), int(divisor))), factor)) if (
                    divisor > 0 and _sale_price(symbols)
                    and (type(factor) is int or _stable_price_cell(factor, symbols))
                    and (type(axis) is int and 0 <= axis < symbols.sum_sizes.get('ITEMPRICE', 0)
                         or isinstance(axis, Index) and _stable_price_cell(axis.value, symbols)
                         or isinstance(axis, str) and _live_price_axis(axis, symbols))):
                return value
        raise Unsupported('format-mode')
    if len(args) == 1:
        return value
    if symbols and symbols.engine_ordered:
        return _ordered_padding('{', args, symbols, value=value)
    if (isinstance(value, Builtin) and value.name == 'LIMIT' and args[1:] == ('3',)
            and value.args[1:] == (0, 999) and symbols and symbols.native and symbols.headers_known):
        # Keep the clamp as one native call, not a second read or a folded value.
        cell = value.args[0]
        if (type(cell) is Slot and not is_text(cell) and len(cell.indices) == 1 and type(cell.indices[0]) is int
                and cell.bank.upper() not in symbols.reserved
                and (cell.bank in ARRAYS or type(symbols.private.get(cell.bank.upper())) is int)):
            return PaddedInteger(value, 3, None)
    if len(args) > 3 or (len(args) == 3 and args[2] not in ('LEFT', 'RIGHT')):
        raise Unsupported('format-mode')
    if NUMBER.fullmatch(args[1]):
        width = int(args[1])
        if width > 4096:
            raise Unsupported('format-mode')
    else:
        width = expression(args[1], symbols, format_field=True)
        if (type(width) is not Slot or len(width.indices) != 1 or type(width.indices[0]) is not int
                or width.bank in CHAR_ARRAYS | {'NO'} or width.bank.upper() in symbols.reserved
                or symbols.private.get(width.bank.upper(), 0) is None):
            raise Unsupported('format-mode')
    if not isinstance(value, Slot):
        raise Unsupported('format-mode')
    return PaddedInteger(value, width, args[2] if len(args) == 3 else None)


def _padding_cell(cell: Slot, symbols: Symbols) -> bool:
    if (len(cell.indices) != 1 or type(cell.indices[0]) is not int
            or cell.bank.upper() in symbols.reserved):
        return False
    if type(cell) is SharedTextSlot:
        key = cell.bank.upper()
        return symbols.private_text.get(key) == cell.bank and symbols.private.get(key) is not None
    return type(cell) is Slot and cell.bank in TEXT_BANKS - {'CSTR'}


def _output_padding_value(value, symbols: Symbols) -> bool:
    # Only top-level PRINTFORM fields. No expression, REF, method or live
    # subscript may enter through the newly admitted constant-width path.
    if isinstance(value, Slot) and _padding_cell(value, symbols):
        if type(value) is SharedTextSlot:
            return type(symbols.private.get(value.bank.upper())) is int  # _declared_index checked it.
        bound = symbols.local_sizes.get('#LOCALSSIZE', 1) if value.bank == 'LOCALS' else 1
        return 0 <= value.indices[0] < bound
    if type(value) is not Builtin or value.name != 'TOSTR' or len(value.args) != 1:
        return False
    arg, = value.args
    if type(arg) is int:
        return 0 <= arg < 2**63
    if (type(arg) is not Slot or arg.bank not in ('LOCAL', 'ARG', 'RESULT', 'FLAG', 'TFLAG', 'GLOBAL')
            or len(arg.indices) != 1 or type(arg.indices[0]) is not int or symbols.macro_names is None
            or arg.bank in symbols.private or arg.bank in symbols.shared or arg.bank in symbols.reserved
            or arg.bank in symbols.macro_names or arg.bank in symbols.constant_keys or arg.bank.casefold() in symbols.methods):
        return False
    bound = symbols.sum_sizes.get(arg.bank, 0)
    if arg.bank == 'LOCAL':
        bound = symbols.local_sizes.get('#LOCALSIZE', bound)
    return 0 <= arg.indices[0] < bound


def _format_repeat_count(value, parenthesized: bool = False) -> bool:
    if type(value) is Slot and not is_text(value) and stable_index(value):
        return True
    if parenthesized:
        if type(value) is int and 1 <= value <= 9999:
            return True
        if (isinstance(value, Expr) and value.op == '%' and len(value.args) == 2
                and type(value.args[0]) is Slot and not is_text(value.args[0])
                and stable_index(value.args[0]) and len(value.args[0].indices) == 1
                and type(value.args[0].indices[0]) is int
                and type(value.args[1]) is int and value.args[1] == 10000):
            return True
    if not (isinstance(value, Builtin) and value.name == 'MAX' and len(value.args) == 2
            and type(value.args[1]) is int and value.args[1] == 0):
        return False
    inner = value.args[0]
    if not (isinstance(inner, Expr) and inner.op == '-' and len(inner.args) == 2):
        return False
    quotient, subtract = inner.args
    if type(subtract) is not int or not 0 <= subtract <= 2147483647:
        return False
    if not (isinstance(quotient, Expr) and quotient.op == '/' and len(quotient.args) == 2):
        return False
    read, divisor = quotient.args
    return (type(read) is Slot and not is_text(read) and stable_index(read)
            and len(read.indices) == 1 and type(read.indices[0]) is int
            and type(divisor) is int and 1 <= divisor <= 2147483647)


def _shared_padding_cell(cell, symbols: Symbols | None) -> bool:
    if (type(cell) is not SharedTextSlot or symbols is None or not symbols.headers_known
            or symbols.macro_names is None):
        return False
    shared = symbols.shared_decl(cell.bank)
    if (type(shared) is not Shared or shared.kind != 'str' or shared.chara
            or shared.second is not None or type(shared.size) is not int
            or len(cell.indices) != 1 or type(cell.indices[0]) is not int
            or not 0 <= cell.indices[0] < shared.size):
        return False
    key = cell.bank.upper()
    return (key not in symbols.private and key not in symbols.private_text
            and cell.bank not in symbols.private_text.values()
            and cell.bank not in symbols.constants
            and cell.bank not in symbols.macros and key not in symbols.macros
            and cell.bank not in symbols.macro_names and key not in symbols.macro_names
            and key not in {name.upper() for name in symbols.private_parameters}
            and cell.bank.casefold() not in symbols.methods)


def _padded_text(args: tuple[str, ...], symbols: Symbols, *, ordinary: bool = False) -> PaddedText:
    # Only outer commas specify a width. Never fold a live width into the
    # draft or synthesize a second evaluation of the string expression.
    if not symbols.headers_known or len(args) not in (2, 3):
        raise Unsupported('format-mode')
    if symbols.engine_ordered:
        return _ordered_padding('%', args, symbols)
    # Strip grouping only inside the parsed width field, never in literal output.
    grouped = re.fullmatch(r'CALLNAME:\((\w+)\)', args[0])
    if grouped and grouped[1] in ARRAYS:
        args = ('CALLNAME:' + grouped[1], *args[1:])
    value = expression(args[0], symbols, actual=True)
    if type(value) is _NameReadSlot or type(value) is Slot and value.bank in (
            'ITEMNAME', 'TALENTNAME', 'ABLNAME', 'TRAINNAME', 'BASENAME',
            'EQUIPNAME', 'FLAGNAME', 'TFLAGNAME', 'CFLAGNAME', 'CALLNAME'):
        # Str1DConstantToken: keep the index live. New tables admit only the
        # direct bank or its canonical axis, never a folded macro or CSV key.
        if value.bank != 'ITEMNAME':
            if (args[0] not in (value.bank, value.render()) or symbols.macro_names is None
                    or any(word in symbols.macro_names or word in symbols.constant_keys
                           or word.casefold() in symbols.methods for word in args[0].split(':'))):
                raise Unsupported('format-mode')
        align = args[2] if len(args) == 3 else None
        if align not in (None, 'LEFT', 'RIGHT') or len(value.indices) != 1:
            raise Unsupported('format-mode')
        if NUMBER.fullmatch(args[1]):
            width = int(args[1])
            if width > 4096:
                raise Unsupported('format-mode')
        else:
            width = expression(args[1], symbols, format_field=True)
            if (type(width) is not Slot or len(width.indices) != 1 or type(width.indices[0]) is not int
                    or width.bank != 'ARG' or width.bank in CHAR_ARRAYS | {'NO'}
                    or width.bank.upper() in symbols.reserved
                    or symbols.private.get(width.bank.upper(), 0) is None):
                raise Unsupported('format-mode')
        if (value.bank in symbols.reserved or value.bank in symbols.private
                or value.bank in symbols.shared or value.bank in symbols.macros):
            raise Unsupported('format-mode')
        axis = value.indices[0]
        if not (type(axis) is int and 0 <= axis <= 2147483647
                or isinstance(axis, str) and axis in ARRAYS and axis not in symbols.reserved
                and axis not in symbols.private and axis not in symbols.shared and axis not in symbols.macros):
            raise Unsupported('format-mode')
        return PaddedText(value, width, align)
    if ordinary and NUMBER.fullmatch(args[1]) and int(args[1]) <= 4096:
        align = args[2] if len(args) == 3 else None
        if (align in (None, 'LEFT', 'RIGHT') and (align != 'LEFT' or type(value) is Builtin)
                and _output_padding_value(value, symbols)):
            return PaddedText(value, int(args[1]), align)
    if len(args) == 3 and args[2] not in ('LEFT', 'RIGHT'):
        raise Unsupported('format-mode')
    width = expression(args[1], symbols, format_field=True)
    left = len(args) == 3 and args[2] == 'LEFT'
    if type(width) is int:
        if not 0 <= width <= 4096:
            raise Invalid('format-width')
    elif (type(width) is not Slot or len(width.indices) != 1 or type(width.indices[0]) is not int
          or width.bank in CHAR_ARRAYS | {'NO'} or width.bank.upper() in symbols.reserved
          or symbols.private.get(width.bank.upper(), 0) is None):
        raise Unsupported('format-width')
    if isinstance(value, Slot):
        shared_pad = type(value) is SharedTextSlot and _shared_padding_cell(value, symbols)
        if left and shared_pad:
            if not (len(args) == 3 and args[2] == 'LEFT' and NUMBER.fullmatch(args[1])
                    and type(width) is int and 0 <= width <= 4096):
                raise Unsupported('format-mode')
        else:
            if not _padding_cell(value, symbols) or left != (type(width) is int):
                raise Unsupported('format-mode')
            if left and value != Slot('LOCALS', (0,)) and not NUMBER.fullmatch(args[1]):
                raise Unsupported('format-width')
            if not left and (value.bank != 'ARGS' or value.indices != (0,)):
                raise Unsupported('format-mode')
    elif isinstance(value, Expr):
        # Preserve both native operators and STRLENS. This is the value, not the width.
        match value:
            case Expr('*', (Literal(mask), Expr('/', (Builtin('STRLENS', (Slot() as cell,)), 2)))) if mask in ('*', '？'):
                if not left or not NUMBER.fullmatch(args[1]) or not (
                        _padding_cell(cell, symbols) or _shared_padding_cell(cell, symbols)):
                    raise Unsupported('format-mode')
            case _:
                raise Unsupported('format-mode')
    elif (not left or not isinstance(value, (TextMethod, Builtin)) or not is_text(value)
          or len(value.args) != 2 or not all(map(stable_index, value.args))):
        raise Unsupported('format-mode')
    if type(value) is TextMethod:
        value = TextMethod(value.name, FormArgs(value.args))
    return PaddedText(value, width, args[2] if len(args) == 3 else None)


# Native dialogue adopts ff3ce7e StrForm's enabled triple symbols. Import
# them as explicit live character reads, independent of the player's settings.
_DIALOGUE_SLOTS = {'*': 'NAME:TARGET', '+': 'CALLNAME:MASTER', '=': 'CALLNAME:PLAYER',
                   '/': 'NAME:ASSI', '$': 'CALLNAME:TARGET'}


def formatted(text: str, symbols: Symbols | None = None, *, trim: bool = False,
              dialogue: bool = False, ordinary: bool = False, import_context: str = '') -> Format | str:
    # Only literal form text sees these markers, never a quoted operand.
    if not any(c in text for c in '\\%{}') and not re.search(r'([*+=/$])\1\1', text):
        return text.strip(' \t') if trim else text
    # SP_SET trims only the outer literal buffers after decoding escapes,
    # before interpolation. A folded UNICODE space is still interpolated.
    protected = 0
    parts: list[str | Operand | PaddedLiteral | PaddedInteger | PaddedText | ConditionalText] = []
    literal: list[str] = []
    pos = 0
    while pos < len(text):
        char = text[pos]
        pos += 1
        if char == '\\':
            if pos == len(text):
                raise Invalid('trailing-escape')
            if text[pos] == '@' and symbols and symbols.native:
                conditional, pos = _conditional(text, pos + 1, symbols, dialogue=dialogue)
                if literal:
                    parts.append(''.join(literal))
                    literal.clear()
                protected = 0
                parts.append(conditional)
                continue
            # Form escapes differ from ReadString: after the special cases,
            # the host appends the next character verbatim (including punctuation).
            if text[pos] not in ESCAPES and not (symbols and symbols.native):
                raise Unsupported('format-mode')
            decoded = ESCAPES.get(text[pos], text[pos])
            if not trim or parts or literal or decoded not in ' \t':
                literal.append(decoded)
            pos += 1
        elif char in _DIALOGUE_SLOTS and text.startswith(char * 2, pos):
            if not (dialogue and symbols and symbols.native and symbols.headers_known):
                raise Unsupported('format-mode')
            field = _DIALOGUE_SLOTS[char]
            if any(key in symbols.reserved or key in symbols.private or key in symbols.macros
                   or key in symbols.constants or key in symbols.shared for key in field.split(':')):
                raise Unsupported('symbol')
            if literal:
                parts.append(''.join(literal))
                literal.clear()
            parts.append(slot(field, symbols, string=True))
            protected = 0
            pos += 2
        elif char == '}':
            # AnalyseFormattedString only consumes '}' inside an open field.
            if not (dialogue and ordinary and symbols and symbols.native and symbols.engine_ordered
                    and symbols.game and not symbols.author_source):
                raise Invalid('format-delimiter')
            literal.append(char)
        elif char in '%{':
            if symbols and symbols.native:
                try:
                    end = interpolation_end(text, pos - 1)
                except Invalid as exc:
                    if not (symbols.engine_ordered and dialogue and ordinary and char == '%'
                            and str(exc) == 'format-delimiter'):
                        raise
                    # Repair just the delimiters; normal field typing, binding and
                    # execution order still apply. Leave trailing punctuation intact.
                    if wrapped := WRAPPED_CELL.match(text, pos):
                        text = text[:pos - 1] + '{' + wrapped[1] + '}' + text[wrapped.end():]
                        char = '{'
                        end = pos + len(wrapped[1])
                    elif call := OPEN_TEXT_CALL.match(text, pos):
                        end = call.end()
                        text = text[:end] + '%' + text[end:]
                    else:
                        raise
            else:
                end = text.find('}' if char == '{' else '%', pos)
                if end < 0 or '{' in text[pos:end] or '}' in text[pos:end]:
                    raise Invalid('format-delimiter')
                if '\\' in text[pos:end]:
                    raise Unsupported('format-mode')
            body = text[pos:end].strip(' \t')
            if not body:
                raise Invalid('format-delimiter')
            if (char == '%' and symbols and symbols.native and symbols.engine_ordered
                    and (import_context or dialogue and ordinary)):
                # The old dialogue copied a numeric CFLAG field into a text
                # delimiter. Only fixed coordinates (including exact CSV keys)
                # can change delimiter. The cell itself remains a live read.
                if ((fixed := INTEGER_CELL.fullmatch(body)) and not _index_shadowed('CFLAG', symbols)
                        and (fixed[1].isascii() and fixed[1].isdigit()
                             or ('CFLAG', fixed[1]) in symbols.names and not _index_shadowed(canonical_key(fixed[1]), symbols))):
                    char = '{'
                elif (import_context == 'CSTR' and (prefix := MISPLACED_PREFIX.get(body))
                      and not _index_shadowed(canonical_key(body), symbols)
                      and (call := prefix.match(text, end + 1)) and call[1].casefold() in symbols.text_methods):
                    # %在%Method()% -> 在%Method()%. Reuse the normal method
                    # parser below so the invocation stays between its neighbours.
                    literal.append(body)
                    body = call[0][:-1]
                    end = call.end() - 1
                elif (import_context == 'PRINTFORMDW' and (parameter := TEXT_PARAMETER.get(body))
                      and not _index_shadowed(canonical_key(body), symbols)
                      and parameter in symbols.private_parameters
                      and symbols.private_text.get(canonical_key(parameter)) == parameter
                      and symbols.private.get(canonical_key(parameter)) == 1):
                    body = parameter
            if char == '%' and (match := _UNICODE.fullmatch(body)):
                point = chr(int(match[1], 16))
                if (symbols and symbols.engine_ordered and (point == '\u3000' and (not match[2] or symbols.game)
                        or symbols.native and symbols.game and not symbols.author_source and dialogue and match[2])):
                    # Keep each substitution separate from the surrounding source.
                    # A hyphen here is field data, never a literal button prefix.
                    count = int(match[2] or '1')
                    if 'UNICODE' not in symbols.builtins or count > 256 or match[2] and _index_shadowed('UNICODE', symbols):
                        raise Unsupported('format-mode')
                    if point not in ('\u3000', '-'):
                        _check_unicode_char(point)
                    if literal:
                        parts.append(''.join(literal))
                        literal.clear()
                    parts.append(Literal(point * count))
                    protected = 0
                    pos = end + 1
                    continue
                literal.append(_unicode_text(match, symbols))
                protected = len(literal)
                pos = end + 1
                continue
            if literal:
                parts.append(''.join(literal))
                literal.clear()
                protected = 0
            if char == '{':
                parts.append(_integer_field(body, symbols))
            elif not (symbols and symbols.native and symbols.engine_ordered) and (padded := _PADDED.fullmatch(body)):
                if (int(padded[2]) > 4096 or not padded[1].isprintable()
                        or any(ord(c) > 0xffff for c in padded[1])):
                    raise Unsupported('format-mode')
                parts.append(PaddedLiteral(padded[1], int(padded[2]), padded[3]))
            elif (symbols and symbols.native and symbols.engine_ordered
                  and (unscaled := re.fullmatch(r'(\w+(?::[0-9]+)?)[ \t]*,[ \t]*', body))):
                parts.append(slot(unscaled[1], symbols, string=True))
            elif symbols and symbols.native and ',' in body and len(fields := arguments(',' + body)) > 1:
                parts.append(_padded_text(fields, symbols, ordinary=ordinary))
            elif symbols and symbols.native and any(c in body for c in '("+*\\'):
                # Native percent fields are string expressions, not just method calls.
                # Leave simple slots on the existing path (including CSV names).
                value = expression(body, symbols, actual=True, percent_field=True)
                if not is_text(value):
                    raise Unsupported('format-type')
                parts.append(value)
            elif body.startswith('"'):
                raise Unsupported('format-mode')
            elif re.fullmatch(r'\w+[ \t]*\(.*\)', body):
                value = expression(body, symbols, actual=True)
                if not isinstance(value, (Builtin, CsvText, TextMethod, Expr)) or not is_text(value):
                    raise Unsupported('format-type')
                parts.append(value)
            elif re.search(r':[ \t]*\(', body):
                value = expression(body, symbols, actual=True)
                if not isinstance(value, Slot) or not is_text(value):
                    raise Invalid('format-type')
                parts.append(value)
            else:
                if symbols and symbols.native and symbols.engine_ordered:
                    body = re.sub(r'[ \t]*:[ \t]*', ':', body)
                parts.append(slot(body, symbols, string=True))
            pos = end + 1
        elif not trim or parts or literal or char not in ' \t':
            literal.append(char)
    while trim and len(literal) > protected and literal[-1] in (' ', '\t'):
        literal.pop()
    if literal:
        parts.append(''.join(literal))
    if not parts:
        return ''  # A trimmed arm of just escaped whitespace has no subwords.
    if len(parts) == 1 and isinstance(parts[0], str) and '\n' not in parts[0]:
        return parts[0]
    return Format(tuple(parts))
