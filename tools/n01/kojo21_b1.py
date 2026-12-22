"""B1 command projection. Only pinned rev20 misses; no added dispatch labels.

kojo_candidate (baseline, after missing and before activate):
    b1_colors = b1.wire(self, rows, index, incoming, frozen, old, previous, package, unique, leaves)
After _dependencies (before _through_unchanged):
    if self.baseline and key in b1_colors:
        deps = b1.palette(deps, b1_colors[key])
In owns before kojo_common.same_book:
    visible = b1.ownership(row, deps, visible, declarations, incoming)
Use b1.optional_miss(op, known, unit) in _dependencies, b1.optional_miss(o, targets, unit) in _size.
Replace kojo_events.restrict with b1.restrict (delegates ordinary cases).

kojo_dispatch.activate before `if not unit or not peer(body)`:
    body = b1.body_for(r, unit, body, peer) if absent_colors is not None else body
Use b1.redirect(unit, paint, check, entry, body) in place of _redirect.
In bound use required = {TRAIN, 'display_com_image'} | b1.required(unit, body).
"""
from dataclasses import replace
from . import kojo_calls as kc, kojo_dispatch as kd, kojo_events, kojo_finish, kojo_palette
from .compiler import Op
from .kojo_delta import digest
from .terms import Call, Expr, Invalid, Slot, Store, calls

PINS = {'k30_d_line': (30,
                '映姫様',
                'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/追加ファイル/M_KOJO_K30_関数・お説教ライブラリ.ERB',
                890,
                'f7b653eccb75a85319dea0041482244152e40657675952def7661db58e5e2041'),
 'm_kojo_color_k117': (117,
                       '幻月',
                       'ERB/口上・メッセージ関連/個人口上/117 Gengetsu [幻月]/幻月/M_KOJO_K117_イベント.ERB',
                       81,
                       'eba925f7a78eba25cbef42b9e27d781558426a299b5d5e8c29165e80bc949e0c'),
 'm_kojo_color_k119': (119,
                       '賑やかしネムノ【119】',
                       'ERB/口上・メッセージ関連/個人口上/119 Nemuno [ネムノ]/賑やかしネムノ【119】/M_KOJO_K119_イベント.ERB',
                       66,
                       '0a41ace3136979aeb3c239db6beb5025dc793b9ddb0ef1fa5fb2ff1d4c7574a0'),
 'm_kojo_egg_message_com_k51_337': (51,
                                    'Nitori',
                                    'ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_child_interaction.ERB',
                                    2,
                                    '5d087ba566e7a6a98313746d293d74284946d3d1c72bb6ac2e7458390c8de301'),
 'm_kojo_egg_message_com_k51_414': (51,
                                    'Nitori',
                                    'ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_everyday_commmands.ERB',
                                    2001,
                                    'f639b3f6d540a8a852c7984a3639ae8c6ce5dcc5c68250741d71f80dcc19725a'),
 'm_kojo_egg_message_com_k51_415': (51,
                                    'Nitori',
                                    'ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_everyday_commmands.ERB',
                                    2056,
                                    '7d315a8246074b7c937b9cb0bebcda6a2ea8693b12e32ef2a4564a7c599daf4b'),
 'm_kojo_egg_message_com_k51_445': (51,
                                    'Nitori',
                                    'ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_everyday_commmands.ERB',
                                    2508,
                                    '84766fc6173e7e9c995d3fb747102114a286fb51d6de39f9a382797f9ae6b0d7'),
 'm_kojo_message_com_k117_danmaku': (117,
                                     '幻月',
                                     'ERB/口上・メッセージ関連/個人口上/117 Gengetsu [幻月]/幻月/M_KOJO_K117_弾幕勝負.ERB',
                                     8,
                                     '1e8293650fc907118c88b71b18f9d1e0ed12b2153535a9fbe82ebcd9749a88ce'),
 'm_kojo_message_com_k119_danmaku': (119,
                                     '賑やかしネムノ【119】',
                                     'ERB/口上・メッセージ関連/個人口上/119 Nemuno [ネムノ]/賑やかしネムノ【119】/M_KOJO_K119_弾幕勝負.ERB',
                                     5,
                                     '7aa1de6a39a55c396a658416aeaef638af410a6aef6eb093489ba2ac955154f6'),
 'm_kojo_message_com_k141_300': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 16,
                                 '3f8f4cd85710335c71fc1129e0d4685aaf8ed129f9042281018543d2df6c8d04'),
 'm_kojo_message_com_k141_300_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   24,
                                   'f1069695554bfebfeb284c296c2798f0ec97c784c460c71dcea7470d988f04f7'),
 'm_kojo_message_com_k141_302': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 482,
                                 'd305eb68d0d7f44b97f96535449851dac0d295e8338eba0f44f2fbb860a9a530'),
 'm_kojo_message_com_k141_302_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   487,
                                   '3cae7b077366a643a6b332455483905b5b664df7f939e6a73bd1bd2645a5f106'),
 'm_kojo_message_com_k141_306': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 768,
                                 '53d6c0c9baf0ebd1c87583e817a48d90201f6142d0fe4abbcc43469ba843fcc8'),
 'm_kojo_message_com_k141_306_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   773,
                                   'e8222d7f08fd2381ca7b049f17d3a63a8952efb70d4c4e721ac5c25612c0f413'),
 'm_kojo_message_com_k141_307': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 830,
                                 'b531a2dcbbde2893fc962f9ebe1cc4a20dfeebe6ba63bd282f98fa4aad768c22'),
 'm_kojo_message_com_k141_307_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   835,
                                   '3bb90cce3889c08f69e99792e8cf0e7f7e0d01ea559a4f1b45d8217a11f3ab6f'),
 'm_kojo_message_com_k141_308': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 884,
                                 'd280e97ed6927b44f73358c71e506e798ceeefd536b8400a745f217bfd22cdd3'),
 'm_kojo_message_com_k141_308_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   889,
                                   '5cf126469e9543bda3416aac36aaff0140d1c0e262a6c6e7ec9642252cd8bd4f'),
 'm_kojo_message_com_k141_309': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 946,
                                 'c4c54489f872b9669fbc24b7a8f2e92990a27afa1af133729051434ad79b5318'),
 'm_kojo_message_com_k141_309_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   951,
                                   '67c7becfd9759905c1f4ea2ed75aa3534916cc80e8aa6cb0fe6c49a918335449'),
 'm_kojo_message_com_k141_331': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 1022,
                                 '93aa7e0e426bddd5e45e4b40110c19ceb43f0b1e08d9e371a46901fbd12bd906'),
 'm_kojo_message_com_k141_331_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   1027,
                                   'f9fe09d4c509ea9b1cb7560e294b9c7062910ec98b308471b168ef74bf733f57'),
 'm_kojo_message_com_k141_350': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 1278,
                                 'f03bee9f5521ec1a5de04c95df69200b1b73c6c501a36a30cda8fa9c402961e1'),
 'm_kojo_message_com_k141_350_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   1283,
                                   '26ebc786392a69f8c5a76923d854a51ce73fe51e3ab440f2e04eb5d2d4f1b6a2'),
 'm_kojo_message_com_k141_360': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 1634,
                                 'd9ea76d23aed6b6311d5fa4b065845589aabc5c7e9ea3df413e7c9a1da415c37'),
 'm_kojo_message_com_k141_360_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   1639,
                                   'cd663ae290707bc94004bb2bcdbde7e661bef27770005d301025f7798b1c82b6'),
 'm_kojo_message_com_k141_411': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 2069,
                                 '1aa1126a21a6d38872412bdec822fb362aa44c3626850cd36427f772f8d15250'),
 'm_kojo_message_com_k141_411_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   2074,
                                   '534244e2ffc4c81f9b0af677589679c498fe858eedc25f8646b8262b904f4fcd'),
 'm_kojo_message_com_k141_415': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 2266,
                                 'c6c70770258fefe9e431c5524f8f8a3633aa2e2c380deaf0b7074615283d6e59'),
 'm_kojo_message_com_k141_415_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   2271,
                                   'a4797b82895f2cef88db962635a8f86603b4896cc44f730f40f4fa2c567e5abe'),
 'm_kojo_message_com_k141_436': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 2474,
                                 '4cbb921fef4bb3e6af26f3842a8079dff17839289919ef8d629656e27669ea63'),
 'm_kojo_message_com_k141_436_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   2479,
                                   '7bcd2ce52587548b92582fdd9efb969d35e6ae9ec537a789d5b60064699b531a'),
 'm_kojo_message_com_k141_610': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 2872,
                                 '3eaf3c556ae79eacf6f7691948d43e5c68cd40c7a07b1aeda7733dd40f3e9d0f'),
 'm_kojo_message_com_k141_610_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   2877,
                                   '19259e6bd78164509101ced5caca423a95a5cdbc139c8b57c0f7e511f098c59d'),
 'm_kojo_message_com_k141_615': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 3040,
                                 'c80efa2b308451ed43da757e1579b1f7f674f5ec380c579ea40606aa9b617979'),
 'm_kojo_message_com_k141_615_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   3045,
                                   'af8e36eb7a0ae2d8b063b0f876058cd8b4b56d03f56b31ab527dbe67c27c3010'),
 'm_kojo_message_com_k17_140': (17,
                                'アリス',
                                'ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/M_KOJO_K17_ハードなコマンド.ERB',
                                15,
                                '0a790769a154be5ab518dab5c2d92252710c2963808bc27d19d61c74fe215a9a'),
 'm_kojo_message_com_k17_81': (17,
                               'アリス',
                               'ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/M_KOJO_K17_奉仕系コマンド.ERB',
                               92,
                               'dd571feb5b0356d489d117f09a3e8ec970dbe9b685faaa09b7578acd45629956'),
 'm_kojo_message_com_k17_81_1': (17,
                                 'アリス',
                                 'ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/M_KOJO_K17_奉仕系コマンド.ERB',
                                 112,
                                 '326feff1b9f086c81ec52db1f850726cbecaca182de81313fc13405dfbf9406e'),
 'm_kojo_message_com_k32_danmaku': (32,
                                    '神奈子様',
                                    'ERB/口上・メッセージ関連/個人口上/032 Kanako [神奈子]/神奈子様/M_KOJO_K32_弾幕勝負.ERB',
                                    5,
                                    '72c07f9c9b212cefcddd12d3dac36c57fb7a000eaac1b6ebd05726c7b627afb8'),
 'm_kojo_message_scom_k141_62': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 3396,
                                 '72c5c3c3f2021ee85c1215463896fa68257ff006e771c172a1b02e0ca476e6ed'),
 'm_kojo_message_scom_k141_62_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   3400,
                                   '9ddecbb601ba63a8c0faf701d0307184a84c6c178c9f77b8642e3e19261c40e0'),
 'm_kojo_message_scom_k141_63': (141,
                                 '【141】千亦',
                                 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                 3435,
                                 '56d67fb89426d62687632e81af80cfe46a97b3ab5dbe13fd5c2bfb5680b5cc8c'),
 'm_kojo_message_scom_k141_63_1': (141,
                                   '【141】千亦',
                                   'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/【141】千亦/M_KOJO_K141_日常系コマンド.ERB',
                                   3439,
                                   '65c95a379874258502985e4d2aa5928c76efd7bdfa830e443d99c18b212b565a'),
 'm_kojo_momo_message_com_k10_436': (10,
                                     '萃香 自制别人',
                                     'ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_日常系コマンド.ERB',
                                     3237,
                                     '74a28fccb0f03a296c7867fd8e89c278f4b9e30d708494e9d11b8a9f19273e25'),
 'm_kojo_momo_message_com_k10_660_1': (10,
                                       '萃香 自制别人',
                                       'ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_日常系コマンド.ERB',
                                       4165,
                                       '5c80c91570104c8439a61a11633c24799d344ddae341b9bcf826a0cb498bfdcc'),
 'm_kojo_momo_message_scom_k10_13': (10,
                                     '萃香 自制别人',
                                     'ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_派生コマンド.ERB',
                                     1218,
                                     '3df03d14b29696da876ac53013cc08ff369c45486f0eda2192c54303863ce491'),
 'm_kojo_momo_message_scom_k10_13_1': (10,
                                       '萃香 自制别人',
                                       'ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_派生コマンド.ERB',
                                       1232,
                                       'add99e559707ac88f99c6508af51edec4f84d8b7f64272a8c38113c50250b8f9'),
 'm_kojo_momo_message_scom_k10_9': (10,
                                    '萃香 自制别人',
                                    'ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_派生コマンド.ERB',
                                    603,
                                    'fba2b88064a5ffc009298cd93adcdc89ed7915a8055eedb69978775e5ccf5b97'),
 'm_kojo_momo_message_scom_k10_9_1': (10,
                                      '萃香 自制别人',
                                      'ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_派生コマンド.ERB',
                                      618,
                                      'e48d785b582bf685529ffce3597bb54276563c6342868043d41150f39c44065e'),
 'm_kojo_stellaris_color_k99': (99,
                                '丰姬',
                                'ERB/口上・メッセージ関連/個人口上/099 Toyohime [豊姫]/丰姬/M_KOJO_K99_1_相关判定.ERB',
                                22,
                                'cb18e0cb17fd3e3dd4bee78488ef599f64efba4f92560cf5e65675f96bd48a40'),
 'm_kojo_stellaris_message_com_k99_danmaku': (99,
                                              '丰姬',
                                              'ERB/口上・メッセージ関連/個人口上/099 Toyohime [豊姫]/丰姬/M_KOJO_K99_1_弾幕勝負.ERB',
                                              5,
                                              'ae97b1ef907b57245656c5e8e4c3167693df7c3382e4a4333f1dec0fb5f5e79c'),
 'm_kojo_toki_message_scom_k49_13': (49,
                                     '古明地觉TOKI',
                                     'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉TOKI/古明地觉/M_KOJO_K49_派生コマンド.ERB',
                                     564,
                                     '95891491b002a061cd491a3dc3c607f9384ea042002785f9599d5f7bbb6256f3'),
 'm_kojo_toki_message_scom_k49_13_1': (49,
                                       '古明地觉TOKI',
                                       'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉TOKI/古明地觉/M_KOJO_K49_派生コマンド.ERB',
                                       578,
                                       'd03f5ef2b17e47399e0600b7cf7cc19891491c364997aedd49c3bc1337aad35c'),
 'm_kojo_不太孤高_message_com_k73_72': (73,
                                    'TW赤蛮奇',
                                    'ERB/口上・メッセージ関連/個人口上/073 Sekibanki [蛮奇]/TW赤蛮奇/M_KOJO_K73_1_性交系コマンド.ERB',
                                    3550,
                                    '2190df4b067f07b4344ae937ad2f2fab3f87c510aa0ab8608557746eaffabc4c'),
 'm_kojo_吧友火焔猫燐制作_message_com_k36_368': (36,
                                         '【36】阿燐-吧友自制',
                                         'ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_日常系コマンド.ERB',
                                         6104,
                                         '9c2fad229d6dda452270e5c2dc19914a1ebed1dcdb55773a3066ca39f64239a5'),
 'm_kojo_吧友火焔猫燐制作_message_com_k36_368_1': (36,
                                           '【36】阿燐-吧友自制',
                                           'ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_日常系コマンド.ERB',
                                           6112,
                                           '5420788e1320e1c8a70c9d9daeffc0cadc60ea0a627c38cb260cff2ef1fb5e77'),
 'm_kojo_寒鹭探心_message_com_k110_13': (110,
                                     '寒鹭探心',
                                     'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/寒鹭探心/M_KOJO_K110_1_愛撫系コマンド.ERB',
                                     1425,
                                     'd438f485a5675f6fb4934830571541e2f20c32b1d8498505cbbe3e89071e8c7c'),
 'm_kojo_寒鹭探心_message_com_k110_13_1': (110,
                                       '寒鹭探心',
                                       'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/寒鹭探心/M_KOJO_K110_1_愛撫系コマンド.ERB',
                                       1430,
                                       'ea7c5cae83e35d1a850031d5625ebdd2d53311625754942f67096ed6bb8c0a51'),
 'm_kojo_寒鹭探心_message_com_k110_19': (110,
                                     '寒鹭探心',
                                     'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/寒鹭探心/M_KOJO_K110_1_愛撫系コマンド.ERB',
                                     1569,
                                     'e62bfe4113cb9d7694fcfc2be78cf47a2f97233753e20f757334157b55f856a1'),
 'm_kojo_寒鹭探心_message_com_k110_19_1': (110,
                                       '寒鹭探心',
                                       'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/寒鹭探心/M_KOJO_K110_1_愛撫系コマンド.ERB',
                                       1574,
                                       'c3555210867765b380e0233a752fb26f0c6f0da1060783591b291cb9526c47be'),
 'm_kojo_寒鹭探心_message_com_k110_62': (110,
                                     '寒鹭探心',
                                     'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/寒鹭探心/M_KOJO_K110_1_性交系コマンド.ERB',
                                     1057,
                                     'dc87bafd2dcbc62a00595d0559fc9010daaf07c732a25df5653b5d0f2dc1d178'),
 'm_kojo_寒鹭探心_message_com_k110_62_1': (110,
                                       '寒鹭探心',
                                       'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/寒鹭探心/M_KOJO_K110_1_性交系コマンド.ERB',
                                       1062,
                                       '5954499830abc50902cd46b1df25e1b88c9d95eedde756889abfd2b09bbe2ca4'),
 'm_kojo_寒鹭探心_message_com_k110_9': (110,
                                    '寒鹭探心',
                                    'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/寒鹭探心/M_KOJO_K110_1_愛撫系コマンド.ERB',
                                    1077,
                                    'de862b85e4a2dcd0f81816ba863ffa1d84ac12124bf6848dcf81006e07c0383a'),
 'm_kojo_寒鹭探心_message_com_k110_9_1': (110,
                                      '寒鹭探心',
                                      'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/寒鹭探心/M_KOJO_K110_1_愛撫系コマンド.ERB',
                                      1082,
                                      'b59ad1059bbda65a95b78d4f8ff97ee85f3a3def4d6d4d9e3deb76f155b37b0f'),
 'm_kojo_铃紫苑_message_com_k126_danmaku': (126,
                                         '铃紫苑',
                                         'ERB/口上・メッセージ関連/個人口上/126 Shion [紫苑]/铃紫苑/弾幕勝負.ERB',
                                         40,
                                         'b0639f15c91c886491e0036eff0bcc16e9334e4db76b202533ee06210901457f')}
PROMOTE = {'m_kojo_message_com_k141_300': 'm_kojo_message_com_k141_300_1',
 'm_kojo_message_com_k141_302': 'm_kojo_message_com_k141_302_1',
 'm_kojo_message_com_k141_306': 'm_kojo_message_com_k141_306_1',
 'm_kojo_message_com_k141_307': 'm_kojo_message_com_k141_307_1',
 'm_kojo_message_com_k141_308': 'm_kojo_message_com_k141_308_1',
 'm_kojo_message_com_k141_309': 'm_kojo_message_com_k141_309_1',
 'm_kojo_message_com_k141_331': 'm_kojo_message_com_k141_331_1',
 'm_kojo_message_com_k141_350': 'm_kojo_message_com_k141_350_1',
 'm_kojo_message_com_k141_360': 'm_kojo_message_com_k141_360_1',
 'm_kojo_message_com_k141_411': 'm_kojo_message_com_k141_411_1',
 'm_kojo_message_com_k141_415': 'm_kojo_message_com_k141_415_1',
 'm_kojo_message_com_k141_436': 'm_kojo_message_com_k141_436_1',
 'm_kojo_message_com_k141_610': 'm_kojo_message_com_k141_610_1',
 'm_kojo_message_com_k141_615': 'm_kojo_message_com_k141_615_1',
 'm_kojo_message_com_k17_140': 'm_kojo_message_com_k17_81',
 'm_kojo_message_scom_k141_62': 'm_kojo_message_scom_k141_62_1',
 'm_kojo_message_scom_k141_63': 'm_kojo_message_scom_k141_63_1',
 'm_kojo_momo_message_scom_k10_13': 'm_kojo_momo_message_scom_k10_13_1',
 'm_kojo_momo_message_scom_k10_9': 'm_kojo_momo_message_scom_k10_9_1',
 'm_kojo_toki_message_scom_k49_13': 'm_kojo_toki_message_scom_k49_13_1'}
ALIASES = {'m_kojo_egg_message_com_k51_415': 'm_kojo_egg_message_com_k51_414',
 'm_kojo_momo_message_com_k10_436': 'm_kojo_momo_message_com_k10_660_1'}
INLINE = {'m_kojo_egg_message_com_k51_337': 18,
 'm_kojo_egg_message_com_k51_414': 1,
 'm_kojo_egg_message_com_k51_445': 2,
 'm_kojo_不太孤高_message_com_k73_72': 1}
EFFECTS = {'m_kojo_寒鹭探心_message_com_k110_13_1': 'wait',
 'm_kojo_寒鹭探心_message_com_k110_19_1': 'wait',
 'm_kojo_寒鹭探心_message_com_k110_62_1': 'silent',
 'm_kojo_寒鹭探心_message_com_k110_9_1': 'wait'}
BATTLES = {'m_kojo_message_com_k117_danmaku': ('empty', 'm_kojo_color_k117', 'M_KOJO_COLOR_K{NO:TARGET}'),
 'm_kojo_message_com_k119_danmaku': ('empty', 'm_kojo_color_k119', 'M_KOJO_COLOR_K{NO:TARGET}'),
 'm_kojo_message_com_k32_danmaku': ('removed', 'm_kojo_color_k32', 'M_KOJO_COLOR_K{NO:TARGET}'),
 'm_kojo_stellaris_message_com_k99_danmaku': ('spelling', 'm_kojo_stellaris_color_k99', 'M_KOJO_STELLARIS_COLOR_K99'),
 'm_kojo_铃紫苑_message_com_k126_danmaku': ('miss', 'm_kojo_铃紫苑_color_kx', 'M_KOJO_铃紫苑_COLOR_KX')}
SHARED = {'m_kojo_吧友火焔猫燐制作_message_com_k36_368': 'k30_d_line'}


def _pinned(r, key):
    return (r and not r['conflict'] and r['name'].casefold() == key and
            PINS.get(key) == (r['actor'], r['author'], r['path'], r['line'], r['raw_hash']))


def _plain(u):
    return (u and not (u.method or u.params or u.private or u.prefix_calls or u.issues)
            and u.ops and not any(op.kind == 'placeholder' for op in u.ops))


def _zero(op, name):
    return op.kind == 'call' and not op.exact_target and op.value == Call(name, ())


def _fresh(r, frozen):
    if r['path'] not in frozen:
        return None
    raw, group = frozen[r['path']]
    lines = raw.decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').split('\n')
    if digest(lines[r['line']-1:r['end']]) == r['raw_hash']:
        return next((u for u in group if u.source_name == r['name'] and u.header.line == r['line']), None)


def _store(r, u, index, incoming, frozen):
    path = r['path']
    raw, group = frozen[path]
    frozen[path] = raw, tuple(u if x.name == u.name else x for x in group)
    index[u.name] = r
    incoming[u.name] = u


def wire(session, rows, index, incoming, frozen, old, previous, package, unique, leaves):
    if not session.baseline or package.opaque:
        return {}
    declared = {r['name'].casefold(): r for r in rows if r['name'].casefold() in PINS and unique[r['name'].casefold()] == 1}
    for k, witness in PROMOTE.items():
        r, child = declared.get(k), index.get(witness)
        if (not _pinned(r, k) or not _pinned(child, witness) or witness not in incoming
                or k in session.retained or witness in session.retained or kc._book(r) != kc._book(child)
                or r['status'] != 'same' or not kd._root(r) or not kd._prior(r, old, previous)
                or package.labels[k] != 1 or k in incoming):
            continue
        fresh, before = _fresh(r, frozen), old[k][1]
        if (not _plain(fresh) or not _plain(before) or fresh.returns != before.returns
                or (fresh.local_size, fresh.locals_size) != (before.local_size, before.locals_size)
                or not any(_zero(o, 'train_message') for o in fresh.ops)
                or not any(_zero(o, k + '_1') for o in fresh.ops)):
            continue
        if witness != k + '_1' and not any(_zero(o, k) for o in incoming[witness].ops):
            continue
        # A proven miss is keyed by the page in rev20, but the dependency
        # pass also checks the wrapper which invokes the scene service.
        paint = session.absent_colors.get(witness)
        if (witness == k + '_1' and paint and not unique[paint] and paint not in old
                and not package.labels[paint] and not package.declarations[paint.upper()]):
            session.absent_colors[k] = paint
        # Same source and frame; MASTER_POSE can now be the certified port.
        # Never erase the dynamic participant TRY or substitute TARGET's NO.
        if any(o.kind == 'try-form' for o in fresh.ops):
            if (len(fresh.ops) != 9 or not kojo_finish.participant(fresh, fresh.ops[-3])
                    or not _zero(fresh.ops[0], 'train_message') or not _zero(fresh.ops[1], witness)
                    or len(before.ops) != 9 or not kojo_finish.participant(before, before.ops[-3])
                    or before.ops[-7].value.value.args != fresh.ops[-7].value.value.args):
                continue
        elif tuple(o._replace(at=None) for o in before.ops) != tuple(o._replace(at=None) for o in fresh.ops):
            continue
        _store(r, fresh, index, incoming, frozen)

    palettes = {}
    for k, (mode, paint, spelling) in BATTLES.items():
        u, r = incoming.get(k), index.get(k)
        if not u or k in session.retained or not _pinned(r, k) or u.issues or unique[k] != 1:
            continue
        if mode == 'miss':
            continue  # optional_miss retains the native TRY itself
        if paint not in old or package.labels[paint] != 1 or paint in incoming:
            continue
        path, prior = old[paint]
        prev = previous.get((path, prior.header.line))
        owner = kd._prior(r, old, previous)
        if (not owner or not prev or prev['conflict'] or prev['kind'] != 'auxiliary'
                or kc._book(prev) != owner or prev['name'].casefold() != paint):
            continue
        row = declared.get(paint)
        if mode != 'removed' and (not _pinned(row, paint) or kc._book(row) != kc._book(r)
                                  or kd._prior(row, old, previous) != owner):
            continue
        if mode == 'spelling':
            if (row['status'] != 'same' or not _plain(prior) or not kc.auxiliary_frame(prior)
                    or prior.source_name.casefold() != paint or row['name'] != spelling):
                continue
            ops = tuple(o._replace(exact_target=prior.source_name) if o.kind == 'trycall'
                        and o.exact_target == spelling and o.value == Call(paint, ()) else o for o in u.ops)
            if ops != u.ops:
                _store(r, replace(u, ops=ops), index, incoming, frozen)
            continue
        if (not kojo_palette._empty(prior) or 'kojo_active_info' not in leaves
                or any(c.name == paint for op in u.ops for c in calls(op.value))):
            continue
        sites = [o for o in u.ops if kojo_finish.default_color(o) and o.value.fragments[1] == Slot('NO', ('TARGET',))]
        if len(sites) != 1:
            continue
        if mode == 'empty':
            fresh = _fresh(row, frozen)
            if not fresh or not kojo_palette._empty(fresh):
                continue
        else:
            if unique[paint] or prev['status'] != 'removed':
                continue
            # The old table still contains the removed label. Preserve a miss
            # (including RESULT) at exactly that NO, not a call to an empty stub.
            site = sites[0]
            pos = u.ops.index(site)
            test = Expr('!=', (site.value.fragments[1], r['actor']))
            ops = (*u.ops[:pos], Op('if', test, site.at), site, Op('end', None, site.at), *u.ops[pos+1:])
            _store(r, replace(u, ops=ops), index, incoming, frozen)
        palettes[k] = paint
    return palettes


def palette(deps, handler):
    # Require the complete bound default-color table instead of installing
    # a rejected replacement for a verified empty/empty or removed pair.
    return (deps - {handler}) | {'kojo_active_info'} if handler in deps else deps


def optional_miss(op, targets, unit):
    if kojo_finish.optional_miss(op, targets):
        return True
    if op.kind != 'trycall' or unit.name not in BATTLES:
        return False
    mode, paint, spelling = BATTLES[unit.name]
    return (mode == 'miss' and unit.header.line == PINS[unit.name][3] and paint not in targets
            and op.exact_target == spelling and op.value == Call(paint, ()))


def ownership(row, deps, visible, declarations, incoming):
    k = row['name'].casefold()
    helper = SHARED.get(k)
    if helper not in deps or not _pinned(row, k) or not _pinned(declarations.get(helper), helper):
        return visible
    u, target = incoming.get(k), incoming.get(helper)
    if (not u or not _plain(target) or not kc.auxiliary_frame(target)
            or sum(_zero(o, helper) for o in u.ops) != 1
            or not any(_zero(o, 'm_kojo_color_k' + str(declarations[helper]['actor'])) for o in target.ops)):
        return visible
    # Only the ownership view changes. The named helper and its own paint
    # remain mandatory, with their real selector and complete dependency edges.
    return visible - {helper}


def body_for(r, unit, default, peer):
    k = r['name'].casefold()
    if not _pinned(r, k) or not _plain(unit):
        return default
    if k in INLINE:
        return k
    dst = ALIASES.get(k)
    if dst and _plain(peer(dst)) and sum(_zero(o, dst) for o in unit.ops) == 1:
        return dst
    return default


def _inline_effect(ops):
    return any(o.kind in ('wait', 'default-pause-line', 'print-string-line', 'text', 'format', 'default-line') for o in ops)


def redirect(unit, paint, check, entry, body):
    k = unit.name
    if body == k + '_1':
        return kd._redirect(unit, paint, check, entry)
    if (not _plain(unit) or not paint or any(o.kind in ('restart', 'jump') for o in unit.ops)
            or any(o.kind == 'goto' and not isinstance(o.value, str) for o in unit.ops)):
        return None
    trains = [o for o in unit.ops if _zero(o, 'train_message')]
    if any(c.name == 'train_message' and not _zero(o, c.name) for o in unit.ops for c in calls(o.value)):
        return None
    if body == k:
        if k not in INLINE or len(trains) != INLINE[k] or not _inline_effect(unit.ops):
            return None
    elif (ALIASES.get(k) != body or not any(_zero(o, body) for o in unit.ops) or not (check or trains)):
        return None
    # The original program remains a single frame. No new call at an inline
    # site; a nested invocation sees origin=false and skips only the prelude.
    at = unit.ops[0].at
    names = {'kj98_paint': paint, 'kj98_check': check}
    prefix = tuple(o._replace(at=at, value=Call(names[o.value.name], ()) if o.kind == 'call'
                   and o.value.name in names else o.value) for o in entry)
    revised, = kojo_finish.project_calls((unit,), {}, (), train=True)
    return replace(unit, ops=(Op('if', kd.origin(k), at), *prefix, Op('end', None, at), *revised.ops))


def required(unit, body):
    if body != unit.name or body not in INLINE:
        return {body}
    depth = 0
    for i, op in enumerate(unit.ops):
        depth += (op.kind in ('if', 'if-flag')) - (op.kind == 'end')
        if depth == 0:
            tail = unit.ops[i+1:]
            if (_inline_effect(tail) and sum(_zero(o, kd.TRAIN) for o in tail) == INLINE[body]
                    and not any(_zero(o, body) for o in tail)):
                return set()  # the body is here, not a recursive CALL
            break
    raise Invalid('unbound-inline-command:' + body)


def restrict(roots, session, incoming, old):
    # A wait and an explicitly silent return are behavior, not new dialogue.
    # Only source-pinned real COMs with their own effect proof use this path.
    proven = set()
    if session.baseline and EFFECTS.keys() & incoming.keys():
        live = kojo_events._commands(session.old) & kojo_events._commands(session.new)
        for r in session.inventory['new']:
            page = r['name'].casefold()
            if page not in EFFECTS or not _pinned(r, page):
                continue
            key, mode = page[:-2], EFFECTS[page]
            u = incoming.get(page)
            if (key not in roots or key not in session.train_callers or session.train_callers[key][2] != page
                    or '_message_com_k' not in key or key.rsplit('_', 1)[1] not in live
                    or key in session.retained or page in session.retained or not _plain(u)
                    or u.header.line != r['line'] or u.ops[0].kind != 'store'
                    or u.ops[0].value != Store(Slot('LOCAL', (0,)), int(mode == 'wait'))):
                continue
            if mode == 'wait':
                if not any(o.kind in ('wait', 'default-pause-line') for o in u.ops):
                    continue
            elif u.ops[-1].kind != 'return' or u.ops[-1].value != 1:
                continue
            proven.add(key)
    if not proven:
        return kojo_events.restrict(roots, session, incoming, old)
    ordinary = {k: v for k, v in roots.items() if k not in proven}
    kojo_events.restrict(ordinary, session, incoming, old)
    for k in roots.keys() - ordinary.keys() - proven:
        del roots[k]
