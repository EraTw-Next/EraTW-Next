#nullable enable
using System;
using System.IO;
using System.Threading;

namespace EraTW.Next.GEmuera;

internal static partial class ModHost
{
    [ThreadStatic] private static ModHookPipeline? live;
    private sealed record Projection(NativeFrame Wait, ModPanel Panel);
    private static Projection? projection;
    static partial void Install(ModHookPipeline pipeline, ModMount mount);

    internal static void Start()
    {
        Volatile.Write(ref projection, null);
        live = new ModHookPipeline(new ModNativeBridge());
        // Community assets do not register executable callbacks. Player and VM share no code handles.
        var official = new ModMount(Environment.GetEnvironmentVariable("ERATW_N01_MOD_OFFICIAL"), null, _ => false);
        Install(live, official);
        Before(ModPoint.Startup, "session");
    }
    internal static void End()
    {
        try { After(ModPoint.Shutdown, "session"); }
        finally { master = null; live = null; Volatile.Write(ref projection, null); }
    }
    internal static bool Has(ModPoint point) => live?.Has(point) == true;
    internal static ModSignal Before(ModPoint point, string key, long value = 0, string? text = null)
    {
        if (point == ModPoint.NewGame) live?.State.Reset();
        return live?.Dispatch(point, ModPhase.Before, key, new(value, text)) ?? new(value, text);
    }
    internal static ModSignal After(ModPoint point, string key, long value = 0, string? text = null) =>
        live?.Dispatch(point, ModPhase.After, key, new(value, text)) ?? new(value, text);

    internal static void Project(NativeFrame frame)
    {
        var panel = live is not null && frame is { Ended: false, Error: null, RequestId: >= 0, TimeoutMs: <= 0,
            AtBuiltInTitle: false, TrialScrollInput: true, InputActor.Kind: "player", DecisionId.Length: > 0 }
            && frame.FunctionName != "SYSTEM_TITLE" && frame.Region?.Status == "observed" && AtPlayerMenu()
            ? new Projection(frame, live.Describe()) : null;
        Volatile.Write(ref projection, panel);
    }
    internal static ModPanel? Display(NativeFrame frame) => Volatile.Read(ref projection) is { } p &&
        ModNativeAdapter.SameWait(p.Wait, frame) ? p.Panel : null;
    internal static bool Execute(string owner, string command, Action publish) =>
        live?.Execute(owner, command, publish) == true;

    internal static byte[]? CaptureWait()
    {
        Before(ModPoint.Save, "wait");
        var bytes = live?.State.Capture();
        After(ModPoint.Save, "wait");
        return bytes;
    }
    internal static Action PrepareWait(byte[]? data)
    {
        var install = Prepare(data);
        return () => Restore(install, "wait");
    }
    private static Action Prepare(byte[]? data)
    {
        if (live is not null) return live.State.Prepare(data);
        if (data is not null) throw new InvalidDataException("Missing mod session");
        return static () => { };
    }
    private static void Restore(Action install, string kind)
    {
        Before(ModPoint.Migration, kind);
        install();
        After(ModPoint.Migration, kind);
        After(ModPoint.Load, kind);
    }
    internal static byte[] PackSlot(byte[] native) => ModStateStore.Pack(native, live?.State.Capture());
    internal static Stream PreviewSlot(string filename)
    {
        var file = new FileStream(filename, FileMode.Open, FileAccess.Read);
        try
        {
            var original = OpenSlot(file, out _);
            if (!ReferenceEquals(file, original)) file.Dispose();
            return original;
        }
        catch { file.Dispose(); throw; }
    }
    internal static Stream OpenSlot(FileStream file, out Action commit)
    {
        var payload = ModStateStore.ReadTrailer(file);
        var install = Prepare(payload);
        commit = () => Restore(install, "native");
        if (payload is null) return file;
        int length = checked((int)(file.Length - payload.Length - 52));
        file.Position = 8;
        byte[] original = new byte[length];
        file.ReadExactly(original);
        return new MemoryStream(original, writable: false);
    }
}
