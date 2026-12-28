"""S16 source-only projections: release lexing, original shared cells and closed TRY rows."""
import re
from dataclasses import replace
from typing import NamedTuple
from .compiler import (COLUMN_OUTPUT, FORM_COMMANDS, FORM_OUTPUT, OUTPUT, RAW_OUTPUT, TEXT,
                       VALUE_OUTPUT, PrivateRef, _text_assignment)
from .terms import (BareFirst, BorrowedIntVector, Builtin, Call, Expr, Invalid, Literal, NAME, Slot,
                    Store, Unsupported, _quoted_end, arguments, is_text)
from .symbols import canonical_key as key
from .ref_rules import TRY_STEPS

_SPACE = ' \t\u3000'
_PP = re.compile(r'\[([^\s.+*/%=!<>|&^~?#)}\],:({\[$\\\'"@;\-]*)(?:[ \t\u3000]+|;!;)*([\w？]*)')
_RAW = set(TEXT) | set(RAW_OUTPUT) | set(FORM_OUTPUT) | set(COLUMN_OUTPUT) | set(FORM_COMMANDS)
_RAW |= {k for k, spec in OUTPUT.items() if spec[1] in ('raw', 'form')}
_RAW |= {'DATA', 'DATAFORM', 'DRAWLINEFORM', 'THROW'}
def _release_tokens(s, symbols):
    if ';#;' not in s and ';!;' not in s:
        return s
    word = re.split(r'[ \t\u3000;]', s, maxsplit=1)[0].upper()
    assign = _text_assignment(s, symbols) if symbols is not None else None
    if word in _RAW or (assign and assign[3] == '='):
        return s  # literal text, not an expression lexer
    out, i = [], 0
    while i < len(s):
        if s.startswith(';!;', i):
            out.append(' ')
            i += 3
        elif s[i] == ';':
            break  # ordinary, bare ;!, or release ;#;
        elif s[i] == '"' or s.startswith(('@"', r'\@'), i):
            try:
                end = _quoted_end(s, i)
            except (Invalid, Unsupported):
                return ''.join(out) + s[i:]  # diagnose with the actual expression parser
            out.append(s[i:end])
            i = end
        elif word in VALUE_OUTPUT and s[i] == "'":
            end = i + 1
            while end < len(s) and s[end] != ',':
                end += 2 if s[end] == '\\' else 1
            out.append(s[i:end])
            i = end
        else:
            out.append(s[i])
            i += 1
    return ''.join(out)

class ReleasePP:
    def __init__(self, macros=()):
        self.macros = macros
        self.match, self.saved, self.warnings = [], [], []
        self.disabled = self.done = self.skip = False
    def line(self, number, raw, symbols=None):
        s = raw.lstrip(_SPACE)
        while s.startswith(';!;'):
            s = s[3:].lstrip(_SPACE)
        if not s or s.startswith(';'):
            return None
        if not s.startswith('[') or s.startswith('[['):
            return None if self.disabled else _release_tokens(s, symbols)
        m = _PP.match(s)
        tag, arg = m.groups()
        if not tag or s[m.end():m.end()+1] != ']':
            self.warnings.append((number, 'bad directive'))
        if s[m.end()+1:]:
            self.warnings.append((number, 'trailing directive text'))
        if tag not in ('IF', 'IF_DEBUG', 'IF_NDEBUG', 'ELSE', 'ELSEIF', 'ENDIF', 'SKIPSTART', 'SKIPEND'):
            self.warnings.append((number, 'unknown directive'))
        elif bool(arg) != (tag in ('IF', 'ELSEIF')):
            self.warnings.append((number, 'directive argument'))
        elif tag == 'SKIPSTART' and self.skip:
            self.warnings.append((number, 'duplicate SKIPSTART'))
        elif tag.startswith('IF') or tag == 'SKIPSTART':
            self.saved.append((self.disabled, self.done))
            self.match.append('SKIPEND' if tag == 'SKIPSTART' else 'ELSEIF')
            self.skip |= tag == 'SKIPSTART'
            self.done = tag == 'IF_NDEBUG' or tag == 'IF' and arg in self.macros
            self.disabled = not self.done
        else:
            top = self.match.pop() if self.match else ''
            if top != ('SKIPEND' if tag == 'SKIPEND' else 'ELSEIF') and not (tag == top == 'ENDIF'):
                self.warnings.append((number, 'unmatched ' + tag))
            elif tag in ('ENDIF', 'SKIPEND'):
                self.disabled, self.done = self.saved.pop()
                if tag == 'SKIPEND':
                    self.skip = False
            else:
                self.match.append('ENDIF' if tag == 'ELSE' else 'ELSEIF')
                self.disabled = self.done or tag == 'ELSEIF' and arg not in self.macros
                self.done |= not self.disabled
        self.disabled |= self.skip
        return None
    def finish(self, number):
        if self.match:
            self.warnings.append((number, 'missing ' + {'ELSEIF':'ENDIF'}.get(self.match[-1], self.match[-1])))
        return tuple(self.warnings)

_PUBLIC = ('public', 0xffffffff)
# Pinned originals: same-named declarations in extension packages grant nothing.
_V = dict(entry.split('=') for entry in """
ADD_CUSTOM_CAN_COM228=9f9c8020413e72a417acb4d24f170a5ca82313fe040ed5234fd4d2143a4a6042 CAN_COM120=c7e7193999bf57b94bc0fc08d4541e533e49d9518bbcdb3d07cdd009b7e96d80 COM122=e0bfb16a06ef68cee20b0b25d6fcf824ea4e0c6c94e00e51cbc3fa4712cb66b7 CAN_COM124=d13d45a7eb02dc75f399375bc49f97692a724684930f5301773641a7e9b2ef94
CAN_COM125=e8498ca87c2dfc8dc7e3f650e0eef5b4770f1653d441698dccef2494d0426d0c CAN_COM13=59f7968117499d2c530d9b220b3853bd0a39a7805cc0bde2220af857332ce238 CAN_COM140=25cc2af19eaed4b28e489a43f452e2d9144333bd27078fdb96ef470b80736dc7 CAN_COM145=020426118dc7a27fb5294d47207c61e0663fb9d63df0613ce89ec7bdd598c143
CAN_COM150=fd7324e01c59c39293d6c363e76c646a2e87ba6e470913707c09d3f525072adb COM185=383b5c239477d89258860f26ffdd88928ef0513bd40a56c642b0ac3a12c23c71 CAN_COM192=a93cada3844c750ac8aa8a4402020976d41970aa062dc9c7a0b3f9ea8f18f618 CAN_COM20=e7c8307f6fa7c3c4707204422910e458ae42ce21a2e89a7207d7ef097ab6393b
CAN_COM511=607ec7d94f4c7a4bb95e3348be18268dd5922b595533394280b19946346e063d CAN_COM62=fa0fdbfb3ac9e3f777e773fe25ee9298ea827fa86caf016b14e423d90d0ec1d4 CAN_COM63=0805dcd07f724338455425ba65608cf98daeafc68524812440de4f2193968aaa CAN_COM66=399c7c6ece135eadf439ca3c84b94533d15c81f79c28115045d70736d4bf7910
CAN_COM69=9a6a0c4b30502f8101e14f6a148df725c33b3ec8d7726d24234405f2525ffafd CAN_COM70=9e924f34f9b670dfc3b0ca1f0e2c9d236c92a4c597e9a4089ed68c0b1f88dd96 CAN_COM8=514c134afb94820923452ed13094394b32fd6e64610a85343f910c7cbd83a5b6 CAN_COM80=5151b84f856870d95bdd9ac3419c193164931d9073b35be102ff5ce9f5cd7096
CAN_COM81=9098684e4fc4a5d4736c4491e4f1c725368e25cf3e86c0828c14309bda63b96f CAN_COM82=eee9f60a1e10c95fb5ae5d559cc6455c3ed3050abbe410ddcbdb2b8514d0e9da CAN_COM83=3695a2adf1675ddf4125a1ecd0dd53f2af98f0b24101d83fc3315ad21823a8b8 CAN_COM84=499620b630050028b484aad7d63407518215806bdbbea9aa562d8d9fa41a401b
CAN_COM85=0dc15e2144d1bf92e27f8f6adb35223b7bf4e2b6b4a1c627eadad24db5a0d5c9 CAN_COM88=7673f86ed4193fd12d100aef4c11f03323aae108afe366e15ce3caf543386560 CAN_COM90=fe694316dffb6434338320961a40071379b989093d3abfaa99b9cad59de9eff8 CAN_COM91=7702387500eccf2a731a002bc579f0f0c9efa7aff5fc18efe8b31bcba3daefff
CAN_COM92=60855ee3539f3c0e6a97ad6be334bdfe46d362e5ed74b6dabed8a51032d19a34 CAN_COM93=c73f2a7b6252a91283c1ce87d63e173dc425f5962d702ed911c6f6284ff43655 CAN_COM94=c18113187c7a3ee93366a4a0c15a455b7243b070671c835b0b6a5f20e3b190b7 CAN_SCOM1=98f3110e3d243946b8c6260e90d7ca8510b1444176aad5815f2d937d7683e006
CAN_SCOM10=651fd03447e042ad0c886ec6f8ee1cb81af32fe88e8b77c2692959e61ab7968d CAN_SCOM11=446161e5f5a28d3e09ab31d7c8cc27c5b7aa11f7d167faab531712923e4c1e82 CAN_SCOM12=1be32fe26d15bdeaad81cea5a228a6c768a1621d4fef4f3718014a828a6100aa CAN_SCOM13=7d28617a010d15d44c1359e6188766c5437ed646a859f92ae4ec3d414aac2e92
CAN_SCOM16=cc0735f4618f20b229c32a59f1e0f7620db2dc9bb30501e0306e0250f3f7da29 CAN_SCOM19=669cd07f80f097b11639a60d182e2968002f4acadf50e74f36b05f99824fd9c9 CAN_SCOM4=0cfdcfa7c3ddf14c88d9bddb658e48ac93ad4fc50b55d7226737d9d4a395ade8 CAN_SCOM5=9e495b3281df578f4edee17d2aa43f9330cd560eb1afedd822c20b60a52405a7
CAN_SCOM8=b923651e4cbfd21863df16288a90b4bcc30ac43358390e2d15725b138407507b CAN_SCOM9=b70d0b5dec6f96053811746a4efe9fd4a131bc0a8e617d006311b9bf8bf2fc89
""".split())
_IF = set("""2:28:ENCOUNTDLC 4:87:DEBUGGER 7:185:APLOGIZEDLC 8:193:HOMEWEL 9:201:JOBFUCKING 10:209:DRUG 12:238:BATTLEDLC 13:247:NEWWIFE 14:261:PANGCI 15:280:MEETCHECKDLC 16:308:EATDLC 18:330:HOUGONG
19:342:HANDBOOK 20:351:AUTOWATER 21:361:BABYDLC 22:370:EAGLOHENTAI 25:471:SWEEPGOD 26:479:HYGOD 27:498:JYCL 28:512:SELF_PREGNANCY 29:526:TATTO_SYSTEM 35:667:ONE_MINUTE_MAN 36:677:EYE_MASK_BLESSING 37:686:REAL_TIME_SAVE
40:716:DOUBLE_PLAY 41:726:NO_ONANISM 42:743:CRAZY_THURSDAY 43:754:ALWAYS_FOLLOWING 47:912:MORE_RANDOM_CHARACTER 48:924:摄影系统开关 49:938:催眠系统开关 50:950:诱导逆推_开关 51:962:ZZZ1MIN 52:980:自机立绘开关 55:1031:POLYAMOUR_CHEAT 56:1046:BATHROBE_SWITCH
59:1085:EXHIBITIONIST_DIARY 60:1094:WEIGHTED_SELECTION_OF_PANTS 61:1105:MAGIC_DLC 64:1208:音乐补丁开关 65:1218:MOVINGHOMEWISH 66:1228:实用设置开关 67:1243:妄想自慰补丁 68:1264:背景图补丁开关""".split())
_DATE = {'d66552eb56d31fdb358644f8b8495aef11fc17edb0063b921ea6e913c8967284':('主人公物件へ向かう',376), '1e16b72541a3e7532268a4db78f03f78057d43c5871a690ee4a7fa00632aaa84':('SLEEP_RESIDENT',315), 'd7b838a5b513d20bbfc9b2b6b9686d1ab6a6d2f96bd3e4cbab56741e854e505f':('OTHERREGIONS',201),
         '58ff20a8fdd88b5eb3584a414fdc9d931f49f06863e73ad2dde9b3cc141824be':('约会終了タイムUP処理',155), 'bf5eeb7390c256c3164b2be0da55a0b7e47744d4595df5c5e2be793a4a02138b':('OSASOI',696), '9c64af812e28c89cd65622d80c6bb776f63a02d19d1791d1a455e7a65e033e83':('USERCOM',466)}
_REF = {'IFOn': (40, 0, 'VALUE', 1, '4c1a447d97635ac1d7a2dbceee210fffcf28325bf576a968d16488b861e6d639'),
        'SET_DATES': (432, 1, 'C_IDS', 300, '4d344906453c379dfe042f89d4147f6552cc21d41767dd7c9a4d667753cd1ba7')}

class CellBinding(NamedTuple):
    wire: str
    extent: int
    formal: int | None  # None is the one authorized V[0] store, not a whole-vector loan
    def at(self, index):
        if self.formal is None and (type(index) is not int or index != 0) or type(index) is int and not 0 <= index < self.extent:
            raise Invalid('shared-index')
        return Slot(self.wire, (index,))
def batch92(src, owner, op, *, scope, book, symbols, manifest, target=None, target_src=None,
            target_scope=None, target_book=None):
    from .binary_pack import _ERH, _ERH_HEADERS, _GAME_STATE, _WRITABLE
    if (scope != _PUBLIC or book is not None or owner.author or owner.issues or owner.method
            or not symbols.native or not symbols.game or op not in owner.ops or src not in manifest):
        return None
    private = {key(d.name) for d in owner.private}
    if type(op.value) is Store and op.value.dest == Slot('V', (0,)) and _V.get(owner.source_name) == src.digest:
        if (src.digest and src.kind == 'erb' and 'V' not in private and not any(key(n) == 'V' for n in symbols.shared)
                and symbols.sum_sizes.get('V') == 200 and any(s.path == 'CSV/VariableSize.csv' and
                s.digest == 'b3fddc52f05987baa09cf868f5209801b29603d983cc32dcaf5b3c29fc13c787' for s in manifest)):
            return CellBinding('V', 200, None)
    if (not target or target_scope != _PUBLIC or target_book is not None or target_src not in manifest
            or target.author or target.method or target.issues or target.source_name not in _REF
            or op.kind != 'call' or type(op.value) is not Call or op.value.name != target.name):
        return None
    line, pos, formal, size, digest = _REF[target.source_name]
    args = op.value.args
    if (not target_src or target_src.digest != digest or target.header.line != line or len(args) <= pos
            or len(target.params) <= pos or key(target.params[pos].dest.bank) != formal
            or target.params[pos].default is not None or not any(type(d) is PrivateRef and not d.text
            and d.rank == 1 and key(d.name) == formal for d in target.private)):
        return None
    a = args[pos]
    if type(a) is not BorrowedIntVector and not (type(a) is Slot and a.indices == (0,)
            and (pos in getattr(args, 'bare', ()) or pos == 0 and isinstance(args, BareFirst))):
        return None
    if target.source_name == 'IFOn':
        if (src.digest != '1cacb3b8aa6c2452dacd322de45f39119f7ede7e0a73c40e50a8b589a8a93223'
                or not owner.source_name.startswith('GETINFO_DLC_') or f'{owner.source_name[12:]}:{op.at.line}:{key(a.bank)}' not in _IF):
            return None
    elif a.bank != 'Datees' or _DATE.get(src.digest) != (owner.source_name, op.at.line):
        return None
    wire = 'erh.' + a.bank
    field = symbols.shared_decl(a.bank)
    if (wire not in _WRITABLE or field is None or key(a.bank) in private or not field.save or field.chara
            or field.global_save or field.kind != 'int' or field.size != size or field.second or field.third
            or replace(field, source=-1) != _ERH.get(wire) or not 0 <= field.source < len(manifest)
            or (manifest[field.source].path, manifest[field.source].digest) != _ERH_HEADERS[wire]):
        return None
    return CellBinding(a.bank if a.bank in _GAME_STATE else wire, size, pos)
def k69_candidates(call, names, caller, scopes, shared_edges, role0, source):
    """Specialize ONE proved incoming literal pair; scope belongs to K69_CALLKOJO, not its caller."""
    from .batch import _w3_shared_targets
    if (call.name.casefold() != 'k69_callkojo' or not 2 <= len(call.args) <= 7
            or any(type(a) is not Literal for a in call.args[:2]) or any(a is None or is_text(a) or type(a) is BorrowedIntVector for a in call.args[2:])
            or role0 != 'ROLE1' or not scopes.get(caller) or caller[0] != source.path
            or source.digest != 'f63dc84e9c271fcfda035cf99c89b7eead353809ffffb2f97bd88c31cb01f65a'):
        raise Invalid('dynamic-coverage')
    first, last = (a.text.casefold() for a in call.args[:2])
    if not NAME.fullmatch(first) or last and not NAME.fullmatch(last):
        raise Invalid('dynamic-coverage')
    matcher = re.compile(re.escape(first) + r'(?:_k(0|[1-9][0-9]{0,18})|_' + re.escape(role0.casefold()) + ')?' + re.escape(last))
    rows = {}
    for name, locations in names.items():
        if (hit := matcher.fullmatch(name.casefold())) and (not hit[1] or int(hit[1]) <= (1 << 63) - 1):
            found = [p for p in locations if scopes.get(p) == scopes[caller]]
            if not found:
                found = _w3_shared_targets(shared_edges, caller, name, locations, scopes)
            if len(found) != 1 or name.casefold() in rows:
                raise Invalid('dynamic-coverage')  # a known foreign/ambiguous target is not a TRY miss
            rows[name.casefold()] = found[0]
    return rows  # includes rejected bodies; normal target binding must still propagate them
def resource_actuals(tail, parse):
    items = arguments(tail, holes=True, allow_trailing=True)
    if items and not items[-1]:
        items = items[:-1]  # E consumes a final separator, not a preceding interior hole
    return tuple(parse(s) if s else None for s in items)
def resource_row(target, actuals):
    """Lower the selected TRY row: None = conversion failure/CATCH; never evaluate dropped args."""
    if target is None: return None
    if target.issues:
        raise Invalid('blocked-target')
    if (target.method or not target.name.endswith('_get_base_resource')
            or any(isinstance(d, PrivateRef) for d in target.private)):
        return None
    values = []
    for i, p in enumerate(target.params):
        a = actuals[i] if i < len(actuals) else None
        if a is None:
            a = p.default
            if a is None:
                return None
            if type(a) is int and a < 0:
                a = Expr('-', (-a,))
        step = TRY_STEPS['str' if is_text(a) else 'int', 'str' if is_text(p.dest) else 'int']
        if step is None:
            return None
        values.append(Builtin('TOSTR', (a,)) if step == 'text' else a)
    return Call(target.name, tuple(values))
