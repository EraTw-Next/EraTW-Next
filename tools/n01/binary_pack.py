"""Offline ETWKJ001 writer. Inputs are linked W2 programs, never serialized legacy IR."""
from __future__ import annotations

import csv
from functools import lru_cache
from hashlib import sha256
import io
from pathlib import Path
from struct import Struct, pack, pack_into
import zlib

from dataclasses import dataclass, fields, is_dataclass, replace

from .builtin_rules import IFRAND_EFFECTS, INPUT_MACROS, MACRO_SOURCE, SYSTEM_EFFECTS, VARIABLE_READS, macro_site
from .timed_input import WAIT_SETTINGS, wait_marker
from .compiler import (BitWrite, Op, Span, TITLE_DIGEST, TR_INIT_PATH, TR_INIT_DIGEST, TR_MAPS, TR_SITES,
                       SHARP_SOURCE, SHARP_DIGEST, SHARP_SITES, DENIED_SITES,
                       K49_BOOK, K49_DENIED, K49_SOURCE, K49_DIGEST, TIER_SEND, TIER_OWNERS)
from .kojo_relink import SENDER, SENDER_SHA
from .kojo_core import WIDE_LAYOUTS, WIDE_SERVICES, _RoleInput
from .kojo_core import Binding, FRAME_SERVICES, NodeRef, _PRINT_EFFECTS, _AxisTest, _DtWrite, _FindSnapshot, _POOLS, button_layout, button_wire, checked_bit, lower_units
from .terms import (AUDIO_EFFECTS, CSV_NAME_BANKS, GRAPHICS, graphics_operands, Builtin, Call, CsvText, DataGroups, Draw, Expr, Format, GetNum, KeywordIndex, Literal,
                    PaddedInteger, PaddedLiteral, PaddedText, Parameter, Slot, Store, StyleRead,
                    TextStore, is_text, native_signature, pure_signature, pure_wire)


# Fixed signatures for compiler requirements. This is not a runtime grant:
# a host must independently authorize each descriptor before opening the graph.
_PHOTO = 'add_custom_message_com101::TEMP_INFO'
# Reconcile declarations with the independent host registry before allowing
# a non-builtin bank. Shape, persistence and initialization are not inferred.
_GAME_FIELDS = {'MAIN_MAP': ('int', 1, True, False), 'Activity_Duration': ('int', 300, True, False),
                'Activity_Type': ('int', 300, True, False), 'CHILDNAME': ('str', 101, True, True),
                'CHECK_PHOTO': ('str', 7, False, False)}
_READS = {**{n: 1 + int(v[3]) for n, v in _GAME_FIELDS.items()}, _PHOTO: 1, 'CHARANUM': 0, 'ITEM': 1, 'MONEY': 1, 'EX': 2, 'SOURCE': 2, 'STAIN': 2,
          'UP': 1, 'DOWN': 1, 'RESULTS': 1, 'SAVESTR': 1, 'STR': 1,
          'DAY': 1, 'MASTERNAME': 1, 'MAXBASE': 2, 'PALAMLV': 1, 'SELECTCOM': 1, 'TIME': 1,
          'ASSI': 1, 'EQUIP': 2, 'EXP': 2, 'MARK': 2, 'NAME': 1, 'NICKNAME': 1, 'NO': 1, 'PALAM': 2, 'PLAYER': 1,
          'ABL': 2, 'BASE': 2, 'CALLNAME': 1, 'CFLAG': 2, 'CSTR': 2, 'FLAG': 1, 'GLOBAL': 1,
          'MASTER': 1, 'NOWEX': 2, 'PREVCOM': 1, 'RESULT': 1, 'TALENT': 2, 'TARGET': 1,
          'TCVAR': 2, 'TEQUIP': 2, 'TFLAG': 1, 'TSTR': 1}
_WRITABLE = frozenset('CFLAG TCVAR TFLAG FLAG BASE MAXBASE PALAM EXP ABL MARK TALENT SOURCE UP DOWN '
                      'EQUIP TEQUIP STAIN CSTR TSTR STR RESULT RESULTS SAVESTR'.split())
# Fixed PA_SOURCE 4.981 one-dimensional game state, mirrored in CompatDispatch.
# Only default-initialized declarations with matching persistence are eligible.
_GAME_STATE = {
    'BATTLERNAME': ('str', 5, False, False),
    'BEFORE_MOUSOU_CFLAG': ('int', 1000, True, False),
    'BEFORE_MOUSOU_CSTR': ('str', 100, True, False),
    'BEFORE_MOUSOU_EX': ('int', 100, True, False),
    'BEFORE_MOUSOU_EXP': ('int', 200, True, False),
    'BEFORE_MOUSOU_TALENT': ('int', 10, True, False),
    'BONUS_3_ABLE': ('int', 15, False, False),
    'BONUS_3_DESCRIPTION': ('str', 15, False, False),
    'BONUS_4_ABLE': ('int', 15, False, False),
    'BONUS_4_DESCRIPTION': ('str', 15, False, False),
    'BONUS_5_ABLE': ('int', 15, False, False),
    'BONUS_5_DESCRIPTION': ('str', 15, False, False),
    'BONUS_8_ABLE': ('int', 15, False, False),
    'BONUS_8_DESCRIPTION': ('str', 15, False, False),
    'BONUS_9_ABLE': ('int', 15, False, False),
    'BONUS_9_DESCRIPTION': ('str', 15, False, False),
    'BUFF': ('int', 50, True, True),
    'BUFFED_RACE': ('str', 1, True, False),
    'CARD_DECK': ('int', 60, False, False),
    'CARD_PL_ID': ('int', 10, False, False),
    'CHARISMA_RATE': ('int', 190, True, False),
    'CHARISMA_TENDENCY': ('int', 190, True, False),
    'CHILD_ACT': ('str', 101, True, True),
    'CHILD_AREA': ('int', 101, True, True),
    'CHILD_BIRTHDATE': ('int', 101, True, True),
    'CHILD_BIRTHDAY': ('int', 101, True, True),
    'CHILD_INTERACTABLE_HERE': ('int', 101, True, True),
    'CHILD_LOVE': ('int', 101, True, True),
    'CHILD_SEX': ('int', 101, True, True),
    'CHILD_SEX_PREG': ('int', 101, True, True),
    'CHILD_WEATHER': ('str', 101, True, True),
    'CM_COMMISSION': ('int', 1, True, False),
    'CM_INT_RATE': ('int', 1, True, False),
    'CM_LIMIT': ('int', 1, True, False),
    'CM_SELL_AMT': ('int', 1, True, False),
    'CM_SELL_MONTH': ('int', 1, True, False),
    'CM_SELL_PERIOD': ('int', 1, True, False),
    'CM_SELL_PRICE': ('int', 1, True, False),
    'COMMON_EFFECT': ('str', 1, True, True),
    'COM_STR': ('str', 1, False, False),
    'COOKING_LCOUNT': ('int', 1, True, False),
    'COUNTCHARA': ('int', 2000, False, False),
    'COUNTER_SIKOU': ('int', 150, True, True),
    'DISHNAME': ('str', 1, True, False),
    'DISH_ASSI': ('int', 1, True, False),
    'DISH_BASEPOINT': ('int', 1, True, False),
    'DISH_COMMENT': ('str', 1, True, False),
    'DISH_DRG': ('int', 1, True, False),
    'DISH_DRG_2': ('int', 1, True, False),
    'DISH_ING': ('int', 11, True, False),
    'DISH_LIMIT': ('int', 1, True, False),
    'DISH_MAXLIMIT': ('int', 1, True, False),
    'DISH_NAME': ('str', 1, True, False),
    'DISH_RANK': ('int', 1, True, False),
    'DISH_TASTE': ('str', 1, True, False),
    'DISH_TIME': ('int', 1, True, False),
    'DISH_TYPE': ('str', 1, True, False),
    'DT_UFUFU_LOGID': ('int', 1, True, False),
    'EFFECTIVE_PATTERN_A': ('int', 3, True, True),
    'EFFECTIVE_PATTERN_V': ('int', 3, True, True),
    'ENEMY_ATK': ('int', 1, False, False),
    'ENEMY_ATK_DIRECTION': ('int', 1, False, False),
    'ENEMY_HP': ('int', 1, False, False),
    'ENEMY_MAXHP': ('int', 1, False, False),
    'ENEMY_NAME': ('str', 1, False, False),
    'ENEMY_NUM': ('int', 1, False, False),
    'ENEMY_SKILL_ATK': ('int', 1, False, False),
    'ENEMY_SKILL_NAME': ('str', 1, False, False),
    'ENEMY_SKILL_SPD': ('int', 1, False, False),
    'ENEMY_SKILL_WAIT': ('int', 1, False, False),
    'ENTRANCE': ('int', 1, True, False),
    'EX_DISH_NAME': ('str', 1, True, False),
    'FA16_HOLE': ('int', 3, True, False),
    'FA17_EXIST': ('int', 100, True, False),
    'FA17_OBJ': ('int', 100, True, False),
    'FOUND_PANTS_OWNER': ('int', 1, True, False),
    'FOUND_PANTS_TYPE': ('int', 1, True, False),
    'GENSOKYO_RAINBOW_SYSTEM': ('int', 10, True, False),
    'GENSOKYO_WEATHER_SYSTEM': ('int', 10, True, False),
    'GENSOKYO_WIND_VE_SYSTEM': ('int', 10, True, False),
    'GIFT_GAVE': ('int', 101, True, True),
    'GIFT_GAVE_ORI_ADJECT': ('str', 101, True, True),
    'GIFT_GAVE_ORI_MAIN': ('str', 101, True, True),
    'GIFT_GOT': ('int', 101, True, True),
    'GIFT_GOT_ORI_ADJECT': ('str', 101, True, True),
    'GIFT_GOT_ORI_MAIN': ('str', 101, True, True),
    'GT_SET': ('str', 1, False, False),
    'GT_SET2': ('str', 1, False, False),
    'GT_SET3': ('str', 1, False, False),
    'HANDICAP_FIXED': ('int', 1, False, False),
    'HANDICAP_RAND': ('int', 1, False, False),
    'IRAI_CLIENT': ('int', 10, True, False),
    'IRAI_DATA': ('int', 10, True, False),
    'IRAI_DEADLINE': ('int', 10, True, False),
    'IRAI_EX': ('int', 10, True, False),
    'IRAI_SLOT': ('int', 10, True, False),
    'IRAI_STR': ('str', 10, True, False),
    'IRAI_SUB': ('int', 10, True, False),
    'JOB_NAME': ('str', 120, True, False),
    'KEHAI': ('int', 1, True, False),
    'KOMAFUDA': ('int', 250, True, False),
    'LIST_BY_DT_XML': ('str', 1, True, False),
    'LIST_COLOR': ('int', 10, False, False),
    'MAPNAME': ('str', 15, True, False),
    'MAP_PAGES': ('int', 1, True, False),
    'MASTER_COUNTER_RECORD': ('int', 2, True, True),
    'MAXROOM': ('int', 1, True, False),
    'MOBGIRL_PLACE': ('int', 20, True, False),
    'MORIYA_BOX': ('int', 300, True, False),
    'NEW_CARD': ('int', 1, False, False),
    'NPC_KIRIFUDA_G': ('int', 1, False, False),
    'NPC_KIRIFUDA_ID': ('int', 1, False, False),
    'NPC_KIRIFUDA_X': ('int', 1, False, False),
    'NPC_LV': ('int', 1, False, False),
    'NPC_MBP': ('int', 1, False, False),
    'NUM_CARD': ('int', 1, False, False),
    'NUM_CARD_PL': ('int', 1, False, False),
    'NUM_HAND': ('int', 10, False, False),
    'NUM_JOKER': ('int', 1, False, False),
    'NUM_OF_INTERACTABLE_CHILD_HERE': ('int', 1, True, False),
    'PER_PAGE': ('int', 1, False, False),
    'PRIVATEROOM': ('int', 100, True, False),
    'RACEBUFF_DAYS': ('int', 1, True, False),
    'RANDOM_BASE': ('int', 2, True, False),
    'RANDOM_CHARANUM': ('int', 1, True, False),
    'RANDOM_TALENT_RATE': ('int', 180, True, False),
    'RECORDED_WORD': ('str', 1, False, False),
    'ROOMDATA': ('int', 100, True, False),
    'SHAFFLE_ARRAY': ('int', 1000, True, False),
    'STALKED': ('int', 1, True, False),
    'SUMIKOMI_ROOM': ('int', 1, True, False),
    'TEMP_CLOTHES': ('int', 100, False, True),
    'TEMP_COM_DISPLAY_BEHAVIOR': ('int', 1, False, False),
    'TEMP_COM_DISPLAY_COLOR': ('int', 1, False, False),
    'TEMP_COM_DISPLAY_NAME': ('str', 1, False, False),
    'TEMP_COM_DISPLAY_STYLE': ('int', 1, False, False),
    'TEMP_LOG_ROWS': ('int', 10000, False, False),
    'TEMP_MLOG_ROWS': ('int', 5000, False, False),
    'TGFLAG': ('int', 10, True, False),
    'TGSTR': ('str', 10, True, False),
    'UFUFU_START_DAY': ('int', 1, False, False),
    'UFUFU_START_TIME': ('int', 1, False, False),
    'UFUFU_START_TYPE': ('int', 1, False, False),
    'UWAKI_ACCEPTED': ('str', 1, True, True),
    'UWAKI_KNOWN': ('str', 1, True, True),
    'VAR_FERMENT': ('str', 1, True, False),
    'VAR_WATER': ('str', 1, True, False),
    'WITHDRAWN_LIST': ('str', 1, False, False),
    'YOGORE': ('int', 2000, True, False),
    'ADD_SEX_MODULE_DIFFICULTY_TEMP': ('int', 1, False, False),
    'ADD_SEX_MODULE_COM_ORDER_TEMP': ('int', 1, False, False),
    'LAST_BGI_GID': ('int', 1, False, False),
    '默认初期位置': ('int', 1, True, False),
    '拠点_家主': ('int', 1, True, False),
    '前回指令': ('str', 1, False, False),
    'MAX_DIARY_PAGE': ('int', 1, True, True),
    '有主语': ('int', 6, False, False),
    'custom_button_name': ('str', 10, True, True),
    'MUSHI_RANK': ('int', 100, False, False),
    'Setting_FLAG': ('int', 100, True, False),
    'DOUBLE_MESSAGE_BLOCKED': ('int', 300, False, False),
}
_GAME_READ_ONLY = {
    'BATHROBE_SWITCH': ('int', 1, True, False),
    'MAGIC_DLC': ('int', 1, True, False),
    'DEBUG_TARGET': ('int', 1, True, False),
    'SELF_PREGNANCY': ('int', 1, True, False),
    'MARRIAGE_STATE': ('int', 1, True, False),
    'MAGIC_DLC_魔法成就': ('int', 1, True, False),
    '生活系统_钓鱼': ('int', 1, True, False),
    'MAGIC_DLC_好感亲密重做': ('int', 1, True, False),
    'CRAZY_THURSDAY': ('int', 1, True, False),
    '自机立绘开关': ('int', 1, True, False),
    '高亮背景图开关': ('int', 1, True, False),
    '衬底透明度': ('int', 1, True, False),
    'MAGIC_DLC_START': ('int', 1, True, False),
    'MAGIC_DLC_空想记录': ('int', 1, True, False),
    'MAGIC_DLC_料理相关': ('int', 1, True, False),
    'MAGIC_DLC_时间因子': ('int', 1, True, False),
    'MAGIC_DLC_大成功相关': ('int', 1, True, False),
    'MAGIC_DLC_弹幕战相关': ('int', 1, True, False),
    'MAGIC_DLC_等级重置': ('int', 1, True, False),
    'MAGIC_DLC_宝藏袋': ('int', 1, True, False),
    'MOREDATE': ('int', 1, True, False),
    'GENSOKYO_MAP_FIX': ('int', 1, True, False),
    'GMF_HOME_MAP': ('int', 1, True, False),
    'GMF_MAP_MODE': ('int', 1, True, False),
    'GMF_MAP_FORCE_MODE': ('int', 1, True, False),
    'IS_COLD_LOW': ('int', 1, True, False),
    'IS_SoJ_LOW': ('int', 1, True, False),
    'IS_SOUTHERN_LOW': ('int', 1, True, False),
    'TIME_ENTER_TERRITORY_CUMULUS': ('int', 1, True, False),
    'TIME_CLOSEST_CUMULUS': ('int', 1, True, False),
    'TIME_PASSAGE_CUMULUS': ('int', 1, True, False),
    'WIND_VELOCITY': ('int', 1, True, False),
    'CAN_STRATUS': ('int', 1, True, False),
    'NOW_TERM': ('int', 1, True, False),
    'NOW_WEATHER_CONTROL': ('int', 1, True, False),
    'FORBIDDEN_CHANGE_WEATHER': ('int', 1, True, False),
    'ATMOSPHERIC_INSTABILITY': ('int', 1, True, False),
    'IS_LINER_RAINBAND': ('int', 2, True, False),
    'IS_RAINY_SEASON1': ('int', 2, True, False),
    'IS_RAINY_SEASON2': ('int', 1, True, False),
    'MASTER_COUNTER_RECORD': ('int', 2, True, True),
    'TIME_ENTER_TERRITORY_COLD_LOW': ('int', 3, True, False),
    'TIME_PASSAGE_TERRITORY_COLD_LOW': ('int', 3, True, False),
    'TIME_ENTER_TERRITORY_TYPHOON': ('int', 3, True, False),
    'TIME_ENTER_WIND_ZONE_TYPHOON': ('int', 3, True, False),
    'TIME_ENTER_STORM_AREA_TYPHOON': ('int', 3, True, False),
    'TIME_CLOSEST_TYPHOON': ('int', 3, True, False),
    'TIME_PASSAGE_EYE_TYPHOON': ('int', 3, True, False),
    'TIME_PASSAGE_STORM_AREA_TYPHOON': ('int', 3, True, False),
    'TIME_PASSAGE_WIND_ZONE_TYPHOON': ('int', 3, True, False),
    'TIME_ENTER_TERRITORY_SoJ_LOW': ('int', 3, True, False),
    'TIME_CLOSEST_SoJ_LOW': ('int', 3, True, False),
    'TIME_PASSAGE_FAKE_FINE': ('int', 3, True, False),
    'TIME_PASSAGE_SoJ_LOW': ('int', 3, True, False),
    'TIME_ENTER_TERRITORY_SOUTHERN_LOW': ('int', 3, True, False),
    'TIME_PASSAGE_SOUTHERN_LOW': ('int', 3, True, False),
    'TIME_ENTER_TERRITORY_EXTRATROPICAL_LOW': ('int', 3, True, False),
    'TIME_PASSAGE_WARM_FRONT': ('int', 3, True, False),
    'TIME_PASSAGE_COLD_FRONT': ('int', 3, True, False),
    'TIME_PASSAGE_EXTRATROPICAL_LOW': ('int', 3, True, False),
    'TIME_ENTER_TERRITORY_LINER_RAINBAND': ('int', 3, True, False),
    'TIME_PASSAGE_LINER_RAINBAND': ('int', 3, True, False),
    'CAN_CUMULUS': ('int', 3, True, False),
    'IS_TYPHOON': ('int', 4, True, False),
    'Add_VICTIM': ('int', 1, False, False),
    'Add_CULPRIT': ('int', 1, False, False),
    '锻税_累_初始签均等': ('int', 1, False, False),
    'GMF_DEBUG': ('int', 1, False, False),
    'COUNTER_派生时记录': ('int', 1, True, True),
    'CHILD_INDEPENDENT': ('int', 101, True, True),
    'CHILD_DADDY': ('int', 101, True, True),
    'PANTS_TEMP': ('int', 34, True, True),
    'M_CFLAG': ('int', 100, True, True),
    'M_FLAG': ('int', 100, True, False),
    'M_TFLAG': ('int', 100, True, False),
    '宴会開催回数': ('int', 100, True, False),
    '锻税_遗物': ('int', 100, True, False),
    '锻税_遗物展示': ('int', 100, True, False),
    **dict.fromkeys(('锻税_遗物_效1', '锻税_遗物_效1A', '锻税_遗物_效2', '锻税_遗物_效2A'), ('int', 100, False, False)),
    '锻税_成就': ('int', 20, True, False),
    'GMF_MAXROOM': ('int', 20, True, False),
    'GMF_ENTRANCE': ('int', 20, True, False),
    'GMF_避難处': ('int', 20, True, False),
    'GMF_MAP_PAGES': ('int', 20, True, False),
    'GMF_默认初期位置': ('int', 20, True, False),
    'GMF_拠点_家主': ('int', 20, True, False),
    'GMF_拠点_酒虫': ('int', 20, True, False),
    'GMF_SUMIKOMI_ROOM': ('int', 20, True, False),
    'GMF_MAP_SWEEP_VALUE': ('int', 20, True, False),
    'LEARNED_MENU': ('int', 301, True, False),
    'MUSHI_NAME': ('str', 100, False, False),
    'MUSHI_TYPE': ('str', 100, False, False),
    'MUSHI_TRIBE': ('str', 100, False, False),
    'MUSHI_SKL': ('str', 100, False, False),
    'MUSHI_REST': ('int', 10, False, False),
    '提示内容': ('str', 1, False, False),
}
_GAME_FIELDS.update(_GAME_STATE)
_GAME_FIELDS.update(_GAME_READ_ONLY)


def _erh_layout():
    # Single, checked-in host authority, independent of the package. The
    # manifest ordinal is local to a build: resolve it only at full_layout.
    import base64
    import json
    from .symbols import Shared, canonical_key
    from .compiler import SYSTEM_VARIABLES, PRIVATE_RESERVED
    registry = Path(__file__).resolve().parents[2] / 'integrations/gemuera/N01Compat/CompatDispatch.cs'
    _, marker, body = registry.read_text(encoding='utf-8-sig').partition('private const string ErhRows = """\n')
    rows, end, _ = body.partition('\n""";')
    if not marker or not end:
        raise ValueError('PACK_CAPABILITY: missing trusted ERH layout')
    fields, headers = {}, {}
    for row in rows.splitlines():
        if row.startswith('@'):
            digest, path = row[1:].split(' ', 1)
            continue
        flags, shape, seed, *locations = row.split()
        lengths = tuple(map(int, shape.split(','))) + (None, None)
        text = flags[0] == 's'
        initial = strings = None
        if seed != '-':
            values = tuple(json.loads(base64.b64decode(seed, validate=True)))
            if text:
                strings = values
            else:
                initial = values if len(values) > 1 else values[0]
        for location in locations:
            line, name = location.split(':', 1)
            if canonical_key(name) in SYSTEM_VARIABLES or canonical_key(name) in PRIVATE_RESERVED:
                continue
            wire = 'erh.' + name
            if wire in fields:
                raise ValueError('PACK_CAPABILITY: ambiguous ERH layout')
            headers[wire] = path, digest
            fields[wire] = Shared(name, 'str' if text else 'int', lengths[0], flags[1] == '1',
                -1, int(line), lengths[1], flags[2] == '1', flags[3] == '1', initial=initial,
                initial_strings=strings, third=lengths[2])
    return fields, headers


_ERH, _ERH_HEADERS = _erh_layout()
_TABLE_TEXT = CSV_NAME_BANKS
# Only single numeric cells of these engine-owned vectors. Not fills or bulk wires.
_CELL_LETTERS = frozenset(('A', 'I', 'J', 'V'))
_GAMEBASE_TEXT = frozenset(('GAMEBASE_TITLE', 'GAMEBASE_INFO', 'GAMEBASE_YEAR'))
_NATIVE_READS = {**dict.fromkeys(_CELL_LETTERS, 1), 'DRAWLINESTR': 0, 'LINECOUNT': 0, 'ITEMPRICE': 1, **dict.fromkeys(_TABLE_TEXT, 1),
                 'GAMEBASE_VERSION': 0, **dict.fromkeys(_GAMEBASE_TEXT, 0),
                 **dict.fromkeys('NOITEM LOSEBASE ITEMSALES BOUGHT PBAND EJAC EXPLV COUNT ASSIPLAY NEXTCOM'.split(), 1),
                 **dict.fromkeys('DOWNBASE CUP CDOWN GOTJUEL JUEL RELATION'.split(), 2),
                 **{n: 1 + int(v[3]) for n, v in (_GAME_STATE | _GAME_READ_ONLY).items()}}
_NATIVE_WRITES = frozenset(_GAME_STATE) | frozenset(
    'TIME DAY MONEY ITEM TARGET NOITEM LOSEBASE ITEMSALES BOUGHT PBAND EJAC EXPLV COUNT ASSIPLAY '
    'NEXTCOM DOWNBASE CUP CDOWN GOTJUEL JUEL RELATION NOWEX EX SELECTCOM MASTERNAME'.split())
_NATIVE_READS.update({wire: 1 + int(d.chara) + int(d.second is not None) + int(d.third is not None)
                      for wire, d in _ERH.items()})
_NATIVE_WRITES |= frozenset(_ERH) - {'erh.NEW_SAVE_MARK'}
_READS.update(_NATIVE_READS)
_WRITABLE |= _NATIVE_WRITES
_DISPATCH = {'dispatch.call', 'dispatch.try'}
_TYPED_NATIVE_PREFIXES = ('dt.', 'tr.', 'aa.', 'map.', 'qol.')
_PURE = {'debug.enabled': ((), 1), 'GETDISPLAYLINE': ((1,), 2), 'GETCOLOR': ((), 1), 'GETSTYLE': ((), 1),
         'SPLIT_ITEM': ((2, 2, 1, 1), 2), 'text.mult.si': ((2, 1), 2), 'text.mult.is': ((1, 2), 2)}
_TEXT_READS = {'CHECK_PHOTO', 'CHILDNAME', _PHOTO, 'RESULTS', 'SAVESTR', 'STR', 'MASTERNAME', 'CALLNAME', 'CSTR', 'NAME', 'NICKNAME', 'TSTR'}
_TEXT_READS.update(_TABLE_TEXT | _GAMEBASE_TEXT | {'DRAWLINESTR'} | {n for n, v in _GAME_FIELDS.items() if v[0] == 'str'})
_TEXT_READS.update(wire for wire, d in _ERH.items() if d.kind == 'str')
# A distinct write grant per fixed vector and bound count. Neither the
# destination nor the vector length is a caller-supplied argument.
_FILLS = {f'fill.{n}.{bank}': (1,) * n + (2 if bank in _TEXT_READS else 1,)
          for bank in _WRITABLE if _READS[bank] == 1 and bank != 'MASTERNAME' and bank not in _ERH for n in range(3)}
_FILLS.update({f'fill.0.{wire}': (2 if field.kind == 'str' else 1,)
               for wire, field in _ERH.items() if field.second is not None and not field.chara})
_EFFECTS = {**AUDIO_EFFECTS,
            **{kind + suffix: ((2, t), 0, 6) for kind in ('button', 'button-c', 'button-lc')
               for suffix, t in (('.s', 2), ('.i', 1))},
            **dict.fromkeys(('plain-text', 'plain-format', 'html-buffer', 'html-print', 'html-printc', 'html-printlc'), ((2,), 0, 6)),
            **dict.fromkeys(('add-bold', 'add-italic', 'force-wait', 'wait-any-key', 'debug-clear'), ((), 0, 6)),
            **dict.fromkeys(_PRINT_EFFECTS, ((2,), 0, 6)),
            'skip-display': ((1,), 0, 4), 'host.pattern': ((2,), 0, 4),
            'host.key_triggered': ((1,), 0, 4),
            **{f'host.return.{n}': ((1,) * n, 1, 4) for n in range(2, 257)},
            'host.play_sound': ((2,), 0, 4), 'separator-line': ((), 0, 6), 'literal-bar': ((2,), 0, 6),
            'print-rect.i': ((1,), 0, 6), 'print-rect.iiii': ((1, 1, 1, 1), 0, 6),
            'sprite-create.si': ((2, 1), 0, 6), 'sprite-create.siiiii': ((2, 1, 1, 1, 1, 1), 0, 6),
            'host.stop_sound': ((), 0, 4), 'reset-foreground': ((), 0, 6),
            'host.wait_no_focus': ((), 0, 6), 'host.debug_line': ((2,), 0, 6),
            'host.wait_expiry_only': ((), 0, 6), 'host.wait_one_text': ((), 0, 6),
            'animation-await': ((), 0, 6), 'animation-await.i': ((1,), 0, 6),
            'host.wait_mouse_options': ((1, 2, 1), 0, 6),
            'host.wait_options': ((1, 2), 0, 6), 'host.wait_display': ((1,), 0, 6),
            'host.call_missing': ((), 0, 4), 'host.split_count': ((2, 2, 1), 1, 4),
            'host.regex': ((2, 2, 1), 0, 4), 'host.regex_results': ((2, 2), 0, 4), 'host.regex_photo': ((2, 2), 0, 4),
            'foreground': ((1,), 0, 6), 'background': ((1,), 0, 6),
            'clear-lines': ((1,), 0, 6), 'font-style': ((1,), 0, 6),
            'host.bitmap_cache': ((1,), 1, 4),
            'host.gcreated': ((1,), 1, 4), 'text-bgc-on': ((1, 1), 0, 6), 'text-bgc-off': ((), 0, 6),
            **dict.fromkeys(('tooltip-delay', 'tooltip-setduration', 'tooltip-setfontsize', 'tooltip-custom',
                             'tooltip-format', 'tooltip-img'), ((1,), 0, 6)),
            'tooltip-setcolor': ((1, 1), 0, 6), 'tooltip-setfont': ((2,), 0, 6), 'set-font': ((2,), 0, 6),
            'host.times': ((1, 2), 1, 4), 'host.throw': ((2,), 0, 4),
            **dict.fromkeys(('host.tr_connect', 'host.tr_csv', 'host.tr_taste'), ((), 0, 4)),
            'host.tr_csv.xml': ((2, 2), 0, 4), 'host.tr_taste.xml': ((2,), 0, 4),
            **{f'host.xml.{row}': ((2,), 2, 4) for row in (9, 10, 15, 16)},
            'host.bgi': ((1, 2), 1, 4),
            'host.clock.ms': ((), 1, 4),
            'host.menu.pop': ((), 2, 4), 'host.menu.sequence': ((2,), 1, 4),
            'host.clock.text': ((), 2, 4), 'host.clock': ((), 1, 4), 'get-time': ((), 0, 4), 'redraw': ((1,), 0, 6),
            'host.clear_memory': ((), 0, 4), 'style.default': ((), 0, 6),
            'host.firsttime': ((2, 1, 1), 1, 4), 'host.once': ((2, 1, 1), 1, 4),
            'host.dt_ids': ((2, 2, 2), 2, 4),
            'host.random': ((1,), 1, 7), 'host.random_range': ((1, 1), 1, 7),
            'host.stop_bgm': ((), 0, 4), 'host.sound_volume': ((1,), 0, 4)}
_EFFECTS.update({'gfx.' + kind + '.' + (shape or '0'):
                 (tuple(2 if t == 's' else 1 for t in shape.replace('m', 'i' * 25)), 0, 6)
                 for kind, shapes in GRAPHICS.items() for shape in shapes})
_COM_RESULT = 'kojo.com-result'  # CSV/TFLAG.csv:192, a single scalar, never a bank write


def _bulk_bank(name, action=None):
    # These legacy read aliases have independently verified ERH storage.
    # Only the corresponding whole-column or whole-row reset can write it.
    if (name, action) in (('M_CFLAG', 'column0'), ('CHILDNAME', 'set0')):
        return 'erh.' + name
    # Only fixed, audited vector owners. A second axis on a character bank
    # selects a column, not an independently addressable matrix.
    if name in _READS and name not in _WRITABLE:
        return None
    bank = name if name in _WRITABLE else 'erh.' + name
    if bank not in _WRITABLE or bank == 'MASTERNAME' or '.' in name:
        return None
    if bank in _ERH and (_ERH[bank].second is not None or _ERH[bank].third is not None):
        return None
    return bank


def _bulk_signature(name):
    parts = name.split('.')
    if len(parts) not in (3, 4) or parts[0] != 'bulk':
        return None
    action, bank = parts[1], _bulk_bank(parts[2], parts[1])
    if not bank:
        return None
    row = _READS[bank] == 2
    element = 2 if bank in _TEXT_READS else 1
    if len(parts) == 4:
        other = _bulk_bank(parts[3])
        if (not other or row or _READS[other] != 1 or action not in ('copy', 'msort')
                or (element != (2 if other in _TEXT_READS else 1) if action == 'copy' else element != 1)):
            return None
        return (), 0, 3, 2, 4
    axes = (1, 1) if row else ()
    if action == 'remove':
        params = (*axes, 1, 1)
    elif action in ('set0', 'set1', 'set2', 'shift0', 'shift1', 'shift2'):
        params = (*axes, *((1,) * (int(action[-1]) + int(action.startswith('shift')))), element)
    elif action in ('column0', 'column1', 'column2') and row:
        params = (1,) * (1 + int(action[-1])) + (element,)
    elif action in ('asc1', 'asc2', 'desc1', 'desc2'):
        params = axes + (1,) * int(action[-1])
    elif action[:-1] in ('SUMARRAY', 'MAXARRAY', 'MINARRAY', 'MATCH', 'FINDELEMENT', 'FINDLASTELEMENT') and action[-1] in '012':
        search = action[:-1] in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT')
        if not search and element != 1:
            return None
        return axes + (1,) * int(action[-1]) + ((element,) if search else ()), 1, 4, 4, 1
    else:
        return None
    return params, 0, 3, 2, 2 if row else 4


def dispatch_signature(name):
    if name in _DISPATCH:
        return (2,), 3
    if not name.startswith('dispatch.'):
        return None
    from .terms import native_signature
    shape = native_signature(name)
    if not shape or shape[2] != 5:
        raise ValueError('PACK_CAPABILITY: invalid dispatch signature: ' + name)
    return shape[:2]


# Independent host pins for 4.981 physical owners. The declaration must be
# part of the actual entry, not just a claimed public path on a single effect.
WIDE_OWNERS = {
    ('ERB/魔改内容/qol/qol_graph_init.ERB', 'd4596a29a017f9b68ab4cefa6ee6a4e53782683cadeae351070c52f239130426'):
        (148, 248, Span(172, 7804, 7864)),
    ('ERB/fromEN/QOL/QoL_ALCOHOLMENU.ERB', 'c6dd81fbf84ce48ccef9c783b7b36cfc297d8c85d080f70dbe0ab779af5cc327'):
        (2, 89, Span(12, 399, 441)),
}


def system_source(path):
    # Accept only canonical relative manifest keys, not Windows path aliases.
    return (path.startswith('ERB/') and path.lower().endswith('.erb')
            and not any(c in path for c in ('\\', ':', '\0'))
            and all(part and part != '個人口上' and not part.endswith(('.', ' '))
                    for part in path.split('/')))


_SYSTEM_STORES = {'NO': 'system.character-no', 'erh.NEW_SAVE_MARK': 'system.save-mark'}
_SYSTEM_ACTIONS = {wire[7:]: wire for wire in SYSTEM_EFFECTS
                   if wire not in _SYSTEM_STORES.values() and wire != 'system.chkdata'}


def system_port(op):
    """Wire for a relocated statement; no grant or argument evaluation here."""
    if op.kind == 'save':  # Literal SAVEDATA uses (int, str), not (Operand, Operand).
        return 'system.save-live'
    if op.kind in ('store', 'character-update') and type(op.value) is Store:
        v = op.value
        if v.operator == '=' and type(v.dest) is Slot and len(v.dest.indices) == 1:
            return _SYSTEM_STORES.get(v.dest.bank)
    return _SYSTEM_ACTIONS.get(op.kind)


@lru_cache(maxsize=1)
def _boot22_registry():
    # BATCH itself depends on terms; wait until the native registry is requested.
    from . import w3_boot22_io_gfx
    w3_boot22_io_gfx.descriptors(_EFFECTS, _PURE)
    return w3_boot22_io_gfx


def read_requirements(ordered, *, system_requests=None):
    from .symbols import canonical_key
    from .terms import Counted, Method, SplitText
    boot22 = _boot22_registry()
    used, extra, typed = set(), set(), set()
    buffered_buttons, adjacent_buttons = set(), set()
    for block, unit in ordered:
        ports = system_requests.get(block) if system_requests is not None and not unit.author else None
        # Drafts collect requirements before relocation; full builds do so after it.
        private = {canonical_key(d.name) for d in unit.private}
        if not unit.author:
            if unit.native_end is not None and not unit.method:
                # Process.ScriptProc clears RESULT:0 only on procedure falloff.
                extra.add('write.RESULT')
            adjacent, buffered = button_layout(unit.ops)
            buffered_buttons.update(button_wire(op) for op in buffered.values())
            adjacent_buttons.update(button_wire(op) for group in adjacent.values() for op in group)
        for op in unit.ops:
            if (not unit.author and (type(op.value) is Store and op.value.dest.bank in _CELL_LETTERS
                                    or type(op.value) is TextStore and op.value.dest.bank == 'WINDOW_TITLE')
                    and op.value.dest.bank not in private):
                extra.add('write.' + op.value.dest.bank)
            if isinstance(op.value, (Store, TextStore, BitWrite)) and op.value.dest.bank in _WRITABLE:
                extra.add('write.' + op.value.dest.bank)
            if (unit.name == 'danmaku_battle' and op.kind == 'frame.d.i.lend'
                    and op.value == (512, 1, 0, 0) and op.at == unit.header and not unit.author):
                extra.update(('erh.CARD_TRIGGER_DUMMY', 'write.erh.CARD_TRIGGER_DUMMY'))
            if (unit.name == 'targetset_check' and op.kind == 'frame.d.i.lend'
                    and op.value == (512, 300, 0, 0) and op.at == unit.header and not unit.author):
                extra.update(('TARGET', 'write.TARGET'))
            if not unit.author and op.kind == 'strlen-form':
                extra.update(('write.RESULT', 'STRLENS', 'TOSTR'))
            if isinstance(op.value, BitWrite) and not all(map(checked_bit, op.value.bits)):
                extra.add('GETBIT')
            if (isinstance(op.value, SplitText) and (canonical_key(op.value.dest) in private
                                                     or op.value.dest == 'LOCALS' and unit.locals_size)):
                used.update(('SPLIT_ITEM', 'host.split_count'))
                count = op.value.count if op.value.count is not None else Slot('RESULT', (0,))
                if isinstance(count, Slot) and count.bank in _WRITABLE and canonical_key(count.bank) not in private:
                    # Same requirements as the lowered Store, including the
                    # implicit RESULT:0 operand absent from the draft tree.
                    used.add(count.bank)
                    extra.add('write.' + count.bank)
            if ports is not None and (wire := system_port(op)):
                ports.add(wire)
            if op.kind in ('try-form', 'try-catch-form', 'call-form'):
                # Ordinary closed dispatch grants no authority over the target.
                extra.add('dispatch.call' if op.kind == 'call-form' else 'dispatch.try')
                if op.at in TIER_OWNERS and TIER_OWNERS[op.at] == (unit.source_name, unit.header.line):
                    extra.add('TOUPPER')
            elif op.kind.startswith('timed-'):
                if marker := wait_marker(op.kind, op.value):
                    used.add(marker)
                if op.kind != 'timed-wait' and len(op.value) in WAIT_SETTINGS:
                    used.add(WAIT_SETTINGS[len(op.value)])
            elif op.kind == 'stop-sound':
                used.add('host.stop_sound')
            elif op.kind == 'debug-format-line':
                used.add('host.debug_line')
            if not unit.author and op.kind == 'throw' and isinstance(op.value, Format):
                used.add('host.throw')
            if op.kind == 'host.regex_photo':
                used.add(_PHOTO)
            if not unit.author and op.kind.startswith('bulk.'):
                extra.add(op.kind)
                if op.kind.startswith('bulk.msort.'):
                    extra.add('write.RESULT')
            if op.kind in FRAME_SERVICES or not unit.author and op.kind in _FILLS:
                extra.add(op.kind)
            if isinstance(op.value, Counted) and (op.value.counter.bank in _WRITABLE or
                    not unit.author and op.value.counter.bank in _CELL_LETTERS and op.value.counter.bank not in private):
                # FOR initializes and advances the same checked scalar cell.
                extra.add('write.' + op.value.counter.bank)
            if isinstance(op.value, Counted) and op.value.counter.bank + '.set' in FRAME_SERVICES:
                extra.add(op.value.counter.bank + '.set')
            if isinstance(op.value, (Store, TextStore, BitWrite)) and op.value.dest.bank + '.set' in FRAME_SERVICES:
                extra.add(op.value.dest.bank + '.set')
            if not unit.author and op.kind in _POOLS | {'times'}:
                if op.kind == 'times':
                    used.add('host.times')
                    dest = op.value[0]
                else:
                    extra.add('ISSKIP')
                    if op.kind.startswith('data-groups-d'):
                        used.add('style.default')
                    dest = op.value.dest if isinstance(op.value, DataGroups) else None
                if isinstance(dest, Slot):
                    if dest.bank in _WRITABLE:
                        extra.add('write.' + dest.bank)
                    if dest.bank + '.set' in FRAME_SERVICES:
                        extra.add(dest.bank + '.set')
            if not unit.author and (op.kind in ('print-values', 'method-display') or op.kind in _PRINT_EFFECTS):
                # PRINTFORMS must skip before evaluating its bound text method.
                extra.add('ISSKIP')
            if not unit.author and op.kind == 'return-values':
                used.add(f'host.return.{len(op.value)}')
            if not unit.author and op.kind == 'replace-result':
                used.add('host.pattern')
                extra.add('write.RESULTS')
            if not unit.author and op.kind == 'string-data-groups' and isinstance(op.value, DataGroups):
                dest = op.value.dest
                if isinstance(dest, Slot):
                    if dest.bank in _WRITABLE:
                        extra.add('write.' + dest.bank)
                    if dest.bank + '.set' in FRAME_SERVICES:
                        extra.add(dest.bank + '.set')
            if not unit.author and op.kind == 'print-rect':
                extra.add('ISSKIP')
                used.add('print-rect.iiii' if type(op.value) is tuple else 'print-rect.i')
            if not unit.author and op.kind in GRAPHICS:
                used.add(graphics_operands(op.kind, op.value)[0])
            if not unit.author and op.kind == 'sprite-create':
                used.add('sprite-create.si' if len(op.value) == 2 else 'sprite-create.siiiii')
            if op.kind == 'animation-await' and op.value is not None:
                used.add('animation-await.i')
            elif op.kind in _EFFECTS and not (unit.author and op.kind == 'host.key_triggered'):
                used.add(op.kind)
            if op.kind.startswith(_TYPED_NATIVE_PREFIXES) and native_signature(op.kind) is not None:
                typed.add(op.kind)
            if op.kind in ('default-line', 'default-text', 'default-pause-line'):
                used.add('style.default')
        if any(op.kind == 'if-flag' for op in unit.ops):
            used.add('FLAG')
        # A simple store needs the address operands, not read access to the cell.
        todo = []
        for op in unit.ops:
            v = op.value
            if type(v) is Store and v.operator == '=' and (v.dest.bank in _CELL_LETTERS or system_port(op)):
                todo.extend(Slot(i, (0,)) if type(i) is str else i for i in v.dest.indices)
                todo.append(v.value)
            else:
                todo.append(v)
        while todo:
            v = todo.pop()
            if isinstance(v, _FindSnapshot):
                extra.add('frame.d.s.set')
                todo.extend(w.value for w in v.writes)
                todo.append(v.search)
                continue
            if isinstance(v, _DtWrite):
                # This is an output vector, not a read of its first cell.
                bank = v.write.dest.bank
                extra.add(bank + '.set' if bank + '.set' in FRAME_SERVICES else 'write.' + bank)
                todo.extend((v.ids, v.total, v.write.value))
                continue
            if isinstance(v, Expr) and v.op == '*' and is_text(v):
                used.add('text.mult.si' if is_text(v.args[0]) else 'text.mult.is')
            if isinstance(v, GetNum):
                extra.add('getnum.' + v.bank)
            # Install a bank used only through an explicitly named lookup. The
            # normal approved_bank check still has to prove its ERH and shape.
            if (not unit.author and isinstance(v, (Method, Builtin)) and v.args and type(v.args[0]) is Literal
                    and v.name in ('GETVAR', 'GETVARS', 'var_or_default', 'vars_or_default')):
                bank = v.args[0].text.partition(':')[0]
                if 'erh.' + bank in _ERH:
                    extra.add(bank if bank in _GAME_FIELDS else 'erh.' + bank)
            if isinstance(v, Slot) and any(isinstance(i, KeywordIndex) for i in v.indices):
                extra.add('keyword.' + v.bank)
            if isinstance(v, CsvText):
                extra.add('CSVCSTR')
            if isinstance(v, Builtin):
                if v.name in FRAME_SERVICES or not unit.author and v.name.startswith('bulk.'):
                    extra.add(v.name)
                # VARSIZE is declaration metadata, never a cell read grant.
                if v.name == 'GCREATED':
                    used.add('host.gcreated')
                if not unit.author and (v.name.startswith(('host.xml.', 'host.menu.')) or v.name in ('host.bgi', 'host.bitmap_cache', 'host.dt_ids')):
                    used.add(v.name)
                if v.name == 'GETTIMES' and not unit.author:
                    used.add('host.clock.text')
                if v.name == 'GETTIME':
                    used.add('host.clock')
                if v.name == 'GETMILLISECOND' and not unit.author:
                    used.add('host.clock.ms')
                wire = pure_wire(v)
                if pure_signature(wire) and (not unit.author or wire not in VARIABLE_READS):
                    extra.add(wire)
                if v.args and isinstance(v.args[0], Slot) and canonical_key(v.args[0].bank) in private:
                    if v.name in ('MINARRAY', 'FINDELEMENT'):
                        extra.add('MIN')
                    elif v.name in ('MAXARRAY', 'FINDLAST', 'FINDLASTELEMENT'):
                        extra.add('MAX')
                if v.name.startswith(_TYPED_NATIVE_PREFIXES) and native_signature(v.name) is not None:
                    typed.add(v.name)
                    if v.name.startswith('map.'):
                        from .terms import map_writes
                        extra.update(map_writes(v.name))
                if ports is not None and v.name == 'CHKDATA':
                    ports.add('system.chkdata')
                if ports is not None and v.name == boot22.TIMER:
                    ports.add(v.name)
                if v.name.startswith('dispatch.'):
                    extra.add(v.name)
                if not unit.author and v.name in IFRAND_EFFECTS:
                    extra.add(v.name)
            elif isinstance(v, Draw):
                used.add('host.random')
            elif isinstance(v, (Format, PaddedInteger)):
                extra.add('TOSTR')
            if isinstance(v, (Builtin, StyleRead)) and (v.name in _PURE or v.name in (
                    'host.firsttime', 'host.once', 'host.random', 'host.random_range')):
                used.add(v.name)
            if isinstance(v, Slot):
                if private and canonical_key(v.bank) in private and any(type(i) is not int for i in v.indices):
                    used.add('SPLIT_ITEM')
                if v.bank + '.get' in FRAME_SERVICES:
                    extra.add(v.bank + '.get')
                if v.bank not in _CELL_LETTERS or not unit.author and v.bank not in private:
                    used.add(v.bank)
                used.update(x for x in v.indices if isinstance(x, str) and
                            (x not in _CELL_LETTERS or not unit.author and x not in private))
                todo.extend(v.indices)
            elif is_dataclass(v):
                todo.extend(getattr(v, field.name) for field in fields(v))
            elif isinstance(v, tuple):
                todo.extend(v)
        if ports:
            extra.update(ports)
    if buffered_buttons:
        used.update(buffered_buttons | adjacent_buttons)
    # A typed picture operation is not itself authority: link_batch must
    # see its original source, digest and statement span before granting it.
    from .w3_s16_gfx_expr import PINS as gfx_pins
    typed.difference_update(gfx_pins)
    # Only the authenticated per-block port set can supply Boot22 requirements.
    typed.difference_update(boot22.PINS)
    used.difference_update(boot22.PINS)
    used.discard(boot22.TIMER)
    return native_policy(extra | typed | (used & (_READS.keys() | _PURE.keys() | _EFFECTS.keys())))[0]


def _private_terms(value):
    pending = [value]
    while pending:
        v = pending.pop()
        yield v
        if isinstance(v, tuple):
            pending.extend(v)
        elif is_dataclass(v):
            pending.extend(getattr(v, f.name) for f in fields(v))


def _full_static_fill(op):
    if op.kind in ('frame.s.s.fill', 'frame.s.i.fill'):
        number, size, start, count, _ = op.value
        if start == 0 and count == size:
            return op.kind.removesuffix('.fill'), number, size
    return None


def _prove_static_cells(params, ops, static, *, closed_methods=False):
    """A static cell needs no cross-call storage only if its old value is unobservable."""
    from .terms import Counted, Method
    if not static:
        return
    defined = {p.dest for p in params if p.dest in static}
    written = set(defined)
    counters = set()
    fills = {}
    for position, op in enumerate(ops):
        v = op.value
        if isinstance(v, (Store, TextStore)) and v.dest in static:
            written.add(v.dest)
        elif isinstance(v, Counted) and v.counter in static:
            counters.add(v.counter)
        elif fill := _full_static_fill(op):
            # Only cells actually read by this body need tracking. A full
            # VARSET defines them together, after evaluating its source.
            cells = {c for c in static if (c.bank, *c.indices[:2]) == fill}
            fills[position] = cells
            written.update(cells)
    written.update(counters)
    for cell in written:
        if getattr(static[cell], 'const', False):
            raise ValueError(f'SPEC_CONFLICT: constant private destination {static[cell].name}')
    if not written:  # Immutable cells have their declared value on every invocation.
        return

    def reentry(v):
        if closed_methods and isinstance(v, Method):
            return False
        return isinstance(v, (Call, Method)) or isinstance(v, Builtin) and v.name.startswith('dispatch.')

    # Only straight-line definitions dominate a join. No fact about a mutable
    # static survives a possibly reentrant call, including one on a back edge.
    calls = any(op.kind in ('call-form', 'try-form', 'try-catch-form') or
                any(map(reentry, _private_terms(op.value))) for op in ops)
    if counters and (calls or any(op.kind in ('local-goto', 'local-edge') for op in ops)):
        # NEXT/BREAK/CONTINUE also read the counter, even without a Slot operand.
        raise ValueError('SPEC_CONFLICT: unproved static counter lifetime')
    # Keep the definitions dominating each structured arm independently.
    # An inner IF must preserve an enclosing FOR's initialized counter.
    prefixes = []
    for position, op in enumerate(ops):
        k, v = op.kind, op.value
        if k in ('local-label', 'local-point') or calls and k in ('while', 'do', 'for', 'repeat'):
            defined.clear()
            for prefix in prefixes:
                prefix.clear()
        if k in ('elseif', 'else', 'case', 'default', 'catch'):
            defined = prefixes[-1].copy() if prefixes else set()
        elif k in ('end', 'end-select', 'end-catch', 'wend', 'loop', 'next', 'rend'):
            defined = prefixes.pop() if prefixes else set()
        dest = None
        if isinstance(v, (Store, TextStore)) and v.dest in written and k != 'append-text' and getattr(v, 'operator', '=') == '=':
            dest, v = v.dest, v.value
        elif isinstance(v, Counted) and v.counter in written:
            dest, v = v.counter, (v.start, v.limit, v.step)
        reads = set()
        barrier = k in ('call-form', 'try-form', 'try-catch-form')
        for item in _private_terms(v):
            if isinstance(item, Slot) and item in written:
                reads.add(item)
            if reentry(item):
                barrier = True
                if item is not v:  # A nested call can precede another operand.
                    defined.clear()
        for cell in reads - defined:
            raise ValueError(f'SPEC_CONFLICT: unbound private declaration {static[cell].name}')
        if barrier:
            defined.clear()
            for prefix in prefixes:
                prefix.clear()
        if dest is not None:
            defined.add(dest)
        if position in fills:
            defined.update(fills[position])
        if k in ('if', 'if-flag', 'select', 'for', 'repeat', 'while', 'do', 'try-catch-form'):
            prefixes.append(defined.copy())


def _private_selector(axis, size):
    # SPLIT_ITEM is a typed pure lookup. Its host checks the signed index
    # against the supplied extent BEFORE returning the decimal dispatch key.
    return Builtin('SPLIT_ITEM', (Literal('/'.join(map(str, range(size)))), Literal('/'), axis, size))


def _private_read(axis, cells, temp=None):
    from .terms import Choice, Expr, TextChoice, is_text
    choose = TextChoice if is_text(cells[0]) else Choice
    source = axis
    if temp is not None:
        axis = temp

    def branch(lo, hi):
        if hi - lo == 1:
            return cells[lo]
        mid = (lo + hi) // 2
        return choose(Expr('<', (axis, mid)), branch(lo, mid), branch(mid, hi))

    # Only frame arithmetic may be repeated. The checked root stays inside
    # the original expression (including lazy arms); there is no default cell.
    check = Expr('==', (_private_selector(axis, len(cells)), Literal('0')))
    if temp is not None:
        check = _AxisTest(source, temp, check)
    return choose(check, cells[0], branch(1, len(cells)) if len(cells) > 1 else cells[0])


def _inline_frame_borrows(unit, resolve):
    """Eliminate linked leaf borrows before assigning the caller's private bank IDs."""
    from .compiler import Op, Private, PrivateRef
    from .symbols import canonical_key
    from .terms import BorrowedIntVector, Counted, Expr, Index, Method

    owned = {canonical_key(d.name): d for d in unit.private}
    if (unit.author or not unit.method or unit.returns != 'int' or unit.issues or unit.adapted_return
            or not all(type(d) is Private and d.dynamic and not d.const for d in unit.private)):
        return unit
    out, private = [], list(unit.private)
    expanded = False
    for site, op in enumerate(unit.ops):
        store = op.kind == 'store' and type(op.value) is Store and op.value.operator == '='
        call = op.value.value if store else op.value
        if not (type(call) is Method and call.args and type(call.args[0]) is BorrowedIntVector
                and (store or op.kind == 'return-method')):
            out.append(op)
            continue
        expanded = True

        def require(ok):
            if not ok:
                raise ValueError('SPEC_CONFLICT: unproved frame borrow ' + call.name)

        # A single direct, non-suspending expression. No callback, dynamic
        # resolution, forwarded reference, implicit cell zero or escaping alias.
        require(all(row.kind in ('if', 'elseif', 'else', 'end', 'store', 'return-method')
                    and row.routes is None and row.exact_target is None for row in unit.ops))
        vector = owned.get(canonical_key(call.args[0].bank))
        require(vector and 1 < vector.size <= 1000 and not vector.initial)
        if store:
            dest = op.value.dest
            require(type(dest) is Slot and dest.indices == (0,) and canonical_key(dest.bank) in owned
                    and owned[canonical_key(dest.bank)].size == 1)
        leaf = resolve(call.name)
        require(leaf and leaf.method and leaf.returns == 'int' and not leaf.author and not leaf.issues
                and leaf.name == call.name == leaf.source_name.casefold() and not leaf.adapted_return
                and leaf.ops and leaf.ops[-1].kind == 'return-method' and leaf.local_size == 1
                and len(leaf.params) == len(leaf.private) == len(call.args))
        declared = {canonical_key(d.name): d for d in leaf.private}
        ref = canonical_key(leaf.params[0].dest.bank)
        require(type(declared.get(ref)) is PrivateRef and not declared[ref].text and declared[ref].rank == 1
                and leaf.params[0].default is None and leaf.params[0].dest.indices == (0,))
        # ':' cannot occur in a source identifier. Every site owns fresh scalar
        # temporaries, while the REF itself names the original DYNAMIC bank.
        prefix = f':BORROW:{site}:'
        rename = {ref: vector.name}
        for i, (param, actual) in enumerate(zip(leaf.params[1:], call.args[1:]), 1):
            key = canonical_key(param.dest.bank)
            d = declared.get(key)
            require(type(d) is Private and d.dynamic and d.size == 1 and not d.const and not d.initial
                    and key not in rename and param.dest.indices == (0,) and type(param.default) is int
                    and (type(actual) is int or type(actual) is Slot and actual.indices == (0,)
                         and canonical_key(actual.bank) in owned and owned[canonical_key(actual.bank)].size == 1))
            rename[key] = prefix + str(i)
            private.append(d._replace(name=rename[key]))
            out.append(Op('store', Store(Slot(rename[key], (0,)), actual), op.at))
        require(len(rename) == len(declared))
        # LOCAL:0 is eligible only as a FOR induction variable: the header
        # overwrites it before every use, and no call can observe or reenter it.
        loop = False
        def bind(v):
            if type(v) is int or v is None:
                return v
            if type(v) is Slot:
                key = canonical_key(v.bank)
                if key == 'LOCAL':
                    require(loop and v.indices == (0,))
                else:
                    require(key not in ('LOCALS', 'ARG', 'ARGS') and (key in rename or key not in owned))
                axes = tuple(Index(bind(Slot(x, (0,)))) if type(x) is str else bind(x) for x in v.indices)
                return Slot(rename.get(key, v.bank), axes)
            if type(v) is Index:
                return Index(bind(v.value))
            require(type(v) is Expr and v.op not in ('++', '--'))
            return Expr(v.op, tuple(map(bind, v.args)))

        for row in leaf.ops:
            k, v = row.kind, row.value
            require(row.routes is None and row.exact_target is None)
            if k == 'for':
                require(not loop and type(v) is Counted and v.counter == Slot('LOCAL', (0,))
                        and type(v.step) is int and v.step != 0)
                start = bind(v.start)
                if 'LOCAL' not in rename:
                    rename['LOCAL'] = prefix + 'COUNTER'
                    private.append(Private(rename['LOCAL'], 1, True, row.at))
                loop = True
                v = Counted(bind(v.counter), start, bind(v.limit), v.step)
            elif k == 'next':
                require(loop)
                loop = False
            elif k == 'store':
                require(type(v) is Store and v.operator == '=' and canonical_key(v.dest.bank) == ref)
                v = Store(bind(v.dest), bind(v.value))
            elif k == 'return-method' and store:
                out.append(Op('store', Store(dest, bind(v)), row.at))
                out.append(Op('local-edge', prefix + 'END', row.at))
                continue
            else:
                require(k in ('if', 'elseif', 'else', 'end', 'return-method'))
                v = bind(v)
            out.append(row._replace(value=v))
        require(not loop)
        if store:
            out.append(Op('local-point', prefix + 'END', op.at))
    if not expanded:
        return unit
    if any(isinstance(x, (Method, Call, BorrowedIntVector, Builtin))
           for row in out for x in _private_terms(row.value)):
        raise ValueError('SPEC_CONFLICT: callback or residual frame borrow')
    return replace(unit, private=tuple(private), ops=tuple(out))


def _ref_layouts(units, defaults, names, scopes, books, events, *, closure=None):
    """Return unambiguous whole layouts; never splice axes from unrelated calls."""
    if closure is None:
        from .w3_ref_closure import prove_ref_closure
        closure = prove_ref_closure(units, defaults, scopes, books, events)
    return closure.shapes


@dataclass(frozen=True)
class _SystemFrameSizes:
    """Pass proven array extents through frame_for without widening other frame operations."""
    frame: dict
    arrays: dict


def _argument_windows(unit, declarations, arg_end):
    """Prove read-only argument ranges before choosing storage for either bank."""
    from .compiler import Private
    from .symbols import canonical_key
    from .terms import Counted, Index, Method

    def fixed_bound(value):
        if type(value) is int:
            return value
        if type(value) is Slot and value.indices == (0,):
            item = declarations.get(canonical_key(value.bank))
            if item and type(item[0]) is Private and item[0].const and item[1] == (1,):
                return item[0].initial[0]
        if type(value) is Expr and value.op == '+' and len(value.args) == 2:
            left, right = map(fixed_bound, value.args)
            if left is not None and right is not None and 0 <= left <= left + right < 1 << 63:
                return left + right
        return None

    def loop_bound(i, loop):
        limit = fixed_bound(loop.limit)
        if limit is not None:
            return limit
        # The initial FINDELEMENT stops at the first sentinel. A miss is
        # replaced by the declared argument count. Keep both instructions
        # and use the maximum solely to prove the indexed read in the loop.
        count = loop.limit
        if (i != 4 or not unit.method or type(count) is not Slot or count.bank != 'LOCAL'
                or count == loop.counter or len(count.indices) != 1 or type(count.indices[0]) is not int):
            return None
        miss = Expr('-', (1,))
        find = Builtin('FINDELEMENT', (Slot('ARG', (0,)), miss))
        if tuple((o.kind, o.value) for o in unit.ops[:i]) == (
                ('store', Store(count, find, '=')), ('if', Expr('==', (count, miss))),
                ('store', Store(count, arg_end, '=')), ('end', None)):
            return arg_end
        return None

    def guarded_result(test):
        # In a left-associated OR chain only plain comparisons may intervene
        # between the two rejecting guards and a RESULT-indexed argument read.
        result = Slot('RESULT', (0,))
        while type(test) is Expr and test.op == '||':
            left, right = test.args
            if left == Expr('<', (result, 0)) and type(right) is Expr and right.op == '>' and right.args[0] == result:
                last = fixed_bound(right.args[1])
                if last is not None:
                    return result, 0, last + 1
            if not (type(right) is Expr and right.op in ('==', '!=', '<', '>', '<=', '>=')
                    and type(right.args[1]) in (int, Literal) and isinstance(right.args[0], Slot)
                    and right.args[0].bank in ('ARG', 'ARGS') and right.args[0].indices in (('RESULT',), (Index(result),))):
                break
            test = left
        return None

    windows = {}
    # Certify the entire back edge before using any loop-local fact. Even
    # a write AFTER the last read could change the next iteration's index.
    loop = None
    for i, op in enumerate(unit.ops):
        v = op.value
        if op.kind == 'if' and (bounds := guarded_result(v)):
            windows[i] = bounds
        if op.kind == 'for' and isinstance(v, Counted):
            loop = None
            if (v.counter.bank == 'LOCAL' and len(v.counter.indices) == 1 and type(v.counter.indices[0]) is int
                    and type(v.start) is int and v.step == 1 and (limit := loop_bound(i, v)) is not None):
                loop = i, (v.counter, v.start, limit)
        elif loop and op.kind == 'next':
            windows.update(dict.fromkeys(range(loop[0] + 1, i), loop[1]))
            loop = None
        elif loop and (op.kind not in ('if', 'elseif', 'else', 'end', 'button', 'plain-format', 'format', 'line',
                                       'text', 'newline', 'foreground', 'reset-foreground', 'store', 'text-store',
                                       'string-store', 'throw', 'return', 'return-method', 'return-text-method')
                       or isinstance(v, (Store, TextStore)) and v.dest.bank in ('LOCAL', 'ARG', 'ARGS')
                       or any(isinstance(x, (Call, Method)) or isinstance(x, Expr) and x.op in ('++', '--')
                              or isinstance(x, Builtin) and x.name.startswith('dispatch.')
                              for x in _private_terms(v))):
            loop = None
    return windows


def _frame_unit(unit, *, defaults=None, symbols=None, ref_shapes=None, checked_erh=None, method_names=None,
                shared_ref=None):
    """Bind native host banks or relocate proved by-value cells for the W2 path."""
    if defaults is None and not unit.private and not any(op.kind in ('fill', 'fill-row', 'clear-text', 'clear-array', 'copy-array',
                                                'split-text', 'remove-array', 'array-shift', 'array-sort') for op in unit.ops):
        return unit
    from .compiler import Op, Private, PrivateMatrix, PrivateRef, PrivateText, RowFill
    from .kojo_core import _FrameBorrow
    from .symbols import canonical_key
    from .terms import (BareSlot, BareTextSlot, BorrowedIntVector, BorrowedTextVector, Choice, CopyArray, Counted,
                        Expr, Fill, Index, Method, PostIncrementIndex, RandomIndex, RandomRange, RemoveArray,
                        QUERY_TEXT_VECTORS, SharedTextSlot, SplitText, TextChoice, _index_shadowed, is_text, stable_index)
    from .w3_s16_split_tail import prepare_frame
    from . import w3_boot22_arrays
    boot22 = isinstance(defaults, _SystemFrameSizes)
    if boot22:
        if unit.author or not w3_boot22_arrays.native(symbols):
            raise ValueError('CAPABILITY_DENIED: foreign system frame')
        defaults, array_sizes = defaults.frame, defaults.arrays
    private_limit = 2048 if boot22 else 1000
    unit = prepare_frame(unit, defaults, ref_shapes)
    declarations, persistent, seen = {}, [], set()
    ref_positions = {}
    loans = set()
    # A shared specialization closes over the real bank. Its lexical argument
    # is neither a cell read nor a frame handle and has no runtime payload.
    captures = {arg for _, pairs in (method_names or {}).values() for _, arg in pairs}
    roster = shared_ref == ((2, 'erh.CHRLIST'),)
    shared_fields = {}
    list_method = False
    if shared_ref:
        from .w3_ref_closure import _LIST_METHODS, capture_fields
        list_method = unit.name in _LIST_METHODS
        unit, shared_fields = capture_fields(unit, shared_ref, ref_shapes if defaults is not None else None, checked_erh)
    if defaults is not None and not unit.author:
        loans = {canonical_key(x.bank) for op in unit.ops for x in _private_terms(op.value)
                 if isinstance(x, (BorrowedIntVector, BorrowedTextVector)) and id(x) not in captures}
    photo = unit.name == 'add_custom_message_com101' and any(o.kind == 'host.regex_photo' for o in unit.ops)
    for d in unit.private:
        key = canonical_key(d.name)
        if type(d) is PrivateRef:
            shape = (ref_shapes or {}).get(key)
            positions = [i for i, p in enumerate(unit.params, 1) if canonical_key(p.dest.bank) == key
                         and p.default is None and p.dest.indices == (0,) and is_text(p.dest) == d.text]
            if (unit.author or defaults is None or not shape or len(shape) != d.rank or len(positions) != 1
                    or d.rank not in (1, 2) or d.text and d.rank != 1
                    or any(type(n) is not int or n <= 0 for n in shape)):
                raise ValueError(f'SPEC_CONFLICT: unproved frame formal {d.name}')
            ref_positions[key] = positions[0]
            loans.add(key)
            if d.rank == 2:
                d = PrivateMatrix(d.name, shape[0], True, d.at, shape[1])
            elif d.text:
                d = PrivateText(d.name, shape[0], True, d.at, (), False)
            else:
                d = Private(d.name, shape[0], True, d.at)
        if (type(d) not in (Private, PrivateText, PrivateMatrix) or key in seen
                or key in ('ARG', 'ARGS', 'LOCAL', 'LOCALS') or type(d.dynamic) is not bool):
            raise ValueError(f'SPEC_CONFLICT: unbound private declaration {d.name}')
        seen.add(key)
        # Keep the existing digest-checked host cell; never shadow it with a frame slot.
        if (photo and type(d) is PrivateText and not (d.dynamic or d.const or d.initial) and d.size == 1
                and (d.name, d.at.line) == ('TEMP_INFO', 54)):
            persistent.append(d)
            continue
        shape = (d.size, d.second) if type(d) is PrivateMatrix else (d.size,)
        text = type(d) is PrivateText
        if (any(type(n) is not int or n <= 0 for n in shape) or len(d.initial) > d.size
                or getattr(d, 'const', False) and (d.dynamic or len(d.initial) != d.size)
                or type(d) is PrivateMatrix and d.initial
                or any(type(x) is not (str if text else int) for x in d.initial)):
            raise ValueError(f'SPEC_CONFLICT: private extent or initializer {d.name}')
        if (defaults is not None and not getattr(d, 'const', False)
                and shape[0] * (shape[1] if len(shape) == 2 else 1) > private_limit):
            raise ValueError(f'SPEC_CONFLICT: frame extent or rank {key}')
        declarations[key] = (d, shape, text)

    # Reserve the whole original LOCAL/LOCALS range used anywhere, including
    # parameters and later reads. The synthetic indices never appear on wire.
    extent = {'LOCAL': unit.local_size, 'LOCALS': unit.locals_size}
    # Only linked game ERB has a host frame registry. IDs 1 and 2 are
    # function LOCAL banks, independent of all private declarations.
    hosted = {}
    if defaults is not None:
        for number, key in enumerate(extent, 1):
            extent[key] = extent[key] or defaults.get(key)
            hosted[key] = ('frame.s.' + ('s' if key == 'LOCALS' else 'i'), number, (extent[key],))
        needs_bank = set()
        if declarations:
            for op in unit.ops:
                if op.kind == 'qol-sort':
                    needs_bank.update(('SORT_VALUES', 'LINKED_ARRAYS'))
                if op.kind == 'array-sort' and not unit.author:
                    needs_bank.add(canonical_key(op.value[0].bank))
                for v in _private_terms(op.value):
                    # Even a one-cell dynamic destination requires a mode 2 bank.
                    if isinstance(v, Builtin) and v.name == 'closed.dt_select' and len(v.args) == 4:
                        head = v.args[3]
                    elif (isinstance(v, Expr) and v.op in ('++', '--') or isinstance(v, Builtin)
                          and v.name in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT', 'STRJOIN',
                                         'closed.qolexists', 'closed.qolvalue')) and v.args:
                        head = v.args[0]
                    else:
                        continue
                    if isinstance(head, Slot):
                        needs_bank.add(canonical_key(head.bank))
        if declarations and not unit.author:
            # Even a one-cell array needs a checked live address on SET. Do
            # not fold it to cell zero or duplicate a side-effecting axis.
            needs_bank.update(canonical_key(op.value.dest.bank) for op in unit.ops
                              if isinstance(op.value, (Store, TextStore))
                              and any(isinstance(i, Index) and isinstance(i.value, Expr) and i.value.op in ('++', '--')
                                      for i in op.value.dest.indices))
            # A SELECT expansion fixes the write address before the RHS. Keep
            # the live operand for the core's two-address binary SET instead.
            needs_bank.update(canonical_key(op.value.dest.bank) for op in unit.ops
                              if op.kind == 'store' and type(op.value) is Store and op.value.operator != '='
                              and any(type(i) is not int for i in op.value.dest.indices))
        for number, (key, (d, shape, text)) in enumerate(declarations.items(), 3):
            if not getattr(d, 'const', False) and (not d.dynamic or shape != (1,) or key in needs_bank or key in loans):
                size = shape[0] * (shape[1] if len(shape) == 2 else 1)
                if size > 1000 and (not d.dynamic or text or key in loans or WIDE_LAYOUTS.get((number, size)) != shape):
                    raise ValueError(f'CAPABILITY_DENIED: unregistered wide frame layout {key}')
                hosted[key] = ('frame.' + ('d.' if d.dynamic else 's.') + ('s' if text else 'i'), number, shape)
    dummy = 'CARD_TRIGGER_DUMMY'
    card_loan = dummy in loans and dummy not in declarations
    if card_loan:
        field = symbols.shared_decl(dummy) if symbols and symbols.game else None
        if (not field or field != replace(_ERH['erh.' + dummy], source=field.source)
                or unit.source_name != 'DANMAKU_BATTLE' or unit.header != Span(89, 2690, 2727)
                or len(declarations) >= 510):
            raise ValueError('SPEC_CONFLICT: card loan owner')
        hosted[dummy] = ('frame.d.i', 512, (1,))
    # Only REF operands use the handle. Ordinary reads, searches and shifts
    # in the lender must still address the engine's live TARGET array.
    target_loan = 'TARGET' in loans and 'TARGET' not in declarations
    if target_loan and (not boot22 or unit.source_name != 'TARGETSET_CHECK' or unit.header != (543, 16038, 16058)
                        or array_sizes.get('TARGET') != 300 or len(declarations) >= 510):
        raise ValueError('SPEC_CONFLICT: TARGET loan owner')

    def host_cell(key, indices):
        bank, number, shape = hosted[key]
        size = shape[0] if len(shape) == 1 else shape[0] * shape[1]
        if type(size) is not int or not 1 <= size <= (private_limit if number > 2 else 1000) or number > 512 or len(indices) != len(shape):
            raise ValueError(f'SPEC_CONFLICT: frame extent or rank {key}')
        if len(shape) == 2 and any(type(axis) is not int for axis in indices):
            axes = []
            for axis, length in zip(indices, shape):
                if type(axis) is int and 0 <= axis < length:
                    axes.append(axis)
                elif isinstance(axis, (str, Index)):
                    axes.append(rewrite(Slot(axis, (0,)) if isinstance(axis, str) else axis.value))
                else:
                    raise ValueError(f'SPEC_CONFLICT: frame bounds {key}')
            return Slot(bank, (number, size, Index(Builtin(bank + '.offset', (number, size, shape[1], *axes)))))
        offset = 0
        for axis, length in zip(indices, shape):
            if type(axis) is int:
                if not 0 <= axis < length:
                    raise ValueError(f'SPEC_CONFLICT: frame bounds {key}')
                offset = offset * length + axis
            else:
                if len(shape) != 1 or not isinstance(axis, (str, Index)):
                    raise ValueError(f'SPEC_CONFLICT: unproved frame axis {key}')
                value = rewrite(Slot(axis, (0,)) if isinstance(axis, str) else axis.value)
                if is_text(value):
                    raise ValueError(f'SPEC_CONFLICT: frame axis type {key}')
                offset = Index(value)
        return (SharedTextSlot if bank.endswith('.s') else Slot)(bank, (number, size, offset))

    high = {bank: size or 1 for bank, size in extent.items()}
    frame_names = seen | extent.keys()
    indexed_args = False
    arg_end = 0
    for v in _private_terms((unit.params, *(op.value for op in unit.ops))):
        if isinstance(v, Slot) and v.bank == 'ARG' and len(v.indices) == 1 and type(v.indices[0]) is int:
            arg_end = max(arg_end, v.indices[0] + 1)
        if (defaults is not None and not unit.author and isinstance(v, Slot) and v.bank in ('ARG', 'ARGS')
                and len(v.indices) == 1 and isinstance(v.indices[0], (str, Index))):
            indexed_args = True
        if isinstance(v, BareSlot) and canonical_key(v.bank) in frame_names:
            # In mixed signatures the parser marks a bare text REF even in a
            # comparison or assignment. Only a proved bind owns its cell zero;
            # calls still require a distinct _FrameBorrow for a REF operand.
            key = canonical_key(v.bank)
            if (type(v) is not BareTextSlot or key not in ref_positions or v.indices != (0,)
                    or hosted[key][0] != 'frame.d.s'):
                raise ValueError(f'SPEC_CONFLICT: unbound private borrow {v.bank}')
        if (isinstance(v, (BorrowedIntVector, BorrowedTextVector)) and id(v) not in captures
                and canonical_key(v.bank) not in hosted and not (target_loan and v.bank == 'TARGET')):
            raise ValueError(f'SPEC_CONFLICT: unbound private borrow {v.bank}')
        if isinstance(v, Slot) and v.bank in high and v.bank not in hosted:
            if len(v.indices) != 1 or type(v.indices[0]) is not int or v.indices[0] < 0:
                raise ValueError('SPEC_CONFLICT: dynamic local aliases private frame')
            high[v.bank] = max(high[v.bank], v.indices[0]+1)
    original = high.copy()
    offsets, static, initial = {}, {}, {}
    for key, (d, shape, text) in declarations.items():
        bank = 'LOCALS' if text else 'LOCAL'
        if key in hosted:
            continue
        offsets[key] = bank, high[bank]
        high[bank] += shape[0] * (shape[1] if len(shape) == 2 else 1)

    # A vector is a closed set of typed, fixed cells in THIS activation. No
    # name, base address or capacity supplied by the package reaches a writer.
    def vector(name):
        key = canonical_key(name)
        if key in hosted:
            first = host_cell(key, (0,))
            return tuple(first._replace(indices=(*first.indices[:2], i)) for i in range(first.indices[1]))
        if key in declarations:
            d, shape, text = declarations[key]
            if not d.dynamic or len(shape) != 1 or getattr(d, 'const', False):
                raise ValueError(f'SPEC_CONFLICT: non-frame vector {name}')
            bank, base = offsets[key]
            size = shape[0]
        elif key in extent:
            bank, base = key, 0
            # Observed scalar accesses prove a lower bound, never the capacity.
            size = extent[key]
            if type(size) is not int or original[key] > size:
                raise ValueError(f'SPEC_CONFLICT: local extent {name}')
        else:
            raise ValueError(f'SPEC_CONFLICT: no trusted vector layout {name}')
        if type(size) is not int or not 1 <= size <= 1000:
            raise ValueError(f'SPEC_CONFLICT: unbounded frame vector {name}')
        cells = tuple(Slot(bank, (base + i,)) for i in range(size))
        if key in declarations:
            initial.update((cell, val) for cell, val in zip(cells, d.initial) if val)
        return cells

    def hosted_axis(value):
        if (not isinstance(value, Slot) or value.bank not in ('frame.s.i', 'frame.d.i') or is_text(value)
                or len(value.indices) != 3 or not all(type(i) is int for i in value.indices)):
            return False
        number, size, index = value.indices
        return 0 <= index < size <= (private_limit if number > 2 else 1000) and (value.bank, number, (size,)) in hosted.values()

    def frame_axis(value):
        return (type(value) is int or isinstance(value, Slot) and value.bank in ('LOCAL', 'ARG')
                and len(value.indices) == 1 and type(value.indices[0]) is int and not is_text(value)
                or hosted_axis(value) or isinstance(value, Expr) and all(map(frame_axis, value.args)))

    def address(v):
        key = canonical_key(v.bank)
        d, shape, text = declarations[key]
        bank, base = offsets[key]
        if len(v.indices) != len(shape) or is_text(v) != text:
            raise ValueError(f'SPEC_CONFLICT: private rank or type {v.bank}')
        axis, count, stride, start = None, 1, 0, 0
        for i, n in zip(v.indices, shape):
            start *= n
            stride *= n
            if type(i) is int:
                if not 0 <= i < n:
                    raise ValueError(f'SPEC_CONFLICT: private bounds {v.bank}')
                start += i
            else:
                # Bound expansion per access, not the declared size of fixed banks.
                if axis is not None or n > 1000 or not isinstance(i, (str, Index)):
                    raise ValueError(f'SPEC_CONFLICT: unstable private slot {v.bank}')
                axis = rewrite(Slot(i, (0,)) if isinstance(i, str) else i.value)
                # Larger balanced reads repeat the axis in every comparison.
                # Permit only fixed local reads; never multiply an expression tree.
                if n > 64 and not (d.dynamic and text and len(shape) == 1 and isinstance(axis, Slot)):
                    raise ValueError(f'SPEC_CONFLICT: oversized indexed frame expression {v.bank}')
                # A bounded CONST read can snapshot a live integer selector
                # (e.g. RAND) in _private_read, without duplicating its effects.
                if not frame_axis(axis) and not (hosted and not unit.author and getattr(d, 'const', False)
                                                 and len(shape) == 1 and not is_text(axis)):
                    raise ValueError(f'SPEC_CONFLICT: unstable private slot {v.bank}')
                count, stride = n, 1
        cells = []
        for j in range(count):
            index = start + j * stride
            cell = Slot(bank, (base + index,))
            if not d.dynamic:
                static[cell] = d
            if index < len(d.initial) and d.initial[index]:
                initial[cell] = d.initial[index]
            cells.append(cell)
        return axis, cells

    def query(v):
        head, *args = v.args
        key = canonical_key(head.bank)
        if key == 'ARG' and key not in hosted and v.name == 'FINDELEMENT':
            # ExecutionContext uses max(VariableSize, last declared ARG + 1).
            # These are activation-local values, never a global host array.
            size = defaults.get('ARG') if defaults is not None else None
            if (not w3_boot22_arrays.native(symbols) or unit.author or type(size) is not int or size <= 0
                    or type(head) is not Slot or head.indices != (0,) or not 1 <= len(args) <= 4):
                raise ValueError('SPEC_CONFLICT: unproved ARG search')
            positions = [p.dest.indices[0] for p in unit.params if p.dest.bank == 'ARG'
                         and type(p.dest) is Slot and len(p.dest.indices) == 1 and type(p.dest.indices[0]) is int
                         and type(p.default) is int]
            if len(positions) != sum(p.dest.bank == 'ARG' for p in unit.params):
                raise ValueError('SPEC_CONFLICT: unproved ARG parameters')
            size = max(size, max(positions, default=-1) + 1)
            if size > 1000:
                raise ValueError('SPEC_CONFLICT: unbounded ARG search')
            needle, *rest = args
            if type(needle) is Expr and needle.op == '-' and len(needle.args) == 1 and type(needle.args[0]) is int:
                needle = -needle.args[0]
            start, end, exact = (rest[i] if i < len(rest) and rest[i] is not None else default
                                 for i, default in enumerate((0, size, 0)))
            if (not all(type(x) is int for x in (start, end, exact)) or not 0 <= start <= size
                    or not 0 <= end <= size or type(needle) is not int):
                raise ValueError('SPEC_CONFLICT: unproved ARG search operands')
            if start >= end:
                return -1  # E validates both endpoints, then returns a miss on the empty interval.
            # Use every live destination, even out-of-order or missing formals.
            # For a nonzero needle, the untouched zero-initialized suffix cannot
            # match. All accepted dynamic ARG accesses are reads of proved formals.
            # For zero, include the first untouched slot in the interval.
            end = min(end, arg_end if needle else max(arg_end, start) + 1)
            if start >= end:
                return -1
            if end - start <= 16:
                # Keep short argument lists as ordered, lazy local tests.
                found = -1
                for i in reversed(range(start, end)):
                    found = Choice(Expr('==', (Slot('ARG', (i,)), needle)), i, found)
                return found
            cells = tuple(Slot('ARG', (i,)) for i in range(end))
            args = [needle, start, end]
        elif key in hosted and v.name in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT'):
            cell = host_cell(key, head.indices)
            number, size, axis = cell.indices
            if (not 1 <= len(args) <= (3 if v.name == 'MATCH' else 4) or args[0] is None
                    or is_text(head) != is_text(cell) or is_text(args[0]) != is_text(cell)
                    or any(map(is_text, args[1:]))):
                raise ValueError('SPEC_CONFLICT: frame search signature')
            start, end, exact = (rewrite(args[i]) if i < len(args) and args[i] is not None else default
                                 for i, default in enumerate((0, size, 0), 1))
            if any(type(x) is int and not 0 <= x <= size for x in (start, end)):
                raise ValueError('SPEC_CONFLICT: frame search bounds')
            # E evaluates range, flag and head indices, then checks the range
            # BEFORE evaluating the needle. Neither phase may be hoisted.
            axis = axis.value if isinstance(axis, Index) else axis
            checked = Builtin(cell.bank + '.range', (number, size, start, end, exact, axis))
            action = {'MATCH': '.match', 'FINDELEMENT': '.find', 'FINDLASTELEMENT': '.last'}[v.name]
            return Builtin(cell.bank + action, (number, size, checked, rewrite(args[0])))
        else:
            cells = vector(head.bank)
        if head.indices != (0,) or is_text(head) != is_text(cells[0]):
            raise ValueError('SPEC_CONFLICT: frame query head')
        search = v.name in ('MATCH', 'FINDELEMENT', 'FINDLAST', 'FINDLASTELEMENT')
        if search:
            if not args:
                raise ValueError('SPEC_CONFLICT: missing search value')
            needle = rewrite(args.pop(0))
            # Repetition must not duplicate a host read, call or random draw.
            if not (type(needle) is int or isinstance(needle, Literal) or isinstance(needle, Slot)
                    and needle.bank in ('ARG', 'ARGS', 'LOCAL', 'LOCALS') and len(needle.indices) == 1
                    and type(needle.indices[0]) is int) or is_text(needle) != is_text(head):
                raise ValueError('SPEC_CONFLICT: unstable frame query')
            if is_text(head) and v.name != 'MATCH':
                raise ValueError('SPEC_CONFLICT: text search requires regex semantics')
        elif is_text(head):
            raise ValueError('SPEC_CONFLICT: numeric frame query')
        start = args[0] if args else 0
        end = args[1] if len(args) > 1 else len(cells)
        if (v.name == 'SUMARRAY' and key in ref_positions and len(args) == 2
                and type(start) is int and start == 0 and isinstance(end, (Slot, Expr)) and not is_text(end)):
            # GetArraySum checks both endpoints before reading [0,end). Use
            # the same checked .range token as MATCH. Bind it in the lazy arm
            # once; a zero-length prefix has sum zero, not a cell-zero read.
            first = cells[0]
            checked = Builtin(first.bank + '.range', (*first.indices[:2], 0, rewrite(end), 0, 0))
            limit = Slot('LOCAL', (high['LOCAL'],))
            high['LOCAL'] += 1
            # The frame ABI encodes the exclusive upper endpoint in bits 10..19.
            values = []
            for i, cell in enumerate(cells):
                include = Expr('>', (limit, i << 10))
                if not i:
                    include = _AxisTest(checked, limit, include)
                values.append(Choice(include, cell, 0))
        else:
            if (len(args) > 2 or type(start) is not int or type(end) is not int
                    or not 0 <= start < end <= len(cells)):
                raise ValueError('SPEC_CONFLICT: frame query bounds')
            values = cells[start:end]
        if search:
            tests = [Expr('==', (cell, needle)) for cell in values]
            if v.name != 'MATCH':
                # A balanced selection of matching indices, with a miss sentinel.
                first = v.name == 'FINDELEMENT'
                miss = len(cells) if first else -1
                values = [Choice(test, i, miss) for i, test in enumerate(tests, start)]
            else:
                values = [Choice(test, 1, 0) for test in tests]
        if v.name in ('SUMARRAY', 'MATCH'):
            def combine(a, b):
                return Expr('+', (a, b))
        else:
            minimum = v.name in ('MINARRAY', 'FINDELEMENT')
            def combine(a, b):
                return Builtin('MIN' if minimum else 'MAX', (a, b))
        while len(values) > 1:
            values = [combine(values[i], values[i+1]) if i+1 < len(values) else values[i]
                      for i in range(0, len(values), 2)]
        if v.name == 'FINDELEMENT':
            return Choice(Expr('==', (values[0], len(cells))), -1, values[0])
        return values[0]

    windows = {}
    if indexed_args:
        formals = {p.dest for p in unit.params if type(p.dest) is Slot and p.dest.bank in ('ARG', 'ARGS')
                   and len(p.dest.indices) == 1 and type(p.dest.indices[0]) is int
                   and type(p.default) is (Literal if p.dest.bank == 'ARGS' else int)}
        windows = _argument_windows(unit, declarations, arg_end)
        if boot22:
            # A non-constant access outside a proved range needs live storage.
            # Move the entire bank, including fixed reads, writes and searches.
            # The ordinary parameter prologue below installs each actual once.
            live = {x.bank for i, op in enumerate(unit.ops) if i not in windows
                    for x in _private_terms(op.value) if isinstance(x, Slot) and x.bank in ('ARG', 'ARGS')
                    and len(x.indices) == 1 and isinstance(x.indices[0], (str, Index))}
            cells = sum(d.size * getattr(d, 'second', 1) for d, _, _ in declarations.values()
                        if not getattr(d, 'const', False))
            for number, bank in enumerate(sorted(live), len(declarations) + 3):
                size = array_sizes.get(bank)
                axes = sorted(v.indices[0] for v in formals if v.bank == bank)
                if (type(size) is not int or size <= 0 or not axes or axes != list(range(len(axes)))
                        or number >= 512 or len(axes) != sum(p.dest.bank == bank for p in unit.params)):
                    raise ValueError('SPEC_CONFLICT: unproved argument bank ' + bank)
                size = max(size, len(axes))
                cells += size
                if size > 1000 or cells > private_limit:
                    raise ValueError('SPEC_CONFLICT: argument frame extent')
                hosted[bank] = ('frame.d.s' if bank == 'ARGS' else 'frame.d.i', number, (size,))
                frame_names.add(bank)
    bound_names = declarations.keys() | hosted.keys()
    window = None

    def bulk_axes(head, action=None):
        if canonical_key(head.bank) in frame_names or not (bank := _bulk_bank(head.bank, action)):
            raise ValueError('SPEC_CONFLICT: unavailable whole-bank owner ' + head.bank)
        if len(head.indices) != _READS[bank] or _READS[bank] == 1 and head.indices != (0,):
            raise ValueError('SPEC_CONFLICT: whole-bank axes')
        return tuple(Slot(i, (0,)) if type(i) is str else i.value if type(i) is Index else i
                     for i in head.indices) if _READS[bank] == 2 else ()

    def select_text(axis, cells):
        # An out-of-domain selector must fail, never fall back to the first/last bank.
        temp = Slot('LOCAL', (high['LOCAL'],))
        high['LOCAL'] += 1
        return _private_read(rewrite(axis), cells, temp)

    # One dominating SPLIT into a fresh, nonescaping DYNAMIC vector. A read-only
    # view needs two snapshots, not a host frame of the declared logical length.
    split_view = None
    if (defaults is not None and not unit.author and unit.method and unit.ops
            and unit.ops[0].kind == 'split-text' and isinstance(split := unit.ops[0].value, SplitText)
            and len(declarations) == 1 and (decl := declarations.get(canonical_key(split.dest)))
            and type(decl[0]) is PrivateText and decl[0].dynamic and not decl[0].initial
            and (decl[0].size > 512 or type(split.delimiter) is not Literal)
            and type(split.count) is Slot and split.count.bank == 'LOCAL'
            and all(type(a) is int for a in split.count.indices)
            and all(p.dest.bank == 'ARGS' for p in unit.params)
            and all(type(x) is Literal or type(x) is Slot and x.bank == 'ARGS'
                    and any(x == p.dest for p in unit.params) for x in (split.text, split.delimiter))
            and all(o.kind in ('for', 'next', 'if', 'elseif', 'else', 'end', 'return-text-method', 'return-method')
                    and (o.kind != 'for' or o.value.counter.bank == 'LOCAL') for o in unit.ops[1:])
            and not any(isinstance(x, (Method, Call, BareSlot, BorrowedIntVector, BorrowedTextVector))
                        or isinstance(x, Builtin) and x.name != 'STRCOUNT'
                        or isinstance(x, Expr) and x.op in ('++', '--')
                        for o in unit.ops[1:] for x in _private_terms(o.value))):
        split_view = canonical_key(split.dest)

    def varsize(args):
        from .compiler import SYSTEM_VARIABLES
        if len(args) not in (1, 2) or not is_text(args[0]) or len(args) == 2 and is_text(args[1]):
            raise ValueError('SPEC_CONFLICT: VARSIZE arguments')
        name, *tail = args
        dim = rewrite(tail[0]) if tail else 0
        # REF shapes belong to this specialization only. The mandatory entry
        # .bind verifies both total extent and stride against the live loan.
        shapes = {k: shape for k, (_, shape, _) in declarations.items()}
        if shared_ref:
            # The erased formal still denotes the authenticated ERH declaration.
            shapes.update((key, ref_shapes[key]) for key in shared_fields)
        shapes.update((k, (n,)) for k, n in extent.items() if n is not None)
        shapes.update((canonical_key(d.name), (d.size,)) for d in persistent)
        for k in ('ARG', 'ARGS'):
            if k in defaults:
                shapes[k] = (defaults[k],)

        def frame_length(shape):
            if any(type(n) is not int or n <= 0 for n in shape):
                raise ValueError('SPEC_CONFLICT: VARSIZE frame extent')
            if dim == 0:
                return shape[0]
            # The v1 frame ABI stores no dimension-base flag. A verified,
            # non-square global matrix distinguishes E's two live conventions
            # via metadata alone. Never use its lengths as the frame's shape.
            witness = next((d for wire, d in _ERH.items() if d.second is not None and not d.chara
                            and d.size != d.second and canonical_key(d.name) not in shapes
                            and checked_erh and checked_erh(wire)), None)
            if witness is None:
                raise ValueError('SPEC_CONFLICT: VARSIZE dimension convention unavailable')
            one_based = Expr('==', (Builtin('VARSIZE', (Literal(witness.name), 1)), witness.size))
            index = Slot('LOCAL', (high['LOCAL'],))
            high['LOCAL'] += 1
            # Narrow to Int32 once; negative dimensions are out of range in
            # either convention. SPLIT_ITEM rejects rather than clips an axis.
            positive = _AxisTest(Expr('&', (dim, 0xffffffff)), index, Expr('>', (index, 0)))
            axis = Choice(positive, Choice(one_based, Expr('-', (index, 1)), index), index)
            lengths = Literal('/'.join(map(str, shape)))
            return Builtin('TOINT', (Builtin('SPLIT_ITEM', (lengths, Literal('/'), axis, len(shape))),))

        def global_name(key):
            return key in SYSTEM_VARIABLES or key in defaults or key in _TABLE_TEXT

        if type(name) is Literal:
            dimensions = (dim,) if tail else ()
            for suffix in (('', '_ENG', '_JP') if name.text else ()):
                key = canonical_key(name.text + suffix)
                if key in shapes:
                    return frame_length(shapes[key])
                decl = symbols.shared_decl(key) if symbols else None
                if decl:
                    wire = 'erh.' + decl.name
                    if wire in _ERH and checked_erh and not checked_erh(wire):
                        raise ValueError('SPEC_CONFLICT: VARSIZE declaration drift ' + decl.name)
                    if dim == 0 and decl.size > 0:
                        return decl.size
                    return Builtin('VARSIZE', (Literal(decl.name), *dimensions))
                if global_name(key):
                    wire = 'query.VARSIZE.' + key + '.0'
                    if dim == 0 and pure_signature(wire):
                        return Builtin(wire, ())
                    return Builtin('VARSIZE', (Literal(key), *dimensions))
            raise ValueError('SPEC_CONFLICT: unknown VARSIZE declaration ' + name.text)

        # Resolve dynamic lexical names before the host lookup. Sample the
        # source once inside the lazy arm, not in a preceding statement.
        aliases = dict(shapes)
        for suffix in ('_ENG', '_JP'):
            for key, shape in shapes.items():
                short = key.removesuffix(suffix)
                if short and short != key and short not in aliases and not global_name(short) and not (
                        symbols and (symbols.has_shared(short) or suffix == '_JP' and symbols.has_shared(short + '_ENG'))):
                    aliases[short] = shape
        source = rewrite(name)
        if not aliases:
            return Builtin('VARSIZE', (source, dim) if tail else (source,))
        temp = Slot('LOCALS', (high['LOCALS'],))
        high['LOCALS'] += 1
        result = Builtin('VARSIZE', (temp, dim) if tail else (temp,))
        first = next(iter(aliases))
        for key, shape in reversed(aliases.items()):
            match = Expr('==', (Builtin('TOUPPER', (temp,)), Literal(key)))
            if key == first:
                match = _AxisTest(source, temp, match)
            result = Choice(match, frame_length(shape), result)
        return result

    def table_guard(table):
        name = Slot('LOCALS', (high['LOCALS'],))
        high['LOCALS'] += 1
        exists = Builtin('dt.DT_EXIST.s', (name,))
        return name, _AxisTest(rewrite(table), name, Expr('!=', (exists, 0)))

    def dt_select(args):
        # E uses the identifier, not a sampled value or a runtime address.
        if (defaults is None or unit.author or len(args) != 4 or not all(map(is_text, args[:3]))
                or type(args[3]) is not Slot or is_text(args[3]) or args[3].indices != (0,)):
            raise ValueError('SPEC_CONFLICT: DT_SELECT operands')
        table, predicate, order, dest = args
        key = canonical_key(dest.bank)
        if key in hosted and key in frame_names:
            first = host_cell(key, (0,))  # checks rank, extent and bank number, including REF
            if first.bank not in ('frame.d.i', 'frame.s.i'):
                raise ValueError('SPEC_CONFLICT: DT_SELECT frame type')
            size = first.indices[1]
        elif key in shared_fields and not list_method:
            # Preserve the exact authenticated alias; never resolve the formal as a global.
            first, size = Slot(shared_fields[key], (0,)), ref_shapes[key][0]
        else:
            bank = _bulk_bank(dest.bank)
            if (key in frame_names or not bank or bank == 'RESULT' or bank in _TEXT_READS
                    or _READS[bank] != 1 or not checked_erh or not checked_erh(bank)):
                raise ValueError('CAPABILITY_DENIED: DT_SELECT destination')
            field = _ERH.get('erh.' + bank if bank in _GAME_STATE else bank)
            if field:
                if (field.kind != 'int' or field.chara or field.second is not None or field.third is not None
                        or field.const_values is not None or field.name != dest.bank):
                    raise ValueError('CAPABILITY_DENIED: DT_SELECT shared layout')
                size = field.size
            else:
                if not symbols or symbols.has_shared(key):
                    raise ValueError('CAPABILITY_DENIED: DT_SELECT shared owner')
                size = defaults.get(bank)
            # These two verified ERH buffers are not private frame banks.
            if (type(size) is not int or not 1 <= size <= 1000 and not (
                    field and bank in ('TEMP_LOG_ROWS', 'TEMP_MLOG_ROWS') and size == _GAME_STATE[bank][1])):
                raise ValueError('SPEC_CONFLICT: DT_SELECT capacity')
            first = Slot(bank, (0,))

        # Fresh by-value slots belong to this activation, never LOCAL's static
        # bank. Bind inside the original short-circuit arm, before the probe.
        name, test = table_guard(table)
        buffer = Slot('LOCALS', (high['LOCALS'],))
        index = Slot('LOCAL', (high['LOCAL'],))
        high['LOCALS'] += 1
        high['LOCAL'] += 1
        ids = Builtin('host.dt_ids', (name, rewrite(predicate), rewrite(order)))

        def number(i):
            part = Builtin('SPLIT_ITEM', (buffer, Literal('|'), i, size + 1))
            return Builtin('TOINT', (part,))

        cell = first._replace(indices=(*first.indices[:-1], Index(index)))
        write = Store(cell, number(Expr('+', (index, 1))))
        return Choice(test, _DtWrite(ids, buffer, number(0), index, size, write), -1)

    def take(bank):
        temp = Slot(bank, (high[bank],))
        high[bank] += 1
        return temp

    if roster:
        # The pinned body overwrites LIST_TYPE on entry, LOCAL at each FOR,
        # and C_ID on both sides of each sorting branch before any use. Do not
        # clone static storage. The linker also excludes reentry and suspension.
        typed, current = unit.private[:2]
        if (len(unit.private) != 4 or type(typed) is not PrivateText or type(current) is not Private
                or typed != PrivateText('LIST_TYPE', 1, False, typed.at, (), False)
                or current != Private('C_ID', 1, False, current.at)
                or unit.local_size != 1 or unit.locals_size != 1
                or [(o.at.line, o.value.counter, o.value.start) for o in unit.ops if o.kind == 'for']
                    != [(n, Slot('LOCAL', (0,)), 0) for n in (18, 34)]
                or [o.at.line for o in unit.ops if o.kind == 'store' and type(o.value) is Store
                    and o.value.dest == Slot('C_ID', (0,)) and o.value.operator == '='] != [20, 24, 36, 40]
                or [(o.at.line, o.value) for o in unit.ops if o.kind == 'clear-array']
                    != [(12, 'CHARA_LIST'), (13, 'CHARA_CNT')]):
            raise ValueError('SPEC_CONFLICT: roster static lifetime')
        roster_cells = {'LIST_TYPE': take('LOCALS'), 'C_ID': take('LOCAL'), 'LOCAL': take('LOCAL')}

    pair_columns = None
    if boot22 and unit.name == 'define_column_pair' and 'PAIR_COLUMN_TYPE' not in bound_names:
        table = symbols.shared_decl('PAIR_COLUMN_TYPE')
        owner = symbols.shared_decl('LIST_COLOR')  # authenticated mutable declaration in the same ERH
        if (table and owner and table.source == owner.source and table.kind == 'int' and not table.chara
                and table.second is None and table.third is None and table.const_values
                and table.size == len(table.const_values) == 2 and checked_erh and checked_erh('LIST_COLOR')):
            pair_columns = table.const_values

    def rewrite(v):
        if (pair_columns and type(v) is Builtin and v.name == 'MATCH' and len(v.args) == 2
                and v.args[0] == Slot('PAIR_COLUMN_TYPE', (0,))):
            # Full-range MATCH counts duplicates; GROUPMATCH samples its needle once.
            return Builtin('GROUPMATCH', (rewrite(v.args[1]), *pair_columns))
        if isinstance(v, Builtin) and v.name == 'closed.list_cell':
            from .w3_boot22_io_gfx import LIST
            # Only fixed private cells are read now. E must evaluate the shared
            # column and the character lookup inside its DT_CELL_SET handler.
            if (not boot22 or unit.name != 'show_chara_list_dt' or not checked_erh
                    or not all(checked_erh(n) for n in ('erh.CHRLIST', 'erh.COLUMN_NAME'))
                    or any(n in bound_names for n in ('CHRLIST', 'COLUMN_NAME'))):
                raise ValueError('CAPABILITY_DENIED: roster cell owner')
            table, row, col, method, as_id = v.args
            if (type(method) is not Method or method.name != 'get_int_by_name_elem' or as_id != 1
                    or col != SharedTextSlot('COLUMN_NAME', (Index(Slot('CNT_0',(0,))), Index(Slot('CNT_1',(0,)))))
                    or method.args != (Slot('CHRLIST', (Index(Slot('CNT_CHR',(0,))),)), SharedTextSlot('L_ELEMENT',(0,)),
                                      Builtin('TOINT', (SharedTextSlot('L_ELEMENT',(1,)),)))):
                raise ValueError('SPEC_CONFLICT: roster value method')
            return Builtin(LIST+'cell', rewrite((table, row, col.indices[0].value, col.indices[1].value,
                           method.args[0].indices[0].value, method.args[1], method.args[2].args[0])))
        if isinstance(v, Builtin) and v.name == 'closed.dt_select':
            return dt_select(v.args)
        if defaults is not None and not unit.author and isinstance(v, Builtin) and v.name in (
                'dt.DT_SELECT.ss', 'dt.DT_SELECT.sss'):
            name, test = table_guard(v.args[0])
            return Choice(test, Builtin(v.name, (name, *map(rewrite, v.args[1:]))), -1)
        if isinstance(v, (BorrowedIntVector, BorrowedTextVector)):
            key = canonical_key(v.bank)
            if target_loan and type(v) is BorrowedIntVector and key == 'TARGET':
                return _FrameBorrow(512, 300, 0, False)
            if key not in loans or key not in hosted or hosted[key][0].endswith('.s') != isinstance(v, BorrowedTextVector):
                raise ValueError('SPEC_CONFLICT: frame loan type')
            bank, number, shape = hosted[key]
            size = host_cell(key, (0,) * len(shape)).indices[1]
            return _FrameBorrow(number, size, shape[1] if len(shape) == 2 else 0, bank.endswith('.s'))
        if isinstance(v, Expr) and v.op in ('preinc', 'predec') and v.args[0].bank == 'LOCAL':
            cell, = v.args
            if (unit.author or 'LOCAL' not in hosted or type(cell) is not Slot
                    or len(cell.indices) != 1 or type(cell.indices[0]) is not int):
                raise ValueError('SPEC_CONFLICT: unbound prefix destination')
            dest = host_cell('LOCAL', cell.indices)
            return Builtin(dest.bank + '.' + v.op, dest.indices)
        if isinstance(v, Expr) and v.op in ('++', '--', 'preinc'):
            cell, = v.args
            key = canonical_key(cell.bank)
            if (key not in hosted or key not in declarations or hosted[key][2] != (1,)
                    or is_text(cell) or cell.indices != (0,) or not hosted[key][0].endswith('.i')):
                raise ValueError('SPEC_CONFLICT: unbound postfix destination')
            dest = host_cell(key, cell.indices)
            if v.op == 'preinc':
                if not boot22 or dest.bank != 'frame.s.i' or type(cell) is not Slot:
                    raise ValueError('SPEC_CONFLICT: unbound prefix destination')
                # The prefix service is LOCAL-only. Private postinc stores the
                # saturated PlusValue first and returns that result minus one.
                return Expr('+', (Builtin(dest.bank + '.postinc', dest.indices), 1))
            return Builtin(dest.bank + ('.postinc' if v.op == '++' else '.postdec'), dest.indices)
        if defaults is not None and isinstance(v, RandomIndex):
            return Builtin('host.random', (rewrite(v.bound),))
        if defaults is not None and not unit.author and isinstance(v, RandomRange):
            # RandMethod.GetIntValue: GetNextRand(high - low) + low. With a
            # literal zero origin the existing host.random positive-width gate
            # checks the live upper bound once, inside the original lazy arm.
            if (type(v.low) is int and type(v.high) is int and -(1 << 63) <= v.low < v.high < 1 << 63
                    and v.high - v.low < 1 << 63):
                draw = Draw(v.high - v.low)
                return Expr('+', (draw, v.low)) if v.low else draw
            if (type(v.low) is int and v.low == 0 and isinstance(v.high, (Slot, Expr))
                    and not is_text(v.high) and ref_positions):
                return Builtin('host.random', (rewrite(v.high),))
            # Keep both live bounds inside a single lazy, ordered effect. A
            # separate width expression would read low twice or move a fault.
            if (w3_boot22_arrays.native(symbols) and symbols.compati_rand is False
                    and not (type(v.low) is int and type(v.high) is int)
                    and not is_text(v.low) and not is_text(v.high)):
                return Builtin('host.random_range', (rewrite(v.low), rewrite(v.high)))
        if defaults is not None and not unit.author and isinstance(v, (PaddedInteger, PaddedText, PaddedLiteral)):
            from .format_rules import MAX_WIDTH
            raw = Literal(v.text) if isinstance(v, PaddedLiteral) else v.value
            numeric = isinstance(v, PaddedInteger)
            if (v.align not in (None, 'LEFT', 'RIGHT') or is_text(raw) == numeric
                    or (not isinstance(v.width, int) and (is_text(v.width) or not stable_index(v.width)))
                    or isinstance(v.width, int) and not 0 <= v.width <= MAX_WIDTH):
                raise ValueError('SPEC_CONFLICT: dynamic format width')
            # Preserve language-independent literal folding. Otherwise E formats
            # the value before reading width; percent fields use language bytes.
            fixed = type(v.width) is int
            if not (fixed and (type(raw) is int or type(raw) is Literal and raw.text.isascii()
                               or numeric and v.width <= 1)):
                return Builtin('format.integer' if numeric else 'format.text',
                               (rewrite(raw), rewrite(v.width), int(v.align == 'LEFT')))
        if boot22 and (isinstance(v, Slot) or type(v) is Builtin and v.name == 'FINDELEMENT'):
            if unit.name == 'show_chara_list_dt' and type(v) is Builtin:
                found = w3_boot22_arrays.list_find(v, declarations, rewrite, checked_erh)
                if found is not None:
                    return found
            operand = w3_boot22_arrays.const_operand(v, declarations, rewrite, lambda: take('LOCAL'), checked_erh, symbols)
            if operand is not None:
                return operand
        if isinstance(v, Builtin) and v.args:
            head = v.args[0]
            if v.name == 'closed.captures':
                text, pattern, groups, matches = v.args
                counter = hosted.get(canonical_key(groups.bank))
                array = hosted.get(canonical_key(matches.bank))
                if (not boot22 or not counter or counter[0] != 'frame.s.i' or counter[2] != (1,)
                        or not array or array[0] != 'frame.s.s' or len(array[2]) != 1
                        or not 1 <= array[2][0] <= 1000 or min(array[1], counter[1]) < 3
                        or groups.indices != (0,) or matches.indices != (0,) or type(pattern) is not Literal):
                    raise ValueError('CAPABILITY_DENIED: unbound private regex destinations')
                return Builtin('frame.s.s.captures', (array[1], array[2][0], counter[1], rewrite(text), pattern))
            if v.name == 'STRJOIN':
                key = canonical_key(head.bank) if isinstance(head, Slot) else None
                if (key not in hosted or head.indices != (0,) or len(v.args) not in (3, 4)
                        or not is_text(v.args[1]) or any(map(is_text, v.args[2:]))):
                    raise ValueError('SPEC_CONFLICT: unproved join array')
                bank, number, shape = hosted[key]
                if len(shape) != 1 or shape[0] > 1000 or is_text(head) != bank.endswith('.s'):
                    raise ValueError('SPEC_CONFLICT: join frame shape')
                # Delimiter, start and explicit count are each sampled once.
                # An omitted count uses the live start even when it has effects.
                suffix = '.join' if len(v.args) == 4 else '.joinrest'
                operands = tuple(map(rewrite, v.args[1:]))
                remaining = shape[0]
                for bound in operands[1:]:
                    if type(bound) is int:
                        if not 0 <= bound <= remaining:
                            raise ValueError('SPEC_CONFLICT: frame join bounds')
                        remaining -= bound
                return Builtin(bank + suffix, (number, shape[0], *operands))
            if v.name in ('closed.qolexists', 'closed.qolvalue'):
                from .w3_f0d1 import QOL_LINES
                action = v.name.split('.')[1]
                if (unit.author or unit.method or (unit.source_name, unit.header.line) != ('QOL_SORT_LIST', 272)
                        or op.at.line != QOL_LINES[action] or 'VAR_STR' not in hosted or 'VAR_STR' in ref_positions
                        or 'CHARA_LIST' not in ref_positions or hosted['CHARA_LIST'][0] != 'frame.d.i'
                        or len(hosted['CHARA_LIST'][2]) != 1 or not hosted['VAR_STR'][0].endswith('.s')
                        or hosted['VAR_STR'][2] != (1,) or not isinstance(head, SharedTextSlot)
                        or v.args != (SharedTextSlot('VAR_STR', (0,)),)):
                    raise ValueError('CAPABILITY_DENIED: unbound QOL variable')
                cell = host_cell('VAR_STR', (0,))
                return Builtin(cell.bank + '.' + action, cell.indices)
            if v.name == 'closed.getvars':
                prefix, selector, index = v.args
                table = symbols.shared_decl(selector.bank) if symbols and defaults is not None and not unit.author else None
                if (not table or not table.const_strings or table.size != len(table.const_strings) or table.size > 256
                        or canonical_key(index.bank) not in declarations or canonical_key(selector.bank) in frame_names):
                    raise ValueError('SPEC_CONFLICT: GETVARS selector owner')
                cells = []
                first = None
                for j, suffix in enumerate(table.const_strings):
                    name = prefix.text + suffix
                    field = symbols.shared_decl(name)
                    if not field:
                        continue
                    if (canonical_key(name) in frame_names or not name.isidentifier() or field.name != name or field.kind != 'str'
                            or field.chara or field.second is not None or 'erh.' + name not in _ERH
                            or name in _WRITABLE or first is not None and j != first + len(cells)):
                        raise ValueError('SPEC_CONFLICT: GETVARS array owner')
                    if first is None:
                        first = j
                    cells.append(rewrite(SharedTextSlot(name, (Index(index),))))
                if first is None:
                    raise ValueError('SPEC_CONFLICT: GETVARS no authorized arrays')
                return select_text(Expr('-', (selector.indices[0].value, first)), cells)
            if v.name == 'VARSIZE':
                if defaults is not None and not unit.author:
                    return varsize(v.args)
                if type(head) is Literal and canonical_key(head.text) in bound_names and v.args[1:] in ((), (0,)):
                    return len(vector(head.text))
            if defaults is not None and not unit.author and v.name == 'FINDELEMENT' and type(head) is Slot and head.bank == 'ARG':
                return query(v)
            if (v.name in ('SUMARRAY', 'MINARRAY', 'MAXARRAY', 'MATCH', 'FINDELEMENT', 'FINDLAST', 'FINDLASTELEMENT')
                    and isinstance(head, Slot) and canonical_key(head.bank) in bound_names):
                return query(v)
            if defaults is not None and not unit.author:
                if (v.name in ('SUMCARRAY', 'MAXCARRAY', 'INRANGEARRAY', 'INRANGECARRAY')
                        and type(head) is Slot and canonical_key(head.bank) not in bound_names):
                    from .terms import ERH_COLUMN_SUM
                    n = 2 if v.name.startswith('INRANGE') else 0
                    bounds = v.args[1+n:]
                    wire = f'query.{v.name}.{head.bank}.{len(bounds)}'
                    shared = wire == ERH_COLUMN_SUM
                    if shared and (not w3_boot22_arrays.native(symbols) or head.indices != ('TARGET', 0)
                                   or not checked_erh or not checked_erh('erh.' + head.bank)):
                        raise ValueError('CAPABILITY_DENIED: unbound character column')
                    if (not pure_signature(wire) or len(head.indices) != 2 or None in bounds
                            or symbols and (_index_shadowed(head.bank, symbols, shared=shared)
                                            or _index_shadowed(v.name, symbols))):
                        raise ValueError('CAPABILITY_DENIED: unregistered character query')
                    # Native range checking precedes min/max evaluation. Do not
                    # hoist a draw, user call or potentially invalid cell read.
                    thresholds = v.args[1:1+n]
                    if len(thresholds) != n or any(type(a) is not int and a != Slot('CHARANUM', ())
                                                  for a in thresholds):
                        raise ValueError('SPEC_CONFLICT: effectful range threshold')
                    axes = tuple(Slot(i, (0,)) if type(i) is str else i.value if type(i) is Index else i
                                 for i in head.indices)
                    return Builtin(wire, rewrite((*bounds, *axes, *thresholds)))
                if (v.name in ('CMATCH', 'FINDCHARA', 'SUMARRAY', 'MATCH', 'FINDELEMENT', 'FINDLASTELEMENT')
                        and isinstance(head, Slot) and canonical_key(head.bank) not in bound_names):
                    bounds = v.args[1 if v.name == 'SUMARRAY' else 2:]
                    if head.bank in QUERY_TEXT_VECTORS:
                        owner = SharedTextSlot if head.bank in CSV_NAME_BANKS else Slot
                        if (type(head) is not owner or head.indices != (0,) or not symbols
                                or _index_shadowed(head.bank, symbols) or _index_shadowed(v.name, symbols)):
                            raise ValueError('CAPABILITY_DENIED: unregistered text vector')
                        # Missing end is the current token length, even for an
                        # explicit exact flag. Read it between start and exact.
                        defaults_by_position = (0, Builtin(f'query.VARSIZE.{head.bank}.0', ()), 0)
                        if len(bounds) > len(defaults_by_position):
                            raise ValueError('SPEC_CONFLICT: text vector bounds')
                        bounds = tuple(defaults_by_position[i] if a is None else a for i, a in enumerate(bounds))
                    wire = f'query.{v.name}.{head.bank}.{len(bounds)}'
                    if pure_signature(wire) and None not in bounds:
                        # Range validation precedes the needle. Only total reads
                        # can be materialized early; no effect or computed index.
                        needle = () if v.name == 'SUMARRAY' else (rewrite(v.args[1]),)
                        total = not needle or type(needle[0]) in (int, Literal) or (
                            isinstance(needle[0], Slot) and needle[0].bank in ('ARG', 'ARGS', 'LOCAL', 'LOCALS',
                                                                             'frame.s.i', 'frame.d.i', 'frame.s.s', 'frame.d.s')
                            and all(type(i) is int for i in needle[0].indices))
                        axes = head.indices
                        if v.name == 'FINDCHARA':
                            # FindcharaMethod reads the column, never the actor.
                            axes = (0, *axes[1:])
                        if (not total or v.name == 'FINDCHARA' and not all(type(i) is int for i in axes)
                                or not all(type(i) is int or i in ('TARGET', 'MASTER', 'ASSI', 'PLAYER', 'ARG', 'LOCAL')
                                           or type(i) is Index and type(i.value) is Slot
                                           and all(type(j) is int for j in i.value.indices) for i in axes)):
                            if needle:
                                from .w3_s16_boot_tail14 import late_query
                                return late_query(v, rewrite, take)
                            raise ValueError('SPEC_CONFLICT: array query axis')
                        values = tuple(Slot(i, (0,)) if type(i) is str else i.value if type(i) is Index else i for i in axes)
                        return Builtin(wire, (*rewrite(bounds), *rewrite(values), *needle))
                if (v.name in ('SUMARRAY', 'MAXARRAY', 'MINARRAY', 'MATCH', 'FINDELEMENT', 'FINDLASTELEMENT')
                        and isinstance(head, Slot) and (bank := _bulk_bank(head.bank))):
                    search = v.name in ('MATCH', 'FINDELEMENT', 'FINDLASTELEMENT')
                    needle = v.args[1:2] if search else ()
                    bounds = v.args[1 + int(search):]
                    wire = f'bulk.{v.name}{len(bounds)}.{head.bank}'
                    shape = _bulk_signature(wire)
                    # The complete, authenticated ERH vector has no live row
                    # or range validation to precede the needle. A linked
                    # method runs once, before E reads any array contents.
                    fixed = (needle and boot22 and not bounds and bank in _ERH and not _ERH[bank].chara
                             and _ERH[bank].size > 0 and checked_erh and checked_erh(bank))
                    if (not shape or None in bounds or needle and not (type(needle[0]) in (int, Literal)
                            or fixed and isinstance(needle[0], Method) and is_text(needle[0]) == (bank in _TEXT_READS)
                            or isinstance(needle[0], Slot) and (all(type(i) is int for i in needle[0].indices)
                                                              or fixed and stable_index(needle[0])))):
                        raise ValueError('SPEC_CONFLICT: unsupported array search shape')
                    return Builtin(wire, rewrite((*bulk_axes(head), *bounds, *needle)))
        if isinstance(v, Slot):
            key = canonical_key(v.bank)
            if roster and key in roster_cells:
                if v.indices != (0,) or is_text(v) != (key == 'LIST_TYPE'):
                    raise ValueError('SPEC_CONFLICT: roster scratch cell')
                return roster_cells[key]
            if key in shared_fields:
                shared_wire = shared_fields[key]
                if list_method:
                    cell = SharedTextSlot if shared_wire in _TEXT_READS else Slot
                    counter = Slot('CNT', (0,))
                    if type(v) is not cell or v.indices != (Index(counter),):
                        raise ValueError('SPEC_CONFLICT: list REF cell')
                    return cell(shared_wire, (Index(rewrite(counter)),))
                if type(v) is not Slot or len(v.indices) != 1:
                    raise ValueError('SPEC_CONFLICT: shared REF cell')
                axis, = v.indices
                if roster:
                    # Read the live counter alias before the next statement increments it.
                    # The registered ERH writer bounds-checks this single axis against 310.
                    if axis not in ('CHARA_CNT', Index(Slot('CHARA_CNT', (0,)))):
                        raise ValueError('SPEC_CONFLICT: roster counter axis')
                    return Slot(shared_wire, (Index(host_cell('CHARA_CNT', (0,))),))
                if type(axis) is int and 0 <= axis < ref_shapes[key][0]:
                    return Slot(shared_wire, (axis,))
                if (key in ('C_IDS', 'MEMBERS') and (axis == 'LOCAL' or axis == Index(Slot('LOCAL', (0,))))):
                    return Slot(shared_wire, (Index(rewrite(Slot('LOCAL', (0,)))),))
                raise ValueError('SPEC_CONFLICT: shared REF axis')
            if (window and type(v) is Slot and v.bank in ('ARG', 'ARGS') and v.bank not in hosted and len(v.indices) == 1
                    and isinstance(v.indices[0], (str, Index))):
                axis, start, stop = window
                if (v.indices[0] not in (Index(axis), axis.bank if axis.indices == (0,) else None)
                        or not 0 <= start < stop <= defaults.get(v.bank, stop) or stop - start > 64):
                    raise ValueError('SPEC_CONFLICT: unproved argument range')
                # Use actual formal destinations, not declaration order or a
                # zero-filled vector. Omitted actuals were bound by the caller.
                cells = tuple(Slot(v.bank, (i,)) for i in range(start, stop))
                if any(cell not in formals for cell in cells):
                    raise ValueError('SPEC_CONFLICT: missing argument cell')
                source = rewrite(axis)
                if start:
                    source = Expr('-', (source, start))
                temp = Slot('LOCAL', (high['LOCAL'],))
                high['LOCAL'] += 1
                return _private_read(source, cells, temp)
            if key == split_view:
                if type(v) is not SharedTextSlot or len(v.indices) != 1:
                    raise ValueError('SPEC_CONFLICT: split view identity')
                axis, = v.indices
                if type(axis) is not int and not isinstance(axis, Index):
                    raise ValueError('SPEC_CONFLICT: split view axis')
                index = rewrite(axis.value) if isinstance(axis, Index) else axis
                # SPLIT_ITEM checks this original logical bound before lookup, even
                # when RAND sampled a valid field beyond the clipped destination.
                return Builtin('SPLIT_ITEM', (view_text, view_separator, index, declarations[key][0].size))
            if key in hosted:
                cell = host_cell(key, v.indices)
                if is_text(v) != is_text(cell):
                    raise ValueError(f'SPEC_CONFLICT: frame element type {key}')
                return cell
            if key in declarations:
                axis, cells = address(v)
                if axis is None:
                    return cells[0]
                temp = None
                if hosted and (not frame_axis(axis) or any(map(hosted_axis, _private_terms(axis)))):
                    # Bind inside the selected expression arm, never before a
                    # short-circuit branch or an earlier operand that can fail.
                    temp = Slot('LOCAL', (high['LOCAL'],))
                    high['LOCAL'] += 1
                return _private_read(axis, cells, temp)
            axes = tuple(Index(rewrite(Slot(i, (0,)))) if isinstance(i, str) and (canonical_key(i) in bound_names
                         or defaults is not None and not unit.author and 'erh.' + i in _ERH)
                         else rewrite(i) for i in v.indices)
            if (symbols and defaults is not None and not unit.author and len(axes) == 1
                    and (table := symbols.shared_decl(v.bank)) and not table.chara
                    and table.second is None and table.third is None
                    and (table.const_strings is not None or table.const_values is not None)):
                text = table.kind == 'str'
                cells = table.const_strings if text else table.const_values
                axis, = axes
                if (not cells or len(cells) != table.size or is_text(v) != text
                        or type(axis) is not int and (type(axis) is not Index or table.size > 256)):
                    raise ValueError('SPEC_CONFLICT: unsupported CONST layout')
                return w3_boot22_arrays.const_cell(cells, text, axis.value if type(axis) is Index else axis)
            if v.bank in _CELL_LETTERS and defaults is not None:
                if type(v) is not Slot or len(axes) != 1 or defaults.get(v.bank) != 200:
                    raise ValueError('SPEC_CONFLICT: invalid letter cell')
                axis = axes[0].value if isinstance(axes[0], Index) else axes[0]
                if type(axis) is int and not 0 <= axis < 200:
                    raise ValueError('SPEC_CONFLICT: invalid letter cell')
            # Private ownership has already won above. A source cannot supply a wire name.
            if defaults is not None and not unit.author and v.bank not in _WRITABLE and 'erh.' + v.bank in _ERH:
                return v._replace(bank='erh.' + v.bank, indices=axes)
            return v._replace(indices=axes)
        if is_dataclass(v):
            if method_names and isinstance(v, Method) and id(v) in method_names:
                # Keep the original expression in place (including lazy arms).
                name, pairs = method_names[id(v)]
                if any(pos >= len(v.args) or id(v.args[pos]) != identity for pos, identity in pairs):
                    raise ValueError('SPEC_CONFLICT: changed shared REF argument')
                dropped = dict(pairs)
                args = tuple(a for pos, a in enumerate(v.args) if pos not in dropped) if pairs else v.args
                return replace(v, name=name, args=rewrite(args))
            return replace(v, **{f.name: rewrite(getattr(v, f.name)) for f in fields(v) if f.init})
        if isinstance(v, tuple):
            items = tuple(map(rewrite, v))
            if hasattr(v, '_fields'):
                return type(v)(*items)
            if type(v) is not tuple and items != v:
                from .compiler import BareTextPair
                from .terms import BareActuals, BareFirst, FormArgs
                if type(v) is BareActuals:
                    return BareActuals(items, v.bare, v.indexed)
                if type(v) in (BareFirst, BareTextPair, FormArgs):
                    return type(v)(items)
                raise ValueError('SPEC_CONFLICT: unresolved private argument binding')
            return items if type(v) is tuple else v
        return v

    params = []
    ops = []
    for p in unit.params:
        if canonical_key(p.dest.bank) in ref_positions:
            # Reserve the signature position, but never copy an element or a
            # runtime handle into the local. The entry bind owns the alias.
            p = p._replace(dest=Slot('LOCAL', (high['LOCAL'],)))
            high['LOCAL'] += 1
        elif (boot22 and not unit.private and len(unit.params) == 1 and p.default is None and type(p.dest) is Slot
              and (unit.method and unit.returns == 'int' and p.dest == Slot('TARGET', (0,))
                   and array_sizes.get('TARGET') == 300
                   or not unit.method and p.dest == Slot('PLAYER', (0,)) and array_sizes.get('PLAYER') == 200)):
            # E evaluates the argument in the caller, then assigns the actual
            # variable once on entry. PLAYER has no general write capability.
            incoming = take('LOCAL')
            if unit.method:
                ops.append(Op('store', Store(p.dest, incoming), unit.header))
            else:
                from .w3_boot22_io_gfx import PLAYER_INPUT
                ops.append(Op(PLAYER_INPUT, incoming, unit.header))
            p = _RoleInput(incoming, None)
        else:
            p = rewrite(p)
        params.append(p)
    params = tuple(params)
    if (any(not isinstance(p.dest, Slot) or p.default is None and type(p) is not _RoleInput
            and i not in ref_positions.values() for i, p in enumerate(params, 1))
            or len({p.dest for p in params}) != len(params)):
        raise ValueError('SPEC_CONFLICT: non-value private parameter')

    def put(cell, rhs):
        if is_text(cell) != is_text(rhs):
            raise ValueError('SPEC_CONFLICT: frame vector element type')
        ops.append(Op('string-store', TextStore(cell, rhs), op.at) if is_text(cell)
                   else Op('store', Store(cell, rhs), op.at))

    def save(rhs):
        temp = take('LOCALS' if is_text(rhs) else 'LOCAL')
        put(temp, rhs)
        return temp

    def frame_scalar(cell):
        return type(cell) is Slot and cell.indices == (0,) and canonical_key(cell.bank) in bound_names

    if hosted and unit.ops:
        # Keep the signature by value. Install seeds before copying the actuals
        # once, outside all source labels and loop back edges.
        op = unit.ops[0]
        for key, (d, _, text) in declarations.items():
            if key in hosted:
                for j, x in enumerate(d.initial):
                    if x:
                        cell = host_cell(key, (j,))
                        ops.append(Op(cell.bank + '.seed', (*cell.indices, Literal(x) if text else x), op.at))
        bound = []
        for param in params:
            cell = param.dest
            if cell.bank.startswith('frame.'):
                if any(type(i) is not int for i in cell.indices):
                    raise ValueError('SPEC_CONFLICT: indexed frame parameter')
                bank = 'LOCALS' if is_text(cell) else 'LOCAL'
                actual = Slot(bank, (high[bank],))
                high[bank] += 1
                put(cell, actual)
                param = param._replace(dest=actual)
            bound.append(param)
        params = tuple(bound)

    def bulk(action, name, args, *others):
        wire = '.'.join(('bulk', action, name, *others))
        shape = _bulk_signature(wire)
        if (not shape or any(canonical_key(n) in frame_names for n in (name, *others))
                or shape[0] != tuple(2 if is_text(a) else 1 for a in args)):
            raise ValueError('SPEC_CONFLICT: whole-bank shape ' + wire)
        ops.append(Op(wire, rewrite(args), op.at))

    for i, op in enumerate(unit.ops):
        v = op.value
        if indexed_args:
            window = windows.get(i)
        if (op.kind == 'get-millisecond' and op == Op('get-millisecond', None, op.at)
                and defaults is not None and not unit.author and w3_boot22_arrays.native(symbols)
                and 'RESULT' not in bound_names and not _index_shadowed('RESULT', symbols)
                and not _index_shadowed('GETMILLISECOND', symbols)):
            # E's integer METHOD instruction assigns the sampled value to RESULT:0.
            ops.append(Op('store', Store(Slot('RESULT', (0,)), Builtin('GETMILLISECOND', ())), op.at))
            continue
        if list_method and op.kind == 'array-shift':
            # These shifts must mutate the caller's three filter columns in order.
            head = v[0]
            banks = _LIST_METHODS['build_filter'][3]
            if (unit.name != 'build_filter' or not 978 <= op.at.line <= 980
                    or shared_fields.get(head.bank) != 'erh.' + banks[op.at.line - 978]
                    or type(head) is not BareTextSlot or v != (BareTextSlot(head.bank, (0,)), -1, Literal(''), Slot('CNT', (0,)))):
                raise ValueError('SPEC_CONFLICT: list REF shift')
            v = (head._replace(bank=banks[op.at.line - 978]), *v[1:])
            op = op._replace(value=v)
        if (boot22 and op.kind in ('array-shift', 'swap-int', 'swap-text', 'copy-array', 'split-text')
                and w3_boot22_arrays.emit(op, sym=symbols, defaults=array_sizes, declarations=declarations,
                    hosted=hosted, vector=vector, checked_erh=checked_erh, rewrite=rewrite, save=save,
                    fresh=lambda: take('LOCAL'), put=put, ops=ops)):
            continue
        if defaults is not None and not unit.author and op.kind in ('print-data', 'print-data-line'):
            # Compact DATAFORM rows are individual choices, not one DATALIST.
            op = op._replace(kind='data-groups-line' if op.kind == 'print-data-line' else 'data-groups')
            v = DataGroups(tuple((row,) for row in v), None)
        if (not unit.author and op.kind in ('text-store', 'string-store') and isinstance(v, TextStore)
                and len(v.dest.indices) == 1 and isinstance(v.dest.indices[0], PostIncrementIndex)):
            # REF text SET carries a dedicated lexical axis. Keep the effect in
            # the address: the existing frame SET splitter captures the RHS first.
            counter = v.dest.indices[0].counter
            dst, idx = canonical_key(v.dest.bank), canonical_key(counter.bank)
            if (dst not in ref_positions or idx not in ref_positions or type(counter) is not Slot
                    or counter.indices != (0,) or is_text(counter) or hosted[idx][0] != 'frame.d.i'
                    or hosted[dst][0] != 'frame.d.s' or len(hosted[idx][2]) != 1):
                raise ValueError('SPEC_CONFLICT: unbound REF postfix destination')
            cell = host_cell(idx, counter.indices)
            axis = Index(Builtin(cell.bank + '.postinc', cell.indices))
            v = v._replace(dest=v.dest._replace(indices=(axis,)))
        if defaults is not None and not unit.author and unit.method and op.kind == 'debug-format-line':
            # As in E, a disabled debug print does not evaluate the interpolation.
            ops.append(Op('if', Builtin('debug.enabled', ()), op.at))
            ops.append(op._replace(value=rewrite(v)))
            ops.append(Op('end', None, op.at))
            continue
        if (boot22 and op.kind == 'gdispose' and type(v) is Slot and canonical_key(v.bank) not in bound_names
                and 'COUNT' not in bound_names
                and w3_boot22_arrays.bounded_disposal(unit.ops, i, checked_erh, symbols, declarations)):
            ops.append(op._replace(value=save(rewrite(v))))
            continue
        if (boot22 and op.kind == 'gdraw-sprite' and len(v) == 2 and frame_scalar(v[0])
                and type(v[1]) is SharedTextSlot and canonical_key(v[1].bank) in hosted
                and len(v[1].indices) == 1 and isinstance(v[1].indices[0], Index)
                and frame_scalar(v[1].indices[0].value)):
            # E checks the drawing mode and destination before fetching the
            # indexed name. GCREATED has that same prefix and the same result
            # for an absent image. No script callback may intervene.
            gid = save(rewrite(v[0]))
            created = save(Builtin('GCREATED', (gid,)))
            ops.append(Op('if', created, op.at))
            name = save(rewrite(v[1]))
            ops.append(op._replace(value=(gid, name)))
            ops.append(Op('else', None, op.at))
            put(Slot('RESULT', (0,)), created)
            ops.append(Op('end', None, op.at))
            continue
        if op.kind in GRAPHICS and graphics_operands(op.kind, v)[1].endswith('m'):
            matrix = v[-1]
            key = canonical_key(matrix.bank) if type(matrix) is Slot else None
            if (key not in hosted or key not in declarations or type(declarations[key][0]) is not PrivateMatrix
                    or len(matrix.indices) != 2 or not all(type(i) is int for i in matrix.indices)):
                raise ValueError('SPEC_CONFLICT: graphics private integer matrix')
            row, col = matrix.indices
            # Check both original axes before flattening. A linear end offset
            # alone would allow a short row to wrap into the next one.
            cells = tuple(host_cell(key, (row + x, col + y)) for x in range(5) for y in range(5))
            ops.append(op._replace(value=(*rewrite(v[:-1]), cells)))
            continue
        if (op.kind == 'swap-int' and defaults is not None and not unit.author
                and len(v) == 2 and all(type(cell) is Slot and len(cell.indices) == 1
                    and canonical_key(cell.bank) in hosted and hosted[canonical_key(cell.bank)][0].endswith('.i')
                    and stable_index(cell) for cell in v)):
            # Pin both lvalues before the first store, including when an axis
            # reads the cell being exchanged. Both reads check bounds first.
            pair = []
            for cell in v:
                bound = host_cell(canonical_key(cell.bank), cell.indices)
                number, size, axis = bound.indices
                if isinstance(axis, Index):
                    bound = bound._replace(indices=(number, size, Index(save(axis.value))))
                pair.append(bound)
            w3_boot22_arrays.swap_cells(*pair, save, put)
            continue
        if op.kind == 'integer-list-store' and hosted and not unit.author:
            dest, values = v
            key = canonical_key(dest.bank)
            prefix = []
            if key in hosted:
                bank, _, shape = hosted[key]
                if not bank.endswith('.i') or not all(type(a) is int for a in dest.indices):
                    raise ValueError('SPEC_CONFLICT: integer list bounds')
            elif key in frame_names:
                raise ValueError('SPEC_CONFLICT: non-writable integer list')
            elif dest.bank == 'RESULT' and symbols and not symbols.has_shared('RESULT'):
                bank, shape = 'RESULT', (defaults.get('RESULT'),)
            else:
                bank = 'erh.' + dest.bank
                field = _ERH.get(bank)
                if (not field or field.kind != 'int' or bank not in _WRITABLE
                        or dest.bank in _WRITABLE or not checked_erh or not checked_erh(bank)):
                    raise ValueError('CAPABILITY_DENIED: unbound integer list ' + dest.bank)
                if field.chara:
                    # The character number is not part of the vector extent.
                    # The ordinary cell port checks the live roster before use.
                    if (not boot22 or field.second is not None or len(dest.indices) != 2
                            or type(dest.indices[0]) is not int or not 0 <= dest.indices[0] < 2**31):
                        raise ValueError('SPEC_CONFLICT: integer list character')
                    prefix.append(dest.indices[0])
                shape = tuple(n for n in (field.size, field.second, field.third) if n is not None)
            if (type(dest) is not Slot or is_text(dest) or len(dest.indices) != len(shape) + len(prefix)
                    or type(shape[-1]) is not int or type(dest.indices[-1]) is not int or dest.indices[-1] < 0
                    or not 2 <= len(values) <= shape[-1] - dest.indices[-1]):
                raise ValueError('SPEC_CONFLICT: integer list bounds')
            # SP_SET evaluates the complete RHS, then resolves the row once.
            # Write ordinary checked cells only, never grant a whole-bank port.
            items = [x if type(x) is int else save(rewrite(x)) for x in values]
            for axis, length in zip(dest.indices[len(prefix):-1], shape):
                if type(axis) is int and 0 <= axis < length:
                    prefix.append(axis)
                elif isinstance(axis, Index) and type(axis.value) is Slot and not is_text(axis.value):
                    prefix.append(Index(save(rewrite(axis.value))))
                else:
                    raise ValueError('SPEC_CONFLICT: integer list row')
            for j, item in enumerate(items, dest.indices[-1]):
                axes = (*prefix, j)
                put(host_cell(key, axes) if key in hosted else Slot(bank, axes), item)
            continue
        # Only consume whole-bank identities here. Unrelated host operations
        # retain their identities and still require their own lowering/grant.
        if op.kind in ('clear-array', 'clear-text', 'fill', 'fill-row'):
            name = v.dest.bank if isinstance(v, RowFill) else v.bank if isinstance(v, Fill) else v
            if roster and name in shared_fields:
                if op.kind != 'clear-array' or op.at.line != 12:
                    raise ValueError('SPEC_CONFLICT: roster whole-bank clear')
                bulk('set0', 'CHRLIST', (0,))
                continue
            if isinstance(name, str) and canonical_key(name) in frame_names:
                bounded = isinstance(v, RowFill) and (v.start is not None or v.end is not None)
                key = canonical_key(name)
                if key in hosted and len(hosted[key][2]) == 2 and not unit.author:
                    # A whole private matrix VARSET covers the complete backing
                    # store. Do not treat a matrix as a vector in other operations.
                    if isinstance(v, RowFill) and (bounded or is_text(v.dest) or len(v.dest.indices) != 2
                                                   or any(type(a) is not int for a in v.dest.indices)):
                        raise ValueError('SPEC_CONFLICT: frame matrix fill head')
                    first = host_cell(key, (0, 0))
                    if isinstance(v, RowFill):
                        host_cell(key, v.dest.indices)
                    rhs = rewrite(v.value) if isinstance(v, (Fill, RowFill)) else 0
                    if op.kind == 'clear-text' or is_text(rhs):
                        raise ValueError('SPEC_CONFLICT: frame matrix fill type')
                    ops.append(Op(first.bank + '.fill', (*first.indices, first.indices[1], rhs), op.at))
                    continue
                cells = vector(name)
                if isinstance(v, RowFill):
                    if is_text(v.dest) != is_text(cells[0]):
                        raise ValueError('SPEC_CONFLICT: frame fill head')
                    if v.dest.indices != (0,):
                        key = canonical_key(name)
                        if (unit.author or bounded or key not in declarations or key not in hosted
                                or hosted[key][0] != 'frame.d.i' or key in ref_positions
                                or v.dest.indices != (Index(Slot('LOCAL', (0,))),)):
                            raise ValueError('SPEC_CONFLICT: frame fill head')
                        # E binds the live head first. An unbounded non-character
                        # VARSET still fills [0, length), not [head, length).
                        save(rewrite(v.dest.indices[0].value))
                if bounded:
                    if type(v.start) is not int or type(v.end) is not int or not 0 <= v.start < v.end <= len(cells):
                        raise ValueError('SPEC_CONFLICT: frame fill bounds')
                    cells = cells[v.start:v.end]
                rhs = rewrite(v.value) if isinstance(v, (Fill, RowFill)) else Literal('') if is_text(cells[0]) else 0
                if canonical_key(name) in hosted:
                    first = cells[0]
                    if is_text(first) != is_text(rhs):
                        raise ValueError('SPEC_CONFLICT: frame fill type')
                    ops.append(Op(first.bank + '.fill', (*first.indices, len(cells), rhs), op.at))
                    continue
                if type(rhs) not in (int, Literal):
                    rhs = save(rhs)
                for cell in cells:
                    put(cell, rhs)
                continue
            # A bare matrix reset and its explicit-zero spelling both use
            # E's whole-bank fill. A RowFill still owns its live axes.
            if (defaults is not None and not unit.author and not isinstance(v, RowFill)
                    and f'fill.0.erh.{name}' in _FILLS):
                name = 'erh.' + name
                if checked_erh and not checked_erh(name):
                    raise ValueError('CAPABILITY_DENIED: unbound matrix fill')
            if defaults is not None and not unit.author and isinstance(name, str) and f'fill.0.{name}' in _FILLS:
                text = name in _TEXT_READS
                rhs = v.value if isinstance(v, (Fill, RowFill)) else Literal('') if text else 0
                bounds = ()
                if isinstance(v, RowFill):
                    if v.dest.indices != (0,) or is_text(v.dest) != text or v.start is None and v.end is not None:
                        raise ValueError('SPEC_CONFLICT: host fill head')
                    bounds = tuple(x for x in (v.end, v.start) if x is not None)
                if is_text(rhs) != text or any(map(is_text, bounds)):
                    raise ValueError('SPEC_CONFLICT: host fill type')
                # E binds the head, evaluates end, start, value, then validates
                # the range. No scalar SET expansion or synthetic RESULT write.
                ops.append(Op(f'fill.{len(bounds)}.{name}', rewrite((*bounds, rhs)), op.at))
                continue
            if defaults is not None and not unit.author and isinstance(name, str):
                bounds = tuple(x for x in (v.end, v.start) if x is not None) if isinstance(v, RowFill) else ()
                action = 'set' + str(len(bounds))
                if bank := _bulk_bank(name, action):
                    axes = bulk_axes(v.dest if isinstance(v, RowFill) else Slot(name, (0,)), action)
                    rhs = v.value if isinstance(v, (Fill, RowFill)) else Literal('') if bank in _TEXT_READS else 0
                    if name == 'CHILDNAME' and (not boot22 or not checked_erh or not checked_erh(bank)
                                                or axes[1] != 0 or rhs != Literal('')):
                        raise ValueError('CAPABILITY_DENIED: invalid child name reset')
                    bulk(action, name, (*axes, *bounds, rhs))
                    continue
        if defaults is not None and not unit.author:
            if op.kind == 'character-column':
                head, column, rhs, *tail = v
                # CVARSET consumes a bank, not an indexed character cell. Only
                # the native implicit head may disappear. Never slide an end
                # into an omitted start or evaluate a live RHS before bounds.
                if (type(head) is not Slot or head.indices != ('TARGET', 0) or len(tail) > 2
                        or tail and (tail[0] is None or type(rhs) is not int)):
                    raise ValueError('SPEC_CONFLICT: character column head or bounds')
                bounds = tuple(x for x in tail if x is not None)
                if head.bank == 'M_CFLAG' and (bounds or type(rhs) is not int or rhs != 0):
                    raise ValueError('CAPABILITY_DENIED: nonzero or ranged column reset')
                bulk('column' + str(len(bounds)), head.bank, (column, *bounds, rhs))
                continue
            if isinstance(v, RemoveArray) and canonical_key(v.bank) not in frame_names:
                bulk('remove', v.bank, (v.start, v.count))
                continue
            if op.kind in ('array-shift', 'array-sort', 'row-remove') and canonical_key(v[0].bank) not in frame_names:
                head, a, b, *tail = v
                axes = bulk_axes(head)
                if op.kind == 'array-shift':
                    if not a or len(tail) == 2 and (type(tail[1]) is not int or tail[1] <= 0):
                        raise ValueError('SPEC_CONFLICT: lazy shift fill')
                    bulk('shift' + str(len(tail)), head.bank, (*axes, a, *tail, b))
                elif op.kind == 'row-remove':
                    bulk('remove', head.bank, (*axes, a, b))
                else:
                    bounds = (b,) if tail[0] is None else (b, tail[0])
                    bulk(('desc' if a == 'BACK' else 'asc') + str(len(bounds)), head.bank, (*axes, *bounds))
                continue
            if op.kind == 'sort-vectors' and any(canonical_key(n) in frame_names for n in v):
                keys, values = map(canonical_key, v)
                if (keys == values or any(k not in hosted or k in ref_positions for k in (keys, values))):
                    raise ValueError('SPEC_CONFLICT: paired sort owner')
                key_bank, source, key_shape = hosted[keys]
                bank, target, shape = hosted[values]
                # Same lifetime and extent, two owned vectors. A callee may
                # have populated them through REF before this instruction.
                if (key_bank != bank[:-1] + 'i' or len(shape) != 1 or shape != key_shape or not 1 <= shape[0] <= 1000
                        or not 2 < source < 512 or not 2 < target < 512):
                    raise ValueError('SPEC_CONFLICT: paired sort shape')
                put(Slot('RESULT', (0,)), Builtin(bank + '.msort', (target, shape[0], source)))
                continue
            if op.kind in ('copy-array', 'sort-vectors') and all(canonical_key(n) not in frame_names for n in v):
                if isinstance(v, CopyArray):
                    bulk('copy', v.dest, (), v.source)
                else:
                    bulk('msort', v[0], (), v[1])
                continue
        if isinstance(v, CopyArray) and any(canonical_key(name) in frame_names for name in v):
            source = vector(v.source)
            if (canonical_key(v.source) in ref_positions and v.dest == 'RESULTS' and v.dest not in frame_names
                    and defaults.get(v.dest) == 200 and is_text(source[0])):
                # VariableEvaluator.CopyArray writes min(src,dst) cells in
                # ascending order and leaves the remaining result cells alone.
                dest = (Slot(v.dest, (j,)) for j in range(defaults[v.dest]))
            else:
                dest = vector(v.dest)
                if len(source) != len(dest) and not any(canonical_key(n) in ref_positions for n in v):
                    raise ValueError('SPEC_CONFLICT: frame copy shape')
            for cell, rhs in zip(dest, source):
                put(cell, rhs)
            continue
        if op.kind == 'qol-sort':
            from .w3_f0d1 import sort_operands
            put(Slot('RESULT', (0,)), sort_operands(unit, op, hosted, ref_positions, rewrite))
            continue
        if op.kind == 'html-tag-split' and hosted and type(v) is tuple and len(v) == 3:
            source, bank, counter = v
            key = canonical_key(bank)
            if (key not in hosted or not hosted[key][0].endswith('.s') or not is_text(source)
                    or not isinstance(counter, Slot) or is_text(counter) or any(type(i) is not int for i in counter.indices)
                    or canonical_key(counter.bank) not in frame_names):
                raise ValueError('SPEC_CONFLICT: unbound html split destination')
            first = host_cell(key, (0,))
            count = rewrite(counter)
            total = Slot('LOCAL', (high['LOCAL'],))
            high['LOCAL'] += 1
            ops.append(Op(first.bank + '.html', (*first.indices[:2], rewrite(source), total), op.at))
            put(count, total)
            continue
        if isinstance(v, SplitText) and canonical_key(v.dest) == split_view:
            count = rewrite(v.count) if v.count is not None else Slot('RESULT', (0,))
            if not isinstance(count, Slot) or is_text(count) or any(type(a) is not int for a in count.indices):
                raise ValueError('SPEC_CONFLICT: split view count')
            view_text = save(rewrite(v.text))
            separator = save(rewrite(v.delimiter))
            # String.Split(string[], None) ignores an empty separator. A string
            # longer than the snapshot cannot occur in it. Keep even RAND:1 live.
            view_separator = save(TextChoice(Expr('==', (separator, Literal(''))),
                                             Expr('+', (view_text, Literal(':'))), separator))
            total = Slot('LOCAL', (high['LOCAL'],))
            high['LOCAL'] += 1
            # Count-only service: one scalar output. E returns the full field
            # count independently of storage capacity. No frame.split or fill.
            ops.append(Op('host.split_count', (view_text, view_separator, 1, total), op.at))
            put(count, total)
            continue
        if isinstance(v, SplitText) and canonical_key(v.dest) in frame_names:
            cells = vector(v.dest)
            dynamic = type(v.delimiter) is not Literal or not v.delimiter.text
            if (not is_text(cells[0]) or not is_text(v.text) or not is_text(v.delimiter)
                    or dynamic and (defaults is None or unit.author or unit.name == 'split_single'
                                    or canonical_key(v.dest) not in hosted)):
                raise ValueError('SPEC_CONFLICT: frame split type or delimiter')
            count = rewrite(v.count) if v.count is not None else Slot('RESULT', (0,))
            if not isinstance(count, Slot) or is_text(count) or any(type(i) is not int for i in count.indices):
                raise ValueError('SPEC_CONFLICT: frame split count')
            # A borrowed destination may alias either input. Snapshot both before writing the count.
            text = save(rewrite(v.text))
            delimiter = v.delimiter
            if dynamic:
                sep = save(rewrite(delimiter))
                delimiter = save(TextChoice(Expr('==', (sep, Literal(''))), Expr('+', (text, Literal(':'))), sep))
            total = Slot('LOCAL', (high['LOCAL'],))
            high['LOCAL'] += 1
            ops.append(Op('host.split_count', (text, delimiter, len(cells), total), op.at))
            put(count, total)
            if canonical_key(v.dest) in hosted:
                first = cells[0]
                ops.append(Op(first.bank + '.split', (*first.indices[:2], text, delimiter), op.at))
                continue
            for j, cell in enumerate(cells):
                item = Builtin('SPLIT_ITEM', (text, v.delimiter, j, len(cells)))
                put(cell, TextChoice(Expr('>', (total, j)), item, cell))
            continue
        if op.kind == 'array-sort' and isinstance(v[0], Slot) and canonical_key(v[0].bank) in frame_names:
            head, direction, start, count = v
            key = canonical_key(head.bank)
            if not unit.author and key in hosted:
                bank, number, shape = hosted[key]
                # The declared bank supplies the element kind. E narrows start
                # before evaluating an explicit count. Never move an effect
                # across that check or confuse omitted length with zero.
                if (head.indices != (0,) or len(shape) != 1 or not 1 <= shape[0] <= 1000
                        or direction not in ('FORWARD', 'BACK') or is_text(start)
                        or count is not None and (is_text(count) or not stable_index(count))):
                    raise ValueError('SPEC_CONFLICT: frame sort head')
                args = (number, shape[0], int(direction == 'BACK'), rewrite(start))
                if count is not None:
                    args += (rewrite(count),)
                ops.append(Op(bank + ('.sortrest' if count is None else '.sort'), args, op.at))
                continue
            cells = vector(head.bank)
            if (head.indices != (0,) or is_text(cells[0]) or is_text(head) or direction not in ('FORWARD', 'BACK')
                    or type(start) is not int or count is not None and type(count) is not int):
                raise ValueError('SPEC_CONFLICT: frame sort head')
            end = len(cells) if count is None else start + count
            if not 0 <= start < end <= len(cells) or end - start > 16:
                raise ValueError('SPEC_CONFLICT: frame sort bounds')
            # Bounded adjacent exchanges; use only signed comparisons and frame writes.
            compare = '>' if direction == 'FORWARD' else '<'
            for stop in range(end - 1, start, -1):
                for j in range(start, stop):
                    left, right = cells[j:j+2]
                    ops.append(Op('if', Expr(compare, (left, right)), op.at))
                    temp = save(left)
                    put(left, right)
                    put(right, temp)
                    ops.append(Op('end', None, op.at))
            if end == start + 1:
                put(cells[start], cells[start])
            continue
        if (isinstance(v, RemoveArray) and canonical_key(v.bank) in frame_names
                or op.kind == 'array-shift' and isinstance(v[0], Slot) and canonical_key(v[0].bank) in frame_names):
            if isinstance(v, RemoveArray):
                key = canonical_key(v.bank)
                if key in hosted and not unit.author:
                    # A fixed owner and capacity, never an address from the caller.
                    # E narrows start/count once and handles zero and clipped tails.
                    first = host_cell(key, (0,))
                    if is_text(v.start) or is_text(v.count):
                        raise ValueError('SPEC_CONFLICT: array removal type')
                    ops.append(Op(first.bank + '.remove', (*first.indices[:2], rewrite(v.start), rewrite(v.count)), op.at))
                    continue
                cells = vector(v.bank)
                start = v.start
                if (type(start) is not int or type(v.count) is not int or v.count <= 0
                        or not 0 <= start < start + v.count <= len(cells)):
                    raise ValueError('SPEC_CONFLICT: frame removal bounds')
                shift, fill = -v.count, Literal('') if is_text(cells[0]) else 0
            else:
                head, shift, fill, *tail = v
                cells = vector(head.bank)
                start = tail[0] if tail else 0
                if (head.indices != (0,) or is_text(head) != is_text(cells[0]) or len(tail) > 1
                        or type(start) is not int or not 0 <= start < len(cells) or type(shift) is not int
                        or not 0 < abs(shift) <= len(cells) - start):
                    raise ValueError('SPEC_CONFLICT: frame shift bounds')
                fill = save(rewrite(fill))
            # Move toward the vacated end, never read an already overwritten cell.
            order = range(start, len(cells))
            for j in (reversed(order) if shift > 0 else order):
                put(cells[j], cells[j-shift] if j-shift in order else fill)
            continue
        if (isinstance(v, (Store, TextStore)) and canonical_key(v.dest.bank) in declarations
                and canonical_key(v.dest.bank) not in hosted
                and any(type(i) is not int for i in v.dest.indices)):
            axis, cells = address(v.dest)
            if len(cells) > 64:
                raise ValueError('SPEC_CONFLICT: oversized indexed frame write')
            if op.kind not in ('store', 'character-update', 'text-store', 'string-store', 'append-text'):
                raise ValueError('SPEC_CONFLICT: unsupported indexed store')
            # SET evaluates the RHS before binding its target. Capture it once,
            # even when it reads the same vector or the checked lookup faults.
            bank = cells[0].bank
            temp = Slot(bank, (high[bank],))
            high[bank] += 1
            rhs = rewrite(v.value)
            if isinstance(v, TextStore):
                capture = Op('string-store', TextStore(temp, rhs), op.at)
            else:
                capture = Op('store', Store(temp, rhs), op.at)
            select = Op('select', _private_selector(axis, len(cells)), op.at)
            update = op.kind == 'append-text' or getattr(v, 'operator', '=') != '='
            ops.extend((select,) if update else (capture, select))
            for j, cell in enumerate(cells):
                ops.append(Op('case', (Literal(str(j)),), op.at))
                ops.append(op._replace(value=v._replace(dest=cell, value=rhs if update else temp)))
            ops.append(Op('end-select', None, op.at))
            continue
        value = rewrite(v)
        if (defaults is not None and not unit.author and op.kind == 'store' and type(value) is Store
                and value.operator in ('+=', '-=', '*=', '/=', '%=') and type(value.dest) is Slot
                and value.dest.bank in ('frame.d.i', 'frame.s.i') and isinstance(value.dest.indices[-1], Index)):
            # A fixed by-value ARG or a relocated scalar LOCAL cannot be
            # changed by a nested callee. Do not extend this to static banks,
            # REF axes, or an expression that mutates the caller's ARG itself.
            axis = value.dest.indices[-1].value
            if (type(axis) is Slot and axis.bank in ('ARG', 'LOCAL') and len(axis.indices) == 1
                    and type(axis.indices[0]) is int and not any(isinstance(x, PostIncrementIndex)
                        or isinstance(x, Expr) and x.op in ('predec', '++', '--') for x in _private_terms(value.value))):
                dest = value.dest._replace(indices=(*value.dest.indices[:-1], Index(save(axis))))
                value = Store(dest, Expr(value.operator[:-1], (dest, value.value)))
        if isinstance(value, Counted) and (not isinstance(value.counter, Slot) or
                value.counter.bank.startswith('frame.') and any(type(i) is not int for i in value.counter.indices)):
            raise ValueError('SPEC_CONFLICT: dynamic private counter')
        ops.append(op._replace(value=value))
    _prove_static_cells(params, ops, static)
    # W2 clears frame slots, then binds the actuals. Never overwrite a parameter
    # with its declaration initializer. Anchor generated stores to the first op;
    # declaration origins stay with the first executable statement when
    # a formal's own declaration is the source of a generated bind.
    for p in params:
        initial.pop(p.dest, None)
    if initial and ops:
        at = ops[0].at
        ops[:0] = [Op('string-store', TextStore(cell, Literal(x)), at) if type(x) is str
                   else Op('store', Store(cell, x), at) for cell, x in initial.items()]
    if loans:
        declarations_ops = []
        for key in sorted(loans):
            if target_loan and key == 'TARGET' and ops:
                declarations_ops.append(Op('frame.d.i.lend', (512, 300, 0, 0), unit.header))
                continue
            if key not in hosted or not ops:
                raise ValueError('SPEC_CONFLICT: no loan owner')
            bank, number, shape = hosted[key]
            size = host_cell(key, (0,) * len(shape)).indices[1]
            position = ref_positions.get(key, 0)
            at = ops[0].at
            if card_loan and key == dummy:
                at = unit.header
            elif (unit.name, key, position) in (('card_trigger', 'MOD_VALUE', 2),
                                                ('make_chara_list', 'CHARA_LIST', 3),
                                                ('qol_sort_list', 'CHARA_LIST', 2)):
                at = declarations[key][0].at
            declarations_ops.append(Op(bank + ('.bind' if position else '.lend'),
                                       (number, size, shape[1] if len(shape) == 2 else 0, position), at))
        ops[:0] = declarations_ops
    return replace(unit, params=params, ops=tuple(ops), private=tuple(persistent))


def _suspending(programs):
    # Only procedure Call may suspend transitively; expression calls are pure.
    from collections import defaultdict
    parents, waits = defaultdict(set), set()
    for p in programs:
        for node in p.nodes:
            if node.tag == 4:
                waits.add(p.block)
            elif node.tag == 7:
                parents[node.value.target.block].add(p.block)
    pending = list(waits)
    while pending:
        for parent in parents[pending.pop()] - waits:
            waits.add(parent)
            pending.append(parent)
    return waits


def _form_values(args, steps):
    # ConvertArg binds by position. An interior omission must survive until
    # _Body.call selects that target's own default; only extra tail args drop.
    if (len(steps) < len(args) or any(s != 'default' for s in steps[len(args):])
            or 'drop' in steps and any(s != 'drop' for s in steps[steps.index('drop'):])
            or any((v is None) != (s == 'default') for v, s in zip(args, steps) if s != 'drop')):
        raise ValueError('SPEC_CONFLICT: unsupported procedure conversion')
    return tuple(Builtin('TOSTR', (v,)) if s == 'text' else v
                 for v, s in zip(args, steps) if s != 'drop')


def _closed_unit(unit, targets, ordered):
    # A bound, absent, literal TRY with no argument evaluation falls through.
    # Keep a real control edge and its source even if this is the only statement.
    from .compiler import Op, RESTART_WORDS
    from .terms import BorrowedIntVector, BorrowedTextVector, FormCall
    ops, catches = [], []
    # Forward destinations are zero-based source op indices. Pin them before
    # expanding any site. RESTART enters after frame setup, not at the Call.
    points = {}
    if ordered and not unit.author:
        for i, row in enumerate(unit.ops):
            if row.kind == 'forward':
                if type(row.value) is not int or not i < row.value < len(unit.ops):
                    raise ValueError('SPEC_CONFLICT: invalid forward target')
                points[row.value] = f':source:{row.value}'
            elif row.kind in RESTART_WORDS:
                points[0] = ':source:0'
    for index, op in enumerate(unit.ops):
        if index in points:
            ops.append(Op('local-point', points[index], op.at))
        if ordered and not unit.author and (op.kind == 'forward' or op.kind in RESTART_WORDS):
            ops.append(Op('local-edge', points[op.value if op.kind == 'forward' else 0], op.at))
            continue
        if ordered and not unit.author and op.kind == 'local-anchor':
            ops.append(op._replace(kind='local-point'))
            continue
        # () on a nullary site means live host dispatch. A nonempty table
        # is closed even if every arm is nullary: private book targets and
        # per-target defaults cannot be looked up in the public dictionary.
        plain_try = op.kind in ('try-form', 'try-form-args')
        optional = (op.kind in ('try-form-args', 'try-catch-form-args') or
                    op.kind in ('try-form', 'try-catch-form') and bool(op.routes))
        jump = op.kind in ('try-catch-jump-form', 'try-catch-jump-form-args')
        if jump or op.kind in ('try-catch-form', 'try-catch-form-args'):
            catches.append(jump or optional)
        if ordered and (jump or optional or op.kind == 'call-form' and op.routes
                        or op.kind in ('call-form-args', 'call-compound-args') and op.routes and isinstance(op.value, FormCall)):
            if op.routes is None or unit.author:
                raise ValueError('SPEC_CONFLICT: unlinked procedure form')
            from .gates import _fold
            if len({_fold(n) for n, _ in op.routes}) != len(op.routes):
                raise ValueError('SPEC_CONFLICT: ambiguous procedure form')
            form, args = op.value if isinstance(op.value, FormCall) else (op.value, ())
            if optional and any(isinstance(a, (BorrowedIntVector, BorrowedTextVector)) for a in args):
                raise ValueError('SPEC_CONFLICT: indirect frame borrow')
            # SELECT samples the full key before evaluating any actual. Only
            # the selected arm calls a statically re-resolved, typed target.
            ops.append(Op('select', Builtin('TOUPPER', (form,)), op.at, routes=op.routes))
            # SELECT normally skips sibling arms. A successful TRYCCALLFORM
            # must run the same success body whichever typed arm matched.
            join = (optional and not plain_try and index + 1 < len(unit.ops)
                    and unit.ops[index + 1].kind != 'catch' and sum(s not in (None, ('deny-tier2',)) for _, s in op.routes) > 1)
            if join:
                hit = f':form-hit:{index}'
                last = next(n for n, s in reversed(op.routes) if s not in (None, ('deny-tier2',)))
            # Share only immutable operand recipes, not evaluated values. Keep
            # one CASE record per key even for tables larger than a v1 page.
            recipes = {}
            # A trailing refusal must not capture the shared TRYCCALLFORM success body.
            rows = op.routes
            if optional and not plain_try and op.at in TIER_OWNERS:
                rows = sorted(rows, key=lambda row: row[1] != ('deny-tier2',))
            for name, steps in rows:
                if steps is None and (jump or optional):
                    continue  # ConvertArg failed: same edge as a lookup miss
                if steps == ('deny-tier2',) and optional and op.at in TIER_SEND:
                    ops.append(Op('case', (Builtin('TOUPPER', (Literal(name),)),), op.at))
                    ops.append(Op('capability-denied', name, op.at))
                    continue
                if steps not in recipes:
                    if (steps is None or any(step not in ('default', 'drop', 'pass', 'text') for step in steps)
                            or not (optional or jump) and ('text' in steps or 'drop' in steps)):
                        raise ValueError('SPEC_CONFLICT: unsupported procedure conversion')
                    # Empty steps on required callbacks are the uniform ABI.
                    recipes[steps] = _form_values(args, steps) if jump or optional or steps else args
                ops.append(Op('case', (Builtin('TOUPPER', (Literal(name),)),), op.at))
                ops.append(Op('form-jump' if jump else 'call', Call(name, recipes[steps]), op.at))
                if join:
                    ops.append(Op('local-point' if name == last else 'local-edge', hit, op.at))
            if optional and plain_try:
                ops.append(Op('end-select', None, op.at))
            elif not jump and not optional:
                ops.extend((Op('default', None, op.at), Op('host.call_missing', None, op.at),
                            Op('end-select', None, op.at)))
        elif ordered and op.kind == 'catch' and catches and catches[-1]:
            ops.append(Op('default', None, op.at))
        elif ordered and op.kind == 'end-catch' and catches and catches.pop():
            ops.append(Op('end-select', None, op.at))
        elif op.kind in ('local-retry-point', 'local-retry-edge'):
            ops.append(op._replace(kind=op.kind.replace('retry-', '')))
        elif (ordered and op.kind in ('trycall', 'tryjump') and type(op.value) is Call
                and op.routes == () and op.value.name not in targets):
            # CALL_Instruction returns before converting or evaluating actuals.
            # Missing from a filtered target set alone does not prove absence.
            ops.append(Op('try-miss', None, op.at))
        else:
            ops.append(op)
    # A literal trailer behind an unconditional top-level retry cannot execute.
    # No following label can enter the literal; retain its span on the edge.
    if (len(unit.ops) >= 2 and unit.ops[-2].kind == 'local-retry-edge' and
            ops[-1].kind == 'return' and type(ops[-1].value) is int and
            any(o.kind == 'return' for o in ops[:-2])):
        ops.pop()
    return replace(unit, ops=tuple(ops))

HEADER = Struct('<8sHHIQQQIIQ32s32s8s')
SECTION = Struct('<HHIQQII32s')
BLOCK = Struct('<IHBBQIIII32s')
ROUTE = Struct('<8I')
CATALOG = Struct('<HHI')
SOURCE = Struct('<I32sIIIQQ')
GRANT = Struct('<IIIBBHIq')
STRIDES = (64, 4, 4, 32, 8)
MAX_BLOCK = 262144
LIMIT = 171_000_000
MAGIC = b'ETWKJ001'
PUBLIC = 0xffffffff
TYPES = ('Void', 'I64', 'Text', 'Bool')


def frozen_table(name, count, digest):
    from .trace_sources import input_root
    path = input_root() / name
    raw = path.read_bytes()
    if sha256(raw).hexdigest() != digest:
        raise ValueError(f'PACK_DIGEST: frozen table drift: {path}')
    rows = list(csv.DictReader(io.StringIO(raw.decode('utf-8-sig'), newline='')))
    if len(rows) != count:
        raise ValueError(f'PACK_BOUNDS: frozen row count: {path}')
    return rows


def routing_table():
    # Recheck D1 on each import. A previous workspace's grant table must
    # never authorize bytes from a changed or unmounted INPUT_ROOT.
    rows = frozen_table('02-routing-354.csv', 354,
                        '6f8104ec36602d9468ff9f9cac6bee4320604f2e176fde9ac24840831810ecd8')
    result = {'op': {}, 'type': {}, 'builtin': {}}
    for row in rows:
        bucket = result[row['类型']]
        bucket[row['旧标签']] = (len(bucket)+1, row['归属提案'] == '仅兼容侧')
    if tuple(map(len, result.values())) != (210, 48, 96):
        raise ValueError('PACK_DECODE: D1 duplicate or invalid IDs')
    return result


def _u(n):
    return pack('<I', n)


def _signature(args, result):
    return '(' + ','.join(TYPES[k] for k in args) + ')->' + TYPES[result]


def grant_digest(grants):
    trusted = bytearray()
    for b in grants:
        for part in (b.name, b.access, _signature(b.parameters, b.result)):
            raw = part.encode('utf-8')
            trusted += _u(len(raw)) + raw
        trusted += pack('<IBBH', b.id, b.mode, b.scope, b.permission)
        if b.name in WIDE_SERVICES:
            trusted += _u(b.limit)  # Keep both older ABI digests byte-identical.
    return sha256(trusted).digest()


def _host_parts(tables):
    """Hash trusted inputs, not descriptions read out of an incoming package."""
    items = {b'abi/core': sha256(b'ETWKJ001:1.0;Say,Branch,Pool,Interact,Effect,Return,Call;'
                                 b'Void,I64,Text,Bool,Read,Local,Operator,Pure,CoreCall;op=1..23;depth=64').digest(),
             b'abi/routes': sha256(b'domain,actorNO,author,eventClass,eventKey,variant;u32le;public=ffffffff').digest()}
    split = b'abi/bindings'
    items[split] = b''
    for path, digest in tables:
        key = path.encode('utf-8')
        if key in items or len(digest) != 32:
            raise ValueError('PACK_CAPABILITY: invalid table manifest')
        items[key] = digest
    keys = sorted(items)
    prefix = b''.join(_u(len(k)) + k + items[k] for k in keys if k <= split)
    suffix = b''.join(_u(len(k)) + k + items[k] for k in keys if k > split)
    return sha256(prefix), suffix


def host_digest(tables=(), grants=()):
    digest, suffix = _host_parts(tables)
    digest.update(grant_digest(grants))
    digest.update(suffix)
    return digest.digest()


def _records(rows):
    offsets = bytearray(_u(0))
    size = 0
    for row in rows:
        size += len(row)
        offsets += _u(size)
    return _u(len(rows)) + offsets + b''.join(rows)


def _pages(rows):
    page, size = [], 8
    for row in rows:
        if not row or len(row) + 12 > MAX_BLOCK:
            raise ValueError('PACK_BOUNDS: unsplittable record')
        if size + 4 + len(row) > MAX_BLOCK:
            yield page
            page, size = [], 8
        page.append(row)
        size += 4 + len(row)
    if page:
        yield page


PARTS = ('coreBytes', 'compatBytes', 'textBytes', 'indexBytes', 'metadataBytes')


def layout_bytes(index_size, sizes, blocks):
    # Exclusive buckets: descriptors, dependencies, BOOT, roots and catalogs
    # are counted in the prefix, once. The leaves are stored block bytes.
    return dict(coreBytes=sizes[1], compatBytes=sizes[2], textBytes=sizes[3],
                indexBytes=index_size + sizes[4], metadataBytes=sum(sizes[5:]),
                prefixBytes=index_size, routeBytes=sizes[4], symbolBytes=sizes[5],
                bindingBytes=sizes[6], sourceBytes=sizes[7], blocks=blocks,
                fileBytes=index_size + sum(sizes))


def _symbol_rows(symbols):
    for n, (role, text) in enumerate(symbols, 1):
        raw = text.encode('utf-8')
        yield pack('<IBI', n, role, len(raw)) + raw


def _route_budget(metrics, expected, routes, symbols):
    """Price only unencoded keys, after sender adapters, dispatch and sharing."""
    pending = set(expected) - routes.keys()
    missing = {(role, text) for d, _, a, c, e, v in pending
               for role, text in enumerate((d, a, c, e, v), 1) if text} - symbols

    def symbol_cost(keys):
        return sum(len(_records(page)) + BLOCK.size + CATALOG.size
                   for page in _pages(_symbol_rows(sorted(keys))))

    def pages(count):
        return (count * ROUTE.size + MAX_BLOCK-1) // MAX_BLOCK

    raw = len(pending) * ROUTE.size
    descriptors = (pages(len(routes)+len(pending)) - pages(len(routes))) * (BLOCK.size + ROUTE.size)
    extra = max(0, symbol_cost(symbols | missing) - symbol_cost(symbols)) if missing else 0
    metrics.update(routeEntries=len(routes), pendingRouteKeys=len(pending), pendingRouteRecordsBytes=raw,
                   pendingRouteIndexBytes=descriptors, pendingSymbolBytes=extra,
                   pendingRouteRawBudget=raw + descriptors + extra)


def _assemble(blocks, boot, roots, catalog, caps, abi, *, metrics=None):
    """Seal independently stored pages, then descriptors, sections and directory."""
    deps, stored, descriptors = bytearray(), [], bytearray()
    offset = 448 + 64 * len(blocks) + sum(4 * len(d) for _, _, d in blocks)
    offset += len(boot) + len(roots) + len(catalog)
    index_size = offset
    sizes = [0]*8
    for number, (kind, raw, dependencies) in enumerate(blocks, 1):
        if not 0 < len(raw) <= MAX_BLOCK:
            raise ValueError(f'PACK_BOUNDS: block={number} size={len(raw)}')
        zipped = zlib.compress(raw)
        codec = int(len(zipped) < len(raw))
        page = zipped if codec else raw
        caps |= codec << 2
        descriptors += BLOCK.pack(number, kind, codec, 0, offset, len(page), len(raw),
                                  len(deps)//4, len(dependencies), sha256(page).digest())
        deps += b''.join(map(_u, dependencies))
        sizes[kind] += len(page)
        stored.append(page)
        offset += len(page)
    if metrics is not None:
        metrics.update(layout_bytes(index_size, sizes, len(blocks)))
        metrics.update(bootable=bool(boot and metrics.get('titleBound', True)), measuredWithinLimit=offset <= LIMIT)
        # Sorted symbol IDs can change existing references. Raw fallback caps
        # recompression of existing pages, not unknown new bodies or operands.
        metrics['sharedPageReserve'] = sum(len(raw) - len(page)
            for (kind, raw, _), page in zip(blocks, stored)
            if metrics.get('pendingSymbolBytes') or kind == 4 and metrics.get('pendingRouteKeys'))
        if not boot or not metrics.get('titleBound', True) or offset > LIMIT:
            return None  # Never emit a malformed or over-limit runtime file.
    if offset > LIMIT:
        raise ValueError(f'PACK_BOUNDS: stored package {offset} exceeds {LIMIT}')
    sections = (descriptors, deps, boot, roots, catalog)
    directory = bytearray()
    cursor = 448
    for kind, (stride, raw) in enumerate(zip(STRIDES, sections), 1):
        directory += SECTION.pack(kind, 0, len(raw)//stride, cursor, len(raw), stride, 0, sha256(raw).digest())
        cursor += len(raw)
    header = HEADER.pack(MAGIC, 1, 0, 0, offset, 128, len(directory), 5, len(blocks), caps,
                         sha256(directory).digest(), abi, bytes(8))
    return b''.join((header, directory, *sections, *stored))


class _Record:
    """Record positions are fixed before physical page and record IDs are assigned."""
    def __init__(self, node, signature, sources, texts):
        self.data = bytearray()
        self.links = []
        self.texts = texts
        entry = node.entry
        self.data += pack('<BBH', node.tag, entry.flags if entry else 0, len(sources))
        for source in sources:
            self.link(7, source)
        if entry:
            self.data += pack('<II', signature, len(entry.local_types)) + bytes(entry.local_types)
        v = node.value
        if node.tag == 1:
            self.template(v.template)
            self.data += pack('<IB', v.style, v.output_flags)
            self.link(1, v.next)
        elif node.tag == 2:
            self.data += _u(len(v.arms))
            for test, target in v.arms:
                self.expr(test)
                self.link(1, target)
            self.link(1, v.otherwise)
        elif node.tag == 3:
            self.data += pack('<II', v.draw_site, len(v.groups))
            for group, target in v.groups:
                self.data += _u(group)
                self.link(1, target)
        elif node.tag == 4:
            self.data += pack('<IBB', v.wait_id, v.kind, v.timing)
            self.template(v.prompt)
            self.expr(v.deadline)
            self.expr(v.default_value)
            self.data += _u(len(v.options))
            for o in v.options:
                self.data += _u(o.id)
                self.expr(o.value)
                self.template(o.label)
                self.link(1, o.target)
            for edge in (v.accepted, v.retry, v.expired, v.refresh):
                self.link(1, edge)
        elif node.tag in (5, 7):
            if node.tag == 5:
                self.data += _u(v.capability)
            else:
                self.link(1, v.target)
            self.data += _u(len(v.args))
            for arg in v.args:
                self.expr(arg)
            self.data += _u(v.destination)
            self.link(1, v.next)
        elif node.tag == 6:
            self.data.append(v.kind)
            self.expr(v.value)
            self.data.append(v.disposition)
        else:
            raise ValueError('PACK_DECODE: node tag')

    def link(self, kind, key):
        if key is not None:
            self.links.append((len(self.data), kind, key))
        self.data += bytes(8)

    def text(self, value):
        raw = value.encode('utf-8')
        self.link(3, self.texts.setdefault(raw, len(self.texts)) if raw else None)

    def template(self, parts):
        # Split only literal segments of the same template, never the Say or wait.
        parts = [piece for part in parts for piece in (
            [type(part)(1, raw.decode('utf-8'), part.format) for raw in _fragments(part.value.encode('utf-8'))]
            if part.tag == 1 and len(part.value) > (MAX_BLOCK-12)//4 else [part])]
        self.data += _u(len(parts))
        for p in parts:
            self.data.append(p.tag)
            if p.tag == 1:
                self.text(p.value)
            elif p.tag == 2:
                self.expr(p.value)
                self.data += _u(p.format)
            elif p.tag == 3:
                self.data += _u(p.value)
            else:
                raise ValueError('PACK_DECODE: segment')

    def expr(self, root):
        pending = [root]
        while pending:
            e = pending.pop()
            self.data.append(e.tag)
            if e.tag == 1:
                self.data += pack('<q', e.value)
            elif e.tag == 2:
                self.text(e.value)
            elif e.tag == 3:
                self.data.append(int(e.value))
            elif e.tag == 5:
                self.data += _u(e.value)
            elif e.tag in (4, 6, 7, 8):
                if e.tag == 8:
                    self.link(1, e.value)
                elif e.tag == 6:
                    self.data.append(e.value)
                else:
                    self.data += _u(e.value)
                self.data += _u(len(e.args))
                pending.extend(reversed(e.args))
            elif e.tag != 0:
                raise ValueError('PACK_DECODE: expression')


@dataclass(frozen=True)
class LegacyService:
    # Trusted offline, call-site specific permit, never deserialized from input.
    route: tuple
    binding: int
    path: str
    digest: str
    items: tuple  # ordered (Span, op label, tagged value) tuples


# The mount ships only these pinned, zero-argument instruction sites, not
# their enclosing procedures. IDs compact in D1 order, followed by sorted reads.
# Mirrors CompatDispatch.NativeSites. Neither the game nor the package supplies it.
_TITLE_LOAD = 'title.real_time_save'
_SHOP_MANAGE = 'shop.real_time_save'
_TITLE_CALL = 'CALL Real_Time_Save(1002, -1)'
# The original title loads, snapshots GLOBAL:0 into RESULT, saves and reloads
# the engine's own global slot. No individual LOADGLOBAL port is exposed.
_TITLE_START = (
    Op('clear-lines', 1, Span(11, 199, 210)),
    Op('load-global', None, Span(12, 212, 222)),
    Op('store', Store(Slot('RESULT', (0,)), Slot('GLOBAL', (0,))), Span(13, 224, 239)),
    Op('save-global', None, Span(14, 241, 251)),
    Op('load-global', None, Span(15, 253, 263)),
)
# This sequence is terminal in E. The title can only hand the whole sequence
# to the authenticated FIRST scheduler site, never acquire a reset endpoint.
_TITLE_FIRST = (
    Op('if', Expr('!', (Slot('RESULT', (0,)),)), Span(112, 3612, 3626)),
    Op('reset-data', None, Span(113, 3628, 3641)),
    Op('add-character', 0, Span(114, 3643, 3657)),
    Op('begin', 'FIRST', Span(115, 3659, 3674)),
    Op('else', None, Span(116, 3676, 3683)),
)


def _title_first(ops):
    starts = [i for i, op in enumerate(ops) if op.kind == 'reset-data']
    if len(starts) == 1:
        i, = starts
        if (i and ops[i-1:i+4] == _TITLE_FIRST and type(ops[i+1].value) is int
                and sum(op.kind == 'begin' for op in ops) == 1):
            return ops[:i] + ops[i+2:]
    return None


_NATIVE_SITES = {
    _TITLE_LOAD: (16, 'SYSTEM_TITLE', 'ERB/TITLE.ERB', TITLE_DIGEST, Span(120, 3728, 3757)),
    'current-redraw': (36, 'QOL_KOJO_SELECTION', 'ERB/魔改内容/qol/qol_update.ERB',
                       '1f42e2289abc9258ed11aba9babe016a5bffe0be9b8ebebbec60f2e6a225bacd', Span(20, 784, 797)),
    'get-millisecond': (89, 'BATTLE_ATK', 'ERB/BATTLE.ERB',
                        'b167899aafca64cd823d6708d44263d3456f8ea3ec7f98a7187908cbe648fa2c', Span(86, 2439, 2453)),
    'stop-sound': (179, 'EVENTLOAD', 'ERB/SYSTEM.ERB',
                   '406566e961eabf2ec4cb566457b97cf44e52068ee43b59029756a35871183825', Span(42, 920, 929)),
}


# D1 192/194 remain core candidates. Only these exact NF variants are pinned
# legacy sites; a list carries the four already parsed scalar operands.
_NF_SITES = {
    'timed-int-nofocus': (192, 'ERB/TITLE.ERB',
        '02df4fcf559b7eebd3e42c135d8a4e5930e2676f0847b3fb2e2bc6fa74e47eb5',
        (('SYSTEM_TITLE', Span(88, 3114, 3151)),),
        'TINPUTNF 20000,2,0,"开始播放DEMO"', ((1, 20000), (1, 2), (1, 0), (2, '开始播放DEMO'))),
    'timed-text-nofocus': (194, 'ERB/魔改内容/qol/qol_MAP.ERB',
        '5db8ea36aedf3ddea51ed99e2e48673987531080a1cdcdead9c7089456040777',
        (('QOL_COM400', Span(54, 1614, 1645)), ('QOL_COM604', Span(417, 11795, 11826))),
        'TINPUTSNF 2000, "UPDATE", 0, ""', ((1, 2000), (2, 'UPDATE'), (1, 0), (2, ''))),
}


# D1 BEGIN is a scheduler rendezvous. The phase and destination are host
# constants, never payload supplied by a core expression or a package.
_PHASE_SITES = {
    'begin.first': ('SYSTEM_TITLE', 'ERB/TITLE.ERB', _NATIVE_SITES[_TITLE_LOAD][3], Span(115, 3663, 3674), 3659),
    'begin.shop': ('EVENTFIRST', 'ERB/SYSTEM.ERB', _NATIVE_SITES['stop-sound'][3], Span(30, 599, 609), 599),
    'begin.train': ('USERSHOP', 'ERB/SHOP関連/SHOP.ERB',
                    '971dc7b519e98e0888824f5c89a64fda4073dfc3a7ac3aaf5708397ad08c1235', Span(325, 10130, 10141), 10129),
}
_NATIVE_SITES.update({wire: (11, *pin[:4]) for wire, pin in _PHASE_SITES.items()})


_NATIVE_SITES[_SHOP_MANAGE] = (16, *_PHASE_SITES['begin.train'][:3], Span(415, 12793, 12812))
_NATIVE_SITES['shop.save'] = (16, *_PHASE_SITES['begin.train'][:3], Span(412, 12736, 12761))


# Keep the old compatibility IDs stable. Each new rendezvous has its own
# pinned legacy route, but all four request the same E scheduler transition.
_AFTERTRAIN = {
    'begin.aftertrain': ('COM403', 'ERB/コマンド関連/COMF/日常系/COMF403 休憩.ERB',
        '9079a2e03d6b0b592a0394bec9e4913fe1293996dfb8a8e1d4b9f3741bde917d', Span(35, 897, 913), 896),
    'begin.aftertrain.end204': ('EVENTCOMEND', 'ERB/イベント関連/EVENTCOMEND.ERB',
        'c2b31ac69523074a8b4efd3810d7e1f29200619ab581914e1948961e9e13e006', Span(204, 8239, 8255), 8238),
    'begin.aftertrain.end527': ('EVENTCOMEND', 'ERB/イベント関連/EVENTCOMEND.ERB',
        'c2b31ac69523074a8b4efd3810d7e1f29200619ab581914e1948961e9e13e006', Span(527, 21500, 21516), 21499),
    'begin.aftertrain.sleep': ('OYASUMI', 'ERB/コマンド関連/COMF/日常系/COMF402 就寝.ERB',
        'f6142b434978cc08d682679bc62fab63c527d4d4fb9867e3b290993073427bb0', Span(166, 4364, 4380), 4364),
}
_PHASE_SITES.update(_AFTERTRAIN)
_NATIVE_SITES.update({wire: (11, *pin[:4]) for wire, pin in _AFTERTRAIN.items()})

# The physical instruction excludes indentation. The IR span starts at the
# beginning of the line; these are separate, independently checked anchors.
_NATIVE_SITES.update({
    'load-character': (108, 'CA_LOAD_CSV_SLOT', 'ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB',
        '32575487432ea3f60f1f62b623d0d28059127c457db00066ee908ecdee64a189', Span(28, 797, 811)),
    'load-character.mob': (108, 'COM444', 'ERB/コマンド関連/COMF/日常系/COMF444 女の子を物色.ERB',
        'bca8869a19eba5bf48e33b3b2ff1118f32b5169790cdad3efaa981a33365531a', Span(122, 3240, 3260)),
    'load-live': (110, 'HANDLE_SAVE_SLOT_ACTION', 'ERB/魔改内容/qol/隨時操作存檔.ERB',
        '8ed1a3ec8946ece6ce2461f2927cfe7109b5e0f2fcf8d3cb41739d09e4c20d92', Span(295, 9090, 9117)),
})
_NATIVE_SITES.update({name: (16, 'CHAT_ACTION', SHARP_SOURCE, SHARP_DIGEST, pin)
                      for name, (pin, _) in SHARP_SITES.items()})
_NATIVE_SITES.update({name: ((16, 'EVENT_49_1014', K49_SOURCE, K49_DIGEST, pin) if pin in K49_DENIED else
                             (16, TIER_OWNERS[pin][0], SENDER, SENDER_SHA, pin))
                      for name, (pin, _) in DENIED_SITES.items()})


def _load_site(src, raw, target, op):
    """Match the physical operand *and* its by-value destination after relocation."""
    from .compiler import Private, PrivateText
    from .terms import SharedTextSlot
    mob = op.kind == 'load-character' and raw.source_name == 'COM444'
    wire = 'load-character.mob' if mob else op.kind
    _, owner, path, digest, pin = _NATIVE_SITES[wire]
    if mob:
        header, start, formals = Span(6, 158, 165), 3238, ()
    elif wire == 'load-character':
        header, start, formals = Span(16, 446, 480), 797, ('CHARACTER', 'FILE')
    else:
        header, start, formals = Span(261, 8301, 8371), 9086, ('操作模式', '选择的存档位', 'qSave_Mode')
    if ((src.path, src.digest) != (path, digest) or raw.source_name != owner or raw.header != header
            or raw.method or raw.author or op.at != Span(pin.line, start, pin.stop)
            or op.routes is not None or op.exact_target is not None or type(op.value) is not tuple
            or len(raw.params) != len(formals) or len(target.params) != len(formals)):
        return None
    for name, p, bound in zip(formals, raw.params, target.params):
        text = name == 'FILE'
        if (type(p.dest) is not (SharedTextSlot if text else Slot) or p.dest != (name, (0,))
                or type(p.default) is not (Literal if text else int) or type(bound.default) is not type(p.default)
                or p.default != (Literal('') if text else 0) or bound.default != p.default
                or type(bound.dest) is not Slot or bound.dest.bank != ('LOCALS' if text else 'LOCAL')
                or len(bound.dest.indices) != 1 or type(bound.dest.indices[0]) is not int or bound.dest.indices[0] < 0
                or not any(type(d) is (PrivateText if text else Private) and d.name == name
                           and d.dynamic and d.size == 1 and not d.const and not d.initial for d in raw.private)):
            return None
    original = Literal('TEMP_MOB') if mob else raw.params[1].dest
    bound = original if mob else target.params[1].dest
    physical = [o for o in raw.ops if o.at == op.at]
    if (len(physical) != 1 or type(physical[0].value) is not tuple or physical[0].value != (original,)
            or type(physical[0].value[0]) is not type(original) or physical[0]._replace(value=op.value) != op
            or op.value != (bound,) or type(op.value[0]) is not type(bound)):
        return None
    return wire


def _load_caller(src, raw, target, op, call):
    # The other CA_LOAD_CSV_SLOT calls pass computed file stems. A verified
    # routine is not authority to reinterpret those as the TEMP_MOB snapshot.
    if call is not op.value or type(call) is not Call or op.routes is not None or raw.method:
        return False
    if call.name == 'load_mobgirl':
        # 0/1 selects the caller's mode, NOT a numbered save slot. The
        # subsequent selection and every I/O site require separate proof.
        _, owner, path, digest, _ = _NATIVE_SITES['load-character.mob']
        if (op.kind != 'call' or op.exact_target is not None or op not in raw.ops or raw.params
                or len(call.args) != 1 or type(call.args[0]) is not int):
            return False
        origin = src.path, src.digest, raw.source_name, raw.header, op.at, call.args[0]
        return origin in ((path, digest, owner, Span(6, 158, 165), Span(97, 2616, 2637), 0),
                          ('ERB/コマンド関連/COMF/日常系/MOBGIRL_NEWPLAN.ERB',
                           'a35e86ac9147b4d003b7154b5998c2383af47aec18be6e20c7beba0aeec92704',
                           'INVITE_NEWPLAN', Span(2, 48, 63), Span(103, 3574, 3595), 1))
    if call.name == 'ca_load_csv_slot':
        _, owner, path, digest, _ = _NATIVE_SITES['load-character.mob']
        return ((src.path, src.digest) == (path, digest) and raw.source_name == owner
                and raw.header == Span(6, 158, 165) and not raw.params and op in raw.ops
                and op.kind == 'trycall' and op.exact_target == 'CA_LOAD_CSV_SLOT'
                and op.at == Span(117, 3117, 3172) and call.args == (Slot('RANDOM_CHARANUM', (0,)), Literal('TEMP_MOB'))
                and type(call.args[0]) is Slot and type(call.args[1]) is Literal)
    _, _, path, digest, _ = _NATIVE_SITES['load-live']
    result = Slot('RESULT', (0,))
    return ((src.path, src.digest) == (path, digest) and raw.source_name == 'Real_Time_Save'
            and raw.header == Span(6, 348, 397) and op.at == Span(68, 1794, 1860)
            and op.kind == 'call' and op.exact_target is None and len(target.params) == 2
            and tuple(p.dest for p in raw.params) == (Slot('操作模式', (0,)), Slot('qSave_Mode', (0,)))
            and call.args == (target.params[0].dest, result, target.params[1].dest)
            and all(type(a) is Slot for a in call.args)
            and op._replace(value=Call(call.name, (raw.params[0].dest, result, raw.params[1].dest))) in raw.ops)


def _legacy_op(name, d1=None):
    if name in _PHASE_SITES:
        if d1 is not None and d1['op'].get('begin') != (11, True):
            raise ValueError('PACK_CAPABILITY: D1 drift: begin')
        return 11
    nf = name in _NF_SITES
    op = (_NF_SITES if nf else _NATIVE_SITES)[name][0]
    operation = ('call' if name in (_TITLE_LOAD, _SHOP_MANAGE, 'shop.save') or name in SHARP_SITES or name in DENIED_SITES else
                 'load-character' if name == 'load-character.mob' else name.removesuffix('-nofocus'))
    if d1 is not None and d1['op'].get(operation) != (op, not nf):
        raise ValueError('PACK_CAPABILITY: D1 drift: ' + name)
    return op


def dispatch_name(name):
    # The wire stores the original spelling. Never normalize a lookup key.
    return (0 < len(name) <= 512 and all(c == '_' or c.isalpha() or c.isdecimal() for c in name)
            and not name.upper().startswith(('SYSTEM_', 'EVENT')) and name.upper() not in {
                'CA_LOAD_CSV_SLOT', 'HANDLE_SAVE_SLOT_ACTION', 'COM444', 'LOAD_MOBGIRL',
                'REAL_TIME_SAVE', 'DELETE_SAVE', 'DELETESAVE', 'DO_TRAIN', 'DOTRAIN', 'GCREATE', 'SAVE', 'LOAD',
                'INIT_RAND', 'INITRAND', 'RANDOMIZE', 'SAVEGLOBAL', 'LOADGLOBAL', 'SWAPCHARA',
                'SORTCHARA', 'DELCHARA', 'ADDCHARA', 'RESETDATA', 'SAVEDATA', 'LOADDATA'})


def _scope_declaration_ok(book, name, block, names, scoped, events, event_routes=None):
    """Admit one identity inside its book; event routes may differ within that book."""
    scoped_blocks = tuple(scoped.get((book, name), ()))
    if name not in events or event_routes is None:
        if scoped_blocks != (block,):
            return False
        return name not in events or names[name] <= 1
    occurrences = [(scope, candidate) for (scope, key), blocks in scoped.items() if key == name
                   for candidate in blocks]
    if block not in scoped_blocks:
        return False
    routes = [event_routes.get(candidate) for _, candidate in occurrences]
    return (len(occurrences) == len(routes) and all(route is not None for route in routes)
            and len({scope for scope, _ in occurrences}) == 1
            and len(set(routes)) == len(routes))


def native_policy(names):
    names = set(names)
    if names.intersection(DENIED_SITES) or names.intersection(WIDE_SERVICES):
        raise ValueError('PACK_CAPABILITY: unverified refusal')
    if names.intersection(SHARP_SITES):
        raise ValueError('PACK_CAPABILITY: offline CALLSHARP requires verified sites')
    if names.intersection(('load-character', 'load-character.mob', 'load-live')):
        raise ValueError('PACK_CAPABILITY: restore requires verified compatibility sites')
    return _native_descriptors(names)


def _native_descriptors(names):
    """Rebuild ordered descriptors only; site, source and host checks grant authority."""
    _boot22_registry()
    from .w3_batch_caps_funcs import BATCH
    names = set(names)
    if names.intersection(SHARP_SITES) and not names.issuperset(SHARP_SITES):
        raise ValueError('PACK_CAPABILITY: incomplete offline CALLSHARP sites')
    batch = names.intersection(BATCH)
    names -= batch
    grants, sites = [], []
    def closed_call(name):
        _, owner, path, digest, span = _NATIVE_SITES[name]
        n = len(grants)+1
        grants.append(Binding(n, 'compat', name, (), 0, 5, 4))
        route = ('system', PUBLIC, '', 'compat', name, f'{owner}:{span.line}')
        sites.append(LegacyService(route, n, path, digest, ((span, name, (0, None)),)))
    for name in _NATIVE_SITES:
        if name in names and name not in SHARP_SITES and name not in DENIED_SITES:
            closed_call(name)
    for name, (_, path, digest, pins, _, operands) in _NF_SITES.items():
        if name not in names:
            continue
        n = len(grants)+1
        grants.append(Binding(n, 'compat', name, tuple(t for t, _ in operands), 0, 5, 4))
        for owner, span in pins:
            route = ('system', PUBLIC, '', 'compat', name, f'{owner}:{span.line}')
            sites.append(LegacyService(route, n, path, digest, ((span, name, (4, operands)),)))
    # Keep existing timed-site binding numbers stable in mixed packages.
    for name in SHARP_SITES:
        if name in names:
            closed_call(name)
    for name in sorted(names.intersection(DENIED_SITES)):
        closed_call(name)
    for name in sorted(n for n in names if n.startswith('dispatch.')):
        params, result = dispatch_signature(name)
        grants.append(Binding(len(grants)+1, 'compat', name, params, result, 5, 4))
    for name in names:
        bank = name.removeprefix('write.')
        if bank in _ERH and (bank[4:] in names or 'write.' + bank[4:] in names):
            raise ValueError('PACK_CAPABILITY: mixed ERH aliases')
    for name in sorted(names & _READS.keys()):
        grants.append(Binding(len(grants)+1, 'read', name, (1,)*_READS[name], 2 if name in _TEXT_READS else 1, 1, 1))
    for name in sorted(names):
        shape = _PURE.get(name) or pure_signature(name)
        if not shape:
            continue
        args, result = shape
        grants.append(Binding(len(grants)+1, 'pure', name, args, result, 1, 4))
    if _COM_RESULT in names:
        grants.append(Binding(len(grants)+1, 'write', _COM_RESULT, (1,), 0, 3, 2))
    for bank in sorted(_WRITABLE | _CELL_LETTERS | {'WINDOW_TITLE'}):
        name = 'write.' + bank
        if name in names:
            if bank == 'WINDOW_TITLE':
                # A single text scalar, with no array, bulk operation or read grant.
                grants.append(Binding(len(grants)+1, 'write', name, (2,), 0, 3, 2, 4))
                continue
            axes = _READS[bank]
            # Each invocation may write just one checked scalar. Character
            # indices are live slots, not persistent NOs or foreign owners.
            args = (1,)*axes + (2 if bank in _TEXT_READS else 1,)
            actor = _ERH[bank].chara if bank in _ERH else axes == 2 or bank == 'MASTERNAME'
            grants.append(Binding(len(grants)+1, 'write', name, args, 0, 3, 2, 2 if actor else 4))
    for name in sorted(names & (_EFFECTS.keys() | SYSTEM_EFFECTS.keys() | IFRAND_EFFECTS.keys())):
        args, result, mode = _EFFECTS.get(name) or SYSTEM_EFFECTS.get(name) or IFRAND_EFFECTS[name]
        grants.append(Binding(len(grants)+1, 'effect', name, args, result, mode, 4))
    for name in sorted(names):
        signature = native_signature(name) if name.startswith(_TYPED_NATIVE_PREFIXES) else None
        if not signature or signature[2] == 5:
            continue
        args, result, mode = signature
        access = 'pure' if mode == 1 else 'effect' if mode in (4, 6) else None
        if access is None:
            raise ValueError('PACK_CAPABILITY: unavailable native mode: ' + name)
        grants.append(Binding(len(grants)+1, access, name, args, result, mode, 4))
    for name in sorted(names & _FILLS.keys()):
        grants.append(Binding(len(grants)+1, 'effect', name, _FILLS[name], 0, 3, 2, 4))
    for name in sorted(n for n in names if n.startswith('bulk.')):
        shape = _bulk_signature(name)
        if not shape or name.startswith('bulk.msort.') and 'write.RESULT' not in names:
            raise ValueError('PACK_CAPABILITY: invalid whole-bank grant ' + name)
        grants.append(Binding(len(grants)+1, 'effect', name, *shape))
    for name in sorted(names & FRAME_SERVICES.keys()):
        grants.append(Binding(len(grants)+1, 'effect', name, *FRAME_SERVICES[name], limit=1000))
    for name in sorted(names & WIDE_SERVICES.keys()):
        grants.append(Binding(len(grants)+1, 'effect', name, *WIDE_SERVICES[name], limit=2048))
    if len(names) != len(grants):
        raise ValueError('PACK_CAPABILITY: unavailable native endpoint')
    for name in sorted(batch):
        access, *signature = BATCH[name]
        grants.append(Binding(len(grants)+1, access, name, *signature))
    return tuple(grants), tuple(sites)


def native_sites(inventory, d1):
    # These pins have independent evidence, not the containing function's
    # calling convention. They cannot resolve a missing core Call.
    manifest = {s.path: s.digest for s in inventory.manifest}
    for name in inventory.verified_sites:
        _legacy_op(name, d1)
        path, digest = _NF_SITES[name][1:3] if name in _NF_SITES else _NATIVE_SITES[name][2:4]
        if manifest.get(path) != digest:
            raise ValueError(f'PACK_CAPABILITY: D1 or source drift: {name}')
    return _native_descriptors(inventory.verified_sites)[1]


def _legacy_value(value, services, symbols, texts, ids=None, refs=None):
    tag, arg = value
    if tag == 0 and arg is None:
        return b'\x00'
    if tag == 1 and type(arg) is int and -(1 << 63) <= arg < 1 << 63:
        return pack('<Bq', tag, arg)
    if tag == 2 and type(arg) is str:
        raw = arg.encode('utf-8')
        if b'\0' in raw or raw.startswith(b'\xef\xbb\xbf'):
            raise ValueError('PACK_DECODE: invalid legacy text')
        index = texts.setdefault(raw, len(texts)) if raw else None
        return pack('<BII', tag, *(refs[index] if raw and refs is not None else (0, 0)))
    if tag == 3 and type(arg) is bool:
        return bytes((3, arg))
    if tag == 6 and type(arg) is int and arg in services:
        return pack('<BI', tag, arg)
    if tag == 4 and type(arg) is tuple:
        return pack('<BI', tag, len(arg)) + b''.join(
            _legacy_value(v, services, symbols, texts, ids, refs) for v in arg)
    if tag == 5:
        label, members = arg
        number, allowed = routing_table()['type'].get(label, (0, False))
        if allowed and label != 'Builtin' and tuple(sorted(dict(members))) == tuple(k for k, _ in members):
            buf = bytearray(pack('<BHI', tag, number, len(members)))
            for field, child in members:
                if not field or not field.isidentifier():
                    raise ValueError('PACK_CAPABILITY: invalid legacy field')
                symbols.add((10, field))
                buf += _u(ids[10, field] if ids is not None else 0)
                buf += _legacy_value(child, services, symbols, texts, ids, refs)
            return bytes(buf)
    raise ValueError('PACK_CAPABILITY: unapproved legacy value or target')


def _legacy_pages(entries, services, symbols, texts, ids, add):
    text_refs = add(3, texts)
    sources, rows = {}, []
    for entry in entries:
        for span, _, _ in entry.items:
            key = (ids[7, entry.path], bytes.fromhex(entry.digest), span.line, span.line, 1, span.start, span.stop)
            sources.setdefault(key, len(sources))
    refs = add(7, (SOURCE.pack(*key) for key in sources))
    for entry in entries:
        items, origins = bytearray(), []
        for span, label, value in entry.items:
            key = (ids[7, entry.path], bytes.fromhex(entry.digest), span.line, span.line, 1, span.start, span.stop)
            origin = pack('<II', *refs[sources[key]])
            origins.append(origin)
            items += pack('<H', _legacy_op(label, routing_table())) + origin
            items += _legacy_value(value, services, symbols, texts, ids, text_refs)
        rows.append(pack('<BBH', 1, 0, len(origins)) + b''.join(origins) +
                    pack('<II', entry.binding, len(origins)) + items)
    return add(2, rows)


def encode_programs(programs, provenance, *, grants=(), tables=(), routes=None,
                    inventory=None, metrics=None, compat=(), function_names=()):
    """provenance[logical block][span] contains ordered (path, digest, span) origins.
    Explicit (key, source label) pairs resolve to W2 entries before physical relocation.
    """
    programs = tuple(programs)
    grants = tuple(grants)
    entries = {p.source_name.casefold(): NodeRef(p.block, p.entry) for p in programs}
    mapped = {('system', PUBLIC, '', 'scene', name.upper(), ''): ref for name, ref in entries.items()
              if name in ('system_title', 'system_loadend')}
    if inventory is not None:
        # One original label may occur in multiple books. Bind each route to
        # its exact logical block, never to the last case-folded spelling.
        entries = {p.block: NodeRef(p.block, p.entry) for p in programs}
    for key, target in routes or ():
        if inventory is None and isinstance(target, str):
            target = target.casefold()
        if (not isinstance(key, tuple) or len(key) != 6 or type(key[1]) is not int or
                not 0 <= key[1] <= PUBLIC or not all(isinstance(key[j], str) for j in (0, 2, 3, 4, 5)) or
                type(target) is not (int if inventory is not None else str) or key in mapped or target not in entries):
            raise ValueError(f'PACK_ROUTE: invalid/duplicate key or unresolved entry {key}: {target}')
        mapped[key] = entries[target]
    routes = mapped
    title = ('system', PUBLIC, '', 'scene', 'SYSTEM_TITLE', '')
    if title not in routes and metrics is None:
        raise ValueError('PACK_ROUTE: missing SYSTEM_TITLE')
    symbols, legacy_texts = set(), {}
    # Metadata for EXISTFUNCTION only; these symbols are not dispatch routes.
    symbols.update((4, '@' + name) for name in function_names)
    compat = tuple(compat)
    services = {g.id for g in grants if g.mode == 5 and g.permission == 4 and not dispatch_signature(g.name)}
    system_ports = any(g.name.startswith(('system.', 'dispatch.')) for g in grants)
    if any(g.name in DENIED_SITES and (not inventory or not inventory.linked or g.name not in inventory.verified_sites)
           for g in grants):
        raise ValueError('PACK_CAPABILITY: unverified refusal')
    if any(g.name in SHARP_SITES for g in grants) and (inventory is None or not inventory.linked
            or not inventory.verified_sites.issuperset(SHARP_SITES)):
        raise ValueError('PACK_CAPABILITY: unverified offline CALLSHARP')
    if system_ports and (inventory is None or not inventory.linked):
        raise ValueError('PACK_CAPABILITY: system ports require a linked source inventory')
    wide = any(g.name in WIDE_SERVICES for g in grants)
    if wide and (inventory is None or not inventory.linked):
        raise ValueError('PACK_CAPABILITY: wide private frame outside linked inventory')
    if (compat or system_ports or wide or any(g.mode == 5 for g in grants)) and _native_descriptors(
            b.name for b in grants) != (grants, compat):
        raise ValueError('PACK_CAPABILITY: unapproved service descriptor or site')
    if services != {entry.binding for entry in compat} or any(g.mode == 5 and g.permission != 4 for g in grants):
        raise ValueError('PACK_CAPABILITY: missing exact service permit')
    for number, entry in enumerate(compat, 1):
        if (entry.route in routes or entry.route == title or not 0 < len(entry.items) <= 65535 or
                len(bytes.fromhex(entry.digest)) != 32):
            raise ValueError('PACK_ROUTE: invalid legacy service')
        routes[entry.route] = NodeRef(0, number)  # relocation key only, never written
        symbols.add((7, entry.path))
        for span, label, value in entry.items:
            _legacy_op(label, routing_table())
            _legacy_value(value, services, symbols, legacy_texts)
    for domain, actor, author, event_class, event_key, variant in routes:
        symbols.update((role, text) for role, text in enumerate((domain, author, event_class, event_key, variant), 1) if text)
    for p in programs:
        symbols.add((8, _signature(p.parameters, p.result)))
        for refs in provenance[p.block].values():
            symbols.update((7, path) for path, _, _ in refs)
    for b in grants:
        symbols.update(((6, b.name), (8, _signature(b.parameters, b.result))))
    if inventory is not None:
        symbols.update((7, path) for path in inventory.retained)
        symbols.update((7, path) for path, _ in inventory.source_ranges)
    ids = {key: i for i, key in enumerate(sorted(symbols), 1)}
    if metrics is not None and inventory is not None:
        metrics['entryCount'] = len(programs)
        _route_budget(metrics, inventory.events.values(), routes, symbols)

    blocks, catalog, roots = [], bytearray(), bytearray()
    def add(kind, rows):
        refs = {}
        for page in _pages(rows):
            block = len(blocks) + 1
            if kind >= 5:
                catalog.extend(CATALOG.pack(kind-4, 0, block))
            for i in range(1, len(page)+1):
                refs[len(refs)] = (block, i)
            blocks.append((kind, _records(page), ()))
        return refs

    add(5, _symbol_rows(ids))
    add(6, (GRANT.pack(b.id, ids[6, b.name], ids[8, _signature(b.parameters, b.result)],
                       b.mode, b.scope, b.permission, b.owner, b.limit) for b in grants))
    locations = {}
    pages = []
    caps = 33 | (16 if any(b.mode == 3 for b in grants) else 0)
    if any(b.mode == 5 for b in grants):
        caps |= 2
    if compat:
        refs = _legacy_pages(compat, services, symbols, legacy_texts, ids, add)
        locations.update((NodeRef(0, i+1), ref) for i, ref in refs.items())
    # Coalesce small units, never across a book/boot boundary. References are
    # relocated once all pages have physical block IDs, including recursion.
    sources, texts, records, logical = {}, {}, [], []
    owner = None
    def flush():
        pools = {7: add(7, (SOURCE.pack(*key) for key in sources)), 3: add(3, texts), 1: locations}
        pos = 0
        for page in _pages(r.data for r in records):
            block = len(blocks) + 1
            blocks.append(None)
            pages.append((block, records[pos:pos+len(page)], pools))
            for i in range(1, len(page)+1):
                locations[logical[pos+i-1]] = (block, i)
            pos += len(page)
        records.clear()
        sources.clear()
        texts.clear()
        logical.clear()
    used = set()
    for p in programs:
        family = p.block if inventory is None else inventory.get_owner(p.block)
        if records and (owner != family or len(records) >= 4096):
            flush()
        owner = family
        signature = ids[8, _signature(p.parameters, p.result)]
        for index, node in enumerate(p.nodes, 1):
            refs = []
            for span in node.sources:
                origins = provenance[p.block][span]
                if (node.tag == 5 and node.value.capability and len(origins) > 1
                        and grants[node.value.capability-1].name.startswith(('qol.', 'host.xml.', 'host.bgi', 'host.menu.'))
                        and not grants[node.value.capability-1].name.startswith('qol.w52.HTML_')):
                    # A split RETURNF or WHILE keeps the private declarations on
                    # its consumer, just as a split store does. Never discard a
                    # projected origin or lend an unrelated statement its site.
                    sibling = p.node(node.value.next.node)
                    if (node.value.next.block != p.block or span not in sibling.sources or origins[0][2] != span
                            or any(at.line >= span.line for _, _, at in origins[1:])):
                        raise ValueError('PACK_CAPABILITY: ambiguous qol source')
                    if sibling.tag != 5:
                        if inventory is None or sibling.tag not in (2, 6) or not node.value.destination:
                            raise ValueError('PACK_CAPABILITY: ambiguous qol source')
                        src, unit, _ = inventory.units[p.block-1]
                        if origins != [(src.path, src.digest, span), *((src.path, src.digest, d.at) for d in unit.private)]:
                            raise ValueError('PACK_CAPABILITY: ambiguous qol source')
                    origins = origins[:1]
                for path, digest, at in origins:
                    key = (ids[7, path], bytes.fromhex(digest), at.line, at.line, 1, at.start, at.stop)
                    refs.append(sources.setdefault(key, len(sources)))
                    if inventory is not None:
                        used.add((path, at.line))
            if not 1 <= len(refs) <= 65535:
                raise ValueError('PACK_DECODE: source count')
            if node.tag == 4 and node.value.timing:
                caps |= 8
            records.append(_Record(node, signature, refs, texts))
            logical.append(NodeRef(p.block, index))
    if records:
        flush()
    if inventory is not None:
        _archive(inventory, ids, used, add, metrics)
    for block, records, pools in pages:
        for record in records:
            for offset, kind, key in record.links:
                if key not in pools[kind]:
                    raise ValueError(f'PACK_DECODE: unresolved reference {key}')
                pack_into('<II', record.data, offset, *pools[kind][key])
        # References are symbolic until their target is used, not eager dependencies.
        blocks[block-1] = (1, _records([r.data for r in records]), ())
    rows = []
    for (domain, actor, author, event_class, event_key, variant), ref in routes.items():
        if ref not in locations or not domain or not event_class or not event_key:
            raise ValueError('PACK_ROUTE: missing route field or target')
        rows.append((ids[1, domain], actor, ids.get((2, author), 0), ids[3, event_class],
                     ids[4, event_key], ids.get((5, variant), 0), *locations[ref]))
    rows.sort()
    for pos in range(0, len(rows), MAX_BLOCK//32):
        page = rows[pos:pos+MAX_BLOCK//32]
        roots += ROUTE.pack(*page[0][:6], len(blocks)+1, len(page))
        blocks.append((4, b''.join(ROUTE.pack(*row) for row in page), ()))
    boot = _u(locations[routes[title]][0]) if title in routes else b''
    return _assemble(blocks, boot, roots, catalog, caps, host_digest(tables, grants), metrics=metrics)


def encode_build(build, ordered, origins, *, routes=(), grants=()):
    if build.symbols.shared:
        raise ValueError('SPEC_CONFLICT: no trusted storage layout for these declarations')
    targets = {u.name for group in build.files.values() for u in group}
    programs = lower_units((_frame_unit(_closed_unit(u, targets, build.engine_order)) for _, u in ordered),
                           bindings=grants)
    if any(u.private for _, u in ordered):
        for block in _suspending(programs):
            # Dynamic cells have all passed _frame_unit's by-value proof and
            # are part of Frame.Locals. Static/borrowed storage is not.
            if any(not d.dynamic for d in ordered[block-1][1].private):
                raise ValueError('SPEC_CONFLICT: private frame across wait')
    provenance = {}
    for p, (index, u) in zip(programs, ordered):
        source = build.manifest[index]
        spans = {}
        for i, op in enumerate(u.ops):
            refs = [(source.path, source.digest, op.at)]
            for record in origins[u.name]:
                other = build.manifest[record['source']]
                refs.append((other.path, other.digest, type(op.at)(*record['ops'][i])))
            if spans.setdefault(op.at, refs) != refs:
                raise ValueError('SPEC_CONFLICT: ambiguous projected origins')
        if (len(u.ops) >= 2 and u.ops[-2].kind == 'local-retry-edge' and
                u.ops[-1].kind == 'return' and p.nodes[-1].tag == 2):
            spans[u.ops[-2].at].extend(spans[u.ops[-1].at])
        if u.private:
            first = p.nodes[0].sources[0]
            spans[first].extend((source.path, source.digest, d.at) for d in u.private)
            for record in origins[u.name]:
                other = build.manifest[record['source']]
                spans[first].extend((other.path, other.digest, Span(*at)) for at in record['private'])
        provenance[p.block] = spans
    return encode_programs(programs, provenance, tables=runtime_tables(build), routes=routes, grants=grants)


def _fragments(raw):
    # 12 B record framing. UTF-8 continuation bytes stay with their lead byte.
    while len(raw) > MAX_BLOCK-12:
        end = MAX_BLOCK-12
        while raw[end] & 192 == 128:
            end -= 1
        yield raw[:end]
        raw = raw[end:]
    if raw:
        yield raw


def _translation_ops(unit, pages):
    # Keep the W2 source directives argument-free. Only the native linker
    # supplies immutable UTF-8 records. v1 text omits the verified XML BOM.
    for op in unit.ops:
        if op.kind in ('host.tr_csv', 'host.tr_taste'):
            wire = op.kind + '.xml'
            data = pages.get(wire)
            leaf, size, digest = TR_MAPS[wire]
            if (op.value is not None or op.at != TR_SITES[wire] or type(data) is not bytes or len(data) != size
                    or sha256(data).hexdigest() != digest):
                raise ValueError(f'PACK_CAPABILITY: missing or incompatible translation map {leaf}')
            op = Op(wire, tuple(Literal(part.decode('utf-8')) for part in _fragments(data.removeprefix(b'\xef\xbb\xbf'))), op.at)
        yield op


def _archive(inventory, ids, used, add, metrics):
    digests = {s.path: bytes.fromhex(s.digest) for s in inventory.manifest}
    # Source intervals are real kind-7 rows, never callable stubs. Identical
    # D3/D6 ranges have one physical record and separate accounting reasons.
    ranges = {}
    for (path, first), (last, start, end) in inventory.source_ranges.items():
        if (path, first) in inventory.gaps:
            ranges.setdefault(path, []).append((first, last, start, end))
    total = 0
    merged = []
    for path, values in ranges.items():
        prev = 0
        for first, last, start, end in sorted(values):
            total += max(0, end-max(prev, start))
            prev = max(prev, end)
            merged.append(SOURCE.pack(ids[7, path], digests[path], first, last, 1, start, end))
    for (path, first), (last, start, end) in inventory.source_ranges.items():
        if (path, first) not in inventory.gaps:
            merged.append(SOURCE.pack(ids[7, path], digests[path], first, last, 1, start, end))
    add(7, merged)
    count = reused = retained = pending = 0
    for path, rows in inventory.retained.items():
        pool, sources = {}, []
        spans = sorted(ranges.get(path, ()), reverse=True)
        until = 0
        for line, start, end, raw in rows:
            if (path, line) in used:
                continue
            while spans and spans[-1][0] <= line:
                until = max(until, spans.pop()[1])
            if line <= until:
                pending += len(raw)
            sources.append(SOURCE.pack(ids[7, path], digests[path], line, line, 1, start, end))
            count += 1
            for part in _fragments(raw):
                if part in pool:
                    reused += len(part)
                else:
                    pool[part] = None
                    retained += len(part)
        add(3, pool)
        add(7, sources)
    metrics.update(gapSourceBytes=total, retainedLines=count, retainedTextRawBytes=retained,
                   retainedTextReuseBytes=reused, gapLiteralBytesBeforeReuse=pending)


def _proved_select_falloff(unit, inventory):
    """Prove one native function's CASEELSE falls into its compiler return tail."""
    from .compiler import _returns_on_all_branches

    if (not unit.adapted_return or unit.method is None or unit.returns not in ('int', 'str')
            or unit.private or unit.issues or getattr(unit, 'prefix_calls', ())
            or unit.empty_candidate or not getattr(getattr(inventory, 'symbols', None), 'native', False)
            or not getattr(inventory, 'linked', False)):
        return False
    ops = tuple(unit.ops)
    if len(ops) < 4:
        return False
    terminal_kind = 'return-method' if unit.returns == 'int' else 'return-text-method'
    tail, end_select = ops[-1], ops[-2]
    if (tail.kind != terminal_kind or end_select.kind != 'end-select' or ops[0].kind != 'select'
            or tail.at != end_select.at):
        return False
    if unit.returns == 'int':
        if type(tail.value) is not int or tail.value != 0:
            return False
    elif type(tail.value) is not Literal or tail.value.text != '':
        return False

    body = ops[:-1]
    depth = 0
    cases = 0
    defaults = []
    for index, op in enumerate(body):
        if op.kind == 'select':
            depth += 1
        elif op.kind == 'end-select':
            if depth == 0:
                return False
            depth -= 1
        elif depth == 1 and op.kind == 'case':
            cases += 1
        elif depth == 1 and op.kind == 'default':
            defaults.append(index)
    if depth or cases == 0 or len(defaults) != 1 or _returns_on_all_branches(body):
        return False

    default_index = defaults[0]
    end_index = len(body) - 1
    if default_index >= end_index:
        return False
    # Replace only the final operation of the CASEELSE arm. This preserves all
    # preceding structure and proves the other arms plus the closed SELECT.
    replacement = end_index - 1 if default_index + 1 < end_index else end_index
    suffix_start = replacement + 1 if replacement < end_index else replacement
    swapped = body[:replacement] + (tail,) + body[suffix_start:]
    return _returns_on_all_branches(swapped)


def _event_order(members, units, files):
    if len(members) <= 1:
        return tuple(members)
    rank = {path: i for i, path in enumerate(files)}
    sites = [(units[b-1][0].path, units[b-1][1].header.line) for b in members]
    if len(rank) != len(files) or len(set(sites)) != len(sites) or any(path not in rank for path, _ in sites):
        return ()
    return tuple(b for _, b in sorted(zip(sites, members), key=lambda x: (rank[x[0][0]], x[0][1])))


def _phase_routes(phase, members, units, winners, ordered_events):
    """E schedules every event label, including the required FIRST and END groups."""
    from .compiler import BEGIN_ENTRIES, EVENTS, SYSTEM_NUMBER
    from .control_rules import ORDERED_SCENES
    required, optional, groups = (ORDERED_SCENES[phase] if phase in ORDERED_SCENES
                                  else ((BEGIN_ENTRIES[phase],), (), ()))
    numbered = tuple(n.upper() for n in members if n.startswith('com') and SYSTEM_NUMBER.fullmatch(n)) if phase == 'TRAIN' else ()
    for entry in required + optional + groups + numbered:
        key = entry.casefold()
        choices = members.get(key, ())
        if not choices and entry not in required:
            continue
        grouped = key in EVENTS
        if not grouped and key in winners:
            choices = [b for b in choices if (units[b-1][0].path, units[b-1][1].header.line) == winners[key]]
        if not choices or not grouped and len(choices) != 1:
            raise ValueError('blocked dependency: scene ' + entry)
        for index, child in enumerate(choices, 1):
            _, unit, cause = units[child-1]
            if (cause or unit.issues or unit.method or unit.params or unit.author or grouped and child not in ordered_events
                    or unit.source_name.upper() != entry or not unit.ops
                    or entry in required and unit.ops[0].kind == 'fallthrough'):
                raise ValueError('blocked dependency: scene ' + entry)
            prefix = {'event-priority': 'P', 'event-later': 'L'}.get(unit.ops[0].kind, '')
            yield entry, prefix + str(index) if grouped else '', child


def full_layout(inventory, d1, *, compat=(), grants=()):
    """Use W2's linker primitives so a failed unit taints its callers, not unrelated books."""
    from collections import Counter, defaultdict, deque
    from .w4c_sender_closure import prepare_sender
    from .w4_abcd_facade import encode_layout, sender_call
    from .kojo_core import _bindings, _Target, _compile, link_purity, I64, TEXT, VOID
    from .terms import Counted, Method, _index_shadowed, calls, is_text
    from .pack import _anchor_projected_spans
    from .compiler import EVENTS, SYSTEM, SYSTEM_NUMBER
    from .control_rules import ABLUP_PROCEDURES
    from .kojo_delta import BASE, PERSONAL, QUALIFIED
    from .symbols import canonical_key
    # Include failed declarations. A blocked target is a dependency, not an
    # absent optional TRY, and must not be replaced by another author's body.
    names, books = Counter(), {}
    declarations = {}
    scoped = defaultdict(list)
    winners = inventory.ordered_winners or {}
    scope_by_loc = getattr(inventory, 'scopes', None)
    public_actor_nos = getattr(inventory, 'public_actor_nos', None) or {}
    shared_edges = getattr(inventory, 'shared_edges', None) or {}
    scope_by_block = {}
    event_routes = {}
    public_blocks = defaultdict(list)
    scene_members = defaultdict(list)
    for block, (src, u, _) in enumerate(inventory.units, 1):
        if u.name in SYSTEM or SYSTEM_NUMBER.fullmatch(u.name):
            scene_members[u.name].append(block)
        loc = src.path, u.header.line
        book = inventory.owners.get(loc)
        books[block] = book
        scope = (scope_by_loc.get(loc) if scope_by_loc is not None else book)
        if scope is None and scope_by_loc is not None:
            scope = ('unscoped', src.path)
        scope_by_block[block] = scope
        if loc in public_actor_nos and public_actor_nos[loc] == PUBLIC:
            scope = ('public', PUBLIC)
            scope_by_block[block] = scope
        if scope == ('public', PUBLIC):
            public_blocks[u.name].append(block)
        names[u.name] += 1
        declarations[u.name] = block  # Consult only when the pre-filter count is one.
        if (scope_by_loc is not None or u.name not in winners or winners[u.name] == loc):
            scoped[scope, u.name].append(block)
        if loc in inventory.events:
            event_routes[block] = inventory.events[loc]
    # Only host-scheduled public groups use engine ordering instead of book routes.
    # No ordinary CALL is resolved by this index.
    ordered_events = set()
    for key in ('eventfirst', 'eventshop', 'eventbuy', 'eventtrain', 'eventcom', 'eventcomend', 'eventend'):
        members = scene_members.get(key, ())
        if not members or not inventory.linked or not any(s.route[4] in _PHASE_SITES for s in compat):
            continue
        if any(books[b] is not None or b in event_routes or inventory.units[b-1][1].author
               or scope_by_block[b] not in (None, ('public', PUBLIC)) for b in members):
            continue
        order = _event_order(members, inventory.units, getattr(inventory, 'scene_order', ()))
        if order:
            scene_members[key] = order
            ordered_events.update(order)
    keys = Counter(inventory.events.values())
    if compat and (tuple(compat) != native_sites(inventory, d1) or any(s.route in keys for s in compat)):
        raise ValueError('PACK_CAPABILITY: unresolved or conflicting legacy site')
    targets, signatures, failed, reverse = {}, {}, {}, defaultdict(set)
    denied = Counter()
    denied_blocks = set()
    writes = set()
    host_bound = set()
    table = getattr(inventory, 'symbols', None)
    from .w3_ref_closure import prove_ref_closure
    from .w3_s16_preproc_batch92 import _V as v_stores, batch92
    from .w3_boot22_arrays import native as boot22_native
    from .w3_boot22_decl_frame import bind_frames
    boot22 = _boot22_registry()
    manifest = {s.path: s.digest for s in inventory.manifest if s.kind == 'erb' and s.digest}
    unique_paths = Counter(s.path.casefold() for s in inventory.manifest if s.kind == 'erb')

    def native_source(src, caller):
        return (unique_paths[src.path.casefold()] == 1
                and src.digest and len(src.digest) == 64 and manifest.get(src.path) == src.digest
                and not caller.author and not caller.issues)

    def system_unit(block, src, caller):
        loc = src.path, caller.header.line
        return (system_source(src.path) and native_source(src, caller)
                and books[block] is None and block not in event_routes
                and scope_by_loc is not None and scope_by_loc.get(loc) == ('public', PUBLIC)
                and public_actor_nos.get(loc) == PUBLIC)

    physical = inventory.units
    boot22_blocks = set()
    wide_blocks = set()
    ref_layouts = None
    origins, linked_layouts = {}, {}
    if inventory.linked and getattr(table, 'game', False) and table.native:
        if boot22_native(table):
            # Use physical spans and formals before REF closure or specialization.
            physical = list(physical)
            for block, (src, u, cause) in enumerate(physical, 1):
                if cause or src.kind != 'erb' or not system_unit(block, src, u):
                    continue
                boot22_blocks.add(block)
                try:
                    bound = bind_frames(u, src, table.sum_sizes)
                except (ValueError, RecursionError) as exc:
                    physical[block-1] = (src, u, str(exc))
                else:
                    if bound is not u:
                        physical[block-1] = (src, bound, cause)
            inventory = replace(inventory, units=physical)
        ref_layouts = prove_ref_closure(physical, table.sum_sizes, scope_by_block, books, event_routes,
                                        inventory=inventory)
        # Same-book linked layouts describe storage only. Procedure calls
        # still require a separately proved edge and destination below.
        linked_layouts = _ref_layouts(physical, table.sum_sizes, names, scope_by_block, books, event_routes,
                                      closure=ref_layouts)
        origins = ref_layouts.origins
        if origins:
            rows = list(physical)
            for block, origin in origins.items():
                rows.append(physical[origin-1])
                books[block], scope_by_block[block] = books[origin], scope_by_block[origin]
            # Only the encoding view is extended. No extra declarations,
            # symbols, route candidates or public entries are registered.
            inventory = replace(inventory, units=rows)
    # VariableSize.csv fixes the single-letter banks and RESULTS at 200.
    # RESULTS is text, so it is not in the numeric sum_sizes table.
    size_csv = [(s.path, s.digest) for s in inventory.manifest if s.path.casefold() == 'csv/variablesize.csv'] == [
        ('CSV/VariableSize.csv', 'b3fddc52f05987baa09cf868f5209801b29603d983cc32dcaf5b3c29fc13c787')]
    array_sizes = {}
    if boot22_blocks and size_csv:  # VariableSize.csv:24,26,38,70,121,122
        if not _index_shadowed('TARGET', table):
            array_sizes['TARGET'] = 300
        if not _index_shadowed('PLAYER', table):
            array_sizes['PLAYER'] = 200
        if table.sum_sizes.get('RESULT') == 500 and not _index_shadowed('RESULT', table):
            array_sizes['RESULT'] = 500
        if not _index_shadowed('RESULTS', table):
            array_sizes['RESULTS'] = 200
        if table.sum_sizes.get('ARG') == 200 and not _index_shadowed('ARG', table):
            array_sizes['ARG'] = 200
        if not _index_shadowed('ARGS', table):
            array_sizes['ARGS'] = 100

    def approved_bank(bank):
        table = getattr(inventory, 'symbols', None)
        if bank in _CELL_LETTERS:
            return (inventory.linked and getattr(table, 'game', False) and table.native
                    and table.sum_sizes.get(bank) == 200 and not table.has_shared(bank) and size_csv)
        # Old writable wires keep their spelling. In a real linked game they
        # must pass the same independent owner and declaration proof as erh.*.
        wire = 'erh.' + bank if bank in _GAME_FIELDS and inventory.linked and getattr(inventory.symbols, 'game', False) else bank
        if wire in _ERH:
            field = _ERH[wire]
            table = inventory.symbols
            decl = table.shared_decl(field.name) if inventory.linked and getattr(table, 'game', False) else None
            if (not decl or not 0 <= decl.source < len(inventory.manifest)
                    or decl != replace(field, source=decl.source)):
                return False
            header = inventory.manifest[decl.source]
            if header.kind != 'erh' or (header.path, header.digest) != _ERH_HEADERS[wire]:
                return False
        if bank in _GAME_FIELDS:
            table = getattr(inventory, 'symbols', None)
            decl = table.shared_decl(bank) if table is not None else None
            if not decl or decl.name != bank or (decl.kind, decl.size, decl.save, decl.chara) != _GAME_FIELDS[bank] or (
                    decl.global_save or any(v is not None for v in (decl.second, decl.third, decl.initial,
                                                                   decl.initial_strings, decl.const_values, decl.const_strings))):
                return False  # No binding: callers get a normal CAPABILITY_DENIED.
        return True

    static_checks = {}
    for block, (src, u, cause) in enumerate(inventory.units, 1):
        loc = src.path, u.header.line
        book = books[block]
        if block in ordered_events and u.ops and u.ops[0].kind in ('event-priority', 'event-later'):
            u = replace(u, ops=u.ops[1:])
        if not cause and u.adapted_return:
            native = (not u.author and getattr(src, 'kind', None) == 'erb' and inventory.linked
                      and getattr(inventory.symbols, 'native', False))
            if native and u.native_end is None and _proved_select_falloff(u, inventory):
                u = replace(u, adapted_return=False)
            elif not native or not u.native_method_tail():
                cause = 'incomplete or ambiguous declaration'
        if not cause and (not u.ops or u.name != u.source_name.casefold() or
                          (block not in ordered_events and not (
                              u.name.startswith('com') and SYSTEM_NUMBER.fullmatch(u.name) and winners.get(u.name) == loc
                              and inventory.linked and book is None and not u.author and not u.params and not u.method
                              and scope_by_block[block] in (None, ('public', PUBLIC)))
                           and not _scope_declaration_ok(scope_by_block[block], u.name, origins.get(block, block), names, scoped, EVENTS,
                                                         event_routes)) or
                          (book is not None and u.name in ('system_title', 'system_loadend'))):
            cause = 'incomplete or ambiguous declaration'
        if not cause:
            try:
                symbols = getattr(inventory, 'symbols', None)
                defaults = (symbols.sum_sizes if inventory.linked and not u.author and getattr(src, 'kind', None) == 'erb'
                            and getattr(symbols, 'game', False) and symbols.native else None)
                if (defaults is not None and book is None and scope_by_block[block] == ('public', PUBLIC)
                        and u.source_name in v_stores and not any(canonical_key(d.name) == 'V' for d in u.private)):
                    # S15 already emits write.V. Verify only the original V[0]
                    # stores here; no vector, alias or personal-cell grant.
                    for op in u.ops:
                        if (op.kind == 'store' and type(op.value) is Store and op.value.dest == Slot('V', (0,))
                                and not batch92(src, u, op, scope=scope_by_block[block], book=book,
                                                symbols=symbols, manifest=inventory.manifest)):
                            raise ValueError('CAPABILITY_DENIED: unproved public V store')
                if (u.name == 'qol_db_init' and defaults is not None and system_unit(block, src, u)
                        and (src.path, src.digest) == (TR_INIT_PATH, TR_INIT_DIGEST)):
                    u = replace(u, ops=tuple(_translation_ops(u, inventory.xml_pages)))
                if u.name in ('qol_card_init', 'qol_card_load_defs', 'portrait_map_init', 'img_sql_init'):
                    from .terms import QOL_TABLES, QOL_SITES
                    bound = []
                    for op in u.ops:
                        if (op.kind == 'store' and isinstance(op.value.value, Builtin)
                                and op.value.value.name in QOL_TABLES):
                            wire = op.value.value.name
                            _, module, row = wire.split('.')
                            stem, _, digest, _, _ = QOL_SITES[module]
                            page = getattr(inventory, 'table_pages', {}).get(module)
                            if (defaults is None or op.value.value.args or op.at.line != int(row)
                                    or src.path != f'ERB/魔改内容/qol/{stem}.ERB' or src.digest != digest
                                    or not page or sha256(page.encode()).hexdigest() != QOL_TABLES[wire]):
                                raise ValueError('PACK_CAPABILITY: missing registered business table')
                            op = op._replace(value=op.value._replace(value=Builtin(wire, (Literal(page),))))
                        bound.append(op)
                    u = replace(u, ops=tuple(bound))
                if u.name == 'create_bbas_database' and src.path == 'ERB/BODY_INFO/BBAS_DATASET.ERB':
                    pages = getattr(inventory, 'xml_pages', {})
                    bound_ops = []
                    for op in u.ops:
                        if op.kind == 'string-store' and isinstance(op.value.value, Builtin) and op.value.value.name.startswith('host.xml.'):
                            row = op.at.line
                            if (defaults is None or row not in pages or op.value.value != Builtin(f'host.xml.{row}', ())
                                    or src.digest != '39b398c8b653a8739b7ae655a5fc1a9dc40e93c03206b505ab8ff0acdec9ef01'):
                                raise ValueError('PACK_CAPABILITY: unregistered XML resource')
                            lookup = Builtin(op.value.value.name, (Literal(pages[row]),))
                            op = op._replace(value=TextStore(op.value.dest, lookup))
                        bound_ops.append(op)
                    u = replace(u, ops=tuple(bound_ops))
                # Only a proved public original may relocate the shared MARK cell.
                # Check the raw operands before REF specialization rewrites slots.
                sender_wires = ()
                if defaults is not None and block not in origins and system_unit(block, src, u):
                    u, sender_wires = prepare_sender(inventory, src, u, public_system=True)
                u = _anchor_projected_spans(u, src.path)
                if defaults is not None and ref_layouts is not None:
                    if (size_csv and block in ref_layouts.entries and any(o.kind == 'copy-array'
                            and o.value.dest == 'RESULTS' for o in u.ops) and not _index_shadowed('RESULTS', symbols)):
                        defaults = dict(defaults, RESULTS=200)
                    if block in boot22_blocks:
                        defaults = _SystemFrameSizes(defaults, array_sizes)
                    u = ref_layouts.closed(block, u, names, inventory.linked)
                else:
                    u = _closed_unit(u, names, inventory.linked)
                # Inspect the banks that will actually be allocated, after REF
                # specialization but before frame lowering erases declarations.
                large = [(d.at, d.size, getattr(d, 'second', 1)) for d in u.private
                         if hasattr(d, 'size') and not getattr(d, 'const', False)
                         and d.size * getattr(d, 'second', 1) > 1000] if block in boot22_blocks else ()
                if ref_layouts is not None and block in ref_layouts.entries:
                    u = ref_layouts.frame_for(ref_layouts.entries[block], defaults=defaults, symbols=symbols,
                                              closed=u, checked_erh=approved_bank, static_checks=static_checks)
                else:
                    shape = linked_layouts.get(block)
                    u = _frame_unit(u, defaults=defaults, symbols=symbols, ref_shapes=shape, checked_erh=approved_bank,
                                    method_names=ref_layouts.method_names.get(block) if ref_layouts else None)
                if defaults is not None and not u.private:
                    host_bound.add(block)
                    writes.update(sender_wires)
                    if large:
                        owner = WIDE_OWNERS.get((src.path, src.digest))
                        original = inventory.units[block-1][1]
                        if (not owner or original.header.line != owner[0] or names[original.name] != 1
                                or large != [(owner[2], 100, 15) if owner[0] == 148 else (owner[2], 1200, 1)]
                                or owner[0] == 2 and not size_csv):
                            raise ValueError('CAPABILITY_DENIED: unregistered wide frame owner')
                        wide_blocks.add(block)
            except (ValueError, RecursionError) as exc:
                cause = str(exc)
        if cause:
            failed[block] = cause
            continue
        params = tuple(TEXT if is_text(p.dest) else I64 for p in u.params)
        result = TEXT if u.returns == 'str' else I64 if u.method or any(
            o.kind in ('return', 'return-values') for o in u.ops) else VOID
        signature = signatures.setdefault((params, result), len(signatures)+1)
        if book and book[0] is not None and book[1] and not u.method:
            # Full game only. Keep evaluation order; the literal axis has no
            # side effects. Dynamic indices and compound writes need other grants.
            ops = []
            for op in u.ops:
                v = op.value
                if (op.kind == 'store' and type(v) is Store and v.operator == '=' and
                        type(v.dest) is Slot and v.dest == Slot('TFLAG', (192,))):
                    op = op._replace(value=v._replace(dest=Slot(_COM_RESULT, ())))
                    writes.add(_COM_RESULT)
                ops.append(op)
            u = replace(u, ops=tuple(ops))
        targets[block] = _Target(u, block, signature, params, result)
    # Only a linked public physical declaration in the original ERB manifest
    # can request a system port. A scope override or an owner-less draft is
    # insufficient. The host still authenticates the active stack and state.
    system_requests = {}
    title_globals = title_first = None
    personal_cells = {}
    display_requests = {}
    event_headers = set()
    personal_root = (BASE / PERSONAL).as_posix() + '/'
    for block in host_bound:
        src, caller, _ = inventory.units[block-1]
        loc = src.path, caller.header.line
        book, scope = books[block], scope_by_block[block]
        presentation = block in boot22_blocks
        if (book and type(book[0]) is int and book[1] and native_source(src, caller)
                and isinstance(scope, tuple) and len(scope) == 3 and scope[:2] == book
                and src.path.startswith(personal_root)):
            parts = src.path[len(personal_root):].split('/')
            old = parts[0].startswith('【')
            owner = parts[:1] if old else parts[:2]
            number = parts[0][1:].partition('】')[0] if old else parts[0].split(' ', 1)[0]
            if (tuple(owner) == scope[2] and len(parts) > len(owner) and number.isdecimal()
                    and int(number) == book[0] and (parts[0].partition('】')[2] if old else parts[1]) == book[1]
                    and all(p and p not in ('.', '..') and '\\' not in p for p in parts)):
                presentation = boot22_native(table)
                # A canonical event and its sender adapter enter at the same
                # header. This is only a CFG proof, independent of publication.
                key = event_routes.get(block)
                if (key and keys[key] == 1 and block not in origins and boot22_native(table)
                        and key == ('kojo', *book, 'event', caller.source_name, '')
                        and caller.name == caller.source_name.casefold()
                        and (q := QUALIFIED.match(caller.name)) and int(q[3]) == book[0]):
                    event_headers.add(block)
                # Restore only the personal procedure's own scalar SET/FOR.
                cells = {o.value.dest.bank for o in caller.ops if o.kind == 'store' and type(o.value) is Store}
                cells.update(o.value.counter.bank for o in caller.ops if o.kind == 'for' and type(o.value) is Counted)
                cells &= {'A', 'I'}
                if cells:
                    cells.difference_update(canonical_key(d.name) for d in caller.private)
                    personal_cells[block] = {n for n in cells if not _index_shadowed(n, table)}
        # Alignment changes only the display. Neither a caller of FULLCUTIN
        # nor a book with its own ALIGNMENT gets system-service privileges.
        if presentation and src.path in boot22.SOURCES and block not in origins and not caller.method:
            ports = {o.kind for o in caller.ops if o.kind in boot22.ALIGNMENTS
                     and (src.path, src.digest, *o.at) in boot22.ALIGNMENTS[o.kind]}
            if ports:
                display_requests[block] = ports
                writes.update(ports)
        if system_unit(block, src, caller):
            ports = system_requests[block] = set()
            if (block in boot22_blocks and names[caller.name] == 1 and not caller.method
                    and caller.params == (Parameter(Slot('PLAYER', (0,)), None),)
                    and boot22.PLAYER_HEADERS.get(caller.source_name) == (src.path, src.digest, *caller.header)
                    and array_sizes.get('PLAYER') == 200):
                ports.add(boot22.PLAYER_INPUT)
            if (caller.name == 'system_title' and not caller.method and not caller.params
                    and block not in origins and names[caller.name] == 1 and caller.header.line == 3
                    and (caller.source_name, src.path, src.digest) == _NATIVE_SITES[_TITLE_LOAD][1:4]
                    and caller.ops[:5] == targets[block].unit.ops[:5] == _TITLE_START):
                title_globals = block
                unit = targets[block].unit
                init = Op('title-globals', None, _TITLE_START[1].at)
                ops = unit.ops
                if any(s.route[4] == 'begin.first' for s in compat) and _title_first(caller.ops) is not None:
                    first = _title_first(ops)
                    if first is not None:
                        title_first, ops = block, first
                targets[block].unit = replace(unit, ops=(ops[0], init, *ops[5:]))
            if block in boot22_blocks and src.path in boot22.SOURCES:
                for op in caller.ops:
                    wire = op.kind
                    if (wire == 'store' and type(op.value) is Store and op.value.dest == Slot('RESULT', (0,))
                            and op.value.operator == '=' and type(op.value.value) is Builtin):
                        wire = op.value.value.name
                    elif wire == 'if' and type(op.value) is Builtin:
                        wire = op.value.name
                    elif wire == 'print-values' and len(op.value) == 1 and type(op.value[0]) is Builtin:
                        wire = op.value[0].name
                    if wire == 'closed.list_cell':
                        wire = boot22.LIST + 'cell'
                    if wire not in boot22.ALIGNMENTS and (src.path, src.digest, *op.at) in boot22.PINS.get(wire, ()):
                        if wire == boot22.LIST + 'cell':
                            helper = 'get_int_by_name_elem'
                            child = declarations.get(helper)
                            if names[helper] != 1 or child not in targets or child not in boot22_blocks:
                                continue
                            origin, method, _ = physical[child-1]
                            if (origin.path != boot22.ROSTER_FUNC or origin.digest != boot22.SOURCES[origin.path][0]
                                    or method.header.line != 305 or method.returns != 'int' or not method.method
                                    or targets[child].parameters != (I64, TEXT, I64) or not size_csv
                                    or any(p.default is None for p in method.params)
                                    or not all(approved_bank(n) for n in ('erh.CHRLIST', 'erh.COLUMN_NAME'))):
                                continue
                            reverse[child].add(block)
                        elif wire in boot22.LIST_ARGS and not approved_bank('LIST_BY_DT_XML'):
                            continue
                        ports.add(wire)
    reads = read_requirements(((t.block, t.unit) for t in targets.values()), system_requests=system_requests)
    # Scene returns are installed by E. Within a linked game CALL discards
    # the numeric value and TRYCALLFORM receives only a hit flag. Materialize
    # the procedure's RESULT when the game actually observes that bank.
    result_procedures = set()
    if inventory.linked and any(g.name == 'RESULT' for g in reads):
        for block in system_requests:
            u = targets[block].unit
            if (u.ordered_compounds and not u.method and u.native_end is None
                    and u.name not in EVENTS and u.name not in SYSTEM and not SYSTEM_NUMBER.fullmatch(u.name)
                    and any(op.kind == 'return' for op in u.ops)):
                result_procedures.add(block)
        if result_procedures and approved_bank('RESULT'):
            writes.add('write.RESULT')
    approved = []
    for grant in reads:
        if grant.name == 'system.save-mark':
            if 'erh.NEW_SAVE_MARK' in _ERH and approved_bank('erh.NEW_SAVE_MARK'):
                approved.append(grant.name)
            continue
        if grant.name == 'W52_ERD_TALENT':
            # ERDNAME needs the installed table identity, not a cell value.
            if 'erh.M_TALENT' in _ERH and approved_bank('erh.M_TALENT'):
                approved.append(grant.name)
            continue
        if grant.name.startswith('bulk.'):
            _, action, *fields_used = grant.name.split('.')
            banks = [_bulk_bank(n, action) for n in fields_used]
        else:
            banks = [grant.name.split('.', 2)[2] if grant.name in _FILLS else grant.name.removeprefix('write.')]
        if all(map(approved_bank, banks)):
            approved.append(grant.name)
    if wide_blocks:
        requests = read_requirements(((b, targets[b].unit) for b in wide_blocks if b in targets),
                                     system_requests=system_requests)
        approved.extend('wide.' + g.name[6:] for g in requests if g.name in FRAME_SERVICES
                        and 'wide.' + g.name[6:] in WIDE_SERVICES)
    bindings, permits = _native_descriptors(approved + [s.items[0][1] for s in compat] + sorted(writes))
    from .w3_batch_caps_funcs import link_batch
    bindings = link_batch(inventory, targets, bindings)
    if (grants and tuple(grants) != bindings) or tuple(compat) != permits:
        raise ValueError('PACK_CAPABILITY: unexpected native grants or sites')
    restricted = {b.name: b for b in bindings
                  if b.name in SYSTEM_EFFECTS or b.name in boot22.PINS or b.name == boot22.TIMER or b.name in WIDE_SERVICES}
    trusted = _bindings(b for b in bindings if b.name not in restricted and (b.mode != 5 or dispatch_signature(b.name)))
    compiled, graph = {}, {}
    phase_sites, scene_roots = defaultdict(dict), defaultdict(list)
    emitted_scenes = set()
    load_permits = {s.route[4] for s in permits if bindings[s.binding-1] ==
                    Binding(s.binding, 'compat', s.route[4], (), 0, 5, 4)}
    frozen_sites = getattr(inventory, 'frozen_targets', {})
    qol_frames = set()
    for t in targets.values():
        try:
            resolved, redirects = {}, {}
            # Projected calls no longer carry routes. Keep the source sites
            # indexed once, including envelopes closed during REF relocation.
            owner_src, original, _ = inventory.units[t.block-1]
            if original.source_name == 'QOL_SORT_LIST' and any(o.kind == 'qol-sort' or any(
                    type(v) is Builtin and v.name in ('closed.qolexists', 'closed.qolvalue')
                    for v in _private_terms(o.value)) for o in original.ops):
                from .w3_f0d1 import QOL, QOL_SHA
                if (t.block not in system_requests or original.header.line != 272 or original.method
                        or (owner_src.path, owner_src.digest) != (QOL, QOL_SHA)):
                    raise ValueError('CAPABILITY_DENIED: unproved QOL frame')
                qol_frames.add(t.block)
            if owner_src.path == SENDER and (original.source_name, original.header.line) in TIER_OWNERS.values():
                for site in original.ops:
                    if site.at not in TIER_OWNERS:
                        continue
                    expected = frozen_sites.get(site.at)
                    if (expected is None or not expected and site.at.line != 1135
                            or owner_src.digest != SENDER_SHA or t.block not in system_requests):
                        raise ValueError('CAPABILITY_DENIED: missing frozen site evidence')
                    for name, loc in expected:
                        if names[name] != 1 or name not in declarations:
                            raise ValueError('CAPABILITY_DENIED: ambiguous frozen identity')
                        item, child, cause = physical[declarations[name]-1]
                        if ((item.path, child.header.line) != loc or child.name != name or child.method or child.author
                                or cause != 'unresolved source/event' or manifest.get(item.path) != item.digest
                                or unique_paths[item.path.casefold()] != 1):
                            raise ValueError('CAPABILITY_DENIED: lost frozen identity')
                    if site.kind in ('try-form-args', 'try-catch-form-args') and {name for name, _ in expected} != {
                            o.value for o in t.unit.ops if o.at == site.at and o.kind == 'capability-denied'}:
                        raise ValueError('CAPABILITY_DENIED: missing frozen arm')
            form_sites = {o.at for o in original.ops if o.routes is not None}
            form_sites.update(o.at for o in t.unit.ops if o.kind == 'select' and o.routes is not None)
            for op_index, op in enumerate(t.unit.ops):
                if op.kind in boot22.ALIGNMENTS and (
                        op != Op(op.kind, None, op.at) or op not in original.ops
                        or (owner_src.path, owner_src.digest, *op.at) not in boot22.ALIGNMENTS[op.kind]):
                    raise ValueError('CAPABILITY_DENIED: unbound display alignment')
                if op.kind == 'title-globals' and (t.block != title_globals or op_index != 1):
                    raise ValueError('CAPABILITY_DENIED: title global slot outside startup')
                if op.kind in INPUT_MACROS.values() and (
                        t.block not in system_requests or (owner_src.path, owner_src.digest) != MACRO_SOURCE
                        or original.name != 'macro_preset_set' or original.header.line != 782 or original.method
                        or not macro_site(op.kind, op.at.line) or op not in original.ops or op.value is not None
                        or op.routes is not None or op.exact_target is not None):
                    raise ValueError('CAPABILITY_DENIED: input macro source')
                if op.kind == 'host.key_triggered' and (t.block not in host_bound or t.unit.author
                        or op.routes is not None or op.exact_target is not None or op.value is None
                        or type(op.value) is tuple or is_text(op.value)):
                    raise ValueError('CAPABILITY_DENIED: unbound key instruction')
                if op.kind == 'w4-binput':
                    from .w4_d_pack import button_bound
                    if (t.block not in host_bound or t.block in origins or original.method or original.author
                            or op not in original.ops or op.routes is not None or op.exact_target is not None
                            or not button_bound(owner_src, op)):
                        raise ValueError('CAPABILITY_DENIED: unbound W4 button input')
                if op.kind == 'button-input-int':
                    # IntButton is an Interact, never a generic RESULT write or
                    # an Effect. Only the default may contain a live expression.
                    src, caller, _ = inventory.units[t.block-1]
                    scope = scope_by_block[t.block]
                    if (t.block not in host_bound or caller.issues or caller.method or not src.digest
                            or manifest.get(src.path) != src.digest or unique_paths[src.path.casefold()] != 1
                            or isinstance(scope, tuple) and scope[0] in ('unassigned', 'unscoped')
                            or op.routes is not None or op.exact_target is not None or type(op.value) is not tuple
                            or len(op.value) > 4 or op.value and (op.value[0] is None or is_text(op.value[0]))
                            or any(type(x) is not int for x in op.value[1:])):
                        raise ValueError('CAPABILITY_DENIED: unbound button input')
                if op.kind == 'capability-denied' or (op.kind in ('try-form', 'try-catch-form')
                        and op.at in TIER_SEND and owner_src.path == SENDER and frozen_sites.get(op.at) != ()):
                    frozen = dict(frozen_sites.get(op.at, ()))
                    src, caller, _ = inventory.units[t.block-1]
                    wire = f'denied.{op.at.line:04}'
                    if (wire not in load_permits or wire not in DENIED_SITES or t.block in origins
                            or not inventory.linked or caller.author or caller.method or names[caller.name] != 1
                            or (caller.source_name, src.path, src.digest, op.at) != _NATIVE_SITES[wire][1:]):
                        raise ValueError('CAPABILITY_DENIED: unauthenticated refusal')
                    if op.at in K49_DENIED:
                        if (op not in caller.ops or op.value is not None or caller.params or caller.header.line != 5
                                or scope_by_block[t.block] != (49, K49_BOOK[1], K49_BOOK)):
                            raise ValueError('CAPABILITY_DENIED: K49 owner')
                    elif (not frozen or t.block not in system_requests or
                          TIER_OWNERS.get(op.at) != (caller.source_name, caller.header.line)):
                        raise ValueError('CAPABILITY_DENIED: sender owner')
                    elif op.kind == 'capability-denied':
                        if op.value not in frozen or not any(o.at == op.at and (op.value, ('deny-tier2',)) in
                                                             (o.routes or ()) for o in caller.ops):
                            raise ValueError('CAPABILITY_DENIED: unproved frozen target')
                    else:
                        # Open nullary forms still delegate every other key to
                        # the original dispatcher, with the exact sampled key.
                        if op.routes != ():
                            raise ValueError('CAPABILITY_DENIED: unexpected frozen dispatch')
                        phase_sites[t.block][op.at] = (wire, tuple(physical[declarations[n]-1][1].source_name
                                                                  for n in sorted(frozen)))
                        continue
                    phase_sites[t.block][op.at] = wire
                    continue
                if op.kind == 'callsharp-offline':
                    src, caller, _ = inventory.units[t.block-1]
                    pins = {span: wire for wire, (span, _) in SHARP_SITES.items()}
                    if (t.block not in system_requests or t.block in origins or not inventory.linked
                            or (src.path, src.digest) != (SHARP_SOURCE, SHARP_DIGEST)
                            or caller.source_name != 'CHAT_ACTION' or caller.header.line != 19
                            or caller.params or caller.method or names[caller.name] != 1
                            or not load_permits.issuperset(SHARP_SITES) or op not in caller.ops
                            or op.value is not None or op.routes is not None or op.exact_target is not None
                            or tuple(o.at for o in t.unit.ops if o.kind == op.kind) != tuple(pins)):
                        raise ValueError('CAPABILITY_DENIED: unbound offline CALLSHARP')
                    # Protect the entire reverse closure, never add an Effect.
                    system_requests[t.block].add(pins[op.at])
                    phase_sites[t.block][op.at] = pins[op.at]
                    continue
                if op.kind in ('load-character', 'load-live'):
                    src, caller, _ = inventory.units[t.block-1]
                    wire = _load_site(src, caller, t.unit, op)
                    if (wire not in load_permits or t.block not in system_requests or t.block in origins
                            or names[caller.name] != 1 or op.at in phase_sites[t.block]
                            or op.kind == 'load-character' and not approved_bank('RANDOM_CHARANUM')):
                        raise ValueError('CAPABILITY_DENIED: unbound system load')
                    if wire == 'load-character.mob':
                        # The snapshot is only one arm of COM444. Keep both
                        # real calls and the immediately preceding tail drop.
                        actor = Slot('RANDOM_CHARANUM', (0,))
                        if (phase_sites[t.block].get(Span(94, 2512, 2578)) != 'TEMP_MOB'
                                or not any(o.at == Span(97, 2616, 2637) and o.kind == 'call'
                                           and o.value == Call('load_mobgirl', (0,)) for o in t.unit.ops)
                                or not any(o.at == Span(117, 3117, 3172) and o.kind == 'trycall'
                                           and o.value == Call('ca_load_csv_slot', (actor, Literal('TEMP_MOB')))
                                           for o in t.unit.ops)
                                or not any(nxt is op and prev.at == Span(121, 3210, 3236)
                                           and prev.kind == 'delete-character' and type(prev.value) is Slot
                                           and prev.value == actor for prev, nxt in zip(t.unit.ops, t.unit.ops[1:]))):
                            raise ValueError('CAPABILITY_DENIED: incomplete COM444 restore chain')
                    # Mark the entire reverse closure as protected, but never
                    # include a scheduler rendezvous in the Effect grants.
                    system_requests[t.block].add(wire)
                    phase_sites[t.block][op.at] = wire
                    continue
                if op.kind == 'save-character':
                    src, caller, _ = inventory.units[t.block-1]
                    if (not inventory.linked or t.block not in host_bound or books[t.block] is not None
                            or caller.source_name != 'COM444' or names['com444'] != 1 or caller.header.line != 6
                            or caller.author or caller.method or caller.params or op.routes is not None
                            or src.path != 'ERB/コマンド関連/COMF/日常系/COMF444 女の子を物色.ERB'
                            or src.digest != 'bca8869a19eba5bf48e33b3b2ff1118f32b5169790cdad3efaa981a33365531a'
                            or op.at != Span(94, 2512, 2578) or not any(s.route[4] == 'begin.train' for s in compat)):
                        raise ValueError('CAPABILITY_DENIED: character snapshot owner')
                    phase_sites[t.block][op.at] = 'TEMP_MOB'
                    continue
                if op.kind == 'begin':
                    wire = 'begin.' + op.value.lower()
                    if op.value == 'AFTERTRAIN':
                        wire = next((w for w, pin in _AFTERTRAIN.items() if pin[3].line == op.at.line), None)
                    if (wire not in _PHASE_SITES or not inventory.linked or not any(s.route[4] == wire for s in compat)
                            or wire == 'begin.first' and t.block != title_first
                            or wire in _AFTERTRAIN and (op.value != 'AFTERTRAIN' or scope_by_block[t.block] not in (None, ('public', PUBLIC)))):
                        raise ValueError('CAPABILITY_DENIED: unbound BEGIN')
                    owner, path, digest, pin, start = _PHASE_SITES[wire]
                    src, caller, _ = inventory.units[t.block-1]
                    if (caller.source_name != owner or caller.author or caller.method or caller.params
                            or books[t.block] is not None or op.routes is not None
                            or (t.block not in ordered_events if caller.name in EVENTS else names[caller.name] != 1)
                            or wire in _AFTERTRAIN and caller.header.line != {'COM403': 5, 'EVENTCOMEND': 8, 'OYASUMI': 138}[owner]
                            or (src.path, src.digest) != (path, digest) or op.at != Span(pin.line, start, pin.stop)):
                        raise ValueError('CAPABILITY_DENIED: BEGIN origin')
                    for entry, variant, child in _phase_routes(op.value, scene_members, inventory.units, winners, ordered_events):
                        if (books[child] is not None or scope_by_block[child] not in (None, ('public', PUBLIC))
                                or child not in targets):
                            raise ValueError('blocked dependency: scene ' + entry)
                        reverse[child].add(t.block)
                        scene_roots[t.block].append((('system', PUBLIC, '', 'scene', entry, variant), child))
                    phase_sites[t.block][op.at] = op.value
                    continue
                edges = calls(op.value)
                if op.kind == 'select' and op.routes:
                    # Even a failed conversion needs a unique, executable declaration.
                    edges = (*edges, *(Call(n, ()) for n, steps in op.routes if steps is None))
                for call in edges:
                    name = call.name.casefold()
                    variant = None
                    if isinstance(call, Method) and ref_layouts and '\0' in name:
                        name, variant = ref_layouts.method_targets.get((t.block, name), (name, None))
                    if name not in names:
                        raise ValueError(f'SPEC_CONFLICT: missing static target {name}')
                    if name in ('ca_load_csv_slot', 'handle_save_slot_action', 'load_mobgirl'):
                        src, caller, _ = inventory.units[t.block-1]
                        if (t.block not in system_requests or t.block in origins or names[caller.name] != 1
                                or names[name] != 1 or not _load_caller(src, caller, t.unit, op, call)):
                            raise ValueError('CAPABILITY_DENIED: unproved system load argument')
                    if name == 'real_time_save':
                        # The site alone is not an implementation. Keep normal
                        # resolution and reverse-edge failure propagation below.
                        from .compiler import SAVE_SOURCE, SAVE_DIGEST
                        source, caller, _ = inventory.units[t.block-1]
                        shop = caller.name == 'usershop'
                        saving = shop and op.at.line == 412
                        wire = 'shop.save' if saving else _SHOP_MANAGE if shop else _TITLE_LOAD
                        _, owner, path, digest, pin = _NATIVE_SITES[wire]
                        if (not inventory.linked or not any(s.route[4] == wire for s in compat)
                                or names[name] != 1 or names[owner.casefold()] != 1 or books[t.block] is not None
                                or caller.source_name != owner or caller.author or caller.method or caller.params
                                or (source.path, source.digest) != (path, digest) or caller.header.line != (322 if shop else 3)
                                or op.kind != 'call' or op.routes is not None or call is not op.value
                                or saving and (call.args != (1001,) or op.exact_target is not None or not all(
                                    'erh.' + n in _ERH and approved_bank('erh.' + n)
                                    for n in ('MAIN_MAP', 'GMF_HOME_MAP', 'GENSOKYO_MAP_FIX', 'NEW_SAVE_MARK')))
                                or op.at != Span(pin.line, 12735 if saving else 12792 if shop else 3725, pin.stop)):
                            raise ValueError('CAPABILITY_DENIED: system-only Real_Time_Save')
                        child = declarations[name]
                        source, loader, cause = inventory.units[child-1]
                        if (cause or loader.issues or loader.author or loader.method or books[child] is not None
                                or loader.source_name != 'Real_Time_Save' or loader.header.line != 6
                                or (source.path, source.digest) != (SAVE_SOURCE, SAVE_DIGEST)):
                            raise ValueError('blocked dependency: real_time_save')
                        if saving:
                            phase_sites[t.block][op.at] = wire
                    caller_scope = scope_by_block[t.block]
                    candidates = scoped.get((caller_scope, name), ())
                    counter = None
                    if (op.at.line == 1244 and owner_src.path == SENDER and op.at in form_sites
                            and call is op.value and getattr(inventory, 'counter_arm', None)
                            and not candidates and t.block in system_requests and t.block not in origins
                            and names[original.name] == names[name] == 1):
                        from .w3_f0d1 import K49, counter_target
                        if unique_paths[K49.casefold()] == 1 and manifest.get(K49) == inventory.counter_arm.digest:
                            counter = counter_target(owner_src, original, t.unit.ops, op_index,
                                                     inventory, targets, declarations[name])
                            if counter is not None:
                                candidates = (counter,)
                    if not candidates and scope_by_loc is not None:
                        candidates = scoped.get((('public', PUBLIC), name), ())
                        if not candidates and isinstance(shared_edges, dict):
                            provider = shared_edges.get((caller_scope, name))
                            if provider is not None:
                                candidates = scoped.get((provider, name), ())
                        # Never let a projected FORM arm, event route or missing
                        # fairy proof acquire authority from a surviving body.
                        if (not candidates and inventory.linked and names[name] == 1 and not t.unit.author
                                and name not in SYSTEM and not SYSTEM_NUMBER.fullmatch(name)
                                and name not in ('tf_player_name', 'tf_text_color', 'tfdp_taste')
                                and declarations[name] not in event_routes and op.routes is None
                                # A later I64 tail rewrite must not turn a unique
                                # foreign spelling into proof of a callable edge.
                                and not (t.result == I64 and op.kind in ('jump', 'tryjump') and call is op.value)
                                and op.kind != 'form-jump' and op.at not in form_sites):
                            candidates = (declarations[name],)
                    elif not candidates and (names[name] == 1 or name in winners):
                        candidates = scoped.get((None, name), ())
                    if len(candidates) != 1 or name in EVENTS:
                        raise ValueError(f'SPEC_CONFLICT: ambiguous or foreign static target {name}')
                    child = candidates[0]
                    declaration = physical[child-1][1]
                    if (child != counter and op.at in form_sites and type(call) is Call and (declaration.author or not (
                            scope_by_block[child] == caller_scope and books[child] == books[t.block]
                            or books[child] is None and scope_by_block[child] in (None, ('public', PUBLIC))))):
                        if (call is not op.value or t.block not in system_requests or names[name] != 1
                                or not sender_call(inventory, t.block, child, t.unit.ops, op_index)):
                            raise ValueError(f'SPEC_CONFLICT: foreign procedure form {name}')
                    if name == 'load_mobgirl':
                        # The two modes lead to the same real menu. DIM.ERH
                        # pins both MAXMOB and the 20-element place vector.
                        # Never let a same-name stub replace its numbered loads.
                        source = physical[child-1][0]
                        _, _, path, digest, _ = _NATIVE_SITES['load-character.mob']
                        stem = Builtin('TOSTR', (Slot('LOCAL', (0,)),))
                        loads = [o for o in declaration.ops if o.kind == 'load-character']
                        if (child not in system_requests or (source.path, source.digest) != (path, digest)
                                or declaration.source_name != 'LOAD_MOBGIRL' or declaration.header != Span(241, 6407, 6425)
                                or declaration.method or len(declaration.params) != 1
                                or declaration.params[0].dest != Slot('ARG', (0,)) or not approved_bank('MOBGIRL_PLACE')
                                or _ERH_HEADERS.get('erh.MOBGIRL_PLACE') != ('ERB/DIM.ERH',
                                    'a172c88a9549e17383bda82737cd95e317bd4851a0c0c51af0141eab1c1de14e')
                                or not any(o.kind == 'call' and o.at == Span(242, 6427, 6453)
                                           and o.value == Call('print_saved_girl_list', ()) for o in declaration.ops)
                                or tuple(o.at for o in loads) != (
                                    Span(268, 7202, 7228), Span(293, 7831, 7855), Span(308, 8462, 8487))
                                or any(o.value != (stem,) or o.routes is not None or o.exact_target is not None for o in loads)):
                            raise ValueError('blocked dependency: load_mobgirl')
                    if name in ('ca_load_csv_slot', 'handle_save_slot_action'):
                        required = 'load-character' if name == 'ca_load_csv_slot' else 'load-live'
                        # A same-name stub cannot satisfy the pinned call. The
                        # actual load op is checked on its own block, even when
                        # the callee occurs later in the physical ordering.
                        if required not in load_permits or not any(row.kind == required for row in declaration.ops):
                            raise ValueError('blocked dependency: ' + name)
                    if variant is not None:
                        if ((origins.get(variant) != child and not (variant == child and child in ref_layouts.shared))
                                or not declaration.method or t.block not in host_bound):
                            raise ValueError('SPEC_CONFLICT: unproved REF method specialization')
                        child = variant
                    player = boot22.PLAYER_INPUT in system_requests.get(child, ())
                    if not declaration.method and not player and any(p.default is None for p in declaration.params):
                        if (call is not op.value or ref_layouts is None or t.block not in host_bound
                                or not ref_layouts.allows(t.block, op, child)):
                            raise ValueError('SPEC_CONFLICT: foreign or indirect frame borrow')
                        child = ref_layouts.destinations[t.block, op.at, child]
                    if child not in targets:
                        raise ValueError(f'blocked dependency: {name}')
                    if ref_layouts and child in ref_layouts.shared and (
                            t.block not in system_requests or child not in system_requests):
                        raise ValueError('CAPABILITY_DENIED: foreign shared REF')
                    callee = targets[child]
                    if callee.unit.params and type(callee.unit.params[0]) is _RoleInput:
                        valid = (isinstance(call, Method) and op.at not in form_sites if declaration.method else
                                 player and op.kind == 'call' and call is op.value and op.exact_target is None)
                        if (child not in system_requests or t.block not in system_requests or names[name] != 1
                                or not valid or op.routes is not None):
                            bank = 'TARGET' if declaration.method else 'PLAYER'
                            raise ValueError(f'SPEC_CONFLICT: foreign or indirect {bank} argument')
                    elif declaration.method and any(p.default is None for p in declaration.params) and (
                            not ref_layouts or ref_layouts.method_targets.get((t.block, call.name.casefold())) != (name, child)
                            or names[name] != 1 or scope_by_block[child] != caller_scope or books[child] != books[t.block]
                            or t.unit.author or child in event_routes or op.routes is not None or op.at in form_sites):
                        raise ValueError('SPEC_CONFLICT: foreign or indirect frame borrow')
                    if (isinstance(call, Method) != bool(callee.unit.method) or
                            (call is op.value and op.exact_target and op.exact_target != callee.unit.source_name)):
                        raise ValueError(f'SPEC_CONFLICT: static target contract {name}')
                    reverse[child].add(t.block)
                    if child in origins or variant is not None:
                        # _compile looks up by spelling. Disambiguate only this
                        # call operand after checking the original exact label.
                        name = f'{name}\0{child}'
                        if variant is None:
                            redirects[id(op)] = op._replace(value=call._replace(name=name))
                    resolved[name] = callee
            if redirects:
                t.unit = replace(t.unit, ops=tuple(redirects.get(id(op), op) for op in t.unit.ops))
            graph[t.block] = resolved
        except (ValueError, RecursionError) as exc:
            failed[t.block] = str(exc)
    # A public helper is not a privilege bridge. Walk the already resolved
    # physical CALL graph, rejecting the first non-system caller. Its callers
    # are then blocked by normal failure propagation, including re-entry.
    # The general system gate admits public message helpers; wide frames do not.
    wide_chain = set(wide_blocks)
    queue = deque(wide_chain)
    while queue:
        for parent in reverse.get(queue.popleft(), ()):
            if parent not in system_requests or '口上・メッセージ関連' in inventory.units[parent-1][0].path.split('/'):
                failed.setdefault(parent, 'CAPABILITY_DENIED: foreign caller of wide frame')
            elif parent not in wide_chain:
                wide_chain.add(parent)
                queue.append(parent)
    protected = wide_chain | qol_frames | {block for block, ports in system_requests.items() if ports}
    if ref_layouts:
        # A specialized ERH alias may be invoked only through its proved
        # system chain, never by exporting a by-value wrapper to dispatch.
        protected.update(system_requests.keys() & ref_layouts.shared.keys())
    queue = deque(protected)
    while queue:
        for parent in reverse.get(queue.popleft(), ()):
            if parent not in system_requests:
                failed.setdefault(parent, 'CAPABILITY_DENIED: foreign caller of system service')
            elif parent not in protected:
                protected.add(parent)
                queue.append(parent)
    # Native game state is not an extension of the author dialect.
    author_grants = {key: b for key, b in trusted.items()
                     if not (key[1].startswith(('keyword.', 'getnum.', 'map.', 'qol.', 'bulk.', 'w52.', 'W52_', 'audio.', 'host.ifrand.'))
                             or key[1] in ('EXISTSOUND', 'EXISTFUNCTION', 'EXISTFUNCTION.si', 'MOUSEB', 'background', 'host.wait_mouse_options')
                             or key[1] in _FILLS or key[1] in VARIABLE_READS
                             or key[1] in ('host.clock.ms', 'host.key_triggered', 'host.dt_ids') or key[1].startswith('host.menu.')
                             or key[0] == 'write' and key[1] in (_NATIVE_WRITES | _CELL_LETTERS | {'WINDOW_TITLE'})
                             or key[0] == 'read' and key[1] in _NATIVE_READS)}
    from .w3_s16_gfx_expr import DESCRIPTORS as gfx_descriptors
    scoped_grants = {key: b for key, b in trusted.items() if key[1] not in _CELL_LETTERS
                     and key[1] not in gfx_descriptors and not key[1].startswith('w52.')}
    if ref_layouts is not None:
        from .w3_s16_split_tail import forward_i64_tails
        forward_i64_tails(targets, graph, public=boot22_blocks - origins.keys(), signatures=signatures)
    link_purity(targets, graph, trusted)
    for block, resolved in graph.items():
        t = targets[block]
        try:
            public_native = (block in host_bound and books[block] is None
                             and scope_by_block[block] in (None, ('public', PUBLIC)))
            allowed = author_grants if t.unit.author else trusted if public_native else scoped_grants
            if block in wide_blocks and public_native:
                allowed = allowed | _bindings(b for n, b in restricted.items() if n in WIDE_SERVICES)
            if cells := personal_cells.get(block):
                # trusted has already checked the 200-cell CSV identity and
                # rejected ERH collisions. No other public or system grants.
                allowed = allowed | {(access, n): trusted[access, n] for n in cells
                                     for access in ('read', 'write') if (access, n) in trusted}
            for ports in (system_requests.get(block), display_requests.get(block)):
                if ports:
                    allowed = allowed | _bindings(restricted[n] for n in ports if n in restricted)
            header_only = (t.unit.name not in scene_members or not t.unit.params
                           and t.unit.source_name in ABLUP_PROCEDURES and t.unit.name == t.unit.source_name.casefold())
            compiled[block] = _compile(t, resolved, allowed, wide_frame=block in wide_blocks,
                                       title_load='real_time_save' in resolved, phase_sites=phase_sites.get(block),
                                       single_entry=(block in host_bound and not t.unit.method
                                                     and names[t.unit.name] == 1 and header_only
                                                     and not phase_sites.get(block) and not system_requests.get(block)
                                                     and (public_native and block in boot22_blocks or block in event_headers)),
                                       store_return=block in result_procedures)
        except (ValueError, RecursionError) as exc:
            failed[t.block] = str(exc)
            denied_blocks.add(block)
    # Use one candidate set for dynamic method closure and the final route
    # table. Failure propagation and scene ownership can only shrink this set.
    procedures = any(b.name in _DISPATCH for b in bindings)
    methods = {(b.parameters[2:], b.result) for b in bindings if b.mode == 5 and b.result in (1, 2)}
    dispatchable, method_targets = {}, defaultdict(set)
    if inventory.linked and (procedures or methods):
        for p in compiled.values():
            u = targets[p.block].unit
            eligible = ((p.parameters, p.result) in methods if u.method else procedures and not p.parameters)
            if (eligible and p.block not in failed and p.block in system_requests and p.block not in protected
                    and p.block not in origins and names[u.name] == 1
                    and all(param.default is not None for param in physical[p.block-1][1].params)
                    and public_blocks[u.name] == [p.block]
                    and u.name not in EVENTS and u.name not in SYSTEM and not SYSTEM_NUMBER.fullmatch(u.name)
                    and dispatch_name(u.source_name)):
                dispatchable[p.block] = ('system', PUBLIC, '', 'dispatch', u.source_name, '')
                if u.method:
                    method_targets[p.parameters, p.result].add(p.block)
    roster_owners = {}
    if ref_layouts:
        for dest, capture in ref_layouts.shared.items():
            if capture != ((2, 'erh.CHRLIST'),):
                continue
            owner = ref_layouts.entries[dest][0]
            roster_owners[dest] = owner
            if (reverse.get(dest) != {owner} or not ref_layouts.closed_lifetime(
                    dest, graph, targets, compiled, phase_sites, bindings, method_targets, roster=True)):
                failed.setdefault(dest, 'SPEC_CONFLICT: unproved roster loan lifetime')
        for dest, (frame, cells) in static_checks.items():
            if dest in failed:
                continue
            closed = ref_layouts.closed_lifetime(dest, graph, targets, compiled, phase_sites, bindings, method_targets)
            try:
                _prove_static_cells(frame.params, frame.ops, cells, closed_methods=closed)
            except ValueError as exc:
                failed[dest] = str(exc)
    for block in _suspending(compiled.values()):
        # Hosted banks survive suspension; capture/restore must still reject
        # unsupported state. Keep the legacy guard for non-hosted declarations.
        if targets[block].unit.name in ('card_trigger', 'card_trigger_one', 'card_effect_blank',
                                         'card_effect_trade_winds', 'card_effect_centipede'):
            failed[block] = 'SPEC_CONFLICT: suspended card writeback'
        elif block not in host_bound and any(not getattr(d, 'dynamic', False) for d in inventory.units[block-1][1].private):
            failed[block] = 'SPEC_CONFLICT: private frame across wait'
    queue = deque(failed)
    while queue:
        child = queue.popleft()
        for parent in reverse[child]:
            if parent not in failed:
                failed[parent] = f'blocked dependency: {inventory.units[child-1][1].name}'
                queue.append(parent)
    # This implementation has one proved borrower. Never emit it as an
    # orphan when another dependency retired that borrower during propagation.
    for dest, owner in roster_owners.items():
        if owner in failed:
            failed.setdefault(dest, 'SPEC_CONFLICT: inactive roster borrower')
    # Reject only callers of the failed layout. A physical declaration is
    # excluded once, and only when none of its implementations survived.
    surviving = {origins.get(b, b) for b in compiled if b not in failed}
    rejected = {b: cause for b, cause in failed.items() if b not in origins and b not in surviving}
    title_failure = 'missing SYSTEM_TITLE declaration'
    provenance, routes, programs = {}, [], []
    for block, (src, u, cause) in enumerate(inventory.units, 1):
        loc = src.path, u.header.line
        if block in failed:
            if block not in rejected:
                continue
            if not cause:
                inventory.blocked.append((*loc, failed[block]))
            if u.name == 'system_title':
                title_failure = f'{src.path}:{u.header.line}: {failed[block]}'
            continue
        program = compiled[block]
        programs.append(program)
        spans = {op.at: [(src.path, src.digest, op.at)] for op in targets[block].unit.ops}
        if block == title_globals:
            spans[_TITLE_START[1].at].extend((src.path, src.digest, op.at) for op in _TITLE_START[2:])
        if block == title_first:
            spans[_TITLE_FIRST[3].at].extend((src.path, src.digest, op.at) for op in _TITLE_FIRST[1:3])
        if u.private:
            first = program.nodes[0].sources[0]
            declarations = [d.at for d in u.private]
            if first in declarations and u.ops and u.ops[0].at in spans:
                # The formal's bind must have one unique physical source. Keep
                # the remaining origins on the first non-declaration node.
                declarations.remove(first)
                first = u.ops[0].at
            spans[first].extend((src.path, src.digest, at) for at in declarations)
        if len(u.ops) >= 2 and u.ops[-2].kind == 'local-retry-edge' and u.ops[-1].at not in spans:
            spans[u.ops[-2].at].append((src.path, src.digest, u.ops[-1].at))
        provenance[block] = spans
        for scene in scene_roots.get(block, ()):
            if scene not in emitted_scenes:
                emitted_scenes.add(scene)
                routes.append(scene)
        key = inventory.events.get(loc)
        if key:
            author = key[2] or (loc, key) in getattr(inventory, 'unsigned_events', ())
            if keys[key] == 1 and not program.parameters and author and books[block] == key[1:3]:
                routes.append((key, block))
            else:
                inventory.blocked.append((*loc, 'ambiguous author/event or parameterized route'))
    scheduled = {block for key, block in routes if key[0] == 'system' and key[3] == 'scene'}
    dispatch = [(dispatchable[p.block], p.block) for p in programs
                if p.block in dispatchable and p.block not in scheduled]
    title = next((p for p in programs if p.source_name.casefold() == 'system_title'), None)
    if title and title.parameters:
        title_failure = 'parameterized SYSTEM_TITLE'
    if not inventory.linked:
        title_failure = 'global binding failed; local graphs for measurement only: ' + title_failure
    bound = bool(inventory.linked and title and not title.parameters)
    # Frozen units remain byte-accounted and non-executable. Do not let
    # unrelated parsing, ownership, or call errors inherit that disposition.
    frozen = {b for b, reason in rejected.items() if reason == 'unresolved source/event'
              and (physical[b-1][0].path, physical[b-1][1].header.line) in getattr(inventory, 'frozen_sources', ())}
    rejected = {b: reason for b, reason in rejected.items() if b not in frozen}
    # Unit failures alone form the denominator. A file diagnostic or a route
    # lacking a dispatch key is not another failed compilation unit.
    unit_failures = Counter(rejected.values())
    for block in denied_blocks.intersection(rejected):
        denied.update(op.kind for op in targets[block].unit.ops if d1['op'].get(op.kind, (0, False))[1])
    # Measure the adjudicated rows independently from their legacy candidates.
    # Count each original once, even if multiple entries call the same body.
    selected = {(r['source_path'], int(r['first_line'])): r for r in inventory.original_intervals}
    disposition = defaultdict(Counter)
    for block, (src, unit, _) in enumerate(physical, 1):
        loc = src.path, unit.header.line
        row = selected.get(loc)
        if not row or unit.source_name.casefold() != row['entry'].casefold():
            continue
        if books[block] != (int(row['actor']), row['author']):
            continue
        selected.pop(loc)
        state = 'frozen' if block in frozen else 'blocked' if block in rejected else 'compiled'
        disposition[row['coverage_kind']][state] += 1
    for row in selected.values():
        disposition[row['coverage_kind']]['unbound'] += 1
    metrics = dict(titleBound=bound, titleFailure=None if bound else title_failure,
                   unitFailures=dict(unit_failures), originalIntervals=dict(disposition),
                   linked=inventory.linked, units=len(physical), compiledUnits=len(surviving),
                   refSpecializedUnits=len(set(origins.values())), refExtraBlocks=len(origins),
                   compiledRefExtraBlocks=len(programs)-len(surviving),
                   blockedUnits=len(rejected), frozenUnits=len(frozen), routedEvents=len(routes),
                   compatCandidates=dict(denied))
    metrics['dispatchEntries'] = len(dispatch)
    metrics['stage17Ruling'] = [dict(path=src.path, line=u.header.line, name=u.source_name,
                                    cause=failed.get(b), wide=b in wide_blocks,
                                    refusals=[at.line for at in phase_sites.get(b, {}) if at in K49_DENIED + TIER_SEND])
                                for b, (src, u, _) in enumerate(physical, 1) if u.name in (
                                    'graph_db_bfs_map', 'kojo_message_send', 'event_49_1014', 'm_kojo_event_k49_9',
                                    'm_kojo_nk_message_com_k49_300')]
    function_names = set()
    if inventory.linked and any(b.name in ('EXISTFUNCTION', 'EXISTFUNCTION.si') for b in bindings):
        for block in surviving:
            src, u, _ = physical[block-1]
            loc = src.path, u.header.line
            if (not u.author and u.source_name and len(u.source_name) <= 512 and names[u.name] == 1
                    and books[block] is None and scope_by_block[block] == ('public', PUBLIC)
                    and public_actor_nos.get(loc) == PUBLIC and not u.source_name.startswith('@')):
                function_names.add(u.source_name)
    data = encode_layout(programs, provenance, routes=routes + dispatch, grants=bindings, compat=compat,
                         tables=runtime_tables(inventory), inventory=inventory, metrics=metrics,
                         function_names=function_names)
    # A trial layout has no verified graph or sealed sidecars yet. Keep the
    # known route reserve separate from the unresolved cost of other work.
    from .publication import budget
    metrics.update(budget(metrics, None, title_failure if not bound else 'pending binary and W4 verification'))
    return data if bound else None, metrics, bindings


def runtime_tables(build):
    # ConstantData loads the paired name and alias tables before Chara.
    # Hash both original byte streams. ERB/resources are provenance only.
    return (('CSV/' + s.path.split('/', 1)[1], bytes.fromhex(s.digest)) for s in build.manifest
            if s.kind in ('csv', 'als') and s.path[:4].casefold() == 'csv/')
