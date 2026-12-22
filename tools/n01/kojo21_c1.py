"""C1: bind the 4.981 precheck only; the compositor and SPTALK stay mandatory."""
from . import kojo_calls as kc
from .kojo_finish_a import _block
from .kojo_indices import _read
from .terms import Call, _index_shadowed


_PATH = 'ERB/キャラデータ/Chara_data_30_映姫.ERB'
_PRE = 'IMAGE_EX_I30_PREリソースチェック'
_KEY = 'v21c1_pre'
_SITE = 'TRYCALLFORM ' + _PRE + '(30, "顔絵", "服", "自慰")'


def prepare(new, scope, package, project_in, aliases):
    # Never substitute a static sprite for a missing compositor. The port's
    # ordinary CALL participates in the same dependency checks as other ports.
    if (package.opaque or not scope.native or not scope.engine_ordered or scope.kojo_base
            or not scope.headers_known or package.labels[_KEY] or package.declarations[_KEY.upper()]
            or _index_shadowed(_KEY.upper(), scope) or package.labels['compose_sprite_30'] != 1):
        return {}
    text = _read(new, _PATH).decode('utf-8-sig').replace('\r\n', '\n')
    body = _block(text, _PRE)
    if not body.startswith('@' + _PRE + '('):
        return {}
    raw = (body.replace('@' + _PRE, '@' + _KEY.upper(), 1) + 'RETURN\n').encode()
    units = project_in(raw, folder=_PATH.rpartition('/')[0], aliases=dict(aliases), symbols=scope)
    if len(units) != 1:
        return {}
    unit, = units
    if (unit.name != _KEY or unit.method or unit.prefix_calls or len(unit.params) != 7
            or not kc.auxiliary_frame(unit) or not any(op.kind == 'call' and
                op.value == Call('compose_sprite_30', ()) for op in unit.ops)):
        return {}
    return {_KEY: (_PATH + '#' + _KEY, raw, unit)}


def project(raw, requests, held, ports):
    if _KEY not in ports or 'k30_sptalk' in held:
        return raw
    for row in requests:
        if (row['name'].casefold() != 'k30_sptalk' or row['actor'] != 30
                or row['author'] != '映姫様' or row['conflict']):
            continue
        lines = raw.split(b'\n')
        for i in range(row['line'], min(row['end'], len(lines))):
            if lines[i].strip() == _SITE.encode():
                # The literal TRY has a real target in this release. Keep its
                # argument list, implicit defaults and return boundary intact.
                lines[i] = lines[i].replace(_PRE.encode(), _KEY.upper().encode(), 1)
                return b'\n'.join(lines)
    return raw
