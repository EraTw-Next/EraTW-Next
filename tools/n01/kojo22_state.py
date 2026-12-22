"""Append-only state for the private dialogue candidate, never the v17 input."""
from dataclasses import replace

from . import kojo_relations as rel, kojo22_f, kojo22_w, kojo22_h, kojo22_v, kojo22_t
from .symbols import Symbols
from .terms import Invalid

HEADER = 'zz-kojo-delta/w-extensions.erh'


def declarations(new):
    base = b''.join(module.decl(new) for module in (kojo22_f, kojo22_w, kojo22_h, kojo22_v, kojo22_t))
    # Instant loads resume before the daily reset. Keep each committed score
    # until InitializeBeforeTrain clears it; TCVAR 308 belongs to ingredients.
    return base + b'#DIM CHARADATA SAVEDATA V22V_LAST_DISH, 1\n'


def fields(raw, source):
    view = Symbols(native=True, engine_ordered=True, macro_names=set())
    view.header(HEADER, raw, strict=True, source=source)
    if (len(view.shared) != len(raw.splitlines()) or not view.headers_known
            or any(not name.startswith('V22') for name in view.shared)):
        raise Invalid('extension-layout')
    return view.shared


def append(build, sources, raw, selected):
    if HEADER in sources or HEADER <= build.manifest[-1].path:
        raise Invalid('extension-header-order')
    scope = rel._extend(build.symbols, fields(raw, len(build.manifest)))
    sources[HEADER] = raw
    build = replace(build, symbols=scope, manifest=(*build.manifest, rel._source(HEADER, raw)))
    for module in (kojo22_f, kojo22_w, kojo22_v, kojo22_t):
        build = module.install(build, selected)
    return build


def previous(build, raw):
    actual = list(build.symbols.shared.items())
    suffix = list(fields(raw, len(build.manifest) - 1).items())
    if (build.manifest[-1] != rel._source(HEADER, raw) or actual[-len(suffix):] != suffix
            or set(dict(actual[:-len(suffix)])) & set(dict(suffix))):
        raise Invalid('extension-header-mismatch')
    return replace(build, manifest=build.manifest[:-1],
                   symbols=replace(build.symbols, shared=dict(actual[:-len(suffix)])))
