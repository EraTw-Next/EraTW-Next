"""Wave55 importer seams; no package-defined host capability or wire records."""
from dataclasses import replace
from hashlib import sha256
from pathlib import Path

from . import terms as t
from .compiler import Private
from .symbols import canonical_key

MARK = ('ERB/口上・メッセージ関連/EVENT_MESSAGE_MARK.ERB', '4ba67647366fc6fb293576d26ee780302c6883f216526804a055020d0b0d75b4')
MISC = ('ERB/fromEN/MISC.ERB', 'a49ab9a582fc16a9574fd2984f2e5479dc5c7e080eace77ec3c30ec285e47b33')
COMMON = ('ERB/COMMON.ERB', '2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c')
RESET = ('ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB', '32575487432ea3f60f1f62b623d0d28059127c457db00066ee908ecdee64a189')


def actuals(before, after):
    """Called only after the regular frame rewriter visited every operand."""
    if type(before) is t.BareActuals:
        return t.BareActuals(after, before.bare, before.indexed)
    if type(before) is t.BareFirst:
        return t.BareFirst(after)
    raise ValueError('SPEC_CONFLICT: unresolved private argument binding')


def _ordered(s):
    return s and s.native and s.game and s.headers_known and s.engine_ordered and s.macro_names is not None


def _decimal(items, index):
    # SPLIT_ITEM checks the signed index BEFORE returning anything. Includes zero cells.
    return t.Builtin('TOINT', (t.Builtin('SPLIT_ITEM', (
        t.Literal('/'.join(map(str, items))), t.Literal('/'), index, len(items))),))


def operand(name, args, s):
    """An already parsed argument list; None declines, including shadowed spellings."""
    if not _ordered(s) or t._index_shadowed(name, s) or name not in s.builtins or not args:
        return None
    x = args[0]
    if name == 'VARSIZE' and type(x) is t.Literal and args[1:] in ((), (0,)):
        key = canonical_key(x.text)
        if key in s.private:
            n = s.private[key]
            return n if type(n) is int and n > 0 else None
        decl = s.shared_decl(x.text)
        if key in s.macro_names or key in s.constant_keys or key.casefold() in s.methods:
            return None
        if decl and decl.size > 0:
            return decl.size  # VariableToken.GetLength(0); no implicit character dimension.
        if key == 'LOCALS':
            return s.local_sizes.get(key, s.sum_sizes.get(key))
        if key in ('EXPLV', 'TARGET') and not t._index_shadowed(key, s):
            return t.Builtin('VARSIZE', (x,))  # query the live engine extent
    if (name == 'CSVTALENT' and len(args) == 2 and type(x) is t.Slot and x.bank == 'NO'
            and len(x.indices) == 1 and not t._index_shadowed('NO', s) and not t.is_text(args[1])
            and (type(args[1]) is int and args[1] >= 0 or t._talent_lookup(args[1], s))):
        return t.Builtin(name, tuple(args))  # NO:slot is a CSV number, NOT the roster slot.
    if not isinstance(x, t.Slot) or x.indices != (0,) or len(args) < 2:
        return None
    key = canonical_key(x.bank)
    if name == 'MATCH' and len(args) == 2 and not t.is_text(args[1]) and key not in s.private:
        d = s.shared_decl(x.bank)
        if d and d.kind == 'int' and not d.chara and d.second is None and d.const_values and 1 <= d.size <= 255 and d.size == len(d.const_values):
            return t.Builtin('GROUPMATCH', (args[1], *d.const_values))
    if name == 'FINDELEMENT' and not t.is_text(args[1]) and not t.is_text(x):
        if len(args) == 2 and key in s.private and s.private[key] is None:
            return t.Builtin(name, tuple(args))  # real REF extent at frame link; never infer a grant
        if (key == 'TARGET' and not t._index_shadowed(key, s) and len(args) == 4 and args[2] == 1
                and args[3] == t.Slot('CHARANUM', ()) and s.sum_sizes.get(key) == 300):
            # FindElement checks range before evaluating a possibly effectful needle.
            return t.Builtin('query.FINDELEMENT.TARGET.2', (1, _decimal(range(301), args[3]), 0, args[1]))
    return None


def primary(tokens, pos, s):
    """One optional production in expression.parse, leaving all enclosing operators intact."""
    if not _ordered(s):
        return None
    name = canonical_key(tokens[pos])
    if name in ('POSE_TO_COMNO', 'POSE_A_TO_COMNO'):
        if tuple(tokens[pos+1:pos+9]) != (':', '(', 'TEQUIP', ':', 'TARGET', ':', '体位', ')'):
            return None
        d = s.shared_decl(name)
        if (not d or name in s.private or name in s.macro_names or name in s.constant_keys
                or d.kind != 'int' or d.chara or d.second is not None or d.third is not None
                or not d.const_values or d.size != len(d.const_values) or d.size != 14
                or any(t._index_shadowed(k, s) for k in ('TEQUIP', 'TARGET', 'TOINT', 'SPLIT_ITEM'))):
            return None
        axis = t.expression('TEQUIP:TARGET:体位', s)
        return _decimal(d.const_values, axis), pos+9
    if name not in ('VARSIZE', 'CSVTALENT', 'MATCH', 'FINDELEMENT') or tokens[pos+1:pos+2] != ['(']:
        return None
    start, depth, items = pos+2, 0, []
    for j in range(start, len(tokens)):
        token = tokens[j]
        if depth == 0 and token in (',', ')'):
            if j == start:
                return None
            items.append(''.join(tokens[start:j]))
            start = j+1
            if token == ')':
                break
        else:
            depth += (token == '(') - (token == ')')
    else:
        return None
    if name in ('MATCH', 'FINDELEMENT') and not items[0].isidentifier():
        return None
    try:
        args = tuple(t.expression(i, s, actual=True) for i in items)
    except (t.Unsupported, t.Invalid):
        return None
    out = operand(name, args, s)
    return (out, j+1) if out is not None else None


def project(unit, *, source):
    """Keep original spans and call sites. E's nonliteral update reads the old cell,
    runs the RHS, then resolves the destination again (ArgumentBuilder.cs:1017)."""
    if unit.author or unit.issues or source.kind != 'erb':
        return unit
    from .binary_pack import _private_terms
    # This symbol is outside the ERB identifier alphabet. The frame linker assigns
    # one per-activation slot; even a nested or recursive call cannot overwrite it.
    temp = t.Slot('$15ab', (0,))
    extra = None
    ops = []
    for op in unit.ops:
        v = op.value
        if (op.kind == 'store' and type(v) is t.Store and v.operator in ('+=', '-=', '*=', '/=', '%=', '&=', '|=', '^=', '<<=', '>>=')
                and any(type(i) is not int for i in v.dest.indices) and not t.is_text(v.dest)
                and not (t.stable_index(v.dest) and t.stable_index(v.value))
                and not (v.operator in ('+=', '-=') and not any(isinstance(a, (t.Slot, t.Method, t.Draw))
                                                              for a in _private_terms(v.value)))):
            if extra is None:
                if any(d.name == temp.bank for d in unit.private) or any(
                        getattr(x, 'bank', '') == temp.bank for o in unit.ops for x in _private_terms(o.value)):
                    raise ValueError('SPEC_CONFLICT: temporary already bound')
                extra = Private(temp.bank, 1, True, op.at)
            ops.append(op._replace(value=t.Store(temp, t.Expr(v.operator[:-1], (v.dest, v.value)))))
            op = op._replace(value=t.Store(v.dest, temp))
        elif ((source.path, source.digest) == COMMON and unit.name == 'recover' and unit.header.line == 593
              and op.kind == 'jump' and op.at.line == 602 and v.name.casefold() == 'recover_base'
              and len(v.args) == 5 and not unit.method):
            # The existing native form-jump checks resolved child/parent signatures
            # and forwards its return without a second RESULT write. Not CALL + EOF.
            op = op._replace(kind='form-jump', value=v._replace(name=v.name.casefold()))
        ops.append(op)
    return replace(unit, ops=tuple(ops), private=unit.private + ((extra,) if extra else ()))


def cevent_symbols(source, s):
    """Compile only @CEVENT with this view. Variable syntax cEvent:ARG:0 stays live."""
    if ((source.path, source.digest) == MISC and source.kind == 'erb' and _ordered(s)
            and 'CEVENT' in s.reserved and 'cevent' in s.methods and 'cevent' not in s.text_methods and 'CEVENT' not in s.macro_names
            and 'CEVENT' not in s.constant_keys and 'CEVENT' not in s.private):
        d = s.shared_decl('cEvent')
        if d and d.name == 'cEvent' and d.kind == 'str' and d.chara and d.size == 1 and d.second is None:
            return replace(s, reserved=s.reserved - {'CEVENT'})
    return s


def groups_for_source(source, raw, units, symbols, aliases):
    if source.kind != 'erb' or not _ordered(symbols):
        return units
    if (source.path, source.digest) == MISC and (view := cevent_symbols(source, symbols)) is not symbols:
        from .compiler import lower
        if sha256(raw).hexdigest() != source.digest:
            raise ValueError('WRITE_CONFLICT: ' + source.path)
        recovered = next((u for u in lower(raw, author=False, aliases=aliases, symbols=view, source_path=source.path)
                          if u.header.line == 855 and u.source_name == 'CEVENT' and u.method and u.returns == 'int'
                          and not u.issues), None)
        if recovered:
            units = tuple(recovered if u.header == recovered.header and u.name == 'cevent' else u for u in units)
    return tuple(project(u, source=source) for u in units)


# Pinned Wave55 historical occurrences (digest of path + NUL + file digest).
_SHADOW = {
    '3cd48ed73f1c35b02bbafa89d729fd5b694e93aa2de5ffc31b931a3b48fa620c': (284,),
    '14452768b5ad3b4261c15f8088f9505c8886f1c3e8945822ed8526ea3c9b2ba6': (188,),
    '57a9af0f0a0a5095162b4d82b9d22f677557276b415b3082d9693d77899217af': (5683,),
    'd04630c0c20666e3a1d2340eeecef0e3030d9ae7d5a884c5a58741651be0b164': (6450,),
    'b59422ed57e14b011c559d766c20f323eafd78386c8eab769276ec0b7b8752df': (6358,),
    '42e6ea3a723383d58f1e0867c6832fa6ea464bde3fb761ccffdc5ec0ea354317': (4227,),
    '92cd1e4b31101095b8dfefa675c316b9b1275ab6034e57c8f8c23e8d4b0f8bf4': (92,),
    '2309277e85ebf04df5c8ac0814a412eb4266be116eb87bb30caafac4ad517bf4': (402,),
    '16aa36f3f1a69f6ec835e98d8d92dafc4d362802d25fc925d490e2b724f089ec': (243,),
    '288fe599c867b76822ad11923deee56bfe56785a6ab1e44b55a0f72128942acf': (1132,),
    '1ea7267b2e0839a979330dba4813dee3bb6fac9ddf4dc70d77ecba565a678475': (762,),
    '4ef1d2f9205d644e0914a745239cd0218b032856fead7c74d2eefe25fc567059': (4820, 4838, 4856),
    '55a4963e914432f6563d0a5f9e118fd649257e19aaaae38ebcef73fd3db6f476': (1560, 1691, 1719, 1813, 1873, 1967, 2143, 2204, 2265, 2363, 2432, 2479, 2537),
    'fea0e02fa6c148225d203bc322555d368611d280cf21ad61d448c488ec22d854': (1365,),
    '59ab8be5998f80c4a3f0cee6950d73b7eeb2e6c7be4d8854447a0a0958612988': (1349,),
    '46f1ac035f04b58a56bda4d0f8bd6a3e93b075c884d4c343df55d36070a9e9f6': (6474,),
    '7fb4251023aa755b7c68a4397526faf60bdca00298a05c53f9577c3fe0f8c77c': (1542,),
    '93aa10cee7889af8628c9cec7163b319ce4ea88335f092071e16dde7be5950ae': (4254,),
    '6907b9d849f01b5223f255eca71cbab8ade13c9ad0ba3aad23a1deb628788b26': (6874,),
    'b640cd6365136dbb033626996cb64cb399f3bcccdc485d39fa1b41ab82beeb93': (2615,),
    '1fbed2355b053bb4c91d1f75fe990428994a0dccd414b995eff228b40fe69197': (3165,),
    '577bff093f44e4c7b602312dab5609c439807f9c2261e5f0ba4c5cb0723e18b1': (913,),
}


def blocking(diagnostic, source, original_root):
    """Keep report diagnostics intact; apply only to the full-import rejection ledger."""
    if (source.kind != 'erb' or diagnostic['code'] != 'branch-shadowed' or diagnostic['path'] != source.path
            or not isinstance(source.digest, str) or original_root is None or not source.path.lower().endswith('.erb')):
        return True
    identity = sha256((source.path + chr(0) + source.digest).encode()).hexdigest()
    if diagnostic.get('line') not in _SHADOW.get(identity, ()):
        return True
    root = Path(original_root).resolve()
    p = (root / source.path).resolve()
    return not (p.is_relative_to(root) and p.is_file() and sha256(p.read_bytes()).hexdigest() == source.digest)


def lowered(raw, units, path, author, symbols, aliases):
    from .batch import Source
    if author or not _ordered(symbols) or not path.lower().endswith('.erb'):
        return tuple(units)
    digest = sha256(raw).hexdigest() if path in (MISC[0], COMMON[0]) else None
    return groups_for_source(Source(path, digest, 'utf-8'), raw, units, symbols, aliases)


def ledger(diagnostics, manifest, original_root):
    sources = {s.path: s for s in manifest}
    return (d for d in diagnostics if d['path'] not in sources or blocking(d, sources[d['path']], original_root))


def link_marks(inventory, targets, bindings):
    """Reuse W3CF's host slots only for these five pinned system bodies."""
    from .binary_pack import _private_terms
    from .w3_batch_caps_funcs import CELLS, link_batch
    selected = {i: x for i, x in targets.items() if (s := inventory.units[i-1][0]).kind == 'erb'
                and (s.path, s.digest) == MARK and not x.unit.author and all(
                    v.bank not in CELLS or v == t.Slot('M', (1,)) for o in x.unit.ops
                    for v in _private_terms(o.value) if isinstance(v, t.Slot)) and x.unit.name in {
                    'mark_message', 'mark_message_a', 'mark_message_p', 'mark_message_s', 'mark_message_r'}}
    return link_batch(inventory, selected, bindings)


# EDGE_VERIFY: KOJO_MESSAGE:1244 private selection and QOL_SORT_LIST:300/302/309 are distinct remaining leaves.
def csv_reset_site(domain, source, owner, at):
    """Scheduler-only source receipt. Never a kojo-core expression/effect binding."""
    return (domain == 'system-compat' and source.kind == 'erb' and (source.path, source.digest) == RESET
            and owner == 'CA_RESET_CSV_SLOT' and tuple(at) == (12, 378, 410))
