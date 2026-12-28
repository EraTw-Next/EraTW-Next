"""Synthetic art records; --popup probes an already-built host DLL without building it."""
import os
import shutil
from pathlib import Path
import subprocess
import sys
import unittest

import pytest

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


def test_mounted_f002_selected_page_and_stale_callbacks(tmp_path):
    source = Path(os.environ.get('PA_SOURCE', art.SOURCE_DEFAULT))
    if not (source / art._F002).is_file():
        pytest.skip('requires the pinned PA_SOURCE FONT_AA_49')
    if not shutil.which('pwsh'):
        pytest.skip('requires pwsh for the standalone C# presentation owner')
    raw = (source / art._F002).read_bytes()
    pages = list(art._page_spans(raw))
    assert len(pages) == 174
    assert (pages[3][:2], pages[75][:2], pages[78][:2], pages[-1][:2]) == (
        (94, 132), (2463, 2489), (2553, 2567), (5819, 5870))
    primary = tmp_path / 'native.etw'; primary.write_bytes(b'package-identity fixture')
    package = art.sha256(primary.read_bytes()).hexdigest()
    companion = art.publish_f002(source, primary, package)
    # Exercise the actual C# cold reader, not a second implementation of the file.
    page_path = tmp_path / 'literal'; page_path.write_bytes(pages[3][-1])
    probe = tmp_path / 'Probe.cs'
    probe.write_text(r"""
using System;
using System.IO;
namespace EraTW.Next.GEmuera;
public static class PageProbe
{
    public static void Run(string path, string sha, string expected)
    {
        using var a = new F002CharacterArtAdapter(path, sha);
        object caller = new();
        a.Show(caller, "evt", 94, 94, 5919, 9449); // existing kind-7 collapsed Last
        var first = F002CharacterArtAdapter.Visible!;
        if (first.Page != 4 || first.Source.SourceEndLine != 132 || first.Text != File.ReadAllText(expected))
            throw new Exception("page lost layout or provenance");
        object next = new();
        a.Show(next, "evt", 5819, 5870, 664525, 671666);
        F002CharacterArtAdapter.Skip(first);
        a.End(caller);
        if (F002CharacterArtAdapter.Visible?.Page != 174) throw new Exception("stale skip");
        a.End(next);
        if (F002CharacterArtAdapter.Visible != null) throw new Exception("not closed");
        using var b = new F002CharacterArtAdapter(path, new string('f', 64));
        try { b.Show("天空录觉", "evt", 94, 94, 5919, 9449); }
        catch (InvalidDataException) { return; }
        throw new Exception("foreign package");
    }
}""", encoding='utf-8')
    run = r"""
$ErrorActionPreference = 'Stop'
Add-Type -Path @('integrations/gemuera/ActorBinding.cs','integrations/gemuera/F002CharacterArtAdapter.cs',$env:PROBE)
[EraTW.Next.GEmuera.PageProbe]::Run($env:ART,$env:PACK,$env:LITERAL)
"""
    subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', run], check=True,
                   env={**os.environ, 'PROBE':str(probe), 'ART':str(companion), 'PACK':package, 'LITERAL':str(page_path)})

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
if ($env:ERATW_MEDIA_ROOT) {
    $demo = $assembly.GetType('EraTW.Next.GEmuera.TitleDemo', $true)
    $flags = [Reflection.BindingFlags]'NonPublic,Static'
    $start = $demo.GetMethod('Start', $flags)
    $end = $demo.GetMethod('End', $flags)
    $visible = $demo.GetProperty('Visible', $flags)
    $a = [object]::new()
    $b = [object]::new()
    try {
        $start.Invoke($null, @($a))
        $first = $visible.GetValue($null)
        $timer = [Diagnostics.Stopwatch]::StartNew()
        do {
            Start-Sleep -Milliseconds 20
            $next = $visible.GetValue($null)
        } until ($next.Failed -or $next.Number -gt $first.Number -or $timer.ElapsedMilliseconds -gt 3000)
        if ($next.Failed -or $next.Number -le $first.Number) { throw 'frame clock' }
        $rows = $next.Text.Split([char]10)
        if ($rows.Length -ne 45 -or ($rows | Where-Object { $_.Length -ne 150 })) { throw 'grid' }
        if (!$end.Invoke($null, @($a)) -or $null -ne $visible.GetValue($null)) { throw 'close' }
        $start.Invoke($null, @($b))
        if ($end.Invoke($null, @($a)) -or $visible.GetValue($null).Generation -le $first.Generation) { throw 'stale close' }
        if (!$end.Invoke($null, @($b)) -or $end.Invoke($null, @($b))) { throw 'duplicate close' }
    } finally {
        $demo.GetMethod('Clear', $flags).Invoke($null, @())
    }
}
'''
    subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', script], check=True,
                   env={**os.environ, 'ART_PROBE_HOST': str(host.resolve(strict=True))})


if __name__ == '__main__':
    if len(sys.argv) == 3 and sys.argv[1] == '--popup':
        probe_popup(Path(sys.argv[2]))
    else:
        unittest.main()
