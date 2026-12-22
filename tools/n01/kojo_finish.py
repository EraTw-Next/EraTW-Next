"""Shared 4.981 event services, compiled once for every author."""
from dataclasses import replace
import re

from . import kojo_calls as kc, kojo_relations as rel, kojo_support
from .compiler import Op
from .kojo_delta import BASE, digest
from .kojo_indices import _original_spans, _read
from .kojo_public_status import DECL as STATUS_DECL
from .kojo_counter import DECL as COUNTER_DECL
from .symbols import Symbols
from .terms import Call, Format, Invalid, Method, Slot, Store, calls

HEADER = 'zz-kojo-delta/v-messages.erh'
DECL = b'#DIM DOUBLE_MESSAGE_BLOCKED, 300\n#DIM nPulledOut\n' + STATUS_DECL + COUNTER_DECL


def fields(index):
    view = Symbols(native=True, engine_ordered=True, macro_names=set())
    view.header(HEADER, DECL, strict=True, source=index)
    layout=[(d.name,d.size,d.save,d.chara) for d in view.shared.values()]
    if (layout!=[('DOUBLE_MESSAGE_BLOCKED',300,False,False), ('nPulledOut',1,False,False),
                 ('KFS_nMilkCount',1,True,False), ('KFS_nMilkHint',1,True,False),
                 ('KFS_Qol_Info_Count_Array',65,True,True), ('KFR_SUBJECT',6,False,False)]
            or any(d.kind!='int' for d in view.shared.values())):
        raise Invalid('message-fields')
    return view.shared


def project(text):
    # These predicates are used only with the active TARGET, including index 0.
    return (text.replace('QOL_TIMESTOP_IS_FROZEN(TARGET)', '(FLAG:70 && !CFLAG:TARGET:時間停止行動)')
                .replace('QOL_TIMESTOP_IS_ACTIVE()', 'FLAG:70')
                .replace('TCVAR:外出し約束', 'TCVAR:外に出すから')
                .replace('TALENT:PLAYER:擅长用针', 'TALENT:PLAYER:擅長用針'))


def services(rows, new, old, scope, project_in, aliases, package, leaves):
    """Actual public procedures only. Keep dependencies on new services indivisible."""
    view = rel._extend(scope, fields(0))
    sources, result = {}, {}
    for row in rows:
        key = row['name'].casefold()
        if (row['kind'] != 'public' or row['status'] != 'changed' or row['conflict']
                or not re.fullmatch(r'mark_message(?:_[aprts])?|palam_message_[acdef]', key)):
            continue
        path = row['path']
        if path not in {(BASE / file).as_posix() for file in (
                'EVENT_MESSAGE.ERB', 'EVENT_MESSAGE_ORGASM.ERB', 'EVENT_MESSAGE_MARK.ERB')}:
            raise Invalid('message-path:' + key)
        if key not in old or key in leaves or package.labels[key] != 1:
            raise Invalid('message-owner:' + key)
        before, prior = old[key]
        if (before, prior.header.line) != (row['old_path'], row['old_line']):
            raise Invalid('message-origin:' + key)
        if path not in sources:
            sources[path] = _read(new, path).decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n')
        lines = sources[path][row['line']-1:row['end']]
        if digest(lines) != row['raw_hash']:
            raise Invalid('message-source:' + key)
        raw = ('\n' * (row['line']-1) + project('\n'.join(lines)) + '\n').encode()
        unit, = project_in(raw, folder=path.rpartition('/')[0], aliases=aliases, symbols=view)
        if (unit.name != key or unit.header.line != row['line'] or unit.method or prior.method
                or unit.params or prior.params or not kc.auxiliary_frame(unit)):
            raise Invalid(f'message-abi:{key}:{unit.issues[:2]}')
        result[key] = path + '#' + key, raw, unit
    return result


def connect(services, edges, known, package, leaves):
    # Existing engine ports don't need to be copied into the author overlay. New
    # message, color and private dependencies do. Validate both before selection.
    for name, (_, _, unit) in services.items():
        for op in unit.ops:
            for edge in calls(op.value):
                kc.checked_edge(op, edge, known.get(edge.name), package)
        edges[name].intersection_update(leaves)


def install(build, sources):
    if HEADER in sources or HEADER <= build.manifest[-1].path:
        raise Invalid('message-header-order')
    scope = rel._extend(build.symbols, fields(len(build.manifest)))
    files = dict(build.files)
    # SHOW_STATUS starts the next command. SOURCE_CHECK ends the current result.
    # Keep the state transient, per position, and separate from the training bit.
    for name, path in [('show_status', 'ERB/ステータス表示関連/INFO.ERB'),
                       ('source_check', 'ERB/ステータス計算関連/SOURCE/SOURCE.ERB')]:
        group = files[path]
        unit, = (u for u in group if u.name == name)
        if name == 'show_status':
            i = 2
            if unit.ops[1].kind != 'call-method' or unit.ops[1].value.name != 'kj98_once':
                raise Invalid('message-reset-order')
            op = Op('clear-array', 'DOUBLE_MESSAGE_BLOCKED', unit.ops[1].at)
        else:
            i, = (i for i, op in enumerate(unit.ops) if op.kind == 'call' and op.value.name == 'favor_calc')
            op = Op('store', Store(Slot('nPulledOut', (0,)), 0), unit.ops[i].at)
        updated = replace(unit, ops=(*unit.ops[:i], op, *unit.ops[i:]))
        files[path] = tuple(updated if u is unit else u for u in group)
    sources[HEADER] = DECL
    return replace(build, files=files, symbols=scope, manifest=(*build.manifest, rel._source(HEADER, DECL)))


def previous_layout(build):
    prior = list(build.symbols.shared.items())
    extra = list(fields(len(build.manifest)-1).items())
    if build.manifest[-1] != rel._source(HEADER, DECL) or prior[-len(extra):] != extra:
        raise Invalid('message-layout')
    return replace(build, manifest=build.manifest[:-1],
                   symbols=replace(build.symbols, shared=dict(prior[:-len(extra)])))


def physical_spans(group, original, projected, mapping):
    """Undo length-only projection shifts before comparing saved call sites."""
    ends, shifts = [], [0]
    offset = 0
    for old, new in zip(original.split(b'\n'), projected.split(b'\n'), strict=True):
        if len(old) != len(new):
            ends.append(offset + len(new.removesuffix(b'\r')))
            shifts.append(shifts[-1] + len(new) - len(old))
        offset += len(new) + 1
    restored = _original_spans(group, ends, shifts) if ends else group
    if not mapping:
        return restored
    # Inlining can move instructions between lines. Use the generating
    # declaration or CALL, not the unrelated line occupying its output slot.
    locations = {}
    offset = 0
    for number, line in enumerate(original.split(b'\n'), 1):
        locations[number] = number, offset, offset + len(line.removesuffix(b'\r'))
        offset += len(line) + 1

    def restore(items):
        return tuple(o._replace(at=type(o.at)(*locations[mapping[o.at.line]]))
                     if o.at.line in mapping else o for o in items)
    return tuple(replace(u, ops=restore(u.ops), private=restore(u.private),
                         prefix_calls=restore(u.prefix_calls), issues=restore(u.issues))
                 if u.header.line in mapping else u for u in restored)


# Reuse existing native implementations by signature. No text substitution in
# literals, no changes to the old event entry points or their dispatch domains.
SHARED_METHODS = frozenset(('lover_count', 'find_lover', 'is_doutei', 'thinks_is_virgin',
                            'is_drunk', 'fish_name', 'moon_watch', 'name_moon', 'is_storm',
                            'kiss_cn', 'randkiss_cn', 'randlips_cn', 'moan_cn', 'percent',
                            'ifrand', 'item_explanation', 'itemname_tr', 'ehou_direction',
                            'parse', 'master_is_virgin', 'exposure_chara_is_shy', 'split_m',
                            'he_she_cn', 'is_erect', 'aegi_f', 'get_talentname',
                            'child_number', '下半身内衣チェック'))


def grant(scope, methods, ports):
    names = {k[4:]:u for k,u in methods.items() if k.startswith('kfa_') and k[4:] in SHARED_METHODS}
    names.update((k,ports[k]) for k in ('is_standing_sex','can_normal_sex','can_standing_sex') if k in ports)
    names = {k:u for k,u in names.items() if u.method and k not in scope.methods
             and k.upper() not in scope.reserved and not scope.has_shared(k)}
    return replace(scope, methods=frozenset(scope.methods) | names.keys(),
                   text_methods=scope.text_methods | {k for k,u in names.items() if u.returns=='str'})


def project_calls(group, aliases, retained, train=False, *, event_modes=()):
    from .terms import Literal

    def redirect(op):
        if (event_modes and op.kind=='call' and type(op.value) is Call and not op.exact_target
                and op.value.name=='kojo_message_send' and op.value.args
                and type(op.value.args[0]) is Literal and op.value.args[0].text in event_modes):
            op=op._replace(value=op.value._replace(name='kfe_send'))
        if (train and op.kind == 'call' and not op.exact_target and op.value == Call('train_message', ())):
            return op._replace(value=Call('kj98_train_message', ()))
        if (train and op.kind=='call' and not op.exact_target and type(op.value) is Call
                and not op.value.args and op.value.name in ('message_equip_com11','message_equip_com12')):
            return op._replace(value=Call('kj98_equip'+op.value.name[-2:], (Slot('TARGET',(0,)),)))
        if (type(op.value) is Call and op.value.name=='auto_aegi' and 'auto_aegi' in aliases
                and (op.kind!='call' or op.value.args not in ((),(None,None,1),(None,None,2),(None,None,3)))):
            return op
        if type(op.value) is Call and op.value.name in aliases and op.kind in ('call','jump') and not op.exact_target:
            op = op._replace(value=op.value._replace(name=aliases[op.value.name]))
        if any(isinstance(c, Method) and c.name in aliases for c in calls(op.value)):
            return op._replace(value=kojo_support._redirect(op.value, aliases))
        return op
    for u in group:
        if u.issues or u.name in retained:
            yield u
            continue
        ops = tuple(map(redirect, u.ops))
        yield u if ops == u.ops else replace(u, ops=ops)


def optional_miss(op, targets):
    # Only this spelling is absent from both release inventories and both
    # public libraries. The real binder/VM preserve the unbound TRY operand.
    return (op.kind == 'trycall' and op.exact_target == 'SET_KOJOCOLOR'
            and op.value == Call('set_kojocolor', (Slot('TARGET',(0,)),))
            and op.value.name not in targets)


def private_rows(rows, package):
    """Collisions with other old editions are not collisions within the release.

    Project only uniquely defined auxiliary labels scoped by their owner. These
    never replace old labels and are not counted as imported events.
    """
    from collections import Counter
    counts=Counter(r['name'].casefold() for r in rows)
    aliases={}
    projected=[]
    for r in rows:
        k=r['name'].casefold()
        private='kfd_'+k
        # A newly added book can use the same helper names as a removed
        # edition. Keep the old body and its callers, give the new book a
        # separate label. A call can cross neither the book nor the resolver.
        collision = (r['status']=='ambiguous' and package.labels[k]>1 and k.startswith('k'+str(r['actor'])+'_')
                     or r['status']=='added' and package.labels[k] and k not in kc.SYSTEM and k not in kc.EVENTS
                     and not kc.SYSTEM_NUMBER.fullmatch(k) and k.upper() not in package.builtins)
        if (r['kind']=='auxiliary' and r['book_type']=='实装候选' and not r['conflict']
                and collision and counts[k]==1 and kc._book(r)
                and not (counts[private] or package.labels[private] or package.declarations[private.upper()])):
            aliases.setdefault(kc._book(r),{})[k]=private
            r=dict(r,name='KFD_'+r['name'],status='added',old_path=None,old_line=None)
        projected.append(r)
    return projected,aliases


def renamed(group,names,retained):
    for u in project_calls(group,names,retained):
        if u.name in names:
            yield replace(u,name=names[u.name],source_name='KFD_'+u.source_name)
        else:
            yield u


def own_frame(u):
    # Fixed arrays in a private helper may be lookup tables or scratch fields.
    # Do not duplicate a cross-call accumulator or externally aliased cell.
    from .compiler import Private, PrivateText
    if u.prefix_calls or not kc.auxiliary_frame(u):return False
    if any('form' in o.kind and ('call' in o.kind or 'try' in o.kind) for o in u.ops):return False
    static=[d for d in u.private if not (d.dynamic or d.const)]
    if not static:return True
    if not all(type(d) in (Private,PrivateText) for d in static):return False
    # The release's page builder rewrites the two dictionary values on every
    # commit. Its location lookup assigns all CASE paths, including defaults.
    # The actual shared diary lives in CSTR and DIARY; never copy either bank.
    names={d.name.upper() for d in static}
    return (names=={'対象MAP','TEMP_NAME'} and u.returns=='str' or
            names=={'日記ID','日時','場所','天気','名前','特記','別記','キー','書き込み値','仮天気'}
            and not u.method and sum(e.name=='dic_set' for o in u.ops for e in calls(o.value))==2)


def explicit_pages(incoming,index,owners,prefixes,resolver,labels,unique,retained):
    """An event-like label with no selector may be a regular called page.

    Never grant an outside dispatch on this basis. Only a same-book direct
    CALL can bring the private body into an existing event bundle.
    """
    from .kojo_slots import event_route
    pages=set()
    for key,caller in incoming.items():
        if key in retained:continue
        row=index[key]
        who=row['actor'],row['author']
        prefix=prefixes.get(resolver.get(who))
        if not isinstance(prefix,str) or not prefix:continue
        for op in caller.ops:
            if op.kind!='call' or type(op.value) is not Call or op.exact_target:continue
            k=op.value.name
            page=index.get(k)
            if (k in incoming and k not in retained and page['kind']=='event'
                    and page['implemented'] and kc._book(page)==kc._book(row)
                    and not event_route(page,owners[who],prefix,labels,unique)
                    and not labels['m_kojo'+prefix+page['key'][6:].casefold()]
                    and not unique['m_kojo'+prefix+page['key'][6:].casefold()]
                    and own_frame(incoming[k])):
                pages.add(k)
    return pages


def localize(rejected, index, incoming, frozen, helpers, declarations, package, unique, retained, pages):
    # A revised helper with old external callers may be used privately by its
    # own incoming book. Never split persistent storage or redirect a dynamic call.
    aliases = {}
    for name in sorted(pages | rejected.keys()):
        item = index.get(name)
        if name not in pages and (not item or rejected[name]!='foreign-caller' or item['status']!='changed' or name in retained):
            continue
        u = incoming[name]
        if not own_frame(u):
            continue
        key = 'kfd_' + name
        if package.labels[key] or unique[key] or package.declarations[key.upper()] or key in incoming:
            continue
        aliases.setdefault(kc._book(item), {})[name] = key
    if not aliases:
        return set()
    moved = {}
    paths = set()
    for k, u in list(incoming.items()):
        owner = kc._book(index[k])
        if owner not in aliases or k in retained:
            continue
        names = aliases[owner]
        v, = project_calls((u,), names, retained)
        if k in names:
            label = names[k]
            v = replace(v, name=label, source_name='KFD_'+v.source_name)
            index[label] = declarations[label] = dict(index[k], name=v.source_name, kind='auxiliary',
                                                      status='added', old_path=None, old_line=None)
            helpers.add(label)
        if v is not u:
            incoming[v.name] = moved[k] = v
            paths.add(index[k]['path'])
    for path in paths:
        raw,group = frozen[path]
        frozen[path] = raw,tuple(moved.get(u.name,u) for u in group)
    for k in pages & moved.keys():
        # The release spelling remains bound to the old edition. Only the
        # exact incoming coordinate can be credited as a private leaf.
        incoming.pop(k)
    return {v for a in aliases.values() for v in a.values()}


def check_private(files, owners, names):
    if not names:
        return
    for group in files.values():
        for u in group:
            for op in u.ops:
                if any(name in names and actions is not None for name, actions in op.routes or ()):
                    raise Invalid('private-dynamic-capture')
                for edge in calls(op.value):
                    if edge.name in names and (not owners.get(u.name) or owners[u.name] != owners.get(edge.name)):
                        raise Invalid('private-caller')


OUTPUT = {'print_str':'kfa_print_str', 'print_strl':'kfa_print_strl',
          'print_strw':'kfa_print_strw', 'chara_text':'kfa_speak',
          'print_special':'kfa_print_special', 'hph_print':'kfa_hph_print',
          'print_dialogue':'kfa_print_dialogue', 'doku_km_renew_target':'kfa_doku_km_renew_target',
          'quake':'kfa_quake', 'tripledot':'kfa_tripledot', 'auto_aegi':'kfa_auto_aegi'}



def default_color(op):
    if op.kind != 'try-form' or not isinstance(op.value, Format):
        return False
    f = op.value.fragments
    return (len(f)==2 and isinstance(f[0], str) and f[0].upper()=='M_KOJO_COLOR_K'
            and f[1] in (Slot('TARGET',(0,)), Slot('NO',('TARGET',))))


def page_guard(call, stale):
    # Only optional lookup may miss. A guard must not reset RESULT or call
    # the old edition on a number with no page in this release.
    if not call.startswith('TRYCALLFORM ') or not stale:
        raise Invalid('page-guard')
    return 'SIF !GROUPMATCH(SELECTCOM,'+','.join(map(str,sorted(stale)))+')\n'+call


def numbered_message(op):
    return op.kind=='try-form' and op.value in (
        Format(('MESSAGE_COM', Slot('SELECTCOM',(0,)))),
        Format(('MESSAGE_SCOM', Slot('TFLAG',(50,)))))


def verify_colors(files, selected):
    from .batch import _try_steps
    from .kojo_dispatch import TRAIN, _forms
    commands = {value:routes for group in files.values() for u in group
                if u.name==TRAIN for value,routes in _forms(u)}
    expected = {u.name:_try_steps((),u.params) for group in files.values() for u in group
                if not u.method and re.fullmatch(r'm_kojo_color_k[0-9]+',u.name)}
    for group in files.values():
        for unit in group:
            if unit.name not in selected:
                continue
            for op in unit.ops:
                if numbered_message(op) and (not op.routes or op.routes!=commands.get(op.value)):
                    raise Invalid('unbound-command-table:'+unit.name)
                if not default_color(op):
                    continue
                if not expected or any(v is None for v in expected.values()) or dict(op.routes or ())!=expected:
                    raise Invalid('incomplete-default-color-routes:'+unit.name)



class Lexicon:
    """Expand release constants in executable fields, never in display strings."""
    def __init__(self, new, old_roles, new_roles, old=None):
        from .kojo_touch import constants
        self.cases = {k:v for k,v in constants(new).items() if k.startswith('POSE_')}
        for path in ('ERB/DIM.ERH', 'ERB/Headers/EQUIPNAME_TAGS.ERH'):
            text = _read(new, path).decode('utf-8-sig')
            for key, quoted in re.findall(r'(?m)^#DIMS CONST ((?:OPR_|EQUIPNAME_)\w+)\s*=\s*("[^";\\\n]+")', text):
                if self.cases.setdefault(key, quoted) != quoted:
                    raise Invalid('ambiguous-constant:' + key)
        self.columns={}
        if old:
            def column(root,path,no):
                return [l.split(',')[1].strip() for l in _read(root,path).decode('utf-8-sig').splitlines()
                        if l.startswith(str(no)+',')]
            # Bind by meaning. v17 uses a different order for the same TCVAR group.
            for bank, file, earlier, current, before, after in (
                    ('TCVAR','TCVAR.csv',407,406,'Ｖ絶頂経験','Ｖ绝顶经验'),
                    ('ITEM','Item.csv',130,130,'兎符「開運大紋」','兔符「开运大纹」')):
                if (column(old,'CSV/'+file,earlier)==[before] and column(new,'CSV/'+file,current)==[after]):
                    for word in (before,after):self.columns[bank+':'+word]=bank+':'+str(earlier)
            # Same location AND same number. No substitution just because a
            # different constant happens to have the same integer value.
            def entries(root):
                raw=_read(root,'ERB/DIM.ERH').decode('utf-8-sig')
                return dict(re.findall(r'(?m)^#DIM CONST (\w+)\s*=\s*(\d+)\b',raw))
            base,rev=entries(old),entries(new)
            places={'命莲寺境内':'命蓮寺境内','古木的大树':'古木的大樹','雾雨魔法店':'霧雨魔法店',
                    '人偶的洋馆':'人偶的洋館','白玉楼庭院':'白玉楼庭','旧地狱街道':'旧地獄街道'}
            self.places={k:rev[k] for k,v in places.items() if k in rev and base.get(v)==rev[k] and k not in base}
        else:
            self.places={}
        aliases = {}
        table = _read(new, 'CSV/_Rename.csv').decode('utf-8-sig')
        for line in table.partition(';素材道具')[0].splitlines():
            fields=line.partition(';')[0].split(',')
            if len(fields)!=2 or not fields[0].strip().isdecimal():
                continue
            name, number = fields[1].strip(), int(fields[0])
            if aliases.setdefault(name, number)!=number:
                aliases[name]=None
        self.names={k:str(v) for k,v in aliases.items() if v in old_roles and old_roles[v]==new_roles.get(v)}

    def project(self, raw):
        if self.columns or self.places:
            def named(m):
                code=m[0].decode()
                # No rewrite inside quoted strings. v17 BIRTH stores father
                # in CFLAG[880 + child slot]. Only a live, guarded slot is read.
                def expr(field):
                    part=field[0]
                    if part.startswith('"'):return part
                    for old,new in self.columns.items():
                        if old in part:part=re.sub(r'(?<![\w:])'+re.escape(old)+r'(?!\w)',new,part)
                    if code.lstrip().startswith('CASE '):
                        part=re.sub(r'(?<![\w:])[一-鿿]+(?!\w)',lambda x:self.places.get(x[0],x[0]),part)
                    if 'CHILD_DADDY:' in part:
                        part=re.sub(r'TALENT:(\d+):育児中 <= 0 \|\| CHILD_DADDY:\1:\(TALENT:\1:育児中\)',
                                    r'!INRANGE(TALENT:\1:154,1,10) || CFLAG:\1:(880 + TALENT:\1:154)',part)
                    return part
                code=re.sub(r'"(?:[^"\\]|\\.)*"|[^"\r\n]+',expr,code)
                return code.encode()
            raw=re.sub(rb'(?im)^[ \t]*(?:IF|ELSEIF|SIF|CASE|SELECTCASE|RETURNF)[ \t]+[^;\r\n]*',named,raw)
        if not any(k in raw for k in (b'[[', b'POSE_', b'OPR_', b'EQUIPNAME_')):
            return raw
        lines=raw.split(b'\n')
        for i, line in enumerate(lines):
            code, sep, comment=line.partition(b';')
            if not any(k in code for k in (b'[[', b'POSE_', b'OPR_', b'EQUIPNAME_')):
                continue
            value=code.decode()
            # The entire RHS is one release-owned text constant. Do not
            # interpolate in a plain display string or evaluate it twice.
            m=re.fullmatch(r'(\s*\w+(?::\w+)*\s*=\s*)%(OPR_\w+)%(\s*)',value)
            if m and m[2] in self.cases and re.fullmatch(r'"\w+"',self.cases[m[2]]):
                value=m[1]+self.cases[m[2]][1:-1]+m[3]
            if b'[[' in code:
                value=re.sub(r'\[\[([^\[\]]+)\]\]',lambda m:self.names.get(m[1],m[0]),value)
            if re.match(r'(?i)^\s*(?:CASE|IF|ELSEIF|SIF|FOR|RETURNF?)\s',value):
                value=re.sub(r'"(?:[^"\\]|\\.)*"|(?<![\w:])(?:POSE_|OPR_|EQUIPNAME_)\w+',
                             lambda m:self.cases.get(m[0],m[0]),value)
            lines[i]=value.encode()+sep+comment
        return b'\n'.join(lines)



_SECONDARY = re.compile(r'(m_kojo\w*?_message_scom_k)(\d+)_(9|10|11|13)(_2)?')


def participant(unit, op):
    """A second participant is picked by runtime position, not by NO:TARGET."""
    if op.kind != 'try-form' or not isinstance(op.value, Format):
        return False
    m = _SECONDARY.fullmatch(unit.name)
    if not m or m[4] or len(unit.ops) < 7 or unit.ops[-3] != op:
        return False
    f = op.value.fragments
    local = Slot('LOCAL',(0,))
    target = Slot('TARGET',(0,))
    saved = Slot('LOCAL',(2,))
    result = Slot('LOCAL',(1,))
    if not (len(f)==3 and isinstance(f[0],str) and f[0].casefold()==m[1]
            and f[1]==target and f[2]=='_'+m[3]+'_2'):
        return False
    choice, keep, backup, select, _, restore, ret = unit.ops[-7:]
    return (choice.kind == 'store' and choice.value.dest == local and isinstance(choice.value.value, Method)
            and choice.value.value.name in ('master_pose',kojo_support._POSE_CALL['master_pose'])
            and keep.kind=='store' and keep.value==Store(result,Slot('RESULT',(0,)))
            and backup.kind=='store' and backup.value==Store(saved,target)
            and select.kind=='store' and select.value==Store(target,local)
            and restore.kind=='store' and restore.value==Store(target,saved)
            and ret.kind=='return' and ret.value==result)


def participant_roots(active, old, previous, resolver, prefixes, has_route, incoming, edges):
    """Only use matching unchanged release callers as preliminary witnesses.

    No label insertion at the caller. Selection below remains conditional on all
    dependencies; the final proof requires its bound, no-argument VM route.
    """
    families = {}
    for r in active:
        key = r['name'].casefold()
        m = _SECONDARY.fullmatch(key)
        if not m or m[4] or r['status']!='same' or r['conflict'] or key not in old or not has_route(key):
            continue
        owner = resolver.get((r['actor'],r['author']))
        path,u = old[key]
        before = previous.get((path,u.header.line))
        if (not owner or not has_route(owner) or not isinstance(prefixes.get(owner),str)
                or m[1] != 'm_kojo'+prefixes[owner]+'_message_scom_k'
                or not before or before['conflict'] or before['raw_hash']!=r['raw_hash']
                or len(u.ops)<7 or not participant(u,u.ops[-3])):
            continue
        families.setdefault((m[1],m[3]),{})[key]=owner
    result={}
    for key,u in incoming.items():
        m = _SECONDARY.fullmatch(key)
        if m and m[4] and key in edges and not u.params and not u.method and kc.auxiliary_frame(u):
            callers=families.get((m[1],m[3]))
            if callers:
                result[key]=callers
    return result


def bound_participants(direct, by_name, sites):
    # A broad pattern isn't evidence: demand the exact bound label in a reachable
    # unmodified caller whose own author selector is present in this dispatcher.
    for leaf, callers in sites.items():
        for caller,selector in callers.items():
            if caller not in direct or selector not in direct:
                continue
            u=by_name[caller]
            op=u.ops[-3]
            if participant(u,op) and (leaf,()) in (op.routes or ()):
                yield leaf
                break



def callback_switch(prefix, names):
    """Keep the fallback; only the shared zero-argument target set is narrowed."""
    if not names or not re.fullmatch(r'\w+_', prefix):
        raise Invalid('unknown-callback-family')
    lines=['SELECTCASE TOUPPER(ARGS)']
    for name in sorted(names):
        if not re.fullmatch(re.escape(prefix)+r'\w*',name,re.I):
            raise Invalid('invalid-callback-name')
        lines.extend(['CASE "'+name[len(prefix):].upper()+'"','CALL '+name])
    return '\n'.join(lines)+'\nCASEELSE\n'


def close_callbacks(incoming, index, frozen, package, unique, scope):
    # In a flat name table the renderer itself matches its own prefix. Native
    # TRY needs uniform arity. Select over actual, same-page no-arg procedures
    # only, retaining the original CATCH body, WAIT, font and redraw restores.
    from .compiler import lower
    from .terms import Literal
    dispatchers={}
    for name,u in incoming.items():
        if index[name]['kind']!='auxiliary' or index[name]['status']!='added' or not u.params:continue
        for i,op in enumerate(u.ops):
            if (op.kind!='try-catch-form' or not isinstance(op.value,Format)
                    or len(op.value.fragments)!=2 or op.value.fragments[1]!=Slot('ARGS',(0,))
                    or not isinstance(op.value.fragments[0],str) or not u.params
                    or u.params[0].dest!=Slot('ARGS',(0,)) or not u.name.startswith(op.value.fragments[0].casefold())
                    or i+3>=len(u.ops) or u.ops[i+1].kind!='catch' or u.ops[i+3].kind!='end-catch'):
                continue
            prefix=op.value.fragments[0]
            if not re.fullmatch(r'\w+_',prefix) or u.ops[i+2].kind!='default-line':continue
            dispatchers[name]=(prefix,i,set())
    if not dispatchers:return
    invalid=set()
    for k,u in incoming.items():
        for op in u.ops:
            c=op.value
            if not isinstance(c,Call) or c.name not in dispatchers:continue
            stem,_,names=dispatchers[c.name]
            if (op.kind!='call' or not c.args or not isinstance(c.args[0],Literal)
                    or kc._book(index[k])!=kc._book(index[c.name])):
                invalid.add(c.name);continue
            key=(stem+c.args[0].text).casefold()
            if not unique[key] and not package.labels[key] and key not in incoming:continue
            target=incoming.get(key)
            if (not target or target.params or target.method or target.issues or not kc.auxiliary_frame(target)
                    or index[key]['path']!=index[c.name]['path'] or unique[key]!=1 or package.labels[key]):
                invalid.add(c.name);continue
            names.add(target.source_name)
    for key,(stem,i,names) in dispatchers.items():
        if key in invalid or not names:continue
        u=incoming[key]
        raw=('@KFD_CHOICES\n'+callback_switch(stem,names)+'RETURN\nENDSELECT\n').encode()
        template,=lower(raw,author=False,aliases={},symbols=scope)
        if template.issues or template.ops[-2].kind!='return' or template.ops[-1].kind!='end-select':
            raise Invalid('callback-template')
        start=tuple(o._replace(at=u.ops[i].at) for o in template.ops[:-2])
        end=template.ops[-1]._replace(at=u.ops[i+3].at)
        revised=replace(u,ops=(*u.ops[:i],*start,u.ops[i+2],end,*u.ops[i+4:]))
        incoming[key]=revised
        path=index[key]['path']
        source,group=frozen[path]
        frozen[path]=source,tuple(revised if x.name==key else x for x in group)
