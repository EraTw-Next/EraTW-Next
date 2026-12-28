"""A separate pinned test menu exercises the W4D compiler, reader and input loop."""
from hashlib import sha256
from pathlib import Path
import subprocess

import pytest

from tests.n01_linked import linked_public_package
from tools.n01 import w4_d_pack as buttons
from tools.n01.compiler import Op, Span, lower
from tools.n01.kojo_core import NodeRef
from tools.n01.symbols import BUILTINS, Symbols


MENU = b"""@SYSTEM_TITLE
PRINTL [0] stay
PRINTL [1] go
BINPUT 0,1,0
SELECTCASE RESULT
CASE 0
RETURN 11
CASEELSE
RETURN 42
ENDSELECT
"""


def test_selected_choice_consumes_the_current_wait_once(monkeypatch, tmp_path):
    path = 'ERB/Dispatch.ERB'
    profile = Symbols(native=True, engine_ordered=True, game=True, macro_names=set(), builtins=BUILTINS)
    def compile_menu(data):
        unit, = lower(data, author=False, aliases={}, symbols=profile, source_path=path)
        assert not unit.issues
        return unit.ops[4]

    assert compile_menu(MENU).kind == 'button-input-int'
    monkeypatch.setitem(buttons._BUTTON_FILES, path, (1, 10, sha256(MENU).hexdigest()))
    monkeypatch.setitem(buttons._BUTTON_SPANS, path, {(4, 44, 56): 0})
    assert compile_menu(MENU) == Op('w4-binput', (0, (0, 1)), Span(4, 44, 56))
    assert compile_menu(MENU.replace(b'stay', b'wait')).kind == 'button-input-int'

    data, identity, grants = linked_public_package(tmp_path, MENU)
    assert [(b.name, b.permission) for b in grants] == [('RESULT', 1)]
    binary = tmp_path / 'w4-button.etw'
    binary.write_bytes(data)
    base = Path(__file__).resolve().parents[1]
    sdk = base / '.local/win-wave1/sdk9/dotnet.exe'
    proc = subprocess.run([str(sdk) if sdk.is_file() else 'dotnet', 'run', '--project',
                           str(base / 'tests/kojo-core-tests'), '--', '--w4-button',
                           identity['hostAbiAndTablesSha256'], str(binary)],
                          capture_output=True, text=True, timeout=90)
    assert proc.returncode == 0, proc.stdout + proc.stderr


@pytest.mark.parametrize('options', [(0, (1,)), (1, (0, 1, 1)), (0, (-1, 0)), (0, (0, 0x40000000))])
def test_bad_option_layout_cannot_be_encoded(options):
    op = Op('w4-binput', options, Span(4, 44, 56))
    with pytest.raises(ValueError, match='button values'):
        buttons.button_node(op, 1, NodeRef(1, 2), NodeRef(1, 1))
