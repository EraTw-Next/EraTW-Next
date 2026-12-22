"""Release P: pinned private services, edition pairing, and native assistant delivery."""
from collections import Counter
from dataclasses import replace
import re
from . import kojo_calls as kc, kojo_dispatch as kd, kojo_slots, kojo_events, kojo_support, kojo_finish
from .compiler import Op
from .kojo_delta import digest
from .kojo_indices import _read
from .terms import Call, Expr, Format, Invalid, Literal, Method, Slot, Store, calls

PINS = {'assistant_kojo_com312': ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_典龙测试.ERB',
                           99,
                           101,
                           'fc7f2dc5eec4810e9113129aa0d3f69014cdebb0f963daebf90ad1d78542016f'),
 'k159_sex': ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB',
              1391,
              1491,
              '9560f020f732fab903be024a05adefe56c21f4fe9b57c12d058cda876a4530c5'),
 'k30_kiss_cancel': ('ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/追加ファイル/M_KOJO_K30_関数・お説教ライブラリ.ERB',
                     327,
                     349,
                     '7825d85f494959464fa2618ba873e20268a1f37f324dff55622798ce06ab42be'),
 'k77_activity_beinglectured': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB',
                                994,
                                1051,
                                'b135e53ce92267fda406f4632190fda2d1744dc78f29d24009bcb46e146c8368'),
 'k77_activity_fishing': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB',
                          670,
                          777,
                          '79265e08964e7baa980e012728485592b0fb0bd7e7448e08c54b2aacb9006aac'),
 'k77_banquettalk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB',
                     583,
                     585,
                     '106144b22dba790f5444237f0d98dbae82526f8d89d432c63455018bcb306378'),
 'k77_datetalk_withother': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（约会相关）.ERB',
                            523,
                            1083,
                            '6b07a53fcef9d19bd4dddcae782234099ea4763c8f9bfa6df5f22a886c628f55'),
 'k77_kotatsu_sex': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB',
                     1217,
                     1789,
                     '0f3d0b85c341f34ae8e13db58fa0014e2f26df9fb3a0f769851936cab1e9979e'),
 'k77_maintalk_festival': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（工作与节日相关）.ERB',
                           185,
                           1095,
                           'ce38511742a9754302e4a78b25c9f70d7831400c1d36f0dcff4767e10f1c7cd1'),
 'k77_maintalk_location': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                           2,
                           7,
                           '4160aac6a396f57318291189963731db2a6c0ae1d2ed5615a995d89c528519bb'),
 'k77_maintalk_location_0': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             8,
                             525,
                             '0f47944d71e6cf78cd11f60054126a2670ca941e4fb4b2b7add7c7738215536b'),
 'k77_maintalk_location_1': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             526,
                             930,
                             '3c64aec77036ef08031a4a7252353dc7616c04eaec139ffd79554f0f26bc730d'),
 'k77_maintalk_location_10': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                              4731,
                              4738,
                              '95a00122dd0ed2a4ee8dac53ff399db4efa01e55674bca64ba3a8d0f1e1917b3'),
 'k77_maintalk_location_11': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                              4739,
                              4744,
                              '46f73e4d6c575b9c846eeac4b5cd0a44743031344faff93900cce8ac6093ec4a'),
 'k77_maintalk_location_2': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             931,
                             1387,
                             '4e17011a863d7a485f67e8db1e3e7d87febed6209ce3e34645585378a2e2e3de'),
 'k77_maintalk_location_3': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             1388,
                             1884,
                             'b10181d2687e661b10e9408596876f4b8bc35bf159811d69834083b797bcbd11'),
 'k77_maintalk_location_4': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             1885,
                             2637,
                             '4e624830cf026f7d0cf478402743aeda72d08dbc8f69e062fdd207d25626b36e'),
 'k77_maintalk_location_5': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             2638,
                             3070,
                             'a7282bc6e0c6c1e30ba77b1072a799f0a490994a393249fd76c6ee0e070c100c'),
 'k77_maintalk_location_6': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             3071,
                             3694,
                             'bde214764ddc014ce82240a68b340f0f4ef900d0deeee4c14a53154cb88ea7e9'),
 'k77_maintalk_location_7': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             3695,
                             4183,
                             'edef9394c564e03709512a6398a8b5d4234e854c159ce13492bf3e16c3362ba4'),
 'k77_maintalk_location_8': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             4184,
                             4722,
                             'cc89a14037beb8d2092440eeef6cbed40bab4637f6c66e8606f8ecb15f62f5e1'),
 'k77_maintalk_location_9': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB',
                             4723,
                             4730,
                             'e4b5dde12abf93bf9eea027c2038202f9c0ab2b294454e3d39f2a48dcd16013a'),
 'k77_maintalk_withother': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（三人相关）.ERB',
                            2,
                            1928,
                            '0594d35c009bcca3e640ecdd18a76de67929351f240581e1eb3d7cb5d92bb21a'),
 'k77_talkevent_afterdrunk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB',
                              2081,
                              2184,
                              'fc2bde21abc8b088111fbd468a3b880a9bf12b98c3a90b8b7df7f143f6e6b389'),
 'k77_talkevent_goodnight_minoriko': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB',
                                      1790,
                                      2001,
                                      'aaf9c87dc0b64bb0dbdb96f9d165478e340a16a6a284cce68a76a491fa791c7c'),
 'm_kojo_color_k24': ('ERB/口上・メッセージ関連/個人口上/024 Chen [橙]/橙お試しver/M_KOJO_K24_イベント.ERB',
                      71,
                      90,
                      '1d9675c520f53c6130adbd44c6f330957173c643aef52a8ca6e73a0bf3791523'),
 'm_kojo_color_k37': ('ERB/口上・メッセージ関連/個人口上/037 Okuu [お空]/カウンターお空/M_KOJO_K37_イベント.ERB',
                      70,
                      88,
                      '379f1bc6f6d0251726b93efbab85ff28f88f50100d2e79bf7620fbc14bb8934e'),
 'm_kojo_color_k49': ('ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/M_KOJO_K49_イベント.ERB',
                      198,
                      206,
                      '06f8b6c3a99b55dcb354d39004f02482e51830c86021156db7acb8b613dfa0d4'),
 'm_kojo_egg_message_com_k60_300_date_location_specific': ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB',
                                                           300,
                                                           570,
                                                           '188bdbd5c2fe42f84a421c629744db6293c7cfbc774542566ce692e5f3e10b70'),
 'm_kojo_event_com_k14_0_1': ('ERB/口上・メッセージ関連/個人口上/014 Cirno [チルノ]/AA琪露诺/M_KOJO_K14_1_EXTRAEVENT.ERB',
                              186,
                              241,
                              'c00c98382730a80c0c7546716049914054c4a788a0245842c42d33fc95f56674'),
 'm_kojo_event_com_k14_1_0': ('ERB/口上・メッセージ関連/個人口上/014 Cirno [チルノ]/AA琪露诺/M_KOJO_K14_1_EXTRAEVENT.ERB',
                              242,
                              501,
                              'b3ee1e17b5a9a02a42849ed8b6e4ffc7f93922aa2f98209b87c5253af1553a32'),
 'm_kojo_event_k139_panchira': ('ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_イベント.ERB',
                                12490,
                                12569,
                                '0d5a4ac5604cb8695757266d29a4a609d18bf9a41e4760242b9b51faa9b16ad7'),
 'm_kojo_event_k159_child_raising_玩具': ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_育児イベント.ERB',
                                        50,
                                        68,
                                        '4f3c903d226114e4db90ecd55ffb88fb9d08d2984f262809a7e5323d5cf19f17'),
 'm_kojo_event_k25_1': ('ERB/口上・メッセージ関連/個人口上/025 Ran [藍]/藍/M_KOJO_K25_イベント.ERB',
                        479,
                        977,
                        'f715dc33884d52502f23443f056f6905d5bee259cf2d617ee17eb44a26aa66dc'),
 'm_kojo_event_k25_valentine': ('ERB/口上・メッセージ関連/個人口上/025 Ran [藍]/藍/M_KOJO_K25_特殊事件.ERB',
                                253,
                                255,
                                '85b757473f325decdc4b446dce731c41ff1e4dd3e74c3fd55216c9dadeccdd8d'),
 'm_kojo_message_com_k11_67': ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_性交系コマンド.ERB',
                               1435,
                               1439,
                               '32a16f8e1ec037dd6c039e0d5ad77ee00a21806466654d22cb7b83cd695f16e1'),
 'm_kojo_message_com_k11_67_1': ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_性交系コマンド.ERB',
                                 1440,
                                 1683,
                                 '1858ea73cbe89464d257e10e02979a2b67ece6c89ab091441b019857b70c44a8'),
 'm_kojo_message_com_k13_615': ('ERB/口上・メッセージ関連/個人口上/013 Daiyousei [大妖精]/大妖精/M_KOJO_K13_日常系コマンド.ERB',
                                3606,
                                3609,
                                '3acef7ff51ead19c05e8cb5ce9c4f456859a013b2e5464efcb9f138103d3d405'),
 'm_kojo_message_com_k13_615_1': ('ERB/口上・メッセージ関連/個人口上/013 Daiyousei [大妖精]/大妖精/M_KOJO_K13_日常系コマンド.ERB',
                                  3610,
                                  3660,
                                  'd21c6a317ed9532f4f940d69b21fee0fdc62fbf7bba480fe7da878be985d0a5b'),
 'm_kojo_message_com_k13_615_摩多罗事件与星屑加笔': ('ERB/口上・メッセージ関連/個人口上/013 Daiyousei [大妖精]/大妖精/M_KOJO_K13_摩多罗事件相关.ERB',
                                           1068,
                                           1217,
                                           'bca9bf59ac3f6555b05873f1f14b006a0526c92cd2a1a8dd18406a05dce4316f'),
 'm_kojo_message_com_k140_312_2': ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_典龙测试.ERB',
                                   102,
                                   214,
                                   '6e7d29abedc9a0d4d3154c4f48468c273a3d59b9e4155f0ba62e5a6c016b2660'),
 'm_kojo_message_com_k159_60': ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB',
                                7,
                                11,
                                '1c22f95501ced8248fcb6c8b639683e65dd253421db8655207445a1b188f2b6d'),
 'm_kojo_message_com_k159_60_1': ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB',
                                  12,
                                  201,
                                  '30db5f797a86b1f020248f3758b188aabe4e777bfabad392777e846e1719783e'),
 'm_kojo_message_com_k159_61': ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB',
                                202,
                                207,
                                '3b20bae7528fdb16721505c5f60d023c78046cc8dac2dd5d2e8f8e8b331f1d1b'),
 'm_kojo_message_com_k159_65': ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB',
                                642,
                                647,
                                '9175c317b5d88c0fbc4a440e4d87eb998d30235f2df2394864c63875b4b28f52'),
 'm_kojo_message_com_k159_67': ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB',
                                777,
                                782,
                                'd9b29edc935631b2a7ca202206743be130ce74d50f2fbca3814c92baea67cbfb'),
 'm_kojo_message_com_k159_68': ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_性交系コマンド.ERB',
                                841,
                                846,
                                'd9c673ef8a2a1803ca4e0b524d5090730333166ab5265a8f2016484afb1a7db8'),
 'm_kojo_message_com_k159_danmaku': ('ERB/口上・メッセージ関連/個人口上/159 先代/M_KOJO_K1[]_弾幕勝負.ERB',
                                     5,
                                     363,
                                     '428f3d9b3c6c7486041df46571fa56d777dcaf10a39e8aadff1f4c7a9445947b'),
 'm_kojo_message_com_k1_188': ('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢/M_KOJO_K1_コマンド.ERB',
                               11446,
                               11449,
                               'd30a577680d1da562dbd5fd07bd38c8c0bd4b6ef80eae0bcf25015e9edd5b452'),
 'm_kojo_message_com_k1_188_1': ('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢/M_KOJO_K1_コマンド.ERB',
                                 11450,
                                 11511,
                                 '0cb5a3c485cc8df5f5f0de83e2a1af4f9c54cf222c883048f305816be9ffc123'),
 'm_kojo_message_com_k42_412': ('ERB/口上・メッセージ関連/個人口上/042 Hatate [はたて]/はたて/M_KOJO_K42_日常系コマンド.ERB',
                                15247,
                                15250,
                                'c67de16c5c66cdc966620a6c579f8d8303d4047ea2327c8b9b4dd73f4521e92d'),
 'm_kojo_message_com_k42_412_1': ('ERB/口上・メッセージ関連/個人口上/042 Hatate [はたて]/はたて/M_KOJO_K42_日常系コマンド.ERB',
                                  15251,
                                  15352,
                                  'b097d5e890baac72f5eec210ed07386408c0e45bc9240f80149b8cdff48f2516'),
 'm_kojo_message_com_k47_12_1': ('ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_愛撫系コマンド.ERB',
                                 874,
                                 915,
                                 'cef68e047b1956acae32f70c2e4ec2b8de2bf33c435a2014a9b1d8e2361c00a6'),
 'm_kojo_message_com_k47_331_1': ('ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_日常系コマンド.ERB',
                                  815,
                                  883,
                                  'b4548e77eec59109af3b441e9a11835907b2316fa77e0c139ac7e7fea069fe07'),
 'm_kojo_message_com_k47_415_1': ('ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_日常系コマンド.ERB',
                                  2033,
                                  2046,
                                  '463a4fc5c89ea125ff115cf81dfc1bd8a3928ffa2b3221868a65ce268d24b99b'),
 'm_kojo_message_com_k77_300': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB',
                                31,
                                38,
                                '8735d888b49bb96e0057457271827195cd3bf5124fd1367275e4648bf4a385f4'),
 'm_kojo_message_com_k77_300_1': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB',
                                  39,
                                  79,
                                  '375e0d0c443a464d21da42a0fec6b18d51d162b4a5a5090d3f7249e31fd3f315'),
 'm_kojo_message_com_k77_368': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB',
                                5219,
                                5222,
                                'f808f470ba6fd6e9943469288c78fec165c98f70efea22b4879e17404068ac00'),
 'm_kojo_message_com_k77_368_1': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB',
                                  5223,
                                  5323,
                                  'a5b2da504fa42d967f585d5a4d1582eca121b264efdc02d999c5da497f7a6625'),
 'm_kojo_message_com_k79_21_1': ('ERB/口上・メッセージ関連/個人口上/079 Hina [雛]/eraTW用鍵山雛口上/M_KOJO_K79_愛撫系コマンド.ERB',
                                 1724,
                                 1847,
                                 '626fe82a6048c10b9f67f5d1aef3e713769309da2be7a4657a5a53addd41d2df'),
 'm_kojo_message_custom_scom_k140_21_2': ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_自定义派生指令.ERB',
                                          758,
                                          766,
                                          '52ea4f9df8d5aa13948000c37984531da316c707dec4944006b01edb55e96717'),
 'm_kojo_message_insert_first_k9': ('ERB/口上・メッセージ関連/個人口上/009 Yumemi [夢美]/夢美/M_KOJO_K9_性交系コマンド.ERB',
                                    1820,
                                    1833,
                                    '7429422f3b19dd24110fc696e7be1a287fa5db006a2e3270e101f24cb573527c'),
 'm_kojo_message_scom_k140_10_2': ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_派生コマンド.ERB',
                                   1119,
                                   1129,
                                   'ab3fdce8fe825725429d4affa18ef6bd20f51c591c4bd5c41353fe3908b383bd'),
 'm_kojo_message_scom_k140_11_2': ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_派生コマンド.ERB',
                                   1169,
                                   1179,
                                   '9b547bc93d9e467871f44add70175a6706a83d59268a25e87d70091796738fd8'),
 'm_kojo_message_scom_k140_9_2': ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_派生コマンド.ERB',
                                  1068,
                                  1078,
                                  '1889b91411db638119a0c43d8c1bc317bd68e11eb4c6e523e703436243f2ab84'),
 'm_kojo_message_scom_k30_16_2': ('ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_派生コマンド.ERB',
                                  1967,
                                  2135,
                                  '68b37528a6e37ccc6f65600ac7f8451b584502779d7150a370d1a13c64407889'),
 'm_kojo_message_scom_k47_13_1': ('ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_派生コマンド.ERB',
                                  739,
                                  780,
                                  'acd5b1498e42f442446579b018505fab4837d592c000bf36aa0b1073ea923001'),
 'm_kojo_nk_message_com_k49_300': ('ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉_试制口上v0.053/一般/M_KOJO_K49_310_会话.ERB',
                                   18,
                                   29,
                                   'e3ad75444017ad9ae842775c8e47df9fba0020a180d90c79d3ea7e504b3aac35'),
 'm_kojo_假酒自制_message_com_k66_21_1': ('ERB/口上・メッセージ関連/個人口上/066 Yuyuko [幽々子]/幽幽子 假酒自制版/M_KOJO_K66_1_愛撫系コマンド.ERB',
                                      1607,
                                      1674,
                                      '999e66a6925fd4ff36b75190ca320d25975e1372ac61ba4bb4198b787e60ab46'),
 'm_kojo_假酒自制_message_com_k66_22_1': ('ERB/口上・メッセージ関連/個人口上/066 Yuyuko [幽々子]/幽幽子 假酒自制版/M_KOJO_K66_1_愛撫系コマンド.ERB',
                                      1679,
                                      1717,
                                      'c3acda8411da964225067c99d75826e951022b2d165f62adb6610d941c987475'),
 'm_kojo_吧友火焔猫燐制作_event_k36_1': ('ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_イベント.ERB',
                                 1074,
                                 3998,
                                 'd038397553552c030e03e5b07cfc6d9eee714dede11e4bf40a5cda9912a381c4'),
 'm_kojo_吧友火焔猫燐制作_event_k36_7': ('ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_イベント.ERB',
                                 6882,
                                 7174,
                                 '8966751579d22cb30bb672137aaf434b88095b625156f90bcc62b24caab0dd8f'),
 'm_kojo_少女之梦_message_com_k1_302_1': ('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_日常系コマンド.ERB',
                                      1393,
                                      2162,
                                      '39107e33a8d725b70f46ee1e2bab26a384b7800f3286a12fa95a0aff6484fd62'),
 'yukariaegiv1': ('ERB/口上・メッセージ関連/個人口上/026 Yukari [紫]/紫/M_KOJO_K26_性交系コマンド.ERB',
                  2449,
                  2479,
                  '655a0acfaad07e59de55c25a57bdce366011c82a760614bc939386ad956f4d1b')}
SHADOWS = {'m_kojo_message_com_k13_615': (('ERB/口上・メッセージ関連/個人口上/【13】大妖精/M_KOJO_K13_日常系コマンド.ERB', 3647, 13),
                                ('ERB/口上・メッセージ関連/個人口上/【18】莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_コマンド.ERB', 8926, 18)),
 'm_kojo_message_com_k13_615_1': (('ERB/口上・メッセージ関連/個人口上/【13】大妖精/M_KOJO_K13_日常系コマンド.ERB', 3652, 13),
                                  ('ERB/口上・メッセージ関連/個人口上/【18】莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_コマンド.ERB', 8931, 18)),
 'm_kojo_message_com_k1_188': (('ERB/口上・メッセージ関連/個人口上/【1】霊夢/M_KOJO_K1_コマンド.ERB', 12891, 1),
                               ('ERB/口上・メッセージ関連/個人口上/【79】eraTW用鍵山雛口上/M_KOJO_K79_性交系コマンド.ERB', 2308, 79)),
 'm_kojo_message_com_k1_188_1': (('ERB/口上・メッセージ関連/個人口上/【1】霊夢/M_KOJO_K1_コマンド.ERB', 12896, 1),
                                 ('ERB/口上・メッセージ関連/個人口上/【79】eraTW用鍵山雛口上/M_KOJO_K79_性交系コマンド.ERB', 2313, 79)),
 'm_kojo_message_com_k42_412': (('ERB/口上・メッセージ関連/個人口上/【110】サグメ(轻添加）/M_KOJO_K110_日常系コマンド .ERB', 2746, 110),
                                ('ERB/口上・メッセージ関連/個人口上/【42】はたて/M_KOJO_K42_日常系コマンド.ERB', 15365, 42)),
 'm_kojo_message_com_k42_412_1': (('ERB/口上・メッセージ関連/個人口上/【110】サグメ(轻添加）/M_KOJO_K110_日常系コマンド .ERB', 2751, 110),
                                  ('ERB/口上・メッセージ関連/個人口上/【42】はたて/M_KOJO_K42_日常系コマンド.ERB', 15370, 42))}
SENDERS = {'com312': ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_典龙测试.ERB',
            99,
            101,
            'fc7f2dc5eec4810e9113129aa0d3f69014cdebb0f963daebf90ad1d78542016f'),
 'scom10': ('ERB/コマンド関連/SCOMF/SCOMF10 ダブル素股.ERB', 313, 316, '4bc4976474f3df9353d678c7913a32fc930b9194241ac15c86caff1b9375c2f3'),
 'scom11': ('ERB/コマンド関連/SCOMF/SCOMF11 ダブルパイズリ.ERB', 331, 334, 'a99da4162b47b4377add6fed4b5cfabbab971cd5eb01840f26825bc87108e1ad'),
 'scom16': ('ERB/コマンド関連/SCOMF/SCOMF16 アナル交互挿入.ERB', 411, 414, 'b1e9d4387c478b4a8fd40a9d4b2d377413c5ec39b2fb72bcd9337ece795d0feb'),
 'scom9': ('ERB/コマンド関連/SCOMF/SCOMF9 ダブルフェラ.ERB', 346, 349, '16e9b26548fb8a2cba10ecdb2b97822a3ecbcfafbcdd071a05b5f608c5cec5ac')}


def _pin(r):
    return (r['path'], r['line'], r['end'], r['raw_hash'])


def _source(new, site):
    path,a,b,h = site
    lines = _read(new,path).decode('utf-8-sig').replace('\r\n','\n').replace('\r','\n').split('\n')[a-1:b]
    return lines if lines and digest(lines)==h else []


def _empty(lines):
    # The legacy procedure boundary (Process.ScriptProc.cs) assigns RESULT=0.
    # Never apply that rule to a missing function, a method, or a partial skip.
    skip = False
    for line in lines[1:]:
        text = line.partition(';')[0].strip().upper()
        if text=='[SKIPSTART]' and not skip:
            skip = True
        elif text=='[SKIPEND]' and skip:
            skip = False
        elif text and (not skip or text.startswith(('[SKIP','@'))):
            return False
    return not skip


def prepare(new,scope,package,project_in,aliases):
    ports = {}
    def add(tag,site,body,methods=(),method=False,params=''):
        key = 'v22p_'+tag
        if (package.opaque or package.labels[key] or package.declarations[key.upper()]
                or key.upper() in scope.reserved or scope.has_shared(key)):
            return
        path,line = site[:2]
        raw = ('\n'*(line-1)+'@'+key.upper()+params+'\n'+body+'\n').encode()
        view = replace(scope,methods=frozenset(scope.methods)|set(methods),dialogue_operands=True)
        if method:
            view=kc.helper_symbols(view,[(key,raw)])
        try:
            u, = project_in(raw,folder=path.rpartition('/')[0],aliases=aliases,symbols=view)
        except (Invalid,ValueError,KeyError):
            return
        if (u.name==key and len(u.params)==int(bool(params)) and not u.prefix_calls
                and bool(u.method)==method and kc.auxiliary_frame(u)):
            ports[key] = path+'#'+key,raw,u

    # Topological order matters: B3 tried to assemble AFTER before VOICE.
    for tag,key in [('voice','yukariaegiv1'),('after','k159_sex'),('color49','m_kojo_color_k49')]:
        site=PINS[key]
        lines=_source(new,site)
        if not lines or lines[0].strip().casefold()!='@'+key:
            continue
        body='\n'.join(lines[1:])
        if tag=='after':
            if 'v22p_voice' not in ports:
                continue
            body=body.replace('CALL YUKARIAEGIV1','CALL V22P_VOICE').replace('FIRSTTIME(SELECTCOM)','FIRSTTIME(TOSTR(SELECTCOM))')
        add(tag,site,body,('firsttime',) if tag=='after' else ())
    add('role',PINS['k159_sex'],'#FUNCTION\nRETURNF 158',method=True)
    for tag,key in [('kiss','k30_kiss_cancel'),('color24','m_kojo_color_k24'),('color37','m_kojo_color_k37')]:
        if not _source(new,PINS[key]):
            continue
        if tag=='kiss':
            # Both IFRAND operands are evaluated by the original expression,
            # including the short-circuit. Do not delegate to another edition.
            body='\n'.join(_source(new,PINS[key])[1:])
            for word,bit in (('污渍_愛液',0),('污渍_阴茎',1),('污渍_精液',2),('汚渍_肛門',3),('汚渍_破瓜血',6)):
                body=body.replace(word,str(1 << bit))
            add(tag,PINS[key],body,method=True)
        else:
            add(tag,PINS[key],'CALL '+key.upper()+'\nRETURN RESULT')
    for key in ('m_kojo_event_k25_valentine','k77_banquettalk','k77_activity_fishing'):
        lines=_source(new,PINS[key])
        if lines and lines[0].strip().casefold()=='@'+key and _empty(lines):
            add(key,PINS[key],'RETURN 0')
    constants=_read(new,'ERB/DIM.ERH').decode('utf-8-sig')
    poses=dict(re.findall(r'(?im)^#DIM\s+CONST\s+(SET_[PCMBA])\s*=\s*(\d+)\b',constants))
    for kind,site in SENDERS.items():
        lines=_source(new,site)
        if not lines or lines[0].strip().casefold()!='@assistant_kojo_'+kind:
            continue
        body='\n'.join(lines[1:]).replace('CALL KOJO_MESSAGE_SEND(', 'CALL KFE_SEND(')
        body=re.sub(r'\bSET_[PCMBA]\b',lambda m:poses.get(m[0],m[0]),body)
        pose=kojo_support._POSE_CALL['master_pose']
        body=body.replace('MASTER_POSE(',pose.upper()+'(')
        add('emit_'+kind,site,body,(pose,))
    # Scope the handoff to the synchronous SOURCE_CHECK call. A negative
    # argument is a query; zero disarms before any assistant can call back.
    add('phase',SENDERS['scom9'],
        '#FUNCTION\n#DIM V22P_ACTIVE_SCOM\nSIF ARG >= 0\n    V22P_ACTIVE_SCOM = ARG\nRETURNF V22P_ACTIVE_SCOM',
        method=True,params='(ARG)')
    return ports


def project(raw,requests,held,scope,ports):
    work=[r for r in requests if r['name'].casefold() not in held and not r['conflict'] and _pin(r) in _SITES]
    if not work:
        return raw,scope
    lines=raw.decode('utf-8').split('\n')
    methods=set()
    for r in work:
        original=_SITES[_pin(r)]
        if original.startswith('m_kojo_') and '_k159_' in original:
            if r['actor']!=158 or r['author']!='先代' or r['name'].casefold()!=original.replace('_k159_','_k158_'):
                continue
        for i in range(r['line'],r['end']):
            code,sep,comment=lines[i].partition(';')
            if not code.strip():
                continue
            if r['actor']==158:
                for tag,target in [('after','K159_SEX'),('voice','YUKARIAEGIV1')]:
                    if 'v22p_'+tag in ports:
                        code=re.sub(r'^(\s*CALL\s+)(?:'+target+'|V21B3_'+tag.upper()+r')(?=\s*$)',r'\1V22P_'+tag.upper(),code)
                if 'v22p_role' in ports and original.endswith(('_danmaku','_玩具')):
                    methods.add('v22p_role')
                    code=code.replace('V21B3_ROLE()','V22P_ROLE()').replace('[[先代]]','V22P_ROLE()')
                    # The lexer may already have resolved the name. Only the
                    # actor operand moves; child index and equipment stay live.
                    if original.endswith('_玩具'):
                        code=re.sub(r'((?:CHILDNAME|TALENT):)(?:159|158):',r'\1(V22P_ROLE()):',code)
                    else:
                        code=re.sub(r'((?:ALCOHOL_FACE|PANTS_GET)\(\s*|PANTSNAME\(EQUIP:下半身下着２,\s*)(?:159|158)(?=\s*[,\)])',
                                    r'\1V22P_ROLE()',code)
            elif (original=='m_kojo_message_com_k11_67_1' and 'v22p_kiss' in ports
                  and ('K30_KISS_CANCEL()' in code or 'V21B3_KISS()' in code)):
                code=code.replace('K30_KISS_CANCEL()','V22P_KISS()').replace('V21B3_KISS()','V22P_KISS()')
                methods.add('v22p_kiss')
            elif _mode(original) in SENDERS:
                code=code.replace('TFLAG:現在のTARGET','TFLAG:104').replace('TFLAG:SKIPASSIKOJO','TFLAG:302')
            elif r['actor']==36:
                for n in ('24','37','49'):
                    if 'v22p_color'+n in ports:
                        code=re.sub(r'^(\s*)CALL(?:FORM)?\s+(?:M_KOJO_COLOR_K|V21B3_COLOR)'+n+r'(?=\s*$)',r'\1CALL V22P_COLOR'+n,code)
            elif r['actor'] in (25,77):
                match=re.fullmatch(r'(\s*CALL\s+)(M_KOJO_EVENT_K25_VALENTINE|K77_BANQUETTALK|K77_ACTIVITY_FISHING)(\s*)',code)
                if match and 'v22p_'+match[2].casefold() in ports:
                    code=match[1]+'V22P_'+match[2]+match[3]
                if original=='k77_talkevent_afterdrunk' and i+1==2136:
                    code=code.replace('CFLAG:77:ONCE_LIVING_INYOURHOME','CFLAG:77:1003')
                if original=='k77_maintalk_location_2' and i+1 in (1031,1032):
                    code=code.replace('P209八桥的房间','209')
            lines[i]=code+sep+comment
    return '\n'.join(lines).encode(),replace(scope,methods=frozenset(scope.methods)|methods)


_SITES={v:k for k,v in PINS.items()}
_PARENTS={k for k in SHADOWS if not k.endswith('_1')}
_WIND='m_kojo_event_k139_panchira'


def qualify(rows,previous,old,build,package,retained):
    # Only expose the scanner-paired prior coordinate. The two original records
    # remain installed until the *pair* is selected. install() isolates the
    # wrong-character copy without deleting its body or moving a legacy file.
    counts=Counter(r['name'].casefold() for r in rows)
    current={r['name'].casefold():r for r in rows if counts[r['name'].casefold()]==1}
    defs={key:[] for key in SHADOWS}
    for path,group in build.files.items():
        for u in group:
            if u.name in defs:
                defs[u.name].append((path,u))
    for parent in _PARENTS:
        pair={parent,parent+'_1'}
        if pair & retained or package.opaque:
            continue
        matches={}
        for key in pair:
            r=current.get(key)
            targets=defs[key]
            shadow='v22p_legacy_'+key
            if (not r or _pin(r)!=PINS[key] or r['conflict'] or r['status']!='changed'
                    or package.labels[key]!=len(targets) or len(targets)!=2 or package.labels[shadow]
                    or counts[shadow] or package.declarations[shadow.upper()]):
                break
            coords={(p,u.header.line) for p,u in targets if not u.method and not u.params and not u.issues}
            if coords!={(p,n) for p,n,_ in SHADOWS[key]} or len(coords)!=2:
                break
            pos=r['old_path'],r['old_line']
            prior=previous.get(pos)
            if (pos not in coords or not prior or prior['actor']!=r['actor'] or prior['author']!=r['author']
                    or not all(previous[x]['conflict'] and previous[x]['actor']!=r['actor'] for x in coords-{pos})):
                break
            matches[key]=next((p,u) for p,u in targets if (p,u.header.line)==pos)
        if matches.keys()==pair:
            old.update(matches)
    out=[]
    for r in rows:
        if (_pin(r)==PINS[_WIND] and counts[_WIND]==1 and r['status']=='added' and _WIND in old
                and package.labels[_WIND]==1 and _WIND not in retained):
            path,u=old[_WIND]
            prior=previous.get((path,u.header.line))
            if (prior and prior['actor']==139 and prior['status']=='removed' and not prior['conflict']
                    and prior['name']==r['name'] and not u.method and not u.params and not u.issues):
                r=dict(r,status='changed',old_path=path,old_line=u.header.line)
        out.append(r)
    return out


def redirect(r,unit,paint,check,entry):
    # Fallback of kojo_dispatch.activate only after normal author, peer, check
    # and palette proofs. These dispatchers intentionally omit TRAIN_MESSAGE.
    if (unit.name not in _PARENTS or _pin(r)!=PINS[unit.name] or check or not paint
            or unit.method or unit.params or unit.private or unit.prefix_calls or unit.issues or len(unit.ops)!=2):
        return None
    call,ret=unit.ops
    if (call.kind!='call' or call.exact_target or call.value!=Call(unit.name+'_1',())
            or ret.kind!='return' or ret.value!=Slot('RESULT',(0,))):
        return None
    at=call.at
    prologue=tuple(o._replace(at=at,value=Call(paint,()) if o.value==Call('kj98_paint',()) else o.value) for o in entry)
    return replace(unit,ops=(Op('if',kd.origin(unit.name),at),*prologue,Op('end',None,at),call,ret))


def conditional(r,owner,selector,prefix,unique,package):
    key=r['name'].casefold()
    return (key.startswith('k77_') and PINS.get(key)==_pin(r) and r['kind']=='auxiliary'
            and kc._book(r)==kc._book(owner) and prefix==('','_')
            and kojo_slots.conditional_prefixes(owner,selector)==prefix
            and unique['m_kojo_color_k77']==1 and not unique['m_kojo__color_k77']
            and not package.labels['m_kojo__color_k77'])


def wire(incoming,index,frozen,rows,old,package,unique,retained):
    # Preserve a miss outside the exact release table. The input operand is
    # the actual MAIN_MAP read, never a guessed current room or static default.
    key='k77_maintalk_location'
    u=incoming.get(key)
    if not u or key in retained or _pin(index[key])!=PINS[key] or len(u.ops)!=1:
        return
    op,=u.ops
    if op.kind!='try-form' or not isinstance(op.value,Format) or len(op.value.fragments)!=2:
        return
    stem,value=op.value.fragments
    if not isinstance(stem,str) or stem.casefold()!=key+'_' or not isinstance(value,(Slot,Method)):
        return
    targets={key+'_'+str(i) for i in range(12)}
    if any(k not in targets and re.fullmatch(key+r'_\d+',k) for k in set(unique)|set(package.labels) if unique[k] or package.labels[k]):
        return
    if any(unique[k]!=1 or package.labels[k] or k not in incoming or _pin(index[k])!=PINS[k]
           or kc._book(index[k])!=kc._book(index[key]) or incoming[k].method or incoming[k].params for k in targets):
        return
    # Use a single SELECT, including when MAIN_MAP is a live method.
    ops=[Op('select',value,op.at)]
    for i in range(12):
        ops.append(Op('case',(i,),op.at))
        ops.append(Op('call',Call(key+'_'+str(i),()),op.at))
    ops.append(Op('end-select',None,op.at))
    incoming[key]=replace(u,ops=tuple(ops))
    path=index[key]['path']
    raw,group=frozen[path]
    frozen[path]=raw,tuple(incoming[key] if v.name==key else v for v in group)


# The private dispatcher is the existing release KFE_SEND. It retains live
# speaker selection, gag/time/role gates, target save/restore and the exact
# dynamic participant suffix. Its own verifier checks the full TRY envelope.
_OUTER=Format(('ASSISTANT_KOJO_',Slot('LOCALS',(0,)),Slot('LOCAL',(0,))))


def _outer(u):
    if u and not u.method and not u.params and not u.issues:
        sites=[o for o in u.ops if o.kind=='try-form' and o.value==_OUTER]
        if len(sites)==1:
            return sites[0]


_SKIP=Slot('TFLAG',(302,))
_SIDE=Slot('TFLAG',(50,))
_COMMAND=Slot('SELECTCOM',(0,))
_PHASE='v22p_phase'
_UNSET = Expr('-', (1,))


def _main(source):
    # A real normal command, not a generic TRY or the separate SCOM61 site.
    if not source or source.name!='source_check' or source.issues:
        return None
    hits=[op for op in source.ops if op.at.line==kd._CALLERS['source_check'][1]
          and op.kind=='call' and op.value==Call('kojo_message_send',(
              Literal('COMMAND'),_UNSET,Slot('TARGET',(0,)),_UNSET,_UNSET))]
    if len(hits)==1:
        return hits[0]


def _source_hook(units):
    source=units.get('source_check')
    if not source or source.issues:
        return None
    for name in ('send_assistant_kojo','com_send_assistant_kojo'):
        if (_outer(units.get(name)) and any(o.kind=='call' and o.value==Call(name,()) for o in source.ops)):
            return name
    if _outer(source) or _main(source):
        return 'source_check'


def _mode(key):
    match=re.search(r'_message_(s?com)_k(30|140)_(\d+)_2$',key)
    if match:
        return match[1]+match[3]


def _emit(u,mode):
    if not u or u.issues or u.method or u.params:
        return False
    speaker=Slot('TFLAG',(103,)) if mode=='com312' else Slot('LOCAL',(0,))
    send=[o for o in u.ops if o.kind=='call' and isinstance(o.value,Call) and o.value.name=='kfe_send']
    if len(send)!=1 or send[0].value.args!=(Literal('COMMAND_ASSISTANT'),_UNSET,speaker,_UNSET,_UNSET):
        return False
    if mode=='com312':
        return send[0].at.line==101 and any(o.at.line==100 and o.kind in ('if','if-flag') for o in u.ops)
    first=u.ops[0]
    return (first.kind=='store' and first.value.dest==speaker and isinstance(first.value.value,Method)
            and first.value.value.name==kojo_support._POSE_CALL['master_pose']
            and first.value.value.args==({'scom9':4,'scom10':2,'scom11':5,'scom16':7}[mode],1,1))


def roots(roots,session,incoming,index,old,edges,known):
    # After b4.assistants. Never let an unbound helper become a public root.
    for p in _PARENTS:
        child=p+'_1'
        if p not in session.train_callers or child not in edges.get(p,()) or child not in edges:
            roots.pop(p,None)
        roots.pop(child,None)
    live=None
    for k in ('m_kojo_message_com_k158_'+str(n) for n in (61,65,67,68)):
        if k not in session.train_callers or k not in edges or k in session.retained:
            continue
        if live is None:
            live=kojo_events._commands(session.old)&kojo_events._commands(session.new)
        u=incoming.get(k)
        if (not u or k.rsplit('_',1)[1] not in live or session.train_callers[k][2]!=k+'_1'
                or _pin(index[k])!=PINS[k.replace('_k158_','_k159_')] or len(u.ops)<4):
            continue
        # The displayed event belongs to the parent after the silent page.
        tail=u.ops[-4:]
        if (all(o.kind=='call' and o.value==Call(name,()) for o,name in
                zip(tail,(kd.TRAIN,k+'_1','v22p_after'))) and tail[-1].kind=='return'
                and tail[-1].value==Slot('RESULT',(0,)) and {'v22p_after',k+'_1'}<=edges[k]
                and 'v22p_voice' in edges.get('v22p_after',set())):
            roots[k]={k}
    pending={}
    basis={k:old[k][1] for k in ('source_check','send_assistant_kojo','com_send_assistant_kojo') if k in old}
    outer=_source_hook(basis)
    for k,u in incoming.items():
        mode=_mode(k)
        if not mode or mode not in SENDERS or _pin(index[k]) not in _SITES or k in session.retained:
            continue
        if k in session.assistant_sites:
            # Existing fully witnessed routes remain subject to B4's final check.
            continue
        roots.pop(k,None)
        port='v22p_emit_'+mode
        if (not outer or mode not in old or k not in edges or port not in edges
                or 'kfe_send' not in edges[port] or 'kfe_send' not in edges
                or u.method or u.params or not kc.auxiliary_frame(u) or not index[k]['implemented']
                or index[k]['kind']!='event' or not _emit(known.get(port),mode)):
            continue
        if mode=='com312' and '312' not in (kojo_events._commands(session.old)&kojo_events._commands(session.new)):
            continue
        fallback=outer=='source_check' and not _outer(basis[outer])
        if fallback and (old[outer][0]!=kd._CALLERS[outer][0] or _PHASE not in edges):
            continue
        roots[k]={k,port,_PHASE} if fallback else {k,port}
        pending[k]=(outer,mode,port)
    return pending


def _guard(mode):
    tag,number=re.fullmatch(r'(s?com)(\d+)',mode).groups()
    return Expr('&&',(Expr('==',(Slot('LOCALS',(0,)),Literal(tag.upper()))),
                      Expr('==',(Slot('LOCAL',(0,)),int(number)))))


def _live(mode):
    if mode=='com312':
        return Expr('&&',(Expr('!',(_SIDE,)),Expr('==',(_COMMAND,312))))
    # SELECTCOM 381 overrides a regular side command in the release.
    return Expr('&&',(Expr('!=',(_COMMAND,381)),Expr('==',(_SIDE,int(mode[4:])))))


def _handoff(u, modes):
    # A legacy wrapper may perform its own second TRY after saving the page
    # result. Defer just that tail during the corresponding SOURCE command.
    # Direct calls and other turns still execute the complete original tail.
    if not u.name.startswith('m_kojo') or len(u.ops)<7 or u.issues:
        return u
    mode='scom'+u.name.rsplit('_',1)[-1]
    if mode not in modes or not kojo_finish.participant(u,u.ops[-3]):
        return u
    at=u.ops[-7].at
    active=Expr('==',(Method(_PHASE,(_UNSET,)),int(mode[4:])))
    return replace(u,ops=(*u.ops[:-7],Op('if',active,at),
                          Op('return',Slot('RESULT',(0,)),at),Op('end',None,at),*u.ops[-7:]))


def _delivery(op,items):
    # SELECT once after COMMAND. Unlike a sequence of independent IFs a
    # callback changing SELECTCOM/TFLAG cannot start a second delivery.
    at=op.at
    actions=[Op('store',Store(_SKIP,0),at),Op('call-method',Method(_PHASE,(_SIDE,)),at),
             op,Op('call-method',Method(_PHASE,(0,)),at),Op('if',Expr('!',(_SKIP,)),at)]
    for mode,port in sorted(items.items()):
        actions.extend((Op('if',_live(mode),at),Op('call',Call(port,()),at),Op('else',None,at)))
    actions.pop()  # no final ELSE; unhandled modes leave the main result alone
    actions.extend(Op('end',None,at) for _ in range(len(items)+1))
    return tuple(actions)


def install(build,selected,package,sites):
    # Run immediately after _merge, before native binding. Keep the original
    # outer TRY and its miss behavior on all other numbers, including custom.
    files=dict(build.files)
    groups={}
    for key,(outer,mode,port) in sites.items():
        if key in selected:
            if port not in selected or 'kfe_send' not in selected:
                raise Invalid('v22p-emitter-closure')
            groups.setdefault(outer,{})[mode]=port
    for outer,items in groups.items():
        (path,u),=[(p,v) for p,g in files.items() for v in g if v.name==outer]
        op=_outer(u)
        if not op and (main:=_main(u)) is not None:
            if _PHASE not in selected:
                raise Invalid('v22p-missing-phase')
            i=u.ops.index(main)
            updated=replace(u,ops=(*u.ops[:i],*_delivery(main,items),*u.ops[i+1:]))
            files[path]=tuple(updated if v is u else v for v in files[path])
            if any(mode.startswith('scom') for mode in items):
                for p,group in files.items():
                    if any('_message_scom_k' in v.name for v in group):
                        files[p]=tuple(_handoff(v,items) for v in group)
            continue
        if not op:
            raise Invalid('v22p-assistant-anchor')
        i=u.ops.index(op)
        actions=[]
        for mode,port in sorted(items.items()):
            actions.extend((Op('if',_guard(mode),op.at),Op('call',Call(port,()),op.at),Op('else',None,op.at)))
        actions.append(op)
        actions.extend(Op('end',None,op.at) for _ in items)
        updated=replace(u,ops=(*u.ops[:i],*actions,*u.ops[i+1:]))
        files[path]=tuple(updated if v is u else v for v in files[path])
    for parent in _PARENTS:
        pair={parent,parent+'_1'}
        if not selected.intersection(pair):
            continue
        if not pair<=selected or any(package.labels[k]!=2 for k in pair):
            raise Invalid('v22p-incomplete-pair:'+parent)
        # Only the two legacy declarations still at the pinned foreign sites
        # can move. Preserve their internal parent→child CALL under private IDs.
        for k in (parent,parent+'_1'):
            oldsites={(p,n) for p,n,actor in SHADOWS[k] if actor!=int(re.search(r'_k(\d+)_',k)[1])}
            (path,u),=[(p,v) for p,n in oldsites for v in files[p] if v.header.line==n and v.name==k]
            new='v22p_legacy_'+k
            if package.labels[new]:
                raise Invalid('v22p-legacy-collision')
            ops=tuple(o._replace(value=Call('v22p_legacy_'+parent+'_1',()))
                      if k==parent and o.kind=='call' and o.value==Call(parent+'_1',()) and not o.exact_target else o for o in u.ops)
            moved=replace(u,name=new,source_name=new.upper(),ops=ops)
            files[path]=tuple(moved if v is u else v for v in files[path])
            package.labels[k]-=1
            package.labels[new]+=1
    return replace(build,files=files)


def verify(files,sites,selected,owners,chains):
    # A private dispatch is invisible to _bound_chains' external-file filter.
    # Return only the live leaves proven via SOURCE_CHECK and BOTH bound TRYs.
    pending=sites.keys() & selected
    if not pending:
        return set()
    names={'source_check','kojo_active_info','kfe_send'}|pending
    for k in pending:
        outer,mode,port=sites[k]
        names.update((outer,port,mode))
    units={u.name:u for group in files.values() for u in group if u.name in names}
    if units.keys()!=names or any(v.issues for v in units.values()):
        raise Invalid('v22p-unbound-emitter')
    send=units['kfe_send']
    targets=[o for o in send.ops if o.at.line==1135 and o.kind=='try-form']
    if (len(targets)!=1 or not any(o.kind=='call' and isinstance(o.value,Call) and o.value.name=='kojo_active_info'
            and 1097<o.at.line<1135 for o in send.ops)):
        raise Invalid('v22p-assistant-selector')
    selectors={n for o in units['kojo_active_info'].ops if o.kind.startswith('try') for n,steps in o.routes or () if steps is not None}
    for k in pending:
        outer,mode,port=sites[k]
        ops=units[outer].ops
        native=_outer(units[outer])
        if not native:
            main=_main(units[outer])
            installed={m:p for key,(o,m,p) in sites.items() if key in pending and o==outer}
            if main is None or _PHASE not in selected:
                raise Invalid('v22p-source-command')
            start=ops.index(main)-2
            delivery=_delivery(main,installed)
            if start<0 or ops[start:start+len(delivery)]!=delivery:
                raise Invalid('v22p-command-handoff')
        if (_source_hook(units)!=outer or not _emit(units[port],mode) or owners.get(k) not in selectors
                or not any(o.kind=='call' and o.value==Call(port,()) and i and ops[i-1].kind=='if'
                           and ops[i-1].value==(_guard(mode) if native else _live(mode)) for i,o in enumerate(ops))
                or (k,()) not in (targets[0].routes or ())):
            raise Invalid('v22p-unbound-assistant:'+k)
    return pending
