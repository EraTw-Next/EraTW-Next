#nullable enable
using System.Collections.Immutable;

namespace EraTW.Next.GEmuera;

// Private observations, not a public schema, save identity, permission, or executable sidecar.
// File revision + actual definition + statement locate K01; a line number alone is not an anchor.
internal sealed record KojoSource(string File, int Line, string Function, int DefinitionLine, string? Revision);
internal sealed record KojoAuthor(long CallId, KojoSource Resolver, long? Result, string? Prefix, string? DisplayName);
internal sealed record KojoVoice(string Kind, long? CharacterNumber, string Evidence)
{
    // Preserve the existing journal shape. These evidence values identify
    // what was actually printed, never who spoke or what the author intended.
    internal static readonly KojoVoice InterludeLead = new("unknown", null, "uncommitted-interlude-fragment");
    internal static readonly KojoVoice Interlude = new("unknown", null, "reviewed-interlude; no-explicit-speaker-evidence");
    internal static readonly KojoVoice Encounter = new("unknown", null, "dispatched-encounter; no-explicit-speaker-evidence");
    internal static readonly KojoVoice Command = new("unknown", null, "command-output; no-explicit-speaker-evidence");
}
internal sealed record KojoContext(long Epoch, long RootId, long CallId, long FragmentId,
    long? CommandRequestId, KojoSource Source, long? Target, KojoAuthor? Author,
    string Route, string Disposition, KojoVoice Voice)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public KojoAnswer? Answer { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ResultCommand { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public KojoBranch? SelectedBranch { get; init; }
}

// Only a concrete call made after selection in this dispatcher qualifies. The
// resolver identifies a branch, never a speaker or permission to show its text.
internal sealed record KojoBranch(long DispatcherId, KojoSource Dispatcher, string Event,
    long? Number, KojoSource Destination);
internal sealed record KojoDispatch(NativeSource Dispatcher, string Event, long? Number,
    NativeSource Resolver, long? Result);

// A reviewed output can be conditional on a choice inside a specific caller.
// A null request marks a conditional span whose live invocation was not proved.
internal sealed record KojoInteraction(NativeSource Caller, int CallerDefinitionLine,
    NativeSource Wait, int WaitDefinitionLine, NativeSource Choice, string Value);
internal sealed record KojoAnswer(long? Request, long? Revision, NativeSource Choice, string Value);
internal sealed record KojoSpan(int Start, int Length, int OriginOffset, KojoContext Context);
internal sealed record NativeLineShape(int LineNo, bool IsLogicalLine, bool IsLineEnd)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool PlainText { get; init; }
    private readonly long? _commandRequest;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? CommandRequest { get => _commandRequest ?? Reviewed?.CommandRequest; init => _commandRequest = value; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ReviewedOutput? Reviewed { get; init; }
}
internal sealed record ReviewedOutput(KojoSource Statement, int? ResultCommand)
{
    // Fold into the existing line-level request before journal serialization.
    internal long? CommandRequest { get; init; }
}
internal sealed record KojoTrace(string Phase, long Epoch, long RootId, long CallId,
    long? ParentCallId, long? CommandRequestId, KojoSource Source, long? Target,
    string? Event, long? EventNumber, KojoAuthor? Author, string Route, string Disposition,
    string? Instruction = null, KojoSource? Selected = null, long? ReturnValue = null,
    string? Boundary = null);
internal sealed record KojoState(string Status, long Epoch, long? LastRootId, string? Error);

// Optional, reviewed declarations on an exact statement of a hash-bound file.
// They do NOT turn "no output" into silence and never derive a speaker from TARGET.
internal sealed record KojoAnnotation(string File, string Function, int Line,
    string Disposition = "unknown", string Voice = "unknown", long? CharacterNumber = null,
    int? DefinitionLine = null, bool WholeLine = false, int? ResultCommand = null,
    KojoInteraction? Interaction = null, int[]? AlsoLines = null, KojoDispatch? Dispatch = null);
internal sealed record KojoProfile(KojoAnnotation[]? Annotations = null);
