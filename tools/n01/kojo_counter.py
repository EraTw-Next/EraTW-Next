"""Private numbered reaction table. Never replace the base counter dispatcher."""
from collections import defaultdict
from dataclasses import replace
import re

from . import kojo_calls, kojo_relations
from .kojo_delta import digest
from .kojo_indices import _read
from .terms import Call, Format, Invalid, Slot, calls

PATH='ERB/ステータス計算関連/COUNTER/COUNTER_MESSAGE.ERB'
DECL=b'#DIM KFR_SUBJECT,6\n'
NUMBER=re.compile(r'kfr_message[0-9]+')


def counter_body(text):
    text=re.sub(r'(?ms)^\[SKIPSTART\].*?^\[SKIPEND\]', '', text)
    text=text.replace('有主语','KFR_SUBJECT').replace('CFLAG:TARGET:肛门开发许可','CFLAG:TARGET:501')
    text=re.sub(r'(?im)^@EVENT_COUNTER_MESSAGE(?=\d+\b)','@KFR_MESSAGE',text)
    # Retry the input only. Repeating the surrounding prints would consume
    # waits twice. A valid answer still executes its original branch once.
    text=re.sub(r'(?m)^[ \t]*\$LOOP\s*INPUT\s*SELECTCASE RESULT\b',
                'DO\nINPUT\nLOOP !GROUPMATCH(RESULT,0,1)\nSELECTCASE RESULT',text)
    return re.sub(r'(?m)^[ \t]*CASEELSE\s*GOTO LOOP\s*ENDSELECT\b','ENDSELECT',text)


def prepare(new, rows, scope, package, project_in, aliases, lexicon):
    from .kojo_finish import fields, project
    from .kojo_finish_a import _block
    raw=_read(new,PATH).decode('utf-8-sig').replace('\r\n','\n')
    header=_read(new,'ERB/DLC/DLC.ERH').decode('utf-8-sig')
    if '#DIM 有主语,6' not in header or '有主语 = 0' not in _block(raw,'EVENT_COUNTER_MESSAGE'):
        raise Invalid('counter-subject')
    text=counter_body(raw)
    view=kojo_relations._extend(scope,fields(0))
    view=replace(view,dialogue_operands=True,methods=view.methods|{'k60_attitude','ass','is_standing_sex'},
                 text_methods=view.text_methods|{'ass'})
    result={}
    def add(path, body):
        src=lexicon.project(project(body).encode())
        unit,=project_in(src,folder=path.rpartition('/')[0],aliases=aliases,symbols=view)
        key=unit.name
        if (not key.startswith('kfr_') or key in result or package.labels[key] or package.declarations[key.upper()]
                or unit.method or not kojo_calls.auxiliary_frame(unit)):
            raise Invalid(f'counter-body:{key}:{unit.issues[:2]}')
        result[key]=(path+'#'+key,src,unit)
    # Use the actual TARGET position and RESULTS suffix, including a possible
    # empty selector. Do not route through the old edition's global labels.
    variants=defaultdict(list)
    for row in rows:
        m=re.fullmatch(r'UNIQUE_COUNTER([1-5])_MESSAGE_K(\d+)(\w*)',row['name'],re.I)
        if not m:continue
        if row['conflict'] or int(m[2])!=row['actor'] or row['kind']!='auxiliary':
            raise Invalid('counter-owner')
        lines=_read(new,row['path']).decode('utf-8-sig').splitlines()[row['line']-1:row['end']]
        if digest(lines)!=row['raw_hash']:raise Invalid('counter-source')
        # A genuinely empty callback in this position has no side effects:
        # the dispatcher's unconditional RETURN 1 overwrites its return.
        if not any(l.partition(';')[0].strip() for l in lines[1:]):continue
        body='\n'.join(lines)+'\n'
        body=re.sub(r'(?ms)^\{[ \t]*\n([ \t]*PRINTFORM[^{}]*?)^\}[ \t]*$',
                    lambda m:''.join(l.strip() for l in m[1].splitlines()),body)
        add(row['path'],'@KFR_'+body[1:])
        variants[m[1]].append((m[2],m[3],row['name']))
    def choose(m):
        return '\n'.join(f'IF TARGET == {pos} && TOUPPER(RESULTS) == "{suffix.upper()}"\nCALL KFR_{label}\nENDIF'
                         for pos,suffix,label in variants[m[1]])
    for name in re.findall(r'(?mi)^@(KFR_MESSAGE\d+|DATUI_MESSAGE|SET_HININ)\b',text):
        body=_block(text,name)
        if not name.startswith('KFR_'):body='@KFR_'+body[1:]
        body=re.sub(r'(?m)^[ \t]*TRYCALLFORM UNIQUE_COUNTER([1-5])_MESSAGE_K\{TARGET\}%RESULTS%[ \t]*$',choose,body)
        if 'CALLFORM' in body:raise Invalid('unresolved-counter-dispatch')
        add(PATH,body)
    return result


def site(op):
    return op.kind=='try-form' and op.value==Format(('KFR_MESSAGE',Slot('TCVAR',('TARGET',20))))


def project_caller(u):
    source=Format(('EVENT_COUNTER_MESSAGE',Slot('TCVAR',('TARGET',20))))
    if not any(o.kind=='try-form' and o.value==source for o in u.ops):return u
    ops=[]
    for op in u.ops:
        if op.kind=='try-form' and op.value==source:
            op=op._replace(value=Format(('KFR_MESSAGE',source.fragments[1])))
        elif op.kind=='call' and type(op.value) is Call and op.value.name in ('datui_message','set_hinin'):
            if op.exact_target:raise Invalid('counter-spelling')
            op=op._replace(value=op.value._replace(name='kfr_'+op.value.name))
        ops.append(op)
    return replace(u,ops=tuple(ops))


def verify(build, selected):
    numbers={k for k in selected if NUMBER.fullmatch(k)}
    if not numbers:return
    seen=False
    for group in build.files.values():
        for u in group:
            if u.name not in selected:continue
            for op in u.ops:
                if site(op):
                    if dict(op.routes or ())!={k:() for k in numbers}:raise Invalid('counter-table')
                    seen=True
    if not seen:raise Invalid('counter-unreachable')
