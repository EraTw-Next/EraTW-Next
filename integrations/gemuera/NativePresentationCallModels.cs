#nullable enable
using System.Text.Json.Serialization;

namespace EraTW.Next.GEmuera
{
    // A call instance is evidence of execution ancestry, not by itself a
    // story segment or a proof that a player command produced a result.
    internal sealed record NativePresentationInvocation(long Id, long? ParentId, NativeSource? Entry);
    internal sealed record NativePresentationCall(long LoadEpoch, long Id,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        NativePresentationInvocation[]? NewInvocations = null);
}
