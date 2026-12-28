"""W4/D source admission and sender-frame binding for the frozen 4.981 event ledger.

No standalone event is created. Children, retries, and day callbacks execute the
production bodies with their original frame; a failed body still fails W3.
"""
from __future__ import annotations

from collections import Counter, defaultdict
from dataclasses import dataclass, replace
from hashlib import sha256
from functools import lru_cache
import re

from .batch import _try_steps
from .kojo_relink import Original, SENDER, SENDER_SHA, book
from .kojo_scope import Actor, Route
from .terms import Call, FormCall, Slot, calls


GROUPS = {5, 6, 8, 9, 17, 18, 23, 24, 25, 31, 35, 44, 51}
_FIELDS = ('跳过CSV行', '共因组', '角色', '作者', '入口', '路径相对4.981', '首行', '末行')
_ROWS = 'd3bc126d2a66886ea1b37ad8fa6fdee122552ff278b08fdfa9fdb7f0caf57ff8'
_SOURCES = 'c059c7bff54350baa6988c901496c96c9ed22cbc04456ebdfb237f85be890667'
# KOJO_MESSAGE.ERB original dispatch sites. Unlisted events are private CALL
# destinations (including K70's three distinct current-follower queries).
_SEND = {106: {6}, 194: {40, 41, 42, 43, 44}, 196: {5, 7, 37, 50, 70, 71, 89, 95, 100},
         267: {2, 51, 55, 79, 81, 102, 117}, 710: {115, 116}}
_ARGS = {106: (Slot('ARG', (3,)), Slot('ARG', (4,))),
         196: (Slot('ARG', (3,)), Slot('ARG', (4,))),
         194: (Slot('ARGS', (2,)), Slot('ARG', (3,)), Slot('ARG', (4,))), 267: (), 710: ()}


@dataclass(frozen=True)
class Entry:
    row: int
    group: int
    key: tuple
    digest: str
    site: int
    interval: tuple  # last source line, first byte, exclusive last byte
    buttons: tuple


def _seal(rows):
    return sha256('\n'.join(sorted(rows)).encode()).hexdigest()


def admit(root, events, links):
    """Before adding D6 gaps: admit exact source ownership, not dependency success."""
    rows = [r for r in events if int(r['共因组']) in GROUPS]
    pins = ['|'.join(r[k] for k in _FIELDS) for r in rows]
    if _seal(pins) != _ROWS or any(r['分层'] != 'Tier 1' for r in rows):
        raise ValueError('W4/D ledger drift')
    originals, entries, evidence = {}, {}, []
    for r, pin in zip(rows, pins):
        pos, group, no, author, label, path, first, last = (r[k] for k in _FIELDS)
        n, end, row = int(first), int(last), int(pos)
        if path not in originals:
            originals[path] = Original((root / path).read_bytes())
        raw = originals[path]
        actor = Actor(int(no), author)
        if (book(path)[:2] != (actor.no, actor.author) or raw.heads.get(n) != label.casefold()
                or end > len(raw.lines) or raw.owner(end) != raw.heads[n]):
            raise ValueError(f'W4/D original mismatch: {path}:{n}')
        site = next((s for s, allowed in _SEND.items() if row in allowed), 0)
        entries[path,n] = Entry(row, int(group), Route(actor,label).key, raw.sha, site,
                                (end, raw.offsets[n-1], raw.offsets[end]),
                                _button_sites(raw,n,end) if row in (100,101) else ())
        evidence.append(pin + '|' + raw.sha)
    if (_seal(evidence) != _SOURCES or sha256((root / SENDER).read_bytes()).hexdigest() != SENDER_SHA
            or links.tier_sources.keys() & entries.keys()):
        raise ValueError('W4/D source or ownership drift')
    # EDGE_VERIFY: count a live sender/body/permitted closure only in the linked package.
    # kojo_relink.install keeps these bodies callable, never a naked public
    # root. W1 gaps, parse/compile diagnostics and the callee graph still apply.
    links.tier_sources.update({loc: entry.digest for loc,entry in entries.items()})
    links.tier.update({loc: ('original-sender' if e.site else 'book-call', e.site)
                       for loc,e in entries.items()})
    links.w4_d = entries
    return entries


def execution_gaps(gaps, entries):
    """A W1 overlap or different D6 ticket remains a real exclusion."""
    pending = {}
    for loc,items in gaps.items():
        e = entries.get(loc)
        allowed = (e.interval[0], 'D6:'+str(e.row), 'Tier 1') if e else None
        left = [item for item in items if item != allowed]
        if left:
            pending[loc] = left
    return pending


def inventory(root, build, profile, rows, gaps, events, report, links):
    """Single _full_build seam, before its existing C install and W3 graph pass."""
    from .kojo_candidate import full_inventory
    if build is None:  # The existing measurement-only path acquires no D grants.
        return full_inventory(root,build,profile,rows,gaps,events,report)
    entries = admit(root,events,links)
    pending = execution_gaps(gaps,entries)
    result = full_inventory(root,build,profile,rows,pending,events,report)
    install(result,links)
    gaps.clear()
    gaps.update(pending)
    return result


def install(inventory, links):
    """Add only legal arms to existing finite sender sites. Never truncate an open FORM.

    For local parents and helpers the ordinary book resolver is already exact;
    it retains the original calls (including mixed/event frames, waits, PAID
    and RNG). Cross-book calls below require the original argument operands,
    unique declaration and the exact public sender scope's complete usage.
    """
    if not inventory.linked:
        return
    entries = links.w4_d
    target, names = {}, Counter(u.name for _,u,_ in inventory.units)
    for src,unit,cause in inventory.units:
        loc = src.path,unit.header.line
        if loc not in entries:
            continue
        e = entries[loc]
        if (src.digest != e.digest or unit.source_name.casefold() != e.key[4].casefold()
                or inventory.owners.get(loc) != e.key[1:3]):
            raise ValueError('W4/D compiled identity drift')
        prior = inventory.source_ranges.setdefault(loc, e.interval)
        if prior != e.interval:
            raise ValueError('W4/D original range drift')
        if not cause and not unit.issues and not unit.method and e.site and names[unit.name] == 1:
            target[unit.name] = (e, unit, inventory.scopes[loc])
    if not target:
        return
    public_sites, edges = defaultdict(set), {}
    for i,(src,u,cause) in enumerate(inventory.units):
        if inventory.scopes.get((src.path,u.header.line)) != ('public',0xffffffff):
            continue
        ops = list(u.ops)
        for j,op in enumerate(ops):
            site = src.path,op.at.line
            args = op.value.args if isinstance(op.value,FormCall) else ()
            arms = dict(op.routes or ())
            if (src.path == SENDER and src.digest == SENDER_SHA and u.name == 'kojo_message_send'
                    and not cause and op.at.line in _ARGS and tuple(args) == _ARGS[op.at.line]
                    and op.kind in ('try-form','try-form-args','try-catch-form','try-catch-form-args')
                    and op.routes is not None):
                for name,(entry,child,owner) in target.items():
                    if entry.site != op.at.line:
                        continue
                    steps = _try_steps(args,child.params)
                    if steps is None or name in arms and arms[name] != steps:
                        continue
                    arms.setdefault(name,steps)
                    edges[name] = (site,owner)
                if len(arms) != len(op.routes):
                    ops[j] = op._replace(routes=tuple(arms.items()))
            for name in (arms.keys() | {c.name for c in calls(op.value)}) & target.keys():
                public_sites[name].add(site)
        if tuple(ops) != u.ops:
            inventory.units[i] = src,replace(u,ops=tuple(ops)),cause
    for name,(site,owner) in edges.items():
        if public_sites[name] == {site}:
            k = ('public',0xffffffff),name
            if inventory.shared_edges.setdefault(k,owner) != owner:
                raise ValueError('W4/D competing owner: '+name)


def priority_prelude(scope, priority, specific, command, kind, *, paint=True, template=None):
    """Specialize an ordinary COM/SCOM wrapper after same-book peer resolution.

    Return None on an incompatible checker; that is not the source's 'not
    active' return. The shared prologue samples both bits before drawing and
    restores RESULT for the body. No persistent scratch or save-format change.
    """
    from .compiler import Op
    from .kojo_dispatch import _prologue
    from .terms import Expr, Literal

    if kind not in ('COM','SCOM') or type(command) is not int or command < 0:
        return None
    args = (command,Literal(kind))
    if (priority is None or priority.method or priority.issues or len(priority.params) != 2
            or _try_steps(args,priority.params) != ('pass','pass')
            or specific is not None and (specific.method or specific.issues or specific.params)):
        return None
    ops = list(_prologue(scope, True, paint=paint) if template is None else template)
    pos = next(i for i,o in enumerate(ops) if o.kind=='call' and o.value==Call('kj98_check',()))
    at = ops[pos].at
    # Source 239..246: -1 alone requests fallback, zero is an ACTIVE clear.
    from .terms import Store
    result = Slot('RESULT',(0,))
    fallback = Op('call',Call(specific.name,()),at) if specific else None
    ops[pos:pos+1] = [Op('call',Call(priority.name,args),at),
                      Op('if',Expr('==',(result,-1)),at),Op('store',Store(result,0),at),
                      *([fallback] if fallback else []), Op('end',None,at)]
    return tuple(ops)


def _button_sites(raw, first, last):
    # Use offered choices, not the CASE list (which could include a fallback).
    sites = []
    for n in range(first,last+1):
        m = re.fullmatch(r'BINPUT ([01]),1,0',raw.line(n),re.I)
        if not m:
            continue
        values = []
        for i in range(n-1,first,-1):
            printed = re.match(r'(?:PRINTL\s+|CALL HPH_PRINT,@"?)\[(\d+)\]',raw.line(i),re.I)
            if not printed:
                break
            values.append(int(printed[1]))
        if int(m[1]) not in values or len(values)!=len(set(values)) or raw.line(n+1)!='SELECTCASE RESULT':
            raise ValueError(f'W4/D BINPUT menu changed at {n}')
        sites.append((n,int(m[1]),tuple(reversed(values))))
    return tuple(sites)


_K59 = 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_'
_BUTTON_FILES = {
    _K59+'事件系.ERB': (914, 4555, 'ef0eeb7ec3386787ea3a40a5361e9715ba23877bf4e59d73eee9684f3504c157'),
    _K59+'日常系.ERB': (33, 1763, 'fb5ceca827c09abd9de0e74e42869a7426805bc5b07d7e3bd7fe2a16f77c314e'),
}

_BUTTON_SPANS = {
    _K59 + '日常系.ERB': {(72, 3926, 3941): 0, (458, 26123, 26138): 0, (824, 52266, 52281): 0},
    _K59 + '事件系.ERB': {(974, 52814, 52832): 1, (1158, 67202, 67223): 1,
                        (1324, 79918, 79939): 0, (2030, 126914, 126931): 1,
                        (2595, 170879, 170896): 1, (3030, 208304, 208323): 1, (4075, 284802, 284819): 1},
}


def button_bound(src, op):
    return (src.path in _BUTTON_FILES and src.digest == _BUTTON_FILES[src.path][2]
            and op.kind == 'w4-binput' and op.value[0] == _BUTTON_SPANS.get(src.path, {}).get(op.at))


@lru_cache(maxsize=2)
def _button_file(path, data):
    n,end,digest = _BUTTON_FILES[path]
    raw = Original(data)
    if raw.sha != digest:
        return {}
    return {line:(default,values) for line,default,values in _button_sites(raw,n,end)}


def button_op(path, data, at):
    """Compiler statement hook. An unknown spelling/edition remains unsupported."""
    from .compiler import Op
    if path in _BUTTON_FILES and (menu := _button_file(path,data).get(at.line)) is not None:
        return Op('w4-binput',menu,at)


def button_node(op, wait_id, accepted, retry):
    """One ordinary v1 choice wait, retrying the wait itself rather than its preamble."""
    from .kojo_core import Interact, Option, Segment, lower_expr
    if op.kind!='w4-binput':
        raise ValueError('not an admitted W4 button wait')
    default, values = op.value
    if (type(default) is not int or default not in values or len(set(values)) != len(values)
            or any(type(value) is not int or not 0 <= value < 0x40000000 for value in values)):
        raise ValueError('invalid W4 button values')
    # PRINTL and HPH_PRINT have already rendered the verbatim option captions
    # and effects. These are their hotkeys, not a second play of the dialogue.
    # EDGE_VERIFY: rebind the actual foreground WaitKey on cold load; do not consume history.
    choices = tuple(Option(0x40000000+value,lower_expr(value),(Segment(1,str(value)),),accepted)
                    for value in values)
    return Interact(wait_id,2,0,(),lower_expr(None),lower_expr(default),choices,accepted,retry,None,None)
