"""Non-executable REF witnesses from retired native units and K69's precise FORM domain."""
import re
from bisect import bisect_left
from hashlib import sha256

from .compiler import (NAME, Op, _bare_ordered_actual, _form_parts, _source_arguments,
                       call_value)
from .gates import _fold
from .symbols import canonical_key
from .terms import (BareActuals, BareFirst, Call, FormCall, Invalid, Literal, Method, SharedTextSlot,
                    Slot, TextMethod, Unsupported, calls, is_text)


# Concrete call spellings in the wave64 cohort, not a grant of storage or authority.
_NAMES = frozenset("""
BUILD_SORTRULE BUTTON_CENTER_TO_EDGE_STR STRPAD ARRAY_EXISTS_ALL ASK_BUTTONS BITE_THE_DUST_BACKUP
TEST_TEMPLIST IS_DATE_FOCUS_IN ADD_SEX_MODULE_CURRENT_ACTION_PARSE ENKAI_ENTRY_CHARALIST 重さ抽選
F_COM640_LRM_BUY FSUB_COM640_カート内総額 F_COM641_AC_指技補助 F_COM641_AC_舌技補助 F_COM641_AC_戦闘補助
BREWING_GUIDE_IS_ALL_WATERS BREWING_GUIDE_WRITE_PATH EAGLOV_ADD_EFFECT_FACE COLOR_MATRIX COLOR_MATRIX_PRESET
DOKU_ULTRA_MAKE_OPTION DOKU_ULTRA_MAKE_OPTION_WC DOKU_STR_OP HEX_TO_RGB_F COMPONENT_DIALOG
COMPONENT_LIST_PAGED LAYOUT_VIEWPORT_FIT PRINT_IMAGE_SETTINGS_FOOTER CALC_IMAGE_PAGINATION
QOL_TIMESTOP_IS_ACTOR_IN QOL_PHARMACY_LIST_BUTTON QOL_CARD_UI_DRAW_LIST
""".split()) | {f'ENKAI_{i}_参加者設定' for i in (*range(1, 5), *range(6, 13), 'XXX')}
_MENTION = re.compile(r'(?<!\w)(?:' + '|'.join(map(re.escape, _NAMES)) + r')(?!\w)|\bENKAI_\{', re.I)
_CALL = {'CALL': 'call', 'TRYCALL': 'trycall', 'JUMP': 'jump', 'TRYJUMP': 'tryjump'}
_ENKAI = 'ENKAI_{FLAG:宴会開催フラグ}_参加者設定'
# The left side is an lvalue (including native indexed destinations), not printed dialogue.
_ASSIGN = re.compile(r"([^\s:]+(?::[^;]+?)?)\s*('?)=\s*(\w+\s*\(.*\))\Z")
_IF = re.compile(r'(?:S?IF)\s+(?:RESULT\s*==\s*4\s*&&\s*)?(\w+\s*\(.*\))\Z', re.I)


def _witness_site(line, at, symbols, private, errors, author):
    if (not errors or author or not (symbols.native and symbols.game and symbols.engine_ordered)
            or symbols.author_source or not symbols.headers_known or symbols.macro_names is None
            or not _MENTION.search(line)):
        return False
    last_decl = max((d.at.line for d in private), default=0)
    return not any(e.at.line <= last_decl or e.at.line >= at.line or e.code.startswith((
        'signature', 'private', 'declaration', 'preproc', 'duplicate', 'orphan')) for e in errors.values())


def retired_method_operands(line, at, value, symbols, private, *, errors, author):
    """Keep parsed leaf methods in conditions and FORM fields, never the enclosing operation."""
    if not _witness_site(line, at, symbols, private, errors, author):
        return
    head = canonical_key(line.split(None, 1)[0])
    if head in symbols.macro_names or head in symbols.macros:
        return
    for term in calls(value):
        if (not isinstance(term, Method) or term.name.upper() not in _NAMES
                or term.name not in symbols.methods or not (isinstance(term.args, BareFirst)
                                                            or getattr(term.args, 'bare', ()))
                or type(term) is not (TextMethod if term.name in symbols.text_methods else Method)
                or any(calls(term.args))):
            continue
        key = canonical_key(term.name)
        if key not in symbols.macro_names and key not in symbols.macros and key not in symbols.constant_keys:
            yield Op('call-method', term, at)


def retired_ref_witness(line, at, symbols, private, *, errors, author):
    """Pass only to Unit.prefix_calls; never revive an op or clear a diagnostic.

    The caller supplies an active, comment-stripped ERB statement after normal directive
    handling. The ordinary closed-world prover checks target, scope, all actuals and axes.
    """
    if not _witness_site(line, at, symbols, private, errors, author):
        return None
    line = line.strip()
    head = re.match(r'(\w+)\s+(.+)\Z', line)
    command, rest = (head[1].upper(), head[2].strip()) if head else ('', '')
    kind, form, method = _CALL.get(command), None, False
    lhs_text = None
    if command in symbols.macro_names or command in symbols.macros:
        return None
    try:
        if command == 'CALLFORM' and rest.startswith(_ENKAI + '('):
            form, tail = _form_parts(rest, symbols)
            if not (len(form.fragments) == 3 and form.fragments[::2] == ('ENKAI_', '_参加者設定')
                    and type(form.fragments[1]) is Slot and form.fragments[1].bank == 'FLAG'
                    and not is_text(form.fragments[1])):
                return None
            kind = 'call-form-args'
        else:
            if command == 'CALLF':
                method = True
            elif not kind:
                if match := _IF.fullmatch(line):
                    rest, lhs_text = match[1], False
                elif match := _ASSIGN.fullmatch(line):
                    dest = call_value(match[1], symbols)
                    lhs_text = bool(match[2])
                    if not isinstance(dest, Slot) or lhs_text != is_text(dest):
                        return None
                    rest = match[3]
                else:
                    return None
                method = True
            match = NAME.match(rest)
            if not match or match[0].upper() not in _NAMES:
                return None
            name = match[0].casefold()
            token = canonical_key(match[0])
            if (token in symbols.macro_names or token in symbols.macros or token in symbols.constant_keys
                    or method and name not in symbols.methods
                    or lhs_text is not None and lhs_text != (name in symbols.text_methods)):
                return None
            tail = rest[match.end():].lstrip()
        if not tail.startswith(('(', ',')):
            return None
        items = _source_arguments(tail)
        parsed = [_bare_ordered_actual(s, symbols, private, call_value) if s else (None, False)
                  for s in items]
        bare = {i for i, (_, b) in enumerate(parsed) if b}
        if not bare:
            return None
        values = BareActuals((v for v, _ in parsed), bare)
        if form is not None:
            return Op(kind, FormCall(form, values), at)
        if method:
            constructor = TextMethod if name in symbols.text_methods else Method
            return Op('call-method', constructor(name, values), at)
        return Op(kind, Call(name, values), at)
    except (Unsupported, Invalid):
        return None


_K69 = ('ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/'
        'マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB')
_DIGEST = 'f63dc84e9c271fcfda035cf99c89b7eead353809ffffb2f97bd88c31cb01f65a'
_OWNER = {'K69_CALLKOJO': 496, 'K69_CALLKOJO_EV': 568}
_MIDDLE = re.compile(r'_K(0|-?[1-9][0-9]{0,18})\Z')


_INPUT = re.compile(rb'^[ \t]*(?:CALL|TRYCALLFORM)[ \t]+K69_CALLKOJO(_EV)?[ \t]*\([ \t]*'
                    rb'"([^"\r\n]+)"[ \t]*,[ \t]*"([^"\r\n]*)"', re.M | re.I)
_INPUT_HASH = '70ece56b3abd461920644b94b39e88d76546709c875dd5469215232c95b0a9ab'


def k69_input(owner, row, path, sources):
    """The counter's 57 literal TRYCALLFORM sites are incoming names, not unconditional calls."""
    if (owner.source_name != 'K69_CALLKOJO' or not sources or row.kind not in ('trycall', 'try-form-args')
            or path != _K69.replace('_拡張.ERB', '_カウンター.ERB') or not (raw := sources.get(path))
            or sha256(raw).hexdigest() != '74c767f4a7af46073508292b4c23b0749b16414890349d8ee1da179fc8810c9f'):
        return row.value, row.kind
    v = row.value
    if not (type(v) is Call and v.name == owner.name or type(v) is FormCall and v.form.fragments == ('K69_CALLKOJO',)):
        return v, row.kind
    match = _INPUT.match(raw.splitlines()[row.at.line - 1])
    if (not match or match[1] or len(v.args) != 2 or
            tuple(Literal(t.decode()) for t in match.groups()[1:]) != tuple(v.args)):
        return v, row.kind
    return Call(owner.name, v.args), 'call'  # domain projection only; never replace the IR op


def _source_pairs(owner, sources):
    folder = _K69.rsplit('/', 1)[0] + '/'
    h, pairs = sha256(), set()
    for path in sorted(p for p in sources if p.startswith(folder) and p.lower().endswith('.erb')):
        raw = sources[path]
        if not raw or b'K69_CALLKOJO' not in raw.upper():
            continue
        rows = _INPUT.findall(raw)
        if rows:
            h.update(path.encode() + b'\0' + sha256(raw).digest())
            pairs.update((a, b) for ev, a, b in rows if bool(ev) == owner.source_name.endswith('_EV'))
    return {(a.decode(), b.decode()) for a, b in pairs} if h.hexdigest() == _INPUT_HASH else None


def k69_candidates(path, owner, form, pairs, index_names, sources, symbols):
    """Refine batch.bracket_domain's already proved, correlated argument pairs.

    None preserves the old rejection path. Do not filter by callee status or book:
    the normal resolver must still check every matched arm and implement CATCH.
    """
    if (path != _K69 or _OWNER.get(owner.source_name) != owner.header.line or owner.author or owner.method
            or not sources or not (raw := sources.get(path)) or sha256(raw).hexdigest() != _DIGEST
            or not symbols or not (symbols.native and symbols.game and symbols.engine_ordered)
            or not symbols.headers_known or symbols.macro_names is None or 'K69_ROLE' in symbols.macro_names
            or 'K69_ROLE' in symbols.macros or 'K69_ROLE' in symbols.constant_keys
            or any(canonical_key(d.name) == 'K69_ROLE' for d in owner.private)
            or form.fragments != tuple(SharedTextSlot(k, (0,)) for k in ('VALUE1', 'VALUE', 'VALUE2'))
            or not pairs):
        return None
    role = symbols.shared_decl('K69_ROLE')
    if (not role or role.name != 'K69_ROLE' or role.kind != 'str' or role.chara or role.second is not None
            or role.third is not None or role.size != 2 or role.const_strings != ('ROLE1', 'ROLE2')):
        return None
    # E reads the unindexed CONST array at zero. LOCAL is assigned, but is not an index.
    original = _source_pairs(owner, sources)
    if original is None:
        return None
    index = sorted((_fold(name), name) for _, name in index_names)
    result = {}
    for start, stop in set(pairs) | original:
        left, right = _fold(start), _fold(stop)
        for i in range(bisect_left(index, (left,)), len(index)):
            n, name = index[i]
            if not n.startswith(left):
                break
            if len(n) < len(left) + len(right) or not n.endswith(right):
                continue
            mid = n[len(left):len(n)-len(right)]
            num = _MIDDLE.fullmatch(mid)
            if mid not in ('', '_' + role.const_strings[0]) and not (
                    num and -(1 << 63) <= int(num[1]) < (1 << 63)):
                continue
            if n in result and result[n] != name:
                return None
            result[n] = name
    return tuple(sorted(result.values()))
