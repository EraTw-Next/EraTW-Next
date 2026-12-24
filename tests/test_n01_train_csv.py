"""Minimal linked-Build CSV parsing contract for native Train.csv handling."""
import shutil
import tempfile
import unittest
from pathlib import Path

from tools.n01.batch import Profile, Session


class TrainCsvLinkedBuildTests(unittest.TestCase):
    def _root(self, *, train: str, extra: tuple[str, str] | None = None) -> Path:
        root = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, root)
        (root / "CSV").mkdir()
        (root / "ERB").mkdir()
        (root / "CSV" / "Train.csv").write_text(train, encoding="utf-8-sig")
        if extra is not None:
            name, data = extra
            (root / "CSV" / name).write_text(data, encoding="utf-8-sig")
        (root / "ERB" / "main.erb").write_text("@MAIN\nRETURN 0\n", encoding="utf-8")
        return root

    def test_duplicate_train_label_is_unbound_but_linked_build_loads(self):
        root = self._root(train="20,Action\n312,Action\n40,Unique\n")
        build = Session().build(root, Profile.native_rules(), native=True)
        self.assertNotIn(("TRAIN", "Action"), build.symbols.names)
        self.assertEqual(build.symbols.names[("TRAIN", "Unique")].number, 40)

    def test_other_csv_errors_remain_strict(self):
        root = self._root(
            train="20,Action\n312,Action\n40,Unique\n",
            extra=("FLAG.csv", "0,Zero\nbad,Nope\n"),
        )
        with self.assertRaisesRegex(ValueError, r"CSV/FLAG\.csv:2: malformed table"):
            Session().build(root, Profile.native_rules(), native=True)
