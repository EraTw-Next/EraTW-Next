#nullable enable
using System.Text.Json.Serialization;

namespace EraTW.Next.GEmuera
{
    // A call instance is evidence of execution ancestry, not by itself a
    // story segment or a proof that a player command produced a result.
    internal sealed record NativePresentationInvocation(long Id, long? ParentId, NativeSource? Entry)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool SourceCheck { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool TrainStatus { get; init; }
    }

    // Observation only. Through seals the output at the point of suspension,
    // even if a new callback is already on the stack when the frame is captured.
    internal sealed record NativeDisplayBarrier(long Request, long After, long Through, string Origin,
        NativeSource? Site, long? LastWriter)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public NativePrintCall? PrintCall { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public NativeSource? ReportCaller { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public NativeAtomicPrint? AtomicPrint { get; init; }
    }
    // Rows are ordered within the selected group. Several lowered DATA rows
    // can share a line number with their container. No evaluated text is copied.
    internal sealed record NativeAtomicPrint(string Opcode, int? Group, bool WritesIndex, NativePrintRow[]? Rows);
    internal sealed record NativePrintRow(int Line, string Opcode);
    // Caller of the indicated append, sampled before the printer returns.
    internal sealed record NativePrintCall(long Sequence, NativeSource Caller);
    // The exact COLOR_BAR increment and span, or displayed cells explicitly labelled as such.
    internal sealed record NativeSkillBar(string Original, string Caption, long Current, long Maximum);
    internal sealed record NativePresentationCall(long LoadEpoch, long Id,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        NativePresentationInvocation[]? NewInvocations = null)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public NativeSkillBar? SkillBar { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public NativeDisplayBarrier? Barrier { get; init; }
    }
}
