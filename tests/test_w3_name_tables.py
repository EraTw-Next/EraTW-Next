"""Native name columns and text vectors keep the original storage and search semantics."""
import pytest

from tests.n01_linked import linked_public_package
from tools.n01.binary_pack import native_policy
from tools.n01.symbols import BUILTINS, Symbols
from tools.n01.terms import CSV_NAME_BANKS, Unsupported, expression


def test_title_reads_game_metadata_and_writes_only_the_window_caption(tmp_path):
    raw = b"""@SYSTEM_TITLE
IF GAMEBASE_VERSION == 0
    WINDOW_TITLE = %GAMEBASE_TITLE% (%GAMEBASE_YEAR%)
ENDIF
RESULTS:1 '= GAMEBASE_INFO
RETURN 0
"""
    _, _, grants = linked_public_package(tmp_path, raw)
    metadata = {g.name: (g.parameters, g.result, g.permission) for g in grants if g.name.startswith('GAMEBASE_')}
    assert metadata == {'GAMEBASE_VERSION': ((), 1, 1), 'GAMEBASE_INFO': ((), 2, 1),
                        'GAMEBASE_YEAR': ((), 2, 1), 'GAMEBASE_TITLE': ((), 2, 1)}
    # The mounted host recomputes the digest in canonical grant order.
    assert [g.name for g in grants if g.access == 'write'] == ['write.RESULTS', 'write.WINDOW_TITLE']
    title, = [g for g in grants if 'WINDOW_TITLE' in g.name]
    assert (title.parameters, title.result, title.mode, title.permission, title.scope) == ((2,), 0, 3, 2, 4)


def test_name_tables_compile_through_the_native_linker(tmp_path):
    raw = ('@SYSTEM_TITLE\n' + ''.join(f'PRINTFORML %{bank}:LOCAL%\n' for bank in sorted(CSV_NAME_BANKS))
           + 'RETURN VARSIZE("TCVARNAME")\n').encode()
    _, _, grants = linked_public_package(tmp_path, raw)
    columns = {b.name for b in grants if (b.access, b.mode, b.permission, b.parameters, b.result)
               == ('read', 1, 1, (1,), 2)}
    assert len(columns) == 28 and columns == CSV_NAME_BANKS
    assert {'query.VARSIZE.TCVARNAME.0', 'frame.s.i.get'} <= {b.name for b in grants}
    assert not any(b.access == 'write' for b in grants)


def test_name_search_retains_bank_identity_and_optional_bounds(tmp_path):
    raw = ('@SYSTEM_TITLE\n'
           'RETURN FINDELEMENT(TCVARNAME,"^名",,,1) + FINDLASTELEMENT(EXPNAME:0,LOCALS,,3)'
           ' + MATCH(ABLNAME,"x") + FINDELEMENT(BASENAME,"y",1)\n').encode()
    _, _, grants = linked_public_package(tmp_path, raw)
    assert {b.name: (b.parameters, b.result) for b in grants if b.name.startswith('query.')} == {
        'query.VARSIZE.TCVARNAME.0': ((), 1),
        'query.FINDELEMENT.TCVARNAME.3': ((1, 1, 1, 1, 2), 1),
        'query.FINDLASTELEMENT.EXPNAME.2': ((1, 1, 1, 2), 1),
        'query.MATCH.ABLNAME.0': ((1, 2), 1),
        'query.FINDELEMENT.BASENAME.1': ((1, 1, 2), 1),
    }
    assert not any(b.access == 'write' for b in grants)


def test_result_search_preserves_the_missing_endpoint(tmp_path):
    raw = b'@SYSTEM_TITLE\n#DIMS L_RS\nRETURN FINDELEMENT(RESULTS, L_RS, , , 1)\n'
    _, _, grants = linked_public_package(tmp_path, raw)
    assert {b.name: b.parameters for b in grants if b.name.startswith('query.')} == {
        'query.VARSIZE.RESULTS.0': (), 'query.FINDELEMENT.RESULTS.3': (1, 1, 1, 1, 2)}
    assert not any(b.access == 'write' for b in grants)
    for wire in ('query.MATCH.RESULTS.3', 'query.SUMARRAY.RESULTS.0', 'query.FINDELEMENT.RESULT.3'):
        with pytest.raises(ValueError):
            native_policy([wire])


def test_original_page_range_and_linked_method_search():
    from hashlib import sha256
    import os
    from pathlib import Path
    from tests.n01_linked import bind_public, original_scripts, public_package
    from tools.n01 import batch

    if not (source := os.getenv('PA_SOURCE')):
        pytest.skip('PA_SOURCE required for the original text search callers')
    root = Path(source)
    folder = 'ERB/fromEN/Custom_Commands/'
    entries = {
        'ERB/ステータス表示関連/QOL_能力表示.ERB': ('get_disp_page_range',),
        'ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT_FUNC.ERB': (
            'get_name_by_name_elem', 'list_by_dt_add_any_column', 'ask_m_ref', 'inputs_no_brank'),
        folder + 'Add_Custom_Commands.ERB': ('add_custom_scom11_modularcheck',),
        folder + 'Add_Custom_SCOM11 Reverse Spitroast Fingering.ERB': ('add_custom_scom_module11',),
        folder + 'Sex Modules/ADD_SEX_MODULES.ERB': (
            'add_sex_module_start', 'add_sex_module_add_action', 'add_sex_module_finish',
            'add_current_pose', 'add_sex_module_actionstring', 'get_valid_targetnum',
            'add_sex_module_chara_valid', 'add_sex_module_actor_valid'),
        'ERB/COMMON.ERB': ('get_targetnum', 'ask_yn'),
        'ERB/魔改内容/TRANSLATION/CSV.ERB': ('name_tr',),
    }
    raw, manifest, symbols, package = original_scripts(root, entries)
    title = 'ERB/LookupEntry.ERB'
    raw[title] = b'@SYSTEM_TITLE\nCALL LIST_BY_DT_ADD_ANY_COLUMN(0)\nCALL GET_DISP_PAGE_RANGE(6)\nRETURN RESULT:1\n'
    manifest[title] = batch.Source(title, sha256(raw[title]).hexdigest(), 'utf-8')
    files = {}
    for path, names in (entries | {title: ('system_title',)}).items():
        units = batch.lower(raw[path], author=False, aliases={}, symbols=symbols, source_path=path)
        files[path] = tuple(u for u in units if u.name in names)
        assert len(files[path]) == len(names)
    order = (title, *batch.engine_order(root, set(entries), sorted_mode=False))
    _, _, grants = public_package(bind_public(files, raw, manifest, symbols, package, order))
    assert {'bulk.FINDELEMENT0.ADD_SEX_MODULE_ACTION', 'SPLIT_ITEM'} <= {g.name for g in grants}
    assert not any('DISP_MEMO' in g.name for g in grants)


def test_csv_text_uses_the_current_roster_number_and_live_column(tmp_path):
    raw = b"""@SYSTEM_TITLE
#DIM Owner
Owner = 1
LOCAL = 10
PRINTFORML %CSVCSTR(NO:Owner, LOCAL,)%
RETURN 0
"""
    _, _, grants = linked_public_package(tmp_path, raw)
    by_name = {grant.name: grant for grant in grants}
    assert (by_name['NO'].parameters, by_name['NO'].result) == ((1,), 1)
    assert (by_name['CSVCSTR'].parameters, by_name['CSVCSTR'].result) == ((1, 1), 2)
    assert 'CSTR' not in by_name


def test_csv_text_requires_stable_and_unshadowed_template_access():
    for axis, overrides in [('(++LOCAL)', {}), ('ARG', {'author_source': True}),
                            ('ARG', {'macro_names': {'NO'}}), ('ARG', {'macro_names': {'CSVCSTR'}})]:
        symbols = Symbols(native=True, game=True, engine_ordered=True, headers_known=True,
                          builtins=BUILTINS, **({'macro_names': set()} | overrides))
        with pytest.raises(Unsupported, match='csv-text'):
            expression(f'CSVCSTR(NO:{axis},10)', symbols, actual=True)


def test_no_new_writes_or_unregistered_name_lookups():
    for name in ('TCVARNAME2', 'OTHERNAME', 'GAMEBASE_URL', 'write.TCVARNAME', 'write.CDFLAGNAME2',
                 'query.VARSIZE.OTHERNAME.0', 'query.VARSIZE.CSTRNAME.1', 'query.MATCH.TCVARNAME.3',
                 'query.FINDELEMENT.FLAG.3', 'query.FINDLASTELEMENT.CSTR.0', 'query.CMATCH.CSTRNAME.0',
                 'query.SUMARRAY.EXPNAME.2', 'query.FINDELEMENT.ABLNAME.4'):
        with pytest.raises(ValueError, match='PACK_CAPABILITY'):
            native_policy([name])
    for overrides in ({'macro_names': {'TCVARNAME'}}, {'private': {'TCVARNAME': 7}},
                      {'methods': frozenset({'tcvarname'})}):
        s = Symbols(native=True, game=True, engine_ordered=True, **({'macro_names': set()} | overrides))
        with pytest.raises(Unsupported):
            expression('TCVARNAME:1', s, actual=True)
