"""Read-only 4.981 food and gift predicates on the receipt's live ERB cells."""
from hashlib import sha256
import re

from . import kojo_phrase
from .kojo_indices import _read, _original_spans
from .symbols import canonical_key
from .terms import _index_shadowed

_AUTO = 'ERB/Headers/AutoConst_DISH.ERH'
_TYPE = 'ERB/Headers/DISHTYPE_TAGS.ERH'
_DATA = 'ERB/コマンド関連/COMF/日常系/DISHDATA.ERB'
_MOON = 'ERB/ステータス表示関連/MOON_WATCH.ERB'
_LEGACY = {'轻食':'軽食', '练习':'練習', '结冰':'氷結', '谜之料理':'謎料理',
           '面类':'麺類', '中华料理':'中華', '蔬菜':'野菜', '艺术的':'芸術的', '朴素的':'質素'}
_MARK = re.compile(rb'DISH_|DISHTYPE_|TASTE_|MOON_')
# Match entire operands. Never run substitution over PRINT text or quoted keys.
_TOKEN = re.compile(r'\bSTRCOUNT\((DISH_TASTE|SENSE|GIFT_NAME|NAME_MAIN|RESULTS|LOCALS),[ \t]*'
                    r'(ESCAPE\()?(?:((?:TASTE|DISHTYPE)_[\w·]+)(\s*\+\s*"/")?|@"\(([\w·%|]+)\)")(?(2)\))\)'
                    r'|@?"(?:[^"\\]|\\.)*"'
                    r'|\b(NAME_MOON\(DAY:3\)\s*(?:==|!=)\s*)(MOON_中秋名月)\b'
                    r'|\b(DISH_TYPE\s*(?:==|!=)\s*)(DISHTYPE_\w+)\b'
                    r'|\b(FLAG:(?:料理|20)\s*(?:==|!=)\s*)(DISH_[^\s,()&|]+)(?=\s|[)&|]|$)')


def tables(old,new,package):
    def checked(root,path,h):
        raw = _read(root,path)
        return raw.decode('utf-8-sig') if sha256(raw).hexdigest()==h else ''
    header = checked(new,_AUTO,'ea8583b1358647a05c849e0271c097dc65fee1c3348ee4b928b581e25ad113f3')
    types = checked(new,_TYPE,'5b2f176e0e1bc1a3cc2d68c29e5ee2f17451e0526f90a0cc92fa056f74a656c9')
    base = checked(old,_DATA,'76e6c9fd8fd074cba0e18eb7af9a2a9e82e05cf955e041fda03c020e3c18b50f')
    # Numeric tests only: same menu selector, not recipe availability or a
    # promise that a newly defined dish can be produced in the old kitchen.
    keys = {k:v for k,v in re.findall(r'(?m)^#DIM CONST (DISH_\S+)\s*=\s*([0-9]+)\b',header)
            if base and not package.labels[k.casefold()] and not package.declarations[canonical_key(k)]}
    tags = kojo_phrase._tags(new,'TASTE',package)
    for k,v in re.findall(r'(?m)^#DIMS CONST (DISHTYPE_\w+) = "(\w+)"',types):
        if not package.labels[k.casefold()] and not package.declarations[canonical_key(k)]:
            tags[k] = v
    # Compare to the old return, including its final space. Do not synthesize
    # a full moon from a date: NAME_MOON still observes visibility and weather.
    prior = checked(old,_MOON,'0f639e6cde8f4955a7ff6fa526f5eda0b4c2e5d04b6f64b76e6ff16be0c070cb')
    now = checked(new,_MOON,'19f64557ee4e00e246ca9cc373d2bc7fa7f469f533966b3aaae3ba7497a0fa6c')
    fest = _read(new,'ERB/Headers/FESTIVAL_TAGS.ERH')
    if (prior and now and sha256(fest).hexdigest()==kojo_phrase._HEADERS['FESTIVAL']
            and not package.labels['moon_中秋名月'] and not package.declarations['MOON_中秋名月']):
        value, = re.findall(r'(?m)^#DIMS CONST MOON_中秋名月 = "([^"]+)"',fest.decode('utf-8-sig'))
        if 'RETURNF "'+value+'"' in now and 'RETURNF "'+value+' "' in prior:
            tags['MOON_中秋名月'] = value+' '
    return keys,tags


def rewrite(raw, registry, symbols):
    if not _MARK.search(raw):
        return raw,[],[0]
    keys,tags = registry
    def get(k,table):
        return table.get(k) if not _index_shadowed(canonical_key(k),symbols) else None
    def pred(m):
        if m[1]:
            parts = []
            for word in ([f'%{m[3]}%'] if m[3] else m[5].split('|')):
                if word.startswith('%') and word.endswith('%'):
                    word = get(word[1:-1],tags)
                    if not word:
                        return m[0]
                    if m[1]=='DISH_TASTE':
                        word = _LEGACY.get(word,word)
                if not re.fullmatch(r'[\w·]+',word):
                    return m[0]
                parts.append(word)
            if m[2] and not m[3]:
                return m[0]
            # These tokens and slash are literal under ESCAPE; preserve the
            # difference between a bare substring and a slash-terminated tag.
            pat = parts[0]+('/' if m[4] else '') if m[3] else '('+'|'.join(parts)+')'
            return f'STRCOUNT({m[1]}, "{pat}")'
        if m[6] or m[8]:
            v = get(m[7] or m[9],tags)
            return (m[6] or m[8])+'"'+_LEGACY.get(v,v)+'"' if v else m[0]
        if m[10]:
            return m[10]+(get(m[11],keys) or m[11])
        return m[0]
    lines = raw.split(b'\n')
    ends,shifts,offset = [],[0],0
    active = False
    for i,line in enumerate(lines):
        code,sep,comment = line.partition(b';')
        head = code.removeprefix(b'\xef\xbb\xbf').lstrip(b' \t')
        if head.startswith(b'@'):
            active = not _MARK.search(head)
        elif head.startswith((b'{',b'[',b';!',b';#')) or head.startswith(b'#') and _MARK.search(head):
            active = False
        elif active and _MARK.search(code):
            text = code.removesuffix(b'\r').decode()
            new = text
            if m := re.fullmatch(r'([ \t]*CASE[ \t]+)([^";]+)',text):
                def case(part):
                    k = part.strip()
                    n = get(k,keys) if k.startswith('DISH_') else None
                    if k.startswith('DISHTYPE_') and (v:=get(k,tags)):
                        n = '"'+_LEGACY.get(v,v)+'"'
                    return part.replace(k,n) if n else part
                new = m[1]+','.join(map(case,m[2].split(',')))
            elif kojo_phrase._CONDITION.fullmatch(text) and '\\' not in text:
                new = _TOKEN.sub(pred,text)
            if new != text:
                lines[i] = new.encode()+(b'\r' if code.endswith(b'\r') else b'')+sep+comment
                delta = len(lines[i])-len(line)
                if delta:
                    ends.append(offset+len(lines[i].removesuffix(b'\r')))
                    shifts.append(shifts[-1]+delta)
        offset += len(lines[i])+1
    return b'\n'.join(lines),ends,shifts


def prepare(old,new,scope,package,project_in):
    col = scope.names.get(('FLAG','料理'))
    if (not scope.native or not scope.engine_ordered or scope.kojo_base or package.opaque
            or not scope.headers_known or scope.macro_names is None or not col or col.number != 20):
        return project_in
    registry = tables(old,new,package)
    def project(raw,*,folder,aliases,symbols):
        data,ends,shifts = rewrite(raw,registry,symbols)
        group = project_in(data,folder=folder,aliases=aliases,symbols=symbols)
        return _original_spans(group,ends,shifts) if ends else group
    return project
