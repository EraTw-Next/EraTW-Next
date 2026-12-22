"""B2 native dispatch projections. No roots, no global aliases."""
from dataclasses import replace
from . import kojo_bulk_routes as bulk, kojo_calls as kc, kojo_finish_b as fb
from .compiler import lower
from .terms import Call, Format, Slot

TRIES = {'m_kojo_message_scom_k1_1_1': ((1, '霊夢', 'ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢/M_KOJO_K1_コマンド.ERB', 11688, '622cf4e06ccf7f4ca56818835980f2fb5db5fd00e19b729e4157f69b09a45eba'), 'm_kojo_message_com_k1_', 'm_kojo_message_com_k1_', (((1,), 'm_kojo_message_com_k1_1_1', 'b702700a5f6029f6eebdb2161a58b73bd807e4e0f9a876911b845f00e42aa0fe'), ((81,), 'm_kojo_message_com_k1_81_1', '99b38a0b7082ba697a4f908bfc6edb8027ec1bb400fcc288b2e3d6f43aee65cf'))), 'm_kojo_message_scom_k1_2_1': ((1, '霊夢', 'ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢/M_KOJO_K1_コマンド.ERB', 11771, '4d12cd87936e400a14c6e4e40b055967ebd232a99e7b90d0f06285af61c26f09'), 'm_kojo_message_com_k1_', 'm_kojo_message_com_k1_', (((1,), 'm_kojo_message_com_k1_1_1', 'b702700a5f6029f6eebdb2161a58b73bd807e4e0f9a876911b845f00e42aa0fe'),)), 'm_kojo_無個性_message_scom_k1_1_1': ((1, '霊夢無個性版【別人修正】', 'ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢無個性版【別人修正】/M_KOJO_K1_1_コマンド.ERB', 12172, '9255351c746830603435a4af4c2ea353966f6e7b2393c8f667772c6a447070f2'), 'm_kojo_無个性_message_com_k1_', 'm_kojo_無個性_message_com_k1_', (((1,), 'm_kojo_無個性_message_com_k1_1_1', 'a452b1cd7ddc904bd4118aac121e1de2678a83a4aceff85710c2c67e99cccaee'), ((81,), 'm_kojo_無個性_message_com_k1_81_1', 'd1719e3842b8cdae0e1c12721533994647f2dce099382c0b0f166c2f2649e181'))), 'm_kojo_無個性_message_scom_k1_2_1': ((1, '霊夢無個性版【別人修正】', 'ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/霊夢無個性版【別人修正】/M_KOJO_K1_1_コマンド.ERB', 12258, 'da6c49627820e501e842d5a00cb5a7811ce8965700bd2e4ceb04897c28894a1c'), 'm_kojo_無个性_message_com_k1_', 'm_kojo_無個性_message_com_k1_', (((1,), 'm_kojo_無個性_message_com_k1_1_1', 'a452b1cd7ddc904bd4118aac121e1de2678a83a4aceff85710c2c67e99cccaee'),)), 'm_kojo_message_scom_k33_6_1': ((33, '諏訪子', 'ERB/口上・メッセージ関連/個人口上/033 Suwako [諏訪子]/諏訪子/M_KOJO_K33_派生コマンド.ERB', 272, '31d7b766123addb08df86ecf1ec4c582d7186e9c82f8a71327dadee7c5798394'), 'm_kojo_message_com_k33_', 'm_kojo_message_com_k33_', (((72,), 'm_kojo_message_com_k33_72_1', '068c3a09209f63907f4a526caaa877cd9fab7ddfcaac723bffccf5c289d73c00'),)), 'm_kojo_message_scom_k33_7_1': ((33, '諏訪子', 'ERB/口上・メッセージ関連/個人口上/033 Suwako [諏訪子]/諏訪子/M_KOJO_K33_派生コマンド.ERB', 318, 'a4e1e4eae8cf40cdb3ba8c09ea66afcf91356f77751b12de26e7fe43f7285504'), 'm_kojo_message_com_k33_', 'm_kojo_message_com_k33_', (((73,), 'm_kojo_message_com_k33_73_1', '08465f6a8abca1b19344d105de2d4f3d88b3a5c3f8d3b0d1d869e69be37f6ad0'),))}
REQUIRED = {'m_kojo_message_scom_k65_9_1': ((65, '椛', 'ERB/口上・メッセージ関連/個人口上/065 Momiji [椛]/椛/M_KOJO_K65_派生コマンド.ERB', 483, '5b8826d0a521fc84cf96bcd957232b1f78ce7427ca369e9fb1d659ebbb16bc59'), 'm_kojo_message_com_k65_', ('m_kojo_message_com_k65_365_1',)), 'm_kojo_message_scom_k65_9_2': ((65, '椛', 'ERB/口上・メッセージ関連/個人口上/065 Momiji [椛]/椛/M_KOJO_K65_派生コマンド.ERB', 692, 'cd5fccf322e698b0b3ee701181f11bf425c98c563c67171b1824c51aec3e1505'), 'm_kojo_message_com_k65_', ('m_kojo_message_com_k65_365_1',)), 'm_kojo_message_scom_k65_11_1': ((65, '椛', 'ERB/口上・メッセージ関連/個人口上/065 Momiji [椛]/椛/M_KOJO_K65_派生コマンド.ERB', 926, '0981d750b68835b0732c1d2f721c47c1d8e14a0534f4abb0b89f7306cd3c5b92'), 'm_kojo_message_com_k65_', ('m_kojo_message_com_k65_365_1',)), 'm_kojo_message_scom_k65_12_1': ((65, '椛', 'ERB/口上・メッセージ関連/個人口上/065 Momiji [椛]/椛/M_KOJO_K65_派生コマンド.ERB', 1343, '306b71b0dd6de987edda7ec4a69e86cdea709b1057e6abce667cccd7c6ab680e'), 'm_kojo_message_com_k65_', ('m_kojo_message_com_k65_365_1',))}
COLORS = {'m_kojo_message_com_k140_danmaku': ((140, '龍', 'ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/龍/M_KOJO_K140_弾幕勝負.ERB', 5, '23b8930c195d809f0892ac8c5fa9883712ef7ad4ff60a5c7ea1ff81d77d9dbcc'), 'm_kojo_powered_by_darkman_color_k', 'M_KOJO_POWERED_BY_DARKMAN_COLOR_K140')}
WASH = ((17, 'アリス', 'ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/M_KOJO_K17_日常系コマンド.ERB', 2077, 'd815f84d20cdcba8924acf40e60b76715440d33faacf8b72520dc10a9cc58855'), '7240ffba45c061700e45a85079d778134e10fe46c2f61588ec2dea957dfdfa91')
MISS = 'M_KOJO_MESSAGE_COM_K17_怒り'
TOPIC = 'm_kojo_message_com_k17_300_1'


def _site(r, expected):
    return (not r['conflict'] and (r['actor'], r['author'], r['path'], r['line'], r['raw_hash']) == expected)


def frame(r, previous, prior, unit):
    # Only a private spelling translation. compatible compares the actual
    # entire ordered frame including size, initializer, lifetime and ABI.
    if (unit.name != 'k17_body_wash' or not _site(r, WASH[0]) or not unit.method
            or unit.header.line != r['line'] or unit.source_name != r['name']
            or r['status'] != 'changed' or r['kind'] != 'auxiliary'):
        return False
    before = previous.get((r['old_path'], r['old_line']))
    return bool(before and not before['conflict'] and before['raw_hash'] == WASH[1]
                and prior.header.line == before['line'] and prior.source_name == before['name']
                and fb.compatible(r, prior, unit))


def optional_miss(unit, op, targets):
    # Used in both _dependencies (with the existing package check) and _size.
    # Keep the real TRY op and its argument vector. No substitute for 怒り.
    return (unit.name == TOPIC and MISS is not None and op.kind == 'trycall' and op.at.line == 256
            and op.exact_target == MISS and op.value == Call(MISS.casefold(), ())
            and MISS.casefold() not in targets)


def project(raw, requests, held):
    for r in requests:
        key = r['name'].casefold()
        if key in held or key not in COLORS or not _site(r, COLORS[key][0]):
            continue
        _, prefix, label = COLORS[key]
        lines = raw.split(b'\n')
        for i in range(r['line'], min(r['end'], len(lines))):
            if (lines[i].strip().decode().casefold() != 'trycallform ' + prefix + '{no:target}'
                    or lines[i-1].strip().decode() != 'SIF FLAG:口上色'):
                continue
            # Use the source spelling here: projection.group moves the exact
            # direct target to its runtime slot exactly once, like the owner.
            lines[i-1] = lines[i-1].rstrip(b'\r') + f" && NO:TARGET == {r['actor']}".encode()
            lines[i] = ('TRYCALL ' + label).encode()
            return b'\n'.join(lines)
    return raw


def _required_guard(stale, scope):
    # Required CALLFORM must not fall through on an obsolete base-page hit.
    # All other missing values keep the native mandatory lookup and failure.
    test = ' && '.join('SELECTCOM != ' + k.rsplit('_', 2)[1] for k in stale)
    text = ('@V21B2_CHECK\nIF ' + test + '\nCALLFORM ' + stale[0].rsplit('_', 2)[0].upper()
            + '_{SELECTCOM}_1\nELSE\nTHROW missing required command page\nENDIF\nRETURN 1\n')
    group = lower(text.encode(), author=False, aliases={}, symbols=scope)
    if len(group) != 1 or group[0].issues:
        return
    ops = group[0].ops
    if len(ops) == 6 and ops[0].kind == 'if' and ops[1].kind == 'call-form' and ops[-2].kind == 'end':
        return ops[:-1]


def wire(incoming, index, frozen, rows, old, package, unique, retained, scope, lane):
    """After lane.guard_pages. Retain lane.route + verify_routes for required calls."""
    if package.opaque:
        return
    needed = {k for _, _, _, targets in TRIES.values() for _, k, _ in targets}
    declared = {r['name'].casefold(): r for r in rows if r['name'].casefold() in needed}
    guards = {}
    for key, spec in (TRIES | REQUIRED).items():
        u = incoming.get(key)
        if (key in retained or not u or u.issues or u.method or u.prefix_calls
                or not _site(index[key], spec[0])):
            continue
        ops = []
        for op in u.ops:
            body = None
            if key in TRIES and op.kind == 'try-form' and isinstance(op.value, Format):
                _, src, dst, targets = spec
                fields = op.value.fragments
                if (len(fields) == 3 and isinstance(fields[0], str) and fields[0].casefold() in (src, dst)
                        and fields[1:] == (Slot('SELECTCOM', (0,)), '_1')):
                    mapped = op._replace(value=Format((dst, *fields[1:])))
                    body = bulk._switch(mapped, 'page', targets, index[key], declared,
                                        incoming, old, package, unique)
            elif key in REQUIRED and op.kind == 'call-form' and not op.exact_target:
                _, stem, stale = spec
                if (stale and lane.page_stem(u, op) == stem and (key, op.at.line) not in lane.excluded
                        and lane.families[stem] - lane.rows.keys() == set(stale)):
                    if stale not in guards:
                        guards[stale] = _required_guard(stale, scope)
                    template = guards[stale]
                    if template and template[1].value == op.value:
                        body = tuple(op if i == 1 else item._replace(at=op.at)
                                     for i, item in enumerate(template))
                        # The lane audits BOTH adjacent guard ops and the full
                        # bound runtime family. Only the THROW arm is excluded.
                        lane.excluded[key, op.at.line] = (set(stale), body[0], body[2])
            ops.extend(body or (op,))
        if tuple(ops) != u.ops:
            incoming[key] = replace(u, ops=tuple(ops))
            path = index[key]['path']
            raw, group = frozen[path]
            frozen[path] = raw, tuple(incoming[key] if x.name == key else x for x in group)
