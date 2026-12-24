"""Static authorization and binding for host-owned BEGIN system entries."""
from dataclasses import replace
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.n01.batch import Profile, Session


PROFILE = replace(Profile.native_rules(), load_order='emuera-enumerated-v1')


def build(files):
    with TemporaryDirectory() as root:
        root = Path(root)
        for name, source in files.items():
            path = root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(source)
        return Session().build(root, PROFILE, native=True)


def unit(result, name):
    for group in result.files.values():
        for candidate in group:
            if candidate.source_name == name:
                return candidate
    raise AssertionError(f'missing unit {name}')


class SystemEntryTests(unittest.TestCase):
    def test_system_title_begin_first_binds_eventfirst(self):
        result = build({
            'title.erb': b'@SYSTEM_TITLE\nBEGIN FIRST\n',
            'event.erb': b'@EVENTFIRST\nWAIT\n',
            'extension.erb': b'@EVENTFIRST\nWAIT\n',
        })
        title = unit(result, 'SYSTEM_TITLE')
        events = [candidate for group in result.files.values() for candidate in group
                  if candidate.source_name == 'EVENTFIRST']
        self.assertFalse(title.issues)
        self.assertEqual(len(events), 2)
        self.assertTrue(all(not candidate.issues for candidate in events))
        self.assertEqual([(op.kind, op.value) for op in title.ops], [('begin', 'FIRST')])

    def test_ordinary_kojo_begin_is_rejected(self):
        result = build({
            'kojo.erb': b'@Work\nBEGIN FIRST\n',
            'event.erb': b'@EVENTFIRST\nWAIT\n',
        })
        work = unit(result, 'Work')
        self.assertEqual(work.issues[0].code, 'begin-owner')
        self.assertFalse(work.ops)

    def test_unknown_begin_scene_is_rejected(self):
        result = build({'title.erb': b'@SYSTEM_TITLE\nBEGIN UNKNOWN\n'})
        title = unit(result, 'SYSTEM_TITLE')
        self.assertEqual(title.issues[0].code, 'begin-scene')
        self.assertFalse(title.ops)

    def test_system_entry_parameters_are_rejected(self):
        result = build({
            'title.erb': b'@SYSTEM_TITLE(ARG)\nBEGIN FIRST\n',
            'event.erb': b'@EVENTFIRST\nWAIT\n',
        })
        title = unit(result, 'SYSTEM_TITLE')
        self.assertEqual(title.issues[0].code, 'begin-entry')
        self.assertFalse(title.ops)

    def test_system_title_must_be_unique(self):
        result = build({
            'first.erb': b'@SYSTEM_TITLE\nBEGIN FIRST\n',
            'second.erb': b'@SYSTEM_TITLE\nWAIT\n',
            'event.erb': b'@EVENTFIRST\nWAIT\n',
        })
        titles = [candidate for group in result.files.values() for candidate in group
                  if candidate.source_name == 'SYSTEM_TITLE']
        self.assertEqual(len(titles), 2)
        self.assertTrue(all(candidate.issues for candidate in titles))
        self.assertTrue(all(candidate.issues[0].code == 'ambiguous' for candidate in titles))


if __name__ == '__main__':
    unittest.main()
