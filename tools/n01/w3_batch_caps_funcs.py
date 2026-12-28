"""Wave 52 game-only grants. No change to D1 or public author syntax.

KOJO_MESSAGE:265 -> 实用设置.ERB:667 has an unclosed dynamic author target; no engine-name grant.
"""
from dataclasses import fields, is_dataclass, replace
from hashlib import sha256

# Creator.Method.cs:4039,5029,5212,6575,3492,3568,3587. In particular one-arg
# GETSOUNDORBGMINFO writes five RESULT cells and is NOT the read-only overload.
READ = {'SPRITEPOSX': ('s', 'i'), 'SPRITEPOSY': ('s', 'i'), 'GETSOUNDORBGMINFO': ('ii', 'i'),
        'GETTEXTBOX': ('', 's'), 'MOUSEX': ('', 'i'), 'MOUSEY': ('', 'i'),
        'HTML_STRINGLINES': ('si', 'i'), 'XML_GET': ('ss', 'i')}
# E's ReadGraphics materializes an entry for an unknown ID, even on a query.
EFFECT = {'HTML_POPPRINTINGSTR': ('', 's', 6), 'HTML_SUBSTRING': ('si', 's', 4),
          'GWIDTH': ('i', 'i', 4), 'GHEIGHT': ('i', 'i', 4), 'GGETCOLOR': ('iii', 'i', 4)}
SYNTAX = {k: ((shape,), result, False) for k, (shape, result, *_) in (READ | EFFECT).items()}
SQL_NAMES = {'SQL_EXECUTE_READER':'R', 'SQL_P_EXECUTE_READER':'P', 'SQL_P_EXECUTE_SCALAR_LONG':'I', 'SQL_P_EXECUTE_SCALAR_STRING':'S'}
SYNTAX.update({k: (('ss',) if code == 'R' else tuple('s'*i for i in range(2, 7)), 's' if code == 'S' else 'i', False) for k,code in SQL_NAMES.items()})
SYNTAX.update(GETVAR=(('s',), 'i', False), FINDLASTCHARA=(('iiii',), 'i', False),
              ERDNAME=(('iii',), 's', False))
READER_METHODS = {'next': 'SQL_READER_READ', 'close': 'SQL_READER_CLOSE',
                  'long': 'SQL_READER_GET_LONG', 'text': 'SQL_READER_GET_STRING'}
SYNTAX.update({name: (('ii' if key in ('long', 'text') else 'i',), 's' if key == 'text' else 'i', False)
               for key, name in READER_METHODS.items()})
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

# Pinned v1 source byte ranges, indexed by the audited query number.
_SQL_RANGES = (
    (6571, 6697), (9637, 9756), (795, 902), (3029, 3159), (18819, 18976), (20425, 20583),
    (21637, 21744), (22855, 22968), (41399, 41572), (23093, 23256), (31187, 31331), (32608, 32729),
    (35750, 35861), (1791, 2001), (3559, 3778), (5243, 5416), (6938, 7148), (9164, 9333),
    (10281, 10450), (11089, 11273), (11623, 11708), (9440, 9551), (10843, 10958), (13600, 13714),
    (18058, 18172), (19285, 19400), (20872, 21036), (15526, 15772), (21618, 21808), (2849, 3059),
    (3501, 3715), (2205, 2361), (2751, 2910), (3392, 3527), (5836, 5989), (6555, 6684),
    (7409, 7570), (8463, 8596), (12303, 12475), (13552, 13716), (8160, 8271), (14579, 14708),
)
_SQL_PINS = {'qol.w52.sql' + str(number): (path, digest, line, *_SQL_RANGES[number])
             for (path, line), (digest, number, *_) in SQL.items()}
# A reader belongs to its opening query. Each use carries only that handle,
# never a database name or a column chosen by the package.
_READER_STEPS = {
    0: ((299, 6699, 6730, 'next'), (300, 6732, 6778, 'long', 0), (301, 6780, 6824, 'long', 1),
        (309, 7001, 7026, 'close')),
    2: ((32, 904, 934, 'next'), (33, 936, 978, 'long', 0), (34, 980, 1028, 'text', 1),
        (51, 1465, 1489, 'close')),
    12: ((840, 35863, 35893, 'next'), (846, 36267, 36324, 'long', 0), (849, 36345, 36369, 'close')),
    14: ((94, 3780, 3811, 'next'), (95, 3813, 3862, 'long', 0), (96, 3864, 3924, 'long', 1),
         (97, 3926, 3986, 'long', 2), (99, 3994, 4019, 'close')),
    15: ((147, 5418, 5447, 'next'), (148, 5449, 5475, 'close'), (153, 5515, 5561, 'long', 0),
         (154, 5563, 5611, 'long', 1), (155, 5613, 5638, 'close')),
    16: ((196, 7150, 7181, 'next'), (197, 7183, 7222, 'long', 0),
         (199, 7260, 7311, 'long', 1), (201, 7319, 7344, 'close')),
    17: ((273, 9335, 9366, 'next'), (274, 9368, 9432, 'long', 0), (277, 9448, 9473, 'close')),
    18: ((310, 10452, 10483, 'next'), (311, 10485, 10549, 'long', 0), (314, 10565, 10590, 'close')),
    27: ((303, 15774, 15800, 'next'), (304, 15802, 15862, 'text', 1), (305, 15864, 15921, 'long', 2),
         (306, 15923, 15985, 'text', 3), (307, 15987, 16047, 'text', 4), (308, 16049, 16108, 'long', 5),
         (309, 16110, 16167, 'long', 8), (310, 16169, 16222, 'long', 9), (311, 16224, 16279, 'long', 10),
         (312, 16281, 16336, 'long', 11), (313, 16338, 16396, 'text', 12), (315, 16405, 16428, 'close')),
    33: ((77, 3529, 3560, 'next'), (78, 3562, 3606, 'long', 0), (79, 3608, 3663, 'text', 1),
         (81, 3671, 3696, 'close')),
    34: ((163, 5991, 6022, 'next'), (164, 6024, 6077, 'long', 0), (167, 6103, 6128, 'close')),
    35: ((183, 6686, 6717, 'next'), (184, 6719, 6765, 'long', 0), (185, 6767, 6811, 'long', 1),
         (192, 6961, 6986, 'close')),
    36: ((209, 7572, 7603, 'next'), (210, 7605, 7651, 'long', 0), (211, 7653, 7701, 'text', 1),
         (212, 7703, 7747, 'long', 2), (215, 7808, 7833, 'close')),
    37: ((239, 8598, 8629, 'next'), (240, 8631, 8676, 'long', 0), (253, 9031, 9075, 'long', 1),
         (254, 9077, 9130, 'text', 2), (264, 9326, 9351, 'close')),
}
_READERS = {(*_SQL_PINS[f'qol.w52.sql{number}'][:2], line, start, stop):
            (f'qol.w52.reader{number}.{line}', number, READER_METHODS[action], tuple(column))
            for number, steps in _READER_STEPS.items() for line, start, stop, action, *column in steps}
_SQL_PINS.update({wire: pin for pin, (wire, *_) in _READERS.items()})
NO_PIN = ('ERB/NEWGAME/NEWGAME_MAKE.ERB', '68ba46083babc215f410ead972ca11bb5b19ae7ade70e38584220db0ae5ecc05', 17, 480, 493)


def _descriptor(access, shape, result, mode, scope=1):
    return (access, tuple(2 if c == 's' else 1 for c in shape), {'i': 1, 's': 2, 'v': 0}[result], mode,
            {'pure': 4, 'effect': 4, 'read': 1, 'write': 2}[access], scope)


# Descriptions, not grants. Neither parsing nor linking changes terms' registries.
_BATCH = {
    **{'W52_' + name: _descriptor('pure', shape, result, 1) for name, (shape, result) in READ.items()},
    'W52_FINDLAST_CFLAG': _descriptor('pure', 'iii', 'i', 1),
    'W52_ERD_SPELL': _descriptor('pure', 'ii', 's', 1),
    'W52_ERD_TALENT': _descriptor('pure', 'i', 's', 1),
    'W52_ERD_DLC': _descriptor('pure', 'i', 's', 1),
    **{'qol.w52.' + name: _descriptor('effect', *spec) for name, spec in EFFECT.items()},
    **{'qol.w52.sql' + str(number): _descriptor('effect', shape, 'i' if typ == 'r' else typ, 4)
       for _, number, shape, typ, *_ in SQL.values()},
    **{wire: _descriptor('effect', 'i', SYNTAX[method][1], 4) for wire, _, method, _ in _READERS.values()},
    **{'w52.' + b: _descriptor('read', 'i', 's' if b in ('NAME', 'NICKNAME') else 'i', 1) for b in CELLS},
    **{'write.w52.' + b: _descriptor('write', 'is' if b in ('NAME', 'NICKNAME') else 'ii', 'v', 3,
                                    2 if b in CHAR else 4) for b in CELLS},
}


def __getattr__(name):
    # builtin_rules imports SYNTAX while terms is still loading. The picture
    # module needs both terms and _descriptor, so defer only the two tables.
    if name not in ('BATCH', 'SQL_PINS'):
        raise AttributeError(name)
    from .w3_s16_gfx_expr import DESCRIPTORS, PINS
    global BATCH, SQL_PINS
    BATCH = _BATCH | DESCRIPTORS
    SQL_PINS = _SQL_PINS | PINS
    return BATCH if name == 'BATCH' else SQL_PINS


def link_batch(inventory, targets, bindings):
    """Resolve only witnessed individual native cells and value calls; return exact v1 grants."""
    from . import terms as t
    from .binary_pack import _native_descriptors
    from .compiler import BitWrite
    from .w3_s16_gfx_expr import DESCRIPTORS, gfx_grant
    sym = getattr(inventory, 'symbols', None)
    if not (inventory.linked and sym and sym.native and sym.game and sym.engine_ordered and sym.headers_known
            and sym.macro_names is not None):
        return bindings
    csv_ok = any(s.path == 'CSV/VariableSize.csv' and s.digest == CSV_HASH for s in inventory.manifest)
    existing = {b.name for b in bindings}
    grants = set()
    def grant(name):
        grants.add(name)
        return name
    def visit(x, write=False):
        if isinstance(x, t.Slot):
            axes = tuple(visit(t.Index(t.Slot(i, (0,)))) if isinstance(i, str) and i in CELLS and i not in existing
                         else visit(i) for i in x.indices)
            b = x.bank
            if (b not in CELLS or not csv_ok or b in private or b in sym.macro_names or sym.has_shared(b)
                    or b == 'NO' and write and (src.path, src.digest, op.at.line) != NO_PIN[:3]
                    or ('write.' + b if write else b) in existing
                    or len(axes) != 1 or b in LETTERS and sym.sum_sizes.get(b) != 200):
                return x._replace(indices=axes) if axes != x.indices else x
            kind = 's' if b in ('NAME', 'NICKNAME') else 'i'
            wire = 'w52.' + b
            if write:
                grant('write.' + wire)
            grant(wire)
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
            if n in DESCRIPTORS or n == 'W52_XML_GET':
                spec = DESCRIPTORS.get(n) or _BATCH[n]
                if gfx_grant(n, src, op.at) and spec[1] == tuple(2 if c == 's' else 1 for c in shape):
                    grant(n)
            elif n in READ and shape == READ[n][0]:
                n = grant('W52_' + n)
            elif n in EFFECT and shape == EFFECT[n][0]:
                n = grant('qol.w52.' + n)
            elif n == 'GETVAR' and args == (t.Literal('nChildrenPresent:LOCAL'),):
                from .binary_pack import _ERH, _ERH_HEADERS
                bank = 'erh.nChildrenPresent'
                d = sym.shared_decl('nChildrenPresent')
                if (d and src.path.endswith('/Nitori/M_KOJO_K51_functions.ERB') and op.at.line == 722 and 'NCHILDRENPRESENT' not in private
                        and d == replace(_ERH[bank], source=d.source) and 0 <= d.source < len(inventory.manifest)
                        and (inventory.manifest[d.source].path, inventory.manifest[d.source].digest) == _ERH_HEADERS[bank]):
                    prior = next((y.value.dest for y in target.unit.ops if y.at.line == 717 and isinstance(y.value, t.Store)), None)
                    if prior is not None and not t.is_text(prior):
                        grant(bank)
                        return t.Slot(bank, (t.Index(prior),))
            elif n == 'FINDLASTCHARA' and len(args) == 4:
                first, needle, low, high = args
                if (isinstance(first, t.Slot) and isinstance(needle, t.Slot) and first.bank == needle.bank == 'CFLAG'
                        and len(first.indices) == len(needle.indices) == 2 and type(first.indices[1]) is int
                        and first.indices[0] in (0, 'TARGET', t.Index(t.Slot('TARGET', (0,))))
                        and needle.indices[0] in ('MASTER', t.Index(t.Slot('MASTER',(0,)))) and needle.indices[1] == first.indices[1] and not (private & {'CFLAG', 'MASTER'})):
                    n = grant('W52_FINDLAST_CFLAG')
                    args = (first.indices[1], low, high)
            elif n == 'ERDNAME' and shape == 'sii' and args[0] in (t.Literal('DLC_Toggle'), t.Literal('M_SPELL')):
                from .binary_pack import _ERH, _ERH_HEADERS
                name = args[0].text
                bank = 'erh.' + name
                d = sym.shared_decl(name)
                if (bank in _ERH and d and name.upper() not in private and 0 <= d.source < len(inventory.manifest)
                        and d == replace(_ERH[bank], source=d.source)
                        and (inventory.manifest[d.source].path, inventory.manifest[d.source].digest) == _ERH_HEADERS[bank]):
                    if name == 'M_SPELL' and bank in existing:
                        n, args = grant('W52_ERD_SPELL'), args[1:]
                    elif name == 'DLC_Toggle' and args[2] == 1 and any(
                            s.path == 'CSV/DLC_Toggle@1.csv' and s.digest for s in inventory.manifest):
                        n, args = grant('W52_ERD_DLC'), (args[1],)
            elif n == 'ERDNAME' and len(args) == 3 and isinstance(args[0], t.Slot) and args[0].bank in ('M_SPELL', 'erh.M_SPELL'):
                d = sym.shared_decl('M_SPELL')
                if ('erh.M_SPELL' in existing and d and (d.kind, d.size, d.second, d.chara, d.save) == ('int', 100, 3, False, True)
                        and args[0].indices == (0, 0) and 'M_SPELL' not in private):
                    n = grant('W52_ERD_SPELL')
                    args = args[1:]
            elif n.startswith('SQL_READER_') and (step := _READERS.get((src.path, src.digest, *op.at))):
                wire, number, method, column = step
                if (n == method and number in readers and args == (readers[number], *column)
                        and all(type(a) is int for a in args[1:])):
                    n, args = grant(wire), args[:1]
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
                    n = grant('qol.w52.sql' + str(number))
                    args = tuple(actual)
                    if (typ == 'r' and type(op.value) is t.Store and op.value.value is x and op.value.operator == '='
                            and type(op.value.dest) is t.Slot and (src.path, src.digest, *op.at) == _SQL_PINS[n]):
                        readers[number] = op.value.dest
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
        readers = {}
        result = []
        for op in target.unit.ops:
            value = visit(op.value)
            result.append(op if value == op.value else op._replace(value=value))
        if any(a is not b for a,b in zip(target.unit.ops, result)): target.unit = replace(target.unit, ops=tuple(result))
    return _native_descriptors(existing | grants)[0] if grants - existing else bindings
