#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        // Opaque indices into reviewed catalogues only, never paths or user-selected files.
        private IEnumerable<(string Id, MediaPicture Picture)> AgentPictures(bool portrait)
        {
            if (!_owner.MediaEnabled || _owner._mediaSession != _frame.SessionId ||
                _owner._mediaEpoch != _frame.ContentEpoch || _owner.MediaSceneKey.Length == 0 ||
                _owner._mediaBackground is null || _owner._mediaPortrait is null) yield break;
            var pictures = portrait ? _owner._mediaPerson?.Variants : _owner._mediaChoices;
            if (pictures is null) yield break;
            for (int i = 0; i < pictures.Count; i++) yield return ((portrait ? "p" : "bg") + i, pictures[i]);
        }

        private IEnumerable<(string Id, AudioStream Stream)> AgentTracks()
        {
            if (_owner._stageScore is not { } score || AgentGain() <= 0) yield break;
            int id = 0;
            foreach (var cue in score.Cues.Where(c => c.Track == StageTrack.Music).DistinctBy(c => c.Asset))
                if (_owner._stageAudio.TryGetValue(cue.Asset, out var stream) && stream.GetLength() > 0)
                    yield return ("m" + id++, stream);
        }

        private string AgentPresentationIds(BetaTicket ticket) =>
            AgentPresentationIds(ticket.Choices.Where(i => AgentChoice(ticket, i)).ToArray());

        private string AgentPresentationIds(int[] choices)
        {
            static string List(string op, IEnumerable<string> ids)
            {
                string items = string.Join(",", ids);
                return items.Length == 0 ? "" : $" {op}(id={items})";
            }
            return List("background", AgentPictures(false).Select(p => p.Id)) +
                List("portrait", AgentPictures(true).Select(p => p.Id)) + List("bgm", AgentTracks().Select(t => t.Id)) +
                (_still ? "" : List("effect", BetaEffects)) + (choices.Length == 0 ? "" :
                    " candidate(展示候选)或delegate(提议单步，玩家确认)，index整数选自:" + string.Join(",", choices));
        }

        private bool AgentChoice(BetaTicket ticket, int index) => ticket.Choices.Contains(index) &&
            FreePlanWait(ticket.Observed, false) && PlanChoiceAllowed(ticket.Observed, ticket.Observed.Choices[index]);

        private bool AgentCanPresent(AgentRequest request, AgentCommand command) => command switch
        {
            AgentCommand.Background c => AgentPictures(false).Any(p => p.Id == c.Id),
            AgentCommand.Portrait c => AgentPictures(true).Any(p => p.Id == c.Id),
            AgentCommand.Bgm c => AgentTracks().Any(t => t.Id == c.Id),
            AgentCommand.Effect c => !_still && IsBetaEffect(c.Id),
            AgentCommand.Vector => VectorLive(request),
            AgentCommand.Candidate c => AgentChoice(request.Ticket, c.Index),
            AgentCommand.Delegate c => _plan is null && AgentChoice(request.Ticket, c.Index),
            _ => false
        };

        private AgentResult PresentAgent(AgentRequest request, AgentCommand command)
        {
            var ticket = request.Ticket;
            if (!BetaTicketLive(ticket)) return new(AgentCode.Stale);
            switch (command)
            {
                case AgentCommand.Candidate c:
                    return new(UpdateSuggestions(ticket.Observed, c.Index) ? AgentCode.Applied : AgentCode.Stale);
                case AgentCommand.Delegate d:
                    return new(OfferAiPlan(ticket.Observed, [d.Index]) ? AgentCode.PendingConfirmation : AgentCode.Stale);
                case AgentCommand.Vector draw:
                    if (!VectorLive(request)) return new(AgentCode.Stale);
                    PlayVector(request, draw.Sketch);
                    break;
                case AgentCommand.Effect effect:
                    PlayBetaEffect(effect.Id);
                    break;
                case AgentCommand.Bgm music:
                    var stream = AgentTracks().FirstOrDefault(t => t.Id == music.Id).Stream;
                    if (stream is null) return new(AgentCode.UnsupportedByHost);
                    StopAgentMusic();
                    _agentMusic = new AudioStreamPlayer { Stream = stream, Bus = PresentationBuses.Music,
                        VolumeDb = Mathf.LinearToDb(AgentGain()) };
                    _agentMusicWait = ticket.Observed;
                    AddChild(_agentMusic);
                    _agentMusic.Play();
                    break;
                case AgentCommand.Background or AgentCommand.Portrait:
                    bool portrait = command is AgentCommand.Portrait;
                    string id = command is AgentCommand.Portrait p ? p.Id : ((AgentCommand.Background)command).Id;
                    var picture = AgentPictures(portrait).FirstOrDefault(entry => entry.Id == id).Picture;
                    if (picture is null || _owner.LoadMediaPicture(picture) is not { } texture)
                        return new(AgentCode.UnsupportedByHost);
                    if (!BetaTicketLive(ticket)) { texture.Dispose(); return new(AgentCode.Stale); }
                    _owner.PresentMedia(portrait, picture, texture, reset: false, save: false);
                    break;
                default: return new(AgentCode.UnsupportedByHost);
            }
            return new(AgentCode.Applied);
        }

        private AudioStreamPlayer? _agentMusic, _pausedStageMusic;
        private NativeFrame? _agentMusicWait;
        private float AgentGain() => _owner._stageMuted || _owner.ReadGameMute() != false || AudioServer.GetOutputDevice() == "Dummy"
            ? 0 : _owner._stageMix.Gain(StageTrack.Music);

        private void TickAgentMusic(NativeFrame? shown, NativeFrame? live)
        {
            float gain = AgentGain();
            if (_agentMusic is not { Playing: true } player || gain <= 0 || !IsVisibleInTree() ||
                _agentMusicWait is not { } wait || shown is null || live is null || !SameBetaWait(shown, wait) ||
                !SameBetaWait(live, wait) || !_owner.ScrollReady() || !CurrentAgentPolicy(live).Allows(AgentMode.Director))
            {
                StopAgentMusic();
                return;
            }
            if (_owner._stagePlaying.TryGetValue(StageTrack.Music, out var native) && !native.Player.StreamPaused)
            {
                _pausedStageMusic = native.Player;
                _pausedStageMusic.StreamPaused = true;
            }
            player.VolumeDb = Mathf.LinearToDb(gain);
        }

        private void StopAgentMusic()
        {
            if (_agentMusic is not null) { _agentMusic.Stop(); _agentMusic.QueueFree(); }
            if (_pausedStageMusic is { } paused && GodotObject.IsInstanceValid(paused) && !paused.IsQueuedForDeletion())
                paused.StreamPaused = false;
            _agentMusic = _pausedStageMusic = null;
            _agentMusicWait = null;
        }

        // ResetReading has just reconstructed the authored line. Only replace the live dialogue
        // projection; the journal, source and save remain authoritative and untouched.
        private void ApplyAgentDialogue(NativeFrame frame)
        {
            if (Menu || Speaker.Text.Length == 0 || _original.Length == 0 || _owner._scrollLine is null ||
                EmueraThread.instance.NextAgentDialogue(frame) is not { Length: > 0 } line) return;
            _original = line;
            _storyMode += " · 会话补丁";
            if (_localWords.Length == 0) DisplayPassage();
        }
    }
}
