"""V22V. Projections are keyed by original sites, not by alternate runtime prefixes."""
from dataclasses import replace
import re
from . import kojo_calls as kc, kojo_finish_a as fa, kojo_fairies as fair
from .kojo_indices import _read
from .compiler import Op, lower
from .terms import Invalid, Slot, Store, _index_shadowed

_SITES = {('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_MARRIAGE.ERB', 75): ('m_kojo_少女之梦_event_k1_wedding_preparations', '灵梦-少女之梦', 'c5f60dbc97aa7859767993ae99ececa4ee18f545b1cf4f14eb865bfdebb41e52'), ('ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_MARRIAGE.ERB', 215): ('m_kojo_少女之梦_event_k1_wedding', '灵梦-少女之梦', 'c1dd16bc1efc2dd9cab31743fb0e4b9ed0175efb0808197ae8f20a0f0607349e'), ('ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_NATIVE.ERB', 71): ('m_kojo_三妖精_event_k5_aftertrain_end', '幻想乡最完美的三妖精', 'b45fcd0590284185218d3d48e7ed2dda04d394b1963b34279d3d094fce109c43'), ('ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_日常系コマンド.ERB', 20252): ('m_kojo_三妖精_message_custom_com_k5_1', '幻想乡最完美的三妖精', '069ab98b9604e69343cf725946c77c73cf0c0827cf32babf1c47aa8a64891762'), ('ERB/口上・メッセージ関連/個人口上/006 Luna [ルナ]/幻想乡最完美的三妖精/M_KOJO_K6_イベント.erb', 5276): ('m_kojo_三妖精_event_k6_family26_progress', '幻想乡最完美的三妖精', 'a464be87c37ab178dccd89c4dadb811c0134323c570374afbba3aa51ae53ec94'), ('ERB/口上・メッセージ関連/個人口上/006 Luna [ルナ]/幻想乡最完美的三妖精/M_KOJO_K6_日常系コマンド.erb', 19737): ('m_kojo_三妖精_message_custom_com_k6_1', '幻想乡最完美的三妖精', '21bbf8a5c132fcb5413664de96cbf3c20035f228bb339d4289b5699122c52d3a'), ('ERB/口上・メッセージ関連/個人口上/007 Star [スター]/幻想乡最完美的三妖精/M_KOJO_K7_日常系コマンド.erb', 23906): ('m_kojo_三妖精_message_custom_com_k7_1', '幻想乡最完美的三妖精', '8451e12712844167eb0aabdd87994583dcf98c47a7861bbb7b5ce56ab2a5c549'), ('ERB/口上・メッセージ関連/個人口上/009 Yumemi [夢美]/夢美/M_KOJO_K9_セクハラコマンド.ERB', 544): ('m_kojo_message_com_k9_330', '夢美', '9983168783af0657a55fc081e8a108baf7e14c26bd4d98d398d98b0b4799312f'), ('ERB/口上・メッセージ関連/個人口上/009 Yumemi [夢美]/夢美/M_KOJO_K9_セクハラコマンド.ERB', 548): ('m_kojo_message_com_k9_330_1', '夢美', 'c0073d77083c3a36d6b07af30b919bb8df728c513a9052e1a830ba5d6f573ca2'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_FUNC.ERB', 2546): ('k11_woohoo_spotcheck', 'eraTW用霧雨魔理沙口上ver,0.03', 'ba5c9992def99660bb2fa636f8b7215c0e77a59043e0972c29a4074e82f6e8c6'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_FUNC.ERB', 2861): ('m_kojo_event_k11_aftertrain_end', 'eraTW用霧雨魔理沙口上ver,0.03', 'db7dd4246a7c148ab1854cbbf15c58904a136fc193f0cb0736f904982f81e647'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_イベント.ERB', 1170): ('m_kojo_event_k11_2', 'eraTW用霧雨魔理沙口上ver,0.03', '436feb4437fd72a5468513203dc908a326dff238dd7d942d6024581f65ea202b'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_イベント.ERB', 3713): ('m_kojo_event_k11_22', 'eraTW用霧雨魔理沙口上ver,0.03', '17500d8665b02a09278c9424d1ec2f92af0a9d1e04d09d2cfce1cfd3442c02db'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_コマンド.ERB', 1133): ('m_kojo_message_com_k11_192', 'eraTW用霧雨魔理沙口上ver,0.03', 'adbd7dc2d9bc7b3033b7fee1906e831e93ae9a04b6c69b595c9209afff023fcc'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_コマンド.ERB', 1137): ('m_kojo_message_com_k11_192_1', 'eraTW用霧雨魔理沙口上ver,0.03', '949db13df5c3a057504ef7d7ef72b6433a6f4540f3a3c3d272ca23bf6dcfd5cb'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_奉仕系コマンド.ERB', 840): ('m_kojo_message_com_k11_89', 'eraTW用霧雨魔理沙口上ver,0.03', '1523636a11c1e2a487118dc9d7bba7f51c3966c9fed42556357ee20a03580671'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_奉仕系コマンド.ERB', 845): ('m_kojo_message_com_k11_89_1', 'eraTW用霧雨魔理沙口上ver,0.03', '219f23a58ab9b2f3c1966a20b1d0e21757609ed7872be3f2cd387e2d335ad381'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 2530): ('m_kojo_message_com_k11_350', 'eraTW用霧雨魔理沙口上ver,0.03', 'dddc32aa7e0a0fe987b3069b352d7f8917bf02b01b955317502e51b81fc0e205'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 2535): ('m_kojo_message_com_k11_350_1', 'eraTW用霧雨魔理沙口上ver,0.03', '29bcf53421c327bc1d0143275d0088b57cb8321e8b386b1a43efe279be08cb07'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 4848): ('m_kojo_message_com_k11_356', 'eraTW用霧雨魔理沙口上ver,0.03', 'ac19cef23e23d2a6c1cef286f4db0a7b84f7c721ab049011c0ec96a1211cd708'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB', 4853): ('m_kojo_message_com_k11_356_1', 'eraTW用霧雨魔理沙口上ver,0.03', '5388962990eccc9bd20b25d0b490117e4da32d6910233bfa6dff31cdb5d0b600'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_絶頂.ERB', 13): ('m_kojo_message_palamcng_b_k11', 'eraTW用霧雨魔理沙口上ver,0.03', '89b61efe4c3342d94e5429ddb68829652ca7a7aa8bdf67c8da19209e353ea407'), ('ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_絶頂.ERB', 1152): ('m_kojo_message_palamcng_a_k11_1', 'eraTW用霧雨魔理沙口上ver,0.03', '65b364cbdf432b50e675be5b463c8bfa0f9e178e4985da6f392cde0ac0ca76e9'), ('ERB/口上・メッセージ関連/個人口上/015 Sakuya [咲夜]/TW咲夜逆輸入版/M_KOJO_K15_イベント.ERB', 620): ('m_kojo_eng01_event_k15_1', 'TW咲夜逆輸入版', '323c5efc0ba309b6e208732142b9ef6ff236ef67f3affdeca4f1a37e4ad07130'), ('ERB/口上・メッセージ関連/個人口上/015 Sakuya [咲夜]/TW咲夜逆輸入版/SakuyaWorld/K15_SakuyaWorld_Main.ERB', 10): ('k15_sakuyaworld_try', 'TW咲夜逆輸入版', '345981b68cd30313abac6352579fc94d08ee11d9b3dd5c8652f1bc473b5c3a49'), ('ERB/口上・メッセージ関連/個人口上/015 Sakuya [咲夜]/TW咲夜逆輸入版/SakuyaWorld/K15_SakuyaWorld_Main.ERB', 62): ('k15_sakuyaworld_message_forgiven', 'TW咲夜逆輸入版', '530cb88dfd05065b31406a9c5eeda67fd7d4ab287241a9776af577e61c502853'), ('ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖夢別人改変版/M_KOJO_K23_1_日常系コマンド.ERB', 609): ('m_kojo_别人版_message_com_k23_301', '妖夢別人改変版', '97b276e8daf2281f7878bd8ade3113c142255a5481c7fdc52e62b31eeededee0'), ('ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖夢別人改変版/M_KOJO_K23_1_日常系コマンド.ERB', 613): ('m_kojo_别人版_message_com_k23_301_1', '妖夢別人改変版', '30631eba31f7bca4c0a79f0c4380a5b000228ffb049fc966c18e9abab086ca86'), ('ERB/口上・メッセージ関連/個人口上/027 Wriggle [リグル]/リグル/M_KOJO_K27_イベント.ERB', 514): ('m_kojo_event_k27_1', 'リグル', 'acae8fd57abaf77c38a1d15136685ec11051b3c0290d9c5f416a19cc2e88c9e3'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_CUSTOM_EVENTS.ERB', 49): ('m_kojo_egg_event_k60_fairy_prank', 'Parsee', '30e3a699a8f4fa1e3f8c18f2cdf6ead4be96e7e69d77209d43d2288ba087c303'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_functions.ERB', 2084): ('k60_rant_get_subject', 'Parsee', 'd722a11fd748ceacb4fa8709d67df0958a793a542a012adfd9c70bb9130ceb01'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 515): ('m_kojo_egg_encounter_k60', 'Parsee', 'ca4a527dedc379263d2f68a6d920d59fff2504f634b6ce5c916e251c07d73e9d'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 2390): ('m_kojo_egg_event_k60_2', 'Parsee', '9ca1d92614ed1349ecfe15879d1d9e2da0552122bb9b2296b2da13134709b127'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB', 7394): ('m_kojo_egg_event_k60_24', 'Parsee', 'd0e117fde51a73bee1f5859ce26a94daa2ff32df9becc005d134105c60af6ad6'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 22): ('m_kojo_egg_message_com_k60_300', 'Parsee', '0b873108418753eb349b849380262eb558260693d2dbc0c078e5a48f31cb2490'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 29): ('m_kojo_egg_message_com_k60_300_1', 'Parsee', '534eda6f57c593ed00843e1fea3b78d0b048445b22b5bdd2f99e9264c4712943'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 695): ('m_kojo_egg_message_com_k60_300_drunk', 'Parsee', 'dbc728c10da9174fcc7cca4cff3baf1f1140e6dd1a4ee8db8933930207657a35'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 773): ('parsee_rant', 'Parsee', '370f2a3d77b01ea6da7c70fd2fb0e82a71c0da46c18bd8a3432c4d9c06281dc0'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 4703): ('m_kojo_egg_message_com_k60_333', 'Parsee', '5e3878ace16339e7408afe09c29c98a51ee7786a773e0f0879617ce8de423803'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 4707): ('m_kojo_egg_message_com_k60_333_1', 'Parsee', '585023fb85982af2afee6bb1a0dd39f77d2256dcdcddc557ff1a5ce67bf31a0a'), ('ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_日常系コマンド.ERB', 8890): ('rant_subject_ingame', 'Parsee', '5f59f076e472e0622ae271d5a4e7e803f19cad2823caf6ff236cc536c839c3e2'), ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 1257): ('m_kojo_message_com_k63_350', '影狼', '1bb2446eb5e93e5f0239f14eef3ab1ca622e593bb4bb170682bc0b1b60bfeab7'), ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 1262): ('m_kojo_message_com_k63_350_1', '影狼', 'ce1da2cfb035c0c9ea77dab00d3a19716575f690973381db1273165e6c379609'), ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 2133): ('m_kojo_message_com_k63_414', '影狼', 'c7b9422e3176205805e58673b3e85663be82e9cc45ad09526c8d212f154fce61'), ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 2138): ('m_kojo_message_com_k63_414_1', '影狼', '63f746945574510c05b89c680b5360b5486cd6c2f67f3359d852209378653cc9'), ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 2169): ('m_kojo_message_com_k63_415', '影狼', 'f0267cbbeae8748770811fa2b3c89d30cb48662afa407c381cf65294703fe2bd'), ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_コマンド.ERB', 2174): ('m_kojo_message_com_k63_415_1', '影狼', '78c3635c070f5a721de03804a491e7d12c47e85df41fc904032b18f383365c67'), ('ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/M_KOJO_K63_独自関数.ERB', 1984): ('k63_devour', '影狼', '1a845eed3f848af905f87cc8762a6edf4da760683417aa33bf9d08d362bf9dd0'), ('ERB/口上・メッセージ関連/個人口上/067 Keine [慧音]/TWけね/M_KOJO_K67_イベント.ERB', 6194): ('m_kojo_event_k67_31', 'TWけね', 'c9eef7d5a0202e51c266ac66aba6dd9d14b2ca8b35ff13b09653ca77a96001c3'), ('ERB/口上・メッセージ関連/個人口上/068 Yuuka [幽香]/幽香南风天/M_KOJO_K68_2_MARRIAGE.ERB', 97): ('m_kojo_幽香南风天_event_k68_wedding_preparations', '幽香南风天', '13edc27ec9d8781e918ceabbf3f2d1e45f8fcbb0d279c618aefa13183036457e'), ('ERB/口上・メッセージ関連/個人口上/073 Sekibanki [蛮奇]/TW赤蛮奇/M_KOJO_K73_1_イベント.ERB', 7087): ('m_kojo_不太孤高_event_k73_31', 'TW赤蛮奇', 'b382068574581dbd3ede73e4f9c75b2b866bf308826a641c385d1c72950f4817'), ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENT.ERB', 100): ('k77_backhome_cum', '你好秋姑娘', '6a4877abe0e439680d9a6853f9850bb180842de127f569b7db87f4a141d41b50'), ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_EVENTCOM.ERB', 11): ('m_kojo_event_k77_eventcomend', '你好秋姑娘', '74ef76d8e4ade5ae57952d5370dfae548b3ad9a1c995a54b60ee20c907e81431'), ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_事件系.ERB', 1936): ('m_kojo_event_k77_3', '你好秋姑娘', 'ca3c7f26d10e33b1ca2e8e54564a60e371c5720b61fc9e69409722055c5ad0f7'), ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_自定义系指令.ERB', 38): ('m_kojo_message_custom_com_k77_100', '你好秋姑娘', '0a4dd2c47da0ea41c7a9f904f987dc8354779bbd952743f39f01f0dbc2263299'), ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_自定义系指令.ERB', 42): ('m_kojo_message_custom_com_k77_100_1', '你好秋姑娘', '1c3d1717acc1fd90f633ef37d5e1f7920839dbcf683d5d8c95e1beae25e94553'), ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_自定义系指令.ERB', 602): ('m_kojo_message_custom_com_k77_101', '你好秋姑娘', 'a7d62365d683fc2f6d023eb7d661c3c5cbcef5ba926753bcd3e4a2732a777a30'), ('ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_自定义系指令.ERB', 606): ('m_kojo_message_custom_com_k77_101_1', '你好秋姑娘', 'a9524ccf475a165a88b9511a78ca403f989f87b1a6acc722752ab53f3c12faad'), ('ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_イベント.ERB', 2728): ('m_kojo_egg_event_k120_24', '阿吽海外版', 'c113c0f7ff11322fbbbaa0def13fe14462d9f33a21531b216a9b7c784e3283d4'), ('ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_イベント.ERB', 2823): ('m_kojo_egg_event_k120_25', '阿吽海外版', 'deea50f9258a08de50a04c62996e145ed83d470f113cbbea6de0796f5135ad6f'), ('ERB/口上・メッセージ関連/個人口上/125 Joon [女苑]/米歇尔制口上/M_KOJO_K125_弾幕勝負.ERB', 40): ('m_kojo_米歇尔制口上_message_com_k125_danmaku', '米歇尔制口上', '954cfc7e0d23535cb1597777229ec92ec632a39b700ee2827324521f8fa88305'), ('ERB/口上・メッセージ関連/個人口上/125 Joon [女苑]/米歇尔制口上/M_KOJO_K125_弾幕勝負.ERB', 1770): ('k125_danmaku_footsex', '米歇尔制口上', '537a47d3cefd8a5c3326deae5a91ea415572c1dd2ce9d4f153bba5943fcfacb7'), ('ERB/口上・メッセージ関連/個人口上/128 Urumi [潤美]/Urumi/M_KOJO_K128_events.ERB', 1934): ('m_kojo_event_k128_2', 'Urumi', 'cdd16b2e1ce9e6b271f420b08c3a3a61ac9a90c8cac73dea844e4881b3744026'), ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_MARRIAGE.ERB', 88): ('m_kojo_event_k140_wedding_preparations', '夜空的碎片龙', '088f8d485f506e8319dc95487d819d4b91e445fe38f827d90d4959cdb8daeaec'), ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_MARRIAGE.ERB', 186): ('m_kojo_event_k140_custom_wedding', '夜空的碎片龙', '763ef2f821348dafad1feb25c875894e93a43e997a224db6ce8214e8bce9e7d3'), ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_自定义派生指令.ERB', 479): ('m_kojo_message_custom_scom_k140_12', '夜空的碎片龙', '027c8fef8617fa44d7771946877978996b32c889523d1416935f4b7315db0a32'), ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_自定义派生指令.ERB', 550): ('m_kojo_message_custom_scom_k140_12_2', '夜空的碎片龙', 'e8bf9805dbd7150b6a3a7b9a988330616d5fc824752aea6cf848cb303b13809b'), ('ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_自定义派生指令.ERB', 709): ('m_kojo_message_custom_scom_k140_21', '夜空的碎片龙', 'ef5d63e9598ca035a87591fe55f5a1dd4727c67da63a9925a0efd45b2a4640e1'), ('ERB/口上・メッセージ関連/個人口上/151 YuugenMagan [ユウゲンマガン]/YuugenMagan/M_KOJO_K151_イベント.ERB', 241): ('m_kojo_encounter_k151', 'YuugenMagan', 'f7a103c570b61cebd5678d1766930a98503fbd9a46f2ab86ecae2fe848f5c087')}


def decl(new):
    folder = next(path.rpartition('/')[0] for (path,_),v in _SITES.items() if v[0]=='parsee_rant')
    header = _read(new,folder+'/K60_2C_PARSEEDIM.ERH').decode('utf-8-sig')
    idx = next(path.rpartition('/')[0] for (path,_),v in _SITES.items() if v[0]=='k15_sakuyaworld_try')
    # The declared value is a saved index, not the consent value itself.
    directory = new/idx
    choices = [p for root in (directory,directory.parent) for p in root.glob('*.ERH')
               if p.name.casefold()=='k15c_sakuyadim.erh']
    if '#DIM SAVEDATA ParseeRants, 5' not in header:
        raise Invalid('V22V history declaration')
    data = b'#DIM SAVEDATA V22V_RANTS, 5\n'
    if len(choices)==1:
        h = _read(new,choices[0].relative_to(new).as_posix()).decode('utf-8-sig')
        m = re.search(r'(?mi)^#DIM\s+SAVEDATA\s+K15C_TIMESTOPCONSENT\s*=\s*(\d+)\b',h)
        if m:
            data += ('#DIM SAVEDATA V22V_CONSENT_INDEX = '+m[1]+'\n').encode()
    return data


def prepare(new,scope,package,project_in,aliases):
    key = 'v22v_subject'
    if (package.opaque or not scope.native or not scope.engine_ordered or not scope.headers_known
            or scope.kojo_base or package.labels[key] or package.declarations[key.upper()]
            or _index_shadowed(key.upper(),scope) or not scope.has_shared('V22V_RANTS')):
        return {}
    path = next(path for (path,_),v in _SITES.items() if v[0]=='k60_rant_get_subject')
    source = fa._block(_read(new,path).decode('utf-8-sig'),'K60_RANT_GET_SUBJECT')
    draw = fa._block(_read(new,'ERB/COMMON.ERB').decode('utf-8-sig'),'ARRAY_HIT')
    if not all(x in draw for x in ('MAX(SUMARRAY(HIT_LIST, 0, LIST_SIZE),1)', 'RAND(0, LOCAL)',
             'FOR CHK_ID, 0, LIST_SIZE', 'HIT_RAND < SUMARRAY(HIT_LIST, 0, CHK_ID + 1)')):
        return {}
    # Preserve the original, easily missed order: the 1..N-1 initialization
    # overwrites zeroes written by the history loop. Never move it earlier.
    block = source.partition('FOR LOCAL, 0, 5')[2]
    before,marker,after = block.partition('LOCAL = ARRAY_HIT(SUBJECT_WEIGHTS, CHARANUM - 1)')
    if not marker or before.count('ParseeRants')!=2 or 'RETURNF 60' not in after:
        return {}
    if not re.search(r'(?m)^#DIM CONST 人物数量上限\s*=\s*300\b',_read(new,'ERB/DIM.ERH').decode('utf-8-sig')):
        return {}
    head = ['@V22V_SUBJECT()', '#FUNCTION', '#DIM SUBJECT_WEIGHTS, 300',
            '#DIM DYNAMIC V22V_TOTAL', '#DIM DYNAMIC V22V_DRAW', 'FOR LOCAL, 0, 5']
    head.extend(s.partition(';')[0].strip().replace('ParseeRants','V22V_RANTS') for s in before.splitlines())
    # Inline ARRAY_HIT on the same vector. LIST_SIZE is an exclusive end;
    # keep the single draw even when no weight is positive and the warning.
    head.extend(['FOR LOCAL, 0, CHARANUM - 1','V22V_TOTAL += SUBJECT_WEIGHTS:LOCAL','NEXT',
                 'V22V_DRAW = RAND(0, MAX(V22V_TOTAL,1))','FOR LOCAL, 0, CHARANUM - 1',
                 'V22V_DRAW -= SUBJECT_WEIGHTS:LOCAL','SIF V22V_DRAW < 0','RETURNF LOCAL','NEXT',
                 'LOCAL = -1',after])
    raw = ('\n'.join(head)+'\n').encode()
    view = kc.helper_symbols(scope,[(key,raw)])
    try:
        group = project_in(raw,folder=path.rpartition('/')[0],aliases=dict(aliases),symbols=view)
    except Invalid:
        return {}
    if len(group)!=1:
        return {}
    u, = group
    if u.name!=key or u.params or u.prefix_calls or not u.method or u.returns!='int' or not kc.auxiliary_frame(u):
        return {}
    return {key:(path+'#'+key,raw,u)}


def _rant(part,subject):
    c = [s.partition(';')[0].strip() for s in part]
    if not all(c.count(x)==1 for x in ('$PARSEE_RANT_SELECTCASE','GOTO PARSEE_RANT_SELECTCASE',
            '$PARSEE_RANT_REACTION_MET','$PARSEE_WHAT_THE_FUCK_ARE_YOU_TALKING_ABOUT',
            'ARRAYSHIFT ParseeRants, 1, RANT_SUBJECT')):
        return
    i = c.index('$PARSEE_RANT_SELECTCASE')
    j = c.index('$PARSEE_RANT_REACTION_MET')
    k = c.index('$PARSEE_WHAT_THE_FUCK_ARE_YOU_TALKING_ABOUT')
    if (c[i+1:i+3]!=['SELECTCASE RANT_SUBJECT','CASE 0'] or c[i+7]!='ELSE' or c[i+20]!='ENDIF'
            or not c[i+4].startswith('IF ') or c[i+5]!='RANT_SUBJECT = K60_RANT_GET_SUBJECT()'
            or c[j-4]!='GOTO PARSEE_RANT_REACTION_MET' or c[j-3]!='ELSEIF RANT_SUBJECT >= CHARANUM'
            or c[j-2]!='GOTO PARSEE_WHAT_THE_FUCK_ARE_YOU_TALKING_ABOUT' or c[k-1]!='ELSE'
            or not c[j-1].startswith('ELSEIF ') or not c[j-5].startswith('IF ')):
        return
    # A reroll goes back to the SELECT, not to the preceding output/colour.
    part[i:i+8] = ['WHILE RANT_SUBJECT == 0 && ('+c[i+4][3:]+')',c[i+5],'WEND',c[i+1],c[i+2],'','','']
    part[i+20] = ''
    # Evaluate the ingame exception before the range gate. Out-of-range
    # subjects must never be indexed through CFLAG on the ordinary path.
    part[j-5:j+1] = [c[j-5]+' || (RANT_SUBJECT < CHARANUM && ('+c[j-1][7:]+'))','','','','','']
    part[k] = ''
    for n,s in enumerate(part):
        # For this single Chinese token PARSE has no English pronoun to
        # inflect. Keep the same text method and the caller's RESULT.
        s = s.replace('PARSE("你",1)', 'PARSE("你")')
        part[n] = s.replace('ParseeRants','V22V_RANTS').replace('K60_RANT_GET_SUBJECT()',subject+'()')


def _bridge(part):
    # C2 has already joined STOP_HER. The same draw drives eligibility and
    # dialogue, and a failed attempt must draw again, not exit a DO/LOOP 0.
    c = [s.partition(';')[0].strip() for s in part]
    if (c.count('LOCAL = RAND:9') != 1 or c.count('SELECTCASE LOCAL') != 2
            or c.count('DO') != 1 or c.count('LOOP 0') != 1
            or 'SIF LOCAL:1 >= 10' not in c or 'GOTO STOP_HER' in c):
        return
    draw = c.index('LOCAL = RAND:9')
    first = c.index('SELECTCASE LOCAL')
    second = c.index('SELECTCASE LOCAL',first+1)
    retry,done = c.index('DO'),c.index('LOOP 0')
    if not retry < draw < first < done < second or c[done-1] != 'ENDSELECT':
        return
    if any(re.match(r'LOCAL\s*(?:[+\-*/]?=|\+\+|--)',s) for s in c[draw+1:second]):
        return
    # RAND:9 excludes 9 and 10 in BOTH switches. Leave every reachable
    # arm, including moves, FIRSTTIME and the two distinct menu outcomes.
    spans=[]
    for start in (first,second):
        depth=0
        arms=[]
        for i in range(start,len(c)):
            if c[i].startswith('SELECTCASE '):
                depth+=1
            elif c[i]=='ENDSELECT':
                depth-=1
                if not depth:
                    break
            elif depth==1 and c[i].startswith('CASE'):
                arms.append((i,c[i]))
        if depth or [s for _,s in arms[-3:]]!=['CASE 8','CASE 9','CASE 10']:
            return
        spans.append((arms[-2][0],i))
    if spans[0][1]!=done-1 or c[retry:spans[0][0]].count('CONTINUE')!=9:
        return
    for a,b in spans:
        part[a:b]=['']*(b-a)
    part[retry]='WHILE 1'
    part[done-1:done+1]=['BREAK','WEND']
    part[done-2]='ENDSELECT'


def _encounter(part):
    # The two child introductions join after the adult answer, without
    # prompting the player. Surface adults go directly to the farewell.
    c=[s.partition(';')[0].strip() for s in part]
    join='$PARSEE_INTRO_INDIGNATION'
    last='$PARSEE_INTRO_LAST_LINES'
    prompt='$INPUT_LOOP_WHY_ARE_YOU_HERE'
    if (any(c.count(label)!=1 for label in (join,last,prompt)) or
            c.count('GOTO '+join[1:])!=2 or c.count('GOTO '+last[1:])!=1 or
            c.count('GOTO '+prompt[1:])!=2 or any(re.search(r'\bLOCAL\b',s) for s in c)):
        return
    q,j,z=map(c.index,(prompt,join,last))
    if (c[q+1:q+4]!=['INPUT','IF MAIN_MAP == 9','SELECTCASE RESULT'] or
            c[z+3:z+6]!=['ENDIF']*3 or c[j-3]!='ENDSELECT'):
        return
    alt=c.index('ELSE',j+1)
    while alt<z and c[alt+1]!='SELECTCASE RESULT':
        alt+=1
    if alt>=z or c[alt+2]!='CASE 0, 1, 2, 3':
        return
    close=max(i for i in range(alt,z) if c[i]=='ENDIF')
    # Use the same saved line counter as the projected write, even when
    # the bulk pass already changed its spelling on the assignment only.
    count=next((s.split()[0] for s in c[:q] if s.endswith(' = LINECOUNT')),None)
    if not count or not count.lower().endswith('glinecount'):
        return
    out=[part[0],'LOCAL:1 = 0']
    for s in part[1:q]:
        code=s.strip()
        if code=='GOTO '+join[1:]:
            s='LOCAL:1 = 1'
        elif code=='GOTO '+last[1:]:
            s='LOCAL:1 = 2'
        elif code=='CLEARLINE LINECOUNT - gLineCount':
            s='CLEARLINE LINECOUNT - '+count
        elif code=='gLineCount = LINECOUNT':
            s='LOCAL = LINECOUNT'
            count='LOCAL'
        out.append(s)
    answers=['CONTINUE' if s.strip()=='GOTO '+prompt[1:] else s
             for s in part[q+1:j]+['LOCAL:1 = 1']+part[alt:close+1]]
    out+=['WHILE 1',*answers,'BREAK','WEND','ENDIF','ENDIF','IF LOCAL:1 == 1',
          *part[j+1:alt],'ENDIF','IF LOCAL:1 != 2',*part[close+1:z],'ENDIF',
          *part[z+1:z+3],*part[z+5:]]
    out=[s for s in out if s.strip() and not s.lstrip().startswith(';')]
    if len(out)<=len(part):
        part[:]=out+['']*(len(part)-len(out))


def _default(part):
    c = [x.partition(';')[0].strip() for x in part]
    if (c.count('GOTO DEF')!=2 or c.count('$DEF')!=1 or c.count('LOCAL:9 = 1')!=2
            or c.count('LOCAL:9 = 0')!=1 or any(c[n-1]!='LOCAL:9 = 1' for n,x in enumerate(c) if x=='GOTO DEF')):
        return
    a = max(n for n,x in enumerate(c) if x=='GOTO DEF')+2
    b = c.index('$DEF')
    if not c[a].startswith('IF TALENT:妊娠') or c[b-1]!='ELSE':
        return
    # LOCAL:9 already identifies exactly the two forward transfers. Short
    # circuit the complete ladder, including its side-effecting predicates.
    depth = 0
    edits = {}
    for i in range(a,b):
        s = c[i]
        if s.startswith('IF '):
            depth += 1
        if depth==1 and (i==a or s.startswith('ELSEIF ')):
            op,expr = s.split(' ',1)
            edits[i] = op+' !LOCAL:9 && ('+expr+')'
        if s=='ENDIF':
            depth -= 1
    if depth==1 and len(edits)==3:
        for n,x in enumerate(c):
            if x in ('GOTO DEF','$DEF'):
                part[n]=''
        for i,s in edits.items():
            part[i]=s


def _dish_sites(build):
    units={}
    for p,group in build.files.items():
        for u in group:
            if u.name in ('review_dish','initializebeforetrain'):
                if u.name in units or u.issues or not u.ops:
                    return None
                units[u.name]=p,u
    if len(units)!=2:
        return None
    path,review=units['review_dish']
    hits=[i for i,o in enumerate(review.ops) if o.kind=='store' and o.value.operator=='='
          and o.value.dest.bank=='TCVAR' and o.value.dest.indices[-1:]==(306,)]
    if len(hits)!=1:
        return None
    return path,review,hits[0],*units['initializebeforetrain']


def _meet_sites(build):
    return [(u,i) for u in build.files.get(fair.SEND,()) if u.name=='kojo_message_send'
            for i,op in enumerate(u.ops) if 'form' in op.kind and 'ENCOUNTER_K' in str(op.value).upper()]


def providers(build):
    # Names alone are not evidence: inspect the actual compiled stores in
    # the original host. Nothing is granted by a new CSV alias alone.
    wanted={'add_start_swimming','add_end_swimming','condom_equip','condom_remove',
            'condom_mark_used','condom_clear','review_dish'}
    units={}
    for group in build.files.values():
        for u in group:
            if u.name in wanted:
                units.setdefault(u.name,[]).append(u)
    def stores(name,bank,slot):
        group=units.get(name,())
        if len(group)!=1 or group[0].issues:
            return []
        return [o.value for o in group[0].ops if o.kind=='store' and o.value.operator=='='
                and o.value.dest.bank==bank and o.value.dest.indices[-1:]==(slot,)]
    ready={'meet'} if len(_meet_sites(build))==1 else set()
    if all(any(s.dest.indices==('ARG',900) and s.value==v for s in stores(k,'TEQUIP',900))
           for k,v in (('add_start_swimming',1),('add_end_swimming',0))):
        ready.add('swim')
    if (all(any(s.value==0 for s in stores(k,'TCVAR',114)) for k in ('condom_equip','condom_remove','condom_clear'))
            and any(s.dest.indices==('ARG',114) and s.value==Slot('ARG',(1,)) for s in stores('condom_mark_used','TCVAR',114))):
        ready.add('capacity')
    if _dish_sites(build):
        ready.add('dish')
    return ready


def project(raw,requests,held,scope,ports,ready=()):
    lines = None
    methods = set()
    for r in requests:
        if (r['name'].casefold() not in held and not r.get('conflict') and r['author']=='Parsee'
                and r['name'].casefold()=='m_kojo_egg_event_k60_15'):
            if lines is None:
                lines=raw.decode('utf8').split('\n')
            for i in range(r['line'], r['end']):
                if lines[i].lstrip().startswith(('IF ', 'ELSEIF ', 'SIF ')):
                    lines[i]=re.sub(r'\bSOAKED_OR_NOT\("([VA])_SEMINAL"\)',
                        lambda m:'(J98_充填率(TARGET,'+('1' if m[1]=='V' else '2')+',1) >= 30)',lines[i])
            methods.add('j98_充填率')
        if (r['name'].casefold()=='k60_get_bridge_passerby_trouble' and r['actor']==60
                and r['author']=='Parsee' and not r.get('conflict') and r['name'].casefold() not in held):
            if lines is None:
                lines=raw.decode('utf8').split('\n')
            a,b=r['line']-1,r['end']
            block=lines[a:b]
            _bridge(block)
            lines[a:b]=block
            continue
        site = _SITES.get((r['path'],r['line']))
        if not site or site[1:]!=(r['author'],r['raw_hash']) or r['name'].casefold() in held or r.get('conflict'):
            continue
        key = site[0]
        if lines is None:
            lines = raw.decode('utf8').split('\n')
        start,end = r['line']-1,r['end']
        part = lines[start:end]
        if key=='parsee_rant' and 'meet' in ready:
            name = 'v22v_subject' if 'v22v_subject' in ports else 'k60_rant_get_subject'
            _rant(part,name.upper())
            methods.add(name)
        elif key=='rant_subject_ingame':
            # The source method has the ordinary numeric fall-off for every
            # non-exceptional actor. Give the checked method an explicit tail.
            c = [s.partition(';')[0].strip() for s in part]
            if c[-1]=='ENDSELECT' and c.count('RETURNF 1')==1 and not c[2]:
                part[2:] = part[3:]+['RETURNF 0']
        elif key in ('k60_rant_get_subject','m_kojo_egg_encounter_k60'):
            if key=='m_kojo_egg_encounter_k60':
                _encounter(part)
            part = [s.replace('ParseeRants','V22V_RANTS') for s in part]
        elif key.startswith('k15_sakuyaworld_') and scope.has_shared('V22V_CONSENT_INDEX'):
            part = [s.replace('CFLAG:15:K15C_TIMESTOPCONSENT','CFLAG:15:(V22V_CONSENT_INDEX)') for s in part]
        elif key.startswith('m_kojo_message_custom_scom_k140_'):
            # Projection renames this secondary author to F140S1 before C3.
            # Match the book by original path and both identities instead.
            from .kojo21_c3 import _partner, _POSE
            edits = _partner([x.partition(';')[0].strip() for x in part],_POSE[key])
            if edits:
                methods.add('add_master_pose_tr')
                for i,x in edits.items():
                    part[i]=x
        elif key=='m_kojo_message_palamcng_a_k11_1':
            _default(part)
        elif key=='m_kojo_message_com_k11_89_1' and 'capacity' in ready:
            part=[s.replace('TCVAR:ゴム内','TCVAR:114') for s in part]
        elif key=='m_kojo_别人版_message_com_k23_301_1' and 'dish' in ready:
            part=[re.sub(r'TCVAR:(\[\[妖梦\]\]|\[\[妖夢\]\]|23):前回料理評価値',
                         r'V22V_LAST_DISH:\1:0',s) for s in part]
        elif key.startswith('m_kojo_三妖精_message_custom_com_') and 'swim' in ready:
            part=[s.replace('TEQUIP:TARGET:SWIMMING','TEQUIP:TARGET:900') for s in part]
        elif key=='m_kojo_event_k27_1':
            for i,s in enumerate(part):
                if not s.lstrip().startswith('ITEM:'):
                    continue
                for label,aliases in (('胡萝卜',('人参','ニンジン','にんじん','胡蘿蔔','胡蘿卜','胡萝卜')),
                                      ('卷心菜',('キャベツ','捲心菜','卷心菜','高麗菜')),
                                      ('山葡萄',('山葡萄','ヤマブドウ','山ぶどう')),
                                      ('马铃薯',('馬鈴薯','马铃薯','ジャガイモ','じゃがいも','土豆')),
                                      ('蜂蜜',('蜂蜜','はちみつ','ハチミツ'))):
                    ids = {scope.names['ITEM',w].number for w in aliases if ('ITEM',w) in scope.names}
                    if len(ids)==1:
                        part[i] = part[i].replace('ITEM:'+label,'ITEM:'+str(next(iter(ids))))
        elif key in ('k125_danmaku_footsex','k77_backhome_cum'):
            # A translated native column may have moved between releases.
            bank,slot,words = (('EXP','足交经验',('足交經驗','足交经验','足交経験','足コキ経験','足交'))
                if key.startswith('k125_') else ('TCVAR','挿入経験',('挿入経験','插入經驗','插入经验','挿入經驗')))
            ids = {scope.names[bank,w].number for w in words if (bank,w) in scope.names}
            if bank=='TCVAR' and not ids:
                # InitializeBeforeTrain and EVENTCOMEND2 mirror EXP[0:100]
                # at 400+index. This assignment follows the actual AddEXP.
                ids={400+scope.names['EXP',w].number for w in words if ('EXP',w) in scope.names
                     and 0<=scope.names['EXP',w].number<100
                     and 400+scope.names['EXP',w].number<scope.sum_sizes.get('TCVAR',0)}
            if len(ids)==1:
                part = [re.sub(r'^(\s*'+bank+r':(?:125|MASTER):)'+slot+r'\b',lambda m:m[1]+str(next(iter(ids))),s) for s in part]
        if len(part)!=end-start:
            raise Invalid('V22V span')
        lines[start:end]=part
    if methods:
        scope=replace(scope,methods=frozenset(scope.methods)|methods)
    return (raw if lines is None else '\n'.join(lines).encode()),scope


def install(build,selected):
    if 'm_kojo_别人版_message_com_k23_301_1' in selected:
        sites=_dish_sites(build)
        if not sites:
            raise Invalid('V22V lost review or daily reset')
        p,u,i,daily,init=sites
        files=dict(build.files)
        # Copy the committed score, never roll the rating a second time.
        score=u.ops[i].value.dest
        last=Slot('V22V_LAST_DISH',score.indices[:-1]+(0,))
        save=Op('store',Store(last,score),u.ops[i].at)
        clear=Op('store',Store(Slot('V22V_LAST_DISH',('ARG',0)),0),init.ops[0].at)
        for path,unit,ops in ((p,u,(*u.ops[:i+1],save,*u.ops[i+1:])),
                              (daily,init,(clear,*init.ops))):
            files[path]=tuple(replace(x,ops=ops) if x is unit else x for x in files[path])
        build=replace(build,files=files)
    if not selected.intersection({'parsee_rant','k60_rant_get_subject','v22v_subject'}) or 'm_kojo_egg_encounter_k60' in selected:
        return build
    # At the actual dispatch, after the existing TRY. Do not synthesize an
    # encounter edge, select a different author, or reset on each conversation.
    files = dict(build.files)
    units = files[fair.SEND]
    sites = _meet_sites(build)
    if len(sites)!=1:
        raise Invalid('V22V encounter dispatch')
    u,i = sites[0]
    body = '@V22V_MEET\nIF NO:TARGET == 60 && RESULTS == "_EGG"\nVARSET V22V_RANTS, -1\nENDIF\n'
    hook, = lower(body.encode(),author=False,aliases={},symbols=build.symbols)
    if hook.issues or not hook.ops or hook.private:
        raise Invalid('V22V meet hook '+str(hook.issues[:1]))
    ops = tuple(op._replace(at=u.ops[i].at) for op in hook.ops)
    changed = replace(u,ops=u.ops[:i+1]+ops+u.ops[i+1:])
    files[fair.SEND] = tuple(changed if old is u else old for old in units)
    return replace(build,files=files)
