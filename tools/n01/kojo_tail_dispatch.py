"""Incoming COM/SCOM bodies with a provably absent optional paint callback."""
import re

BODIES = frozenset((
    'm_kojo_meilingnewvision_message_com_k58_411_1',
    'm_kojo_message_com_k109_411_1',
    'm_kojo_message_com_k111_300_1',
    'm_kojo_message_com_k111_302_1',
    'm_kojo_message_com_k11_67_1',
    'm_kojo_message_com_k11_88_1',
    'm_kojo_message_com_k122_352_1',
    'm_kojo_message_com_k13_615_1',
    'm_kojo_message_com_k141_300_1',
    'm_kojo_message_com_k141_302_1',
    'm_kojo_message_com_k141_306_1',
    'm_kojo_message_com_k141_307_1',
    'm_kojo_message_com_k141_308_1',
    'm_kojo_message_com_k141_309_1',
    'm_kojo_message_com_k141_331_1',
    'm_kojo_message_com_k141_350_1',
    'm_kojo_message_com_k141_360_1',
    'm_kojo_message_com_k141_411_1',
    'm_kojo_message_com_k141_415_1',
    'm_kojo_message_com_k141_436_1',
    'm_kojo_message_com_k141_610_1',
    'm_kojo_message_com_k141_615_1',
    'm_kojo_message_com_k141_660_1',
    'm_kojo_message_com_k143_300_1',
    'm_kojo_message_com_k159_413_1',
    'm_kojo_message_com_k159_60_1',
    'm_kojo_message_com_k17_300_1',
    'm_kojo_message_com_k17_302_1',
    'm_kojo_message_com_k1_188_1',
    'm_kojo_message_com_k26_187_1',
    'm_kojo_message_com_k30_417_1',
    'm_kojo_message_com_k36_356_1',
    'm_kojo_message_com_k39_613_1',
    'm_kojo_message_com_k42_412_1',
    'm_kojo_message_com_k47_12_1',
    'm_kojo_message_com_k47_331_1',
    'm_kojo_message_com_k47_415_1',
    'm_kojo_message_com_k77_300_1',
    'm_kojo_message_com_k77_309_1',
    'm_kojo_message_com_k77_368_1',
    'm_kojo_message_com_k78_300_1',
    'm_kojo_message_com_k79_21_1',
    'm_kojo_message_com_k86_300_1',
    'm_kojo_message_com_k86_309_1',
    'm_kojo_message_com_k86_311_1',
    'm_kojo_message_com_k86_315_1',
    'm_kojo_message_com_k87_613_1',
    'm_kojo_message_com_k98_411_1',
    'm_kojo_message_scom_k141_62_1',
    'm_kojo_message_scom_k141_63_1',
    'm_kojo_message_scom_k1_1_1',
    'm_kojo_message_scom_k1_2_1',
    'm_kojo_message_scom_k33_6_1',
    'm_kojo_message_scom_k33_7_1',
    'm_kojo_message_scom_k47_13_1',
    'm_kojo_message_scom_k65_11_1',
    'm_kojo_message_scom_k65_12_1',
    'm_kojo_message_scom_k65_9_1',
    'm_kojo_message_scom_k66_7_1',
    'm_kojo_momo_message_scom_k10_13_1',
    'm_kojo_momo_message_scom_k10_9_1',
    'm_kojo_powered_by_darkman_message_com_k140_312_1',
    'm_kojo_powered_by_darkman_message_com_k140_313_1',
    'm_kojo_powered_by_darkman_message_com_k140_315_1',
    'm_kojo_powered_by_darkman_message_com_k140_316_1',
    'm_kojo_toki_message_com_k49_331_1',
    'm_kojo_toki_message_com_k49_660_1',
    'm_kojo_toki_message_scom_k49_13_1',
    'm_kojo_tokicoli_message_com_k18_445_1',
    'm_kojo_tokicoli_message_scom_k18_7_1',
    'm_kojo_三妖精_message_com_k5_301_1',
    'm_kojo_三妖精_message_com_k5_414_1',
    'm_kojo_三妖精_message_com_k5_415_1',
    'm_kojo_三妖精_message_com_k5_416_1',
    'm_kojo_三妖精_message_com_k5_436_1',
    'm_kojo_三妖精_message_com_k5_449_1',
    'm_kojo_三妖精_message_com_k5_626_1',
    'm_kojo_三妖精_message_com_k6_301_1',
    'm_kojo_三妖精_message_com_k6_414_1',
    'm_kojo_三妖精_message_com_k6_415_1',
    'm_kojo_三妖精_message_com_k6_416_1',
    'm_kojo_三妖精_message_com_k6_449_1',
    'm_kojo_三妖精_message_com_k6_626_1',
    'm_kojo_三妖精_message_com_k7_301_1',
    'm_kojo_三妖精_message_com_k7_414_1',
    'm_kojo_三妖精_message_com_k7_415_1',
    'm_kojo_三妖精_message_com_k7_416_1',
    'm_kojo_三妖精_message_com_k7_436_1',
    'm_kojo_三妖精_message_com_k7_449_1',
    'm_kojo_三妖精_message_com_k7_626_1',
    'm_kojo_中文自制_message_com_k38_436_1',
    'm_kojo_中文自制_message_com_k38_660_1',
    'm_kojo_假酒自制_message_com_k66_21_1',
    'm_kojo_假酒自制_message_com_k66_22_1',
    'm_kojo_吧友火焔猫燐制作_message_com_k36_368_1',
    'm_kojo_寒鹭探心_message_com_k110_660_1',
    'm_kojo_少女之梦_message_com_k1_302_1',
    'm_kojo_少女之梦_message_com_k1_310_1',
    'm_kojo_無个性_message_scom_k1_1_1',
    'm_kojo_無个性_message_scom_k1_2_1',
))


def missing(original, rows, package, retained):
    if package.opaque:
        return {}
    declared = {r['name'].casefold() for r in original}
    declared.update(r['name'].casefold() for r in rows)
    result = {}
    for r in rows:
        key = r['name'].casefold()
        if (key not in BODIES or key in retained or key[:-2] in retained
                or r['conflict'] or r['kind'] != 'event' or r['status'] not in ('added', 'changed')):
            continue
        match = re.fullmatch(r'(m_kojo.*?)_message_s?com_k(\d+)_\d+_1', key)
        if not match or int(match[2]) != r['actor']:
            continue
        paint = match[1] + '_color_k' + match[2]
        if paint not in declared and not package.labels[paint] and not package.declarations[paint.upper()]:
            result[key] = paint
    return result
