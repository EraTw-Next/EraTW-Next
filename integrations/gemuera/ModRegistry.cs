#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace EraTW.Next.GEmuera;

public sealed record ModDiagnostic(string Id, string Code, string Detail);

// Resolve a complete candidate set, never register by last-writer-wins. Only Ordered may be mounted.
public sealed class ModRegistry
{
    public ImmutableArray<ModManifest> Ordered { get; }
    public ImmutableArray<ModDiagnostic> Diagnostics { get; }

    private ModRegistry(List<ModManifest> ordered, List<ModDiagnostic> diagnostics)
    {
        Ordered = ordered.ToImmutableArray();
        Diagnostics = diagnostics.ToImmutableArray();
    }

    public static ModRegistry Resolve(IEnumerable<ModManifest> manifests)
    {
        var mods = new SortedDictionary<string, ModManifest>(StringComparer.Ordinal);
        var blocked = new HashSet<string>(StringComparer.Ordinal);
        var diagnostics = new List<ModDiagnostic>();
        void Reject(string id, string code, string detail)
        {
            if (blocked.Add(id)) diagnostics.Add(new(id, code, detail));
        }

        foreach (var group in manifests.GroupBy(m => m.Id).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            if (group.Count() != 1) Reject(group.Key, "duplicate-id", "Multiple packages claim this ID.");
            else mods.Add(group.Key, group.Single());
        }

        void CheckRequirements(ModManifest mod)
        {
            foreach (var (id, version) in mod.Requires)
            {
                if (blocked.Contains(id)) Reject(mod.Id, "blocked", id);
                else if (!mods.TryGetValue(id, out var dependency)) Reject(mod.Id, "missing", id);
                else if (dependency.Version != version) Reject(mod.Id, "version", $"{id}: {version} != {dependency.Version}");
            }
        }

        // Reserved IDs and official-only predecessors were checked at parse time. Remove community
        // challengers before comparing peers, so their other claims cannot knock out a third package.
        var trusted = mods.Values.Where(m => m.Official).ToArray();
        foreach (var mod in mods.Values)
        {
            CheckRequirements(mod);
            if (mod.Official) continue;
            foreach (var owner in trusted)
            {
                if (mod.Conflicts.Contains(owner.Id) || owner.Conflicts.Contains(mod.Id))
                    Reject(mod.Id, "conflict", owner.Id);
                if (mod.Slot == owner.Slot) Reject(mod.Id, "slot", owner.Id);
            }
        }

        // Evaluate all same-tier claims against one snapshot. A one-sided conflict excludes both.
        var peers = mods.Values.Where(m => !blocked.Contains(m.Id)).ToArray();
        var pending = new SortedSet<string>(peers.Select(m => m.Id), StringComparer.Ordinal);
        foreach (var mod in peers)
            foreach (string other in mod.Conflicts.Where(pending.Contains))
            {
                Reject(mod.Id, "conflict", other);
                Reject(other, "conflict", mod.Id);
            }
        foreach (var group in peers.GroupBy(m => m.Slot))
        {
            if (group.Count() == 1) continue;
            string detail = group.Key + ": " + string.Join(", ", group.Select(m => m.Id));
            foreach (var mod in group) Reject(mod.Id, "slot", detail);
        }
        pending.RemoveWhere(blocked.Contains);

        // One owner per registered slot remains. Pick official ready IDs first, then ordinal IDs independently of
        // enumeration order. Failed hard dependencies propagate; optional ordering edges disappear.
        var ordered = new List<ModManifest>();
        IEnumerable<string> Before(string id) => mods[id].Requires.Keys.Concat(mods[id].LoadAfter)
            .Where(pending.Contains).OrderBy(key => key, StringComparer.Ordinal);
        while (pending.Count != 0)
        {
            foreach (string id in pending) CheckRequirements(mods[id]);
            if (pending.RemoveWhere(blocked.Contains) != 0) continue;
            string? ready = pending.Where(id => !Before(id).Any()).OrderByDescending(id => mods[id].Official).FirstOrDefault();
            if (ready is not null)
            {
                ordered.Add(mods[ready]);
                pending.Remove(ready);
                continue;
            }

            // Every remaining node has a predecessor. Report only the actual closed chain, not
            // the prefix that led to it; re-evaluate dependent packages on the next pass.
            var path = new List<string>();
            string cursor = pending.Min!;
            while (!path.Contains(cursor))
            {
                path.Add(cursor);
                cursor = Before(cursor).First();
            }
            var cycle = path.Skip(path.IndexOf(cursor)).ToArray();
            string chain = string.Join(" -> ", cycle.Append(cursor));
            foreach (string id in cycle) Reject(id, "cycle", chain);
            pending.RemoveWhere(blocked.Contains);
        }
        return new ModRegistry(ordered, diagnostics);
    }
}
