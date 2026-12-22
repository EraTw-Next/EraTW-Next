"""Exact incoming CSV spellings and author-local column names, never runtime strings."""
from dataclasses import replace
from hashlib import sha256

from .kojo_indices import _PERSONAL, _read
from .symbols import Symbols, canonical_key
from .terms import _index_shadowed


# (slot, original primary, reference primary[, witnessed ALS spelling]).
# Keep each bank independent: e.g. ITEM, TCVAR and TEQUIP share labels.
_COLUMNS = {
    'BASE': ((24, '臀圍', '臀围'),),
    'CFLAG': ((504, '処女喪失对手', '处女丧失互动对象'),
              (507, '尻穴処女喪失記念日', '肛门处女丧失纪念日'),
              (508, '尻穴処女喪失対象', '肛门处女丧失目标对象'),
              (510, '初吻喪失記念日', '初吻丧失纪念日', 'ファーストキス喪失記念日'),
              (932, '斗虫直接勝利', '斗虫直接胜利')),
    'EQUIP': ((4, '襪子', '靴下'),),
    'EX': ((16, '今日的掃除回数', '今日的扫除回数'), (17, '上次的入浴時间', '上次的入浴时间')),
    'EXP': ((82, '釣魚経験', '钓鱼经验', '釣り経験'),),
    'FLAG': ((1063, '兒童描写', '儿童描写'),),
    'TALENT': ((41, '弄濕難易', '弄湿难易', '濡れやすさ'), (47, '釣魚Lv', '钓鱼Lv', '釣りLv'),
               (256, '讓天狗懷孕', '让天狗怀孕'), (262, '讓妖怪懷孕', '让妖怪怀孕')),
    'TCVAR': ((427, '接吻経験', '接吻经验'),),
    'TEQUIP': ((30, '羞恥PLAY', '羞耻PLAY', '羞恥プレイ'), (80, '挑逗モード', '挑逗模式', '焦らしモード')),
    'TFLAG': ((92, '情緒BOUNS', '情绪BONUS', '情緒BONUS'), (95, '好感度BOUNS', '好感度BONUS')),
    'ITEM': ((1, '電動按摩棒', '电动按摩棒'), (3, '飛機杯', '飞机杯'),
             (4, '振動棒', '振动棒'), (5, '肛用振動棒', '肛用振动棒'),
             (10, '乳頭夾', '乳头夹'), (11, '搾乳器', '榨乳器'), (12, '穿戴式假陰茎', '穿戴式假阴茎'),
             (26, '電鋸', '电锯'), (36, '折畳傘', '折叠伞'), (40, '潤滑液', '润滑液'),
             (41, '媚薬', '媚药'), (49, '口服避孕薬', '口服避孕药'), (91, '排卵誘発剤', '排卵诱发剂'),
             (95, '點心盒', '点心盒'), (150, '園芸用品一式', '园艺用品一式'), (214, '作業', '作业'),
             (400, '收藏隙間', '收藏隙间'), (402, '三粒の天滴', '三粒之天滴'), (405, '月の羽衣', '月之羽衣'),
             (501, '栄養飲料', '营养饮料'), (502, '精力剤', '精力剂'), (510, '姜黄飲料', '姜黄饮料'),
             (569, '陈酿紅酒', '陈酿红酒'), (606, '龍之爪', '龙之爪'), (611, '山菜', '山野菜'),
             (647, '龍珠', '龙珠'), (856, '命の卡片', '生命卡牌'), (857, 'スペルの卡片', '符咒卡牌')),
}


def prepare(old, new, original, scope):
    """After kojo_indices.prepare; retain its removals and the v17 definitions."""
    if not (scope.native and scope.engine_ordered and scope.headers_known
            and not scope.kojo_base and scope.macro_names is not None):
        return scope
    names = scope.names.copy()
    for bank, rows in _COLUMNS.items():
        if bank not in original.seen_tables:
            continue
        path = f'CSV/{bank}.csv'
        raw = _read(new, path)
        if not raw:
            continue
        # ITEM grew from 1000 to 1200. Only the reviewed, unchanged-price
        # intersection above is legal, even when another ID happens to fit.
        if bank == 'ITEM' and (
                sha256(raw).hexdigest() != 'b6ca22375662be1c08168cbff9f46722fe539ae7f78b868f08fac081d8427f45'
                or sha256(_read(old, path)).hexdigest() != '9877b2c6c151cf4ce674007ea487d266bdb9cb480eead9784cc3d5c0c78f83a8'):
            continue
        primary = Symbols(native=True, engine_ordered=True)
        primary.table(path, raw)
        aliases = {}
        if any(len(row) == 4 for row in rows):
            for line in _read(new, f'CSV/{bank}.als').decode('utf-8-sig').splitlines():
                parts = line.split(',', 2)
                if len(parts) > 1 and parts[0].strip().isdecimal():
                    aliases.setdefault(parts[1].strip(), []).append(int(parts[0]))
        for slot, prior, label, *extra in rows:
            target = original.names.get((bank, prior))
            source = primary.names.get((bank, label))
            if (not target or not source or target.number != slot or source.number != slot
                    or scope.names.get((bank, prior)) != target or slot >= scope.sum_sizes.get(bank, 0)):
                continue
            for key in (label, *extra):
                if key != label and ((bank, key) in primary.names or aliases.get(key) != [slot]):
                    continue
                if (bank, key) not in original.names and not _index_shadowed(canonical_key(key), scope):
                    names.setdefault((bank, key), target)
    return replace(scope, names=names)


_HATATE = _PERSONAL + '042 Hatate [はたて]/はたて/'
_PRIOR = _PERSONAL + '【42】はたて/Lib/K42C_はたて用DIM.ERH'


def local_symbols(old, new, selector, view, package):
    """Only inside the same selected book. Never create global constants."""
    if (not selector or selector['actor'] != 42 or selector['author'] != 'はたて'
            or selector['name'] != 'M_KOJO_K42' or selector['conflict'] or package.opaque
            or selector['path'] != _HATATE + 'M_KOJO_K42_イベント.ERB'
            or selector['raw_hash'] != '12b854dad664c41e8bc6eb0cb974f1aa59c319af41476cd54595900b7d995f2e'
            or not view.native or not view.engine_ordered or view.kojo_base):
        return view
    path = _HATATE + 'Lib/K42C_はたて用DIM.ERH'
    raw = _read(new, path)
    if (sha256(raw).hexdigest() != '84ee1c40516061e353c4644deac79239b6c05aa24d58e622157c693736700c01'
            or sha256(_read(old, _PRIOR)).hexdigest() != '4cdeeefe7a9057e63b79f12b73c4ea96303466777c403b1beb5a70a766b28cf8'):
        return view
    header = Symbols(native=True, engine_ordered=True)
    header.header(path, raw)
    names = view.names.copy()
    for key, column in header.constants.items():
        if not key.startswith(('K42C_果と通販', 'K42C_果のアトリエ')):
            continue
        prior = key.replace('K42C_果', 'K42C_極', 1)
        target = view.constants.get(prior)
        folded = canonical_key(key)
        if (target and target.path == _PRIOR and target.line + 2 == column.line
                and target.number == view.constant(prior) == column.number < view.sum_sizes.get('CFLAG', 0)
                and not package.declarations[folded] and not package.labels[key.casefold()]
                and not _index_shadowed(folded, view)):
            names.setdefault(('CFLAG', key), target)
    return replace(view, names=names)
