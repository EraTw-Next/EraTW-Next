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

        // Navigation changes focus only. All game commands still originate from
        // the live button's press/release or the host's validated choice router.
        private bool RouteModernHud(InputEvent input, Control? focus)
        {
            if (input is not InputEventKey key || key.AltPressed || key.MetaPressed ||
                _owner._shortcuts.Covered || _veil.Visible || _intent.Visible || _notice.Visible ||
                _readingNotice || _answer.HasImeText() || DialogueInput.HasImeText() ||
                focus is LineEdit or TextEdit || focus != null && focus != this && !IsAncestorOf(focus))
                return false;

            if (_question != null)
            {
                if (key.CtrlPressed && !key.ShiftPressed && key.Keycode == Key.F && Searchable(_question))
                {
                    if (key.Pressed && !key.Echo) _owner.FindAction();
                    return true;
                }
                if (key.CtrlPressed || key.ShiftPressed || _question.Choices.Length <= _answerCapacity ||
                    key.Keycode is not (Key.Pageup or Key.Pagedown)) return false;
                if (key.Pressed && !key.Echo) TurnAnswers(key.Keycode == Key.Pageup ? -1 : 1);
                return true;
            }
            if (_frame.TimeoutMs > 0 || !_reading.Visible) return false;

            if (key.Keycode == Key.Pageup && !key.CtrlPressed && !key.ShiftPressed &&
                (focus == this || focus == Passage || focus == _historyKey) && !ReadingNavigationBlocked)
            {
                if (key.Pressed && !key.Echo) History();
                return true;
            }

            if (key.CtrlPressed)
            {
                if (key.ShiftPressed || key.Keycode != Key.F || !_answerToggle.IsVisibleInTree()) return false;
                if (key.Pressed && !key.Echo) SetLookup(true);
                return true;
            }

            static bool Available(Button b) => b.IsVisibleInTree() && !b.Disabled &&
                !b.IsQueuedForDeletion() && b.FocusMode == FocusModeEnum.All;
            if (key.Keycode == Key.F6 && _owner._preferences.Current.PrivacyKey != 6)
            {
                if (key.Echo || !key.Pressed) return true;
                // Resolve on demand, since switching target, changing waits and
                // entering a catalogue all replace the action rows.
                Button[] navigation = [_mapKey, _tripKey, _hudSettings, _hudAuthor, _hudSystem,
                    _hudPrivacy, _logKey, _saveKey, _agent, _settingsKey, _sceneBack, _sceneNext];
                Button[] actions = [.. _directoryItems, .. _rows.Where(b => b.HasMeta("native_index")),
                    _directory, _changeTarget, _intentAction, _seeAll];
                Button[] categories = [.. _categories, _toolsKey, _itemLookup, _inventoryStop];
                Button[] people = [.. _rows.Where(b => _left.IsAncestorOf(b))];
                Button[][] zones = [actions, categories, _playbackKeys, _footerKeys, people, navigation];
                int current = Array.FindIndex(zones, group => group.Any(b => b == focus));
                if (current < 0 && key.ShiftPressed) current = 0;
                int direction = key.ShiftPressed ? -1 : 1;
                for (int step = 1; step <= zones.Length; step++)
                {
                    int zone = (current + step * direction + zones.Length) % zones.Length;
                    if (zones[zone].FirstOrDefault(Available) is not { } target) continue;
                    CancelGesture();
                    target.GrabFocus();
                    break;
                }
                return true;
            }

            if (focus is not Button active || key.ShiftPressed ||
                key.Keycode is not (Key.Left or Key.Right)) return false;
            var row = _playbackKeys.Contains(active) ? _playbackKeys :
                _footerKeys.Contains(active) ? _footerKeys : null;
            if (row is null) return false;
            if (key.Pressed && !key.Echo)
            {
                int at = Array.IndexOf(row, active);
                int direction = key.Keycode == Key.Left ? -1 : 1;
                for (int step = 1; step <= row.Length; step++)
                {
                    var next = row[(at + step * direction + row.Length) % row.Length];
                    if (!Available(next)) continue;
                    next.GrabFocus();
                    break;
                }
            }
            return true;
        }

        internal int AnswerIndex(Button button)
        {
            if (_question == null || button.Disabled) return -1;
            int index = _confirmButtons.IndexOf(button);
            return index >= 0 && index < _question.Choices.Length ? index : -1;
        }

        private string[] ShortcutValues(NativeFrame question) => question.Choices
            .Select((c, i) => _confirmButtons[i].Disabled ? "" : c.Value).ToArray();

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
                    _owner._hotkeys.BindChoices(ShortcutValues(question), _answerStart);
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
