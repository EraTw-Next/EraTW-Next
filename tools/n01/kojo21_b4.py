"""4.981 B4. Only real calls; command registration and final binding stay external."""
from dataclasses import replace
import re
from . import kojo_calls as kc, kojo_dispatch as kd, kojo_slots
from .compiler import Op, Private
from .kojo_delta import digest
from .kojo_indices import _read
from .terms import Call, Format, Invalid, Literal, Method, Slot, calls

PARENTS = [('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_セクハラコマンド.ERB',
  17,
  '84bdd0dbb1ce8a5e73e957d784228170775c08a2148425c67a57bacb9cf1a659'),
 ('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢/M_KOJO_K1_コマンド.ERB',
  11685,
  '643485779fe0baee0c2438bce5b8757dd86f16f063a56f480b9acae68128bd75'),
 ('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢/M_KOJO_K1_コマンド.ERB',
  11768,
  '830d1991af83fc334afbf1b20df9bbca46add66dc31cf5586458a2faeb9281ea'),
 ('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢無個性版【別人修正】/M_KOJO_K1_1_コマンド.ERB',
  12168,
  'dbdbf5e4bf3c72b182447347ec6a103955300ad2b73bc1010a3b4c4d1097f5ea'),
 ('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢無個性版【別人修正】/M_KOJO_K1_1_コマンド.ERB',
  12254,
  '40853d2815b070303c36cf8de9bd9caf9faeb2a2d4ddd952c56af2de9cadc722'),
 ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_性交系コマンド.ERB',
  1435,
  '32a16f8e1ec037dd6c039e0d5ad77ee00a21806466654d22cb7b83cd695f16e1'),
 ('ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/リリーホワイト/M_KOJO_K18_日常系コマンド.erb',
  2596,
  'f21431a0e5cf6a6ea98700b477204a9472661245d8a25532cc93d1895af834bb'),
 ('ERB/口上・メッセージ関連/個人口上/033 Suwako [諏訪子]/諏訪子/M_KOJO_K33_派生コマンド.ERB',
  269,
  'e84b8dbf54597a07e8741936f487ce7571823c5fd4c64227d671158571f0d6a5'),
 ('ERB/口上・メッセージ関連/個人口上/033 Suwako [諏訪子]/諏訪子/M_KOJO_K33_派生コマンド.ERB',
  315,
  'e23e40b2e1097f4c35807c286b99c7b98aff04f6b416d8bdcd04bdf9be13f930'),
 ('ERB/口上・メッセージ関連/個人口上/058 Meiling [美鈴]/新制美鈴口上/M_KOJO_K58_1_日常系コマンド.ERB',
  36679,
  'b2397492205df62ffbab7e874f6274c27ae5fbddf49e988bcc9e116426f95fb0'),
 ('ERB/口上・メッセージ関連/個人口上/065 Momiji [椛]/椛/M_KOJO_K65_派生コマンド.ERB',
  476,
  '1f9299ac4acee7944b9ccc3f1935eb99ba44e6442742408d798b966bcd8bf052'),
 ('ERB/口上・メッセージ関連/個人口上/065 Momiji [椛]/椛/M_KOJO_K65_派生コマンド.ERB',
  920,
  'cc9f67c52cba734bb138f79048d4eeef4460858840b09e02062d8d7732de24e6'),
 ('ERB/口上・メッセージ関連/個人口上/065 Momiji [椛]/椛/M_KOJO_K65_派生コマンド.ERB',
  1340,
  'd3fe753b63be3d2b9f28e1640e55d0f599fad52b471aeb30a4589ed3de9e6366'),
 ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB',
  31,
  '8735d888b49bb96e0057457271827195cd3bf5124fd1367275e4648bf4a385f4'),
 ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB',
  5219,
  'f808f470ba6fd6e9943469288c78fec165c98f70efea22b4879e17404068ac00'),
 ('ERB/口上・メッセージ関連/個人口上/098 Yorihime [依姫]/依姫/M_KOJO_K98_日常系コマンド.ERB',
  3110,
  '10c1c07347d6c34a27989ed8926e46045776c8478d35f9da0231aee527567545'),
 ('ERB/口上・メッセージ関連/個人口上/109 Doremy [ドレミー]/ドレミー/M_KOJO_K109_日常系コマンド.ERB',
  10087,
  '525e6b5a311105562e5a484382f264f2c47560f457b609d9a6e4f91d53a5b962'),
 ('ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_日常系コマンド.ERB',
  1904,
  '67a30e4ebc05c7818d82d965c8d8c0c7714487e49cff5ff0df15ab1730667310'),
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/龍/M_KOJO_K140_セクハラコマンド.ERB',
  157,
  '12a61c5547336bda9469ac280bc2f1237282d57ffe7425e36d0b0542d19d785f'),
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/龍/M_KOJO_K140_セクハラコマンド.ERB',
  237,
  '5d7aff8e68f008f3531dd6f1592dd9603f034e039f24a7a910c3c2e261b178fa'),
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/龍/M_KOJO_K140_セクハラコマンド.ERB',
  390,
  '54f29b5943ac3123d79c69baff547291c357bd78d0086de919ca9fa14c82fbff'),
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/龍/M_KOJO_K140_セクハラコマンド.ERB',
  467,
  '772dbd2214aedf7e8ca38de32d2622c0960dbced26222a7b14e676e8231e5d6b'),
 ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB', 7, '1c22f95501ced8248fcb6c8b639683e65dd253421db8655207445a1b188f2b6d')]
LINKS = {('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/龍/M_KOJO_K140_セクハラコマンド.ERB', 161, '3d9e06df3f044753aafa75464d86a620b125c973cfb6b79e8f131d3804851e05'): ('ERB/口上・メッセージ関連/個人口上/140 '
                                                                                                                                              'Megumu '
                                                                                                                                              '[龍]/龍/M_KOJO_K140_愛撫系コマンド.ERB',
                                                                                                                                              825,
                                                                                                                                              '237f9f4efce0ec186b703d58042b508ae7ed0d117ba1e18eb2997ace04a1b8de'),
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/龍/M_KOJO_K140_セクハラコマンド.ERB', 241, 'fd363ef79b0ce71b35aa37135836da11a6b7f4b193fba3867b75066d19366452'): ('ERB/口上・メッセージ関連/個人口上/140 '
                                                                                                                                              'Megumu '
                                                                                                                                              '[龍]/龍/M_KOJO_K140_愛撫系コマンド.ERB',
                                                                                                                                              350,
                                                                                                                                              '04a8142641203b282646ca551b535eb6912ea96f2b97036fd95aa7a1231b757e'),
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/龍/M_KOJO_K140_セクハラコマンド.ERB', 394, '1c0aad6384540d89c72866c837cd898cb4890cfeeba35aa4471cb665c88984d9'): ('ERB/口上・メッセージ関連/個人口上/140 '
                                                                                                                                              'Megumu '
                                                                                                                                              '[龍]/龍/M_KOJO_K140_愛撫系コマンド.ERB',
                                                                                                                                              11,
                                                                                                                                              'd2404e0bc4814bae537197cd31b8f4da0be239ce57aa85ab4a72cbf6b14eab4c'),
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/龍/M_KOJO_K140_セクハラコマンド.ERB', 471, '9a5bd316eeac81a4d005ebd5a08c11276b240886994d4f34035012ab473890c8'): ('ERB/口上・メッセージ関連/個人口上/140 '
                                                                                                                                              'Megumu '
                                                                                                                                              '[龍]/龍/M_KOJO_K140_愛撫系コマンド.ERB',
                                                                                                                                              205,
                                                                                                                                              '726f40cdace0f46a99451461f053ef8e0aef35076094ee13b8f47be2741dec8b')}
FRAMES = [('ERB/口上・メッセージ関連/個人口上/058 Meiling [美鈴]/新制美鈴口上/M_KOJO_K58_1_日常系コマンド.ERB',
  36684,
  '0d1b776467d338235361ab04ddaa070de7890535e4775d066138ec52aee0b268'),
 ('ERB/口上・メッセージ関連/個人口上/098 Yorihime [依姫]/依姫/M_KOJO_K98_日常系コマンド.ERB',
  3114,
  '6afc7b0d97fa7fb0cb89b35089251788c8c102cbed79c0d6a9781a864a164e88'),
 ('ERB/口上・メッセージ関連/個人口上/109 Doremy [ドレミー]/ドレミー/M_KOJO_K109_日常系コマンド.ERB',
  10091,
  '78749728776c5f46cabe9cc805d15904b62beeb9bcd32e775fc002e5976e5d30')]
ASSISTANTS = {('ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_派生コマンド.ERB', 1967, '68b37528a6e37ccc6f65600ac7f8451b584502779d7150a370d1a13c64407889'): 16,
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_派生コマンド.ERB', 1068, '1889b91411db638119a0c43d8c1bc317bd68e11eb4c6e523e703436243f2ab84'): 9,
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_派生コマンド.ERB', 1119, 'ab3fdce8fe825725429d4affa18ef6bd20f51c591c4bd5c41353fe3908b383bd'): 10,
 ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_派生コマンド.ERB', 1169, '9b547bc93d9e467871f44add70175a6706a83d59268a25e87d70091796738fd8'): 11}
COLORS = {('ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_日常系コマンド.ERB', 669, 'd763be1a927eed5952e485c410af8f4d08bc394b13cb842d66b8a2eb6a485b0d'): {1441: ('m_kojo_color_k18',
                                                                                                                                                                    ('ERB/口上・メッセージ関連/個人口上/018 '
                                                                                                                                                                     'Lily '
                                                                                                                                                                     'W '
                                                                                                                                                                     '[リリーＷ]/リリーホワイト/M_KOJO_K18_イベント.erb',
                                                                                                                                                                     71,
                                                                                                                                                                     'b877c4ec7e59d8aae47987ae55d9d24c8d693fb7dc1d34e7d97d1500a24f1e71')),
                                                                                                                                                             1447: ('m_kojo_color_k18',
                                                                                                                                                                    ('ERB/口上・メッセージ関連/個人口上/018 '
                                                                                                                                                                     'Lily '
                                                                                                                                                                     'W '
                                                                                                                                                                     '[リリーＷ]/リリーホワイト/M_KOJO_K18_イベント.erb',
                                                                                                                                                                     71,
                                                                                                                                                                     'b877c4ec7e59d8aae47987ae55d9d24c8d693fb7dc1d34e7d97d1500a24f1e71'))},
 ('ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_日常系コマンド.ERB', 1953, 'be5adee82d9026212bda8866f1c55a8585b1a7fa6949fd106022ce7ef8f533c7'): {2543: ('m_kojo_color_k5',
                                                                                                                                                                     ('ERB/口上・メッセージ関連/個人口上/005 '
                                                                                                                                                                      'Sunny '
                                                                                                                                                                      '[サニー]/サニーミルク/M_KOJO_K5_イベント.ERB',
                                                                                                                                                                      66,
                                                                                                                                                                      'd2f6058e80cad1bf35a104f12602168e39a87e46e284552f53f06758ec251062')),
                                                                                                                                                              2559: ('m_kojo_color_k6',
                                                                                                                                                                     ('ERB/口上・メッセージ関連/個人口上/006 '
                                                                                                                                                                      'Luna '
                                                                                                                                                                      '[ルナ]/ルナチャイルド/M_KOJO_K6_イベント.erb',
                                                                                                                                                                      66,
                                                                                                                                                                      'ae6424c162dd7d0638913839c2ab77934a5e16e4c031e567a947cbc3908155ec')),
                                                                                                                                                              2575: ('m_kojo_color_k7',
                                                                                                                                                                     ('ERB/口上・メッセージ関連/個人口上/007 '
                                                                                                                                                                      'Star '
                                                                                                                                                                      '[スター]/スターサファイア/M_KOJO_K7_イベント.erb',
                                                                                                                                                                      66,
                                                                                                                                                                      '52709456fb37a1f5b49d82c7b84e21bc42b981d04fa2a8f2d606f2595b5f3c4d')),
                                                                                                                                                              2590: ('m_kojo_color_k14',
                                                                                                                                                                     ('ERB/口上・メッセージ関連/個人口上/014 '
                                                                                                                                                                      'Cirno '
                                                                                                                                                                      '[チルノ]/チルノ\u3000'
                                                                                                                                                                      '大妖精なりきり対応ver0.9/M_KOJO_K14_イベント.erb',
                                                                                                                                                                      78,
                                                                                                                                                                      '90fa8f8b3eb6f0d90ad0564cebeeea1338e4c693de13f30ee47dde82aaae31fe')),
                                                                                                                                                              2605: ('m_kojo_color_k118',
                                                                                                                                                                     ('ERB/口上・メッセージ関連/個人口上/118 '
                                                                                                                                                                      'Larva '
                                                                                                                                                                      '[ラルバ]/賑やかしラルバ【118】/M_KOJO_K118_イベント.ERB',
                                                                                                                                                                      67,
                                                                                                                                                                      '312b3d9c25ce633c15400085471d1b44f36cace087fdcb2d1ca766a08388c415'))}}
CONDITIONAL = [('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB',
  555,
  '3ef0a729c51159f08793944a48845c5bcf15e341e6903a6973c617ccf9ada9f9'),
 ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB',
  673,
  'd4583f189281f5ebfb0b0d3d67a58286335afda9c4adf7d3536e30be1ea41fe1')]
HAIR = {429: ('try-catch-form-args', (1, 1)),
 439: ('try-catch-form-args', (1, 2, 1)),
 476: ('try-form-args', (1, 2, 2)),
 482: ('try-catch-form-args', (1, 3, 1)),
 501: ('try-form-args', (1, 3, 2)),
 524: ('try-catch-form-args', (2, 1)),
 534: ('try-catch-form-args', (2, 2, 1)),
 559: ('try-form-args', (2, 2, 2)),
 565: ('try-catch-form-args', (2, 3, 1)),
 582: ('try-form-args', (2, 3, 2))}
PAIR = (('ERB/口上・メッセージ関連/個人口上/078 Minoriko [穣子]/穣子/M_KOJO_K78_独自関数.ERB',
  399,
  'a8c6d7ad43a110e9637a1a23c70e36e1b232051c64003b5c56f8ee6dcc585bf9'),
 ('ERB/口上・メッセージ関連/個人口上/078 Minoriko [穣子]/穣子/M_KOJO_K78_独自関数.ERB',
  591,
  'f08fd7468f473ef49b3513f3381acbe35ac2e56a89f3191ed21731b8925efd41'))
MISS = ('m_kojo_message_com_k17_300_1', 241, 256, 'M_KOJO_MESSAGE_COM_K17_怒り')
BRIDGE = (('ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/リリーホワイト/M_KOJO_K18_日常系コマンド.erb',
  2596,
  'f21431a0e5cf6a6ea98700b477204a9472661245d8a25532cc93d1895af834bb'),
 ('ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/リリーホワイト/M_KOJO_K18_日常系コマンド.erb',
  2600,
  'b743f6f7bc11e78d8bfcfae6afe2c25c7f608f48732beae9274eb0e0a7fdb380'),
 ('ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/リリーホワイト/M_KOJO_K18_日常系コマンド.erb',
  2459,
  '702ca220d2597446148d976b559f439e4fbc77cbe0427843e3097c5d1440ef83'),
 2590,
 'M_KOJO_MESSAGE_COM_K18_414_1')


def _site(r):
    return (r.get('path'),r.get('line'),r.get('raw_hash')) if r and not r.get('conflict') else None


def children(active,unique,retained):
    """Additional silent dependencies only. The original CALL must survive lowering."""
    wanted = set(LINKS) | set(LINKS.values())
    rows = {_site(r):r for r in active if _site(r) in wanted}
    for a,b in LINKS.items():
        parent,child = rows.get(a),rows.get(b)
        if not parent or not child or not kc._book(parent) or kc._book(parent)!=kc._book(child):
            continue
        source,key = parent['name'].casefold(),child['name'].casefold()
        if (source not in retained and key not in retained and unique[source]==unique[key]==1
                and parent['kind']==child['kind']=='event' and parent['implemented'] and not child['implemented']
                and parent['status'] in ('changed','added') and child['status'] in ('changed','added')):
            yield key


def redirect(r,unit,paint,check,entry):
    # Called only after activate's real peer, selector, priority and color checks.
    if (_site(r) not in PARENTS or check or unit.name!=r['name'].casefold() or unit.method
            or unit.header.line!=r['line'] or unit.params or unit.private or unit.prefix_calls
            or not kc.auxiliary_frame(unit) or unit.ops[0].kind!='call' or unit.ops[0].exact_target
            or unit.ops[0].value!=Call(unit.name+'_1',()) or unit.ops[-1].kind!='return'
            or unit.ops[-1].value not in (1,Slot('RESULT',(0,)))
            or any(o.kind in ('restart','goto','jump') or list(calls(o.value)) for o in unit.ops[1:])):
        return None
    at = unit.ops[0].at
    pre = tuple(o._replace(at=at,value=Call(paint,()) if o.kind=='call' and o.value==Call('kj98_paint',()) else o.value) for o in entry)
    if not any(o.kind=='call' and o.value==Call(kd.TRAIN,()) for o in pre):
        return None
    return replace(unit,ops=(Op('if',kd.origin(unit.name),at),*pre,Op('end',None,at),*unit.ops))


def frame(r,u,held,prior=None):
    # Exact blocks: all dynamic LOCALS reads use RAND:4, 3-correct or the four-way shuffle.
    if (_site(r) not in FRAMES or u.name in held or u.name!=r['name'].casefold() or u.header.line!=r['line']
            or u.params or u.method or u.returns or u.prefix_calls or not kc.auxiliary_frame(u)
            or tuple(d.name.upper() for d in u.private)!=('正解','経験値','制限時間','倍率','FEINT','イカサマ')
            or any(type(d)!=Private or d.size!=1 or d.initial or d.dynamic or d.const for d in u.private)
            or (u.local_size is not None and u.local_size<11) or (u.locals_size is not None and u.locals_size<4)
            or not any(o.kind=='call' and o.value==Call('fisher_yates_shaffle',(4,)) for o in u.ops)):
        return False
    if prior is None:
        return r['status']=='added'
    return (r['status']=='changed' and prior.name==u.name and not prior.method and not prior.params
            and not prior.returns and not prior.issues and prior.header.line==r['old_line']
            and all(d.dynamic or any(type(d)==Private and d._replace(at=None)==v._replace(at=None)
                                     for v in u.private) for d in prior.private))


def optional_miss(unit,op,targets):
    return bool(MISS and unit.name==MISS[0] and unit.header.line==MISS[1] and op.at.line==MISS[2]
                and op.kind=='trycall' and op.exact_target==MISS[3] and op.value==Call(MISS[3].casefold(),())
                and op.value.name not in targets)


def conditional(r,owner,selector,prefix,unique,package):
    # Only the two witnessed helper calls. The palette must still check both exits.
    alt='m_kojo__color_k77'
    return (_site(r) in CONDITIONAL and r['kind']=='auxiliary' and kc._book(r)==kc._book(owner)
            and selector is not None and prefix==('','_') and kojo_slots.conditional_prefixes(owner,selector)==prefix
            and unique['m_kojo_color_k77']==1 and not unique[alt] and not package.labels[alt])


def fixed_colors(row,deps,visible,declarations,known,unique,package):
    # Ownership view only, never remove actual dependencies from the closure.
    sites=COLORS.get(_site(row))
    if not sites or package.opaque:
        return visible
    caller=known.get(row['name'].casefold())
    if not caller or caller.header.line!=row['line'] or caller.issues:
        return visible
    proven=set()
    for name,identity in sites.values():
        target=known.get(name)
        if (name not in deps or unique[name]!=1 or package.labels[name]>1 or not target
                or _site(declarations.get(name))!=identity or target.method or not kc.auxiliary_frame(target)):
            continue
        uses=[(o,e) for o in caller.ops for e in calls(o.value) if e.name==name]
        if uses and all(sites.get(o.at.line)==(name,identity) and o.kind=='trycall' and o.value is e
                        and not e.args and o.exact_target==target.source_name for o,e in uses):
            proven.add(name)
    return visible-proven


_KEY='v21b4_page_414'

def prepare(new,scope,package,project_in,aliases):
    if not BRIDGE or package.opaque or package.labels[_KEY] or package.declarations[_KEY.upper()] or _KEY.upper() in scope.builtins:
        return {}
    _,_,(path,start,h),end,name = BRIDGE
    try:
        lines=_read(new,path).decode('utf-8-sig').replace('\r\n','\n').replace('\r','\n').split('\n')[start-1:end]
        if not lines or digest(lines)!=h or lines[0].strip()!='@'+name:
            return {}
        lines[0]='@'+_KEY.upper()
        raw=('\n'*(start-1)+'\n'.join(lines)+'\n').encode()
        group=project_in(raw,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=scope)
    except (Invalid,ValueError,OSError):
        return {}
    if len(group)!=1:
        return {}
    u=group[0]
    if (u.name!=_KEY or u.method or u.params or u.prefix_calls or not kc.auxiliary_frame(u)
            or any('form' in o.kind and ('call' in o.kind or o.kind.startswith('try')) for o in u.ops)):
        return {}
    return {_KEY:(path+'#'+_KEY,raw,u)}


def _hair(u,dst):
    if not dst or dst.method or len(dst.params)!=3 or not kc.auxiliary_frame(dst) or len(HAIR)!=10:
        return
    ops=[]
    seen=set()
    catch=False
    for o in u.ops:
        if o.kind in ('try-catch-form-args','try-form-args') and o.at.line in HAIR:
            kind,args=HAIR[o.at.line]
            if (catch or o.at.line in seen or kind!=o.kind or o.exact_target or o.value.args!=args
                    or o.value.form!=Format(('DIALOGUE_K',Slot('TARGET',(0,)),'_HAIR_TREATMENT'))):
                return
            call=Call(dst.name,args)
            try:
                call.values_for(dst.params)
            except (Invalid,ValueError,TypeError):
                return
            seen.add(o.at.line)
            ops.extend((Op('select',Slot('TARGET',(0,)),o.at),Op('case',(78,),o.at),Op('call',call,o.at)))
            catch=kind=='try-catch-form-args'
            if not catch:
                ops.append(Op('end-select',None,o.at))
        elif o.kind=='catch' and catch:
            ops.append(Op('default',None,o.at))
        elif o.kind=='end-catch' and catch:
            ops.append(Op('end-select',None,o.at))
            catch=False
        elif catch and (o.kind.startswith('try') or o.kind in ('break','continue','goto','jump')):
            return
        else:
            ops.append(o)
    if not catch and seen==HAIR.keys():
        return replace(u,ops=tuple(ops))


def wire(incoming,index,frozen,rows,old,package,unique,retained,ports):
    """Return same-body keys that now have a real changed CALL for changed.update."""
    promoted=set()
    if package.opaque:
        return promoted
    def install(r,u):
        path=r['path']
        raw,group=frozen[path]
        frozen[path]=raw,tuple(u if v.name==u.name else v for v in group)
        index[u.name]=r
        incoming[u.name]=u
    key='k78_hair_treatment_descriptive_texts'
    dst='dialogue_k78_hair_treatment'
    if (PAIR and key not in retained and key in incoming and dst in incoming
            and (_site(index[key]),_site(index[dst]))==PAIR and kc._book(index[key])==kc._book(index[dst])
            and unique[key]==unique[dst]==1 and package.labels[dst]==1 and dst in old
            and (old[dst][0],old[dst][1].header.line)==(index[dst]['old_path'],index[dst]['old_line'])
            and not any(n!=dst and re.fullmatch('dialogue_k[0-9]+_hair_treatment',n) for table in (package.labels,unique) for n in table if table[n])):
        revised=_hair(incoming[key],incoming[dst])
        if revised:
            install(index[key],revised)
    if not BRIDGE or _KEY not in ports or unique[_KEY]:
        return promoted
    a,b,c,_,label=BRIDGE
    found={_site(r):r for r in rows if _site(r) in (a,b,c)}
    if len(found)!=3 or not kc._book(found[a]) or len({kc._book(r) for r in found.values()})!=1:
        return promoted
    parent=found[a]['name'].casefold()
    r=found[b]
    page=r['name'].casefold()
    if (parent not in incoming or parent in retained or page in retained or page in incoming or page not in old
            or r['status']!='same' or r['path'] not in frozen or unique[page]!=1 or package.labels[page]!=1
            or (old[page][0],old[page][1].header.line)!=(r['old_path'],r['old_line'])
            or not any(o.kind=='call' and o.value==Call(page,()) for o in incoming[parent].ops)):
        return promoted
    raw,group=frozen[r['path']]
    fresh=next((u for u in group if u.name==page and u.header.line==b[1]),None)
    if (not fresh or fresh.params or fresh.method or fresh.private or fresh.prefix_calls or not kc.auxiliary_frame(fresh)
            or digest(raw.decode('utf-8-sig').replace('\r\n','\n').replace('\r','\n').split('\n')[b[1]-1:r['end']])!=b[2]
            or old[page][1].params or old[page][1].private or old[page][1].method):
        return promoted
    ops=list(fresh.ops)
    matches=[i for i,o in enumerate(ops) if o.kind=='call' and not o.exact_target and o.value==Call(label.casefold(),())]
    if len(matches)==1:
        i=matches[0]
        ops[i]=ops[i]._replace(value=Call(_KEY,()))
        install(r,replace(fresh,ops=tuple(ops)))
        promoted.add(page)
    return promoted


def _assistant(source,number,linked):
    # Neither a command name nor an unrestricted TRY envelope proves an assistant.
    actor='assistant_kojo_scom'+str(number)
    u=source.get(actor)
    send=source.get('kojo_message_send')
    local=Slot('LOCAL',(0,))
    if not u or not send or u.params or u.method or u.issues or len(u.ops)<2 or send.issues:
        return
    pick,invoke=u.ops[:2]
    if (pick.kind!='store' or pick.value.dest!=local or not isinstance(pick.value.value,Method)
            or pick.value.value.name!='master_pose' or invoke.kind!='call'
            or invoke.value!=Call('kojo_message_send',(Literal('COMMAND_ASSISTANT'),-1,local,-1,-1))):
        return
    outer=Format(('ASSISTANT_KOJO_',Slot('LOCALS',(0,)),local))
    if not any(o.kind=='try-form' and o.value==outer and (not linked or (actor,()) in (o.routes or ()))
               for n in ('send_assistant_kojo','com_send_assistant_kojo') if n in source for o in source[n].ops):
        return
    for op in send.ops:
        if (op.kind=='try-form' and isinstance(op.value,Format) and op.value.fragments[:1]==('M_KOJO',)
                and op.value.fragments[-1:]==('_2',) and Slot('NO',('TARGET',)) in op.value.fragments
                and local in op.value.fragments and Slot('LOCALS',(0,)) in op.value.fragments):
            return op


def assistants(roots,incoming,index,old,edges,retained):
    sites={}
    source={n:v[1] for n,v in old.items() if n in ('kojo_message_send','send_assistant_kojo','com_send_assistant_kojo') or n.startswith('assistant_kojo_scom')}
    for key,u in incoming.items():
        n=ASSISTANTS.get(_site(index[key]))
        if not n or key in retained or key not in edges or u.params or u.method or not kc.auxiliary_frame(u):
            continue
        if ('scom'+str(n) in old and _assistant(source,n,False) and index[key]['implemented']
                and index[key]['kind']=='event' and u.header.line==index[key]['line']):
            roots.setdefault(key,{key})
            sites[key]=n
    return sites


def verify(files,sites,selected,chains):
    pending=selected & sites.keys()
    if not pending:
        return
    source={u.name:u for group in files.values() for u in group}
    for key in pending:
        op=_assistant(source,sites[key],True)
        if not op or (key,()) not in (op.routes or ()) or key not in chains:
            raise Invalid('v21b4-assistant-unbound:'+key)
