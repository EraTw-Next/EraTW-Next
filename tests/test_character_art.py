"""Synthetic art records; --popup probes an already-built host DLL without building it."""
import os
from pathlib import Path
import subprocess
import sys
import unittest

from tools.n01 import character_art as art


class CharacterArtTests(unittest.TestCase):
    def test_frame_boundaries_and_literal_rows(self):
        first = art._record(b'  x  \r\n\n')
        last = art._record(b'  y ')
        page, = art._static_pages('CASE 1\r\n\tPRINTL   画  \r\nPRINTDW\r\nRETURN\r\n'.encode())
        records = (first,) * 6571 + (last,) + (art._record(page),) * art.F002_PAGES
        package = 'ab' * 32
        digest = art._identity(records, package)
        reader = art.CharacterArt(records, package, digest)
        self.assertEqual(reader.read('BADAPPLE', 1), '  x  \r\n\n')
        self.assertEqual(reader.read('BADAPPLE', 6572), '  y ')
        self.assertEqual(reader.read('F002', 1), '  画  \r\n\r\n')
        with self.assertRaises(ValueError):
            art.CharacterArt(records, 'cd' * 32, digest)

    def test_reject_bad_keys_and_truncated_stream(self):
        frame = art._record(b'visible')
        records = (frame[:-1],) + (frame,) * (6571 + art.F002_PAGES)
        package = 'ab' * 32
        reader = art.CharacterArt(records, package, art._identity(records, package))
        for key, number in [('BADAPPLE', 0), ('BADAPPLE', 6573), ('../bad', 2)]:
            with self.subTest(key=key, number=number), self.assertRaisesRegex(ValueError, 'key'):
                reader.read(key, number)
        with self.assertRaisesRegex(ValueError, 'stream boundary'):
            reader.read('BADAPPLE', 1)


def probe_popup(host: Path):
    script = r'''
$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom($env:ART_PROBE_HOST)
$type = $assembly.GetType('EraTW.Next.GEmuera.CharacterArtPopup', $true)
$p = [Activator]::CreateInstance($type, $true)
if (!$p.Show(1, 'BADAPPLE', 1, '  a ') -or $p.Show(1, 'BADAPPLE', 1, 'b')) { throw 'repeat show' }
if (!$p.AdvanceFrame(1, 2, 'b') -or $p.AdvanceFrame(1, 2, 'c')) { throw 'repeat frame' }
if (!$p.AdvanceGeneration(2) -or $p.IsVisible -or $null -ne $p.Text) { throw 'uncleared frame' }
if (!$p.Show(2, 'F002', 1, '  page ')) { throw 'new generation' }
if ($p.Close(1, 'late') -or $p.Skip(1) -or $p.Text -cne '  page ') { throw 'stale close' }
if (!$p.Skip(2) -or $p.Show(2, 'F002', 1, 'late') -or $null -ne $p.Key) { throw 'resurrection' }
$p.Dispose()
if ($p.Show(3, 'BADAPPLE', 1, 'late')) { throw 'disposed' }
'''
    subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', script], check=True,
                   env={**os.environ, 'ART_PROBE_HOST': str(host.resolve(strict=True))})


if __name__ == '__main__':
    if len(sys.argv) == 3 and sys.argv[1] == '--popup':
        probe_popup(Path(sys.argv[2]))
    else:
        unittest.main()
