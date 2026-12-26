"""Immutable Str1DConstantToken columns remain live, typed host reads."""
import pytest

from tests.n01_linked import linked_public_package
from tools.n01.binary_pack import native_policy
from tools.n01.symbols import Symbols
from tools.n01.terms import CSV_NAME_BANKS, Unsupported, expression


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
