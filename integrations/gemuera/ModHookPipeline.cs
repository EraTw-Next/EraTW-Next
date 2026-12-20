#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal enum ModPoint
{
    Startup, Shutdown, NewGame, Save, Load, Migration,
    DayChange, Morning, TimeAdvance, TurnStart, TurnEnd, Rest, Sleep,
    MoveRequest, Arrival, Scene, Room, Weather,
    CommandList, CommandAvailable, Command, ShopList, Price, Purchase, Grant,
    BattleStart, DanmakuStart, BattleTurn, Damage, Cost, BattleEnd, Loot,
    Attribute, Stamina, Spirit, Affection, Mark, Relationship, Title, Item, Pregnancy, SpecialState,
    Event, Kojo, Dialogue, Bgm, Background, Portrait, Effect,
    LegacyRule // Only verified legacy sites, not a cancellable lifecycle event.
}
internal enum ModPhase { Before, After }
internal readonly record struct ModSignal(long Value, string? Text = null, bool Cancelled = false);
internal sealed record ModMetric(string Owner, string Id, string Label, long Value);
internal sealed record ModChoice(string Owner, string Id, string Label);
internal sealed record ModPanel(ImmutableArray<ModMetric> Metrics, ImmutableArray<ModChoice> Commands);

internal class ModRead
{
    private readonly IModNativeBridge native;
    internal ImmutableDictionary<string,long> Values { get; private protected set; }
    internal ModRead(ImmutableDictionary<string,long> values, IModNativeBridge native)
        => (Values, this.native) = (values, native);
    internal long Get(string key, long fallback = 0) => Values.GetValueOrDefault(key, fallback);
    internal long? Read(ModField field) => native.Read(field);
}

// No Mod ID parameter on a context: a callback can stage writes only for its own slot.
internal sealed class ModContext : ModRead
{
    internal string Key { get; }
    internal long Value { get; set; }
    internal string? Text { get; set; }
    internal bool Cancelled { get; private set; }
    internal void Cancel() => Cancelled = true;
    internal void Set(string key, long value)
    {
        ModStateStore.CheckKey(key);
        if (Values.Count >= 256 && !Values.ContainsKey(key)) throw new InvalidOperationException("Mod state full");
        Values = Values.SetItem(key, value);
    }
    internal ModContext(string key, ModSignal signal, ImmutableDictionary<string,long> values, IModNativeBridge native)
        : base(values, native) => (Key, Value, Text) = (key, signal.Value, signal.Text);
}

internal sealed class ModCommand : ModRead
{
    private readonly HashSet<ModField> allowed;
    internal readonly Dictionary<ModField,long> Writes = new();
    internal ModCommand(ImmutableDictionary<string,long> values, IModNativeBridge native, HashSet<ModField> allowed)
        : base(values, native) => this.allowed = allowed;
    internal void Set(string key, long value)
    {
        ModStateStore.CheckKey(key);
        if (Values.Count >= 256 && !Values.ContainsKey(key)) throw new InvalidOperationException("Mod state full");
        Values = Values.SetItem(key, value);
    }
    internal void Write(ModField field, long value)
    {
        if (!allowed.Contains(field) || !AgentTransaction.ValidModValue(this, field, value))
            throw new InvalidOperationException("Unapproved native field or value");
        Writes[field] = value;
    }
}

// Session-local and worker-owned. UI gets only immutable descriptors, never a delegate or token.
internal sealed class ModHookPipeline
{
    private sealed record Hook(string Owner, int Priority, int Sequence, Action<ModContext> Run);
    private sealed record Command(ModChoice Choice, Func<ModRead,bool> Enabled, Func<ModCommand,bool> Run,
        HashSet<ModField> Allowed);
    private readonly Dictionary<string,int> order = new(StringComparer.Ordinal);
    private readonly Dictionary<(ModPoint,ModPhase),List<Hook>> hooks = new();
    private readonly HashSet<int> fused = new();
    private readonly HashSet<(ModPoint,ModPhase)> active = new();
    private readonly List<(string Owner,string Id,string Label,Func<ModRead,long?> Read)> metrics = new();
    private readonly Dictionary<(string,string),Command> commands = new();
    private readonly HashSet<(string,string)> failedCommands = new();
    private readonly IModNativeBridge native;
    private int serial;
    private bool committing;
    internal ModStateStore State { get; } = new();
    internal int Faults => fused.Count + failedCommands.Count;
    internal ModHookPipeline(IModNativeBridge native) => this.native = native;
    internal void Register(string owner, string version, bool required)
    {
        order.Add(owner, order.Count);
        State.Register(owner, version, required);
    }
    internal void On(string owner, ModPoint point, ModPhase phase, int priority, Action<ModContext> callback)
    {
        if (!order.ContainsKey(owner) || active.Count != 0) throw new InvalidOperationException("Invalid registration");
        if (!hooks.TryGetValue((point, phase), out var list)) hooks[(point, phase)] = list = new();
        list.Add(new(owner, priority, serial++, callback));
        list.Sort((a,b) => (order[a.Owner], a.Priority, a.Sequence).CompareTo((order[b.Owner], b.Priority, b.Sequence)));
    }
    internal bool Has(ModPoint point) => !committing && (hooks.ContainsKey((point, ModPhase.Before)) ||
        hooks.ContainsKey((point, ModPhase.After)));
    internal ModSignal Dispatch(ModPoint point, ModPhase phase, string key, ModSignal signal)
    {
        var address = (point,phase);
        if (committing || !hooks.TryGetValue(address, out var list)) return signal;
        if (active.Count >= 8 || !active.Add(address)) throw new InvalidOperationException("Recursive mod hook");
        try
        {
            foreach (var hook in list)
            {
                if (fused.Contains(hook.Sequence)) continue;
                var prior = State.Read(hook.Owner);
                var context = new ModContext(key, signal, prior, native);
                try
                {
                    hook.Run(context);
                    if (!ReferenceEquals(prior, State.Read(hook.Owner))) throw new InvalidOperationException("Nested write");
                    if (context.Text is { Length: > 8192 } && context.Text != signal.Text)
                        throw new InvalidOperationException("Invalid replacement");
                    State.Set(hook.Owner, context.Values);
                    signal = new(context.Value, context.Text, context.Cancelled);
                    if (signal.Cancelled) break;
                }
                catch (Exception) { fused.Add(hook.Sequence); }
            }
            return signal;
        }
        finally { active.Remove(address); }
    }
    internal void Metric(string owner, string id, string label, Func<ModRead,long?> read)
    {
        if (!order.ContainsKey(owner) || metrics.Any(m => m.Owner == owner && m.Id == id))
            throw new InvalidOperationException("Invalid metric");
        metrics.Add((owner, id, label, read));
    }
    internal void CommandFor(string owner, string id, string label, Func<ModRead,bool> enabled,
        Func<ModCommand,bool> execute, params ModField[] allowed)
    {
        if (!order.ContainsKey(owner)) throw new InvalidOperationException("Unknown owner");
        commands.Add((owner,id), new(new(owner,id,label), enabled, execute, new(allowed)));
    }
    internal ModPanel Describe()
    {
        var values = ImmutableArray.CreateBuilder<ModMetric>();
        var options = ImmutableArray.CreateBuilder<ModChoice>();
        foreach (var m in metrics)
        {
            try
            {
                if (m.Read(new(State.Read(m.Owner), native)) is long n) values.Add(new(m.Owner, m.Id, m.Label, n));
            }
            catch (Exception) { /* An unavailable native field has no projected value. */ }
        }
        foreach (var (key, cmd) in commands)
        {
            try
            {
                if (!failedCommands.Contains(key) && cmd.Enabled(new(State.Read(key.Item1), native))) options.Add(cmd.Choice);
            }
            catch (Exception) { failedCommands.Add(key); }
        }
        return new(values.ToImmutable(), options.ToImmutable());
    }
    internal bool Execute(string owner, string id, Action publish)
    {
        var key = (owner,id);
        if (committing || active.Count != 0 || failedCommands.Contains(key) || !commands.TryGetValue(key, out var cmd)) return false;
        committing = true;
        try
        {
            var prior = State.Read(owner);
            if (!cmd.Enabled(new(prior, native))) return false;
            var draft = new ModCommand(prior, native, cmd.Allowed);
            if (!cmd.Run(draft)) return false;
            AgentTransaction.CommitMod(native, draft.Writes, () => State.Set(owner, draft.Values),
                () => State.Set(owner, prior), publish);
            return true;
        }
        catch (Exception) { failedCommands.Add(key); return false; }
        finally { committing = false; }
    }
}
