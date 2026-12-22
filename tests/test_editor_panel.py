"""Pure author-editor UI boundary tests, not real window/behavior acceptance."""
import json
import unittest

from integrations.kojo.pro03.editor import buffer_edits, literal_preview, manifest_from_fields, manifest_template
from tools.authoring.document import AuthoringError, Edit, SourceDocument


class EditorPanelTests(unittest.TestCase):
    def snapshot(self, doc):
        return {"text": doc.text, "revision": doc.revision,
                "encoding": doc.encoding, "bom_length": doc.bom_length}

    def test_import_rechecks_unsaved_buffer_before_creating_or_switching(self):
        from unittest.mock import Mock, patch
        from integrations.kojo.pro03.editor import AuthorEditor
        editor = Mock()
        editor.variants.return_value = []
        editor.discard_ok.return_value = False
        result = dict(input_id='input', compiler='n01', ir=66, source_path='garden.erb',
                      source_revision='rev', method_source=[], candidate_text='场景 GARDEN')
        current = dict(input_id='input', compiler='n01', ir=66, files=[
            dict(source_path='garden.erb', source_revision='rev', status='generated')])
        with patch('integrations.kojo.pro03.editor.simpledialog.askstring', return_value='story/garden.story'), \
             patch('integrations.kojo.pro03.editor.messagebox.askyesno', return_value=True):
            AuthorEditor._import_verified(editor, result, current)
        editor.discard_ok.assert_called_once()
        editor.service.call.assert_not_called()
        editor.load_document.assert_not_called()
        editor.fail.assert_not_called()

    def test_unicode_buffer_to_exact_byte_edit(self):
        doc = SourceDocument.load(b"\xef\xbb\xbf" + "场景 GARDEN\r\n说 花🙂\r\n".encode())
        value = doc.text.replace("花🙂", "庭院")
        edits = buffer_edits(self.snapshot(doc), value)
        self.assertEqual(len(edits), 1)
        self.assertEqual(doc.edit(doc.revision, [Edit(**edit) for edit in edits]),
                         b"\xef\xbb\xbf" + value.encode())
        self.assertEqual(edits[0]["expected"], "花🙂")

    def test_unchanged_buffer_no_edits(self):
        doc = SourceDocument.load(b"\xff\xfe" + "场景 GARDEN\r\n".encode("utf-16-le"))
        self.assertEqual(buffer_edits(self.snapshot(doc), doc.text), [])

    def test_bad_encoding_does_not_guess(self):
        doc = SourceDocument.load(b"@F\r\nPRINTL garden\r\n", "cp932")
        with self.assertRaises(AuthoringError):
            buffer_edits(self.snapshot(doc), doc.text.replace("garden", "🙂"))

    def test_form_builds_real_existing_schema_fields(self):
        data = manifest_template("rules")
        fields = {k: v if isinstance(v, str) else json.dumps(v) for k, v in data.items()}
        self.assertEqual(manifest_from_fields(fields), data)
        self.assertEqual(data["save_binding"], "required")
        self.assertEqual(manifest_template("resource.background")["entry"]["target"], "default")

    def test_form_rejects_invalid_json_before_proposal(self):
        with self.assertRaises(AuthoringError):
            manifest_from_fields({"entry": "{"})

    def test_literal_preview_does_not_claim_execution(self):
        text = "场景 GARDEN\n若式 FLAG:1 == 7\n说 Garden\n调用 OUTCOME\n结束"
        self.assertEqual(literal_preview(text), "Garden")
