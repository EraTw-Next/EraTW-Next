"""Native V22T. Private candidate fields only. V uses the same family records."""
from dataclasses import replace
import re
from . import kojo_calls as kc, kojo_finish_a as fa, kojo_touch as touch
from .kojo_indices import _read
from .compiler import lower
from .terms import Invalid, Slot, _index_shadowed

_SITES={'m_kojo_少女之梦_event_k1_wedding_preparations': (1, '灵梦-少女之梦', 'ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_MARRIAGE.ERB', 75, 'c5f60dbc97aa7859767993ae99ececa4ee18f545b1cf4f14eb865bfdebb41e52'), 'm_kojo_少女之梦_event_k1_wedding': (1, '灵梦-少女之梦', 'ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_MARRIAGE.ERB', 215, 'c1dd16bc1efc2dd9cab31743fb0e4b9ed0175efb0808197ae8f20a0f0607349e'), 'm_kojo_三妖精_event_k5_aftertrain_end': (5, '幻想乡最完美的三妖精', 'ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_NATIVE.ERB', 71, 'b45fcd0590284185218d3d48e7ed2dda04d394b1963b34279d3d094fce109c43'), 'm_kojo_三妖精_message_custom_com_k5_1': (5, '幻想乡最完美的三妖精', 'ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_日常系コマンド.ERB', 20252, '069ab98b9604e69343cf725946c77c73cf0c0827cf32babf1c47aa8a64891762'), 'm_kojo_三妖精_event_k6_family26_progress': (6, '幻想乡最完美的三妖精', 'ERB/口上・メッセージ関連/個人口上/006 Luna [ルナ]/幻想乡最完美的三妖精/M_KOJO_K6_イベント.erb', 5276, 'a464be87c37ab178dccd89c4dadb811c0134323c570374afbba3aa51ae53ec94'), 'm_kojo_三妖精_message_custom_com_k6_1': (6, '幻想乡最完美的三妖精', 'ERB/口上・メッセージ関連/個人口上/006 Luna [ルナ]/幻想乡最完美的三妖精/M_KOJO_K6_日常系コマンド.erb', 19737, '21bbf8a5c132fcb5413664de96cbf3c20035f228bb339d4289b5699122c52d3a'), 'm_kojo_三妖精_message_custom_com_k7_1': (7, '幻想乡最完美的三妖精', 'ERB/口上・メッセージ関連/個人口上/007 Star [スター]/幻想乡最完美的三妖精/M_KOJO_K7_日常系コマンド.erb', 23906, '8451e12712844167eb0aabdd87994583dcf98c47a7861bbb7b5ce56ab2a5c549'), 'm_kojo_message_com_k9_330': (9, '夢美', 'ERB/口上・メッセージ関連/個人口上/009 Yumemi [夢美]/夢美/M_KOJO_K9_セクハラコマンド.ERB', 544, '9983168783af0657a55fc081e8a108baf7e14c26bd4d98d398d98b0b4799312f'), 'm_kojo_message_com_k9_330_1': (9, '夢美', 'ERB/口上・メッセージ関連/個人口上/009 Yumemi [夢美]/夢美/M_KOJO_K9_セクハラコマンド.ERB', 548, 'c0073d77083c3a36d6b07af30b919bb8df728c513a9052e1a830ba5d6f573ca2'), 'k11_ze': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_FUNC.ERB', 116, '577e89fbcb4c5cf81ead6146d7c3d6fa164b2809a9a6677e2f0ed5949d2323f8'), 'm_kojo_event_k11_aftertrain_end': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_FUNC.ERB', 2861, 'db7dd4246a7c148ab1854cbbf15c58904a136fc193f0cb0736f904982f81e647'), 'm_kojo_event_k11_2': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_イベント.ERB', 1170, '436feb4437fd72a5468513203dc908a326dff238dd7d942d6024581f65ea202b'), 'm_kojo_event_k11_22': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_イベント.ERB', 3713, '17500d8665b02a09278c9424d1ec2f92af0a9d1e04d09d2cfce1cfd3442c02db'), 'm_kojo_event_k11_24': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_イベント.ERB', 4177, 'a57b84657194a78068515b3c44cd2b1b2f5e020813b273b28923e1c51f147e79'), 'm_kojo_message_com_k11_192': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_コマンド.ERB', 1133, 'adbd7dc2d9bc7b3033b7fee1906e831e93ae9a04b6c69b595c9209afff023fcc'), 'm_kojo_message_com_k11_192_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_コマンド.ERB', 1137, '949db13df5c3a057504ef7d7ef72b6433a6f4540f3a3c3d272ca23bf6dcfd5cb'), 'm_kojo_message_com_k11_88_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_奉仕系コマンド.ERB', 828, 'b439395837d544503d10fb2afc51c54d7b690599964d1c9bf0779fce503f14bb'), 'm_kojo_message_com_k11_89': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_奉仕系コマンド.ERB', 840, '1523636a11c1e2a487118dc9d7bba7f51c3966c9fed42556357ee20a03580671'), 'm_kojo_message_com_k11_89_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_奉仕系コマンド.ERB', 845, '219f23a58ab9b2f3c1966a20b1d0e21757609ed7872be3f2cd387e2d335ad381'), 'm_kojo_message_com_k11_11': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_愛撫系コマンド.ERB', 1788, 'e1124c9c821e4045e0d7296c7fdb043fbd2ccac0a95ab27a1d3c973a14275234'), 'm_kojo_message_com_k11_11_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_愛撫系コマンド.ERB', 1792, '64b5c2e4c33fc6825745d990f5185da2d6aab31318fa8a883fade0eb41721439'), 'm_kojo_message_com_k11_350': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 2530, 'dddc32aa7e0a0fe987b3069b352d7f8917bf02b01b955317502e51b81fc0e205'), 'm_kojo_message_com_k11_350_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 2535, '29bcf53421c327bc1d0143275d0088b57cb8321e8b386b1a43efe279be08cb07'), 'm_kojo_message_com_k11_421': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 3911, '7c8b559755e39fe5ced568983dd4ec0c419bb8a235bf9bea4796e29de25da610'), 'm_kojo_message_com_k11_421_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 3916, '79e662994783dbc37d11ddcf1551e0d528bfac005fa85929704665efb5e567f6'), 'm_kojo_message_com_k11_356': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 4848, 'ac19cef23e23d2a6c1cef286f4db0a7b84f7c721ab049011c0ec96a1211cd708'), 'm_kojo_message_com_k11_356_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 4853, '5388962990eccc9bd20b25d0b490117e4da32d6910233bfa6dff31cdb5d0b600'), 'm_kojo_message_scom_k11_17': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_派生コマンド.ERB', 836, '81072077b698130e3ea054389934167c35fc50cefaeb0afe8cbced16bfb77dd2'), 'm_kojo_message_scom_k11_19': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_派生コマンド.ERB', 883, '2030b8782a200bb937e2c1b16759f699628c7b93eaf985edc815b232e82590c0'), 'm_kojo_message_palamcng_b_k11': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_絶頂.ERB', 13, '89b61efe4c3342d94e5429ddb68829652ca7a7aa8bdf67c8da19209e353ea407'), 'm_kojo_message_palamcng_a_k11_1': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_絶頂.ERB', 1152, '65b364cbdf432b50e675be5b463c8bfa0f9e178e4985da6f392cde0ac0ca76e9'), 'm_kojo_eng01_event_k15_1': (15, 'TW咲夜逆輸入版', 'ERB/口上・メッセージ関連/個人口上/015 Sakuya [咲夜]/TW咲夜逆輸入版/M_KOJO_K15_イベント.ERB', 620, '323c5efc0ba309b6e208732142b9ef6ff236ef67f3affdeca4f1a37e4ad07130'), 'm_kojo_别人版_message_com_k23_301': (23, '妖夢別人改変版', 'ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖夢別人改変版/M_KOJO_K23_1_日常系コマンド.ERB', 609, '97b276e8daf2281f7878bd8ade3113c142255a5481c7fdc52e62b31eeededee0'), 'm_kojo_别人版_message_com_k23_301_1': (23, '妖夢別人改変版', 'ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖夢別人改変版/M_KOJO_K23_1_日常系コマンド.ERB', 613, '30631eba31f7bca4c0a79f0c4380a5b000228ffb049fc966c18e9abab086ca86'), 'm_kojo_event_k27_1': (27, 'リグル', 'ERB/口上・メッセージ関連/個人口上/027 Wriggle [リグル]/リグル/M_KOJO_K27_イベント.ERB', 514, 'acae8fd57abaf77c38a1d15136685ec11051b3c0290d9c5f416a19cc2e88c9e3'), 'm_kojo_魅影之花_event_k59_1': (59, '魅影之花', 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_事件系.ERB', 914, 'c06d2445609a8c93e16a68b316f9d19027f9160a95dae507865d0669c694e35e'), 'm_kojo_魅影之花_message_com_k59_300': (59, '魅影之花', 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_日常系.ERB', 23, '4b7defe824331db66ea09987ef02a93c4d7c0c0ecae1083c69e2df9823ac1711'), 'm_kojo_魅影之花_message_com_k59_300_1': (59, '魅影之花', 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_日常系.ERB', 33, 'cd70777e13cca98317ae83c7431ffff6079d75d5c77290ad427059c1867c3100'), 'm_kojo_egg_event_k60_fairy_prank': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_CUSTOM_EVENTS.ERB', 49, '30e3a699a8f4fa1e3f8c18f2cdf6ead4be96e7e69d77209d43d2288ba087c303'), 'm_kojo_egg_encounter_k60': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 515, 'ca4a527dedc379263d2f68a6d920d59fff2504f634b6ce5c916e251c07d73e9d'), 'm_kojo_egg_event_k60_2': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 2390, '9ca1d92614ed1349ecfe15879d1d9e2da0552122bb9b2296b2da13134709b127'), 'm_kojo_egg_event_k60_15': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 4854, '7584f306940f6358285d3f88f6dad49786bede87ce4b2540315f6bbc2d413ac7'), 'm_kojo_egg_event_k60_24': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 7394, 'd0e117fde51a73bee1f5859ce26a94daa2ff32df9becc005d134105c60af6ad6'), 'm_kojo_egg_event_k60_aftertrain_end': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 9617, 'b0cac5557814ef75fc2b3fa3a1c2118e418f58f55b3ebee20e66f1c086b33995'), 'm_kojo_egg_message_palamcng_c_k60': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_コマンド.ERB', 1658, '369e9bb19433814a078e20f1b8791aa84d3e72a9cf9cc4aff4483ed5564d902b'), 'm_kojo_egg_message_com_k60_300': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 22, '0b873108418753eb349b849380262eb558260693d2dbc0c078e5a48f31cb2490'), 'm_kojo_egg_message_com_k60_300_1': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 29, '534eda6f57c593ed00843e1fea3b78d0b048445b22b5bdd2f99e9264c4712943'), 'm_kojo_egg_message_com_k60_300_date': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 131, '5e6c7c8579c6cdcac82776dc443aa68f45a1ffe509c491588b1fc60502473747'), 'm_kojo_egg_message_com_k60_300_sleep': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 571, '9537bb7c558cd3365ef660181482b758ed9bb2aceb35af1029b3a5c8a5d8cf18'), 'm_kojo_egg_message_com_k60_300_bath': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 658, '96b0298fd9f3e47e7acdc9a3fd80d868da587fe37f6546680974754be72078a0'), 'm_kojo_egg_message_com_k60_300_drunk': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 695, 'dbc728c10da9174fcc7cca4cff3baf1f1140e6dd1a4ee8db8933930207657a35'), 'm_kojo_egg_message_com_k60_300_other': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 1956, '73f10187495007194cfc38a4ff002be9d49352dcec7d28664e821790af9b346d'), 'm_kojo_egg_message_com_k60_306': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 3926, '261a2d9df9cf2877f271aea80a9ce719ef5b05afb9b2018eb7da272b1a794148'), 'm_kojo_egg_message_com_k60_306_1': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 3930, 'ac4f1d9f5003354c90972b67180949e9fa0a390a745ed38dace2c35ac63590f7'), 'm_kojo_egg_message_com_k60_332': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 4484, '9166c48e7612abc8126d5e4493604d19b4c2b08b6e648c948dd713a89f971f04'), 'm_kojo_egg_message_com_k60_332_1': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 4488, 'f2210ca06485f4e0dfc35e8a943b6f2f2ee0a3b0d425e1d6272a8796556b621e'), 'm_kojo_egg_message_com_k60_333': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 4703, '5e3878ace16339e7408afe09c29c98a51ee7786a773e0f0879617ce8de423803'), 'm_kojo_egg_message_com_k60_333_1': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 4707, '585023fb85982af2afee6bb1a0dd39f77d2256dcdcddc557ff1a5ce67bf31a0a'), 'm_kojo_event_k63_2': (63, '影狼', 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_イベント.ERB', 777, '604bef3734688102e7eb8b7af2ee9b3c73c34006af666faa2d5698e622ad27dd'), 'm_kojo_message_com_k63_350': (63, '影狼', 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 1257, '1bb2446eb5e93e5f0239f14eef3ab1ca622e593bb4bb170682bc0b1b60bfeab7'), 'm_kojo_message_com_k63_350_1': (63, '影狼', 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 1262, 'ce1da2cfb035c0c9ea77dab00d3a19716575f690973381db1273165e6c379609'), 'm_kojo_message_com_k63_414': (63, '影狼', 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 2133, 'c7b9422e3176205805e58673b3e85663be82e9cc45ad09526c8d212f154fce61'), 'm_kojo_message_com_k63_414_1': (63, '影狼', 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 2138, '63f746945574510c05b89c680b5360b5486cd6c2f67f3359d852209378653cc9'), 'm_kojo_message_com_k63_415': (63, '影狼', 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 2169, 'f0267cbbeae8748770811fa2b3c89d30cb48662afa407c381cf65294703fe2bd'), 'm_kojo_message_com_k63_415_1': (63, '影狼', 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 2174, '78c3635c070f5a721de03804a491e7d12c47e85df41fc904032b18f383365c67'), 'k63_devour': (63, '影狼', 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_独自関数.ERB', 1984, '1a845eed3f848af905f87cc8762a6edf4da760683417aa33bf9d08d362bf9dd0'), 'm_kojo_event_k67_31': (67, 'TWけね', 'ERB/口上・メッセージ関連/個人口上/067 Keine [慧音]/TWけね/M_KOJO_K67_イベント.ERB', 6194, 'c9eef7d5a0202e51c266ac66aba6dd9d14b2ca8b35ff13b09653ca77a96001c3'), 'm_kojo_幽香南风天_event_k68_wedding_preparations': (68, '幽香南风天', 'ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_MARRIAGE.ERB', 97, '13edc27ec9d8781e918ceabbf3f2d1e45f8fcbb0d279c618aefa13183036457e'), 'm_kojo_不太孤高_event_k73_31': (73, 'TW赤蛮奇', 'ERB/口上・メッセージ関連/個人口上/073 Sekibanki [蛮奇]/TW赤蛮奇/M_KOJO_K73_1_イベント.ERB', 7087, 'b382068574581dbd3ede73e4f9c75b2b866bf308826a641c385d1c72950f4817'), 'm_kojo_event_k77_eventcomend': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENTCOM.ERB', 11, '74ef76d8e4ade5ae57952d5370dfae548b3ad9a1c995a54b60ee20c907e81431'), 'm_kojo_event_k77_3': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 1936, 'ca3c7f26d10e33b1ca2e8e54564a60e371c5720b61fc9e69409722055c5ad0f7'), 'm_kojo_message_custom_com_k77_100': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_自定义系指令.ERB', 38, '0a4dd2c47da0ea41c7a9f904f987dc8354779bbd952743f39f01f0dbc2263299'), 'm_kojo_message_custom_com_k77_100_1': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_自定义系指令.ERB', 42, '1c3d1717acc1fd90f633ef37d5e1f7920839dbcf683d5d8c95e1beae25e94553'), 'm_kojo_message_custom_com_k77_101': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_自定义系指令.ERB', 602, 'a7d62365d683fc2f6d023eb7d661c3c5cbcef5ba926753bcd3e4a2732a777a30'), 'm_kojo_message_custom_com_k77_101_1': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_自定义系指令.ERB', 606, 'a9524ccf475a165a88b9511a78ca403f989f87b1a6acc722752ab53f3c12faad'), 'm_kojo_message_com_k82_436': (82, 'メリー', 'ERB/口上・メッセージ関連/個人口上/082 Maribel [メリー]/メリー/M_KOJO_K82_日常系コマンド.ERB', 2983, '7038725b300129427463a0ba075c3aca9e1abaeceb80d8a57b7fb8db5913211f'), 'm_kojo_message_com_k82_436_1': (82, 'メリー', 'ERB/口上・メッセージ関連/個人口上/082 Maribel [メリー]/メリー/M_KOJO_K82_日常系コマンド.ERB', 2987, 'dd99627ca5b414d2efe9a0116a3d59e4e53e004cbfc78cc916c7fec66b00c3b8'), 'm_kojo_message_com_k82_660': (82, 'メリー', 'ERB/口上・メッセージ関連/個人口上/082 Maribel [メリー]/メリー/M_KOJO_K82_日常系コマンド.ERB', 3769, '0676b4821ed8f5cae784ef9de881778dfd571472c6487280c25ab808d3ba1d72'), 'm_kojo_message_com_k82_660_1': (82, 'メリー', 'ERB/口上・メッセージ関連/個人口上/082 Maribel [メリー]/メリー/M_KOJO_K82_日常系コマンド.ERB', 3773, 'ca263d35b82675265e3cb9f9f27ab6cf71775ce1105b9900754fa54333216adf'), 'm_kojo_egg_event_k120_24': (120, '阿吽海外版', 'ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_イベント.ERB', 2728, 'c113c0f7ff11322fbbbaa0def13fe14462d9f33a21531b216a9b7c784e3283d4'), 'm_kojo_egg_event_k120_25': (120, '阿吽海外版', 'ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_イベント.ERB', 2823, 'deea50f9258a08de50a04c62996e145ed83d470f113cbbea6de0796f5135ad6f'), 'm_kojo_米歇尔制口上_message_com_k125_danmaku': (125, '米歇尔制口上', 'ERB/口上・メッセージ関連/個人口上/125 Joon [女苑]/米歇尔制口上/M_KOJO_K125_弾幕勝負.ERB', 40, '954cfc7e0d23535cb1597777229ec92ec632a39b700ee2827324521f8fa88305'), 'm_kojo_event_k128_2': (128, 'Urumi', 'ERB/口上・メッセージ関連/個人口上/128 Urumi [潤美]/Urumi/M_KOJO_K128_events.ERB', 1934, 'cdd16b2e1ce9e6b271f420b08c3a3a61ac9a90c8cac73dea844e4881b3744026'), 'm_kojo_event_k139_1': (139, '典', 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_イベント.ERB', 2039, 'b92cc62a5101b4aefdf687a1edddf94a93814235d788ec181d4b4a21b02d44b6'), 'm_kojo_event_k140_wedding_preparations': (140, '夜空的碎片龙', 'ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_MARRIAGE.ERB', 88, '088f8d485f506e8319dc95487d819d4b91e445fe38f827d90d4959cdb8daeaec'), 'm_kojo_event_k140_custom_wedding': (140, '夜空的碎片龙', 'ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_MARRIAGE.ERB', 186, '763ef2f821348dafad1feb25c875894e93a43e997a224db6ce8214e8bce9e7d3'), 'm_kojo_message_custom_scom_k140_12': (140, '夜空的碎片龙', 'ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_自定义派生指令.ERB', 479, '027c8fef8617fa44d7771946877978996b32c889523d1416935f4b7315db0a32'), 'm_kojo_message_custom_scom_k140_12_2': (140, '夜空的碎片龙', 'ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_自定义派生指令.ERB', 550, 'e8bf9805dbd7150b6a3a7b9a988330616d5fc824752aea6cf848cb303b13809b'), 'm_kojo_message_custom_scom_k140_21': (140, '夜空的碎片龙', 'ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_自定义派生指令.ERB', 709, 'ef5d63e9598ca035a87591fe55f5a1dd4727c67da63a9925a0efd45b2a4640e1'), 'm_kojo_message_com_k142_304': (142, 'Momoyo', 'ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_everyday_commmands.ERB', 1003, 'd236253f36c4ce3a1c7e989371f907b371f9283c7850860c4552ae3f71b2e2ff'), 'm_kojo_message_com_k142_304_1': (142, 'Momoyo', 'ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_everyday_commmands.ERB', 1007, 'dcc5a0cb15851b9ad4d603e645309ec4bc9a1e9804f2be54fb116f4d4e2a3f08'), 'm_kojo_message_com_k143_300': (143, '尤魔', 'ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_日常系コマンド.ERB', 16, '5298438f81f705cd2e913ecacb895b20886abae37ac0c995ca42977e321d267d'), 'm_kojo_message_com_k143_300_1': (143, '尤魔', 'ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_日常系コマンド.ERB', 23, '496bf0060c9a266f968143347229d466d3a078acad7cfb454a9c3dba9a2bfc18'), 'yuma_affiliation_talk': (143, '尤魔', 'ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_日常系コマンド.ERB', 645, '1e06e3b4140af4a41e16c215af45e273b362c45fa55fcf079c1d7be66145a741'), 'm_kojo_encounter_k151': (151, 'YuugenMagan', 'ERB/口上・メッセージ関連/個人口上/151 YuugenMagan [ユウゲンマガン]/YuugenMagan/M_KOJO_K151_イベント.ERB', 241, 'f7a103c570b61cebd5678d1766930a98503fbd9a46f2ab86ecae2fe848f5c087')}
_WRITER='m_kojo_egg_message_palamcng_c_k60'
_READER='m_kojo_egg_event_k60_aftertrain_end'


def _ours(r):
    return not r.get('conflict') and _SITES.get(r['name'].casefold()) == (
        r['actor'],r['author'],r['path'],r['line'],r['raw_hash'])


def writers(active,new,has_route):
    # This child has a real dispatched PALAMCNG_C site and a non-textual
    # effect. It is not a root. KFA still requires the literal event writer.
    rows={r['name'].casefold():r for r in active if _ours(r)}
    if _WRITER not in rows or _READER not in rows or not has_route(_WRITER):
        return set()
    r=rows[_WRITER]
    block=_read(new,r['path']).decode('utf-8-sig').splitlines()[r['line']-1:r['end']]
    live=[s.partition(';')[0].strip() for s in block if s.partition(';')[0].strip()]
    if (live[-1:] == ['CALLF SET_CEVENT("ParseePleaseKeepItDown")'] and len(live)>1
            and live[-2].startswith('SIF GROUPMATCH(K60_ATTITUDE(), 0, 1) && GROUPMATCH(')
            and 'OMANEKIBEYA(), 940)' in live[-2] and live[-2].count('NOWEX:')==6):
        return {_WRITER}
    return set()


def events(field_a,incoming):
    # Called immediately before field_a.attach. Both sites then participate
    # in the ordinary KFA literal writer check, not just method resolution.
    from .terms import calls, Literal
    for key,name in ((_READER,'kfa_cevent'),(_WRITER,'kfa_set_cevent')):
        u=incoming.get(key)
        if u and not u.issues and any(c.name==name and c.args and c.args[0]==Literal('ParseePleaseKeepItDown')
                for op in u.ops for c in calls(op.value)):
            field_a.active.add(key)


def decl(new):
    header=_read(new,fa.COUNTERS[:-1]+'H').decode('utf-8-sig')
    if not all(re.search(r'(?m)^#DIM CONST PREGNANCY_'+name+r'\s*=\s*'+str(i)+r'\b',header)
               for i,name in enumerate(('NORMAL','LITTERS','EGGS','CLUTCH'))):
        raise Invalid('V22T pregnancy type table')
    # FAMILY: pending count, type, birth events, latest delivered count,
    # nesting days, hyperfertility, recovered flag. OPT: expanded, internal
    # hatching, twins %, triplets %, day increment minus one.
    return (b'#DIM SAVEDATA CHARADATA V22T_FAMILY, 7\n'
            b'#DIM SAVEDATA V22T_OPT, 5\n')


def prepare(new,scope,package,project_in,aliases):
    if package.opaque or not scope.native or not scope.engine_ordered or not scope.headers_known or scope.kojo_base:
        return {}
    result={}
    def add(key,path,src,argc,kind):
        if package.labels[key] or package.declarations[key.upper()] or _index_shadowed(key.upper(),scope):
            return
        raw=src.encode()
        view=kc.helper_symbols(scope,[(key,raw)])
        try:
            group=project_in(raw,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=view)
        except Invalid:
            return
        if len(group)==1:
            u,=group
            if (u.name==key and u.method and u.returns==kind and len(u.params)==argc and not u.prefix_calls
                    and kc.auxiliary_frame(u)):
                result[key]=path+'#'+key,raw,u

    # These display methods read the existing BIRTH/child-care counters,
    # never the number of conceptions or the last delivery's size.
    style='ERB/ビジュアル関連/STYLE_EFFECTS.ERB'
    ordinal=fa._block(_read(new,style).decode('utf-8-sig'),'ORDINAL')
    if ordinal.startswith('@ORDINAL(ARG)'):
        add('v22t_ordinal',style,ordinal.replace('@ORDINAL','@V22T_ORDINAL',1),1,'str')
    misc='ERB/fromEN/MISC.ERB'
    table=_read(new,'ERB/fromEN/VARSET.ERH').decode('utf-8-sig')
    # Default cardinal, lower case. Local words keep the display independent
    # of save layout and also handle a parent caring for multiple families.
    def words(label):
        block=table.partition('#DIMS CONST '+label+' =')[2].partition('}')[0]
        return re.findall(r'"([a-z]*)"',block)
    small,tens=words('nCountUnderTwenty'),words('nCountTens')
    if len(small)==20 and len(tens)==10:
        number=fa._block(_read(new,misc).decode('utf-8-sig'),'NUM_COUNT')
        head=number.partition('IF (ARG % 100) < 20')[0]
        if head.startswith('@NUM_COUNT(') and 'ELSEIF ARGS != "num"' in head:
            head=head.partition('LOCALS =')[2].partition('ELSEIF ARGS != "num"')[0]
            head=head.replace('nCountUnderTwenty:', 'LOCALS:').replace('nCountTens:', 'LOCALS:')
            head=head.replace('LOCALS:(ARG/10000)','LOCALS:(20 + ARG/10000)')
            # LOCALS:0 is the output. All dynamic small indices in the
            # thousands and hundreds clauses are positive when accessed.
            init=''.join(f'LOCALS:{i} = {v}\n' for i,v in enumerate(small+tens) if i and v)
            body='@V22T_NUMBER(ARG)\n#LOCALSIZE 1\n#LOCALSSIZE 30\n#FUNCTIONS\n'+init+'LOCALS =\n'+head
            body+="""ENDIF
ENDIF
IF ARG % 100 == 0
    SIF !STRLENS(LOCALS)
        RETURNF "zero"
ELSEIF ARG % 100 < 20
    LOCALS += LOCALS:(ARG % 100)
ELSE
    LOCALS += LOCALS:(20 + (ARG % 100) / 10)
    SIF ARG % 10
        LOCALS += "-" + LOCALS:(ARG % 10)
ENDIF
RETURNF LOCALS
"""
            add('v22t_number',misc,body,1,'str')
    src=_read(new,fa.COUNTERS).decode('utf-8-sig')
    if scope.has_shared('V22T_FAMILY') and scope.has_shared('V22T_OPT'):
        aware=fa._block(src,'BABYMULTIAWARE')
        if 'WithChildCount > 1' in aware and 'PREGNANCY_EGGS && FLAG:EGGNANCY' in aware:
            aware=aware.replace('@BABYMULTIAWARE','@V22T_AWARE').replace('CFLAG:Character:WithChildCount','V22T_FAMILY:Character:0')
            aware=aware.replace('TALENT:Character:PREGNANCY_TYPE','V22T_FAMILY:Character:1').replace('PREGNANCY_EGGS','2').replace('FLAG:EGGNANCY','V22T_OPT:1')
            add('v22t_aware',fa.COUNTERS,aware,1,'int')
        if all(x in scope.shared and scope.shared[x].size==11 for x in ('CHILDNAME','CHILD_BIRTHDATE')):
            # This host stores one active conception date, including for a
            # litter. Equal progress entries advance the source counter once.
            total=fa._block(src,'TOTAL_CONCEPTION_COUNT')
            if 'CHILD_BIRTHDATE:Character:LOCAL > LastNumber' in total and ' > 19)' in total:
                part=total.split('LastNumber = 1000000',1)[0]
                part=part.replace('@TOTAL_CONCEPTION_COUNT','@V22T_TOTAL').replace('MAXCHILD','10')
                part=part.replace('CFLAG:Character:子供人数','CFLAG:Character:912').replace('CFLAG:Character:WithChildCount','V22T_FAMILY:Character:0')
                part+='IF V22T_FAMILY:Character:0 && (All || GROUPMATCH(V22T_FAMILY:Character:1,2,3) || CFLAG:Character:903 > 19)\nConceptionCount += 1\nENDIF\nRETURNF ConceptionCount\n'
                add('v22t_total',fa.COUNTERS,part,2,'int')
    # Native _text_arguments converts numeric by-value method arguments in
    # place to TOSTR. The K82 call supplies 1 as ARGS, NOT as ARG. Specialize
    # only this literal; the live switch and both source return paths remain.
    path=_SITES['k11_ze'][2]
    text=fa._block(_read(new,path).decode('utf-8-sig'),'K11_ZE')
    header=_read(new,path.rpartition('/')[0]+'/M_KOJO_K11_TR.ERH').decode('utf-8-sig')
    if ('TOSTR' in package.builtins and scope.sum_sizes.get('CFLAG',0)>1091
            and re.search(r'(?im)^#DIM\s+CONST\s+K11EN_ZE\s*=\s*1091\b',header)
            and text.startswith('@K11_ZE(ARGS, ARG, ARG:1)') and text.count('CASE "')==1
            and 'CASE "daze"' in text and text.count('CASEELSE')==1 and 'ELSEIF ARG == 5' in text):
        arm=text.partition('CASEELSE')[2].partition('ENDSELECT')[0].strip()
        tail=text.rpartition('\nELSE\n')[2].partition('ENDIF')[0].strip() if '\nELSE\n' in text else ''
        if not tail:
            m=re.search(r'(?m)^\s*ELSE\s*\n\s*(RETURNF [^\r\n]+)\s*\n\s*ENDIF',text)
            tail=m[1] if m else ''
        if 'SIF !CFLAG:11:K11EN_ZE' in arm and tail.startswith('RETURNF ') and tail.endswith('+ LOCALS'):
            arm=arm.replace('CFLAG:11:K11EN_ZE','CFLAG:11:1091')
            add('v22t_ze_one',path,'@V22T_ZE_ONE()\n#FUNCTIONS\n'+arm+'\n'+tail+'\n',0,'str')
    return result


def _joins(part,scope):
    # Seven-, eight- and nine-pair IFRAND forms; keep even the standalone
    # closing parenthesis and every conditional/interval in source order.
    code=[s.partition(';')[0].strip() for s in part]
    for i,x in enumerate(code):
        if x!='{' or i+1>=len(code) or not re.match(r'SELECTCASE (?:KFA_)?IFRAND\(',code[i+1]):
            continue
        end=next((j for j in range(i+2,len(code)) if code[j]=='}'),None)
        if end is None or '{' in code[i+1:end]:
            continue
        expression=' '.join(code[i+1:end])
        if expression.count('(')!=expression.count(')') or not expression.endswith(')'):
            continue
        opt='VAR_OR_DEFAULT("MORELOVER")'
        if opt in expression:
            if scope.has_shared('MORELOVER') or scope.constant('MORELOVER') is not None:
                expression=expression.replace(opt,'MORELOVER')
            else:
                # Same absent-variable default as KFA.no_morelover.
                expression=expression.replace(' || '+opt,'')
        expression=expression.replace('SELECTCASE IFRAND(','SELECTCASE KFA_IFRAND(')
        part[i:end+1]=['',expression]+['']*(end-i-1)


def project(raw,requests,held,scope,ports):
    lines=None
    methods,texts=set(),set()
    for r in requests:
        key=r['name'].casefold()
        if key in held or not _ours(r):
            continue
        if lines is None:
            lines=raw.decode('utf8').split('\n')
        start,end=r['line']-1,r['end']
        part=lines[start:end]
        if key=='yuma_affiliation_talk':
            _joins(part,scope)
            methods.add('kfa_ifrand')
        for n,s in enumerate(part):
            if key=='m_kojo_egg_message_com_k60_306_1' and 'v22t_ordinal' in ports and '%ORDINAL(' in s:
                s=s.replace('%ORDINAL(EXP:出産経験)%','%V22T_ORDINAL(EXP:81)%')
                texts.add('v22t_ordinal')
            if key=='m_kojo_event_k11_24' and 'v22t_number' in ports and '%NUM_COUNT(' in s:
                s=s.replace('%NUM_COUNT(CFLAG:11:育児人数)%','%V22T_NUMBER(CFLAG:11:909)%')
                texts.add('v22t_number')
            if key=='m_kojo_message_com_k82_436_1' and 'v22t_ze_one' in ports and '%K11_ZE(1)%' in s:
                texts.add('v22t_ze_one')
                s=s.replace('%K11_ZE(1)%','%V22T_ZE_ONE()%')
            if key in (_WRITER,_READER):
                for label in ('CEVENT','SET_CEVENT'):
                    s=re.sub(r'\b'+label+r'(?=\("ParseePleaseKeepItDown")','KFA_'+label,s)
                    methods.add('kfa_'+label.lower())
            if 'v22t_aware' in ports and 'BABYMULTIAWARE(' in s:
                s=s.replace('BABYMULTIAWARE(','V22T_AWARE(')
                methods.add('v22t_aware')
            if 'v22t_total' in ports and 'TOTAL_CONCEPTION_COUNT(60)' in s:
                s=s.replace('TOTAL_CONCEPTION_COUNT(60)','V22T_TOTAL(60,0)')
                methods.add('v22t_total')
            if scope.has_shared('V22T_FAMILY'):
                if key in ('m_kojo_egg_event_k120_24','m_kojo_egg_event_k120_25','m_kojo_egg_event_k60_24'):
                    s=s.replace('CFLAG:BirthEventsCount','V22T_FAMILY:TARGET:2').replace('CFLAG:60:BirthEventsCount','V22T_FAMILY:60:2')
                if r['actor']==11:
                    s=s.replace('CFLAG:11:LatestChildCount','V22T_FAMILY:11:3')
                    if ('ITEM','超排卵诱发剂') in scope.names and scope.names['ITEM','超排卵诱发剂'].number==924:
                        s=s.replace('TALENT:11:HYPERFERTILE','V22T_FAMILY:11:5')
                if key=='m_kojo_三妖精_event_k6_family26_progress':
                    s=s.replace('TALENT:NESTING','V22T_FAMILY:TARGET:4')
                if key=='k63_devour':
                    s=s.replace('FLAG:妊娠日程倍率','V22T_OPT:4')
            part[n]=s
        lines[start:end]=part
    if methods or texts:
        scope=replace(scope,methods=frozenset(scope.methods)|methods|texts,text_methods=scope.text_methods|texts)
    return (raw if lines is None else '\n'.join(lines).encode()),scope


# Only the candidate's own user command is consumed. No synthetic target,
# seed, conception, or simulated menu input. Mode zero is the old preset.
_MENU="""IF RESULT == -22981
PRINTFORML 生育设置  扩展 {V22T_OPT:0}  体内孵化 {V22T_OPT:1}  双胎 {V22T_OPT:2}  三胎 {V22T_OPT:3}  日程倍率 {V22T_OPT:4+1}
PRINTBUTTON "[1] 扩展开关", 1
PRINTBUTTON "[2] 切换孵化", 2
PRINTBUTTON "[3] 双胎率", 3
PRINTBUTTON "[4] 三胎率", 4
PRINTBUTTON "[5] 日程倍率", 5
IF TARGET > 0 && TARGET < CHARANUM
PRINTBUTTON "[6] 当前角色生育类型", 6
ENDIF
PRINTBUTTON "[0] 返回", 0
PRINTL
INPUT
IF RESULT == 1
V22T_OPT:0 = !V22T_OPT:0
IF !V22T_OPT:0
FOR V22T_I, 1, CHARANUM
V22T_FAMILY:V22T_I:1 = 0
NEXT
V22T_OPT:1 = 0
V22T_OPT:2 = 0
V22T_OPT:3 = 0
ENDIF
ELSEIF RESULT == 2 && V22T_OPT:0
V22T_OPT:1 = !V22T_OPT:1
ELSEIF (RESULT == 3 || RESULT == 4) && V22T_OPT:0
V22T_I = RESULT - 1
PRINTL 输入概率 0-100
INPUT
SIF INRANGE(RESULT,0,100)
V22T_OPT:V22T_I = RESULT
ELSEIF RESULT == 5
V22T_OPT:4 = (V22T_OPT:4 + 1) % 4
ELSEIF RESULT == 6 && V22T_OPT:0 && TARGET > 0 && TARGET < CHARANUM
PRINTFORML %CALLNAME:TARGET% 当前类型 {V22T_FAMILY:TARGET:1}  [0]通常 [1]多胎 [2]单卵 [3]复卵
INPUT
SIF INRANGE(RESULT,0,3)
V22T_FAMILY:TARGET:1 = RESULT
ENDIF
RETURN -1
ENDIF"""

# Transliteration of CONCEPTION_COUNT at the successful GET_CHILD_SUB store,
# not at a dialogue read. The actor is the method argument, never TARGET.
_CONCEIVE="""V22T_N = 1
IF V22T_OPT:0
IF GROUPMATCH(V22T_FAMILY:ARG:1,1,3)
V22T_N = RAND:2 + 3
IF !RAND:10
V22T_N += RAND:2 + 1
ELSEIF !RAND:10
V22T_N -= 1
ENDIF
ELSEIF V22T_FAMILY:ARG:1 == 0
IF RAND:100 < V22T_OPT:3
V22T_N += 2
ELSEIF RAND:100 < V22T_OPT:2
V22T_N += 1
ENDIF
ENDIF
IF GROUPMATCH(V22T_FAMILY:ARG:1,2,3) && !V22T_OPT:1
V22T_FAMILY:ARG:4 = MAX(1,V22T_FAMILY:ARG:4)
ENDIF
ENDIF
V22T_FAMILY:ARG:0 = MIN(10,V22T_FAMILY:ARG:0 + V22T_N)"""

_RECOVER="""FOR V22T_W, 0, CHARANUM
IF !V22T_FAMILY:V22T_W:6
IF CFLAG:V22T_W:912 > 0
FOR V22T_A, 1, 11
SIF CHILDNAME:V22T_W:V22T_A == "" || !CHILD_BIRTHDAY:V22T_W:V22T_A
CONTINUE
V22T_DUP = 0
FOR V22T_B, 1, V22T_A
IF CHILDNAME:V22T_W:V22T_B != "" && CHILD_BIRTHDAY:V22T_W:V22T_B == CHILD_BIRTHDAY:V22T_W:V22T_A
V22T_DUP = 1
BREAK
ENDIF
NEXT
SIF !V22T_DUP
V22T_FAMILY:V22T_W:2 += 1
NEXT
ENDIF
V22T_FAMILY:V22T_W:6 = 1
ENDIF
SIF !CFLAG:V22T_W:903 && !V22T_FAMILY:V22T_W:4
V22T_FAMILY:V22T_W:0 = 0
NEXT"""


def _splice(files,path,u,index,body,scope,private=()):
    # Compile a fragment against the exact final declarations. Only new
    # dynamic locals are moved; existing source spans and frames stay put.
    declarations=''.join('#DIM DYNAMIC '+n+'\n' for n in private)
    raw=('@V22T_HOOK\n'+declarations+body+'\n').encode()
    part,=lower(raw,author=False,aliases={},symbols=scope)
    if (part.issues or not part.ops or len(part.private)!=len(private) or
            {p.name for p in part.private}&{p.name for p in u.private}):
        raise Invalid('V22T hook '+u.name+':'+str(part.issues[:1]))
    at=u.ops[min(index,len(u.ops)-1)].at
    added=tuple(p._replace(at=at) for p in part.private)
    ops=tuple(o._replace(at=at) for o in part.ops)
    revised=replace(u,private=u.private+added,ops=u.ops[:index]+ops+u.ops[index:])
    files[path]=tuple(revised if x is u else x for x in files[path])


def install(build,selected):
    # Direct flag consumers need their producers even when no counter method is selected.
    multi = bool(selected & {'v22t_aware', 'v22t_total', 'm_kojo_三妖精_event_k6_family26_progress',
                             'm_kojo_message_com_k11_192_1', 'm_kojo_message_palamcng_a_k11_1'})
    born = multi or bool(selected & {'m_kojo_egg_event_k120_24', 'm_kojo_egg_event_k120_25',
                                    'm_kojo_egg_event_k60_24', 'm_kojo_message_com_k11_11_1'})
    settings=multi or 'k63_devour' in selected
    if not (settings or born):
        return build
    files=dict(build.files)
    scope=build.symbols
    def find(name,path=None):
        matches=[(p,u) for p in ([path] if path else files) for u in files.get(p,()) if u.name==name]
        if len(matches)!=1 or not matches[0][1].ops or matches[0][1].issues:
            raise Invalid('V22T producer '+name)
        return matches[0]
    def pos(u,fn):
        found=[i for i,o in enumerate(u.ops) if fn(o)]
        if len(found)!=1:
            raise Invalid('V22T ambiguous producer '+u.name+':'+str(found))
        return found[0]
    def stores(o,bank,indices):
        return o.kind=='store' and o.value.dest==Slot(bank,indices)
    if settings:
        p,u=find('usercom','ERB/コマンド関連/USERCOM.ERB')
        menu=_MENU if multi else ('IF RESULT == -22981\nV22T_OPT:4 = (V22T_OPT:4 + 1) % 4\n'
                                 'PRINTFORML 日程倍率 {V22T_OPT:4 + 1}\nRETURN -1\nENDIF')
        item=scope.names.get(('ITEM','超排卵诱发剂'))
        if multi and item and item.number==924:
            menu=menu.replace('PRINTBUTTON "[0]', 'IF ITEM:924 > 0 && TARGET > 0 && TARGET < CHARANUM\nPRINTBUTTON "[7] 使用超排卵诱发剂", 7\nENDIF\nPRINTBUTTON "[0]')
            menu=menu.replace('ENDIF\nRETURN -1', 'ELSEIF RESULT == 7 && TARGET > 0 && TARGET < CHARANUM && TARGET != MASTER && ITEM:924 > 0\nIF !V22T_FAMILY:TARGET:5 && TALENT:TARGET:性別 != 2 && GROUPMATCH(V22T_FAMILY:TARGET:1,0,1)\nITEM:924 -= 1\nV22T_FAMILY:TARGET:5 = 1\nENDIF\nENDIF\nRETURN -1')
        _splice(files,p,u,0,menu,scope,('V22T_I',) if multi else ())
        menu_sites=[(u,i) for u in files[touch.MENU] for i,o in enumerate(u.ops)
                    if o.kind=='call' and o.value.name=='过滤器表示']
        if not menu_sites:
            menu_sites=[(u,i) for u in files[touch.MENU] for i,o in enumerate(u.ops)
                        if o.kind=='call' and o.value.name=='add_touch_set_old_fields']
        if len(menu_sites)!=1:
            raise Invalid('V22T command menu')
        u,i=menu_sites[0]
        _splice(files,touch.MENU,u,i+1,'PRINTBUTTON "[生育设置]", -22981',scope)
    if multi:
        targets=[]
        for p,units in files.items():
            if not p.lower().endswith('/pregnancy.erb'):
                continue
            for u in units:
                if u.name not in ('get_child_sub','get_child'):
                    continue
                for i,o in enumerate(u.ops):
                    if stores(o,'CFLAG',('ARG',903)) and o.value.operator=='=' and o.value.value==1:
                        targets.append((p,u,i))
        if not targets:
            # Some native packages spell the day update as an increment.
            # Bind only a father assignment inside the successful conception.
            targets=[(p,u,i) for p,group in files.items() if p.lower().endswith('/pregnancy.erb')
                for u in group if u.name in ('get_child_sub','get_child') for i,o in enumerate(u.ops)
                if stores(o,'CFLAG',('ARG',917)) and o.value.operator=='=' and isinstance(o.value.value,Slot)
                and o.value.value.bank=='DADDY']
        if len(targets)!=1:
            raise Invalid('V22T conception site '+str(len(targets)))
        p,u,i=targets[0]
        _splice(files,p,u,i+1,_CONCEIVE,scope,('V22T_N',))
    if settings:
        p,u=find('出産経過',fa.GROW)
        # Nesting is separate from TALENT 311. A rate changes the increment
        # only at actual native day advances, never at a read or a reset.
        changes=[]
        for o in u.ops:
            if (any(stores(o,'CFLAG',('ARG',n)) for n in (903,908)) and o.value.operator=='+=' and o.value.value==1):
                code=o.value.dest.render()+' += V22T_OPT:4 + 1'
                fragment,=lower(('@V22T_TICK\n'+code+'\n').encode(),author=False,aliases={},symbols=scope)
                if fragment.issues or len(fragment.ops)!=1 or fragment.ops[0].kind!='store':
                    raise Invalid('V22T day step')
                o=o._replace(value=fragment.ops[0].value)
            changes.append(o)
        revised=replace(u,ops=tuple(changes))
        files[p]=tuple(revised if x is u else x for x in files[p])
        if multi:
            _splice(files,p,revised,0,'SIF V22T_FAMILY:ARG:4 > 0\nV22T_FAMILY:ARG:4 += V22T_OPT:4 + 1',scope)
    if born:
        p,u=find('birth',fa.BIRTH)
        i=pos(u,lambda o:stores(o,'EXP',('ARG',81)))
        # One event per BIRTH, not per child. Do not touch the K42 counter.
        _splice(files,p,u,i+1,'V22T_FAMILY:ARG:2 += 1\nV22T_FAMILY:ARG:6 = 1\nV22T_FAMILY:ARG:3 = 0\nV22T_FAMILY:ARG:0 = 0\nV22T_FAMILY:ARG:4 = 0',scope)
        # Count only actual child records, never promote pending conceptions
        # to deliveries or duplicate the host's naming and EXP side effects.
        p,u=find('birth',fa.BIRTH)
        j=pos(u,lambda o:o.kind=='store' and o.value.dest.bank=='CHILD_BIRTHDAY')
        if j<=i:
            raise Invalid('V22T delivery order')
        _splice(files,p,u,j+1,'V22T_FAMILY:ARG:3 += 1',scope)
        p,u=find('reset_chara',fa.RESET)
        i=pos(u,lambda o:o.kind=='store' and o.value.dest.bank=='MAXBASE')
        clear=['IF !LOCAL']+['V22T_FAMILY:ARG:'+str(n)+' = 0' for n in (0,2,3,4,5)]+['V22T_FAMILY:ARG:6 = 1','ENDIF']
        _splice(files,p,u,i+1,'\n'.join(clear),scope)
        p,u=find('eventload','ERB/SYSTEM.ERB')
        if not all(k in scope.shared and scope.shared[k].size==11 for k in ('CHILDNAME','CHILD_BIRTHDAY')):
            raise Invalid('V22T child slots')
        _splice(files,p,u,0,_RECOVER,scope,('V22T_W','V22T_A','V22T_B','V22T_DUP'))
    return replace(build,files=files)
