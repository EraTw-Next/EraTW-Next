"""Wave 52 game-only grants. No change to D1 or public author syntax.

Merge SYNTAX before ORDERED_BUILTINS and link_batch immediately after native_policy.
KOJO_MESSAGE:265 -> 实用设置.ERB:667 has an unclosed dynamic author target; no engine-name grant.
"""
from dataclasses import fields, is_dataclass, replace
from hashlib import sha256

# Creator.Method.cs:4039,5029,5212,6575,3492,3568,3587. In particular one-arg
# GETSOUNDORBGMINFO writes five RESULT cells and is NOT the read-only overload.
READ = {'SPRITEPOSX': ('s', 'i'), 'SPRITEPOSY': ('s', 'i'), 'GETSOUNDORBGMINFO': ('ii', 'i'),
        'GETTEXTBOX': ('', 's'), 'MOUSEX': ('', 'i'), 'MOUSEY': ('', 'i'),
        'HTML_STRINGLINES': ('si', 'i'), 'XML_GET': ('ss', 'i')}
EFFECT = {'HTML_POPPRINTINGSTR': ('', 's', 6), 'HTML_SUBSTRING': ('si', 's', 4)}
SYNTAX = {k: ((shape,), result, False) for k, (shape, result, *_) in (READ | EFFECT).items()}
SQL_NAMES = {'SQL_EXECUTE_READER':'R', 'SQL_P_EXECUTE_READER':'P', 'SQL_P_EXECUTE_SCALAR_LONG':'I', 'SQL_P_EXECUTE_SCALAR_STRING':'S'}
SYNTAX.update({k: (('ss',) if code == 'R' else tuple('s'*i for i in range(2, 7)), 's' if code == 'S' else 'i', False) for k,code in SQL_NAMES.items()})
SYNTAX.update(GETVAR=(('s',), 'i', False), FINDLASTCHARA=(('iiii',), 'i', False),
              ERDNAME=(('iii',), 's', False))
LETTERS = frozenset('ACIKMNPRSTYZ')
CHAR = frozenset(('NAME', 'NICKNAME', 'NO'))
CELLS = LETTERS | CHAR | {'ASSI', 'PREVCOM'}
CSV_HASH = 'b3fddc52f05987baa09cf868f5209801b29603d983cc32dcaf5b3c29fc13c787'
# Per-site digest and source coordinates are independently checked again in the VM.
# The package never supplies SQL, a column, a database name, or a file path.
SQL = {(p, row): (digest, *rest) for p, digest, sites in (
    ("ERB/DLC/实用设置补丁/CharaImg_GroupIndex.ERB", 'd5b5bd32f19791b10b2eced2dc62d5b9d758c76bce8f5b61f9ac5aa4a2f80b8f', ((298,0,'s','r','img','fb45501730d070d5','P'),)),
    ("ERB/DLC/生活系统大修/生活系统_隙间渔获.ERB", '3870e4718dc5524613d23a805ccd2330f47931c6c35aa934d0d0de1543bf7f50', ((308,1,'s','i','data','6ea27ce99ba1ae62','I'),)),
    ("ERB/fromEN/QOL/Qol_DishTaste.ERB", '9341044563374896d6cfa90bc62ebf95b7779422197e08436e2d0365be11cad6', ((31,2,'','r','data','d60f7438298a9664','R'),)),
    ("ERB/コマンド関連/COMF/日常系/DISHDATA.ERB", '99b3cc896e30ab9eec064eeef739c536ef25d54a05ab270ba1de3c146df41a48', ((73,3,'s','s','data','5c29ead4ad2f96ff','S'),)),
    ("ERB/魔改内容/qol/qol_PHARMACY.ERB", 'bfdb0a05f66ede5d2d10b75a5e0667beb194cd63ac6a3fb4da24ae2a9382ddee', ((385,4,'ii','s','data','c9ca340bfc669c6c','S'),(433,5,'ii','s','data','c9ca340bfc669c6c','S'),(462,6,'i','i','data','141a37d20f0bcd5c','I'),(492,7,'i','s','data','7e90771cb1fc6a10','S'),(1054,8,'','r','data','00895681357b9ac6','R'),)),
    ("ERB/魔改内容/qol/qol_dish.ERB", 'e02ac34241c629fea0ee6fb788cab900e68346d1602b5baeeda667317de0f00d', ((516,9,'','r','data','4f5a1de459c005ca','R'),(702,10,'ss','i','data','87e0f56500021426','I'),(746,11,'s','i','data','7a78904b81c67eba','I'),(839,12,'','r','data','9c3d61707997f612','R'),)),
    ("ERB/魔改内容/qol/qol_graph_query.ERB", 'fee3a3e34b3494c4f51bac47568eb86935c4ef319ad9e79425807e721dea2d1a', ((42,13,'sss','i','data','a9117f7ebd0cf361','I'),(93,14,'sss','r','data','969121ffa83b22a0','P'),(146,15,'ss','r','data','e0435f19a746db29','P'),(195,16,'sss','r','data','9bd4f1189b4b3a47','P'),(272,17,'ss','r','data','74e12cb58e7f2303','P'),(309,18,'ss','r','data','0b1f4b2661118be3','P'),(336,19,'ss','i','data','c2281a399fd5fe80','I'),(351,20,'','i','data','c38122affb26537c','I'),)),
    ("ERB/魔改内容/qol/qol_item.ERB", '168f72077251531f332b3a46a6157092bc8ad260f4579a0d0b2cb5595835f6b8', ((170,21,'i','s','data','f3b02ed1ccd6cb89','S'),(211,22,'i','s','data','232a8d9111959928','S'),(285,23,'i','s','data','44115d7cb3f7f411','S'),(445,24,'i','s','data','dbd999a65cbce9e5','S'),(478,25,'i','s','data','92434fe483e5b504','S'),(524,26,'','r','data','774deec316b08913','R'),(143,40,'si','s','data','eaff78846b8f4a6a','S'),)),
    ("ERB/魔改内容/qol/qol_mushi.ERB", '4943df21c2efb36c8c54f6b962c04eaa67ae113e59f3ed5984475de323fecaf2', ((302,27,'s','r','data','70b7822ca28ef569','P'),(439,28,'','r','data','0611a2079baa1b29','R'),(283,41,'ss','s','data','7381342d238f38be','S'),)),
    ("ERB/魔改内容/qol/qol_portrait_map.ERB", '22cfa27ccca2cfce51be3786833a930d41b5de1a3bf74a6fe6966d86dd7ec4e1', ((57,29,'ssss','s','portrait','e7d5207b4642ffd4','S'),(71,30,'ssss','s','portrait','f2b727a0f7dfe400','S'),)),
    ("ERB/魔改内容/qol/qol_tachie.ERB", '02d22b158f1891f00292226a292bbd2b02c8f3a358ad1339abb4adeda6d2cd10', ((49,31,'ss','i','img','adc899abbbb4f4a6','I'),(62,32,'ss','s','img','28dc65583fb996ec','S'),(76,33,'s','r','img','0815664d9c249406','P'),(162,34,'s','r','img','e2b3674ec6ac2cca','P'),(182,35,'s','r','img','fb45501730d070d5','P'),(208,36,'','r','img','14fd47c7e18f047d','P'),(238,37,'','r','img','4dd206c45abe1bcc','P'),)),
    ("ERB/魔改内容/qol/qol_wood.ERB", '0f5f267c10c48648cd3f44c9a1d7a9f5b4f7b18da598e6324b89689c7d80282c', ((264,38,'s','r','data','38fe1bbb965e4548','P'),(292,39,'','r','data','2ac652afd91d9876','R'),)),
) for row, *rest in sites}

def link_batch(inventory, targets, bindings):
    """Resolve only witnessed individual native cells and value calls; return exact v1 grants."""
    from . import terms as t
    from .kojo_core import Binding
    from .compiler import BitWrite
    sym = inventory.symbols
    if not (inventory.linked and sym.native and sym.game and sym.engine_ordered and sym.headers_known
            and sym.macro_names is not None):
        return bindings
    csv_ok = any(s.path == 'CSV/VariableSize.csv' and s.digest == CSV_HASH for s in inventory.manifest)
    grants = {}
    def grant(name, argtypes, result, mode, access, scope=1):
        types = tuple(2 if c == 's' else 1 for c in argtypes)
        grants[name] = (access, name, types, {'i': 1, 's': 2, 'v': 0}[result], mode,
                        {'pure': 4, 'effect': 4, 'read': 1, 'write': 2}[access], scope)
        if access == 'effect':
            t._QOL_SIGNATURES[name] = (types, grants[name][3], mode)
        return name
    def visit(x, write=False):
        if isinstance(x, t.Slot):
            axes = tuple(visit(t.Index(t.Slot(i, (0,)))) if isinstance(i, str) and i in CELLS
                         else visit(i) for i in x.indices)
            b = x.bank
            if (b not in CELLS or not csv_ok or b in private or b in sym.macro_names or sym.has_shared(b)
                    or b == 'NO' and write and (src.path, src.digest, op.at.line) != ('ERB/NEWGAME/NEWGAME_MAKE.ERB', '68ba46083babc215f410ead972ca11bb5b19ae7ade70e38584220db0ae5ecc05', 17)
                    or len(axes) != 1 or b in LETTERS and sym.sum_sizes.get(b) != 200):
                return x._replace(indices=axes) if axes != x.indices else x
            kind = 's' if b in ('NAME', 'NICKNAME') else 'i'
            wire = 'w52.' + b
            if write:
                grant('write.' + wire, 'i' + kind, 'v', 3, 'write', 2 if b in CHAR else 4)
            grant(wire, 'i', kind, 1, 'read')
            return (t.SharedTextSlot if kind == 's' else t.Slot)(wire, axes)
        if isinstance(x, (t.Store, t.TextStore)):
            return x._replace(dest=visit(x.dest, True), value=visit(x.value))
        if isinstance(x, BitWrite):
            return x._replace(dest=visit(x.dest, True), bits=tuple(visit(b) for b in x.bits))
        if isinstance(x, t.Counted):
            return t.Counted(visit(x.counter, True), visit(x.start), visit(x.limit), visit(x.step))
        if isinstance(x, t.Builtin):
            n, args = x.name, tuple(visit(a) for a in x.args)
            shape = ''.join('s' if t.is_text(a) else 'i' for a in args)
            if n in READ and shape == READ[n][0]:
                result = READ[n][1]
                n = grant('W52_' + n, shape, result, 1, 'pure')
                if result == 's': t._TEXT_RESULTS |= {n}
            elif n in EFFECT and shape == EFFECT[n][0]:
                _, typ, mode = EFFECT[n]
                n = grant('qol.w52.' + n, shape, typ, mode, 'effect')
            elif n == 'GETVAR' and args == (t.Literal('nChildrenPresent:LOCAL'),):
                from .binary_pack import _ERH, _ERH_HEADERS
                bank = 'erh.nChildrenPresent'
                d = sym.shared_decl('nChildrenPresent')
                if (d and src.path.endswith('/Nitori/M_KOJO_K51_functions.ERB') and op.at.line == 722 and 'NCHILDRENPRESENT' not in private
                        and d == replace(_ERH[bank], source=d.source) and 0 <= d.source < len(inventory.manifest)
                        and (inventory.manifest[d.source].path, inventory.manifest[d.source].digest) == _ERH_HEADERS[bank]):
                    prior = next((y.value.dest for y in target.unit.ops if y.at.line == 717 and isinstance(y.value, t.Store)), None)
                    if prior is not None and not t.is_text(prior):
                        grant(bank, 'i', 'i', 1, 'read')
                        return t.Slot(bank, (t.Index(prior),))
            elif n == 'FINDLASTCHARA' and len(args) == 4:
                first, needle, low, high = args
                if (isinstance(first, t.Slot) and isinstance(needle, t.Slot) and first.bank == needle.bank == 'CFLAG'
                        and len(first.indices) == len(needle.indices) == 2 and type(first.indices[1]) is int
                        and len(needle.indices) == 2 and needle.indices[0] in ('MASTER', t.Index(t.Slot('MASTER',(0,)))) and needle.indices[1] == first.indices[1] and not (private & {'CFLAG', 'MASTER'})):
                    n = grant('W52_FINDLAST_CFLAG', 'iii', 'i', 1, 'pure')
                    args = (first.indices[1], low, high)
            elif n == 'ERDNAME' and len(args) == 3 and isinstance(args[0], t.Slot) and args[0].bank in ('M_SPELL', 'erh.M_SPELL'):
                d = sym.shared_decl('M_SPELL')
                if d and (d.kind, d.size, d.second, d.chara) == ('int', 100, 3, False) and 'M_SPELL' not in private:
                    n = grant('W52_ERD_SPELL', 'ii', 's', 1, 'pure')
                    t._TEXT_RESULTS |= {n}
                    args = args[1:]
            elif n in SQL_NAMES and (row := SQL.get((src.path, op.at.line))) and len(args) >= 2:
                digest, number, sqlshape, typ, db, qhash, method = row
                database = {'data':'QOL_DISH_DB', 'img':'IMG_INDEX_DB', 'portrait':'PORTRAIT_MAP_DB'}[db]
                actual, fragments = [], []
                for part in (args[1].fragments if isinstance(args[1], t.Format) else (args[1].text,) if isinstance(args[1], t.Literal) else ()):
                    if isinstance(part, str): fragments.append(part)
                    else: fragments.append('@'+str(len(actual))); actual.append(part)
                actual.extend(args[2:])
                db_ok = args[0] == t.Literal(database) or (src.path.endswith('/qol_graph_query.ERB')
                        and getattr(args[0], 'bank', '') in ('GRAPH_DB_NAME', 'erh.GRAPH_DB_NAME') and 'GRAPH_DB_NAME' not in private
                        and (d := sym.shared_decl('GRAPH_DB_NAME')) and d.const_strings == (database,))
                if (db_ok and src.digest == digest and SQL_NAMES[n] == method and sha256(''.join(fragments).encode()).hexdigest()[:16] == qhash
                        and ''.join('s' if t.is_text(a) else 'i' for a in actual) == sqlshape):
                    n = grant('qol.w52.sql' + str(number), sqlshape, 'i' if typ == 'r' else typ, 4, 'effect')
                    args = tuple(actual)
            return t.Builtin(n, args)
        if is_dataclass(x):
            updates = {f.name: v for f in fields(x) if f.init and (v := visit(getattr(x, f.name))) != getattr(x, f.name)}
            return replace(x, **updates) if updates else x
        if isinstance(x, tuple):
            y = tuple(visit(a) for a in x)
            if x == y: return x
            if isinstance(x, t.BareActuals): return t.BareActuals(y, x.bare, x.indexed)
            return type(x)(*y) if hasattr(x, '_fields') else type(x)(y)
        return x
    for block, target in targets.items():
        src, original, _ = inventory.units[block-1]
        if src.kind != 'erb' or original.author:
            continue
        private = {v.name.upper() for v in original.private}
        result = []
        for op in target.unit.ops:
            value = visit(op.value)
            result.append(op if value == op.value else op._replace(value=value))
        if any(a is not b for a,b in zip(target.unit.ops, result)): target.unit = replace(target.unit, ops=tuple(result))
    ids = {b.name for b in bindings}
    extra = [grants[n] for n in sorted(grants.keys() - ids)]
    return (*bindings, *(Binding(len(bindings)+i, *g) for i, g in enumerate(extra, 1)))
