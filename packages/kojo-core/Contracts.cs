using System.Collections.Immutable;

namespace EraTW.Next.KojoCore;

public readonly record struct NodeRef(uint Block, uint Node);
public readonly record struct WaitKey(ulong Session, ulong Epoch, ulong Request, ulong Revision);
public readonly record struct Value(byte Kind, long Scalar, string? Text)
{
    public static Value I64(long n) => new(1, n, null);
    public static Value String(string text) => new(2, 0, text);
    public static Value Bool(bool flag) => new(3, flag ? 1 : 0, null);
}
public readonly record struct Answer(WaitKey Key, uint OptionId, Value Value, byte Cause);
public readonly record struct StackState(uint CoreDepth, uint CompatDepth, uint BridgeDepth,
    bool ForeignContinuation, bool DynamicOrRef, bool PendingInput, bool AtStableWait);
public readonly record struct CaptureDecision(bool Allowed, string Code);
public readonly record struct Step(byte State, NodeRef Cursor, WaitKey Key, Value Result, string Code);
public readonly record struct ServiceResult(byte State, Value Result, string Code);
public interface IKojoExecution
{
    Step Advance(ulong session, NodeRef entry);
    Step Resume(in Answer answer);
}
public interface IAtomicHost
{
    ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocationId);
}

// Optional metadata for synchronous Read and Pure calls. Only the verified operand
// tags are observable, never a frame, an unevaluated expression or a value.
public readonly ref struct ArgumentOrigins
{
    private readonly ReadOnlySpan<Expr> operands;
    internal ArgumentOrigins(ReadOnlySpan<Expr> operands) => this.operands = operands;
    public bool IsLiteral(int index) => (uint)index < (uint)operands.Length && operands[index] is Literal;
}

public interface IExpressionHost : IAtomicHost
{
    ServiceResult InvokeExpression(uint capability, ReadOnlySpan<Value> args, ulong invocationId, ArgumentOrigins origins);
}

public interface IWaitCaptureGuard
{
    CaptureDecision CanCapture(in StackState stack);
}

// Presentation receives evaluated segments, never expressions or a second world model.
public readonly record struct Rendered(byte Tag, Value Value, uint Symbol);
public readonly record struct Choice(uint Id, Value Value, ImmutableArray<Rendered> Label);
public sealed record PendingWait(WaitKey Key, uint WaitId, byte Kind, byte Timing,
    ImmutableArray<Rendered> Prompt, Value Deadline, Value DefaultValue, ImmutableArray<Choice> Options)
{
    public bool NoFocus { get; init; }
    public bool ExpiryOnly { get; init; }
    public bool OneInput { get; init; }

    internal static Value FirstCharacter(Value value) => value.Text is { Length: > 1 } text
        ? Value.String(text[..1]) : value;
}

// Optional scheduler port. Resolution returns a checked graph, never runs a child.
// Null means an absent key; a forbidden key must raise CAPABILITY_DENIED.
public interface ICoreDispatch
{
    (CoreProgram Program, NodeRef Entry)? ResolveDispatch(string name);
}

// Session owner supplies IDs, RNG and input commit. Draw returns a zero-based index.
public interface ICorePorts
{
    ulong NextInvocationId();
    int Draw(uint drawSite, int count);
    void Say(ReadOnlySpan<Rendered> segments, uint style, byte outputFlags);
    void Accept(in Answer answer);
}

public sealed class CoreException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed class WaitCaptureGuard : IWaitCaptureGuard
{
    public CaptureDecision CanCapture(in StackState stack)
    {
        if (stack.BridgeDepth != 0 || stack.ForeignContinuation ||
            (stack.CoreDepth != 0 && stack.CompatDepth != 0)) return new(false, "CHECKPOINT_MIXED_STACK");
        if (stack.CoreDepth > 64 || stack.CompatDepth == uint.MaxValue ||
            (stack.CoreDepth == 0 && stack.CompatDepth == 0)) return new(false, "CHECKPOINT_UNKNOWN_FRAME");
        if (stack.DynamicOrRef) return new(false, "CHECKPOINT_DYNAMIC_REF");
        if (stack.PendingInput || !stack.AtStableWait) return new(false, "CHECKPOINT_NOT_STABLE");
        return new(true, "OK");
    }
}
