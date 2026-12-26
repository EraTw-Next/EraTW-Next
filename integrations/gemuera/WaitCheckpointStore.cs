#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace EraTW.Next.GEmuera;

// Identity and payload come from the VM resume adapter, not the displayed request.
internal sealed record CheckpointNode(Guid Branch, long Ordinal, string ContentRevision, string Continuation);
internal sealed record WaitCheckpoint(int Version, CheckpointNode Node, byte[] Payload);

internal sealed class WaitCheckpointStore(string folder)
{
    private CheckpointNode? _lastAutomatic;

    internal bool SaveAutomatic(CheckpointNode node, Func<byte[]> capture, Func<Action, bool>? commit = null)
    {
        if (_lastAutomatic == node || !Write(PathFor(null), node, capture(), false, commit)) return false;
        _lastAutomatic = node;
        return true;
    }

    internal void SaveManual(int slot, CheckpointNode node, byte[] payload) =>
        Write(PathFor(slot), node, payload, true, null);

    internal bool SaveManual(int slot, CheckpointNode node, byte[] payload, Func<Action, bool> commit) =>
        Write(PathFor(slot), node, payload, true, commit);

    internal WaitCheckpoint Read(int? slot, string contentRevision) =>
        ReadVersion(PathFor(slot), contentRevision);

    internal WaitCheckpoint ReadPreviousManual(int slot, string contentRevision) =>
        ReadVersion(PathFor(slot) + ".previous", contentRevision);

    internal DateTime? ManualTime(int slot, bool previous = false)
    {
        try
        {
            var info = new FileInfo(PathFor(slot) + (previous ? ".previous" : ""));
            return info.Exists && info.LinkTarget is null ? info.LastWriteTimeUtc : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    private static WaitCheckpoint ReadVersion(string path, string contentRevision)
    {
        using var stream = File.OpenRead(path);
        var result = JsonSerializer.Deserialize<WaitCheckpoint>(stream);
        if (result is not { Version: 1, Node: { } node, Payload.Length: > 0 } ||
            node.ContentRevision != contentRevision)
            throw new InvalidDataException("The checkpoint is incomplete or belongs to another content revision.");
        return result;
    }

    private string PathFor(int? slot)
    {
        if (slot is < 0) throw new ArgumentOutOfRangeException(nameof(slot));
        return Path.Combine(folder, slot is null ? "automatic.checkpoint" :
            "manual-" + slot.Value.ToString(CultureInfo.InvariantCulture) + ".checkpoint");
    }

    private static bool Write(string target, CheckpointNode node, byte[] payload, bool keepPrevious,
        Func<Action, bool>? commit)
    {
        if (node.Branch == Guid.Empty || node.Ordinal < 0 || string.IsNullOrWhiteSpace(node.ContentRevision) ||
            string.IsNullOrWhiteSpace(node.Continuation) || payload.Length == 0)
            throw new ArgumentException("A VM-provided continuation and payload are required.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new WaitCheckpoint(1, node, payload));
                stream.Flush(flushToDisk: true);
            }
            void Install()
            {
                if (keepPrevious && File.Exists(target))
                    File.Replace(temporary, target, target + ".previous");
                else
                    File.Move(temporary, target, overwrite: !keepPrevious);
            }
            // Recheck under the mailbox/owner lock after the slow flush. A stale
            // epoch must not rotate the backup or consume automatic deduplication.
            if (commit is not null) return commit(Install);
            Install();
            return true;
        }
        finally { File.Delete(temporary); }
    }
}
