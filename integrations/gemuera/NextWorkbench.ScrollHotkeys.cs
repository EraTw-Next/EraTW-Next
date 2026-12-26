#nullable enable
using System;
using System.Linq;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private string? _answerHint;
        internal void PauseForGesture() => PauseDisplay();

        internal int AnswerIndex(Button button)
        {
            if (_question == null || button.Disabled) return -1;
            int index = _confirmButtons.IndexOf(button);
            return index >= 0 && index < _question.Choices.Length ? index : -1;
        }

        internal HotkeyFocus ShortcutScope(Control? owner, InputEvent input)
        {
            if (_veil.Visible || _intent.Visible || !_reading.Visible || _notice.Visible ||
                OutsideDialog || _answer.HasImeText() || DialogueInput.HasImeText()) return HotkeyFocus.Overlay;
            if (_question is { Choices.Length: > 0 } question)
            {
                if (input is InputEventMouseButton || owner is BaseButton && (owner is not Button b || AnswerIndex(b) < 0) ||
                    _confirmButtons.Count < question.Choices.Length)
                    return HotkeyFocus.Overlay;
                if (!ReferenceEquals(_owner._choiceBinding, question))
                {
                    _owner._choiceBinding = question;
                    _owner._hotkeys.BindChoices(question.Choices.Select((c, i) =>
                        _confirmButtons[i].Disabled ? "" : c.Value).ToArray(), _answerStart);
                }
                return HotkeyFocus.Choices;
            }
            if (Menu || _question != null || _readingNotice || owner is BaseButton ||
                input is InputEventMouseButton mouse && !Passage.GetGlobalRect().HasPoint(mouse.Position))
                return HotkeyFocus.Overlay;
            return HotkeyFocus.Reading;
        }

        internal void ClearAnswerHint()
        {
            if (_answerHint == null) return;
            if (_question != null && _confirmTitle.Text.EndsWith(_answerHint, StringComparison.Ordinal))
                _confirmTitle.Text = _confirmTitle.Text[..^_answerHint.Length];
            _answerHint = null;
        }

        internal void PreviewAnswer(int index)
        {
            ClearAnswerHint();
            if (_question == null) return;
            if (index < 0 || index >= _question.Choices.Length || _confirmButtons[index].Disabled)
                _confirmTitle.GrabFocus();
            else _confirmButtons[index].GrabFocus();
            if (_owner.ShortcutHint.Length == 0) return;
            _answerHint = _owner.ShortcutHint;
            _confirmTitle.Text += _answerHint;
        }
    }
}
