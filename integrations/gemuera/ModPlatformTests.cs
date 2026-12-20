#nullable enable
using System;
using System.IO;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal static class ModPlatformTests
{
    private sealed class Wallet : IModNativeBridge
    {
        internal long Cash = 50;
        public long? Read(ModField field) => field == ModField.Money ? Cash : null;
        public void Write(ModField field, long value) => Cash = value;
    }
    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
    private static void Reject(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid save was admitted");
    }
    public static string Run(string officialRoot)
    {
        ModTableTests.Run();
        ModVmHookTests.Run();
        const string a = "test.alpha", b = "test.beta";
        var wallet = new Wallet();
        var p = new ModHookPipeline(wallet);
        p.Register(b, "1", true);
        p.Register(a, "2", true);
        var phase = ModPhase.Before;
        int fail = 0;
        p.On(a, ModPoint.Price, phase, -1, c => { c.Set("x", 8); c.Value *= 2; });
        p.On(b, ModPoint.Price, phase, 3, c => { c.Set("x", 7); c.Value += 1; });
        p.On(b, ModPoint.Price, phase, 1, c => c.Value *= 3);
        p.On(b, ModPoint.Price, phase, 4, c => { ++fail; c.Value = 999; c.Set("x", 999); throw new Exception(); });
        for (int i = 0; i < 2; ++i)
            Require(p.Dispatch(ModPoint.Price, phase, "test", new(3)).Value == 20, "load order, priority or rollback");
        Require(fail == 1 && p.State.Read(a)["x"] == 8 && p.State.Read(b)["x"] == 7, "slot isolation or fuse");
        p.On(a, ModPoint.Purchase, phase, 0, c => c.Cancel());
        p.On(a, ModPoint.Purchase, phase, 1, c => ++fail);
        Require(p.Dispatch(ModPoint.Purchase, phase, "buy", new(0)).Cancelled && fail == 1, "cancellation");
        p.On(a, ModPoint.CommandAvailable, ModPhase.After, 0, c => c.Value = 0);
        Require(p.Dispatch(ModPoint.CommandAvailable, ModPhase.After, "COM_ABLE300", new(1)).Value == 0, "override");
        p.On(a, ModPoint.TurnEnd, phase, 0, c => { c.Set("x", 88); p.Dispatch(ModPoint.TurnEnd, phase, "r", new(0)); });
        p.Dispatch(ModPoint.TurnEnd, phase, "r", new(0));
        Require(p.Faults == 2 && p.State.Read(a)["x"] == 8, "reentrant hook did not roll back");
        var chain = new[] { ModPoint.DayChange, ModPoint.Rest, ModPoint.Sleep, ModPoint.Weather, ModPoint.Room,
            ModPoint.Scene, ModPoint.Arrival, ModPoint.Event, ModPoint.Kojo };
        for (int i = 0; i < chain.Length; i++)
        {
            int n = i;
            p.On(b, chain[n], phase, 0, c => { if (n + 1 < chain.Length) p.Dispatch(chain[n + 1], phase, "depth", new(0)); });
        }
        p.Dispatch(chain[0], phase, "depth", new(0));
        Require(p.Faults == 3, "depth guard");
        p.CommandFor(b, "pay", "pay", _ => true, c => { c.Set("x", 90); c.Write(ModField.Money, 10); return true; }, ModField.Money);
        p.Metric(b, "balance", "余额", c => c.Read(ModField.Money));
        Require(p.Describe().Commands.Single().Id == "pay" && p.Describe().Metrics.Single().Value == 50, "projection");
        bool staged = false;
        bool applied = p.Execute(b, "pay", () => { staged = wallet.Cash == 10 && p.State.Read(b)["x"] == 90; throw new IOException(); });
        Require(!applied && staged && wallet.Cash == 50 && p.State.Read(b)["x"] == 7 && p.Describe().Commands.IsEmpty, "native rollback");
        var data = p.State.Capture()!;
        var pair = ModStateStore.Pack([7, 8, 9], data);
        var load = p.State.Prepare(ModStateStore.ReadTrailer(new MemoryStream(pair)));
        p.State.Reset();
        Require(p.State.Read(a).IsEmpty, "preflight wrote live slot");
        load();
        Require(p.State.Read(b)["x"] == 7 && p.State.Read(a)["x"] == 8, "load");
        pair[^1] ^= 1;
        Reject(() => ModStateStore.ReadTrailer(new MemoryStream(pair)));
        pair[^1] ^= 1;
        pair[8] ^= 1;
        Reject(() => ModStateStore.ReadTrailer(new MemoryStream(pair)));
        Reject(() => p.State.Prepare(null));
        var other = new ModStateStore();
        other.Register(b, "1", true); other.Register(a, "3", true);
        Reject(() => other.Prepare(data));
        var bare = new ModStateStore();
        Reject(() => bare.Prepare(data));
        byte[] legacy = [1, 2, 3];
        Require(ReferenceEquals(legacy, ModStateStore.Pack(legacy, bare.Capture())), "changed legacy bytes");
        Require(new ModMount(officialRoot, null, _ => false).Diagnostics.IsEmpty, "official regressions");
        return "PASS: VM seams, deterministic hooks, isolation/fuses, player transactions, save pairing, JSON/CSV";
    }
}
