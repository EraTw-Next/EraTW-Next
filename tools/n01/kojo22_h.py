"""V22H: reference-bounded frame translations and public service adapters."""
from dataclasses import replace
import re
from . import kojo_calls as kc, kojo_slots, kojo_frames, kojo21_a2 as a2, kojo21_a4 as a4
from .compiler import Private, PrivateText, Op
from .kojo_finish_a import MISC, _block
from .terms import Call, Format, Invalid, Unsupported, Slot, _index_shadowed, calls

_PINS={'m_kojo_message_palamcng_c_k11': ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_コマンド.ERB', 1274, '4141707a3cff9ea97ac918a1b9320adfad38b7d792fa54c4c202cfbc718522bf'), 'm_kojo_event_k17_22': ('ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/M_KOJO_K17_イベント.ERB', 3927, 'a437fee42b892a77b2ea138c4d8d60d330ca80adf4eed7145fc33f5093264554'), 'k17_onabare': ('ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/追加ファイル/M_KOJO_K17_口上固有追加イベント.ERB', 2323, 'bc2008e1ec85c785926cb1fa153ecde3725c18101233d44a4aa64e8dacd6d634'), 'kojo_option_k30_result_1': ('ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_イベント.ERB', 330, 'e4b2517436d77a667a2a581a5ea381dc09d014fe964798525cb079a733938841'), 'm_kojo_encounter_k30': ('ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_イベント.ERB', 665, '49ba9454e9a32e680304a595f4aa76f9b71f72e52d924f00c3eb32a7d27c8d17'), 'm_kojo_event_k30_gift': ('ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_イベント.ERB', 7461, 'a7f399ba5e5aed9c4d800360d44411b8bec7836f7a6d603b43e5d309f4ca1c7f'), 'k38_confederation_363_1': ('ERB/口上・メッセージ関連/個人口上/038 Koishi [こいし]/ERATW用古明地恋口上《想起之途》2020 11 11/M_KOJO_K38_(1)日常系コマンド.ERB', 1576, '605e785b4957cfd6d5d9843623fd3035b7428ed3d44aff526327131651180eb8'), 'm_kojo_中文自制_message_com_k38_436_1': ('ERB/口上・メッセージ関連/個人口上/038 Koishi [こいし]/ERATW用古明地恋口上《想起之途》2020 11 11/M_KOJO_K38_日常系コマンド.ERB', 1009, 'b9317b33a058504950be4d9af11121b9013a87368b4d36524b720b91b72f2e23'), 'k51_egg_conversation_interaction': ('ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_conversations.ERB', 1025, 'ce90a3cd91028687b967d8b22f0d87c774226fa403d8e3a828b396ed1b490811'), 'm_kojo_egg_event_k51_21': ('ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_events.ERB', 2734, '6cb304d47ebe880c7b967715c37d96df914bf863611e0994dc23b7fe9b79a0b4'), 'm_kojo_egg_message_com_k51_300': ('ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_everyday_commmands.ERB', 24, '3ca360788b3e98b298380851133337dd17a26ac6d72a15f9f76c1cee721139f9'), 'k51_egg_special_event': ('ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_special_events.ERB', 806, '7201988dae9fc1bf4308c649a8f567459c5cac7e9eb70be0691df72519c61d5e'), 'parseespeak': ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_functions.ERB', 4142, '4e023d8c374a8c92793216bee38e684df0e0d130f00afc0510dfc2cd0d035c64'), 'yuugispeak': ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_functions.ERB', 4151, '892d108494140a30264786c6981b5a93cb9cf3cda639eb5ea023a53ecb1d3380'), 'k60_does_parsee_know_you_raped_her': ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_functions.ERB', 4463, '03bf30b17faad6d24133fccf28f31bbbfebd92a8da363b62ef87813699e68ee1'), 'm_kojo_spevent_k60_4': ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 1350, 'e8dfe9ca30174a127dc7156f8bc5e2a70cc3d8cc90bebc7706860b3768fee1a0'), 'm_kojo_egg_event_k60_17': ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 5441, 'e3f19a6dce99db9b2fedbce39bcaedb8b8d2f36bb0cb89c12a98e9e2ef99ff68'), 'm_kojo_egg_event_k60_21': ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 6308, 'a1a22a10a876f4a2437220e3f8e9423b6355ef7254ca26abd4042ef799bb6860'), 'm_kojo_event_k70_1_enter_suzunaan': ('ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB', 1893, '0b819ce3523c0a63bb321dbb01623fd1eb7d3b9b9e9a801e0f02175261a4028c'), 'm_kojo_cb風_encounter_k74': ('ERB/口上・メッセージ関連/個人口上/074 Letty [レティ]/キャノボ風レティ/M_KOJO_K74_イベント.ERB', 135, '2146a1a52ef897c81d305f409395ee09b338f95a7e4c6d543af319e09c0d0716'), 'k77_show_aa': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_AA字符画.ERB', 3, '7dca80e09bf64abf259fef393a0e22a2fce2c25b841493b29bb98754184d3be2'), 'k77_job_efficiency': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_COMF.ERB', 75, 'bbb4d4cd7f566e6c25bdd0436117767ba9c9884a21b9ed033c5eee74f44d2d32'), 'k77_goodmorning_blowjob': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 2, '69f33a892b5ffbed8b5a43aaba10e852efffb2b2d82dd47d5f83ec18b3e17cb1'), 'k77_backhome_cum': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 100, '6a4877abe0e439680d9a6853f9850bb180842de127f569b7db87f4a141d41b50'), 'k77_lappillow_cunnilingus': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 220, 'd2ed2426000d755bfa90ac106c422e4acdd3c11c8a4f1268cd7f319657da56ce'), 'k77_lappillow_blowjob': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 369, 'a56c3479546ce22aa34192cc40635a5eda65bebddb725cb544d763282f2d482c'), 'k77_pettinghead_minoriko': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 555, '3ef0a729c51159f08793944a48845c5bcf15e341e6903a6973c617ccf9ada9f9'), 'k77_pettinghead_minoriko_fingering': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 673, 'd4583f189281f5ebfb0b0d3d67a58286335afda9c4adf7d3536e30be1ea41fe1'), 'k77_making_weirdtea_you': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 794, '2ca16b925d8a679842cc742c6c0f5f5dce1a45bf0fb8ae0981a22897257d4232'), 'k77_drinking_weirdmilk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 965, '00bc5a6558ae0af02b7fcc44f45fbcf535fd5c0bf0b3854acdc7818146a2e07f'), 'k77_making_weirdtea_shizuha': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 1063, '7baa0cd1d8a0d4efa6b826e49e617cd6b6d05e4f0e070bc53f3c6648dc9382fc'), 'k77_kotatsu_sex': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 1217, '0f3d0b85c341f34ae8e13db58fa0014e2f26df9fb3a0f769851936cab1e9979e'), 'k77_talkevent_goodnight_minoriko': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 1790, 'aaf9c87dc0b64bb0dbdb96f9d165478e340a16a6a284cce68a76a491fa791c7c'), 'k77_talkevent_goodnight_shizuha': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 2002, '268935187bdcbcba684ad910208f184e09dc6893e8c5c4570e98fdf5d70940e1'), 'k77_talkevent_afterdrunk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 2081, 'fc2bde21abc8b088111fbd468a3b880a9bf12b98c3a90b8b7df7f143f6e6b389'), 'k77_talkevent_whoismorelovely': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 2185, '5af2104ef9a3ac7403b0fd5c55ffd1cadaf8e791c32f35fdd0786bcdbcb821f8'), 'k77_getcamera': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 2234, 'becb03044b49eee1475935334303ac8490d656516fb4c8759094dabb38b3fb61'), 'k77_location_is_youkaimountain_outside': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 2, '067fd0d44c250a3ee9731040f9808293cd89f4ada6a76602649e6c46ddfb95ff'), 'k77_imageshow_withother': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 14, 'ffba7cfd800a28d4ad76b1ea8edb0458b948eedef81fcf4917e2f7b50bbe3e17'), 'k77_relationclear': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 28, '89a213199b8242f6aa8f7c9d8f5f7d2c275763eb70c4307b50eec241fb571f5f'), 'k77_getno_anotherone': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 41, 'c3640030572c1e15c3e66f9632dc43b295e63ef320dac40a89f1e95de356b3b0'), 'k77_matchperson_inpresence': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 57, '11ed6e89d7c1d9b708004081ea6fe339c524c664a92ca850d5a057526ea4ab64'), 'k77_rank_favor_inhigh': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 72, '5097c285634005f10c3b40ef8813b7e29ebc2a7007ba95b00149703265c468aa'), 'k77_prob': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 105, 'e5f6eb05d6f65b25b184496eec1253367cc96e0d1a78f52ea7f5a27336348b89'), 'k77_know_weirdtea': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 115, '77f809b144185c28fbb253e517d8854c4dc10e2872e2347941749746dd044ffe'), 'k77_randomselect_childnum': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 137, 'deb99e4fc0b8097e84e6940022421318476471b71631654a44603e7949019d77'), 'k77_get_lovenum': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_FUNCTION.ERB', 214, '30c6fe174c3d75a6c16a68ce45079503659eabeafe67051ccda0511a671e58c7'), 'k77_updatedate': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 174, '893d28f60e5b07d22b07748d9847a4ff90f35597f3f2d0f6cec5cdfdb51b83fc'), 'm_kojo_encounter_k77': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 324, 'a0c0e0356f4499215941dcb1e5d34b57e276ce525ed51b8fb531d470ed973f2e'), 'k77_encounter_in_herbedroom': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 367, '17879b2970d536b26d9db5ad92230d89d802348ad43962ce282492832ddb51f1'), 'k77_encounter_in_herfield': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 409, '268da1beddf026c5bb624c458383d91b671d268802379f61eb620d443447a423'), 'k77_encounter_in_herlivingroom': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 471, '3f74db9e94c336db304819eaf1f6dded8ae348254dc4bc425f5d77fbda3d2c43'), 'k77_encounter_in_herroom': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 501, '3e2b11ec1d8fbd897f776173c387344f5a3cb95a05c43f541ccf9f61f4f77291'), 'k77_encounter_in_herdirtyfloor': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 535, '45743277969638afa0fccbd68832658fd07c0cdb3d97678ad0d26381b8a0c36f'), 'k77_encounter_in_youkaimountain': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 604, 'ce520ff7cb26146f03a84f3fcd0eac5c22a6ad3ba4cf3ac26b5beecb35fda238'), 'k77_encounter_in_casualoutdoor': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 651, '057298f98be37a6f5eef12d6320ad894fdb0010f75058731cb7ed91fa79a614f'), 'k77_encounter_in_casualindoor': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 728, '08ee4666a1066b8f1fcffe50162e0722cd31879a4283bfdc6f179d4acbe995a8'), 'k77_encounter_livingtogether': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 767, '019bf387b64ea2904350253714e0ae731aad49a8527dd11f3d047ab3f97e2578'), 'k77_beforetrain': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 797, 'b59eb1f663098d4e99e14d74afe7222d81f5452ddaf1bb95c4085e34bdd2c299'), 'k77_maintalk_withother': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（三人相关）.ERB', 2, '0594d35c009bcca3e640ecdd18a76de67929351f240581e1eb3d7cb5d92bb21a'), 'k77_maintalk_inheat': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（发情与季节相关）.ERB', 2, '417943bcaf5bb7e4506df6a08b0e93190f57b9ee58d20c904cded3a252ae1932'), 'k77_maintalk_season': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（发情与季节相关）.ERB', 118, '72f6a92103533d4a6c05c3830a8b2b23e51167258c7c56bbfcaab75d274015f7'), 'k77_maintalk_location': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 2, '4160aac6a396f57318291189963731db2a6c0ae1d2ed5615a995d89c528519bb'), 'k77_maintalk_location_0': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 8, '0f47944d71e6cf78cd11f60054126a2670ca941e4fb4b2b7add7c7738215536b'), 'k77_maintalk_location_1': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 526, '3c64aec77036ef08031a4a7252353dc7616c04eaec139ffd79554f0f26bc730d'), 'k77_maintalk_location_2': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 931, '4e17011a863d7a485f67e8db1e3e7d87febed6209ce3e34645585378a2e2e3de'), 'k77_maintalk_location_3': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 1388, 'b10181d2687e661b10e9408596876f4b8bc35bf159811d69834083b797bcbd11'), 'k77_maintalk_location_4': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 1885, '4e624830cf026f7d0cf478402743aeda72d08dbc8f69e062fdd207d25626b36e'), 'k77_maintalk_location_5': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 2638, 'a7282bc6e0c6c1e30ba77b1072a799f0a490994a393249fd76c6ee0e070c100c'), 'k77_maintalk_location_6': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 3071, 'bde214764ddc014ce82240a68b340f0f4ef900d0deeee4c14a53154cb88ea7e9'), 'k77_maintalk_location_7': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 3695, 'edef9394c564e03709512a6398a8b5d4234e854c159ce13492bf3e16c3362ba4'), 'k77_maintalk_location_8': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 4184, 'cc89a14037beb8d2092440eeef6cbed40bab4637f6c66e8606f8ecb15f62f5e1'), 'k77_maintalk_location_9': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 4723, 'e4b5dde12abf93bf9eea027c2038202f9c0ab2b294454e3d39f2a48dcd16013a'), 'k77_maintalk_location_10': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 4731, '95a00122dd0ed2a4ee8dac53ff399db4efa01e55674bca64ba3a8d0f1e1917b3'), 'k77_maintalk_location_11': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（地点相关）.ERB', 4739, '46f73e4d6c575b9c846eeac4b5cd0a44743031344faff93900cce8ac6093ec4a'), 'k77_maintalk_working': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（工作与节日相关）.ERB', 2, 'da6579835cafcd20dbb72fc8ff06d377ef157df8abdbbd13caec4d50a360cd2f'), 'k77_maintalk_festival': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（工作与节日相关）.ERB', 185, 'ce38511742a9754302e4a78b25c9f70d7831400c1d36f0dcff4767e10f1c7cd1'), 'k77_datetalk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（约会相关）.ERB', 2, '7a6bbece4cb828c5abbab75d760f8aa4c35cc55fbbc56db36adb949c27994174'), 'k77_datetalk_ontheroad': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（约会相关）.ERB', 69, 'fbb3fbab68d67a6dfe3dcfdb66fd94e5ededc2f3c1203cb03a5fe35eb5e96a1b'), 'k77_datetalk_withother': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（约会相关）.ERB', 523, '6b07a53fcef9d19bd4dddcae782234099ea4763c8f9bfa6df5f22a886c628f55'), 'k77_datetalk_arrival': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（约会相关）.ERB', 1084, '9f93d7c34d0bd08b9307dc5b7597be32084813fed5cda10aefb5b946baae2136'), 'k77_datetalk_casual': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（约会相关）.ERB', 2294, '8efcd9f7f4f04816fcd0c8dad8cc898de339821634394d32a760fa437d6b577b'), 'k77_maintalk_casual': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_会话（通常）.ERB', 2, '10abcbd75e03d76ff9c04f196165dccb7c77b2427663d9324fa1753c633093f1'), 'm_kojo_message_com_k77_300_1': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 39, '375e0d0c443a464d21da42a0fec6b18d51d162b4a5a5090d3f7249e31fd3f315'), 'k77_embarrassingtalk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 80, '50e38ad38778b6637862e638a3ebf06271af8143fad87227a671a3a8823fb788'), 'k77_embarrassingtalk_casual': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 343, '9d84528f4b9170010bbb9d4a52998ea16c049e24ec0785105432b00ea1c74e1c'), 'k77_drunktalk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 395, 'fabf82e1186356c94f10c5c4c1c8f0e846299c6af3bc2721ae550048325f0894'), 'k77_angrytalk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 524, '668aabb02adc716ed171ff40aa6bb0fe032cd6b6057f5a1792cc5aea102d8305'), 'k77_banquettalk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 583, '106144b22dba790f5444237f0d98dbae82526f8d89d432c63455018bcb306378'), 'k77_goodnighttalk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 586, '8104f16e78d3c5dc9d883d093af1d7362e83e6eeb13467e65461ffee605192ee'), 'k77_maintalk': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 761, 'f86d8ac0779e9df70a677203ae0a780f15597af899bd669cb7c3c9429266ad43'), 'm_kojo_message_com_k77_368_1': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB', 5223, 'a5b2da504fa42d967f585d5a4d1582eca121b264efdc02d999c5da497f7a6625'), 'k77_reading_literature_fail': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_读书.ERB', 5, '60f58359c4a12728089b63e999d71c6f57d644614fe639ecd63487c2b90dce82'), 'k77_reading_literature_succ': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_读书.ERB', 169, '2e93bd2c02e3c2674f4d16e1bcaba0224b37c16008ac8dbb807f97939122e57e'), 'k77_reading_reference_fail': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_读书.ERB', 333, '2efc267c70d49c3d8323703c86d59afe8881b0f8618a801146545289a998ff64'), 'k77_reading_reference_succ': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_读书.ERB', 581, '1cad355aa6e34fcbe9a7d4a5e57cf8bdfc2c560ff5e00d88ad10cc9350f0fae0'), 'k77_reading_erobook': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_读书.ERB', 985, '2d390632702be2df6a728adc649cb554974069762b92616cfc3da098cdfde7ee'), 'k77_activity_thinking': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 5, 'f5b9e7efdc7c0329134989539f3b9f222f884d9923e954fa53417dc9fcb5bac8'), 'k77_activity_eating': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 203, '7cd0646ee2b622495690218b2a90cf7fa6007ca6c51f7c1fdafbe1ff472c684b'), 'k77_activity_cleaning': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 309, '9599102c2723651e953081598965ac6967186e81c435d9f17b3892a5936367b5'), 'k77_activity_exercising': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 426, 'bbaebc910402c3f24d09cb5a819cd4acd172cd92fd24fca22ed7e3ec1223cdd7'), 'k77_activity_reading': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 510, '5989ef18c24e66b92cef5bf829095fa2209053a96c9c3c01cef1785058988b24'), 'k77_activity_collecting': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 616, 'b3d30c2b11c4ed2cd41e49c85a229f0f2661469126c8cbb8b660f5c43c2963cd'), 'k77_activity_fishing': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 670, '79265e08964e7baa980e012728485592b0fb0bd7e7448e08c54b2aacb9006aac'), 'k77_activity_experimenting': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 778, 'a71b9e517013a45d91e4dbe3d0517476886e2681a542258dd35f14deeff415b1'), 'k77_activity_relaxing': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 832, 'f9be3581c1fc02368e5072ba2c9d172abb4b78c18416aef2999b306842758b62'), 'k77_activity_drinking': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 886, 'dd31a83e2dac731bdb8b814925d1231d23379781d3481cc11fc89d2db1d090c3'), 'k77_activity_shopping': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 940, 'c3f2414e2e87c5a4b3287b2c9134c521cca16a3bcb593b93ca5d5b2f9cc1019d'), 'k77_activity_beinglectured': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 994, 'b135e53ce92267fda406f4632190fda2d1744dc78f29d24009bcb46e146c8368'), 'k77_activity_snowsculpture': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 1052, 'c77818c7b9139ba3322db5e67ad5f9dd68c73564b1809eecec5ee1feea41f692'), 'k77_activity_kotatsu': ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_陪同行动.ERB', 1106, '23a550c0c64a6691f70eabf5c7af6634a5a809c093249479882bb56d79c1e275'), 'k142_configure': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 5, '97aec16b061f4d6b6787b96ca77d09b28e4aa856dc764aba32c5136b41e6dac1'), 'k142_configure_state': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 199, 'f0ef257ee32e80eaa9ca2c4d4413440d7a7a8bd2ed8841394d4f3af02a6a68db'), 'k142_setting_简介': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 255, 'ecd6ba2b3ee777e267ebe68de20cd3a02514783bb6aed903ad2ef17222b1bfa4'), 'k142_setting_胸围': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 278, 'df8a46758e3bebfda50311506154f6a93411dad118c9f69281882dd1c79cbf1f'), 'k142_setting_发情': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 410, 'fd77d86914a9d73fbc712a3ee218316f9ce19e1747edf8ca182bb657600a9172'), 'k142_setting_阴毛': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 519, '73a918e261f03b043764f78febbca324740af957c557745ad967fa6bb265871b'), 'k142_setting_人际关系': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 621, 'd92d312d6c84a76014c6a765449d616465a35b52328cc34bf80f261e971fc98b'), 'k142_setting_特质': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 703, '25c221f57f8db30c8f82a37ce848d6c1a8e8fb60f4dfa8ce3cf44c2a52998d90'), 'k142_setting_result': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 807, 'c656c4c36ecf74625ae5e7bb59a204854f6443b5e0f54b363cf3d501e2e6b308'), 'k142_defaults': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142 Update.ERB', 817, '43d4cc49db168bc1fa8f92287fea390da081d315d8e953dd1ddd358c537f901e'), 'm_kojo_encounter_k142': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_events.ERB', 206, '41ed5bc4ce2cb4ab6df90e41a5246457813629c8946cabbf3c5c0da118372d10'), 'm_kojo_event_k142_1': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_events.ERB', 578, '65f7b328abb5b7598b71c9c4f96444e605db3130c15a9298dace61bbdff69b28'), 'k142_holiday_greetings': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_functions.ERB', 151, '4588c34d6f608d6124326282102c74ca540f58f3227c43f4a18b15f659eea4dc'), 'k142_special_greetings': ('ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_functions.ERB', 380, 'eb313c2c182b5d73a95c8b14f35f37021480239f8a4fac34a9ead7f124f8c9e3'), 'm_kojo_event_k143_31': ('ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_イベント.ERB', 5443, '9b2d1dde0933f313dc5c339ff7004ad89082b9571312e1be78d07363040b4887'), 'yuma_daily_sex': ('ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_尤魔性処理.ERB', 4, '1c2bb4622a3244cdd7200e9ea30843961d20a62cf9793e40081326a05c80168c'), 'm_kojo_event_k151_21': ('ERB/口上・メッセージ関連/個人口上/151 YuugenMagan [ユウゲンマガン]/YuugenMagan/M_KOJO_K151_イベント.ERB', 2744, '70aa3f4b5d5030d8aabf76215b326827bb4280b63083cfa9be60a61256fc600d')}
_OLD={'m_kojo_event_k143_31': '31cfe7db99e54d4846bda2a0460ead317551e727dfb1249ee4fb19fce4a43bef', 'yuma_daily_sex': 'd2bb38c4937b426a1a12b780825a8471f8dd904ef4407ede33ae3681ed040f4b', 'm_kojo_event_k17_22': 'ff8401656050b7034b36365ef80527f0a989f97b822709f39a2b729bd6cfed2b', 'k17_onabare': '6c9ba2f78acbeaaa41ef73a350de56f429e18a4d5821a2155dd939ef30f54d7b', 'm_kojo_encounter_k30': '48808fcbf32678529e978970ed4e981a703e96dba1e86b52dd443c21d425fbd7', 'm_kojo_event_k30_gift': '0acf40259e9f932a6f2d2ad11054a8ffea6a6233348adcb073e794bc2e85850f', 'k38_confederation_363_1': 'cce612c4301c435688e2aca82dbeae02ef133d34cc12838c921298c8d6dc80cf', 'm_kojo_中文自制_message_com_k38_436_1': 'de0908f79767acefa95c755debca7429dac3cafb5f4dc0961a41755ed705fbcf', 'm_kojo_event_k70_1_enter_suzunaan': 'c2439a00838c391ca09a596d34189195e5760640727c8d03b3ca1397e28c5ea3', 'm_kojo_cb風_encounter_k74': '65a35a592ff540866f1fe730384bf6d7b34e09051e40a4b2ef41d1d61ae4047d'}
_COLOR=('k77_activity_beinglectured', 'k77_datetalk_withother', 'k77_encounter_in_casualindoor', 'k77_encounter_in_casualoutdoor', 'k77_encounter_in_herbedroom', 'k77_encounter_in_herdirtyfloor', 'k77_encounter_in_herfield', 'k77_encounter_in_herlivingroom', 'k77_encounter_in_herroom', 'k77_encounter_in_youkaimountain', 'k77_encounter_livingtogether', 'k77_kotatsu_sex', 'k77_maintalk_festival', 'k77_maintalk_location_4', 'k77_maintalk_location_6', 'k77_maintalk_withother', 'k77_talkevent_goodnight_minoriko', 'k77_talkevent_whoismorelovely')
_EMPTY=True
_EGG='m_kojo_egg_message_com_k51_300'
_VISIT='m_kojo_event_k70_1_enter_suzunaan'
_MEET='m_kojo_cb風_encounter_k74'
_GIFT='m_kojo_event_k30_gift'
_MAP='k77_maintalk_location'
_DIALOG='ERB/fromEN/DIALOGUE_SEX.ERB'
_GIFTS='ERB/イベント関連/贈り物関連/贈り物.ERB'
_PAGES=('简介','胸围','发情','阴毛','人际关系','特质')


def _site(r):
    return (not r['conflict'] and _PINS.get(r['name'].casefold())==(r['path'],r['line'],r['raw_hash']))


def frame(r,previous,u,held,prior=None):
    """Alternative witness at the two frame gates, before incoming is formed."""
    k=u.name
    if (k not in (_EGG,_VISIT,_MEET,'k17_onabare','yuma_daily_sex') or k in held or not _site(r)
            or u.source_name!=r['name'] or u.header.line!=r['line'] or u.method or u.returns
            or u.prefix_calls or not kc.auxiliary_frame(u)):
        return False
    def ints(x):
        return all(type(d) is Private and d.size==1 and not d.const and not d.initial for d in x.private)
    def value(x):
        if not x.params:
            return ()
        if len(x.params)==1:
            p,=x.params
            cells={'ARG'}|{d.name for d in x.private if type(d) is Private and d.size==1}
            if p.default==0 and p.dest.bank in cells and p.dest==Slot(p.dest.bank,(0,)):
                return (int,)
        return None
    if not ints(u) or value(u) is None:
        return False
    if k==_EGG:
        return (prior is None and r['status']=='added' and r['kind']=='event' and value(u)==(int,)
                and u.params[0].dest.bank=='ARG' and len(u.private)==1 and u.private[0].dynamic
                and u.private[0].name.upper()=='TOPIC' and kojo_frames._bounded(u,(200,100)))
    before=previous.get((r['old_path'],r['old_line']))
    if (not prior or not before or before.get('conflict') or before['raw_hash']!=_OLD.get(k)
            or prior.header.line!=r['old_line'] or prior.name!=k or r['status']!='changed'
            or prior.issues or prior.method or prior.returns or prior.prefix_calls or not prior.ops
            or not ints(prior) or value(prior) is None):
        return False
    if k in (_VISIT,_MEET):
        if r['kind']!='event' or not kojo_frames._bounded(u,(200,100)):
            return False
        if k==_MEET:
            # No caller passes a counter. The new FIRSTTIME gate owns the
            # decision and the real option callback owns its effects.
            return (not prior.params and not u.params and not u.private
                    and len(prior.private)==1 and prior.private[0].name.upper()=='LCOUNT'
                    and any(c.name=='firsttime' for op in u.ops for c in calls(op.value))
                    and any(op.kind=='call' and op.value==Call('kojo_cb風_option_k74_result_1',()) for op in u.ops)
                    and u.ops[-1].kind=='return' and u.ops[-1].value==1)
        # A string-valued predecessor is not a numeric companion. C4 has
        # a private numeric route for callers using the release follower.
        return (all(d.name in {p.dest.bank for p in prior.params} for d in prior.private)
                and value(u)==(int,) and len(u.private)<=1)
    if r['kind']!='auxiliary' or value(prior)!=value(u):
        return False
    # Only spelling changed in the two pinned blocks. Retain ordered scalar
    # lifetimes, not just a count of fields or a guessed shared variable.
    def folded(s):
        return s.replace('経験','经验').replace('累計','累计').replace('無','无').replace('値','值').replace('男を','男人を')
    if len(u.private)!=len(prior.private):
        return False
    return all(a.dynamic==b.dynamic and folded(a.name)==folded(b.name) for a,b in zip(prior.private,u.private))


def conditional(r,owner,selector,prefix,unique,package):
    # The native selector still decides at runtime. There must not be a
    # second handler that the palette proof would silently omit.
    return bool(not package.opaque and r['name'].casefold() in _COLOR and _site(r) and r['kind']=='auxiliary'
                and owner and selector is not None and kc._book(r)==kc._book(owner) and prefix==('','_')
                and kojo_slots.conditional_prefixes(owner,selector)==prefix
                and unique['m_kojo_color_k77']==1 and not unique['m_kojo__color_k77'] and not package.labels['m_kojo__color_k77'])


def decl(new):
    src=a2._text(new,'ERB/DIM.ERH')
    path=_PINS['m_kojo_encounter_k142'][0].rpartition('/')[0]+'/K142C_MOMOYODIM.ERH'
    data=a2._text(new,path)
    out=[]
    if re.search(r'(?m)^#DIM CHARADATA SAVEDATA GIFT_GAVE,\s*101\b',src):
        out.append('#DIM CHARADATA SAVEDATA V22H_GAVE, 101\n')
    if re.search(r'(?m)^#DIM GLOBAL SAVEDATA K142_UPDATE,\s*100\b',data):
        out.append('#DIM GLOBAL SAVEDATA V22H_UPDATE, 100\n')
    return ''.join(out).encode()


def _dialogue(new,add):
    # Specialize names, not gains. Keep ordered EXP, JUEL, both history
    # directions, the cost/energy tail, and the original final WAIT.
    text=a2._text(new,_DIALOG)
    body=_block(text,'DIALOGUE_SEX')
    if body.count('$DIALOGUE_SEX_PARTS_PROCESS')!=1 or body.count('GOTO DIALOGUE_SEX_PARTS_PROCESS')!=1:
        return
    body=body.replace('$DIALOGUE_SEX_PARTS_PROCESS','WHILE 1')
    body=body.replace('GOTO DIALOGUE_SEX_PARTS_PROCESS\nENDIF','CONTINUE\nENDIF\nBREAK\nWEND')
    history=_block(text,'DIALOGUE_SEX_SET_VIRGINITY_HISTORY')
    # Convert only literal source aliases. No unknown alias -> slot zero.
    exp=a2._columns(new,'EXP')
    def gain(m):
        return 'CALL V22H_GAIN('+str(exp[m[1]])+',' if m[1] in exp else m[0]
    body=re.sub(r'CALL AddEXPOrdered\("([^"\n]+)",',gain,body)
    if re.search(r'(?im)^\s*CALL AddEXPOrdered\b',body):
        return
    gain_body=_block(a2._text(new,a2._Q),'QOL_ADDEXP')
    gain_body=gain_body.replace('EXP_TR(EXP_ID)','V21A2_LABEL(EXP_ID)').replace('C_YELLOW','0xFFFF00').replace('C_RED','0xFF0000')
    if 'PRINT_MODE != -1' not in gain_body or 'TCVAR:C_ID:(400 + EXP_ID) += ACTUAL_MOD' not in gain_body:
        return
    # Dialogues pass OutputMode=1 or -1. Translate that convention at the call,
    # keeping the QOL method's actual mode 2 alignment and muted mode -1.
    gain_body=gain_body.replace('SIF MOD_NUM == 0','SIF PRINT_MODE == 1\n    PRINT_MODE = 2\nSIF MOD_NUM == 0',1)
    add(a2._Q,'QOL_ADDEXP','gain',gain_body,4)
    juel=_block(a2._text(new,MISC),'JUEL_UP_SPECIAL_ORDERED').replace('C_PINK','0xFFCCFF')
    add(MISC,'JUEL_UP_SPECIAL_ORDERED','juel',juel,6)
    body=body.replace('CALL DIALOGUE_SEX_SET_VIRGINITY_HISTORY(', 'CALL V22H_HISTORY(').replace('CALL JUEL_UP_SPECIAL_ORDERED(', 'CALL V22H_JUEL(')
    add(_DIALOG,'DIALOGUE_SEX_SET_VIRGINITY_HISTORY','history',history,8)
    add(_DIALOG,'DIALOGUE_SEX','dialogue',body,10)


class ProjectionTrace:
    def __init__(self):
        self.errors = {}
        self.blocked = {}

    def require(self, caller, line, target):
        if target in self.errors or target in self.blocked:
            self.blocked.setdefault(caller, set()).add((line, target))


def prepare(new,scope,package,project_in,aliases,ports, *, trace=None):
    if package.opaque or scope.kojo_base or not (scope.native and scope.engine_ordered and scope.headers_known):
        return {}
    sources={}
    def add(path,name,tag,body,n):
        key='v22h_'+tag
        if (not body or not body.casefold().startswith('@'+name.casefold()) or package.labels[key]
                or package.declarations[key.upper()] or scope.has_shared(key) or _index_shadowed(key.upper(),scope)):
            return
        data=('@'+key.upper()+body[1+len(name):]).encode()
        sources[key]=path,data,n,name
    misc=a2._text(new,MISC)
    common=a2._text(new,a4._COMMON)
    add(a4._COMMON,'DAY_TO_DATE','day',_block(common,'DAY_TO_DATE'),1)
    add(MISC,'PRINT_DATE_F_YOUKAI_SEASON','season',_block(misc,'PRINT_DATE_F_YOUKAI_SEASON'),0)
    date=_block(misc,'PRINT_DATE_F_YOUKAI').replace('PRINT_DATE_F_YOUKAI_SEASON()', 'V22H_SEASON()').replace('DAY_TO_DATE(ARG)','V22H_DAY(ARG)')
    add(MISC,'PRINT_DATE_F_YOUKAI','date',date,2)
    # Never use the old text-only SPTALK for the mixed-media call sites.
    if 'v22s_sptalk' in ports and len(ports['v22s_sptalk'][2].params)==8:
        speak=_block(misc,'CUTSCENESPEAK').replace('CALL SPTALK,','CALL V22S_SPTALK,')
        add(MISC,'CUTSCENESPEAK','scene',speak,4)
    if 'v21a4_runoff' in ports:
        target=_block(common,'TARGETSET_CHECK')
        add(a4._COMMON,'TARGETSET_CHECK','targets',target,1)
        run=ports['v21a4_runoff'][1].decode('utf8').replace('CALL TARGETSET_CHECK','CALL V22H_TARGETS')
        add(MISC,'V21A4_RUNOFF','runoff',run,2)
    # K142 holiday ticket. Store the full packed number, not the object ID.
    # Read the exact ring cell back into the GIFT dispatch after CFLAG update.
    bank='GIFT_GAVE' if a2._char(scope,'GIFT_GAVE',101) else 'V22H_GAVE'
    if a2._char(scope,bank,101):
        gift=_block(misc,'GIFT_EVENT')
        gift=gift.replace('GET_GIFTDATA(CFLAG:CHARA:送出的礼物, "回数")','(CFLAG:CHARA:388 / 10000000000000000)')
        gift=gift.replace(':送出的礼物',':388').replace(':デート中',':12').replace('GIFT_GAVE:',bank+':')
        gift=gift.replace('CFLAG:CHARA:388 = GIFT_ID','CFLAG:CHARA:388 = '+bank+':CHARA:(渡した回数 % 100)')
        gift=gift.replace('CALL KOJO_MESSAGE_SEND("GIFT", 6, CHARA, GIFT_ID,','CALL KOJO_MESSAGE_SEND("GIFT", 6, CHARA, CFLAG:CHARA:388,')
        if not package.labels['create_gift_from_chara']:
            make=_block(a2._text(new,_GIFTS),'CREATE_GIFT_FROM_CHARA')
            add(_GIFTS,'CREATE_GIFT_FROM_CHARA','make',make,3)
            gift=gift.replace('CALL CREATE_GIFT_FROM_CHARA(', 'CALL V22H_MAKE(')
        add(MISC,'GIFT_EVENT','gift',gift,1)
    _dialogue(new,add)
    view=kc.helper_symbols(scope,[(k,b) for k,(_,b,_,_) in sources.items()]+[(k,b) for k,(_,b,u) in ports.items() if k=='v21a2_label' and u.method])
    def source_line(key, offset):
        path, data, _, name = sources[key]
        text = a2._text(new, path)
        header = re.search(r'(?im)^[ \t]*@' + re.escape(name) + r'\b', text)
        if not header:
            return None
        line = text.count('\n', 0, header.start()) + 1
        if offset and len(_block(text, name).splitlines()) == len(data.splitlines()):
            line += offset - 1
        return line

    result={}
    for k,(path,b,n,_) in sources.items():
        try:
            group=project_in(b,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=view)
        except (Invalid,Unsupported) as exc:
            if trace is None:
                raise
            cause = f'{type(exc).__name__}: {exc}'
            at = getattr(exc, 'at', None)
        else:
            if len(group)!=1:
                continue
            u,=group
            if not u.issues:
                if u.name==k and not u.prefix_calls and kc.auxiliary_frame(u) and len(u.params)==n and bool(u.method)==(b'#FUNCTION' in b):
                    result[k]=path+'#'+k,b,u
                continue
            cause, at = u.issues[0].code, u.issues[0].at
            if trace is None:
                raise Invalid(cause)
        # Plain Invalid/Unsupported carry no span: point at the actual header,
        # never at line one of the synthetic block or at the caller.
        trace.errors[k] = dict(code='PROJECTION_FAILED', path=path,
                               line=source_line(k, at.line if at else None), cause=cause)
    # Preserve the direct edges before pruning a private bundle.
    while True:
        bad = set()
        for k, (_, _, u) in result.items():
            for op in u.ops:
                for edge in calls(op.value):
                    if not edge.name.startswith('v22h_') or edge.name in result:
                        continue
                    if (edge is op.value and op.kind in ('trycall', 'tryjump') and edge.name not in sources
                            and not package.labels[edge.name] and None not in edge.args):
                        continue
                    bad.add(k)
                    if trace is not None:
                        line = source_line(k, op.at.line)
                        if edge.name in trace.errors or edge.name in trace.blocked:
                            trace.require(k, line, edge.name)
                        else:
                            trace.errors.setdefault(k, dict(code='REQUIRED_DEPENDENCY', path=sources[k][0],
                                line=line, cause='unresolved-call', target=edge.name))
        if not bad:
            return result
        for k in bad:
            del result[k]


def project(raw,requests,held,scope,ports, *, trace=None):
    lines=None
    grant=set()
    for r in requests:
        k=r['name'].casefold()
        if k in held or not _site(r):
            continue
        if lines is None:
            lines=raw.decode('utf8').split('\n')
        a,z=r['line']-1,min(r['end'],len(lines))
        part=lines[a:z]
        if not part or not re.match(r'^\s*@'+re.escape(k)+r'\b',part[0].lstrip('\ufeff').casefold()):
            continue
        if k==_EGG:
            # ARG is a fresh value cell. Topic is a different dynamic cell;
            # never rename $TOPIC or the same word in displayed sentences.
            if any(re.search(r'\bARG\b',s.partition(';')[0],re.I) for s in part):
                continue
            for j,s in enumerate(part):
                code=s.partition(';')[0].strip()
                if re.fullmatch(r'#DIM DYNAMIC (Counter|V21A3_COUNT)',code,re.I):
                    part[j]=''
                elif code.startswith(('@','SIF ','IF ','ELSEIF ','CALL ')):
                    part[j]=re.sub(r'\b(?:Counter|V21A3_COUNT)\b','ARG',s,flags=re.I)
        elif k==_VISIT:
            if not any(re.search(r'\bARG\b',s.partition(';')[0]) for s in part):
                for j,s in enumerate(part):
                    if s.strip()=='#DIM 付き添い':
                        part[j]=''
                    elif s.lstrip().startswith(('@','IF ','ELSEIF ','SIF ')):
                        part[j]=s.replace('付き添い','ARG')
        elif k=='k38_confederation_363_1' and _EMPTY:
            # Process.ScriptProc: reaching a FunctionLabelLine writes RESULT=0
            # on a procedure exit. No other RESULT slots are touched.
            for j,s in enumerate(part):
                if re.fullmatch('CALL TwilightStruggle_END_OF_TURN',s.partition(';')[0].strip(),re.I):
                    part[j]='RESULT = 0'
        elif k.startswith('k77_'):
            for j,s in enumerate(part):
                if 'CFLAG:77:ONCE_LIVING_INYOURHOME' in s and not s.lstrip().startswith(';'):
                    part[j]=s.replace('CFLAG:77:ONCE_LIVING_INYOURHOME','CFLAG:77:1003')
        elif k.startswith('k142_') and (k.startswith('k142_setting_') or k in ('k142_defaults','k142_configure','k142_configure_state')):
            for j,s in enumerate(part):
                code=s.partition(';')[0].strip()
                if not code:
                    continue
                if scope.has_shared('V22H_UPDATE') and not scope.has_shared('K142_UPDATE'):
                    s=re.sub(r'\bK142_UPDATE(?=:)', 'V22H_UPDATE',s)
                for word,tag in [('PRINT_DATE_F_YOUKAI_SEASON','season'),('PRINT_DATE_F_YOUKAI','date')]:
                    key='v22h_'+tag
                    if word+'(' in s and key in ports:
                        s=s.replace(word+'(',key.upper()+'(')
                        grant.add(key)
                    elif trace is not None and word+'(' in code:
                        trace.require(k, a+j+1, key)
                if k=='k142_configure_state':
                    # These six captions are entirely CJK: no case, underscores
                    # or Latin word initials to change via CAP_PROCESS(...,5).
                    if code=='$REPRINT':
                        s='DO'
                    elif code=='GOTO REPRINT':
                        s='LOOP 1'
                    elif code=='$RETRY' and not any('GOTO RETRY' in t for t in part):
                        s=''
                    elif code.startswith('PRINTBUTTON CAP_PROCESS('):
                        s=s.replace('CAP_PROCESS(TOLOWER(REPLACE(DISP_NAME:DISPLAYED,"_"," ")),5)','DISP_NAME:DISPLAYED')
                    elif code=='TRYCALLFORM K142_SETTING_RESULT(RESULT)':
                        s='TRYCALL K142_SETTING_RESULT(RESULT)'
                    elif code.startswith(('FOR DISPLAYED,','CASE 8002 TO')):
                        s=s.replace('VARSIZE("DISP_NAME")+8002','8008').replace('VARSIZE("DISP_NAME")','6')
                part[j]=s
        else:
            link=None
            if k in ('parseespeak','yuugispeak','m_kojo_event_k151_21'):
                link=('CUTSCENESPEAK','scene')
            elif k=='k60_does_parsee_know_you_raped_her':
                link=('V21A4_RUNOFF','runoff')
            elif k=='k142_holiday_greetings':
                link=('GIFT_EVENT','gift')
            elif k in ('m_kojo_egg_event_k51_21','m_kojo_spevent_k60_4','k142_special_greetings'):
                link=('DIALOGUE_SEX','dialogue')
            if link:
                call = re.compile(r'^(\s*CALL\s+)'+link[0]+r'\b', re.I)
                key = 'v22h_'+link[1]
                for j,s in enumerate(part):
                    if key in ports:
                        part[j]=call.sub(r'\1V22H_'+link[1].upper(),s)
                    elif trace is not None and call.match(s):
                        trace.require(k, a+j+1, key)
        lines[a:z]=part
    if grant:
        scope=kc.helper_symbols(scope,[(k,ports[k][1]) for k in sorted(grant)])
    return (raw if lines is None else '\n'.join(lines).encode()),scope


def route(r,u,op,known,package):
    # Keep the original VM TRY, including out-of-range misses. Only admit a
    # complete finite, unambiguous, zero-argument resolver family.
    if package.opaque or not _site(r) or op.kind!='try-form' or op.exact_target or not isinstance(op.value,Format):
        return None
    if u.name==_MAP and op.at.line==5:
        prefix=_MAP+'_'
        expected={prefix+str(i) for i in range(12)}
        pattern=prefix+r'[0-9]+'
    elif u.name=='k142_configure_state' and op.at.line==223:
        prefix='k142_setting_'
        expected={prefix+s for s in _PAGES}
        pattern=prefix+'(?:'+'|'.join(_PAGES)+')'
    else:
        return None
    fields=op.value.fragments
    if len(fields)!=2 or not isinstance(fields[0],str) or fields[0].casefold()!=prefix:
        return None
    if u.name==_MAP and getattr(fields[1],'bank',None)!='MAIN_MAP':
        return None
    if u.name=='k142_configure_state' and getattr(fields[1],'bank',None)!='DISP_NAME':
        return None
    actual={k for k in known if re.fullmatch(pattern,k)}
    if actual!=expected or any(n and re.fullmatch(pattern,k) and (k not in expected or n!=1) for k,n in package.labels.items()):
        return None
    if any(k not in _PINS or not kc.auxiliary_frame(known[k]) or known[k].method or known[k].params for k in expected):
        return None
    return expected
