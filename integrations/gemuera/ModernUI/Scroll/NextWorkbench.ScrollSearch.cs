#nullable enable
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        // Snapshot displayed text on the Godot thread. Never read the journal,
        // editor contents, local dialogue, or unrevealed story lines here.
        internal string? CurrentSearchPage(NativeFrame page)
        {
            if (!IsVisibleInTree() || !ReferenceEquals(page, _frame) || _localWords.Length != 0) return null;
            var body = ReferenceEquals(_question, page) || _readingNotice ? _confirmBody : Passage;
            if (!body.IsVisibleInTree() || body.VisibleCharacters >= 0) return null;
            var text = body.GetParsedText().TrimEnd('\r', '\n');
            int rows = 0;
            for (int i = text.Length - 1; i >= 0; --i)
                if (text[i] == '\n' && ++rows == 200) return text[(i + 1)..];
            return text;
        }
    }
}
