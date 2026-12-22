"""Book-local 4.981 expressions and author services for the finish/C manifest."""
from collections import defaultdict
from copy import copy
import csv
from dataclasses import replace
from hashlib import sha256
from io import StringIO
import json
from pathlib import Path
import re

from . import kojo_calls as kc, kojo_relations as rel, kojo_wardrobe as wardrobe, kojo_support as support
from .compiler import lower
from .kojo_indices import _read
from .symbols import Definition, Symbols
from .terms import Invalid, calls, Format, Slot

HERE = Path('.local/kojo-4981-delta/bulk/finish/C')
HEADER = 'zz-kojo-delta/u-c.erh'
SCRIPT = 'zz-kojo-delta/99992.erb'
CATALOG = 'a83a9ada177727d10ff46ddd43eb4d9d480df02b6690f37cff12ab36b7027927'
QUEUE = '489177759d54735c38eec5041ce822a65e4ea5bc6d5f4aef568702bb2dacd888'


def checked(data, digest, label):
    if sha256(data).hexdigest() != digest:
        raise Invalid('finish-c-source:'+label)
    return data


def book(path):
    return '/'.join(path.split('/')[:5])


def _fields(raw, pos):
    a = Symbols(native=True, engine_ordered=True, macro_names=set())
    a.header(HEADER, raw, strict=True, source=pos)
    if len(a.shared) != len(raw.splitlines()):
        raise Invalid('finish-c-header')
    return a.shared


def _number(token):
    n, _, shift = token.lower().partition('p')
    return int(n) << int(shift or 0)


def _csv(data):
    for i, s in enumerate(data.decode('utf-8-sig').splitlines(),1):
        parts = s.split(',',2)
        if len(parts)>1 and parts[0].strip().isdecimal() and parts[1].strip():
            yield i, int(parts[0]), parts[1].strip()


def _lexicon(files):
    # Only release-owned scalar definitions. Never publish book constants globally.
    ints, texts = defaultdict(dict), defaultdict(dict)
    names = {}
    for path,data in files.items():
        if not path.endswith('.ERH'):
            continue
        folder = book(path) if '/個人口上/' in path else ''
        for i,line in enumerate(data.decode('utf-8-sig').splitlines(),1):
            m = re.fullmatch(r'(?i)\s*#DIM(S?)\s+CONST\s+([\w·～＆（）]+)\s*=\s*("[^";]*"|-?\d+(?:p\d+)?)\s*(?:;.*)?',line)
            if not m:
                continue
            key = m[2]
            if m[1] and m[3].startswith('"'):
                texts[folder][key] = m[3]
            elif not m[1] and not m[3].startswith('"'):
                ints[folder][key] = Definition(path,i,_number(m[3]))
    for bank, cells in {'CFLAG':(13,507,508,509), 'FLAG':(87,), 'TFLAG':(302,), 'TALENT':(221,279), 'ITEM':(403,607,608,612,613,615,626)}.items():
        path='CSV/'+bank+'.csv' if bank!='ITEM' else 'CSV/Item.csv'
        for i,n,label in _csv(files[path]):
            if n in cells:
                names[bank,label] = Definition(path,i,n)
    for i,n,label in _csv(files['CSV/TALENT.als']):
        if n==279:names['TALENT',label]=Definition('CSV/TALENT.als',i,n)
    return ints,texts,names


# These fields have actual assignment sites in the author scripts. No new
# global with a lookalike name is visible to the original v17 binder.
STATE = ('前回指令','鞋内物品名','K69_1_TNAME','K77L_MAKELOVE_JOIN','K23_记忆','准备送的礼物名','膣内物品名','肛内物品名','携带物品名','尿道内物品名','gLineCount','cEvent','GMF_MAP_MODE')


def _state_name(key):
    # cEvent is a single per-character history, shared across all authors.
    return 'KFA_LOG' if key.casefold() == 'cevent' else 'KFC_STATE_' + key


def _header(files):
    result=[]
    for key in STATE:
        rx = re.compile(r'(?im)^(#DIMS?\s+(?:(?:CHARADATA|SAVEDATA)\s+)*)'+re.escape(key)+r'\b([^;\r\n]*)')
        row, = [m for path,data in files.items() if path.endswith('.ERH')
                for m in rx.finditer(data.decode('utf-8-sig'))]
        if key == 'cEvent':
            if set(row[1].upper().split()) != {'#DIMS', 'SAVEDATA', 'CHARADATA'} or row[2].strip():
                raise Invalid('event-state-shape')
            continue
        result.append((row[1]+_state_name(key)+row[2]).strip())
    return ('\n'.join(result)+'\n').encode()


def _translate(files):
    # The plugin imports both static XML maps with binary keys, last row wins.
    # Resolve release item names by *number* (old CSV names differ).
    def table(name):
        return wardrobe._table({wardrobe.XML:files['plugins/tw_'+name+'_chs.xml']})
    csv_map, taste = table('csv'),table('taste')
    lit=wardrobe._literal
    items=dict((n,name) for _,n,name in _csv(files['CSV/Item.csv']))
    cases=[]
    for n,name in sorted(items.items()):
        cases.append(f'CASE {n}')
        if not csv_map.get(name):
            cases.append('PRINTFORML ※未能找到'+name+'翻译，请保存日志报错')
        cases.append('RETURNF '+lit(csv_map.get(name) or name))
    yield 'ITEMNAME_TR', ('@ITEMNAME_TR(ARG)\n#FUNCTIONS\nSELECTCASE ARG\n'+'\n'.join(cases)+
                          '\nENDSELECT\nPRINTFORML ※未能找到翻译，请保存日志报错\nRETURNF ""\n')
    # Preserve mutable STR slots. Escape metacharacters in the ERB string
    # literal, including literal backslashes in monetary amounts.
    def quote(s):
        return '"'+s.replace('\\','\\\\').replace('"','\\"').replace(';','\\;')+'"'
    for k,table_data in [('CSV_MAP',csv_map),('TASTE_MAP',taste)]:
        yield k, '@'+k+'(ARGS)\n#FUNCTIONS\n'+wardrobe._select('ARGS',((quote(a),quote(b)) for a,b in table_data.items()))


def _script(src,files):
    scripts=dict(src)
    scripts.update(_translate(files))
    for name,arg in [('STR_TR','STR:ARG'),('TASTE_TR','ARGS')]:
        body=re.sub(r'(?m)^#DIMS DYNAMIC SAFE_NAME\n|^[ \t]*SAFE_NAME .*\n','',src[name])
        scripts[name]=re.sub(r'(?m)^[ \t]*TR_RESULT .*?FROM (\w+) WHERE.*$',lambda m:"TR_RESULT '= KFC_"+m[1]+'('+arg+')',body)
    # All direct GMF queries in this closure are literals. Use the release
    # selector's bit positions; no folding of the dynamic map condition.
    bits=dict(re.findall(r'CASE "([^"]+)"\s+RETURNF (GETBIT\(GENSOKYO_MAP_FIX, \d+\))', scripts.pop('GMF_GETBIT')))
    for k,v in scripts.items():
        scripts[k]=re.sub(r'GMF_GETBIT\("([^"]+)"\)',lambda m:bits[m[1]],v)
    for name in ('K73_FOODSNAME','K73_NET_TOGETHER'):
        scripts[name]=src[name].partition('[SKIPSTART]')[0]
    # TALENT dynamic index on the two literal selectors used by this book.
    names={key:n for _,n,key in _csv(files['CSV/TALENT.csv'])}
    love=src['K73_BESTIE_LOVE'].split('#FUNCTION',1)[1]
    scripts['K73_BESTIE_LOVE']='@K73_BESTIE_LOVE(ARGS)\n#FUNCTION\nSELECTCASE ARGS\n'+''.join(
        'CASE "'+key+'"\n'+love.replace(':ARGS',':'+str(names[key]))+'\n' for key in ('恋慕','恋人'))+'ENDSELECT\n'

    scripts['IS_HERE']=src['IS_HERE'].replace('FINDELEMENT(ARG, -1)','FINDELEMENT(ARG, -1, 0, 10)')
    scripts['DEL_CEVENT']=src['DEL_CEVENT'].replace('VARSIZE("strTemp")','999')
    # Only literal w calls are eligible for the private forwarding procedure.
    scripts['K82_RENKO']=src['K82_RENKO'].replace(']], ARGS, ARGS:1)',']], ARGS, "w")')
    # Only this caller passes the three-element read-only acquaintance array.
    # Specialize the REF input, keeping the full search and the random draw.
    friends=re.search(r'(?m)^#DIM 知り合い, 3 = .*$',src['K76_FIND_AROUND'])[0]
    scripts['K76_FIND_AROUND']=re.sub(r'(?ms)^RETURNF FIND_AROUND\(知り合い\).*','RETURNF FIND_AROUND()\n',src['K76_FIND_AROUND'])
    scripts['FIND_AROUND']=src['FIND_AROUND'].replace('ACQUAINTANCES, MODE =','MODE =').replace(
        '#DIM REF ACQUAINTANCES',friends.replace('知り合い','ACQUAINTANCES')).replace('FINDELEMENT(ACQUAINTANCES, CHARA)','FINDELEMENT(ACQUAINTANCES, CHARA, 0, 3)')
    scripts['FIND_AROUND']=re.sub(r'(?m)^(\s*)LOCAL:\(VALID_CHARA_COUNT\+\+\) = CHARA',r'\1LOCAL:VALID_CHARA_COUNT = CHARA\n\1VALID_CHARA_COUNT += 1',scripts['FIND_AROUND'])
    scripts['充填率']=src['充填率'].replace(':精液残量',':25').replace(':アナル精液残量',':26')
    scripts['GET_TARGETNUM']=src['GET_TARGETNUM'].replace('FINDELEMENT(TARGET, 0)','FINDELEMENT(TARGET, 0, 0, 300)')
    # Only literal CHECK_CHARA(...,"陥落") calls are redirected to this specialization.
    scripts['CHECK_CHARA']='@CHECK_CHARA(C_ID, TYPE = "存在")\n#FUNCTION\n#DIM C_ID\n#DIMS DYNAMIC TYPE\n'+re.search(r'CASE "陥落"\s*([^\n]+)',src['CHECK_CHARA'])[1]+'\n'
    # SET_UPDATECHECK invoked through ONCE always uses the same CSTR bank.
    scripts['ONCE']=src['ONCE'].partition('RETURNF !SET_UPDATECHECK')[0]+'RETURNF !SET_UPDATECHECK(ARGS, ARG:1, !ARG)\n'
    scripts['SET_UPDATECHECK']='@SET_UPDATECHECK(ARGS,ARG,ARG:1)\n#FUNCTION\n#DIMS DYNAMIC TEMP_VARVALUE\n'+"TEMP_VARVALUE '= CSTR:ARG:1\n"+src['SET_UPDATECHECK'].split('TEMP_VARVALUE \'= GETVARS(TEMP_VAR)\n')[1].replace('SETVAR TEMP_VAR, ',"CSTR:ARG:1 '= ")
    # Resolve GETNUM(TRAINNAME, ...) from the release primary table then ALS.
    train={}
    for path in ('CSV/Train.csv','CSV/Train.als'):
        for _,num,label in _csv(files[path]):train.setdefault(label,num)
    scripts['TNUM']='@TNUM(ARGS)\n#FUNCTION\nSELECTCASE ARGS\n'+''.join('CASE '+wardrobe._literal(k)+'\nRETURNF '+str(v)+'\n' for k,v in train.items())+'ENDSELECT\nPRINTFORML Unrecognized TRAINNAME is being specified for TNUM (%ARGS%)\nRETURNF -1\n'
    for name,body in scripts.items():
        # Make the engine's typed natural return explicit for extracted methods.
        body='\n'.join(line.rstrip() for line in body.splitlines() if line.strip() and not line.lstrip().startswith(';'))+'\n'
        if '#FUNCTION' in body and (not body.splitlines()[-1].startswith('RETURNF ') or body.splitlines()[-2].strip().startswith('SIF ')):
            body += 'RETURNF ""\n' if '#FUNCTIONS' in body else 'RETURNF 0\n'
        yield name,body


class Lane:
    def __init__(self,new,scope,package,unique,retained,aliases):
        catalog=json.loads(checked((HERE/'catalog.json').read_bytes(),CATALOG,'catalog'))
        jobs=checked((HERE/'queue.csv').read_bytes(),QUEUE,'queue').decode('utf-8-sig')
        self.jobs={(r['path'],int(r['line'])):r['主因'] for r in csv.DictReader(StringIO(jobs))}
        self.dynamic={}
        self.families=defaultdict(set)
        self.extra=set(catalog['extra'])-set(retained)
        self.books={book(p) for p,i in self.jobs}
        files={p:checked(_read(new,p),h,p) for p,h in catalog['locks'].items()}
        self.decl=_header(files)
        self.ints,self.texts,self.names=_lexicon(files)
        self.renames={}
        for _,n,alias in _csv(files['CSV/_Rename.csv']):
            if n<=2147483647 and self.renames.setdefault(alias,str(n))!=str(n):
                self.renames[alias]=None
        bodies={}
        for name,(path,h) in catalog['functions'].items():
            text=_read(new,path).decode('utf-8-sig').replace('\r\n','\n')
            hit,=re.findall(r'(?ims)^@'+re.escape(name)+r'\b.*?(?=^@|\Z)',text)
            bodies[name]=checked(hit.encode(),h,name).decode()
        scripts=dict(_script(bodies,files))
        self.labels={k.casefold():'KFC_'+k for k in scripts}
        self.local_owner={k.casefold():book(path) for k,(path,_) in catalog['functions'].items() if '/個人口上/' in path}
        self.functions=re.compile(r'(?i)(?<!@)"(?:[^"\\]|\\.)*"|\b('+'|'.join(map(re.escape,scripts))+r')(?=\s*\()')
        self.procedures=re.compile(r'(?i)^(\s*(?:CALL|TRYCALL|JUMP)\s+)('+'|'.join(re.escape(n) for n,body in scripts.items() if '#FUNCTION' not in body)+r')\b')
        self.state=re.compile(r'(?i)(?<!@)"(?:[^"\\]|\\.)*"|\b('+'|'.join(STATE)+r')\b')
        self.constants={}
        self.raw=''.join(self.adapt(text,'',True) for text in scripts.values()).encode()
        self.blocks=[(m[1].casefold(),m[0].encode()) for m in re.finditer(r'(?ms)^@(\w+).*?(?=^@|\Z)',self.raw.decode())]
        self.signatures=kc.helper_symbols(replace(scope,methods=frozenset(),text_methods=frozenset()),self.blocks)
        view=self.view(support._extend(scope,support._fields(0)),'',())
        group=lower(self.raw,author=False,aliases=aliases,symbols=view)
        self.ports={u.name:u for u in group}
        self.links={u.name:{e.name for op in u.ops for e in calls(op.value)} for u in group}
        if len(self.ports)!=len(scripts) or any(not k.startswith('kfc_') or package.labels[k] or package.declarations[k.upper()] or unique.get(k) for k in self.ports):
            raise Invalid('finish-c-collision')
        issues=[(u.name,e.at.line,e.code,self.raw.decode().splitlines()[e.at.line-1][:88]) for u in group for e in u.issues[:3]]
        if issues:
            raise Invalid('finish-c-body:'+str(issues[:20]))

    def view(self,scope,path,requests):
        b=book(path)
        if path and (b not in self.books or not any((path,r['line']) in self.jobs or r['name'].casefold() in self.extra for r in requests)):
            return scope
        rename=copy(scope.numeric_renames)
        rename.update({k:v for k,v in self.renames.items() if v and k not in rename})
        view=rel._extend(scope,_fields(self.decl+b'#DIMS SAVEDATA CHARADATA KFA_LOG, 1\n',0))
        return replace(view,numeric_renames=rename,names=scope.names|self.names,
                       methods=frozenset(scope.methods)|self.signatures.methods,
                       text_methods=scope.text_methods|self.signatures.text_methods)

    def adapt(self,text,b,library=False):
        if b not in self.constants:
            values={k:str(v.number) for k,v in (self.ints['']|self.ints[b]).items()}
            values.update(self.texts['']|self.texts[b]); self.constants[b]=values
        values=self.constants[b]
        def names(m):
            key=m[0]
            if key.startswith('"'):
                return key
            return values.get(key,key)
        def label(m):
            k=m[1].casefold()
            if not library and self.local_owner.get(k,b)!=b:return m[0]
            if not library and k in ('set_updatecheck','find_around','csv_map','taste_map'):
                return m[0]
            if k=='k73_bestie_love' and not re.match(r'\(\s*"(?:恋人|恋慕)"\s*\)',m.string[m.end():]):return m[0]
            if k=='k82_renko' and not re.search(r',\s*"w"\s*\)\s*(?:;.*)?$',m.string[m.end():]):
                return m[0]
            if k=='check_chara' and not re.match(r'\(\s*\w+\s*,\s*"陥落"\s*\)',m.string[m.end():]):
                return m[0]
            return self.labels[k]
        def line(s):
            start=s.lstrip()
            if not start or start.startswith(';'):return s
            if start.startswith('@'):
                if library:return re.sub(r'^@(\w+)',lambda m:'@'+self.labels[m[1].casefold()],s)
                return s
            if start.startswith('#'):return s
            if library and start.startswith(('CASE "','RETURNF "')) and 'KFC_' not in s:return s
            s=re.sub(r'(?i)^(\s*)CALLFORM\s+(M_KOJO_\w+)\s*$',r'\1CALL \2',s)
            if re.match(r'(?i)^PRINT(?!FORM|V\b|S\b)',start):return s
            # Never rewrite ordinary quoted literals. Form strings are executable.
            def transform(m):
                return m[0] if m[0].startswith('"') else label(m)
            # Inline only delimiter-free text in interpolated release constants.
            if '@"' in s or start.upper().startswith('PRINTFORM'):
                def inline(m):
                    value=values.get(m[1],'')
                    if not re.fullmatch(r'"[\w·～＆（）]+"',value):return m[0]
                    return value[1:-1]
                s=re.sub(r'%(TASTE_\w+|DISHNAME_[\w＆（）]+)%',inline,s)
            s=self.functions.sub(transform,s)
            s=self.procedures.sub(lambda m:m[0] if m[2].casefold()=='k82_renko' or (not library and self.local_owner.get(m[2].casefold(),b)!=b) else m[1]+self.labels[m[2].casefold()],s)
            s=re.sub(r'(?i)^(\s*PRINTFORM)(?=;)',r'\1 ',s)
            if re.match(r'(?i)^PRINT(?!FORM)',start):return s
            if re.match(r'(?i)^PRINTFORM',start):
                if not any(k in start for k in ('%', '{',r'\@')):return s
                if not library:
                    s=re.sub(r'(?<=[%{])('+'|'.join(STATE)+r')(?=[:%}])',lambda m:_state_name(m[1]),s)
                return re.sub(r'(?<=[:(, ])(?:K\d+\w*|OPR_\w+|DISH_\w+|POSE_\w+)\b',names,s)
            s=self.state.sub(lambda m:m[0] if m[0].startswith('"') or m[0].casefold()=='cevent' and not s[m.end():].startswith(':') else _state_name(m[0]),s)
            return re.sub(r'"(?:[^"\\]|\\.)*"|[\w·～＆（）]+',names,s)
        return '\n'.join(map(line,text.split('\n')))

    def project(self,path,raw,requests):
        b=book(path)
        if b not in self.books:return raw
        lines=None
        for r in requests:
            if (path,r['line']) not in self.jobs and r['name'].casefold() not in self.extra:continue
            if lines is None:lines=raw.decode('utf8').split('\n')
            a,z=r['line']-1,r['end']
            data=self.adapt('\n'.join(lines[a:z]),b).split('\n')
            if len(data)!=len(lines[a:z]):raise Invalid('finish-c-span')
            lines[a:z]=data
        return raw if lines is None else '\n'.join(lines).encode()

    def closure(self,roots):
        wanted=set()
        stack=list(set(roots)&self.ports.keys())
        while stack:
            k=stack.pop()
            if k in wanted:continue
            wanted.add(k)
            stack.extend(self.links[k]&self.ports.keys())
        return wanted

    def required(self,deps,known,package):
        external=set()
        for key in self.closure(deps):
            if key in ('kfc_omanekibeya','kfc_get_home_map','kfc_get_current_map','kfc_gmf_large_map_id','kfc_map_search_replacement_2'):
                # Same SAVEDATA slots as the existing map reader.
                external.add(support._NAME_CALLS['chk_datenow'])
            if self.links[key]<=self.ports.keys():continue
            for op in self.ports[key].ops:
                for edge in calls(op.value):
                    if edge.name not in self.ports:
                        kc.checked_edge(op,edge,known.get(edge.name),package)
                        external.add(edge.name)
        return external

    def prepare_routes(self,rows,package):
        # SELECTCOM is not a constant. Retain every matching revised member
        # and reject duplicate, obsolete, foreign or incompatible targets.
        pat=re.compile(r'(m_kojo\w*?_message_com_k\d+_)\d+_1')
        for name in package.labels:
            match=pat.fullmatch(name)
            if match and package.labels[name]:self.families[match[1]].add(name)
        self.rows={}
        for r in rows:
            name=r['name'].casefold()
            match=pat.fullmatch(name)
            if match:
                self.families[match[1]].add(name)
                self.rows[name]=None if name in self.rows else r

    def guard_pages(self,incoming,index,frozen,scope,retained):
        from .kojo_finish import page_guard
        self.excluded={}
        edits=defaultdict(dict)
        for key,unit in incoming.items():
            if key in retained or '_message_scom_k' not in key:continue
            ops=[]
            for op in unit.ops:
                stem=self.page_stem(unit,op)
                if stem and op.kind=='try-form':
                    stale={k for k in self.families[stem] if k not in self.rows}
                    if stale:
                        numbers=[int(k.rsplit('_',2)[1]) for k in stale]
                        call='TRYCALLFORM '+op.value.fragments[0]+'{SELECTCOM}_1'
                        code='@KFD_CHECK\n'+page_guard(call,numbers)+'\nRETURN\n'
                        check,=lower(code.encode(),author=False,aliases={},symbols=scope)
                        if (check.issues or [o.kind for o in check.ops]!=['if','try-form','end','return']
                                or check.ops[1].value!=op.value):
                            raise Invalid('invalid-page-guard')
                        guard=check.ops[0]._replace(at=op.at)
                        end=check.ops[2]._replace(at=op.at)
                        ops.extend((guard,op,end))
                        self.excluded[key,op.at.line]=(stale,guard,end)
                        continue
                ops.append(op)
            if len(ops)!=len(unit.ops):
                revised=replace(unit,ops=tuple(ops))
                incoming[key]=edits[index[key]['path']][key]=revised
        for path,changed in edits.items():
            raw,group=frozen[path]
            frozen[path]=raw,tuple(changed.get(u.name,u) for u in group)

    @staticmethod
    def page_stem(unit,op):
        if (op.kind not in ('try-form','call-form') or not isinstance(op.value,Format)
                or len(op.value.fragments)!=3):return None
        prefix,var,suffix=op.value.fragments
        if not isinstance(prefix,str) or var!=Slot('SELECTCOM',(0,)) or suffix!='_1':return None
        stem=prefix.casefold()
        if (re.fullmatch(r'm_kojo\w*?_message_com_k\d+_',stem)
                and unit.name.startswith(stem.replace('_message_com_', '_message_scom_'))):return stem

    def route(self,r,unit,op,known):
        stem=self.page_stem(unit,op)
        if not r or not stem:return None
        site=unit.name,op.at.line
        all_names=self.families.get(stem,set())
        stale=self.excluded.get(site,(set(),None))[0]
        targets=all_names-stale
        if not targets:return None
        for k in targets:
            row=self.rows.get(k)
            target=known.get(k)
            if (not row or row['conflict'] or kc._book(row)!=kc._book(r) or not target or target.method
                    or target.issues or not target.ops or target.params or target.empty_candidate):return None
        self.dynamic[site]=set(all_names)
        return targets

    def verify_routes(self,build,selected):
        pending={k:v for k,v in self.dynamic.items() if k[0] in selected}
        if not pending:return
        from .batch import _candidates, _template
        from .dispatch import may_name
        from .gates import _fold
        keys={k[0] for k in pending}
        labels = None
        for group in build.files.values():
            for u in group:
                if u.name not in keys:continue
                for i,op in enumerate(u.ops):
                    key=u.name,op.at.line
                    if key in pending and op.kind in ('try-form','call-form'):
                        if key in self.excluded and (not i or i+1>=len(u.ops) or
                                (u.ops[i-1],u.ops[i+1])!=self.excluded[key][1:]):
                            raise Invalid('lost-page-guard:'+u.name)
                        if op.kind == 'call-form':
                            # Mandatory CALLFORM uses the final name index, not TRY routes.
                            if not self.page_stem(u, op):
                                raise Invalid('finish-c-page-shape:'+u.name)
                            if labels is None:
                                labels = sorted((_fold(t.name), t.name) for units in build.files.values() for t in units)
                            form = Format(tuple(_fold(x) if isinstance(x, str) else x for x in op.value.fragments))
                            matches = [n for n in _candidates(_template(form, exact=True), labels)
                                       if may_name(form, _fold(n))]
                            if len({_fold(n) for n in matches}) != len(matches):
                                raise Invalid('finish-c-duplicate-page:'+u.name)
                            actual = set(matches)
                        else:
                            actual = {k for k,a in op.routes or () if a is not None}
                        if actual != pending.pop(key):
                            raise Invalid('finish-c-routes:'+u.name)
        if pending:raise Invalid('finish-c-unbound')

    def install(self,build,sources,package,provenance):
        if SCRIPT in sources or build.manifest[-1].path>=SCRIPT:raise Invalid('finish-c-order')
        # Materialize only the complete reachable private graph. Retain
        # original positions in the combined source used by the binder.
        roots={e.name for path in provenance for u in build.files[path] for op in u.ops for e in calls(op.value)}
        keep=self.closure(roots)
        if not keep:return build
        raw=bytearray(self.raw)
        ports=list(self.ports.values())
        for i,u in enumerate(ports):
            k=u.name
            if k not in keep:
                end=ports[i+1].header.start if i+1<len(ports) else len(raw)
                raw[u.header.start:end]=re.sub(rb'[^\n\r]',b' ',raw[u.header.start:end])
                continue
            package.labels[k]+=1
            if u.method:(package.strings if u.returns=='str' else package.integer).add(k)
        sources[SCRIPT]=bytes(raw)
        provenance[SCRIPT]='4.981 finish/C '+CATALOG
        return replace(build,files={**build.files,SCRIPT:tuple(u for u in ports if u.name in keep)},
                       manifest=(*build.manifest,rel._source(SCRIPT,sources[SCRIPT])),engine_order=(*build.engine_order,SCRIPT))

    def append(self,build,sources):
        if HEADER in sources or build.manifest[-1].path>=HEADER:raise Invalid('finish-c-header-order')
        scope=rel._extend(build.symbols,_fields(self.decl,len(build.manifest)))
        sources[HEADER]=self.decl
        return replace(build,symbols=scope,manifest=(*build.manifest,rel._source(HEADER,self.decl)))

    def verify_layout(self,build):
        pairs=list(_fields(self.decl,len(build.manifest)-1).items())
        actual=list(build.symbols.shared.items())
        if build.manifest[-1]!=rel._source(HEADER,self.decl) or pairs!=actual[-len(pairs):]:
            raise Invalid('finish-c-layout')
        return replace(build,manifest=build.manifest[:-1],symbols=replace(build.symbols,shared=dict(actual[:-len(pairs)])))
