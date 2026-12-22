"""A4 release witnesses. Keep the binder, dependency checks and palette intact."""
from dataclasses import replace
from hashlib import sha256
import re
from . import kojo_calls as kc, kojo_slots
from .batch import _template, _try_steps
from .compiler import Private, PrivateText
from .kojo_indices import _read
from .terms import Call, FormCall, Format, Invalid, Literal, Slot, _index_shadowed

_SITES = {'m_kojo_少女之梦_message_com_k1_310_1': (1, '灵梦-少女之梦', 'ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_セクハラコマンド.ERB', 22, 88, 'b43e67c768b7a29178d2d36fba21a67af194a557b718bd4a8383db520b1eace2'), 'mopigu': (1, '灵梦-少女之梦', 'ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/没写的/M_KOJO_K1_2_惩罚系.ERB', 5, 5, '54c03bb5aa74cbd72354f64b0698db025196bdb1dd0698ae93d9fb162d1e8b74'), 'm_kojo_message_palamcng_c_k11': (11, 'eraTW用霧雨魔理沙口上ver,0.03', 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_コマンド.ERB', 1274, 1425, '4141707a3cff9ea97ac918a1b9320adfad38b7d792fa54c4c202cfbc718522bf'), 'm_kojo_event_k17_12': (17, 'アリス', 'ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/M_KOJO_K17_イベント.ERB', 2936, 3020, '75932fc3ca24377d55431ffcab394da43c074391c6a16063b00bc241a4f1b51e'), 'm_kojo_event_k17_22': (17, 'アリス', 'ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/M_KOJO_K17_イベント.ERB', 3927, 4199, 'a437fee42b892a77b2ea138c4d8d60d330ca80adf4eed7145fc33f5093264554'), 'm_kojo_event_k17_26': (17, 'アリス', 'ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/M_KOJO_K17_イベント.ERB', 4387, 4857, 'c0c51598bf2a61cc7054b4f8294fa7c5f1ad31f930d46c2b99a3b487fe9c6ff3'), 'k17_上海事件': (17, 'アリス', 'ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/追加ファイル/M_KOJO_K17_口上固有追加イベント.ERB', 1614, 2168, 'f37fd3ffe537a3787dfb81222d18d5082fda05f8e90a040ccb72258aa25003db'), 'k17_自慰暴露追加事件': (17, 'アリス', 'ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/追加ファイル/M_KOJO_K17_口上固有追加イベント.ERB', 2169, 2322, '1b3cb5b912b43829406df57f7929de45e5879409524c35463974863c194bae5e'), 'm_kojo_自制_event_k26_31': (26, '紫_夜空的碎片', 'ERB/口上・メッセージ関連/個人口上/026 Yukari [紫]/紫_夜空的碎片/M_KOJO_K26_1_イベント.ERB', 9921, 10096, 'a6789ab1351d0a669b30525731157815fff67d5a92286c5a26f110657680b279'), 'k26_1_sleep_3': (26, '紫_夜空的碎片', 'ERB/口上・メッセージ関連/個人口上/026 Yukari [紫]/紫_夜空的碎片/M_KOJO_K26_1_特殊系.ERB', 197, 203, 'b60e77bdf1eeabf19a5d63dfa5225c39a78aeacfc9941fd72422beb51b82bc04'), 'm_kojo_风神少女_event_k29_31': (29, '风神少女', 'ERB/口上・メッセージ関連/個人口上/029 Aya [文]/风神少女/M_KOJO_K29_1_事件系.ERB', 4985, 5108, '8fc54bf5d1943bf564ec0b9b6681517f3fabf88e0e142d1519e5de7d835e40b3'), 'k29_liaoli_end': (29, '风神少女', 'ERB/口上・メッセージ関連/個人口上/029 Aya [文]/风神少女/M_KOJO_K29_1_特殊事件集.ERB', 1107, 1107, 'dea04b1b053382ae9259bd28496f2a902cc6e62c83d145b3679d1a2503e09f0d'), 'kojo_option_k30_result_1': (30, '映姫様', 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_イベント.ERB', 330, 386, 'e4b2517436d77a667a2a581a5ea381dc09d014fe964798525cb079a733938841'), 'm_kojo_encounter_k30': (30, '映姫様', 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_イベント.ERB', 665, 836, '49ba9454e9a32e680304a595f4aa76f9b71f72e52d924f00c3eb32a7d27c8d17'), 'm_kojo_encounter_k39': (39, 'ひねくれナズー口上', 'ERB/口上・メッセージ関連/個人口上/039 Nazrin [ナズーリン]/ひねくれナズー口上/M_KOJO_K39_イベント.ERB', 483, 731, 'a2b63ec0056580b2bcfe21594245d41dd3b9faeb21f3beaa575f0100048a1d58'), 'name_set_k39': (39, 'ひねくれナズー口上', 'ERB/口上・メッセージ関連/個人口上/039 Nazrin [ナズーリン]/ひねくれナズー口上/M_KOJO_K39_イベント.ERB', 732, 828, 'ab3ca6ccad7466b17ca12a3064d39167f713bff5e4d2724e82b11b25dd7d8849'), 'm_kojo_encounter_k41': (41, 'era命蓮寺OvDr!! ver1.35用 ツン≦デレ封獣ぬえ口上ver0.12', 'ERB/口上・メッセージ関連/個人口上/041 Nue [ぬえ]/era命蓮寺OvDr!! ver1.35用 ツン≦デレ封獣ぬえ口上ver0.12/M_KOJO_K41.ERB', 195, 285, '5072b82c8b1e6f6950493cc797431c025c4d6798832c41247457cc515b1802b8'), 'name_set_k41': (41, 'era命蓮寺OvDr!! ver1.35用 ツン≦デレ封獣ぬえ口上ver0.12', 'ERB/口上・メッセージ関連/個人口上/041 Nue [ぬえ]/era命蓮寺OvDr!! ver1.35用 ツン≦デレ封獣ぬえ口上ver0.12/M_KOJO_K41.ERB', 9933, 10025, '356673e77aad4944fb9ca00e0617f90299d97a91f18ca860a8f6a95eb1a7ab67'), 'm_kojo_tpp_event_k43_5': (43, '华扇-金水科工', 'ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/华扇-金水科工/M_KOJO_K43_1153_事件系.ERB', 1287, 1495, 'ca4e3c6c021e0f3e179301321c5d030a40473d57ecec8ebda92c46f9d74a9b22'), 'm_kojo_tpp_event_k43_21': (43, '华扇-金水科工', 'ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/华扇-金水科工/M_KOJO_K43_1153_事件系.ERB', 3178, 3341, '83b1b5a8ccf6ac5e6b57b5196704727ae727cc31803eebfb9ea152a1c7d298d2'), 'm_kojo_tpp_event_k43_22': (43, '华扇-金水科工', 'ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/华扇-金水科工/M_KOJO_K43_1153_事件系.ERB', 3342, 3723, '3149c963f785fa8f389edee7deb4f45b43996c12521c2330e66d7796124f667d'), 'k43_ofte': (43, '华扇-金水科工', 'ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/华扇-金水科工/自用代码、COM(F)更改/自用函数.ERB', 281, 293, 'a5647aea6d38426c2fe41bc7f503936dfeaab77cfdb7b404f69e195195aea159'), 'k43_ofte_set': (43, '华扇-金水科工', 'ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/华扇-金水科工/自用代码、COM(F)更改/自用函数.ERB', 294, 296, '246018c777e486c008b75382244b0a9bf115ea4dd67455e3bde05460026084a4'), 'kojo_ふらん_option_k50_result_1': (50, 'eraTW別人版フラン口上', 'ERB/口上・メッセージ関連/個人口上/050 Flandre [フラン]/eraTW別人版フラン口上/M_KOJO_K50_1_イベント.ERB', 117, 125, 'd85f70ec24a279da6ed7a812f9eaebf197f25e1bbfacaf6309c04395e65f4a5e'), 'm_kojo_ふらん_encounter_k50': (50, 'eraTW別人版フラン口上', 'ERB/口上・メッセージ関連/個人口上/050 Flandre [フラン]/eraTW別人版フラン口上/M_KOJO_K50_1_イベント.ERB', 126, 152, 'bd5767b806dc2d93e6f92b720098710c0f0471e1dd095df0656edfe8dc1a9a2a'), 'k50_flan_mature': (50, '芙兰朵露海外版', 'ERB/口上・メッセージ関連/個人口上/050 Flandre [フラン]/芙兰朵露海外版/M_KOJO_K50_2_events.ERB', 147, 168, '213c641706b2cbe4f0462c87f455517a1ae9bf3ace671495c1b48d29dedd48f9'), 'm_kojo_egg_event_k51_21': (51, 'Nitori', 'ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_events.ERB', 2734, 2898, '6cb304d47ebe880c7b967715c37d96df914bf863611e0994dc23b7fe9b79a0b4'), 'kojo_魅影之花_option_k59_result_1': (59, '魅影之花', 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_事件系.ERB', 132, 165, 'f125b0bd6eeb559497f34c4d574dd36690cc199d06e97b3680c4d92e458f1dd1'), 'm_kojo_魅影之花_encounter_k59': (59, '魅影之花', 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_事件系.ERB', 182, 279, 'c3ef8e7848be27186d820c170cddc237885bf097e9032b11931b14b6a5064310'), 'parseespeak': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_functions.ERB', 4142, 4144, '4e023d8c374a8c92793216bee38e684df0e0d130f00afc0510dfc2cd0d035c64'), 'yuugispeak': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_functions.ERB', 4151, 4153, '892d108494140a30264786c6981b5a93cb9cf3cda639eb5ea023a53ecb1d3380'), 'k60_does_parsee_know_you_raped_her': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_functions.ERB', 4463, 4489, '03bf30b17faad6d24133fccf28f31bbbfebd92a8da363b62ef87813699e68ee1'), 'm_kojo_spevent_k60_4': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 1350, 1530, 'e8dfe9ca30174a127dc7156f8bc5e2a70cc3d8cc90bebc7706860b3768fee1a0'), 'm_kojo_egg_event_k60_17': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 5441, 5906, 'e3f19a6dce99db9b2fedbce39bcaedb8b8d2f36bb0cb89c12a98e9e2ef99ff68'), 'm_kojo_egg_event_k60_21': (60, 'Parsee', 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 6308, 6727, 'a1a22a10a876f4a2437220e3f8e9423b6355ef7254ca26abd4042ef799bb6860'), 'k77_pettinghead_minoriko': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 555, 672, '3ef0a729c51159f08793944a48845c5bcf15e341e6903a6973c617ccf9ada9f9'), 'k77_pettinghead_minoriko_fingering': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 673, 793, 'd4583f189281f5ebfb0b0d3d67a58286335afda9c4adf7d3536e30be1ea41fe1'), 'm_kojo_encounter_k77': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 324, 366, 'a0c0e0356f4499215941dcb1e5d34b57e276ce525ed51b8fb531d470ed973f2e'), 'k77_encounter_in_herbedroom': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 367, 408, '17879b2970d536b26d9db5ad92230d89d802348ad43962ce282492832ddb51f1'), 'k77_encounter_in_herfield': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 409, 470, '268da1beddf026c5bb624c458383d91b671d268802379f61eb620d443447a423'), 'k77_encounter_in_herlivingroom': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 471, 500, '3f74db9e94c336db304819eaf1f6dded8ae348254dc4bc425f5d77fbda3d2c43'), 'k77_encounter_in_herroom': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 501, 534, '3e2b11ec1d8fbd897f776173c387344f5a3cb95a05c43f541ccf9f61f4f77291'), 'k77_encounter_in_herdirtyfloor': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 535, 603, '45743277969638afa0fccbd68832658fd07c0cdb3d97678ad0d26381b8a0c36f'), 'k77_encounter_in_youkaimountain': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 604, 650, 'ce520ff7cb26146f03a84f3fcd0eac5c22a6ad3ba4cf3ac26b5beecb35fda238'), 'k77_encounter_in_casualoutdoor': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 651, 727, '057298f98be37a6f5eef12d6320ad894fdb0010f75058731cb7ed91fa79a614f'), 'k77_encounter_in_casualindoor': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 728, 766, '08ee4666a1066b8f1fcffe50162e0722cd31879a4283bfdc6f179d4acbe995a8'), 'k77_encounter_livingtogether': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 767, 796, '019bf387b64ea2904350253714e0ae731aad49a8527dd11f3d047ab3f97e2578'), 'm_kojo_message_com_k77_300_1': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 39, 79, '375e0d0c443a464d21da42a0fec6b18d51d162b4a5a5090d3f7249e31fd3f315'), 'k77_banquettalk': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 583, 585, '106144b22dba790f5444237f0d98dbae82526f8d89d432c63455018bcb306378'), 'm_kojo_message_com_k77_309': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 2735, 2738, '19d88ce7948d90f9a731d4dbe4959fe4cc925a4a2e0e4fffe2fe14a24c09fc57'), 'm_kojo_message_com_k77_309_1': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 2739, 2851, '3b1619aae7e20b0bca78af1ce7b4cf38f71798e2f13104ba841cf5373e318ebc'), 'm_kojo_message_com_k77_368_1': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 5223, 5323, 'a5b2da504fa42d967f585d5a4d1582eca121b264efdc02d999c5da497f7a6625'), 'k77_activity_fishing': (77, '你好秋姑娘', 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 670, 777, '79265e08964e7baa980e012728485592b0fb0bd7e7448e08c54b2aacb9006aac'), 'm_kojo_message_com_k78_300': (78, '穣子', 'ERB/口上・メッセージ関連/個人口上/078 Minoriko [穣子]/穣子/M_KOJO_K78_日常系コマンド.ERB', 11, 22, 'cce1d720135a239b6ad8c3fc2ea1615a1fc0f8d2ea07693071424dfb17f1173f'), 'k78_hair_treatment': (78, '穣子', 'ERB/口上・メッセージ関連/個人口上/078 Minoriko [穣子]/穣子/M_KOJO_K78_独自関数.ERB', 293, 347, '8b9c29ccdb8c01309c3955e2a43bd8656b3889941762fa3e85802fbf65aa7375'), 'k78_hair_treatment_descriptive_texts': (78, '穣子', 'ERB/口上・メッセージ関連/個人口上/078 Minoriko [穣子]/穣子/M_KOJO_K78_独自関数.ERB', 399, 590, 'a8c6d7ad43a110e9637a1a23c70e36e1b232051c64003b5c56f8ee6dcc585bf9'), 'dialogue_k78_hair_treatment': (78, '穣子', 'ERB/口上・メッセージ関連/個人口上/078 Minoriko [穣子]/穣子/M_KOJO_K78_独自関数.ERB', 591, 807, 'f08fd7468f473ef49b3513f3381acbe35ac2e56a89f3191ed21731b8925efd41'), 'k139_gambling': (139, '典', 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_典特殊イベント.ERB', 2410, 2415, '7d5d49fce2023c63abaa2e47f2c87403048d168b8c3700487f175b4d7056d187'), 'm_kojo_message_com_k139_danmaku': (139, '典', 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_弾幕勝負.ERB', 5, 581, '7e0699d4949a466dd9de0e5e0ce02c21d0dbd5bd3f082eacdf97afb7c2952464'), 'm_kojo_encounter_k142': (142, 'Momoyo', 'ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_events.ERB', 206, 329, '41ed5bc4ce2cb4ab6df90e41a5246457813629c8946cabbf3c5c0da118372d10'), 'm_kojo_event_k142_1': (142, 'Momoyo', 'ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_events.ERB', 578, 1178, '65f7b328abb5b7598b71c9c4f96444e605db3130c15a9298dace61bbdff69b28'), 'm_kojo_event_k143_31': (143, '尤魔', 'ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_イベント.ERB', 5443, 5489, '9b2d1dde0933f313dc5c339ff7004ad89082b9571312e1be78d07363040b4887'), 'yuma_daily_sex': (143, '尤魔', 'ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_尤魔性処理.ERB', 4, 2207, '1c2bb4622a3244cdd7200e9ea30843961d20a62cf9793e40081326a05c80168c'), 'm_kojo_event_k151_21': (151, 'YuugenMagan', 'ERB/口上・メッセージ関連/個人口上/151 YuugenMagan [ユウゲンマガン]/YuugenMagan/M_KOJO_K151_イベント.ERB', 2744, 3077, '70aa3f4b5d5030d8aabf76215b326827bb4280b63083cfa9be60a61256fc600d')}
_EMPTY = {'m_kojo_少女之梦_message_com_k1_310_1': 'mopigu', 'm_kojo_message_com_k77_300_1': 'k77_banquettalk', 'm_kojo_message_com_k77_368_1': 'k77_activity_fishing', 'm_kojo_自制_event_k26_31': 'k26_1_sleep_3', 'm_kojo_风神少女_event_k29_31': 'k29_liaoli_end', 'm_kojo_message_com_k139_danmaku': 'k139_gambling'}
_REF = 'k17_自慰暴露追加事件'
_FLAN = 'k50_flan_mature'
_EXPAND = {'m_kojo_event_k17_22':_REF,'m_kojo_event_k17_26':_REF,'kojo_ふらん_option_k50_result_1':_FLAN}
_COLOR = {k for k in _SITES if k.startswith(('k77_encounter_','k77_pettinghead_minoriko')) or k=='kojo_魅影之花_option_k59_result_1'}
_COMMON = 'ERB/COMMON.ERB'
_MISC = 'ERB/fromEN/MISC.ERB'
_DATE = 'ERB/fromEN/DEBUG/DEBUG_FUNC.ERB'
_HTML = 'ERB/魔改内容/PRINT系/HTML_PRINT_Components.ERB'
_HEX = 'ERB/魔改内容/PRINT系/UI_Components_&_Tables.ERB'
_LINKS = {'parseespeak':'cutscenespeak','yuugispeak':'cutscenespeak','m_kojo_event_k151_21':'cutscenespeak',
          'kojo_option_k30_result_1':'printline','m_kojo_message_palamcng_c_k11':'single_empty_line',
          'k60_does_parsee_know_you_raped_her':'runoff','m_kojo_event_k142_1':'dateme','m_kojo_encounter_k142':'percent'}


def _site(r):
    return (not r['conflict'] and _SITES.get(r['name'].casefold()) ==
            (r['actor'],r['author'],r['path'],r['line'],r['end'],r['raw_hash']))


def _source(new,k):
    if k not in _SITES:
        return []
    _,_,path,start,end,digest = _SITES[k]
    lines = _read(new,path).decode('utf-8-sig').replace('\r\n','\n').replace('\r','\n').split('\n')[start-1:end]
    if sha256('\n'.join(lines).encode()).hexdigest()!=digest:
        return []
    return [s for s in lines if s.strip() and not s.lstrip().startswith(';')]


def _block(new,path,label):
    text = _read(new,path).decode('utf-8-sig').replace('\r\n','\n')
    found = re.findall(r'(?ms)^@'+label+r'\b.*?(?=^[ \t]*@|\Z)',text)
    if len(found)!=1:
        return ''
    return '\n'.join(x for x in found[0].splitlines() if x.strip() and not x.lstrip().startswith(';'))+'\n'


def prepare(new,scope,package,project_in,aliases,unique,ports,rel_ports,old):
    if package.opaque or scope.kojo_base or not (scope.headers_known and scope.native and scope.engine_ordered):
        return {}
    result = {}
    def add(path,label,body,n,returns=None,requires=()):
        key='v21a4_'+label.casefold()
        if (not body or key in ports or key in result or unique.get(key) or package.labels[key]
                or package.declarations[key.upper()] or _index_shadowed(key.upper(),scope)
                or any('v21a4_'+s not in result for s in requires)):
            return
        raw=body.replace('@'+label,'@'+key.upper(),1).encode()
        methods=[(k,b) for k,(_,b,u) in result.items() if u.method]
        if returns:
            methods.append((key,raw))
        view=kc.helper_symbols(scope,methods) if methods else scope
        if returns and (key not in view.methods or (key in view.text_methods)!=(returns=='str')):
            return
        try:
            group=project_in(raw,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=view)
        except Invalid:
            return
        if len(group)!=1:
            return
        u,=group
        if (u.name==key and u.returns==returns and bool(u.method)==bool(returns) and not u.prefix_calls
                and len(u.params)==n and kc.auxiliary_frame(u)):
            result[key]=(path+'#'+key,raw,u)

    add(_COMMON,'PERCENT',_block(new,_COMMON,'PERCENT'),1,'int')
    # Do not approximate the print buffer with LINECOUNT or a bare PRINTL.
    add(_COMMON,'SINGLE_EMPTY_LINE',_block(new,_COMMON,'SINGLE_EMPTY_LINE'),0)
    # Both services operate on the live relation declarations installed by
    # kojo_relations, including group membership, not on a private copy.
    if {'is_dating_with_player','clear_date_partner','remove_from_group_date'} <= rel_ports.keys():
        def columns(body):
            for word,num in (('延迟',333),('行動',325),('工作量',13),('現在位置',300),('拠点来訪',359),
                             ('同室',319),('デート中',12),('约会中',12),('デート相手',73),('同行',320),
                             ('好感度',2),('来訪時間',352),('帰宅時間',353),('就寝時間',354),('起床時間',355)):
                body=body.replace(':'+word,':'+str(num))
            return body
        run=columns(_block(new,_MISC,'RUNOFF')).replace('SUKIMA()', '(99 + MAIN_MAP * 100)')
        add(_MISC,'RUNOFF',run,2)
        date=columns(_block(new,_DATE,'DATEME')).replace('GET_MAPID(CFLAG:MASTER:300)','(CFLAG:MASTER:300 / 100)')
        add(_DATE,'DATEME',date,1)
    # Retain positional conversion, default expression, the image path and
    # the conditional wait. Old text-only SPTALK is not an equivalent port.
    if 'sptalk' in old:
        from .terms import calls
        talk=old['sptalk'][1]
        targets={c.name for op in talk.ops for c in calls(op.value)}
        if {'qol_sptalk','背景图片打印','convert_str_to_html'}<=targets and len(talk.params)==8 and kc.auxiliary_frame(talk):
            add(_MISC,'CUTSCENESPEAK',_block(new,_MISC,'CUTSCENESPEAK'),4)
    # The K30 site supplies a title only. Specialize the unused alignment
    # and fill branches; keep the measured, styled width of the '-' glyph.
    if 'HTML_STRINGLEN' in package.builtins:
        add(_HEX,'HEX_TO_HTML_COLOR',_block(new,_HEX,'HEX_TO_HTML_COLOR'),1,'str')
        add(_HTML,'HTMLSTYLE',_block(new,_HTML,'HTMLSTYLE'),2,'str')
        font=_block(new,_HTML,'HTMLFONT').replace('HEX_TO_HTML_COLOR(', 'V21A4_HEX_TO_HTML_COLOR(')
        add(_HTML,'HTMLFONT',font,4,'str',('hex_to_html_color',))
        wrap=_block(new,_HTML,'HTMLWRAP')
        if 'SIF ALIGN_STR != ""' in wrap:
            wrap=wrap.split('SIF ALIGN_STR != ""')[0]+'RETURNF L_TEXT\n'
            wrap=wrap.replace('HTMLSTYLE(', 'V21A4_HTMLSTYLE(').replace('HTMLFONT(', 'V21A4_HTMLFONT(')
            add(_HTML,'HTMLWRAP',wrap,6,'str',('htmlstyle','htmlfont'))
        fill=_block(new,_HTML,'HTML_FILL_LINE')
        if 'IF FILL_CHAR == " "' in fill and 'MAXWIDTH_PX()' in fill:
            fill=fill.split('IF FILL_CHAR == " "')[0].replace('MAXWIDTH_PX()','HTML_STRINGLEN(DRAWLINESTR,1)')
            fill=fill.replace('HTMLWRAP(', 'V21A4_HTMLWRAP(')+'RETURNF HTML_STR + V21A4_HTMLWRAP(FILL_CHAR * FILL_NUM)\n'
            add(_HTML,'HTML_FILL_LINE',fill,4,'str',('htmlwrap',))
        title=_block(new,_HTML,'PRINTLINE').replace('HTMLWRAP(', 'V21A4_HTMLWRAP(').replace('HTML_FILL_LINE(', 'V21A4_HTML_FILL_LINE(')
        add(_HTML,'PRINTLINE',title,3,None,('html_fill_line',))
    return result


def project(raw,requests,held,scope,ports,providers,new,package,unique):
    lines=None
    for r in requests:
        k=r['name'].casefold()
        if k in held or (k not in _EMPTY and k not in _LINKS and k!='kojo_魅影之花_option_k59_result_1') or not _site(r):
            continue
        if lines is None:
            lines=raw.decode('utf-8').split('\n')
        a,z=r['line']-1,r['end']
        part=lines[a:z]
        if not part or not re.match(r'^\s*@'+re.escape(k)+r'\b',part[0].lstrip('\ufeff').casefold()):
            continue
        if k in _EMPTY:
            name=_EMPTY[k]
            if package.opaque or package.labels[name] or unique.get(name)!=1 or not _source(new,name):
                continue
            # Only these pinned branches reconverge at RETURN 1 without a
            # RESULT read. The SIF operand in K1 remains live; K29 still
            # advances CFLAG:1105, and K139 must run its final RESETCOLOR.
            pattern=r'CALL '+re.escape(name)+(r'\(RESULT\)' if name=='mopigu' else '')
            hits=[i for i,s in enumerate(part) if re.fullmatch(pattern,s.partition(';')[0].strip(),re.I)]
            if len(hits)!=(2 if name in ('mopigu','k139_gambling') else 1):
                continue
            if name=='mopigu' and not all(part[i-1].strip().startswith('SIF ') for i in hits):
                continue
            for i in hits:
                part[i]='RETURN 1' if name in ('mopigu','k77_banquettalk','k77_activity_fishing') else ''
        elif k=='kojo_魅影之花_option_k59_result_1':
            if 'kfa_speak' not in providers:
                continue
            for i,s in enumerate(part):
                if re.match(r'^\s*CALL CHARA_TEXT,',s) and s.strip().endswith('"STRL"'):
                    part[i]=s.replace('CALL CHARA_TEXT,','CALL KFA_SPEAK,',1)
        else:
            tag=_LINKS[k]
            key='v21a4_'+tag
            if key not in ports:
                continue
            if tag=='percent':
                scope=kc.helper_symbols(scope,[(key,ports[key][1])])
                if key not in scope.methods or key in scope.text_methods:
                    continue
                for i,s in enumerate(part):
                    if s.lstrip().startswith('ELSEIF '):
                        part[i]=re.sub(r'\bPERCENT(?=\(10\s*\*\s*ABL:MASTER:[\w]+\))',key.upper(),s)
            else:
                for i,s in enumerate(part):
                    m=re.fullmatch(r'([ \t]*CALL[ \t]+)((?:KFA_)?'+tag+r')\b([^;\r\n]*)(.*)',s,re.I)
                    if not m:
                        continue
                    args=m[3].strip()
                    if tag=='printline' and not re.fullmatch(r',\s*"[^"\n]+"',args):continue
                    if tag=='runoff' and not re.fullmatch(r'\(60,\s*0\)',args):continue
                    if tag=='dateme' and args not in ('([[百百世]])','(142)'):continue
                    if tag=='single_empty_line' and args not in ('','()'):continue
                    if tag=='cutscenespeak' and not args.startswith(('(LOCALS,','(ARGS,')):continue
                    part[i]=m[1]+key.upper()+m[3]+m[4]
        lines[a:z]=part
    return (raw if lines is None else '\n'.join(lines).encode()),scope


def _expand(body,mode,cell):
    # Alias the exact caller cell, not a local copy or a second result slot.
    # Callee ARG:2 defaults to K17C_ID. Both early returns affect RESULT:0
    # only; keep RESULT:1 produced by the embedded method and keep THROW.
    data=body[3:]
    if (len(data)<6 or data[1].strip()!='RETURN 0' or data[3].strip()!='RETURN 0'
            or data[-1].strip()!='RETURN 1' or not data[0].startswith('SIF ') or not data[2].startswith('SIF ')):
        return []
    def bind(s):
        s=re.sub(r'\bARG:2\b','K17C_ID',s)
        s=re.sub(r'\bARG\b',mode,s)
        return re.sub(r'\bpRand\b',cell,re.sub(r'\bfChange\b','V21A4_CHANGE',s))
    return ['V21A4_CHANGE = 1','IF '+bind(data[0][4:]),'RESULT = 0','ELSEIF '+bind(data[2][4:]),
            'RESULT = 0','ELSE',*map(bind,data[4:-1]),'RESULT = 1','ENDIF']


def lower(raw,requests,held,new,package,unique,project_in,*,folder,aliases,symbols):
    """Replace project_in at the incoming call site. One lowering, no file growth."""
    changes={}
    lines=None
    for r in requests:
        k=r['name'].casefold()
        target=_EXPAND.get(k)
        if (not target or k in held or not _site(r) or unique.get(target)!=1 or package.opaque
                or package.labels[target] or target not in _SITES):
            continue
        body=_source(new,target)
        if not body:
            continue
        if lines is None:
            lines=raw.decode('utf8').split('\n')
        start=r['line']-1
        local={}
        if target==_REF:
            if (not re.fullmatch(r'#DIM\s+REF\s+pRand',body[1].strip()) or 'fChange' not in body[2]
                    or any('V21A4_CHANGE' in s.upper() for s in lines[start:r['end']])):
                continue
            for i in range(start+1,r['end']):
                text=lines[i].partition(';')[0].strip()
                m=re.fullmatch(r'TRYCALL K17_自慰暴露追加事件\((2|ARG),\s*(iRand(?::1)?)\)',text)
                if m and (m[1],m[2])==(('2','iRand:1') if k.endswith('_22') else ('ARG','iRand')):
                    local[i]=_expand(body,m[1],m[2])
            if len(local)!=(1 if k.endswith('_22') else 2) or not all(local.values()):
                continue
            local[start]=[lines[start],'#DIM DYNAMIC V21A4_CHANGE']
        else:
            # The chosen book explicitly calls the other edition's one
            # procedure. It owns no scratch and has only a natural exit.
            if (body[0].strip()!='@K50_FLAN_MATURE' or body[1:3]!=['#LOCALSIZE 1','#LOCALSSIZE 1']
                    or any(re.search(r'\b(?:ARG|ARGS|LOCAL|LOCALS|RETURN)\b',s) for s in body[3:])):
                continue
            for i in range(start+1,r['end']):
                if lines[i].strip()=='CALL K50_FLAN_MATURE':
                    local[i]=[s.replace('[[芙兰]]','50').replace('TALENT:50:幼稚','TALENT:50:151').replace('TALENT:50:無知','TALENT:50:27') for s in body[3:]]
            if len(local)!=1:continue
        changes.update(local)
    if not changes:
        return project_in(raw,folder=folder,aliases=aliases,symbols=symbols)
    # Map every generated op back to the source CALL. Physical bytes remain
    # untouched for the binder and the existing physical_spans pass.
    expanded=[]
    spans={}
    pos=0
    for i,s in enumerate(lines):
        b=s.encode()
        for item in changes.get(i,(s,)):
            expanded.append(item)
            spans[len(expanded)]=(i+1,pos,pos+len(b.removesuffix(b'\r')))
        pos+=len(b)+1
    group=project_in('\n'.join(expanded).encode(),folder=folder,aliases=aliases,symbols=symbols)
    def original(at):
        if not at or at.line not in spans:return at
        return type(at)(*spans[at.line])
    def restore(seq):
        return tuple(o._replace(at=original(o.at)) for o in seq)
    return tuple(replace(u,header=original(u.header),method=original(u.method),ops=restore(u.ops),
                         issues=restore(u.issues),private=restore(u.private),prefix_calls=restore(u.prefix_calls)) for u in group)


def frame(r,u,retained,prior):
    # Do not give an accumulated counter a second private identity. Install
    # the original name and all declarations, retaining every old static cell.
    if (u.name not in ('name_set_k39','name_set_k41','yuma_daily_sex') or not _site(r) or u.name in retained
            or r['status']!='changed' or r['kind']!='auxiliary' or u.header.line!=r['line'] or u.source_name!=r['name']
            or u.name!=prior.name or not kc.auxiliary_frame(u) or prior.issues or not prior.ops
            or any(x.params or x.method or x.returns or x.prefix_calls for x in (prior,u))
            or any(type(d) not in (Private,PrivateText) for d in (*prior.private,*u.private))):
        return False
    if u.name.startswith('name_set_'):
        return (len(u.private)==1 and type(u.private[0]) is Private and u.private[0].name=='L_LINE_BASE'
                and u.private[0].size==1 and not u.private[0].initial and not u.private[0].const)
    if not u.private or any(type(d) is not Private or d.dynamic or d.const or d.size!=1 or d.initial for d in u.private):
        return False
    cells={d.name:d._replace(at=None) for d in u.private}
    return all(d.dynamic or cells.get(d.name)==d._replace(at=None) for d in prior.private)


def color_prefix(r,u,prefix,selector,known):
    # Only the pinned child calls. Both resolver exits remain in the full
    # palette proof. No global prefix coercion or guessed current speaker.
    if (u.name not in _COLOR or u.header.line!=r['line'] or not _site(r) or r['kind']!='auxiliary'
            or not selector or kc._book(selector)!=kc._book(r) or not isinstance(prefix,tuple) or len(prefix)!=2
            or kojo_slots.conditional_prefixes(selector,known.get(selector['name'].casefold()))!=prefix
            or not {'kojo_active_info','set_kojo_color'}<=known.keys()):
        return None
    seen=False
    for op in u.ops:
        call=op.value
        if type(call) is not Call or call.name not in ('chara_text','kfa_speak'):continue
        if op.kind!='call' or op.exact_target or len(call.args)!=3 or type(call.args[2]) is not Literal:return None
        if r['actor']==77:
            if call.name!='chara_text' or call.args[0]!=78 or call.args[2].text not in ('W','L'):return None
        elif call.name!='kfa_speak' or type(call.args[0]) is not int or call.args[2].text!='STRL':return None
        seen=True
    return prefix[0] if seen else None


_HAIR='k78_hair_treatment_descriptive_texts'
_TREAT='dialogue_k78_hair_treatment'
_ROUTES={'k43_ofte',_HAIR,'k17_上海事件'}


def _family(u,op):
    if op.exact_target:return None
    form=op.value.form if isinstance(op.value,FormCall) else op.value
    if not isinstance(form,Format):return None
    fields=form.fragments
    arg=Slot('ARG',(0,))
    if u.name=='k43_ofte':
        if op.kind=='try-form' and (fields==('M_KOJO_K',arg) or (len(fields)==4 and fields[:3]==('M_KOJO_K',arg,'_')
                and fields[3] in (Slot('CFLAG',('ARG',998)),Slot('CFLAG',(arg,998))))):
            return 'kojo_active_info'
        if op.kind=='try-catch-form' and fields==('M_KOJO',Slot('RESULTS',(0,)),'_COLOR_K',arg):
            return 'set_kojo_color'
    if (u.name=='k17_上海事件' and op.kind=='try-form' and len(fields)==2 and fields[0]=='M_KOJO_COLOR_K'
            and fields[1] in (Slot('NO',('ARG',)),Slot('NO',(arg,)))):
        return 'default'
    if (u.name==_HAIR and op.kind in ('try-form-args','try-catch-form-args') and isinstance(op.value,FormCall)
            and fields==('DIALOGUE_K',Slot('TARGET',(0,)),'_HAIR_TREATMENT')
            and op.value.args in {(i,1) for i in (1,2)}|{(i,j,k) for i in (1,2) for j in (2,3) for k in (1,2)}):
        return _TREAT


def route(r,u,op,known,package):
    if (u.name not in _ROUTES or not _site(r) or r['line']!=u.header.line or u.source_name!=r['name']
            or package.opaque or u.method or not kc.auxiliary_frame(u)):
        return None
    family=_family(u,op)
    if family==_TREAT:
        names={k for k in known if re.fullmatch('dialogue_k[0-9]+_hair_treatment',k)}
        if names!={_TREAT} or any(n and k not in names and re.fullmatch('dialogue_k[0-9]+_hair_treatment',k) for k,n in package.labels.items()):
            return None
        target=known[_TREAT]
        if (target.method or not kc.auxiliary_frame(target) or len(target.params)!=3
                or _try_steps(op.value.args,target.params) is None):return None
        return {_TREAT}
    if family and {'kojo_active_info','set_kojo_color'}<=known.keys():
        return {'kojo_active_info'} if family=='default' else {family}


def verify_routes(files,selected):
    # Do not replace a miss by a hit. Compare the bound table against the
    # same complete selector and color domains as the existing palette.
    active=selected & _ROUTES
    if not active:return
    units={u.name:u for group in files.values() for u in group}
    for k in active:
        for op in units[k].ops:
            family=_family(units[k],op)
            if not family:continue
            if family==_TREAT:
                desired={_TREAT:_try_steps(op.value.args,units[_TREAT].params)}
            elif family=='default':
                desired={n:_try_steps((),u.params) for n,u in units.items() if re.fullmatch('m_kojo_color_k[0-9]+',n) and not u.method}
            else:
                ref=[o for o in units[family].ops if o.kind=='try-form' and _template(o.value)==_template(op.value)]
                if len(ref)!=1:raise Invalid('a4-palette-site:'+k)
                desired=dict(ref[0].routes or ())
            if (not desired or any(v is None for v in desired.values()) or len(op.routes or ())!=len(desired)
                    or dict(op.routes or ())!=desired):raise Invalid('a4-route-domain:'+k)
