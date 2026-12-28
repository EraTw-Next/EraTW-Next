"""4.981 picture cache and K9's two real image-layout aliases. No production hook on import."""
from functools import lru_cache
from hashlib import sha256
from .terms import Builtin, Expr, Format, SharedTextSlot, Slot, Store, TextStore
from .w3_batch_caps_funcs import _descriptor

FOLDER = 'ERB/ステータス表示関連/'
PICTURE = FOLDER + 'グラフィック特殊効果.ERB'
PICTURE_SHA = 'abc81cce942113f249ed3f7ecfecc21bd726d2f549bb2d5acb4413923bb17e8b'
K9 = 'ERB/口上・メッセージ関連/個人口上/009 Yumemi [夢美]/夢美/Lib/M_KOJO_K9_関数ライブラリ.ERB'
K9_SHA = 'b57dac5875b15a542f1c4f4e4c235909710fcfab9fe0096817bf7477a2587b41'
LAYOUT = FOLDER + 'キャラ描画共通.ERH'
LAYOUT_SHA = '79be5248d29fc569b159ce25d6355dfd1b7989364f6c9e2d3d8821354309261e'
ALIASES = {'デフォルトキャラ画像横幅': '默认角色画像横幅', 'キャラ画像表示サイズ比': '角色画像表示尺寸比'}
SITES = {136: (4694,4727,'si'), 145: (5066,5099,'si'), 164: (5811,5961,'ss'), 165: (5963,6070,'ss'),
         203: (7557,7626,'s'), 209: (7762,7821,'s'), 213: (7963,8012,'s')}
FIRST = 'W52_GFX_FIRST'
WIRES = {row: 'qol.w52.gfx' + str(row) for row in SITES}
PINS = {wire: (PICTURE, PICTURE_SHA, row, *SITES[row][:2]) for row,wire in WIRES.items()}
DESCRIPTORS = {FIRST: _descriptor('pure','sss','s',1),
               **{wire: _descriptor('effect', SITES[row][2], 'i', 6) for row,wire in WIRES.items()}}

@lru_cache(maxsize=3)
def _digest(raw):
    return sha256(raw).hexdigest()

def k9_layout_line(path, raw, row, line, symbols, header, *, author=False):
    """GET_BASE_RESOURCE:695 -> IMAGE_CHARA_OVERRIDE -> image sender -> K9:1524.
    Keep every candidate, real callback, saved width and restoration; grant no author bank.
    Pass the loaded LAYOUT header, not a file found by basename.
    """
    if (author or path != K9 or row not in (1518,1519,1524,1526,1568,1587,1596,1597)
            or not (symbols.native and symbols.game and symbols.engine_ordered and symbols.headers_known)
            or not header or _digest(header) != LAYOUT_SHA or _digest(raw) != K9_SHA):
        return line
    if line.strip() != raw.splitlines()[row - 1].decode('utf8').strip():
        return line
    from .binary_pack import _ERH
    from dataclasses import replace
    for alias, bank in ALIASES.items():
        if alias not in line:
            continue
        decl = symbols.shared_decl(bank)
        if (alias not in (symbols.macro_names or ()) or alias in symbols.private or alias in symbols.private_text
                or alias.casefold() in symbols.methods or not decl or decl != replace(_ERH['erh.' + bank], source=decl.source)):
            return line
        return line.replace(alias, bank)
    return line

def picture_ops(path, raw, name, at, symbols, *, author=False):
    """Return existing IR operations; at :113 caller opens its normal IF block."""
    from .compiler import Op
    row = at.line
    if (author or path != PICTURE or name != 'PICTURE_EFFECT' or row not in (*SITES,113,185)
            or not (symbols.native and symbols.game and symbols.engine_ordered and symbols.headers_known)
            or _digest(raw) != PICTURE_SHA):
        return ()
    span = SITES[row][:2] if row in SITES else (3790,3864) if row == 113 else (6932,7008)
    if (at.start, at.stop) != span or symbols.macro_names is None:
        return ()
    if any(k in symbols.macro_names or symbols.private.get(k) != 1 for k in
           ('L_SPRNAME','L_XPATH','L_GID','L_NEWSPR','ARG_SPR','ARG_EFFECT')):
        return ()
    xml = symbols.shared_decl('XML_GLIST')
    if not xml or (xml.kind, xml.size, xml.chara, xml.second, xml.save) != ('str',1,False,None,False):
        return ()
    names = ('GLIST_ROOT','GLIST_ELEM','GLIST_ORI','GLIST_EFFNAME','GLIST_G')
    defs = [symbols.shared_decl(k) for k in names]
    if not all(d and d.const_strings and len(d.const_strings) == d.size == 1 for d in defs):
        return ()
    root, elem, ori, eff, gid = (d.const_strings[0] for d in defs)
    def text(name):
        return SharedTextSlot(name, (0,))
    def fmt(*parts):
        return Format(parts)
    cache, dst, pathpart = text('XML_GLIST'), text('L_SPRNAME'), text('L_XPATH')
    base = '/' + root
    if row in (113,185):
        xp = fmt(base + '/', pathpart, ('/' + gid if row == 185 else '') + '/text()')
        count = Builtin('W52_XML_GET', (cache,xp))
        # E writes only the first matching node into the size-one private string.
        get = Op('string-store', TextStore(dst, Builtin(FIRST, (cache,xp,dst))), at)
        if row == 113:
            return get, Op('if', Expr('==', (count,0)), at)
        return get, Op('store', Store(Slot('RESULT',(0,)), count), at)
    if row in (136,145):
        args = (text('L_NEWSPR'), Slot('L_GID',(0,)))
    elif row == 164:
        args = (fmt(base), fmt('<' + elem + ' ' + ori + "='", text('ARG_SPR'), "' " + eff + "='",
                               text('ARG_EFFECT'), "'>", text('L_NEWSPR'), '</' + elem + '>'))
    elif row == 165:
        args = (fmt(base + '/' + elem + '[last()]'), fmt('<' + gid + '>', Slot('L_GID',(0,)), '</' + gid + '>'))
    else:
        suffix = '/' + gid + '/text()' if row == 203 else '/text()' if row == 209 else ''
        args = (fmt(base + '/*[1]' + suffix),)
    return (Op('store', Store(Slot('RESULT',(0,)), Builtin(WIRES[row],args)), at),)

def gfx_grant(name, source, at):
    """Select canonical grants only at their original IR use; queried XML never supplies a name."""
    if (source.path,source.digest) != (PICTURE,PICTURE_SHA):
        return False
    if name in (FIRST,'W52_XML_GET'):
        return tuple(at) in ((113,3790,3864),(185,6932,7008))
    return name in PINS and PINS[name][2:] == tuple(at)
