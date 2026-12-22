"""Closed 4.981 wardrobe and TASTE_MAP views, only for the local kojo overlay."""
from dataclasses import replace
from hashlib import sha256
import re
from xml.etree import ElementTree

from . import kojo_calls as kc
from .compiler import lower
from .kojo_indices import _read
from .kojo_state import _available
from .kojo_support import _redirect
from .terms import Invalid, TextMethod, calls


CLOTH = 'ERB/衣服/CLOTHES.ERB'
PANTS = 'ERB/衣服/PANTS.ERB'
OBJ = 'ERB/魔改内容/qol/qol_OBJ.ERB'
INIT = 'ERB/魔改内容/qol/qol_db.ERB'
TR = 'ERB/魔改内容/TRANSLATION/OBJ及其他.ERB'
DISH = 'ERB/魔改内容/TRANSLATION/DISH_TASTE.ERB'
XML = 'plugins/tw_taste_chs.xml'
EQUIP = 'CSV/Equip.csv'
FLAGS = 'CSV/CFLAG.csv'
TAGS = 'ERB/Headers/EQUIPNAME_TAGS.ERH'
IDS = 'ERB/Headers/AutoConst_Equip.ERH'
KEYS = 'ERB/Headers/OBJKEY_TAGS.ERH'
GARMENTS = 'ERB/OBJ/CLASS/CLOTHES_METH'
ACTORS = 'ERB/キャラデータ/FUNCTION'
_FILES = {
    CLOTH: 'a608d7130e3819d0d95d0479e1fcc6b1311d0933119e05585ef9977e1dc118f9',
    PANTS: '40034b7da1d7a25c17e29957bcbe94e9083da9ffd3cf19ba2f40afeb3996d29f',
    OBJ: '188c7e1b6c737a41e08ab23cf87668c7b311e7069d10993cb5b7e7685a75a677',
    INIT: '432deae7307d0f8ef1055d010cef3e6bc2cf6a72bf4453dae0d3ccbeeb073e7d',
    TR: 'bed83f5c3ef4c4f53ea6122bfed473c8b963830bf52e0d59f285a51739fc4285',
    DISH: 'ee646898762d5ae9df690e4f074a8a66275b9b02e9ef77aa7ac4605171ca5003',
    XML: '31d53c64b9ffb65a382383f9262aba798bf4daa17f382aed0a88d675992eef54',
    EQUIP: '143e9e6a3f13760256e0bdc106656b1cfcaf3859bfcb26b24bbed05e57009f02',
    FLAGS: '4c614304814abec32f1ef6ed0769ac30f3f5ad1e03db68923ddaceee1c781bd6',
    TAGS: '912f35fbbd582fce364762905aa838e8e4a012c6a321fc752dd7d5797a6e488e',
    IDS: 'bbd6052c4356e703f5ebe29776568bf8ab15b48d3e96c5ead309c4e640428be3',
    KEYS: '40d6cc9f35e0530c09d50862c3812c27e5eacc193e028f620edd2e5de5ae8629',
}
_SETS = {
    GARMENTS: 'b0c5f0418ff5853fdbb02912533b436bdb61fd45ecd91a55ecd23f6a360621d0',
    ACTORS: 'e23cf2b1914e15be827ddbffd94f1ffe15c415bf99ad300012ebdc10a38cfd31',
}
_OLD = {EQUIP: '07a1bccc25c570947db420c118f2102f3737dcc01d3fdd67300a3cc67f518a15',
        FLAGS: '01f59ecb05a22371f6c5297a92de5275382ed38c9bf5abdd7c2a6b8c602c4ac5'}
SHOW = ('SHOW_BOTTOM','SHOW_下半身内衣','SHOW_TOP','SHOW_上半身内衣','SHOW_DRESS')
PUBLIC = (*SHOW, 'PANTSNAME', 'PANTS_DESCRIPTION', 'CLOTHES_TR', 'DISHNAME_TR')
UNIQUE = ('BOTTOM','ADJ','TOP','SWIMMING_CONNECT','SWIMMING_TOP','SWIMMING_BOTTOM','SWIMMING_ADJ')


def sources(new):
    data = {}
    for path, expected in _FILES.items():
        raw = _read(new,path)
        if sha256(raw).hexdigest() != expected:
            raise Invalid('wardrobe-source:'+path)
        data[path] = raw.decode('utf-8-sig').replace('\r\n','\n')
    for folder, expected in _SETS.items():
        blocks = [_read(new,p.relative_to(new).as_posix()) for p in sorted((new/folder).glob('*.ERB'))]
        digest = ''.join(sorted(sha256(b).hexdigest() for b in blocks))
        if sha256(digest.encode()).hexdigest() != expected:
            raise Invalid('wardrobe-functions:'+folder)
        data[folder] = '\n'.join(b.decode('utf-8-sig').replace('\r\n','\n') for b in blocks)
    return data


def block(text, name):
    found = re.findall(r'(?ms)^@'+re.escape(name)+r'\b.*?(?=^@|\Z)',text)
    if len(found)!=1:
        raise Invalid('wardrobe-method:'+name)
    return found[0].rstrip()+'\n'


def _literal(text):
    if re.search(r'["\\;\r\n]',text):
        raise Invalid('wardrobe-literal')
    return '"'+text+'"'


def _table(data):
    # The pinned XML contains only plain k/v elements. XmlDocument drops
    # whitespace-only text. ImportMapXml uses INSERT OR REPLACE, BINARY keys.
    root = ElementTree.fromstring(data[XML])
    table = {}
    for pair in root:
        if pair.tag!='p' or [c.tag for c in pair]!=['k','v'] or any(len(c) for c in pair):
            raise Invalid('wardrobe-xml')
        k,v = (c.text if c.text and c.text.strip(' \t\n\r') else '' for c in pair)
        table[k] = v
    return table


def _select(expr, items):
    return ('SELECTCASE '+expr+'\n'+''.join(f'CASE {k}\nRETURNF {v}\n' for k,v in items)
            +'ENDSELECT\nRETURNF ""\n')


def _translations(data, dish):
    # Unescaped key equality is precisely the original quoted scalar query.
    # No SQL or dynamic regular-expression search runs in the native program.
    yield XML,'M98_TASTE','ARGS',_select('ARGS',((_literal(k),_literal(v)) for k,v in _table(data).items()))
    for path,name in ((TR,'CLOTHES_TR'),(DISH,'DISHNAME_TR')):
        if path==DISH and not dish:
            continue
        body = block(data[path],name).split('#FUNCTIONS\n',1)[1]
        body = re.sub(r'(?m)^#DIMS DYNAMIC SAFE_NAME\n|^SAFE_NAME .*\n','',body)
        body = re.sub(r'(?m)^TR_RESULT .*$',"TR_RESULT '= M98_TASTE(ARGS)",body)
        yield path,'M98_'+name,'ARGS',body


def _orders(data):
    cover = block(data[CLOTH],'COVER_CLOTHES')
    arrays = dict(re.findall(r'(?m)^#DIM CONST (\w+顺序) = (.+)$',cover))
    codes = dict(re.findall(r'(?m)^#DIM CONST (EQUIP_\w+) = (\d+)',data[IDS]))
    for name in SHOW:
        public = block(data[CLOTH],name)
        mode, = re.findall(r'@"(\w+_qol)"',public)
        order = mode.removesuffix('_qol')+'顺序'
        if 'CASE "'+mode+'"\n\tFOR LOCAL, 0, VARSIZE("'+order+'")' not in cover:
            raise Invalid('wardrobe-priority:'+name)
        yield name,tuple(int(codes[k.strip()]) for k in arrays[order].split(','))


def _category(data, slot):
    part, = re.findall(r'(?m)^'+str(slot)+r',([^,;\n]+)',data[EQUIP])
    tag, = re.findall(r'(?m)^#DIMS CONST (EQUIPNAME_\w+) = "'+part+'"',data[TAGS])
    live = block(data[CLOTH],'CLOTHES_PARTS_TO_CATEGORY').split('[SKIPEND]')[1]
    value, = (v for cols,v in re.findall(r'(?m)^CASE (.+)\n\s*RETURNF (.+)$',live)
              if tag in cols.split(', '))
    return part if value=='ARGS' else value.strip('"')


def _arms(text, category, key):
    # Only the requested SELECTCASE field is evaluated. No item predicates,
    # random wardrobe rolls or the character's unrelated 依頼 callbacks run.
    values = {}
    for m in re.finditer(r'(?ms)^@F'+category+r'(\d+)\(ARG, O_DATA\).*?(?=^@|\Z)',text):
        ident = int(m[1])
        if ident in values:
            raise Invalid('wardrobe-object-duplicate')
        arms = re.findall(r'(?m)^\s*CASE OBJKEY_'+key+r'\s*\n(?:[ \t]*;.*\n)*[ \t]*RETURNF ([^;\n]+)',m[0])
        # Actor 47 has a day predicate, but identical fields in the two arms.
        if len(arms)!=len(re.findall(r'(?m)^\s*CASE OBJKEY_'+key+r'\b',m[0])) or len(set(arms))>1:
            raise Invalid('wardrobe-dynamic:'+category+str(ident))
        values[ident] = arms[0].strip() if arms else '""'
    if not values:
        raise Invalid('wardrobe-category:'+category)
    return values


def _personal(data):
    for suffix in UNIQUE:
        name = 'UNIQUE_UNDERWARE_'+suffix
        source = block(data[CLOTH],name)
        key, = set(re.findall(r'OBJKEY_(\w+)',source))
        values = _arms(data[ACTORS],'キャラデータ',key)
        default = re.findall(r'RETURNF ("[^"]*")',source)
        fallback = default[0] if default else '""'
        for k,v in values.items():
            if not re.fullmatch(r'"[^"\\]*"',v):
                raise Invalid('wardrobe-personal:'+key)
        cases = [(i,v) for i,v in sorted(values.items()) if v!='""']
        # Both empty and missing IDs use GETMETHS' default and then the
        # original UNIQUE_UNDERWARE_* fallback, not a generic translation.
        body = _select('ARG',cases).removesuffix('RETURNF ""\n') if cases else ''
        yield ACTORS,'M98_'+suffix,'ARG',body+'RETURNF '+fallback+'\n'


def _wardrobe(data):
    yield from _personal(data)
    orders = dict(_orders(data))
    for slot in sorted(set().union(*orders.values())):
        category = _category(data,slot)
        for key in (('名前','描写') if slot==6 else ('名前',)):
            items = _arms(data[GARMENTS],category,key)
            cases = []
            for ident,value in sorted(items.items()):
                unique = re.fullmatch(r'UNIQUE_UNDERWARE_(\w+)\(ARG\)',value)
                if unique and unique[1] in UNIQUE:
                    value = 'M98_'+unique[1]+'(ARG)'
                elif not re.fullmatch(r'"[^"\\]*"',value):
                    raise Invalid('wardrobe-field:'+category)
                if value!='""':
                    cases.append((ident,value))
            name = 'M98_S'+str(slot) if key=='名前' else 'M98_DESC'
            yield GARMENTS,name,'ARG, ARG:1',_select('ARG:1',cases)
    for name,order in orders.items():
        # Keep both formals even though the unconditional 4.981 QOL return
        # precedes the older TEQUIP logic. Never skip an unknown nonzero ID.
        args = 'ARG' if name=='SHOW_DRESS' else 'ARG, ARG:1'
        body = ''.join(f'SIF EQUIP:ARG:{n}\nRETURNF M98_CLOTHES_TR(M98_S{n}(ARG, EQUIP:ARG:{n}))\n' for n in order)
        yield CLOTH,'M98_'+name,args,body+'RETURNF ""\n'
    check = block(data[CLOTH],'下半身内衣チェック').split('#FUNCTION\n',1)[1]
    for label,n in [('睡眠',313),('下半身内衣确认',664),('睡衣下半身内衣确认',666)]:
        check = check.replace(':'+label,':'+str(n))
    yield CLOTH,'M98_CHECK','C_ID',check+'RETURNF 0\n'
    yield PANTS,'M98_PANTS_DESCRIPTION','ARG, ARG:1','RETURNF M98_DESC(ARG:1, ARG)\n'
    name = 'M98_CLOTHES_TR(M98_S6(ARG:1, ARG))'
    yield PANTS,'M98_PANTSNAME','ARG, ARG:1, ARG:2',(
        'CALLF M98_CHECK(ARG:1)\nIF ARG:2\nRETURNF M98_PANTS_DESCRIPTION(ARG, ARG:1) + '+name+
        '\nELSE\nRETURNF '+name+'\nENDIF\n')


def prepare(old,new,scope,package,unique):
    if (package.opaque or not scope.native or not scope.engine_ordered or scope.kojo_base
            or not scope.headers_known or any(sha256(_read(old,p)).hexdigest()!=h for p,h in _OLD.items())):
        return scope,{},{}
    data = sources(new)
    dish = all((d:=scope.shared_decl(k)) and d.kind=='str' and not d.chara and d.size==1
               for k in ('DISH_NAME','DISH_COMMENT'))
    result = {}
    private = scope
    for path,label,args,body in (*_translations(data,dish),*_wardrobe(data)):
        if not _available(label,scope,package,unique):
            raise Invalid('wardrobe-collision:'+label)
        kind = '#FUNCTION' if label=='M98_CHECK' else '#FUNCTIONS'
        raw = f'@{label}({args})\n{kind}\n#LOCALSIZE 1\n#LOCALSSIZE 1\n{body}'.encode()
        key = label.casefold()
        private = kc.helper_symbols(private,[(key,raw)])
        u, = lower(raw,author=False,aliases={},symbols=private)
        if key not in private.methods or u.name!=key or not u.method or not kc.auxiliary_frame(u):
            raise Invalid(f'wardrobe-body:{label}:{[(e.code,e.at.line) for e in u.issues[:3]]}')
        for op in u.ops:
            for edge in calls(op.value):
                kc.checked_edge(op,edge,result[edge.name][2],package)
        result[key] = path+'#'+label,raw,u
    names = {}
    for name in PUBLIC:
        k = name.casefold()
        if 'm98_'+k not in result or unique.get(k):
            continue
        if package.labels[k]:
            if package.labels[k]!=1 or k not in scope.text_methods:
                continue
        elif not _available(name,scope,package,unique):
            continue
        names[k] = 'm98_'+k
    # Expose only the source signatures to incoming files. Original source
    # labels and unrelated calls remain unchanged in the legacy binder.
    return replace(scope,methods=scope.methods | names.keys(),text_methods=scope.text_methods | names.keys()),result,names


def project(group,names):
    if not names:
        return group
    def redirect(u):
        if u.issues:
            return u
        ops = tuple(o._replace(value=_redirect(o.value,names)) if any(
            isinstance(c,TextMethod) and c.name in names for c in calls(o.value)) else o for o in u.ops)
        return replace(u,ops=ops) if ops!=u.ops else u
    return tuple(map(redirect,group))
