import tempfile
import unittest
from pathlib import Path

from tools.run_mounted_trial import preference_directory


class MountedPreferencesTests(unittest.TestCase):
    def test_survives_new_session_without_using_save_or_install_tree(self):
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp).resolve()
            folder = preference_directory(home)
            self.assertEqual(folder, home / 'EraTW-Next' / 'preferences')
            (folder / 'next-scroll.cfg').write_text('rate=72', encoding='utf-8')
            self.assertEqual((preference_directory(home) / 'next-scroll.cfg').read_text(encoding='utf-8'), 'rate=72')

    def test_relative_profile_never_writes_into_running_directory(self):
        with self.assertRaises(ValueError):
            preference_directory(Path('.'))
