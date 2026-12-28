"""Original wave64 declarations; PA_SOURCE, when supplied, replays the physical source lines."""
from dataclasses import replace
from hashlib import sha256
import os
from pathlib import Path

import pytest
from tools.n01 import compiler as c
from tools.n01.batch import Source
from tools.n01.binary_pack import _frame_unit, _private_terms
from tools.n01.symbols import BUILTINS, Definition, Shared, Symbols
from tools.n01.terms import Builtin, Choice, Expr, Index, Literal, Parameter, SharedTextSlot, Slot, TextChoice
from tools.n01.w3_boot22_decl_frame import bind_frames, declaration

ROOT = Path(os.environ['PA_SOURCE']) if os.environ.get('PA_SOURCE') else None
DIM = 'ERB/DIM.ERH'
COLOR = 'ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT_FUNC.ERB'
CHILD = 'ERB/DLC/CHILD_GROWTH_ACCELERATION/CHILD_GROWTH_ACCELERATION.ERB'
SHOP = 'ERB/fromEN/QOL/QoL_COM490_ITEMMENU.ERB'
BREW = 'ERB/コマンド関連/COMF/日常系/SAKE_BREWING_GUIDE.ERB'
AT = c.Span(1, 0, 1)


def original(path, line, fallback):
    return (ROOT / path).read_text(encoding='utf-8-sig').splitlines()[line-1].split(';')[0].strip() if ROOT else fallback


def symbols():
    s = Symbols(native=True, game=True, engine_ordered=True, macro_names=set(), builtins=BUILTINS)
    children = ('離乳', '玩具', 'つかまり立ち', 'よちよち', '喋る', '語彙', 'しつけ', '就学', '自立前', '自立')
    constants = [('人物数量上限', 212, 300), *(('CHILD_' + name, i, n) for i, (name, n) in
                 enumerate(zip(children, (25, 26, 28, 30, 35, 45, 55, 60, 90, 120)), 608))]
    for name, line, n in constants:
        assert original(DIM, line, f'#DIM CONST {name} = {n}').split('=')[1].strip() == str(n)
        s.constants[name] = Definition(DIM, line, n)
    text = original(DIM, 500, '#DIMS CONST OPR_其他 = "其他"').split('=')[1].strip()[1:-1]
    s.shared['OPR_其他'] = Shared('OPR_其他', 'str', 1, False, 0, 500, const_strings=(text,))
    return s


def read(line, s, owner=''):
    kind, rest = line.split(None, 1)
    return declaration(kind, rest, s, AT, owner=owner, author=False)


def test_erb_integer_constant_lists_and_namesake_method():
    s = symbols()
    spec = original(COLOR, 14, '#DIM CONST C_G_END = POWER(2 , 32) - 1')
    assert read(spec, s).initial == (4294967295,)
    nodes = '20, CHILD_離乳, CHILD_玩具, CHILD_つかまり立ち, CHILD_よちよち, CHILD_喋る - 4, CHILD_喋る - 3, CHILD_喋る - 2, CHILD_喋る - 1, CHILD_喋る, CHILD_語彙, CHILD_しつけ, CHILD_就学, CHILD_自立前, CHILD_自立'
    assert read(original(CHILD, 43, '#DIM CONST NODES = ' + nodes), s).initial == (20,25,26,28,30,31,32,33,34,35,45,55,60,90,120)
    capacity = read(original('ERB/イベント関連/妊娠関連/BIRTH.ERB', 341, '#DIM CONST HAPPY_BIRTHDAY_CAPACITY = 10 * 人物数量上限'), s)
    assert (capacity.size, capacity.initial) == (1, (3000,))
    s.methods = ('共用寝室',)
    local = read(original('ERB/MOVEMENTS/SLEEP.ERB', 536, '#DIM 共用寝室 = 139,709,717,740,852,853,854'), s, '共用寝室的同居人')
    assert local.initial[3] == 740 and local.size == 7 and not local.dynamic and '共用寝室' in s.methods


def test_static_and_dynamic_text_initializers_use_original_erh_text():
    categories = '"全て", "調教", "日用品", "素質", "体質変化", "調合物", "弾幕", "消耗品", "酒", "食材", "野菜", "お肉", "巧克力", "回復", "園芸用品", "素材", "製材", "衣装", "書物", "特殊", OPR_其他, "魔法", "跳蛋", "河童道具", "Ferment", "うさぎ薬品", "改造可能"'
    s = symbols()
    meth = read(original('ERB/DLC/MEDICINE/DRUG_MENU.ERB', 272, '#DIMS Meth,7 ="注射","食疗","内服","外用","理疗","语疗",OPR_其他'), s)
    assert meth.initial == ('注射','食疗','内服','外用','理疗','语疗','其他')
    for row, decl, dynamic in ((164, '#DIMS strCategory', False),(258, '#DIMS DYNAMIC L_TYPE_KEYS', True)):
        d = read(original(SHOP, row, decl + ' = ' + categories), s)
        assert (d.size, d.initial[19:22], d.dynamic) == (27, ('特殊', '其他', '魔法'), dynamic)
    with pytest.raises(c.Unsupported, match='private-text-initial'):
        read('#DIMS Saved = UNTYPED_LIVE_VALUE', s)


def test_2d_string_frame_row_bounds_type_and_activation():
    for path, line, decl, shape, dynamic in (
            (COLOR, 1057, '#DIMS L_PRESET_FUNCNAME,20,20', (20,20), False),
            (BREW, 290, '#DIMS DYNAMIC BREWING_OPTIONS,15,5', (15,5), True)):
        s = symbols()
        d = read(original(path, line, decl), s)
        assert s.private[d.name] == shape and s.private_text[d.name] == d.name and d.dynamic is dynamic
        op = c.Op('return-text-method', SharedTextSlot(d.name, (Index(Slot('ARG',(0,))), shape[1]-1)), AT)
        u = c.Unit('owner', AT, (op,), (), private=(d,), method=AT, returns='str')
        src = Source(path, '', 'utf-8')
        unit = bind_frames(u, src, {})
        frame = _frame_unit(unit, defaults={})
        wire = 'frame.' + ('d.' if dynamic else 's.')
        assert frame.ops[-1].value == SharedTextSlot(wire+'s', (3, shape[0]*shape[1],
               Index(Builtin(wire+'i.offset', (3, shape[0]*shape[1], shape[1], Slot('ARG',(0,)), shape[1]-1)))))
        with pytest.raises(ValueError, match='axis'):
            bind_frames(replace(u, ops=(op._replace(value=SharedTextSlot(d.name,(0,shape[1]))),)), src, {})


@pytest.mark.skipif(ROOT is None, reason='PA_SOURCE required for the native roster methods')
def test_roster_methods_accept_the_two_getmeths_operands():
    from tests.n01_linked import original_scripts
    path = 'ERB/OBJ/CLASS/METH_キャラリスト.ERB'
    raw, manifest, sy, _ = original_scripts(ROOT, {path, 'ERB/COMMON.ERB'})
    group = c.lower(raw[path], author=False, aliases={}, symbols=sy, source_path=path)
    assert len(group) == 29
    src = manifest[path]
    for unit in group:
        assert not unit.issues and len(unit.params) == 3
        bound = bind_frames(unit, src, sy.sum_sizes)
        assert bound == replace(unit, params=unit.params[:2])
    target = next(u for u in group if u.name == 'fキャラリスト33')
    assert bind_frames(target, replace(src, digest='other'), sy.sum_sizes) is target
    used = replace(target, ops=(*target.ops, c.Op('return-text-method', target.params[2].dest, target.ops[-1].at)))
    required = replace(target, params=(*target.params[:2], Parameter(target.params[2].dest, None)))
    for invalid in (used, required, replace(target, author=True)):
        assert bind_frames(invalid, src, sy.sum_sizes) is invalid


def test_grouped_prefix_and_assignment_alias_keep_the_original_cells():
    from tools.n01.terms import Unsupported, expression

    cell = Shared('Cell', 'int', 1, True, 0, 2)
    sy = Symbols(native=True, engine_ordered=True, game=True, macro_names={'WIDTH'},
                 game_macros={'WIDTH': 'Cell'}, shared={'Cell': cell})
    assert expression('++(LOCAL:1)', sy) == expression('++LOCAL:1', sy)
    assert expression('--(LOCAL:9)', sy) == expression('--LOCAL:9', sy)
    for text in ('++(LOCAL:1+2)', '++(LOCAL:COUNT)', '++(ARG:1)', '++(TARGET:1)', '++(LOCAL:1)++'):
        with pytest.raises(Unsupported):
            expression(text, sy)

    def lower(symbols):
        u, = c.lower(b'@SYSTEM_TITLE\nWIDTH = 180\nRETURN 0\n', author=False, aliases={},
                     symbols=symbols, source_path='ERB/Test.ERB')
        return u

    assert lower(sy).ops[0].value.dest == Slot('Cell', (0,))
    for target in ('FLAG', 'TARGET', 'RESULT', 'Cell:0', 'Cell + 1'):
        assert lower(replace(sy, game_macros={'WIDTH': target})).issues
    for changed in (replace(cell, size=2), replace(cell, chara=True), replace(cell, const_values=(180,))):
        assert lower(replace(sy, shared={'Cell': changed})).issues


@pytest.mark.skipif(ROOT is None, reason='PA_SOURCE required for menu scripts')
def test_native_menu_guards_increment_one_fixed_local():
    from tests.n01_linked import original_scripts

    sites = {SHOP: ('qol_allitemsort', 197, 1),
             'ERB/fromEN/QOL/QoL_Roster-Stalker.ERB': ('print_roster', 85, 1),
             'ERB/コマンド関連/COMF/日常系/COMF422 天の声を聞く.ERB': ('広域チェック', 161, 9)}
    deps = {'ERB/COMMON.ERB', 'ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB',
            'ERB/魔改内容/TRANSLATION/CSV.ERB', 'ERB/fromEN/QOL/QoL_Misc.ERB',
            'ERB/ステータス表示関連/IMAGE.ERB', 'ERB/MOVEMENTS/物件関連/COMMON2.ERB'}
    raw, _, sy, _ = original_scripts(ROOT, sites.keys() | deps)
    for path, (name, line, index) in sites.items():
        u, = (u for u in c.lower(raw[path], author=False, aliases={}, symbols=sy, source_path=path)
              if u.name == name)
        assert not u.issues
        ops = {o.at.line: o.value for o in u.ops if o.kind in ('if', 'store')}
        assert ops[line].args[0].args[0] == Expr('preinc', (Slot('LOCAL', (index,)),))
        if name == 'print_roster':
            assert ops[23].value == ops[25].dest == ops[97].dest == Slot('默认角色画像横幅', (0,))
            assert ops[23].dest == ops[97].value


def test_three_pinned_value_frames_select_real_supplied_arguments():
    rows = (
        ('ERB/COMMON.ERB','2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c','choice',37,
         'ARGS',11, [(42,'LOCAL',1), (44,'LOCAL',1), (48,'RESULT',1)]),
        ('ERB/DLC/MEDICINE/Drug_Calculation.ERB','320a011385bed8ebd2072e973ea70ddf7df0553c0aa104ef378638313f1d047c',
         'bcvup',260,'ARG',3,[(266,'LOCAL',0)]),
        ('ERB/イベント関連/贈り物関連/贈り物.ERB','9b79f0708bd3a6f5faf66cf86252544ca344cd4dacb76fbf6cfa0b150b4103a1',
         'tagselect',1642,'ARGS',28,[(n,'LOCAL',0) for n in (1657,1660,1664,1679,1685)]))
    for path, digest, owner, header, bank, count, sites in rows:
        if ROOT:
            assert sha256((ROOT/path).read_bytes()).hexdigest() == digest
        params = tuple(Parameter(Slot(bank,(i,)), Literal('') if bank=='ARGS' else 0) for i in range(count))
        ops = []
        for line, src, offset in sites:
            axis = Expr('+',(1, Slot(src,(0,)))) if offset else Slot(src,(0,))
            ops.append(c.Op('return', Slot(bank,(Index(axis),)), AT._replace(line=line)))
        u = c.Unit(owner, AT._replace(line=header), tuple(ops), (), params=params)
        source = Source(path,digest,'utf-8')
        out = bind_frames(u, source, {})
        for op in out.ops:
            lookup = op.value
            assert type(lookup) is (TextChoice if bank=='ARGS' else Choice)
            assert {x.indices[0] for x in _private_terms(lookup) if type(x) is Slot and x.bank==bank} == set(range(count))
        with pytest.raises(ValueError,match='missing by-value'):
            bind_frames(replace(u,params=params[1:]),source,{})
        assert bind_frames(u,replace(source,digest='unverified'),{}) is u


def test_frame_ceiling_float_and_dynamic_or_foreign_writes_remain_rejected():
    s = symbols()
    with pytest.raises(c.Invalid, match='private-size'):
        read('#DIMS DYNAMIC L_NEIGHBORS,300,40',s)
    assert read('#DIMF DYNAMIC M',s) is None
    assert read('#DIMS REF M,0,0',s) is None
    assert read('#DIM CONST X = FOREIGN()',s) is None
    mat = read('#DIMS DYNAMIC BREWING_OPTIONS,2,2',s)
    op = c.Op('text-store', c.TextStore(SharedTextSlot('BREWING_OPTIONS',(Index(Slot('ARG',(0,))),0)), 'x'),AT)
    with pytest.raises(ValueError, match='dynamic write'):
        bind_frames(c.Unit('a', AT, (op,), (), private=(mat,)), Source('a.ERB','','utf-8'),{})
