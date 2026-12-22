"""Synthetic scripts only; no game installation or interpreter required."""
import json
import unittest

from tools.n01.kojo_delta import Book, author_row, compare, pair_books, scan


def book(author, script, actor=7, ext='.erb'):
    b = Book(author, actor, author)
    b.files[ext] = 1
    for record in scan(script, 'ERB/' + author + ext, actor, author):
        if 'declarations' in record:
            b.headers.append(record['declarations'])
        else:
            b.functions.append(record)
    b.index()
    return b


class KojoDeltaTest(unittest.TestCase):
    def test_selector_reused_by_different_author(self):
        old = book('alpha', '@M_KOJO_K7_1\nRESULTS = _A\n@M_KOJO_A_EVENT_K7_2\nPRINTL x')
        moved = book('renamed', '@M_KOJO_K7_2\nRESULTS = _A\n@M_KOJO_A_EVENT_K7_2\nPRINTL x')
        added = book('beta', '@M_KOJO_K7_1\nRESULTS = _B\n@M_KOJO_B_EVENT_K7_2\nPRINTL y')
        common = Book('', None, '')
        pairs = list(pair_books([common, old], [common, added, moved]))[1:]
        for pair in pairs:
            compare(*pair)
        self.assertEqual(pairs[0][:2], (old, moved))
        self.assertEqual(moved.functions[1]['old_path'], 'ERB/alpha.erb')
        self.assertEqual(moved.functions[1]['status'], 'same')
        self.assertEqual(author_row(*pairs[1], {7})['改动类别'], '同角色新增作者')
        self.assertTrue(all(f['status'] == 'added' and f['old_line'] is None for f in added.functions))

    def test_physical_spans_and_nonverbatim_outputs(self):
        script = '; @fake\r\n @A(ARG)\r\n[SKIPSTART]\r\n@hidden\r\n[SKIPEND]\r\nPRINTFORMW  %X%;secret  \r\n@B, ARG\r\nX=2 ;a\r\n'
        a = book('folder', script, None)
        b = book('folder', script.replace('\r\n', '\n').replace('  %X%', ' %X%').replace('X=2 ;a', ' X = 2 ;b'), None)
        compare(a, b, '公共')
        self.assertEqual([(f['name'], f['line'], f['end']) for f in a.functions], [('A', 2, 6), ('B', 7, 8)])
        self.assertEqual([f['change'] for f in b.functions], ['正文', '注释或格式'])
        self.assertNotIn('secret', json.dumps(b.functions))

    def test_logic_separated_from_print_semicolon_and_helper(self):
        script = '@M_KOJO_K7\n@M_KOJO_MESSAGE_COM_K7_1\nIF X==1\nCALL AUX\nENDIF\n@AUX\nPRINTL a;z\n@OLD\nRETURN 1'
        a = book('gamma', script)
        b = book('gamma', script.replace('X==1', 'X==2').replace('a;z', 'a;b').replace('@OLD', '@NEW'))
        compare(a, b, '同目录名')
        self.assertTrue(a.active and a.functions[1]['implemented'])
        self.assertEqual([f['change'] for f in b.functions], ['不变', '逻辑', '正文', '新增'])
        self.assertEqual(a.functions[-1]['status'], 'removed')
        self.assertEqual(author_row(a, b, '同目录名', {7})['入口修改'], 1)

    def test_duplicates_and_unresolved_books(self):
        a = book('first', '@M_KOJO_K7\n@M_KOJO_EVENT_K7_2\nPRINT x\n@DUP\n@dup')
        b = book('other', '@M_KOJO_K7\n@M_KOJO_EVENT_K7_2\nPRINT y\n@DUP')
        common = Book('', None, '')
        pairs = list(pair_books([common, a], [common, b]))[1:]
        self.assertEqual([r for _, _, r in pairs], ['无法配对', '无法配对'])
        for pair in pairs:
            compare(*pair)
        self.assertTrue(a.functions[-1]['conflict'])
        self.assertEqual(b.functions[-1]['status'], 'ambiguous')
        self.assertIsNone(b.functions[-1]['old_path'])

    def test_shell_with_unreferenced_printing_helper(self):
        shell = '@M_KOJO_K7\n@M_KOJO_EVENT_K7_1\n;PRINT x\nRETURN 0\n@AUX\nPRINT y'
        self.assertEqual(book('blank', shell).category, '空壳')

    def test_unconfirmed_role_split_is_not_a_rename(self):
        def branch(name, role):
            return book(name, f'@M_KOJO_K{role}\n@M_KOJO_EVENT_K{role}_1\nPRINTL a\n'
                              f'@M_KOJO_EVENT_K{role}_2\nPRINTL b', role)
        common = Book('', None, '')
        pairs = list(pair_books([common, branch('alpha', 7), branch('beta', 7)],
                                [common, branch('alpha', 8), branch('beta', 9)]))[1:]
        self.assertEqual([x[2] for x in pairs], ['无法配对'] * 4)

    def test_shared_selector_blocks_both_books(self):
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from tools.n01.kojo_delta import BASE, PERSONAL, read_tree
        with TemporaryDirectory() as tmp:
            for i in (1, 2):
                folder = Path(tmp) / BASE / PERSONAL / f'【7】choice{i}'
                folder.mkdir(parents=True)
                (folder / 'a.erb').write_text(f'@M_KOJO_K7\nRETURN 1\n@M_KOJO_EVENT_K7_{i}\nPRINTL unique', encoding='utf-8')
            books, _ = read_tree(Path(tmp))
            self.assertEqual([b.category for b in books[1:]], ['多作者或重号'] * 2)
