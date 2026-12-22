"""V21 B3: scoped native aliases; no changes to selector or ownership checks.
Candidate hooks (baseline):
  rows = qualify(rows,previous,package,self.retained,self.private_runtime) before private_rows.
  b3 = prepare(self.new,scope,package,project_in,dict(build.profile.aliases),
               rows,unique,self.retained,rel_ports); counter_ports.update(b3) before counter_keys.
  raw,method_scope = project(raw,requests,held,method_scope,b3,projection) before project_in.
  wire(incoming,index,frozen,rows,package,unique,self.retained,declarations) after bulk_routes.wire.
  restrict(roots,self.train_callers) after events.restrict.
Dispatch.activate: if _redirect returned None, try redirect(r,unit,paint,check,entry).
"""
from collections import Counter
from dataclasses import replace
import re
from . import kojo_alternate, kojo_calls as kc, kojo_dispatch as kd, kojo_relations as rel
from .compiler import Op
from .kojo_delta import digest
from .kojo_indices import _read
from .terms import Call, Invalid, Slot

_ALIASES = {('ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖夢別人改変版/M_KOJO_K23_1_愛撫系コマンド.ERB', 2389): ('M_KOJO_MESSAGE_COM_K23_24',
                                                                                 'M_KOJO_别人版_MESSAGE_COM_K23_24',
                                                                                 'd9633e915fd74b06d5ded7bb6248ac90b2237096efff9ae74ffbf37f1af20b65',
                                                                                 'M_KOJO_MESSAGE_COM_K23_24'),
 ('ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖夢別人改変版/M_KOJO_K23_1_愛撫系コマンド.ERB', 2384): ('M_KOJO_MESSAGE_MESSAGECHECK_COM_K23_24',
                                                                                 'M_KOJO_别人版_MESSAGE_MESSAGECHECK_COM_K23_24',
                                                                                 '6e79e39ce239d501bb7e75a294782c6c7b673441ae9f188abcc4abd47f2c0d26',
                                                                                 'M_KOJO_MESSAGE_COM_K23_24'),
 ('ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_日常系コマンド.ERB', 5234): ('M_KOJO_MESSAGE_COM_K36_356',
                                                                                    'M_KOJO_吧友火焔猫燐制作_MESSAGE_COM_K36_356',
                                                                                    '2dcdba4f8389d1831fe5d3d0d0c5602442df65a4e54341b3c0d8c58d2d594abf',
                                                                                    'M_KOJO_MESSAGE_COM_K36_356'),
 ('ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_日常系コマンド.ERB', 5238): ('M_KOJO_MESSAGE_COM_K36_356_1',
                                                                                    'M_KOJO_吧友火焔猫燐制作_MESSAGE_COM_K36_356_1',
                                                                                    'bd9ed01bc51a1b9a55378fb0c83947a5a3e063073c1348713a3805256fecd4a5',
                                                                                    'M_KOJO_MESSAGE_COM_K36_356'),
 ('ERB/口上・メッセージ関連/個人口上/053 Tewi [てゐ]/てゐ_別人版_ver0.1.1/M_KOJO_K53_1_カウンター.ERB', 475): ('M_KOJO_MESSAGE_COUNTER_K53_83',
                                                                                     'M_KOJO_ふた帝_MESSAGE_COUNTER_K53_83',
                                                                                     'fee7ec6f3b9ec3780bd2c1f3c5454f742a58b9e902516032901ec594555ab43d',
                                                                                     'M_KOJO_MESSAGE_COUNTER_K53_83'),
 ('ERB/口上・メッセージ関連/個人口上/053 Tewi [てゐ]/てゐ_別人版_ver0.1.1/M_KOJO_K53_1_カウンター.ERB', 478): ('M_KOJO_MESSAGE_COUNTER_K53_83_1',
                                                                                     'M_KOJO_ふた帝_MESSAGE_COUNTER_K53_83_1',
                                                                                     'c5fac96dc215734f2cbd1743ea23117d5a7399d726f9ca8e013654112f827127',
                                                                                     'M_KOJO_MESSAGE_COUNTER_K53_83'),
 ('ERB/口上・メッセージ関連/個人口上/053 Tewi [てゐ]/てゐ_別人版_ver0.1.1/M_KOJO_K53_1_カウンター.ERB', 501): ('M_KOJO_MESSAGE_COUNTER_K53_84',
                                                                                     'M_KOJO_ふた帝_MESSAGE_COUNTER_K53_84',
                                                                                     'a21aa2f842282e59b7baf61b441a635ad93ef9387c0f57dfec11c006027f99e1',
                                                                                     'M_KOJO_MESSAGE_COUNTER_K53_84'),
 ('ERB/口上・メッセージ関連/個人口上/053 Tewi [てゐ]/てゐ_別人版_ver0.1.1/M_KOJO_K53_1_カウンター.ERB', 504): ('M_KOJO_MESSAGE_COUNTER_K53_84_1',
                                                                                     'M_KOJO_ふた帝_MESSAGE_COUNTER_K53_84_1',
                                                                                     'd412de526aa8973c39f0ab32a91aa84ca68e0fd203c5a2d868744548d83f00d1',
                                                                                     'M_KOJO_MESSAGE_COUNTER_K53_84'),
 ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 1534): ('M_KOJO_SPEVENT_K60_5',
                                                                                'M_KOJO_EGG_SPEVENT_K60_5',
                                                                                'a5a1c59da8b42f298037323b7ef4ee63ef4637a495ba94101d68de0a624baa2c',
                                                                                'M_KOJO_SPEVENT_K60_5'),
 ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 1531): ('M_KOJO_SPEVENT_MESSAGECHECK_K60_5',
                                                                                'M_KOJO_EGG_SPEVENT_MESSAGECHECK_K60_5',
                                                                                '9bc9744ba762d2f669561cb5c92ba42448c9a1fd2c3e4874e2da302ad24141cc',
                                                                                'M_KOJO_SPEVENT_K60_5'),
 ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 1685): ('M_KOJO_SPEVENT_K60_6',
                                                                                'M_KOJO_EGG_SPEVENT_K60_6',
                                                                                'f08888dee3b1d80f5d54d47d499cfb8ccacd865fd16c12b2d33b138564ea2627',
                                                                                'M_KOJO_SPEVENT_K60_6'),
 ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 1682): ('M_KOJO_SPEVENT_MESSAGECHECK_K60_6',
                                                                                'M_KOJO_EGG_SPEVENT_MESSAGECHECK_K60_6',
                                                                                '0fb57fcd94dcf3852bc048d14adc63f268aa517297a32b6301717eb787098e23',
                                                                                'M_KOJO_SPEVENT_K60_6'),
 ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 1808): ('M_KOJO_SPEVENT_K60_7',
                                                                                'M_KOJO_EGG_SPEVENT_K60_7',
                                                                                '1dd4bb0430d0097895bc80cf893106c93d043d81134c0094e4cf29976f67262f',
                                                                                'M_KOJO_SPEVENT_K60_7'),
 ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 1805): ('M_KOJO_SPEVENT_MESSAGECHECK_K60_7',
                                                                                'M_KOJO_EGG_SPEVENT_MESSAGECHECK_K60_7',
                                                                                'a86ddcc0844e7f8d12a6c948bb5e90ef7d37e60d23b97149ce1a3683f4dbd4de',
                                                                                'M_KOJO_SPEVENT_K60_7'),
 ('ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_コマンド.ERB', 7939): ('M_KOJO_tokicoli_MESSAGE_COM_K18_445',
                                                                                              'M_KOJO_tokicoli_MESSAGE_COM_K18_445',
                                                                                              '23412db15865ccb7f2e67624fd1667164faa7077d2d5944710f1078d2fed14dd',
                                                                                              'M_KOJO_tokicoli_MESSAGE_COM_K18_445'),
 ('ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_コマンド.ERB', 7943): ('M_KOJO_tokicoli_MESSAGE_COM_K18_445_1',
                                                                                              'M_KOJO_tokicoli_MESSAGE_COM_K18_445_1',
                                                                                              '07029573bfdc0b6ad87f9d0f70d94d51682eec1c8b44f6d82bacd5b0d8bbeca2',
                                                                                              'M_KOJO_tokicoli_MESSAGE_COM_K18_445'),
 ('ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_性交系コマンド.ERB', 2600): ('M_KOJO_tokicoli_MESSAGE_SCOM_K18_7',
                                                                                                 'M_KOJO_tokicoli_MESSAGE_SCOM_K18_7',
                                                                                                 'cf5754eb1d22493df52a943c6fcc95a30f9460a495b3b2729d332b3fa62a5872',
                                                                                                 'M_KOJO_tokicoli_MESSAGE_SCOM_K18_7'),
 ('ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_性交系コマンド.ERB', 2603): ('M_KOJO_tokicoli_MESSAGE_SCOM_K18_7_1',
                                                                                                 'M_KOJO_tokicoli_MESSAGE_SCOM_K18_7_1',
                                                                                                 '42a547b640bd91dfd83c8e57c73d1072e48826588c4d3949144bc0c5e3835541',
                                                                                                 'M_KOJO_tokicoli_MESSAGE_SCOM_K18_7')}

_SITES = {('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_弾幕勝負.ERB', 5): ('428f3d9b3c6c7486041df46571fa56d777dcaf10a39e8aadff1f4c7a9445947b',
                                                          ((31, '[[先代]]', 'V21B3_ROLE()'),
                                                           (298, '[[先代]]', 'V21B3_ROLE()'),
                                                           (299, '[[先代]]', 'V21B3_ROLE()'),
                                                           (303, '[[先代]]', 'V21B3_ROLE()'),
                                                           (305, '[[先代]]', 'V21B3_ROLE()'),
                                                           (308, '[[先代]]', 'V21B3_ROLE()'),
                                                           (309, '[[先代]]', 'V21B3_ROLE()'),
                                                           (312, '[[先代]]', 'V21B3_ROLE()'),
                                                           (314, '[[先代]]', 'V21B3_ROLE()'))),
 ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_日常系コマンド.ERB', 2187): ('cbb63fd05a46602a424c973457edeb881121c640717e9fd2eab29ba484aef2d6',
                                                                ((2435, 'CASE 158', 'CASE V21B3_DISH()'),
                                                                 (2717, 'CASE 158', 'CASE V21B3_DISH()'))),
 ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_育児イベント.ERB', 50): ('4f3c903d226114e4db90ecd55ffb88fb9d08d2984f262809a7e5323d5cf19f17',
                                                             ((54,
                                                               'CHILDNAME:159:(TALENT:159:育児中)',
                                                               'CHILDNAME:(V21B3_ROLE()):(TALENT:(V21B3_ROLE()):育児中)'),
                                                              (58,
                                                               'CHILDNAME:159:(TALENT:159:育児中)',
                                                               'CHILDNAME:(V21B3_ROLE()):(TALENT:(V21B3_ROLE()):育児中)'))),
 ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_性交系コマンド.ERB', 1440): ('1858ea73cbe89464d257e10e02979a2b67ece6c89ab091441b019857b70c44a8',
                                                                                               ((1628,
                                                                                                 'K30_KISS_CANCEL()',
                                                                                                 'V21B3_KISS()'),)),
 ('ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_イベント.ERB', 1074): ('d038397553552c030e03e5b07cfc6d9eee714dede11e4bf40a5cda9912a381c4',
                                                                                 ((2406,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2430,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2437,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2445,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2469,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2478,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2513,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2535,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2541,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2553,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2582,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2599,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2640,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2662,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2668,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2680,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2709,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2726,
                                                                                   'CALLFORM M_KOJO_COLOR_K37',
                                                                                   'CALL V21B3_COLOR37'),
                                                                                  (2950,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (2965,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3027,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3045,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3049,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3086,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3123,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3129,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3138,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3144,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3153,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3197,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'),
                                                                                  (3223,
                                                                                   'CALLFORM M_KOJO_COLOR_K24',
                                                                                   'CALL V21B3_COLOR24'))),
 ('ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_日常系コマンド.ERB', 6104): ('9c2fad229d6dda452270e5c2dc19914a1ebed1dcdb55773a3066ca39f64239a5',
                                                                                    ((6106,
                                                                                      'CALL K30_D_LINE',
                                                                                      'CALL V21B3_LINE'),)),
 ('ERB/口上・メッセージ関連/個人口上/061 Mokou [妹紅]/妹紅/M_KOJO_K61_コマンドCOUNTER.ERB', 270): ('d1463bace02988d1b9395fca76602f3df77962262dc5523de51e75f9ee29ce0c',
                                                                             ((271,
                                                                               'CALL M_KOJO_MESSAGE_COUNTER_K61_12_1',
                                                                               'CALL V21B3_COUNTER'),)),
 ('ERB/口上・メッセージ関連/個人口上/073 Sekibanki [蛮奇]/TW赤蛮奇/M_KOJO_K73_1_弾幕勝負.ERB', 5): ('ea1cd45ad443052f45ae7f39bf6e11358c76791aeebc8be5b82f7ec9b6fd9169',
                                                                             ((17,
                                                                               'TRYCALLFORM M_KOJO_COLOR_K73',
                                                                               'CALL V21B3_COLOR73'),)),
 ('ERB/口上・メッセージ関連/個人口上/099 Toyohime [豊姫]/丰姬/M_KOJO_K99_1_イベント.ERB', 7796): ('c13bedfaaf928301d7cf78ae1c0ea287ec249055f95ef63aa7af32a45b1b2330',
                                                                            ((7871,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (7888,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (7929,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (7982,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (7998,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8007,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8019,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8101,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8120,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8136,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8157,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8184,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8212,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8227,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8236,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8248,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8514,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8538,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8609,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8640,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8711,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8735,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8805,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8835,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8899,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8923,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (8990,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'),
                                                                             (9017,
                                                                              'CALL STELLARIS_CLEAN(99)',
                                                                              'CALL V21B3_CLEAN(99)'))),
 ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_イベント.ERB', 404): ('012736434184435e93ec3c8644b14250db8025fec0f806b7dcb69b8b3d9058da',
                                                            ((416, 'CALL SPECIALDAY_EVENT_K159', 'CALL V21B3_FESTIVAL'),
                                                             (486, 'CALL SPECIALDAY_EVENT_K159', 'CALL V21B3_FESTIVAL'),
                                                             (570, 'CALL SPECIALDAY_EVENT_K159', 'CALL V21B3_FESTIVAL'))),
 ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB', 12): ('30db5f797a86b1f020248f3758b188aabe4e777bfabad392777e846e1719783e',
                                                              ((81, 'CALL YUKARIAEGIV1', 'CALL V21B3_VOICE'),
                                                               (92, 'CALL YUKARIAEGIV1', 'CALL V21B3_VOICE'),
                                                               (144, 'CALL K159_SEX', 'CALL V21B3_AFTER'))),
 ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB', 202): ('3b20bae7528fdb16721505c5f60d023c78046cc8dac2dd5d2e8f8e8b331f1d1b',
                                                               ((205, 'CALL K159_SEX', 'CALL V21B3_AFTER'),)),
 ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB', 642): ('9175c317b5d88c0fbc4a440e4d87eb998d30235f2df2394864c63875b4b28f52',
                                                               ((645, 'CALL K159_SEX', 'CALL V21B3_AFTER'),)),
 ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB', 777): ('d9b29edc935631b2a7ca202206743be130ce74d50f2fbca3814c92baea67cbfb',
                                                               ((780, 'CALL K159_SEX', 'CALL V21B3_AFTER'),)),
 ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB', 841): ('d9c673ef8a2a1803ca4e0b524d5090730333166ab5265a8f2016484afb1a7db8',
                                                               ((844, 'CALL K159_SEX', 'CALL V21B3_AFTER'),))}

_PORTS = {'kiss': ('K30_KISS_CANCEL',
          'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/追加ファイル/M_KOJO_K30_関数・お説教ライブラリ.ERB',
          327,
          '7825d85f494959464fa2618ba873e20268a1f37f324dff55622798ce06ab42be'),
 'line': ('K30_D_LINE',
          'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/追加ファイル/M_KOJO_K30_関数・お説教ライブラリ.ERB',
          890,
          'f7b653eccb75a85319dea0041482244152e40657675952def7661db58e5e2041'),
 'clean': ('STELLARIS_CLEAN',
           'ERB/口上・メッセージ関連/個人口上/098 Yorihime [依姫]/依姬 自制/依姬/M_KOJO_K98_相关判定.ERB',
           129,
           '7630251eecd743f447ea4d08f8fc9d3dcab1145d8b433f0600fc17a45e016f1a'),
 'color24': ('M_KOJO_COLOR_K24',
             'ERB/口上・メッセージ関連/個人口上/024 Chen [橙]/橙お試しver/M_KOJO_K24_イベント.ERB',
             71,
             '1d9675c520f53c6130adbd44c6f330957173c643aef52a8ca6e73a0bf3791523'),
 'color37': ('M_KOJO_COLOR_K37',
             'ERB/口上・メッセージ関連/個人口上/037 Okuu [お空]/カウンターお空/M_KOJO_K37_イベント.ERB',
             70,
             '379f1bc6f6d0251726b93efbab85ff28f88f50100d2e79bf7620fbc14bb8934e'),
 'color73': ('M_KOJO_COLOR_K73',
             'ERB/口上・メッセージ関連/個人口上/073 Sekibanki [蛮奇]/蛮奇/M_KOJO_K73_イベント.ERB',
             92,
             'e361825d0fae182093f31b8543c5d6e4f63f3433c78a8ea9e554fce631e18342')}

_CODE = {'after': ('K159_SEX',
           'ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB',
           1391,
           1491,
           '9560f020f732fab903be024a05adefe56c21f4fe9b57c12d058cda876a4530c5'),
 'voice': ('YUKARIAEGIV1',
           'ERB/口上・メッセージ関連/個人口上/026 Yukari [紫]/紫/M_KOJO_K26_性交系コマンド.ERB',
           2449,
           2479,
           '655a0acfaad07e59de55c25a57bdce366011c82a760614bc939386ad956f4d1b'),
 'festival': ('SPECIALDAY_EVENT_K159',
              'ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_イベント.ERB',
              3396,
              3555,
              '34d482acadea351ade922a804db3a6fac4d9c054a456ea4cb726da985c412900'),
 'counter': ('M_KOJO_MESSAGE_COUNTER_K61_12_1',
             'ERB/口上・メッセージ関連/個人口上/061 Mokou [妹紅]/妹紅/M_KOJO_K61_コマンドCOUNTER.ERB',
             273,
             285,
             '788fd609331444b8c90772ad359817ae6e236c53be568cfa80362898455970b2')}


def _site(r):
    return r['path'], r['line']


def qualify(rows, previous, package, retained, runtime):
    # Keep both old labels and their callers intact. A paired suffix is indivisible.
    found = Counter(r['name'].casefold() for r in rows)
    staged, rejected = {}, set()
    for r in rows:
        site = _site(r)
        if site not in _ALIASES:
            continue
        src,dst,h,family = _ALIASES[site]
        k, label = src.casefold(),dst.casefold()
        before = previous.get((r['old_path'],r['old_line']))
        if (r['name']!=src or r['raw_hash']!=h or r['conflict'] or not kc._book(r)
                or r['status'] not in ('added','changed') or k in retained or label in retained
                or found[k]!=1 or found[label]!=int(k==label) or package.labels[label]
                or package.declarations[label.upper()] or label.upper() in package.builtins
                or (k==label and (not before or before['conflict'] or before['actor']!=r['actor']
                    or before['author']!=r['author'] or before['name'].casefold()!=r['key'].casefold()))):
            rejected.add(family)
            continue
        staged[site] = dict(r,name=dst,status='added',old_path=None,old_line=None)
    rejected.update(v[-1] for site,v in _ALIASES.items() if site not in staged)
    result=[]
    for r in rows:
        site=_site(r)
        if site in staged and _ALIASES[site][-1] not in rejected:
            r=staged[site]
            runtime[site]=r['name']
        result.append(r)
    return result


def prepare(new,scope,package,project_in,aliases,rows,unique,retained,rel_ports):
    # Static adapters call the actual retained unit. The counter_ports dependency
    # pass checks every ABI and adds changed targets back to the selection graph.
    out={}
    actual={r['name'].casefold():r for r in rows if r['name'].casefold() in retained}
    def add(tag,body,path,line=1,methods=(),literal=None):
        key='v21b3_'+tag
        if (package.opaque or package.labels[key] or unique[key] or package.declarations[key.upper()]
                or key.upper() in scope.reserved or scope.has_shared(key) or key in rel_ports):
            return
        raw=('\n'*(line-1)+'@'+key.upper()+body+'\n').encode()
        view=replace(scope,methods=frozenset(scope.methods)|set(methods),dialogue_operands=True)
        try:
            u,=project_in(raw,folder=path.rpartition('/')[0],aliases=aliases,symbols=view)
        except (Invalid,ValueError,KeyError):
            return
        if (u.name!=key or u.header.line!=line or u.prefix_calls or u.private or not kc.auxiliary_frame(u)
                or bool(u.method)!=(tag in ('role','dish','kiss')) or len(u.params)!=int(tag=='clean')):
            return
        if literal is not None and (len(u.ops)!=1 or u.ops[0].kind!='return-method' or u.ops[0].value!=literal):
            return
        out[key]=path+'#'+key,raw,u
    for tag,(target,path,line,h) in _PORTS.items():
        k=target.casefold()
        r=actual.get(k)
        if (not r or _site(r)!=(path,line) or r['raw_hash']!=h or r['conflict'] or r['kind']!='auxiliary'
                or unique[k]!=1 or package.labels[k]>1 or r['name']!=target):
            continue
        if tag=='kiss':
            add(tag,'()\n#FUNCTION\nRETURNF '+target+'()',path,methods=(k,))
        else:
            arg='(ARG)' if tag=='clean' else ''
            add(tag,arg+'\nCALL '+target+arg+'\nRETURN RESULT',path)
    for tag,(target,path,line,end,h) in _CODE.items():
        lines=_read(new,path).decode('utf-8-sig').replace('\r\n','\n').replace('\r','\n').split('\n')[line-1:end]
        if not lines or digest(lines)!=h or lines[0].strip()!='@'+target or target.casefold() in retained:
            continue
        body='\n'+'\n'.join(lines[1:])
        methods=()
        if tag=='counter':
            if 'kj98fallstat' not in rel_ports:
                continue
            body=rel.incoming(body.encode(),(61,'妹紅')).decode()
            methods=('kj98fallstat',)
        if tag=='after':
            if 'v21b3_voice' not in out:
                continue
            body=body.replace('CALL YUKARIAEGIV1','CALL V21B3_VOICE')
        add(tag,body,path,line,methods)
    # Typed, side-effect-free constants. The two namespaces happen to use the
    # same index. Role uses only the paired predecessor, never live TARGET.
    if 'festival' in _CODE:
        add('role','()\n#FUNCTION\nRETURNF 158',_CODE['festival'][1],literal=158)
    menu='ERB/Headers/AutoConst_DISH.ERH'
    if re.findall(r'(?m)^#DIM CONST DISH_照烧鱼\s*=\s*(\d+)\b',_read(new,menu).decode('utf-8-sig'))==['158']:
        add('dish','()\n#FUNCTION\nRETURNF 158',menu,literal=158)
    return out


def project(raw,requests,held,scope,ports,projection):
    work=[r for r in requests if r['name'].casefold() not in held and (_site(r) in _SITES or _site(r) in _ALIASES)]
    if not work:
        return raw,scope
    lines=raw.decode('utf-8').split('\n')
    methods=set()
    for r in work:
        pos=_site(r)
        start,end=r['line']-1,r['end']
        if pos in _ALIASES:
            src,dst,h,family=_ALIASES[pos]
            if src!=dst and r['name']==dst and r['raw_hash']==h and r['status']=='added':
                lines[start]=re.sub(r'^(\ufeff?\s*@)'+re.escape(src)+r'(?=\s|\(|;|$)',lambda m:m[1]+dst,lines[start])
                if src==family:
                    for i in range(start+1,end):
                        lines[i]=re.sub(r'^(\s*CALL\s+)'+re.escape(src)+r'_1(?=\s|;|$)',lambda m:m[1]+dst+'_1',lines[i])
            continue
        h,edits=_SITES[pos]
        if r['raw_hash']!=h or r['conflict'] or (r['actor']==158 and not kojo_alternate.identified(projection,r)):
            continue
        if '159 先代/' in r['path'] and (r['actor']!=158 or not kojo_alternate.identified(projection,r)):
            continue
        required={k.casefold() for _,_,dst in edits for k in re.findall('V21B3_[A-Z0-9]+',dst)}
        if not required<=ports.keys():
            continue
        # Depending on the lexical phase, the pinned dish may still be symbolic.
        resolved=[]
        for i,src,dst in edits:
            if not start<i<=end:
                break
            if src=='CASE 158' and lines[i-1].split(';')[0].strip()=='CASE DISH_照烧鱼':
                src='CASE DISH_照烧鱼'
            if src not in lines[i-1]:
                break
            resolved.append((i,src,dst))
        if len(resolved)!=len(edits):
            continue
        for i,src,dst in resolved:
            lines[i-1]=lines[i-1].replace(src,dst)
        methods.update(k for k in required if ports[k][2].method)
    return '\n'.join(lines).encode(),replace(scope,methods=frozenset(scope.methods)|methods)


def wire(incoming,index,frozen,rows,package,unique,retained,declarations):
    # A checked command with inline output has no _1 label in the source. Move
    # its actual operations (including WAIT) to a fresh same-book child. Only
    # the wrapper gets the standard one-shot prelude via dispatch.activate.
    for key,u in tuple(incoming.items()):
        r=index[key]
        if (_site(r) not in _ALIASES or _ALIASES[_site(r)][1]!=r['name'] or not kd._root(r)
                or key in retained or u.params or u.private or u.prefix_calls or u.method or u.issues
                or not u.ops or u.ops[-1].kind!='return' or any(o.kind in ('goto','restart','jump') for o in u.ops)):
            continue
        gate=key.replace('_message_', '_message_messagecheck_',1)
        child=key+'_1'
        if (gate not in incoming or kc._book(index[gate])!=kc._book(r) or unique[child] or package.labels[child]
                or package.declarations[child.upper()] or child in incoming or child in retained or child in declarations):
            continue
        path=r['path']
        extra=path+'#v21b3_body'
        if extra in frozen:
            continue
        page=replace(u,name=child,source_name=u.source_name+'_1')
        at=u.ops[0].at
        parent=replace(u,ops=(Op('call',Call(child,()),at),Op('return',Slot('RESULT',(0,)),u.ops[-1].at)))
        raw,group=frozen[path]
        frozen[path]=raw,tuple(parent if v.name==key else v for v in group)
        frozen[extra]=raw,tuple(page if v.name==key else v for v in group)
        incoming[key],incoming[child]=parent,page
        row=dict(r,path=extra,name=page.source_name,key=r['key']+'_1',kind='auxiliary',implemented=False)
        index[child]=declarations[child]=row
        rows.append(row)
        unique[child]=1


def redirect(r,unit,paint,check,entry):
    # Only after all dispatch.activate peer, selector, priority, check and paint
    # checks. This release shape intentionally omits an explicit TRAIN call.
    spec=_ALIASES.get(_site(r))
    if (not spec or spec[1]!=r['name'] or spec[2]!=r['raw_hash'] or r['status']!='added'
            or check or unit.issues or unit.private or unit.params or unit.method or unit.prefix_calls
            or len(unit.ops)!=2 or unit.ops[0].kind!='call' or unit.ops[0].exact_target
            or unit.ops[0].value!=Call(unit.name+'_1',()) or unit.ops[1].kind!='return'
            or unit.ops[1].value!=Slot('RESULT',(0,))):
        return None
    at=unit.ops[0].at
    actions=tuple(o._replace(at=at,value=Call(paint,()) if o.value==Call('kj98_paint',()) else o.value) for o in entry)
    return replace(unit,ops=(Op('if',kd.origin(unit.name),at),*actions,Op('end',None,at),*unit.ops))


def restrict(roots,planned):
    for _,name,_,_ in _ALIASES.values():
        k=name.casefold()
        if re.search(r'_message_s?com_k\d+_\d+$',k) and k not in planned:
            roots.pop(k,None)
