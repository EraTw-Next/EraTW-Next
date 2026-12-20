#nullable enable
using System.Text.Json.Serialization;

namespace EraTW.Next.GEmuera
{
    // A call instance is evidence of execution ancestry, not by itself a
    // story segment or a proof that a player command produced a result.
    internal sealed record NativePresentationInvocation(long Id, long? ParentId, NativeSource? Entry);
    // The exact COLOR_BAR increment and span, or displayed cells explicitly labelled as such.
    internal sealed record NativeSkillBar(string Original, string Caption, long Current, long Maximum);
    internal sealed record NativePresentationCall(long LoadEpoch, long Id,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        NativePresentationInvocation[]? NewInvocations = null)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public NativeSkillBar? SkillBar { get; init; }
    }
}
