"""Generated X incoming projection. No new evaluator, runtime or public label.

Controller integration in kojo_candidate._prepare_link
  raw = lexicon.project(raw)
  raw = kojo_bulk_terms.project(raw, requests, self.retained)
  method_scope, bindings = kojo_bulk_terms.view(
      method_scope, providers, requests, self.retained, package, unique)
  group = project_in(raw, folder=folder, aliases=aliases, symbols=method_scope)
  group = kojo_bulk_terms.project_ast(group, bindings, requests, self.retained)

providers maps existing private names to typed units, e.g. field_a.units.
providers can be field_a.units. Existing field_a.attach resolves private edges.
Keep field_a.guard and all finish_c required/connect/freeze steps unchanged.
Keep physical_spans(group, physical, raw, field_a.source_lines) unchanged.
Reports describe static candidates. They are neither selection nor acceptance.
"""
from dataclasses import replace
import re

from .kojo_support import _redirect
from .terms import (Invalid, Unsupported, _conditional_parts, _quoted_end,
                    interpolation_end)

# Metadata only. No dialogue or reference procedure bodies are embedded.
ALLOWED = {'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_イベント.ERB': {'2702': [3179, 'm_kojo_event_k11_15'], '4177': [4299, 'm_kojo_event_k11_24'], '4300': [4402, 'm_kojo_event_k11_25']}, 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_愛撫系コマンド.ERB': {'1788': [1791, 'm_kojo_message_com_k11_11'], '1792': [1890, 'm_kojo_message_com_k11_11_1']}, 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB': {'3911': [3915, 'm_kojo_message_com_k11_421'], '3916': [4018, 'm_kojo_message_com_k11_421_1']}, 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_派生コマンド.ERB': {'836': [839, 'm_kojo_message_scom_k11_17'], '883': [885, 'm_kojo_message_scom_k11_19']}, 'ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/華扇/M_KOJO_K43_コマンド.ERB': {'3812': [3815, 'm_kojo_message_com_k43_330'], '3816': [4286, 'm_kojo_message_com_k43_330_1']}, 'ERB/口上・メッセージ関連/個人口上/082 Maribel [メリー]/メリー/M_KOJO_K82_日常系コマンド.ERB': {'2983': [2986, 'm_kojo_message_com_k82_436'], '2987': [3054, 'm_kojo_message_com_k82_436_1'], '3769': [3772, 'm_kojo_message_com_k82_660'], '3773': [3786, 'm_kojo_message_com_k82_660_1']}, 'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/サグメ/M_KOJO_K110_日常系コマンド.ERB': {'2114': [2117, 'm_kojo_message_com_k110_368'], '2118': [2486, 'm_kojo_message_com_k110_368_1']}, 'ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_イベント.ERB': {'721': [931, 'm_kojo_event_k111_1']}, 'ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_日常系コマンド.ERB': {'5672': [5680, 'm_kojo_message_com_k111_414'], '5681': [6075, 'm_kojo_message_com_k111_414_1'], '6101': [6104, 'm_kojo_message_com_k111_415']}, 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_イベント.ERB': {'4181': [5077, 'm_kojo_event_k139_2']}, 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_愛撫系コマンド.ERB': {'106': [109, 'm_kojo_message_com_k139_1'], '110': [374, 'm_kojo_message_com_k139_1_1']}, 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_日常系コマンド.ERB': {'16': [22, 'm_kojo_message_com_k139_300'], '23': [379, 'm_kojo_message_com_k139_300_1'], '3674': [3677, 'm_kojo_message_com_k139_332'], '3678': [3893, 'm_kojo_message_com_k139_332_1'], '14888': [15899, 'm_kojo_message_com_k139_405_1']}, 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_関数ライブラリ.ERB': {'497': [517, 'k139_print_child']}, 'ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_everyday_commmands.ERB': {'1003': [1006, 'm_kojo_message_com_k142_304'], '1007': [1266, 'm_kojo_message_com_k142_304_1']}, 'ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_日常系コマンド.ERB': {'16': [22, 'm_kojo_message_com_k143_300'], '23': [644, 'm_kojo_message_com_k143_300_1'], '645': [1224, 'yuma_affiliation_talk'], '2433': [2436, 'm_kojo_message_com_k143_302'], '2437': [3003, 'm_kojo_message_com_k143_302_1']}, 'ERB/口上・メッセージ関連/個人口上/151 YuugenMagan [ユウゲンマガン]/YuugenMagan/M_KOJO_K151_日常系コマンド.ERB': {'1638': [1641, 'm_kojo_message_com_k151_332'], '1642': [1900, 'm_kojo_message_com_k151_332_1']}, 'ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_FUNC.ERB': {'549': [624, 'rika_sex'], '957': [1013, 'rika_sex_主动']}, 'ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_性交系コマンド.ERB': {'7': [10, 'm_kojo_message_com_k47_60'], '79': [82, 'm_kojo_message_com_k47_61'], '150': [153, 'm_kojo_message_com_k47_62'], '214': [217, 'm_kojo_message_com_k47_63'], '347': [350, 'm_kojo_message_com_k47_65'], '387': [390, 'm_kojo_message_com_k47_66'], '427': [430, 'm_kojo_message_com_k47_67'], '467': [470, 'm_kojo_message_com_k47_68'], '507': [510, 'm_kojo_message_com_k47_69'], '547': [550, 'm_kojo_message_com_k47_70']}, 'ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_愛撫系コマンド.ERB': {'8': [11, 'm_kojo_message_com_k47_0'], '233': [236, 'm_kojo_message_com_k47_3'], '370': [373, 'm_kojo_message_com_k47_5'], '434': [437, 'm_kojo_message_com_k47_6'], '529': [532, 'm_kojo_message_com_k47_7'], '607': [610, 'm_kojo_message_com_k47_8'], '665': [668, 'm_kojo_message_com_k47_9'], '783': [786, 'm_kojo_message_com_k47_11'], '869': [873, 'm_kojo_message_com_k47_12'], '916': [919, 'm_kojo_message_com_k47_13'], '981': [986, 'm_kojo_message_com_k47_19'], '987': [990, 'm_kojo_message_com_k47_20']}, 'ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_派生コマンド.ERB': {'280': [282, 'm_kojo_message_scom_k47_6'], '315': [317, 'm_kojo_message_scom_k47_7'], '781': [826, 'm_kojo_message_scom_k47_13_2'], '830': [832, 'm_kojo_message_scom_k47_14'], '864': [866, 'm_kojo_message_scom_k47_15']}, 'ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_セクハラコマンド.ERB': {'2049': [2518, 'm_kojo_momo_message_com_k10_330_1']}, 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_functions.ERB': {'196': [857, 'k60_get_bridge_passerby_trouble'], '2350': [2436, 'k60_netori_reaction'], '3057': [3122, 'k60_full_undressing'], '3123': [3340, 'k60_first_undressing']}, 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB': {'4730': [4853, 'm_kojo_egg_event_k60_14'], '4854': [5404, 'm_kojo_egg_event_k60_15'], '7394': [7495, 'm_kojo_egg_event_k60_24'], '8110': [8220, 'm_kojo_egg_event_k60_28'], '9108': [9145, 'm_kojo_egg_event_k60_permission_1'], '9146': [9172, 'm_kojo_egg_event_k60_permission_2'], '9617': [9757, 'm_kojo_egg_event_k60_aftertrain_end']}, 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB': {'22': [28, 'm_kojo_egg_message_com_k60_300'], '29': [130, 'm_kojo_egg_message_com_k60_300_1'], '131': [299, 'm_kojo_egg_message_com_k60_300_date'], '571': [657, 'm_kojo_egg_message_com_k60_300_sleep'], '658': [694, 'm_kojo_egg_message_com_k60_300_bath'], '695': [768, 'm_kojo_egg_message_com_k60_300_drunk'], '1956': [2603, 'm_kojo_egg_message_com_k60_300_other'], '3536': [3539, 'm_kojo_egg_message_com_k60_304'], '3540': [3864, 'm_kojo_egg_message_com_k60_304_1'], '3926': [3929, 'm_kojo_egg_message_com_k60_306'], '3930': [4134, 'm_kojo_egg_message_com_k60_306_1'], '4484': [4487, 'm_kojo_egg_message_com_k60_332'], '4488': [4697, 'm_kojo_egg_message_com_k60_332_1'], '4911': [4914, 'm_kojo_egg_message_com_k60_350'], '4915': [5288, 'm_kojo_egg_message_com_k60_350_1']}, 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_絶頂.ERB': {'1497': [1628, 'm_kojo_egg_message_palamcng_a_k60_1']}, 'ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_MARRIAGE.ERB': {'171': [336, 'm_kojo_幽香南风天_event_k68_custom_wedding']}, 'ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_日常系指令.ERB': {'23': [30, 'm_kojo_幽香南风天_message_com_k68_300'], '31': [323, 'm_kojo_幽香南风天_message_com_k68_300_1']}, 'ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_重复事件.ERB': {'681': [731, 'yuka_sw_timetalk']}, 'ERB/口上・メッセージ関連/個人口上/126 Shion [紫苑]/铃紫苑/育儿事件.ERB': {'75': [102, 'm_kojo_铃紫苑_event_k126_child_raising_回復'], '103': [127, 'm_kojo_铃紫苑_event_k126_child_raising_離乳'], '128': [170, 'm_kojo_铃紫苑_event_k126_child_raising_玩具'], '171': [201, 'm_kojo_铃紫苑_event_k126_child_raising_つかまり立ち'], '202': [235, 'm_kojo_铃紫苑_event_k126_child_raising_よちよち'], '236': [270, 'm_kojo_铃紫苑_event_k126_child_raising_会話寸前'], '271': [310, 'm_kojo_铃紫苑_event_k126_child_raising_喋る']}, 'ERB/口上・メッセージ関連/個人口上/135 Mike [ミケ]/三色之花/M_KOJO_K135_日常系指令.ERB': {'4720': [4723, 'm_kojo_三色之花_message_com_k135_410'], '4724': [4904, 'm_kojo_三色之花_message_com_k135_410_1']}, 'ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_MARRIAGE.ERB': {'186': [640, 'm_kojo_event_k140_custom_wedding']}, 'ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖梦口上0.004α/妖梦，保守，但是不保守/M_KOJO_K23_1_イベント.ERB': {'158': [317, 'm_kojo_审查中_encounter_k23']}, 'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉TOKI/古明地觉/M_KOJO_K49_日常系コマンド.ERB': {'27': [1749, 'm_kojo_toki_message_com_k49_300_1']}, 'ERB/口上・メッセージ関連/個人口上/054 Patchouli [パチュリー]/ぱちぇ/M_KOJO_K54_イベント.ERB': {'286': [584, 'm_kojo_event_k54_1']}, 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB': {'555': [672, 'k77_pettinghead_minoriko']}, 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB': {'324': [366, 'm_kojo_encounter_k77'], '651': [727, 'k77_encounter_in_casualoutdoor'], '944': [1343, 'm_kojo_spevent_k77_2'], '6825': [7025, 'm_kojo_event_k77_31']}, 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB': {'2735': [2738, 'm_kojo_message_com_k77_309']}, 'ERB/口上・メッセージ関連/個人口上/117 Gengetsu [幻月]/幻月/M_KOJO_K117_絶頂.ERB': {'21': [174, 'm_kojo_message_palamcng_b_k117']}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_イベント.ERB': {'955': [1040, 'm_kojo_spevent_k30_3'], '1526': [1868, 'm_kojo_event_k30_2'], '6006': [6147, 'm_kojo_event_k30_27'], '8002': [8104, 'm_kojo_event_k30_panchira']}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_カスタム.ERB': {'303': [426, 'm_kojo_message_com_k30_271']}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_奉仕系コマンド.ERB': {'177': [184, 'm_kojo_message_com_k30_81'], '1009': [1012, 'm_kojo_message_com_k30_85'], '1528': [1531, 'm_kojo_message_com_k30_89']}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_日常系コマンド.ERB': {'29': [61, 'm_kojo_message_com_k30_300'], '3475': [3478, 'm_kojo_message_com_k30_304'], '4886': [4889, 'm_kojo_message_com_k30_350'], '4890': [5229, 'm_kojo_message_com_k30_350_1'], '5798': [5803, 'm_kojo_message_com_k30_360'], '6681': [6683, 'm_kojo_message_com_k30_368'], '7091': [7094, 'm_kojo_message_com_k30_410']}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_派生コマンド.ERB': {'20': [22, 'm_kojo_message_scom_k30_1']}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_絶頂.ERB': {'842': [889, 'm_kojo_message_palamcng_a_k30_20'], '1123': [1508, 'm_kojo_message_palamcng_a_k30_4']}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/追加ファイル/M_KOJO_K30_オート喘ぎ(まぐろ)・追加シチュ.ERB': {'271': [926, 'k30_check_morning_ufufu'], '1695': [1868, 'k30_insert_vibe_date'], '1895': [1941, 'k30_pull_out_vibe']}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/追加ファイル/M_KOJO_K30_関数・お説教ライブラリ.ERB': {'1186': [1460, 'k30_blow_job_anime'], '2107': [2125, 'k30_sound_fella'], '2126': [2140, 'k30_sound_vibe']}, 'ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_セクハラコマンド.ERB': {'223': [226, 'm_kojo_egg_message_com_k120_314'], '227': [279, 'm_kojo_egg_message_com_k120_314_1'], '410': [413, 'm_kojo_egg_message_com_k120_318'], '414': [440, 'm_kojo_egg_message_com_k120_318_1']}, 'ERB/口上・メッセージ関連/個人口上/044 Ellen [エレン]/エレン/M_KOJO_K44_イベント.ERB': {'1898': [2184, 'm_kojo_event_k44_13']}, 'ERB/口上・メッセージ関連/個人口上/103 Yumeko [夢子]/強気デレ夢子/M_KOJO_K103_00_専用関数.ERB': {'1010': [1030, 'm_kojo_k103_call_zamen']}, 'ERB/口上・メッセージ関連/個人口上/103 Yumeko [夢子]/強気デレ夢子/M_KOJO_K103_01_イベント.ERB': {'273': [347, 'm_kojo_spevent_k103_3']}, 'ERB/口上・メッセージ関連/個人口上/103 Yumeko [夢子]/強気デレ夢子/M_KOJO_K103_06_愛撫系コマンド.ERB': {'7': [10, 'm_kojo_message_com_k103_0'], '11': [147, 'm_kojo_message_com_k103_0_1']}, 'ERB/口上・メッセージ関連/個人口上/122 Mai Teireida [舞]/賑やかし舞【122】/M_KOJO_K122_イベント.ERB': {'1890': [2249, 'm_kojo_event_k122_21']}, 'ERB/口上・メッセージ関連/個人口上/122 Mai Teireida [舞]/賑やかし舞【122】/M_KOJO_K122_弾幕勝負.ERB': {'5': [121, 'm_kojo_message_com_k122_danmaku']}, 'ERB/口上・メッセージ関連/個人口上/123 Satono [里乃]/賑やかし里乃【123】/M_KOJO_K123_弾幕勝負.ERB': {'5': [121, 'm_kojo_message_com_k123_danmaku']}, 'ERB/口上・メッセージ関連/個人口上/086 Murasa [水蜜]/era命蓮寺ODv1.0+修正Pv4用村紗口上Ver0.204/M_KOJO_K86.ERB': {'1039': [1440, 'm_kojo_message_com_k86_300_1'], '1582': [1629, 'm_kojo_message_com_k86_309_1'], '1666': [1793, 'm_kojo_message_com_k86_311_1'], '1917': [1967, 'm_kojo_message_com_k86_315_1']}, 'ERB/口上・メッセージ関連/個人口上/072 Eirin [永琳]/永琳/M_KOJO_K72_イベント.ERB': {'4144': [5456, 'm_kojo_event_k72_15']}, 'ERB/口上・メッセージ関連/個人口上/061 Mokou [妹紅]/妹紅/M_KOJO_K61_イベント.ERB': {'134': [174, 'k61_confession_nameset_process'], '284': [363, 'm_kojo_spevent_k61_2']}, 'ERB/口上・メッセージ関連/個人口上/061 Mokou [妹紅]/妹紅/M_KOJO_K61_コマンド300～日常.ERB': {'976': [980, 'm_kojo_message_com_k61_352'], '981': [1028, 'm_kojo_message_com_k61_352_1']}, 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/千亦/Lib/M_KOJO_K141_ユーザー関数.ERB': {'66': [116, 'f_kojo_k141_prints_rainbow']}, 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/千亦/M_KOJO_K141_イベント.ERB': {'120': [174, 'm_kojo_arima_encounter_k141'], '3592': [3697, 'm_kojo_arima_event_k141_gift']}, 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/千亦/M_KOJO_K141_弾幕勝負.ERB': {'5': [529, 'm_kojo_arima_message_com_k141_danmaku']}, 'ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/Lilywhite_cosplay.erb': {'1': [629, 'lilycos']}, 'ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_コマンド.ERB': {'13': [19, 'm_kojo_tokicoli_message_com_k18_300'], '20': [1046, 'm_kojo_tokicoli_message_com_k18_300_1']}, 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_事件系.ERB': {'132': [165, 'kojo_魅影之花_option_k59_result_1'], '182': [279, 'm_kojo_魅影之花_encounter_k59'], '914': [4555, 'm_kojo_魅影之花_event_k59_1']}, 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_日常系.ERB': {'23': [32, 'm_kojo_魅影之花_message_com_k59_300'], '33': [1763, 'm_kojo_魅影之花_message_com_k59_300_1']}, 'ERB/口上・メッセージ関連/個人口上/015 Sakuya [咲夜]/咲夜不坠之月/飞刀自制counter.ERB': {'1': [6, 'm_kojo_不坠之月_message_palamcng_d_k15'], '7': [44, 'kojo_oldcounter_able_k15']}, 'ERB/口上・メッセージ関連/個人口上/024 Chen [橙]/橙 别人版/M_KOJO_K24_1_事件系.ERB': {'134': [339, 'm_kojo_xxx_encounter_k24']}, 'ERB/口上・メッセージ関連/個人口上/024 Chen [橙]/橙 别人版/M_KOJO_K24_1_函数.ERB': {'11': [149, 'xxx_chen_name_set']}, 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_イベント.ERB': {'777': [871, 'm_kojo_event_k63_2']}, 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_独自関数.ERB': {'85': [247, '影狼起床']}, 'ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB': {'1508': [1892, 'm_kojo_event_k70_1_mainmap']}}
CONSTANTS = {'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_イベント.ERB': {'2702': {}, '4177': {}, '4300': {}}, 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_愛撫系コマンド.ERB': {'1788': {}, '1792': {}}, 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB': {'3911': {}, '3916': {}}, 'ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_派生コマンド.ERB': {'836': {}, '883': {}}, 'ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/華扇/M_KOJO_K43_コマンド.ERB': {'3812': {}, '3816': {}}, 'ERB/口上・メッセージ関連/個人口上/082 Maribel [メリー]/メリー/M_KOJO_K82_日常系コマンド.ERB': {'2983': {}, '2987': {}, '3769': {}, '3773': {}}, 'ERB/口上・メッセージ関連/個人口上/110 Sagume [サグメ]/サグメ/M_KOJO_K110_日常系コマンド.ERB': {'2114': {}, '2118': {}}, 'ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_イベント.ERB': {'721': {}}, 'ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_日常系コマンド.ERB': {'5672': {}, '5681': {}, '6101': {}}, 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_イベント.ERB': {'4181': {}}, 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_愛撫系コマンド.ERB': {'106': {}, '110': {}}, 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_日常系コマンド.ERB': {'16': {}, '23': {}, '3674': {}, '3678': {}, '14888': {}}, 'ERB/口上・メッセージ関連/個人口上/139 Tsukasa [典]/典/M_KOJO_K139_関数ライブラリ.ERB': {'497': {}}, 'ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/M_KOJO_K142_everyday_commmands.ERB': {'1003': {}, '1007': {'K142EN_WORK_HELP_PERMISSION': '1006'}}, 'ERB/口上・メッセージ関連/個人口上/143 Yuuma [尤魔]/尤魔/M_KOJO_K143_日常系コマンド.ERB': {'16': {}, '23': {}, '645': {}, '2433': {}, '2437': {}}, 'ERB/口上・メッセージ関連/個人口上/151 YuugenMagan [ユウゲンマガン]/YuugenMagan/M_KOJO_K151_日常系コマンド.ERB': {'1638': {}, '1642': {'K151EN_YM_NATURE': '1001'}}, 'ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_FUNC.ERB': {'549': {}, '957': {}}, 'ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_性交系コマンド.ERB': {'7': {}, '79': {}, '150': {}, '214': {}, '347': {}, '387': {}, '427': {}, '467': {}, '507': {}, '547': {}}, 'ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_愛撫系コマンド.ERB': {'8': {}, '233': {}, '370': {}, '434': {}, '529': {}, '607': {}, '665': {}, '783': {}, '869': {}, '916': {}, '981': {}, '987': {}}, 'ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_派生コマンド.ERB': {'280': {}, '315': {}, '781': {}, '830': {}, '864': {}}, 'ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/M_KOJO_K10_セクハラコマンド.ERB': {'2049': {}}, 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_functions.ERB': {'196': {'K60EN_RUMIA_TROUBLEMAKER_SCENE_SEEN': '1008'}, '2350': {}, '3057': {}, '3123': {'K60ENC_SETTING_PUBIC_HAIR': '1103'}}, 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB': {'4730': {}, '4854': {'K60EN_PARSEE_STARTING_VIRGINITY': '1003', 'K60ENC_SETTING_DOMINANCE': '1106', 'K60ENC_TCVAR_SLEEP_RAPE': '358'}, '7394': {}, '8110': {}, '9108': {'K60EN_PARSEE_MELTDOWN': '1037'}, '9146': {}, '9617': {'K60EN_PARSEE_TIMES_BROKEN_UP_WITH': '1030', 'K60EN_PARSEE_RAPE_REVENGE': '1036', 'K60ENC_SETTING_PUBIC_HAIR': '1103', 'K60ENC_SETTING_PUBIC_HAIR_TOMORROW': '1104'}}, 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB': {'22': {}, '29': {}, '131': {}, '571': {}, '658': {}, '695': {'K60ENC_SETTING_YUUPARU_CRUSH': '1108'}, '1956': {'K60ENC_SETTING_YUUPARU_CRUSH': '1108'}, '3536': {}, '3540': {}, '3926': {}, '3930': {}, '4484': {}, '4488': {}, '4911': {}, '4915': {'K60EN_PARSEE_TEMP_LOVE_HOTEL_PERMISSION': '1031', 'K60EN_PARSEE_MELTDOWN': '1037'}}, 'ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_絶頂.ERB': {'1497': {'K60EN_PARSEE_TIMES_VAGINALLY_CREAMPIED': '1021'}}, 'ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_MARRIAGE.ERB': {'171': {}}, 'ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_日常系指令.ERB': {'23': {}, '31': {}}, 'ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_重复事件.ERB': {'681': {}}, 'ERB/口上・メッセージ関連/個人口上/126 Shion [紫苑]/铃紫苑/育儿事件.ERB': {'75': {}, '103': {}, '128': {}, '171': {}, '202': {}, '236': {}, '271': {}}, 'ERB/口上・メッセージ関連/個人口上/135 Mike [ミケ]/三色之花/M_KOJO_K135_日常系指令.ERB': {'4720': {}, '4724': {}}, 'ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_MARRIAGE.ERB': {'186': {}}, 'ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖梦口上0.004α/妖梦，保守，但是不保守/M_KOJO_K23_1_イベント.ERB': {'158': {}}, 'ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉TOKI/古明地觉/M_KOJO_K49_日常系コマンド.ERB': {'27': {}}, 'ERB/口上・メッセージ関連/個人口上/054 Patchouli [パチュリー]/ぱちぇ/M_KOJO_K54_イベント.ERB': {'286': {}}, 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB': {'555': {}}, 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB': {'324': {}, '651': {}, '944': {}, '6825': {}}, 'ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_日常系指令.ERB': {'2735': {}}, 'ERB/口上・メッセージ関連/個人口上/117 Gengetsu [幻月]/幻月/M_KOJO_K117_絶頂.ERB': {'21': {}}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_イベント.ERB': {'955': {}, '1526': {}, '6006': {}, '8002': {}}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_カスタム.ERB': {'303': {}}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_奉仕系コマンド.ERB': {'177': {}, '1009': {}, '1528': {}}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_日常系コマンド.ERB': {'29': {}, '3475': {}, '4886': {}, '4890': {}, '5798': {}, '6681': {}, '7091': {}}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_派生コマンド.ERB': {'20': {}}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/M_KOJO_K30_絶頂.ERB': {'842': {}, '1123': {}}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/追加ファイル/M_KOJO_K30_オート喘ぎ(まぐろ)・追加シチュ.ERB': {'271': {}, '1695': {}, '1895': {}}, 'ERB/口上・メッセージ関連/個人口上/030 Eiki [映姫]/映姫様/追加ファイル/M_KOJO_K30_関数・お説教ライブラリ.ERB': {'1186': {}, '2107': {}, '2126': {}}, 'ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_セクハラコマンド.ERB': {'223': {}, '227': {}, '410': {}, '414': {}}, 'ERB/口上・メッセージ関連/個人口上/044 Ellen [エレン]/エレン/M_KOJO_K44_イベント.ERB': {'1898': {}}, 'ERB/口上・メッセージ関連/個人口上/103 Yumeko [夢子]/強気デレ夢子/M_KOJO_K103_00_専用関数.ERB': {'1010': {}}, 'ERB/口上・メッセージ関連/個人口上/103 Yumeko [夢子]/強気デレ夢子/M_KOJO_K103_01_イベント.ERB': {'273': {}}, 'ERB/口上・メッセージ関連/個人口上/103 Yumeko [夢子]/強気デレ夢子/M_KOJO_K103_06_愛撫系コマンド.ERB': {'7': {}, '11': {}}, 'ERB/口上・メッセージ関連/個人口上/122 Mai Teireida [舞]/賑やかし舞【122】/M_KOJO_K122_イベント.ERB': {'1890': {}}, 'ERB/口上・メッセージ関連/個人口上/122 Mai Teireida [舞]/賑やかし舞【122】/M_KOJO_K122_弾幕勝負.ERB': {'5': {}}, 'ERB/口上・メッセージ関連/個人口上/123 Satono [里乃]/賑やかし里乃【123】/M_KOJO_K123_弾幕勝負.ERB': {'5': {}}, 'ERB/口上・メッセージ関連/個人口上/086 Murasa [水蜜]/era命蓮寺ODv1.0+修正Pv4用村紗口上Ver0.204/M_KOJO_K86.ERB': {'1039': {}, '1582': {}, '1666': {}, '1917': {}}, 'ERB/口上・メッセージ関連/個人口上/072 Eirin [永琳]/永琳/M_KOJO_K72_イベント.ERB': {'4144': {}}, 'ERB/口上・メッセージ関連/個人口上/061 Mokou [妹紅]/妹紅/M_KOJO_K61_イベント.ERB': {'134': {}, '284': {}}, 'ERB/口上・メッセージ関連/個人口上/061 Mokou [妹紅]/妹紅/M_KOJO_K61_コマンド300～日常.ERB': {'976': {}, '981': {}}, 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/千亦/Lib/M_KOJO_K141_ユーザー関数.ERB': {'66': {}}, 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/千亦/M_KOJO_K141_イベント.ERB': {'120': {}, '3592': {}}, 'ERB/口上・メッセージ関連/個人口上/141 Chimata [千亦]/千亦/M_KOJO_K141_弾幕勝負.ERB': {'5': {}}, 'ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/Lilywhite_cosplay.erb': {'1': {}}, 'ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_コマンド.ERB': {'13': {}, '20': {}}, 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_事件系.ERB': {'132': {}, '182': {}, '914': {}}, 'ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_日常系.ERB': {'23': {}, '33': {}}, 'ERB/口上・メッセージ関連/個人口上/015 Sakuya [咲夜]/咲夜不坠之月/飞刀自制counter.ERB': {'1': {}, '7': {}}, 'ERB/口上・メッセージ関連/個人口上/024 Chen [橙]/橙 别人版/M_KOJO_K24_1_事件系.ERB': {'134': {}}, 'ERB/口上・メッセージ関連/個人口上/024 Chen [橙]/橙 别人版/M_KOJO_K24_1_函数.ERB': {'11': {}}, 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_イベント.ERB': {'777': {}}, 'ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_独自関数.ERB': {'85': {}}, 'ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB': {'1508': {}}}
ALIASES = {'is_drunk': 'kfa_is_drunk', 'stutter': 'kfa_stutter', 'ifrand': 'kfa_ifrand', 'current_clothes_set': 'kfa_current_clothes_set', 'lover_count': 'kfa_lover_count', 'find_lover': 'kfa_find_lover', 'thinks_is_virgin': 'kfa_thinks_is_virgin', 'percent': 'kfa_percent', 'master_is_virgin': 'kfa_master_is_virgin', 'is_doutei': 'kfa_is_doutei', 'is_erect': 'kfa_is_erect', 'moon_watch': 'kfa_moon_watch', 'name_moon': 'kfa_name_moon', 'rand_cap': 'kfa_rand_cap', 'cap_word': 'kfa_cap_word', 'return_cap': 'kfa_return_cap', 'is_capitalized': 'kfa_is_capitalized'}
_WORD = re.compile(r'[^\W\d]\w*')
_UNICODE_MINUS = re.compile(r'UNICODE\s*\(\s*0[xX]0*2[dD]\s*\)(?:\s*\*\s*([1-9][0-9]{0,2}))?')
_FORM_PRINT = re.compile(r'(?i)^(\s*PRINT(?:SINGLE|PLAIN)?FORM[A-Z]*[ \t]+)(.*)$')
_TEXT_STORE = re.compile(r'^(\s*(?:LOCALS|ARGS|RESULTS|CSTR|STR|TSTR|GLOBALS)(?::[^=\r\n]+)?\s*=(?!=)\s*)(.*)$', re.I)


def _jobs(requests, retained):
    held = {str(k).casefold() for k in retained}
    result = []
    for row in requests:
        path = row['path']
        start = int(row['line'])
        job = ALLOWED.get(path, {}).get(str(start))
        if (job and row['name'].casefold() == job[1]
                and row['name'].casefold() not in held
                and job[1] not in held and row.get('kind') != 'resolver'):
            result.append((row, job))
    return result


def _expression(text, constants):
    """Rewrite proven book constants only in executable operand tokens."""
    pieces = []
    pos = 0
    while pos < len(text):
        if text[pos] == ';':
            pieces.append(text[pos:])
            break
        if text.startswith('@"', pos):
            end = _quoted_end(text, pos)
            pieces.extend(('@"', _form(text[pos + 2:end - 1], constants), '"'))
            pos = end
        elif text.startswith(r'\@', pos):
            _, end = _conditional_parts(text, pos + 2)
            pieces.append(_form(text[pos:end], constants))
            pos = end
        elif text[pos] == '"':
            end = _quoted_end(text, pos)
            pieces.append(text[pos:end])
            pos = end
        elif match := _WORD.match(text, pos):
            pieces.append(constants.get(match[0], match[0]))
            pos = match.end()
        else:
            pieces.append(text[pos])
            pos += 1
    return ''.join(pieces)


def _form(text, constants):
    """Reuse native boundary readers. Literal buffers keep their original bytes."""
    pieces = []
    pos = 0
    while pos < len(text):
        if text.startswith(r'\@', pos):
            parts, end = _conditional_parts(text, pos + 2)
            if len(parts) != 3:
                raise Invalid('conditional-boundary')
            # Keep separators and spacing. Existing formatted() owns trimming,
            # lazy branch evaluation, field typing and emitted operand nodes.
            pieces.extend((r'\@', _expression(parts[0], constants), '?',
                           _form(parts[1], constants), '#', _form(parts[2], constants), r'\@'))
            pos = end
        elif ord(text[pos]) == 92:
            pieces.append(text[pos:pos + 2])
            pos += 2
        elif text[pos] in '%{':
            end = interpolation_end(text, pos)
            body = text[pos + 1:end]
            minus = _UNICODE_MINUS.fullmatch(body.strip()) if text[pos] == '%' else None
            if minus and int(minus[1] or 1) <= 256:
                # UNICODE produces a literal minus. Escaping it keeps it out of
                # numeric button recognition without changing its visible glyph.
                pieces.append(r'\-' * int(minus[1] or 1))
            else:
                pieces.extend((text[pos], _expression(body, constants), text[end]))
            pos = end + 1
        else:
            pieces.append(text[pos])
            pos += 1
    return ''.join(pieces)


def _line(text, constants):
    stripped = text.lstrip()
    if not stripped or stripped.startswith((';', '@', '#')):
        return text
    match = _FORM_PRINT.fullmatch(text) or _TEXT_STORE.fullmatch(text)
    if match:
        return match[1] + _form(match[2], constants)
    if re.match(r'(?i)^PRINT(?!V\b|S\b)', stripped):
        return text
    return _expression(text, constants)


def project(raw, requests, retained) -> bytes:
    """After lexicon.project, before project_in. Equal physical line count."""
    jobs = _jobs(requests, retained)
    if not jobs:
        return raw
    lines = raw.decode('utf-8').split('\n')
    for row, job in jobs:
        constants = CONSTANTS.get(row['path'], {}).get(str(int(row['line'])), {})
        first = int(row['line']) - 1
        end = int(row['end'])
        for index in range(first + 1, end):
            original = lines[index]
            try:
                lines[index] = _line(original.rstrip('\r'), constants) + ('\r' if original.endswith('\r') else '')
            except (Invalid, Unsupported):
                # Unsupported source remains visible to the existing parser and
                # its normal rejection path. Never remove a failed instruction.
                lines[index] = original
    return '\n'.join(lines).encode('utf-8')


def view(scope, providers, requests, retained, package, unique):
    """Return (incoming_symbols, redirects). providers maps names to typed units.

    No grant for a missing, failing or public-shadowed provider. Existing private
    provider ownership, call modes and final binding still have to succeed.
    """
    if not _jobs(requests, retained):
        return scope, {}
    redirects = {}
    texts = set()
    for source, target in ALIASES.items():
        unit = providers.get(target)
        if (unit is None or not unit.method or unit.issues or not unit.ops
                or unique.get(source) or package.declarations[source.upper()]
                or source.upper() in scope.reserved or scope.has_shared(source)):
            continue
        redirects[source] = target
        if unit.returns == 'str':
            texts.add(source)
    return replace(scope, methods=frozenset(scope.methods) | redirects.keys(),
                   text_methods=scope.text_methods | texts), redirects


def project_ast(group, bindings, requests, retained):
    """After project_in, before field_a.guard. Preserve every operation span."""
    names = {row['name'].casefold() for row, job in _jobs(requests, retained)}
    result = []
    for unit in group:
        if unit.name not in names or unit.issues or not bindings:
            result.append(unit)
            continue
        ops = tuple(op._replace(value=_redirect(op.value, bindings)) for op in unit.ops)
        prefix = tuple(op._replace(value=_redirect(op.value, bindings)) for op in unit.prefix_calls)
        result.append(replace(unit, ops=ops, prefix_calls=prefix))
    return tuple(result)
