"""Ordered media packets only. No graphics context, external files or host execution."""
import unittest

from tests.test_n01_f09_arrays import build, unit
from tools.n01.pack import _pack, _rule_proof
from tools.n01.terms import Slot


class TailMedia(unittest.TestCase):
    def test_graphics_and_html_methods(self):
        built = build({
            'a.erh': '#DIM Cube, 3, 5, 5\n',
            'a.erb': '''@SYSTEM_TITLE
#DIM G_ID
#DIM CursorPos
#DIMS LayerNames, 4
#DIMS Caption
gclear G_ID, 0x00000000
GDRAWSPRITE G_ID, Caption, 0, 0, SPRITEWIDTH(Caption), SPRITEHEIGHT(Caption), Cube:CursorPos:0:0
GDRAWSPRITE G_ID, Caption
SPRITEANIMECREATE @"%LayerNames:CursorPos%_loop", 270, 270
SPRITEANIMEADDFRAME @"%LayerNames:CursorPos%_loop", G_ID, 0, 0, 270, 270, 0, 0, 4000
SPRITECREATE @"%LayerNames:CursorPos%_%TOSTR(CursorPos)%", G_ID
SPRITEANIMEADDFRAME @"%LayerNames:CursorPos%_loop", G_ID, 0, 0, 270, 270, 0, 0, 70
RETURN
@TrimTags, ARGS
#FUNCTIONS
HTML_TAGSPLIT ARGS, LOCALS
LOCAL:2 = RESULT
LOCALS += LOCALS:(LOCAL:1)
RETURNF LOCALS
@MeasureTags, ARGS
#FUNCTION
SWAP LOCAL:1, RESULT
HTML_TAGSPLIT ARGS
FOR LOCAL, 0, RESULT
SPLIT RESULTS:LOCAL, "/", LOCALS
NEXT
SWAP LOCAL:1, RESULT
RETURNF LOCAL:1
''',
        })
        for name in ('SYSTEM_TITLE', 'TrimTags', 'MeasureTags'):
            with self.subTest(label=name):
                self.assertFalse(unit(built, name).issues, unit(built, name).issues)
        draft = built.draft('a.erb')
        # Cube is an editor declaration, absent from the trusted game layout.
        with self.assertRaisesRegex(ValueError, 'no trusted storage layout'):
            _pack(built)
        ops = _rule_proof(built)['units'][0]['ops']
        self.assertEqual([o['kind'] for o in ops[:7]], [
            'graphics-clear', 'gdraw-sprite', 'gdraw-sprite', 'sprite-anime-create',
            'sprite-anime-add-frame', 'sprite-create', 'sprite-anime-add-frame'])
        gid = {'type': 'Slot', 'bank': 'G_ID', 'indices': [0]}
        self.assertEqual(ops[0]['value'], [gid, 0])
        sprite, width, height = ops[3]['value']
        self.assertEqual((sprite['type'], width, height), ('Expr', 270, 270))
        for index, delay in [(4, 4000), (6, 70)]:
            with self.subTest(delay=delay):
                self.assertEqual(ops[index]['value'], [sprite, gid, 0, 0, 270, 270, 0, 0, delay])
        for name, index, bank in [('TrimTags', 0, 'LOCALS'), ('MeasureTags', 1, 'RESULTS')]:
            with self.subTest(destination=bank):
                op = unit(built, name).ops[index]
                self.assertEqual((op.kind, op.value), ('html-tag-split', (Slot('ARGS', (0,)), Slot(bank, (0,)))))
        self.assertIn('拆分网页标签 ARGS:0, LOCALS', draft)
        self.assertIn('拆分网页标签 ARGS:0\n', draft)

    def test_reject_wrong_types_and_destinations(self):
        for line in ['GCLEAR LOCAL, "argb"', 'SPRITEANIMECREATE 1, 1, 1',
                     'SPRITEANIMEADDFRAME "frame", 1, 0, 0, 2, 2, 0, 0',
                     'HTML_TAGSPLIT LOCAL', 'HTML_TAGSPLIT ARGS, LOCALS:1']:
            with self.subTest(line=line):
                target = unit(build({'a.erb': '@SYSTEM_TITLE\n' + line + '\nRETURN\n'}))
                self.assertTrue(target.issues)


def test_shared_scene(tmp_path):
    """Each call retains its real operands, layer order, old size and wait.
    In an unrelated author's variant the same helper name is never claimed."""
    from tools.n01 import kojo22_s as media
    from tools.n01.compiler import lower
    from tools.n01.symbols import PackageNames, Symbols
    scope = Symbols(native=True, game=True, engine_ordered=True, headers_known=True, macro_names=set())
    for rel, title, color in ((media._OKUU, 'M_KOJO_COLOR_K37', '90, 255, 60'),
                              (media._ORIN, media._COLOR, '0xDC143C')):
        path = tmp_path / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text('@' + title + '\nSETCOLOR ' + color + '\n', encoding='utf-8')
    def project_body(raw, *, folder, aliases, symbols):
        return lower(raw, author=False, aliases=aliases, symbols=symbols)
    bound = media.prepare(tmp_path, scope, PackageNames(), project_body, {})
    for title, rgb in (('M_KOJO_COLOR_K37', 0x5aff3c), (media._COLOR, 0xdc143c)):
        merged = bound['v22s_' + title.casefold()][2]
        assert [op.value for op in merged.ops if op.kind == 'foreground'] == [rgb]
    examples = {
        'k9_すかーとめくり': [
            'OLD_SIZE = FLAG:3', 'FLAG:3 = 100', 'CALL 画像セット("one",0,0,FLAG:3,0)',
            'CALL 画像セット("two",0,0,FLAG:3,1)', 'CALL 画像一斉表示("LEFT",0,1,-1)', 'WAIT', 'FLAG:3 = OLD_SIZE'],
        'm_kojo_吧友火焔猫燐制作_event_k36_1': ['CALLFORM M_KOJO_COLOR_K37', 'PRINTL A',
                                               'CALLFORM ' + media._COLOR, 'PRINTL B'],
        'isaac_display_com_image': ['CALL IMAGE_CHARA_OVERRIDE("特殊服装", TARGET)', 'CALL PRINT_IMAGE(RESULTS)']}
    for actor, author, path, key, deps in (
        (36, '【36】阿燐-吧友自制', media._ORIN, 'm_kojo_吧友火焔猫燐制作_event_k36_1', ('M_KOJO_COLOR_K37', media._COLOR)),
        (1, '灵梦-少女之梦', media._BOOKS + '001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_functions.ERB',
         'isaac_display_com_image', ('IMAGE_CHARA_OVERRIDE', 'PRINT_IMAGE')),
        (9, '夢美', media._BOOKS + '009 Yumemi [夢美]/夢美/Lib/M_KOJO_K9_関数ライブラリ.ERB',
         'k9_すかーとめくり', ('画像セット', '画像一斉表示')),
    ):
        row = dict(actor=actor, author=author, path=path, name=key, line=1, end=100, conflict=False)
        script = '\n'.join(['@' + key, *examples[key], 'RETURN'])
        ports = {'v22s_' + dep.casefold(): object() for dep in deps}
        result, _ = media.project(script.encode(), [row], set(), scope, ports)
        expected = script
        for name in deps:
            expected = expected.replace('CALLFORM ' + name, 'CALL V22S_' + name).replace(
                'CALL ' + name, 'CALL V22S_' + name)
        assert result.decode() == expected
        assert media.project(script.encode(), [{**row, 'author': 'other'}], set(), scope, ports)[0] == script.encode()

    # Sixth argument is a live colour after precomposition; neither substituting
    # the old five-field SPTALK ABI nor dropping the surrounding wait is legal.
    row = dict(actor=30, author='映姫様', path=media._LIBRARY, name='K30_SPTALK', line=1, end=6, conflict=False)
    body = '@K30_SPTALK\nCALL SPTALK, 30, 表情, 0, MESSAGE, 1, HTML_COLOR\nSIF FLAG:4\nWAIT\nRETURN'
    ports = {'v22s_sptalk': object(), 'v22s_' + media.c1._PRE.casefold(): object()}
    assert media.project(body.encode(), [row], set(), scope, ports)[0].decode() == body.replace('CALL SPTALK', 'CALL V22S_SPTALK')
