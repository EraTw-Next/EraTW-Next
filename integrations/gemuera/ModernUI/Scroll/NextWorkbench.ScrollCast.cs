#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private TextureRect _guest = null!;
        private readonly Dictionary<TextureRect, RegionPerson> _cast = new();
        private readonly Dictionary<TextureRect, MediaPicture> _companionPictures = new();
        private RegionPerson? _focusPerson;
        private string? _chosenPersonId;

        private void BuildCast()
        {
            _listener = MediaLayer(0, 0, 0, 0, false);
            _guest = MediaLayer(0, 0, 0, 0, false);
            Lead = MediaLayer(0, 0, 0, 0, false);
            _listener.Name = "BetaListener";
            _guest.Name = "BetaGuest";
            Lead.Name = "BetaLead";
            foreach (var layer in new[] { _listener, _guest, Lead })
            {
                layer.MouseDefaultCursorShape = CursorShape.PointingHand;
                layer.GuiInput += e => {
                    if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } ||
                        !_owner.ScrollReady() || ReadingInputBlocked || !_cast.TryGetValue(layer, out var actor)) return;
                    layer.AcceptEvent();
                    CancelGesture();
                    FocusActor(actor);
                };
            }
            GetWindow().FocusExited += () => _portraitPress = null;
            TreeExiting += () => { ReleaseCompanion(_listener); ReleaseCompanion(_guest); };
        }

        private void FocusActor(RegionPerson actor)
        {
            if (!(_frame.Region ?? UnmappedRegion).People.Contains(actor)) return;
            _chosenPersonId = actor.Id;
            if (_focusPerson != actor)
            {
                RevokeRecall();
                _suggestions = null;
                _focusPerson = actor;
                if (!_cast.ContainsValue(actor)) BindCast(_frame);
                else _actorKey.Disabled = false;
                RefreshAiConnectionPage();
                ApplyStageLight();
                FillSides();
                StyleActionButton(_agent);
                TintModernHud();
            }
        }

        // Lead borrows the runtime's texture. Only companions own their decoded pictures.
        private void ReleaseCompanion(TextureRect layer)
        {
            _companionPictures.Remove(layer);
            var old = layer.Texture;
            layer.Texture = null;
            old?.Dispose();
        }

        private static List<RegionPerson> PortraitCandidates(ReadOnlySpan<RegionPerson> people,
            long? master, long? focused)
        {
            // Count the player as a possible collision before filtering.
            // A shared number cannot identify the owner of a portrait.
            var unique = new Dictionary<long, bool>();
            foreach (var person in people)
                if (person.Number is long number && number > 0 && !unique.TryAdd(number, true))
                    unique[number] = false;

            var result = new List<RegionPerson>();
            // Keep source order within both groups, including repeated indices.
            var others = focused.HasValue ? new List<RegionPerson>() : result;
            foreach (var person in people)
            {
                if (person.Index == master || person.Number is not long id || id <= 0 || !unique[id]) continue;
                if (person.Index == focused) result.Add(person);
                else others.Add(person);
            }
            if (focused.HasValue) result.AddRange(others);
            return result;
        }

        private void BindCast(NativeFrame frame)
        {
            var people = (frame.Region ?? UnmappedRegion).People;
            long? master = NativeStatus.ReadNumber(frame, "master");
            List<RegionPerson> nearby = Lead.Texture is null && _owner._mediaPeople.Count == 0
                ? [] : PortraitCandidates(people.AsSpan(), master, _focusPerson?.Index);
            string KeyOf(RegionPerson person) => person.Number!.Value.ToString(CultureInfo.InvariantCulture);
            var lead = nearby.FirstOrDefault(p => p.IsTarget && KeyOf(p) == _owner.MediaActorKey);
            _cast.Remove(Lead);
            if (lead is not null && Lead.Texture is not null) _cast[Lead] = lead;
            int next = 0;
            foreach (var layer in new[] { _listener, _guest })
            {
                var previous = _cast.GetValueOrDefault(layer);
                _cast.Remove(layer);
                while (next < nearby.Count)
                {
                    var person = nearby[next++];
                    string key = KeyOf(person);
                    if (person.IsTarget || key == _owner.MediaActorKey || !_owner._mediaPeople.TryGetValue(key, out var media)) continue;
                    if (previous?.Number != person.Number || previous?.Id != person.Id || layer.Texture is null ||
                        !_companionPictures.ContainsKey(layer))
                    {
                        ReleaseCompanion(layer);
                        previous = null;
                        _owner._mediaPreferences.TryGetValue("actor:" + key, out var preferred);
                        foreach (var variant in media.Variants.OrderByDescending(v => v.File == preferred))
                            if (_owner.LoadMediaPicture(variant) is { } texture)
                            {
                                layer.Texture = texture;
                                _companionPictures[layer] = variant;
                                break;
                            }
                    }
                    if (layer.Texture is null) continue;
                    _cast[layer] = person;
                    break;
                }
                if (!_cast.ContainsKey(layer)) ReleaseCompanion(layer);
            }
            var visible = new[] { _listener, Lead, _guest }.Where(layer => layer.Texture is not null).ToArray();
            foreach (var layer in new[] { _listener, Lead, _guest })
            {
                layer.Visible = layer.Texture is not null;
                bool known = _cast.TryGetValue(layer, out var person);
                layer.MouseFilter = known ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
                layer.TooltipText = known ? $"聚焦 {person!.Name}" : "";
                if (!layer.Visible) continue;
                float width = visible.Length == 3 ? 470 : 648;
                float x = 960 + (Array.IndexOf(visible, layer) - (visible.Length - 1) * .5f) * width;
                layer.Position = new Vector2(x - width / 2, layer == Lead ? 108 : 164);
                layer.Size = new Vector2(width, 1080 - layer.Position.Y);
            }
            if (BetaProfileVisible && _profilePerson is { } inspected) ShowProfilePortrait(inspected);
            // A portrait is optional. Never substitute a different person when art or identity disappears.
            var focus = people.FirstOrDefault(p => p.Index != master &&
                (_chosenPersonId is null ? p.IsTarget : p.Id == _chosenPersonId));
            if (_focusPerson is not null && (focus is null || _focusPerson.Id != focus.Id || _focusPerson.Number != focus.Number ||
                _focusPerson.Index != focus.Index || _focusPerson.Name != focus.Name)) RevokeRecall();
            _focusPerson = focus;
            _actorKey.Disabled = focus is null;
            if (_aiCarry && (_recallConsentActor is null || MemoryActor(frame) != _recallConsentActor))
            {
                RevokeRecall();
                RefreshAiConnectionPage();
            }
        }

        private sealed record PortraitRow(NativeFrame Frame, RegionPerson Person, string Number,
            Button NameKey, Label Count, Button Back, Button Next, MediaPerson Media, System.Threading.Tasks.Task<MediaPicture[]> Check);
        private sealed record PortraitPress(PortraitRow Row, Button Trigger, Key? Direction,
            string Scene, MediaPicture Before, MediaPicture Target);
        private readonly Dictionary<RegionPerson, PortraitRow> _portraitRows = new();
        private PortraitPress? _portraitPress;
        private const int PersonRowHeight = 84;

        private string? PortraitNumber(RegionPerson actor)
        {
            if (actor.Number is not long number || number <= 0 || string.IsNullOrEmpty(actor.Id) ||
                NativeStatus.ReadNumber(_frame, "master") is not long master || actor.Index == master ||
                _frame.Region is not { Status: "observed" } region ||
                !region.People.Any(p => ReferenceEquals(p, actor)) ||
                region.People.Count(p => p.Number == number || p.Index == actor.Index || p.Id == actor.Id) != 1)
                return null;
            return number.ToString(CultureInfo.InvariantCulture);
        }

        private TextureRect? ActorLayer(RegionPerson actor) =>
            _cast.FirstOrDefault(pair => ReferenceEquals(pair.Value, actor)).Key;

        private MediaPicture? DisplayedPortrait(PortraitRow row)
        {
            if (!row.Check.IsCompletedSuccessfully) return null;
            var layer = ActorLayer(row.Person);
            if (layer == Lead) return _owner._mediaPortraitChoice;
            if (layer is not null) return _companionPictures.GetValueOrDefault(layer);
            if (BetaProfileVisible && ReferenceEquals(_profilePerson, row.Person)) return _profilePicture;
            // Off-stage rows describe the verified choice for their next appearance.
            var selected = _owner._mediaPreferences.GetValueOrDefault("actor:" + row.Number);
            return row.Check.Result.FirstOrDefault(v => v.File == selected) ?? row.Check.Result.FirstOrDefault();
        }

        private bool LivePortraitRow(PortraitRow row) =>
            ReferenceEquals(_frame, row.Frame) && ReferenceEquals(_owner._shown, row.Frame) &&
            _portraitRows.GetValueOrDefault(row.Person) == row && _rows.Contains(row.NameKey) &&
            ReferenceEquals(_owner._mediaPeople.GetValueOrDefault(row.Number), row.Media) &&
            PortraitNumber(row.Person) == row.Number;

        private void SyncPortraitRow(RegionPerson person)
        {
            if (!_portraitRows.TryGetValue(person, out var row) || !LivePortraitRow(row) ||
                !row.Check.IsCompletedSuccessfully) return;
            var choices = row.Check.Result;
            var current = DisplayedPortrait(row);
            int at = Array.FindIndex(choices, picture => picture.File == current?.File);
            row.Count.Text = choices.Length == 0 ? "无立绘" : at < 0 ? "未确认" : $"{at + 1} / {choices.Length}";
            row.Count.AccessibilityName = $"{person.Name} · 立绘 {row.Count.Text} · {current?.Label}";
            bool canChange = at >= 0 && choices.Length > 1 && _owner._mediaPreferencePath is not null &&
                (person.IsTarget ? ActorLayer(person) == Lead && row.Number == _owner.MediaActorKey :
                    row.Number != _owner.MediaActorKey);
            if (!canChange && (row.Back.HasFocus() || row.Next.HasFocus())) row.NameKey.GrabFocus();
            row.Back.Visible = row.Next.Visible = canChange;
            if (canChange && BetaProfileVisible && ReferenceEquals(_profilePerson, person))
                _profileClose.FocusNext = _profileClose.GetPathTo(row.Back);
        }

        private Label AddPortraitCount(Button nameKey, int top)
        {
            var count = AddLabel(_sceneList, "核对中", 37, top, 80, 34, 17, _inkLabels,
                align: HorizontalAlignment.Center);
            nameKey.TreeExiting += () =>
            {
                _inkLabels.Remove(count);
                if (GodotObject.IsInstanceValid(count)) count.QueueFree();
            };
            return count;
        }

        private void AddPortraitRow(RegionPerson person, Button nameKey, Label count, int top)
        {
            count.Text = "核对中";
            count.AccessibilityName = "";
            if (PortraitNumber(person) is not { } number) { count.Text = "身份未确认"; return; }
            if (!_owner._mediaPeople.TryGetValue(number, out var media)) { count.Text = "无立绘"; return; }
            var check = _owner.PortraitPresets(number, media);
            PortraitRow row = null!;
            Button Arrow(int delta, int x)
            {
                Button button = null!;
                button = KeyButton(_sceneList, delta < 0 ? "‹" : "›", x, top, 36, 34,
                    () => FinishPortraitPress(button, null), 24, _rows);
                button.AccessibilityName = button.TooltipText = person.Name + (delta < 0 ? " · 上一套立绘" : " · 下一套立绘");
                button.MouseForcePassScrollEvents = true;
                button.Hide();
                button.ButtonDown += () => ArmPortraitPress(row, button, delta, null);
                button.FocusExited += () => { if (_portraitPress?.Trigger == button) _portraitPress = null; };
                button.MouseExited += () => { if (_portraitPress is { Direction: null } a && a.Trigger == button) _portraitPress = null; };
                button.GuiInput += input =>
                {
                    if (input is not InputEventKey e || e.Keycode is not (Key.Left or Key.Right) ||
                        e.AltPressed || e.CtrlPressed || !button.HasFocus()) return;
                    button.AcceptEvent();
                    if (e.Echo) return;
                    if (e.Pressed) ArmPortraitPress(row, button, e.Keycode == Key.Left ? -1 : 1, e.Keycode);
                    else FinishPortraitPress(button, e.Keycode);
                };
                return button;
            }
            row = new(_frame, person, number, nameKey, count, Arrow(-1, 0), Arrow(1, 118), media, check);
            _portraitRows[person] = row;
            _ = FinishCheck();
            async System.Threading.Tasks.Task FinishCheck()
            {
                await check;
                if (GodotObject.IsInstanceValid(this) && IsInsideTree() && LivePortraitRow(row))
                    SyncPortraitRow(person);
            }
        }

        private bool PortraitPressCurrent(PortraitPress press)
        {
            var row = press.Row;
            return LivePortraitRow(row) && !press.Trigger.Disabled && press.Trigger.HasFocus() &&
                ChoiceVisibility.Readable(_sceneList.GetParent<ScrollContainer>(), press.Trigger) &&
                GetWindow().HasFocus() && _owner.ScrollReady() && !OutsideDialog && !ScrollModal &&
                _question is null && NextBridge.Latest is { } live && live.SessionId == row.Frame.SessionId &&
                live.Revision == row.Frame.Revision && live.LoadEpoch == row.Frame.LoadEpoch &&
                live.ContentEpoch == row.Frame.ContentEpoch && press.Scene == _owner.MediaSceneKey &&
                DisplayedPortrait(row) == press.Before &&
                (row.Person.IsTarget ? row.Number == _owner.MediaActorKey && ActorLayer(row.Person) == Lead :
                    row.Number != _owner.MediaActorKey);
        }

        private void ArmPortraitPress(PortraitRow row, Button button, int delta, Key? direction)
        {
            _portraitPress = null;
            if (!LivePortraitRow(row) || DisplayedPortrait(row) is not { } current ||
                !ChoiceVisibility.EnsureReadable(_sceneList.GetParent<ScrollContainer>(), button)) return;
            var choices = row.Check.Result;
            int at = Array.FindIndex(choices, item => item.File == current.File);
            if (at < 0 || choices.Length < 2) return;
            var press = new PortraitPress(row, button, direction, _owner.MediaSceneKey, current,
                choices[(at + delta + choices.Length) % choices.Length]);
            if (PortraitPressCurrent(press)) _portraitPress = press;
        }

        private void FinishPortraitPress(Button button, Key? direction)
        {
            var press = _portraitPress;
            _portraitPress = null;
            if (press is null || press.Trigger != button || press.Direction != direction ||
                !PortraitPressCurrent(press)) return;
            var row = press.Row;
            if (_owner.LoadMediaPicture(press.Target) is not { } texture)
            {
                _owner._portraitChecks.Remove(row.Number);
                ShowBetaMessage("立绘不可用，已保留原选择。");
                return;
            }
            if (!PortraitPressCurrent(press)) { texture.Dispose(); return; }
            if (row.Person.IsTarget)
            {
                string error = _owner.PresentMedia(true, press.Target, texture, reset: false, save: true);
                if (error.Length > 0) ShowBetaMessage(error);
                return;
            }
            if (!_owner.SaveMediaPreference("actor:" + row.Number, press.Target.File))
            {
                texture.Dispose();
                ShowBetaMessage("偏好未保存，已保留原立绘。");
                return;
            }
            var layer = ActorLayer(row.Person);
            var previous = layer?.Texture;
            if (layer is not null)
            {
                layer.Texture = texture;
                _companionPictures[layer] = press.Target;
            }
            if (BetaProfileVisible && ReferenceEquals(_profilePerson, row.Person))
                SetProfilePortrait(texture, press.Target, owned: layer is null);
            else if (layer is null) texture.Dispose();
            SyncPortraitRow(row.Person);
            previous?.Dispose();
        }

        private void ApplyStageLight()
        {
            _sky.Modulate = Colors.White;
            foreach (var (layer, person) in _cast)
            {
                bool active = person == _focusPerson;
                layer.PivotOffset = layer.Size * new Vector2(.5f, 1);
                layer.Scale = Vector2.One * (active ? 1.03f : .97f);
                layer.Modulate = active ? Colors.White : new Color(.78f, .78f, .78f);
            }
            if (!_cast.ContainsKey(Lead)) { Lead.Modulate = Colors.White; Lead.Scale = Vector2.One; }
        }
    }
}
