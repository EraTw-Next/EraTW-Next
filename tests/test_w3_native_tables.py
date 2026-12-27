"""The engine resolves Chara names through the same aliases as the compiler."""
import pytest

from tests.n01_linked import linked_public_package
from tools.n01 import launch
from tools.run_mounted_trial import mounted_session, register_candidate
from tools.run_player import player_session


def test_alias_bytes_bound_across_development_mount_and_recovery(tmp_path):
    tables = {'GameBase.csv': b'Code,4981\n', 'Base.csv': '1,气力\n'.encode(),
              'Base.als': '1,気力\n'.encode()}
    raw, identity, grants = linked_public_package(
        tmp_path / 'source', '@SYSTEM_TITLE\nRETURN BASE:0:気力\n'.encode(), tables=tables)
    assert [grant.name for grant in grants] == ['BASE']
    game, pack, bundle = tmp_path / 'game', tmp_path / 'module.etw', tmp_path / 'bundle'
    pack.write_bytes(raw)
    (game / 'CSV').mkdir(parents=True)
    for name, data in tables.items():
        (game / 'CSV' / name).write_bytes(data)
    stamp = register_candidate(bundle, game, pack)
    with (player_session(game, pack, tmp_path / 'dev') as dev,
          mounted_session(bundle, stamp, tmp_path / 'mounted') as mounted):
        for session in (dev, mounted):
            session.verify()
            assert session.env['ERATW_N01_IDENTITY'] == launch._wire(identity)
            assert (session.game / 'CSV/Base.als').read_bytes() == tables['Base.als']
        assert dev.vault.name == mounted.vault.name
        with pytest.raises(ValueError, match='PACK_CAPABILITY'):
            (dev.game / 'CSV/Base.als').write_bytes('2,気力\n'.encode())
            dev.verify()
        (dev.game / 'CSV/Base.als').write_bytes(tables['Base.als'])
    (game / 'CSV/Base.als').unlink()
    with pytest.raises(ValueError, match='PACK_CAPABILITY'):
        register_candidate(tmp_path / 'missing', game, pack)
    (bundle / 'mount/tables/CSV/Base.als').write_bytes('2,気力\n'.encode())
    with pytest.raises(ValueError, match='PACK_CAPABILITY'):
        with mounted_session(bundle, stamp, tmp_path / 'mounted'):
            pytest.fail('changed alias mounted')


@pytest.mark.parametrize('name,binary', [('unknown.als', True), ('Chara/Base.als', True),
                                         ('Talent.als', True), ('Base.als', False)])
def test_alias_requires_binary_root_and_a_supported_pair(tmp_path, name, binary):
    (tmp_path / 'Chara').mkdir()
    (tmp_path / 'GameBase.csv').write_bytes(b'Code,4981\n')
    (tmp_path / 'Base.csv').write_bytes(b'1,base\n')
    (tmp_path / name).write_bytes(b'1,alias\n')
    with pytest.raises(ValueError, match='CSV'):
        launch._tables(tmp_path, binary=binary)
